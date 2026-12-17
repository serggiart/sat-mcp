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
        var complianceTools = new SatComplianceTools(
            new ConciliarPpdComplementosUseCase(guard, reader, parser),
            new ValidarCoherenciaFiscalUseCase(guard, parser, reader),
            new VerificarEstatusSatUseCase(
                new SatConsultaSoapClient(httpClient, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance)),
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
