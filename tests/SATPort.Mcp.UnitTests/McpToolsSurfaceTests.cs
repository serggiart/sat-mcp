using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol;
using SATPort.Mcp.Application.Parsers;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Infrastructure.FileSystem;
using SATPort.Mcp.Infrastructure.Sat;
using SATPort.Mcp.Infrastructure.Security;
using SATPort.Mcp.Server.Stdio.Tools;

namespace SATPort.Mcp.UnitTests;

public sealed class McpToolsSurfaceTests
{
    private static string GetBaseFixturesDir() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "cfdi-40-fixtures"));

    [Fact]
    public async Task TodasLasHerramientasMcp_SerializanJsonCamelCaseValidoYDeterminista()
    {
        var dir = GetBaseFixturesDir();
        var secOpts = new SatPortSecurityOptions { AllowedDirectories = [dir] };
        var guard = new AllowedDirectoryGuard(secOpts);
        var reader = new FileSystemCfdiReader(secOpts);
        var parser = new Cfdi40XmlParser();

        var auditTools = new CfdiAuditTools(
            new AuditarCarpetaCfdiUseCase(guard, reader, parser),
            NullLogger<CfdiAuditTools>.Instance);

        var auditJson = auditTools.AuditarCarpetaCfdi(dir, incluirSubcarpetas: true);
        using (var doc = JsonDocument.Parse(auditJson))
        {
            Assert.Equal(5, doc.RootElement.GetProperty("totalValidosCfdi40").GetInt32());
        }

        const string soapOk = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body>
                <ConsultaResponse xmlns="http://tempuri.org/">
                  <ConsultaResult xmlns:a="http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio">
                    <a:CodigoEstatus>S - Comprobante obtenido satisfactoriamente.</a:CodigoEstatus>
                    <a:EsCancelable>Cancelable sin aceptación</a:EsCancelable>
                    <a:Estado>Vigente</a:Estado>
                    <a:ValidacionEFOS>200</a:ValidacionEFOS>
                  </ConsultaResult>
                </ConsultaResponse>
              </s:Body>
            </s:Envelope>
            """;

        using var httpClient = new HttpClient(new StubHandler(soapOk));
        var soapClient = new SatConsultaSoapClient(httpClient, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance);
        using var coordinator = new SatEstatusCoordinator(new SatConsultaOptions { CacheTtlMinutes = 30, MaxConcurrentRequests = 2 });
        var complianceTools = new SatComplianceTools(
            new ConciliarPpdComplementosUseCase(guard, reader, parser),
            new ValidarCoherenciaFiscalUseCase(guard, parser, reader),
            new VerificarEstatusSatUseCase(soapClient, coordinator, guard, reader, parser),
            NullLogger<SatComplianceTools>.Instance);

        var ppdJson = complianceTools.ConciliarPpdComplementos(dir, "URE180429TM6");
        using (var doc = JsonDocument.Parse(ppdJson))
        {
            Assert.Equal(1, doc.RootElement.GetProperty("totalPagosParciales").GetInt32());
        }

        var cohJson = complianceTools.ValidarCoherenciaFiscal(Path.Combine(dir, "ingreso_pue_01.xml"));
        using (var doc = JsonDocument.Parse(cohJson))
        {
            Assert.True(doc.RootElement.GetProperty("esCoherente").GetBoolean());
        }

        var satJson = await complianceTools.VerificarEstatusSatAsync(
            "11111111-1111-4111-8111-111111111111", "EKU9003173C9", "URE180429TM6", 11600.00m);
        using (var doc = JsonDocument.Parse(satJson))
        {
            Assert.True(doc.RootElement.GetProperty("esVigente").GetBoolean());
        }

        // Lote SAT sobre los 5 fixtures base (1 ya está en caché TTL por la consulta previa)
        var satLoteJson = await complianceTools.VerificarEstatusSatLoteAsync(dir, incluirSubcarpetas: true);
        using (var doc = JsonDocument.Parse(satLoteJson))
        {
            Assert.Equal(5, doc.RootElement.GetProperty("totalComprobantesEvaluados").GetInt32());
            Assert.Equal(5, doc.RootElement.GetProperty("totalConsultasUnicas").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("totalConsultasDesdeCache").GetInt32());
            Assert.Equal(5, doc.RootElement.GetProperty("totalVigentes").GetInt32());
        }

        // Cruce local de listas SAT Art. 69-B usando CSV sintético en directorio temporal
        var tempCsvDir = Path.Combine(Path.GetTempPath(), $"satport-surface-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCsvDir);
        try
        {
            var csv69B = Path.Combine(tempCsvDir, "art69b.csv");
            File.WriteAllText(csv69B, "RFC,Nombre,Situacion\nEKU9003173C9,EMISOR PRUEBA,Presunto\n", Encoding.UTF8);

            var listSecOpts = new SatPortSecurityOptions { AllowedDirectories = [dir, tempCsvDir] };
            var listGuard = new AllowedDirectoryGuard(listSecOpts);
            var listasTools = new SatListasTools(
                new CruzarListasSatUseCase(listGuard, new FileSystemCfdiReader(listSecOpts), parser, new SatListasCsvReader(listSecOpts)),
                NullLogger<SatListasTools>.Instance);

            var listasJson = listasTools.CruzarListasSat(rutaOrigenCfdi: dir, rutaCsvArt69B: csv69B);
            using (var doc = JsonDocument.Parse(listasJson))
            {
                Assert.Equal(1, doc.RootElement.GetProperty("totalCoincidencias").GetInt32());
                Assert.Equal(1, doc.RootElement.GetProperty("totalAlertasAltas").GetInt32());
            }

            var exListas = Assert.Throws<McpException>(() =>
                listasTools.CruzarListasSat(rutaCsvArt69B: "/etc/passwd", rfcsAConsultar: ["EKU9003173C9"]));
            Assert.Contains("Acceso denegado", exListas.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(tempCsvDir, recursive: true);
        }

        // Validación por directorio completo vía validar_coherencia_fiscal
        var loteJson = complianceTools.ValidarCoherenciaFiscal(dir, incluirSubcarpetas: true);
        using (var doc = JsonDocument.Parse(loteJson))
        {
            Assert.Equal(5, doc.RootElement.GetProperty("totalArchivosEvaluados").GetInt32());
            Assert.Equal(5, doc.RootElement.GetProperty("totalCoherentes").GetInt32());
        }

        // Mensaje claro McpException ante rutas bloqueadas (Path Traversal)
        var exAudit = Assert.Throws<McpException>(() => auditTools.AuditarCarpetaCfdi("/etc"));
        Assert.Contains("Acceso denegado", exAudit.Message, StringComparison.OrdinalIgnoreCase);

        var exCoh = Assert.Throws<McpException>(() => complianceTools.ValidarCoherenciaFiscal("/etc/passwd"));
        Assert.Contains("Acceso denegado", exCoh.Message, StringComparison.OrdinalIgnoreCase);

        var exSatLote = await Assert.ThrowsAsync<McpException>(() => complianceTools.VerificarEstatusSatLoteAsync("/etc"));
        Assert.Contains("Acceso denegado", exSatLote.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "text/xml")
            });
    }
}
