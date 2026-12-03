using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace SATPort.Mcp.IntegrationTests;

/// <summary>
/// Pruebas de integración reales extremo a extremo sobre el servidor MCP <c>SATPort.Mcp.Server.Stdio</c>
/// comunicándose vía JSON-RPC 2.0 sobre <c>stdin</c>/<c>stdout</c>, validando además que <c>stdout</c>
/// permanezca 100% libre de logs de diagnóstico.
/// </summary>
public sealed class McpStdioProtocolIntegrationTests
{
    private static string GetRepoRoot() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string GetServerDllPath() =>
        Path.Combine(AppContext.BaseDirectory, "SATPort.Mcp.Server.Stdio.dll");

    [Fact]
    public async Task StdioServer_ProtocoloCompletoJsonRpc20_ToolsResourcesPromptsYStdOutLimpio()
    {
        var repoRoot = GetRepoRoot();
        var baseFixturesDir = Path.Combine(repoRoot, "samples", "cfdi-40-fixtures");
        var auditCasesDir = Path.Combine(repoRoot, "samples", "cfdi-40-casos-auditoria");

        // Servidor HTTP local mock de ConsultaCFDIService.svc para probar verificar_estatus_sat sin depender de internet
        var freePort = GetFreeTcpPort();
        var mockEndpoint = $"http://127.0.0.1:{freePort}/ConsultaCFDIService.svc";
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{freePort}/");
        listener.Start();

        using var serverCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var mockServerTask = Task.Run(async () =>
        {
            while (!serverCts.IsCancellationRequested)
            {
                try
                {
                    var ctx = await listener.GetContextAsync().WaitAsync(serverCts.Token);
                    const string soapXml = """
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
                    var bytes = Encoding.UTF8.GetBytes(soapXml);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "text/xml; charset=utf-8";
                    ctx.Response.ContentLength64 = bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(bytes, serverCts.Token);
                    ctx.Response.Close();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (HttpListenerException)
                {
                    break;
                }
            }
        }, serverCts.Token);

        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"\"{GetServerDllPath()}\"",
            WorkingDirectory = Path.GetTempPath(),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.Environment["SATPORT_ALLOWED_DIRECTORIES"] = $"{baseFixturesDir}{Path.PathSeparator}{auditCasesDir}";
        psi.Environment["SATPORT_SAT_ENDPOINT"] = mockEndpoint;
        psi.Environment["NO_PROXY"] = "127.0.0.1,localhost";
        psi.Environment["no_proxy"] = "127.0.0.1,localhost";
        psi.Environment.Remove("HTTP_PROXY");
        psi.Environment.Remove("http_proxy");
        psi.Environment.Remove("HTTPS_PROXY");
        psi.Environment.Remove("https_proxy");

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar SATPort.Mcp.Server.Stdio.");
        var stderrLines = new List<string>();
        var stderrTask = Task.Run(async () =>
        {
            while (await process.StandardError.ReadLineAsync() is { } errLine)
            {
                stderrLines.Add(errLine);
            }
        });

        try
        {
            // 1. initialize
            var initResp = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "initialize",
                @params = new
                {
                    protocolVersion = "2024-11-05",
                    capabilities = new { },
                    clientInfo = new { name = "integration-test", version = "1.0.0" }
                }
            });

            var serverInfo = initResp.RootElement.GetProperty("result").GetProperty("serverInfo");
            Assert.Equal("SATPort.Mcp", serverInfo.GetProperty("name").GetString());
            Assert.Equal("0.2.0-sprint2", serverInfo.GetProperty("version").GetString());

            // notifications/initialized
            await SendNotificationAsync(process, new { jsonrpc = "2.0", method = "notifications/initialized" });

            // 2. tools/list -> exactamente 4 herramientas
            var toolsResp = await SendRpcAsync(process, new { jsonrpc = "2.0", id = 2, method = "tools/list", @params = new { } });
            var toolNames = toolsResp.RootElement.GetProperty("result").GetProperty("tools")
                .EnumerateArray()
                .Select(static t => t.GetProperty("name").GetString()!)
                .OrderBy(static n => n, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(
                ["auditar_carpeta_cfdi", "conciliar_ppd_complementos", "validar_coherencia_fiscal", "verificar_estatus_sat"],
                toolNames);

            // 3. resources/list -> exactamente 2 recursos
            var resourcesResp = await SendRpcAsync(process, new { jsonrpc = "2.0", id = 3, method = "resources/list", @params = new { } });
            var resourceUris = resourcesResp.RootElement.GetProperty("result").GetProperty("resources")
                .EnumerateArray()
                .Select(static r => r.GetProperty("uri").GetString()!)
                .OrderBy(static u => u, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(
                ["sat://catalogos/motivos-cancelacion", "sat://catalogos/regimenes-fiscales"],
                resourceUris);

            // 4. prompts/list -> exactamente 1 prompt
            var promptsResp = await SendRpcAsync(process, new { jsonrpc = "2.0", id = 4, method = "prompts/list", @params = new { } });
            var promptNames = promptsResp.RootElement.GetProperty("result").GetProperty("prompts")
                .EnumerateArray()
                .Select(static p => p.GetProperty("name").GetString()!)
                .ToArray();

            Assert.Equal(["cierre-mensual-iva"], promptNames);

            // 5. tools/call: auditar_carpeta_cfdi
            var auditCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 5,
                method = "tools/call",
                @params = new
                {
                    name = "auditar_carpeta_cfdi",
                    arguments = new { rutaDirectorio = baseFixturesDir, incluirSubcarpetas = true }
                }
            });
            var auditJson = ExtractToolText(auditCall);
            using var auditDoc = JsonDocument.Parse(auditJson);
            Assert.Equal(5, auditDoc.RootElement.GetProperty("totalValidosCfdi40").GetInt32());
            Assert.Equal(50602.83m, auditDoc.RootElement.GetProperty("sumaTotal").GetDecimal());

            // 6. tools/call: conciliar_ppd_complementos
            var ppdCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 6,
                method = "tools/call",
                @params = new
                {
                    name = "conciliar_ppd_complementos",
                    arguments = new { rutaDirectorio = auditCasesDir, rfcReceptor = "URE180429TM6" }
                }
            });
            var ppdJson = ExtractToolText(ppdCall);
            using var ppdDoc = JsonDocument.Parse(ppdJson);
            Assert.Equal(2, ppdDoc.RootElement.GetProperty("totalFacturasPpd").GetInt32());
            Assert.Equal(1, ppdDoc.RootElement.GetProperty("totalSinComplemento").GetInt32());
            Assert.Equal(1, ppdDoc.RootElement.GetProperty("totalLiquidadas").GetInt32());

            // 7. tools/call: validar_coherencia_fiscal (sobre factura incoherente)
            var cohCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 7,
                method = "tools/call",
                @params = new
                {
                    name = "validar_coherencia_fiscal",
                    arguments = new { rutaArchivoXml = Path.Combine(auditCasesDir, "incoherente_pue_forma99_usocfdi.xml") }
                }
            });
            var cohJson = ExtractToolText(cohCall);
            using var cohDoc = JsonDocument.Parse(cohJson);
            Assert.False(cohDoc.RootElement.GetProperty("esCoherente").GetBoolean());
            Assert.True(cohDoc.RootElement.GetProperty("totalErrores").GetInt32() >= 2);

            // 8. tools/call: verificar_estatus_sat (contra mock SOAP local)
            var satCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 8,
                method = "tools/call",
                @params = new
                {
                    name = "verificar_estatus_sat",
                    arguments = new
                    {
                        uuid = "11111111-1111-4111-8111-111111111111",
                        rfcEmisor = "EKU9003173C9",
                        rfcReceptor = "URE180429TM6",
                        total = 11600.00m
                    }
                }
            });
            var satJson = ExtractToolText(satCall);
            using var satDoc = JsonDocument.Parse(satJson);
            Assert.True(satDoc.RootElement.GetProperty("consultaExitosa").GetBoolean());
            Assert.Equal("Vigente", satDoc.RootElement.GetProperty("estado").GetString());
            Assert.Equal("200", satDoc.RootElement.GetProperty("validacionEfos").GetString());

            // 9. resources/read: ambos catálogos
            var regRes = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 9,
                method = "resources/read",
                @params = new { uri = "sat://catalogos/regimenes-fiscales" }
            });
            var regText = regRes.RootElement.GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;
            using var regDoc = JsonDocument.Parse(regText);
            Assert.Equal(19, regDoc.RootElement.GetProperty("totalRegimenes").GetInt32());
            Assert.Equal(24, regDoc.RootElement.GetProperty("totalUsosCfdi").GetInt32());

            var motRes = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 10,
                method = "resources/read",
                @params = new { uri = "sat://catalogos/motivos-cancelacion" }
            });
            var motText = motRes.RootElement.GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;
            using var motDoc = JsonDocument.Parse(motText);
            Assert.Equal(4, motDoc.RootElement.GetProperty("motivos").GetArrayLength());

            // 10. prompts/get: cierre-mensual-iva
            var promptRes = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 11,
                method = "prompts/get",
                @params = new
                {
                    name = "cierre-mensual-iva",
                    arguments = new
                    {
                        rutaDirectorio = baseFixturesDir,
                        rfcContribuyente = "URE180429TM6",
                        periodo = "2026-11"
                    }
                }
            });
            var promptText = promptRes.RootElement.GetProperty("result").GetProperty("messages")[0]
                .GetProperty("content").GetProperty("text").GetString()!;
            Assert.Contains("auditar_carpeta_cfdi", promptText, StringComparison.Ordinal);
            Assert.Contains("conciliar_ppd_complementos", promptText, StringComparison.Ordinal);
            Assert.Contains("verificar_estatus_sat", promptText, StringComparison.Ordinal);
            Assert.Contains("URE180429TM6", promptText, StringComparison.Ordinal);

            // 11. Verificación de guardrail Path Traversal vía MCP
            var traversalCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 12,
                method = "tools/call",
                @params = new
                {
                    name = "validar_coherencia_fiscal",
                    arguments = new { rutaArchivoXml = "/etc/passwd" }
                }
            });
            var isError = traversalCall.RootElement.TryGetProperty("error", out _)
                || (traversalCall.RootElement.TryGetProperty("result", out var resEl)
                    && resEl.TryGetProperty("isError", out var isErrEl)
                    && isErrEl.GetBoolean());
            Assert.True(isError, "El intento de Path Traversal hacia /etc/passwd debe devolverse como error MCP.");
        }
        finally
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(5000))
            {
                process.Kill(entireProcessTree: true);
            }

            serverCts.Cancel();
            listener.Stop();
            await Task.WhenAll(stderrTask, mockServerTask);
        }

        // Los logs deben haber ido a stderr (no vacíos) mientras todas las líneas de stdout fueron JSON-RPC válido,
        // y appsettings.json debe haberse cargado desde AppContext.BaseDirectory (suprimiendo logs Info de HttpClient/Polly).
        Assert.NotEmpty(stderrLines);
        Assert.DoesNotContain(stderrLines, static line => line.Contains("info: System.Net.Http.HttpClient", StringComparison.Ordinal));
        Assert.DoesNotContain(stderrLines, static line => line.Contains("info: Polly", StringComparison.Ordinal));
    }

    private static async Task<JsonDocument> SendRpcAsync(Process process, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        await process.StandardInput.WriteLineAsync(json);
        await process.StandardInput.FlushAsync();

        var responseLine = await process.StandardOutput.ReadLineAsync()
            .WaitAsync(TimeSpan.FromSeconds(15));

        Assert.False(string.IsNullOrWhiteSpace(responseLine), "El servidor MCP devolvió una línea vacía en stdout.");

        // Si cualquier log hubiera contaminado stdout, JsonDocument.Parse fallaría aquí inmediatamente.
        return JsonDocument.Parse(responseLine!);
    }

    private static async Task SendNotificationAsync(Process process, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        await process.StandardInput.WriteLineAsync(json);
        await process.StandardInput.FlushAsync();
    }

    private static string ExtractToolText(JsonDocument rpcResponse)
    {
        var result = rpcResponse.RootElement.GetProperty("result");
        if (result.TryGetProperty("isError", out var isErr) && isErr.GetBoolean())
        {
            var errText = result.GetProperty("content")[0].GetProperty("text").GetString();
            Assert.Fail($"La herramienta MCP devolvió isError=true: {errText}");
        }

        return result.GetProperty("content")[0].GetProperty("text").GetString()!;
    }

    private static int GetFreeTcpPort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        return ((IPEndPoint)tcp.LocalEndpoint).Port;
    }
}
