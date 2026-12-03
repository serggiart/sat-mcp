using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Infrastructure.Sat;

namespace SATPort.Mcp.UnitTests;

public sealed class SatConsultaSoapClientTests
{
    private const string UuidPrueba = "11111111-1111-4111-8111-111111111111";

    [Fact]
    public void ConstruirExpresionImpresa_EscapaAmpersandEnRfcYFormateaDecimalSinNotacionCientifica()
    {
        var exprNormal = VerificarEstatusSatUseCase.ConstruirExpresionImpresa(
            "eku9003173c9", "ure180429tm6", 23833.33m, UuidPrueba);
        Assert.Equal("?re=EKU9003173C9&rr=URE180429TM6&tt=23833.33&id=11111111-1111-4111-8111-111111111111", exprNormal);

        var exprCero = VerificarEstatusSatUseCase.ConstruirExpresionImpresa(
            "EKU9003173C9", "URE180429TM6", 0m, UuidPrueba);
        Assert.Contains("&tt=0&id=", exprCero, StringComparison.Ordinal);

        var exprAmpersand = VerificarEstatusSatUseCase.ConstruirExpresionImpresa(
            "A&B9003173C9", "URE180429TM6", 6557.80m, UuidPrueba);
        Assert.StartsWith("?re=A&amp;B9003173C9&rr=URE180429TM6&tt=6557.80&id=", exprAmpersand, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EjecutarAsync_RespuestaVigenteEfos200_ParseaCamposYEnviaHeadersSoap11()
    {
        const string soapResponse = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body>
                <ConsultaResponse xmlns="http://tempuri.org/">
                  <ConsultaResult xmlns:a="http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio"
                                  xmlns:i="http://www.w3.org/2001/XMLSchema-instance">
                    <a:CodigoEstatus>S - Comprobante obtenido satisfactoriamente.</a:CodigoEstatus>
                    <a:EsCancelable>Cancelable sin aceptación</a:EsCancelable>
                    <a:Estado>Vigente</a:Estado>
                    <a:EstatusCancelacion i:nil="true" />
                    <a:ValidacionEFOS>200</a:ValidacionEFOS>
                  </ConsultaResult>
                </ConsultaResponse>
              </s:Body>
            </s:Envelope>
            """;

        string? capturedSoapAction = null;
        string? capturedContentType = null;
        string? capturedBody = null;

        var handler = new StubHttpMessageHandler((req, _) =>
        {
            capturedSoapAction = req.Headers.TryGetValues("SOAPAction", out var vals) ? vals.FirstOrDefault() : null;
            capturedContentType = req.Content?.Headers.ContentType?.ToString();
            capturedBody = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(soapResponse, Encoding.UTF8, "text/xml")
            });
        });

        using var httpClient = new HttpClient(handler);
        var client = new SatConsultaSoapClient(httpClient, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance);
        var useCase = new VerificarEstatusSatUseCase(client);

        var result = await useCase.EjecutarAsync(UuidPrueba, "EKU9003173C9", "URE180429TM6", 11600.00m);

        Assert.Equal("\"http://tempuri.org/IConsultaCFDIService/Consulta\"", capturedSoapAction);
        Assert.Equal("text/xml; charset=utf-8", capturedContentType);
        Assert.Contains("&amp;rr=URE180429TM6&amp;tt=11600.00&amp;id=", capturedBody, StringComparison.Ordinal);

        Assert.True(result.ConsultaExitosa);
        Assert.True(result.EsVigente);
        Assert.False(result.EsCancelado);
        Assert.Equal("Vigente", result.Estado);
        Assert.Equal("S - Comprobante obtenido satisfactoriamente.", result.CodigoEstatus);
        Assert.Equal("Cancelable sin aceptación", result.EsCancelable);
        Assert.Null(result.EstatusCancelacion);
        Assert.Equal("200", result.ValidacionEfos);
        Assert.Contains("no listado", result.InterpretacionEfos, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EjecutarAsync_RespuestaCanceladoConAlertaEfos100YNoEncontrado602_InterpretaCorrectamente()
    {
        const string canceladoSoap = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body>
                <ConsultaResponse xmlns="http://tempuri.org/">
                  <ConsultaResult xmlns:a="http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio">
                    <a:CodigoEstatus>S - Comprobante obtenido satisfactoriamente.</a:CodigoEstatus>
                    <a:EsCancelable>No cancelable</a:EsCancelable>
                    <a:Estado>Cancelado</a:Estado>
                    <a:EstatusCancelacion>Cancelado con aceptación</a:EstatusCancelacion>
                    <a:ValidacionEFOS>100</a:ValidacionEFOS>
                  </ConsultaResult>
                </ConsultaResponse>
              </s:Body>
            </s:Envelope>
            """;

        using var httpClient1 = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(canceladoSoap, Encoding.UTF8, "text/xml")
            })));

        var useCase1 = new VerificarEstatusSatUseCase(
            new SatConsultaSoapClient(httpClient1, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance));
        var r1 = await useCase1.EjecutarAsync(UuidPrueba, "EKU9003173C9", "URE180429TM6", 100.00m);

        Assert.True(r1.ConsultaExitosa);
        Assert.True(r1.EsCancelado);
        Assert.False(r1.EsVigente);
        Assert.Equal("100", r1.ValidacionEfos);
        Assert.Contains("ALERTA EFOS", r1.InterpretacionEfos, StringComparison.Ordinal);

        const string noEncontradoSoap = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body>
                <ConsultaResponse xmlns="http://tempuri.org/">
                  <ConsultaResult xmlns:a="http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio">
                    <a:CodigoEstatus>N - 602: Comprobante no encontrado.</a:CodigoEstatus>
                    <a:EsCancelable/>
                    <a:Estado>No Encontrado</a:Estado>
                    <a:EstatusCancelacion/>
                    <a:ValidacionEFOS/>
                  </ConsultaResult>
                </ConsultaResponse>
              </s:Body>
            </s:Envelope>
            """;

        using var httpClient2 = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(noEncontradoSoap, Encoding.UTF8, "text/xml")
            })));

        var useCase2 = new VerificarEstatusSatUseCase(
            new SatConsultaSoapClient(httpClient2, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance));
        var r2 = await useCase2.EjecutarAsync(UuidPrueba, "EKU9003173C9", "URE180429TM6", 0m);

        Assert.True(r2.ConsultaExitosa);
        Assert.Equal("No Encontrado", r2.Estado);
        Assert.Null(r2.EsCancelable);
        Assert.Null(r2.ValidacionEfos);
        Assert.Null(r2.InterpretacionEfos);
    }

    [Fact]
    public void ParseSoapResponse_IntentoXxeEnRespuestaSat_BloqueaConCodigoXxe()
    {
        const string xxeSoap = """
            <?xml version="1.0" encoding="utf-8"?>
            <!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body><ConsultaResponse xmlns="http://tempuri.org/"><ConsultaResult><Estado>&xxe;</Estado></ConsultaResult></ConsultaResponse></s:Body>
            </s:Envelope>
            """;

        var result = SatConsultaSoapClient.ParseSoapResponse(
            xxeSoap, UuidPrueba, "EKU9003173C9", "URE180429TM6", 100m, "?re=...", DateTimeOffset.UtcNow);

        Assert.False(result.ConsultaExitosa);
        Assert.Equal("Error", result.Estado);
        Assert.Contains("XXE_DTD_PROHIBIDO", result.MensajeError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddSatConsultaSoapClient_PollyReintentaAnte503YRecuperaExitosamente()
    {
        var attempts = 0;
        const string okSoap = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body>
                <ConsultaResponse xmlns="http://tempuri.org/">
                  <ConsultaResult xmlns:a="http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio">
                    <a:CodigoEstatus>S - Comprobante obtenido satisfactoriamente.</a:CodigoEstatus>
                    <a:Estado>Vigente</a:Estado>
                    <a:ValidacionEFOS>200</a:ValidacionEFOS>
                  </ConsultaResult>
                </ConsultaResponse>
              </s:Body>
            </s:Envelope>
            """;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSatConsultaSoapClient(
            new SatConsultaOptions
            {
                MaxRetryAttempts = 3,
                BaseRetryDelayMs = 50,
                AttemptTimeoutSeconds = 5,
                TotalRequestTimeoutSeconds = 15
            },
            primaryHandlerFactory: () => new StubHttpMessageHandler((_, _) =>
            {
                var current = Interlocked.Increment(ref attempts);
                if (current < 3)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(okSoap, Encoding.UTF8, "text/xml")
                });
            }));

        await using var sp = services.BuildServiceProvider();
        var client = sp.GetRequiredService<ISatConsultaClient>();
        var useCase = new VerificarEstatusSatUseCase(client);

        var result = await useCase.EjecutarAsync(UuidPrueba, "EKU9003173C9", "URE180429TM6", 500.00m);

        Assert.Equal(3, attempts);
        Assert.True(result.ConsultaExitosa);
        Assert.True(result.EsVigente);
    }

    [Fact]
    public async Task EjecutarAsync_ParametrosInvalidos_RechazaConExcepcionDeValidacion()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("No debe llamarse HTTP con entrada inválida")));
        var useCase = new VerificarEstatusSatUseCase(
            new SatConsultaSoapClient(httpClient, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance));

        await Assert.ThrowsAsync<ArgumentException>(() => useCase.EjecutarAsync("no-es-uuid", "EKU9003173C9", "URE180429TM6", 100m));
        await Assert.ThrowsAsync<ArgumentException>(() => useCase.EjecutarAsync(UuidPrueba, "CORTO", "URE180429TM6", 100m));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => useCase.EjecutarAsync(UuidPrueba, "EKU9003173C9", "URE180429TM6", -1m));
    }

    [Fact]
    public async Task ConsultarEstatusAsync_HttpErrorExcepcionRedSoapFaultYRspVacia_ManejaSinExcepcionNoControlada()
    {
        using var http500 = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { ReasonPhrase = "SAT Down" })));
        var c1 = new SatConsultaSoapClient(http500, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance);
        var r1 = await c1.ConsultarEstatusAsync(UuidPrueba, "EKU9003173C9", "URE180429TM6", 10m, "?re=...");
        Assert.False(r1.ConsultaExitosa);
        Assert.Contains("500", r1.MensajeError, StringComparison.Ordinal);

        using var httpNetErr = new HttpClient(new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Timeout de red SAT")));
        var c2 = new SatConsultaSoapClient(httpNetErr, new SatConsultaOptions(), NullLogger<SatConsultaSoapClient>.Instance);
        var r2 = await c2.ConsultarEstatusAsync(UuidPrueba, "EKU9003173C9", "URE180429TM6", 10m, "?re=...");
        Assert.False(r2.ConsultaExitosa);
        Assert.Contains("Timeout de red SAT", r2.MensajeError, StringComparison.Ordinal);

        var rVacia = SatConsultaSoapClient.ParseSoapResponse("", UuidPrueba, "EKU9003173C9", "URE180429TM6", 10m, "?re=...", DateTimeOffset.UtcNow);
        Assert.False(rVacia.ConsultaExitosa);

        const string soapFault = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body><s:Fault><faultstring>Error interno SAT</faultstring></s:Fault></s:Body>
            </s:Envelope>
            """;
        var rFault = SatConsultaSoapClient.ParseSoapResponse(soapFault, UuidPrueba, "EKU9003173C9", "URE180429TM6", 10m, "?re=...", DateTimeOffset.UtcNow);
        Assert.False(rFault.ConsultaExitosa);
        Assert.Contains("Error interno SAT", rFault.MensajeError, StringComparison.Ordinal);

        var rSinNodo = SatConsultaSoapClient.ParseSoapResponse("<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body/></s:Envelope>",
            UuidPrueba, "EKU9003173C9", "URE180429TM6", 10m, "?re=...", DateTimeOffset.UtcNow);
        Assert.False(rSinNodo.ConsultaExitosa);

        Assert.Contains("Emisor y tercero", SatConsultaSoapClient.InterpretarCodigoEfos("101"), StringComparison.Ordinal);
        Assert.Contains("Tercero", SatConsultaSoapClient.InterpretarCodigoEfos("102"), StringComparison.Ordinal);
        Assert.Contains("CRÍTICA", SatConsultaSoapClient.InterpretarCodigoEfos("104"), StringComparison.Ordinal);
        Assert.Contains("999", SatConsultaSoapClient.InterpretarCodigoEfos("999"), StringComparison.Ordinal);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}
