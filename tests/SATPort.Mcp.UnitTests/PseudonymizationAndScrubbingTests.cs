using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Domain.Models;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Security;
using SATPort.Mcp.Server.Stdio.Tools;

namespace SATPort.Mcp.UnitTests;

public sealed class PseudonymizationAndScrubbingTests : IDisposable
{
    private readonly string _tempDir;

    public PseudonymizationAndScrubbingTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"satport-pseudo-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void HmacPseudonymizer_ModoDesactivadoYNulosYBlancos_RetornaSinCambios()
    {
        var off = new HmacSensitiveDataPseudonymizer(new SatPortSecurityOptions { PseudonymizeSensitiveData = false });
        Assert.False(off.IsEnabled);
        Assert.Equal("EKU9003173C9", off.PseudonymizeRfc("EKU9003173C9"));
        Assert.Equal("EMPRESA SINTETICA SA", off.PseudonymizeName("EMPRESA SINTETICA SA"));
        Assert.Equal("Error RFC EKU9003173C9", off.ScrubFreeText("Error RFC EKU9003173C9"));

        var on = new HmacSensitiveDataPseudonymizer(new SatPortSecurityOptions { PseudonymizeSensitiveData = true });
        Assert.True(on.IsEnabled);
        Assert.Null(on.PseudonymizeRfc(null));
        Assert.Equal("", on.PseudonymizeRfc(""));
        Assert.Equal("   ", on.PseudonymizeRfc("   "));
        Assert.Null(on.PseudonymizeName(null));
        Assert.Equal("", on.PseudonymizeName(""));
        Assert.Equal("   ", on.PseudonymizeName("   "));
        Assert.Null(on.ScrubFreeText(null));
        Assert.Equal("", on.ScrubFreeText(""));
        Assert.Equal("   ", on.ScrubFreeText("   "));
    }

    [Fact]
    public void HmacPseudonymizer_FormatosGenericosYCorrelacionDeSesion()
    {
        var p1 = new HmacSensitiveDataPseudonymizer(new SatPortSecurityOptions { PseudonymizeSensitiveData = true });
        var p2 = new HmacSensitiveDataPseudonymizer(new SatPortSecurityOptions { PseudonymizeSensitiveData = true });

        // Genéricos SAT sin enmascarar
        Assert.Equal("XAXX010101000", p1.PseudonymizeRfc("XAXX010101000"));
        Assert.Equal("XEXX010101000", p1.PseudonymizeRfc("XEXX010101000"));

        var pm = p1.PseudonymizeRfc("EKU9003173C9");
        var pmLower = p1.PseudonymizeRfc(" eku9003173c9 ");
        var pf = p1.PseudonymizeRfc("GODE561231GR8");
        var xx = p1.PseudonymizeRfc("ABCD1234");
        var ent = p1.PseudonymizeName("CONSTRUCTORA EJEMPLO SA DE CV");

        Assert.Matches(@"^RFC_PM_[0-9A-F]{8}$", pm);
        Assert.Equal(pm, pmLower);
        Assert.Matches(@"^RFC_PF_[0-9A-F]{8}$", pf);
        Assert.Matches(@"^RFC_XX_[0-9A-F]{8}$", xx);
        Assert.Matches(@"^ENTIDAD_[0-9A-F]{8}$", ent);

        // Clave efímera distinta por instancia cuando no hay salt explícito
        Assert.NotEqual(pm, p2.PseudonymizeRfc("EKU9003173C9"));

        // Regex fallback en texto libre conserva genéricos y oculta RFCs no registrados en knownReplacements
        var scrubbedText = p1.ScrubFreeText(
            "Emisor EKU9003173C9 y persona fisica GODE561231GR8 con publico XAXX010101000 y extranjero XEXX010101000");
        Assert.DoesNotContain("EKU9003173C9", scrubbedText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GODE561231GR8", scrubbedText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(pm, scrubbedText, StringComparison.Ordinal);
        Assert.Contains(pf, scrubbedText, StringComparison.Ordinal);
        Assert.Contains("XAXX010101000", scrubbedText, StringComparison.Ordinal);
        Assert.Contains("XEXX010101000", scrubbedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task McpResponseScrubber_EnTodasLasHerramientasYExcepciones_OcultaRfcsYNombresYCorrelacionaTokens()
    {
        const string rfcPm = "EKU9003173C9";
        const string rfcPf = "GODE561231GR8";
        const string rfcReceptor = "URE180429TM6";
        const string nombreLista = "CONSTRUCTORA SINTETICA FANTASMA SA";

        // XMLs sintéticos:
        // 1) Factura PPD válida + 2) PF con régimen 601 (emite advertencia con RFC en Detalle) + 3) XML con RFC inválido en lote SAT (error con RFC en Detalle)
        var uuid1 = "11111111-1111-4111-8111-111111111111";
        var uuid2 = "22222222-2222-4222-8222-222222222222";
        var uuid3 = "33333333-3333-4333-8333-333333333333";

        var cfdiDir = Path.Combine(_tempDir, "cfdis");
        Directory.CreateDirectory(cfdiDir);

        File.WriteAllText(Path.Combine(cfdiDir, "ppd.xml"), BuildCfdi(uuid1, rfcPm, rfcReceptor, "601", "G03", "PPD", "99", "1160.00"), Encoding.UTF8);
        var pfXmlPath = Path.Combine(cfdiDir, "pf_regimen_err.xml");
        File.WriteAllText(pfXmlPath, BuildCfdi(uuid2, rfcPm, rfcPf, "601", "G03", "PUE", "03", "1160.00"), Encoding.UTF8);
        File.WriteAllText(Path.Combine(cfdiDir, "bad_rfc.xml"), BuildCfdi(uuid3, "BADRFC1234", rfcReceptor, "601", "G03", "PUE", "03", "500.00"), Encoding.UTF8);

        var csv69B = Path.Combine(_tempDir, "art69b.csv");
        File.WriteAllText(csv69B, $"RFC,Nombre del Contribuyente,Situación del contribuyente,Oficio Definitivos\n{rfcPm},{nombreLista},Definitivo,OF-123\n", Encoding.UTF8);

        var secOpts = new SatPortSecurityOptions
        {
            AllowedDirectories = [_tempDir],
            PseudonymizeSensitiveData = true
        };
        var pseudonymizer = new HmacSensitiveDataPseudonymizer(secOpts);
        var guard = new AllowedDirectoryGuard(secOpts);
        var reader = new FileSystemCfdiReader(secOpts);
        var parser = new Cfdi40XmlParser();
        var listasReader = new SatListasCsvReader(secOpts);

        var satClient = new StubSatClient((uuid, emisor, receptor, total, expr, _) =>
        {
            // Para uuid2 devolvemos fallo con el RFC crudo dentro de MensajeError para verificar scrubbing
            if (uuid == uuid2)
            {
                return Task.FromResult(new EstatusSatResultado(
                    uuid, emisor, receptor, total, expr,
                    null, "Error", null, null, null, null,
                    false, false, false,
                    $"Error SOAP al consultar {emisor} hacia {receptor}",
                    DateTimeOffset.UtcNow));
            }

            return Task.FromResult(new EstatusSatResultado(
                uuid, emisor, receptor, total, expr,
                "S - OK", "Vigente", "Cancelable", null, "200", "OK",
                true, false, true, null, DateTimeOffset.UtcNow));
        });

        var auditTools = new CfdiAuditTools(
            new AuditarCarpetaCfdiUseCase(guard, reader, parser),
            NullLogger<CfdiAuditTools>.Instance,
            pseudonymizer);

        var complianceTools = new SatComplianceTools(
            new ConciliarPpdComplementosUseCase(guard, reader, parser),
            new ValidarCoherenciaFiscalUseCase(guard, parser, reader),
            new VerificarEstatusSatUseCase(satClient, null, guard, reader, parser),
            NullLogger<SatComplianceTools>.Instance,
            pseudonymizer);

        var listasTools = new SatListasTools(
            new CruzarListasSatUseCase(guard, reader, parser, listasReader),
            NullLogger<SatListasTools>.Instance,
            pseudonymizer);

        var auditJson = auditTools.AuditarCarpetaCfdi(cfdiDir, rfcContribuyente: rfcPm);
        var ppdJson = complianceTools.ConciliarPpdComplementos(cfdiDir, rfcReceptor);
        var cohJson = complianceTools.ValidarCoherenciaFiscal(pfXmlPath);
        var satSingleJson = await complianceTools.VerificarEstatusSatAsync(uuid1, rfcPm, rfcPf, 1160.00m);
        var satLoteJson = await complianceTools.VerificarEstatusSatLoteAsync(cfdiDir);
        var listasJson = listasTools.CruzarListasSat(rutaOrigenCfdi: cfdiDir, rutaCsvArt69B: csv69B);

        var allPayloads = new[] { auditJson, ppdJson, cohJson, satSingleJson, satLoteJson, listasJson };
        foreach (var json in allPayloads)
        {
            Assert.DoesNotContain(rfcPm, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(rfcPf, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(rfcReceptor, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(nombreLista, json, StringComparison.OrdinalIgnoreCase);
        }

        // Verificar ExpresionImpresa enmascarada y correlación consistente del token PM entre herramientas
        var expectedPm = pseudonymizer.PseudonymizeRfc(rfcPm);
        var expectedPf = pseudonymizer.PseudonymizeRfc(rfcPf);
        var expectedEnt = pseudonymizer.PseudonymizeName(nombreLista);

        using (var satDoc = JsonDocument.Parse(satSingleJson))
        {
            var expr = satDoc.RootElement.GetProperty("expresionImpresa").GetString()!;
            Assert.Contains($"?re={expectedPm}&rr={expectedPf}&tt=1160.00&id=", expr, StringComparison.Ordinal);
        }

        using (var loteDoc = JsonDocument.Parse(satLoteJson))
        {
            var errDetalle = loteDoc.RootElement.GetProperty("erroresLectura")[0].GetProperty("detalle").GetString()!;
            Assert.Contains(expectedReceptorToken(pseudonymizer, rfcReceptor), errDetalle, StringComparison.Ordinal);
            var failedItem = loteDoc.RootElement.GetProperty("resultados").EnumerateArray()
                .First(static el => !el.GetProperty("consultaExitosa").GetBoolean());
            var msgErr = failedItem.GetProperty("mensajeError").GetString()!;
            Assert.Contains(expectedPm, msgErr, StringComparison.Ordinal);
            Assert.Contains(expectedPf, msgErr, StringComparison.Ordinal);
        }

        using (var cohDoc = JsonDocument.Parse(cohJson))
        {
            var detalle = cohDoc.RootElement.GetProperty("hallazgos")[0].GetProperty("detalle").GetString()!;
            Assert.Contains(expectedPf, detalle, StringComparison.Ordinal);
        }

        using (var listasDoc = JsonDocument.Parse(listasJson))
        {
            var match = listasDoc.RootElement.GetProperty("coincidencias")[0];
            Assert.Equal(expectedPm, match.GetProperty("rfc").GetString());
            Assert.Equal(expectedEnt, match.GetProperty("nombreEnLista").GetString());
        }

        // McpException debe también ocultar RFCs (incluyendo fallback regex aunque no se haya pasado a extraRfcs)
        var exSat = await Assert.ThrowsAsync<McpException>(() =>
            complianceTools.VerificarEstatusSatAsync("uuid-invalido", rfcPm, rfcPf, 10m));
        Assert.DoesNotContain(rfcPm, exSat.Message, StringComparison.OrdinalIgnoreCase);

        var exBadRfc = await Assert.ThrowsAsync<McpException>(() =>
            complianceTools.VerificarEstatusSatAsync(uuid1, "GODE561231GR8X", rfcPf, 10m));
        Assert.DoesNotContain("GODE561231GR8X", exBadRfc.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static string expectedReceptorToken(ISensitiveDataPseudonymizer p, string rfc) =>
        p.PseudonymizeRfc(rfc);

    private static string BuildCfdi(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        string regimenReceptor,
        string usoCfdi,
        string metodoPago,
        string formaPago,
        string total) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" Version="4.0" Fecha="2026-11-15T10:00:00" FormaPago="{formaPago}" MetodoPago="{metodoPago}" Moneda="MXN" SubTotal="{total}" Total="{total}" TipoDeComprobante="I" Exportacion="01" LugarExpedicion="64000">
          <cfdi:Emisor Rfc="{rfcEmisor}" Nombre="EMISOR SINTETICO" RegimenFiscal="601"/>
          <cfdi:Receptor Rfc="{rfcReceptor}" Nombre="RECEPTOR SINTETICO" DomicilioFiscalReceptor="64000" RegimenFiscalReceptor="{regimenReceptor}" UsoCFDI="{usoCfdi}"/>
          <cfdi:Complemento>
            <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="{uuid}" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
          </cfdi:Complemento>
        </cfdi:Comprobante>
        """;

    private sealed class StubSatClient(
        Func<string, string, string, decimal, string, CancellationToken, Task<EstatusSatResultado>> handler) : ISatConsultaClient
    {
        public Task<EstatusSatResultado> ConsultarEstatusAsync(
            string uuid,
            string rfcEmisor,
            string rfcReceptor,
            decimal total,
            string expresionImpresa,
            CancellationToken cancellationToken = default) =>
            handler(uuid, rfcEmisor, rfcReceptor, total, expresionImpresa, cancellationToken);
    }
}
