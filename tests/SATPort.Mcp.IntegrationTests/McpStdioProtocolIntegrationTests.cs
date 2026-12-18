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

        var tempCsvDir = Path.Combine(Path.GetTempPath(), $"satport-int-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCsvDir);

        var csv69BPath = Path.Combine(tempCsvDir, "Listado_69B_Sintetico.csv");
        File.WriteAllText(csv69BPath, """
            "Listado SAT Sintético Art. 69-B"
            RFC,Nombre del Contribuyente,Situación del contribuyente,Oficio Definitivos
            EKU9003173C9,EMISOR PRUEBA SINTETICO SA,Definitivo,500-05-2026-001
            """, Encoding.UTF8);

        var csv69Path = Path.Combine(tempCsvDir, "Listado_69_Sintetico.csv");
        File.WriteAllText(csv69Path, """
            RFC,RAZON SOCIAL,SUPUESTO,FECHA PUBLICACION
            URE180429TM6,RECEPTOR PRUEBA SINTETICO SA,No localizado,2026-08-01
            """, Encoding.UTF8);

        // Servidor HTTP local mock de ConsultaCFDIService.svc para probar verificar_estatus_sat sin depender de internet
        var freePort = GetFreeTcpPort();
        var mockEndpoint = $"http://127.0.0.1:{freePort}/ConsultaCFDIService.svc";
        using var listener = StartMockSoapServer(freePort, out var serverCts, out var mockServerTask);

        var allowedDirs = $"{baseFixturesDir}{Path.PathSeparator}{auditCasesDir}{Path.PathSeparator}{tempCsvDir}";
        using var process = StartStdioServer(allowedDirs, mockEndpoint, pseudonymize: false);
        var stderrLines = new List<string>();
        var stderrTask = ReadStderrAsync(process, stderrLines);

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
            Assert.Equal("0.3.0", serverInfo.GetProperty("version").GetString());

            // notifications/initialized
            await SendNotificationAsync(process, new { jsonrpc = "2.0", method = "notifications/initialized" });

            // 2. tools/list -> exactamente 6 herramientas
            var toolsResp = await SendRpcAsync(process, new { jsonrpc = "2.0", id = 2, method = "tools/list", @params = new { } });
            var toolNames = toolsResp.RootElement.GetProperty("result").GetProperty("tools")
                .EnumerateArray()
                .Select(static t => t.GetProperty("name").GetString()!)
                .OrderBy(static n => n, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(
                [
                    "auditar_carpeta_cfdi",
                    "conciliar_ppd_complementos",
                    "cruzar_listas_sat",
                    "validar_coherencia_fiscal",
                    "verificar_estatus_sat",
                    "verificar_estatus_sat_lote"
                ],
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

            // 9. tools/call: verificar_estatus_sat_lote (reutiliza caché TTL de la consulta anterior)
            var satLoteCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 9,
                method = "tools/call",
                @params = new
                {
                    name = "verificar_estatus_sat_lote",
                    arguments = new { rutaObjetivo = baseFixturesDir, incluirSubcarpetas = true }
                }
            });
            var satLoteJson = ExtractToolText(satLoteCall);
            using var satLoteDoc = JsonDocument.Parse(satLoteJson);
            Assert.Equal(5, satLoteDoc.RootElement.GetProperty("totalComprobantesEvaluados").GetInt32());
            Assert.Equal(5, satLoteDoc.RootElement.GetProperty("totalConsultasUnicas").GetInt32());
            Assert.Equal(1, satLoteDoc.RootElement.GetProperty("totalConsultasDesdeCache").GetInt32());
            Assert.Equal(5, satLoteDoc.RootElement.GetProperty("totalVigentes").GetInt32());

            // 10. tools/call: cruzar_listas_sat (Art. 69-B y Art. 69 sintéticos)
            var listasCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 10,
                method = "tools/call",
                @params = new
                {
                    name = "cruzar_listas_sat",
                    arguments = new
                    {
                        rutaOrigenCfdi = baseFixturesDir,
                        rutaCsvArt69B = csv69BPath,
                        rutaCsvArt69 = csv69Path,
                        incluirSubcarpetas = true
                    }
                }
            });
            var listasJson = ExtractToolText(listasCall);
            using var listasDoc = JsonDocument.Parse(listasJson);
            Assert.Equal(1, listasDoc.RootElement.GetProperty("totalRegistrosArt69BCargados").GetInt32());
            Assert.Equal(1, listasDoc.RootElement.GetProperty("totalRegistrosArt69Cargados").GetInt32());
            Assert.Equal(2, listasDoc.RootElement.GetProperty("totalCoincidencias").GetInt32());
            Assert.Equal(1, listasDoc.RootElement.GetProperty("totalAlertasCriticas").GetInt32());
            Assert.Equal(1, listasDoc.RootElement.GetProperty("totalAlertasAltas").GetInt32());

            // 11. resources/read: ambos catálogos
            var regRes = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 11,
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
                id = 12,
                method = "resources/read",
                @params = new { uri = "sat://catalogos/motivos-cancelacion" }
            });
            var motText = motRes.RootElement.GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;
            using var motDoc = JsonDocument.Parse(motText);
            Assert.Equal(4, motDoc.RootElement.GetProperty("motivos").GetArrayLength());

            // 12. prompts/get: cierre-mensual-iva
            var promptRes = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 13,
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

            // 13. Verificación de guardrail Path Traversal vía MCP
            var traversalCall = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 14,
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
            await ShutdownAsync(process, serverCts, listener, stderrTask, mockServerTask);
            if (Directory.Exists(tempCsvDir))
            {
                Directory.Delete(tempCsvDir, recursive: true);
            }
        }

        // Los logs deben haber ido a stderr (no vacíos) mientras todas las líneas de stdout fueron JSON-RPC válido,
        // y appsettings.json debe haberse cargado desde AppContext.BaseDirectory (suprimiendo logs Info de HttpClient/Polly).
        Assert.NotEmpty(stderrLines);
        Assert.DoesNotContain(stderrLines, static line => line.Contains("info: System.Net.Http.HttpClient", StringComparison.Ordinal));
        Assert.DoesNotContain(stderrLines, static line => line.Contains("info: Polly", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StdioServer_ConPseudonymizeHabilitado_CeroRfcsONombresCrudosEnRespuestasJson()
    {
        const string rfcEmisor = "EKU9003173C9";
        const string rfcReceptorPm = "URE180429TM6";
        const string rfcReceptorPf = "GODE561231GR8";
        const string nombreSensible = "CONSTRUCTORA SINTETICA FANTASMA SA DE CV";
        const string uuid1 = "AAAAAAAA-1111-4111-8111-111111111111";
        const string uuid2 = "BBBBBBBB-2222-4222-8222-222222222222";

        var tempDir = Path.Combine(Path.GetTempPath(), $"satport-int-pseudo-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        var ppdXmlPath = Path.Combine(tempDir, "ppd.xml");
        File.WriteAllText(ppdXmlPath, $"""
            <?xml version="1.0" encoding="utf-8"?>
            <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" Version="4.0" Fecha="2026-11-15T10:00:00" FormaPago="99" MetodoPago="PPD" Moneda="MXN" SubTotal="1000.00" Total="1160.00" TipoDeComprobante="I" Exportacion="01" LugarExpedicion="64000">
              <cfdi:Emisor Rfc="{rfcEmisor}" Nombre="{nombreSensible}" RegimenFiscal="601"/>
              <cfdi:Receptor Rfc="{rfcReceptorPm}" Nombre="RECEPTOR SINTETICO" DomicilioFiscalReceptor="64000" RegimenFiscalReceptor="601" UsoCFDI="G03"/>
              <cfdi:Complemento>
                <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="{uuid1}" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
              </cfdi:Complemento>
            </cfdi:Comprobante>
            """, Encoding.UTF8);

        var pfXmlPath = Path.Combine(tempDir, "pf_detalle.xml");
        File.WriteAllText(pfXmlPath, $"""
            <?xml version="1.0" encoding="utf-8"?>
            <cfdi:Comprobante xmlns:cfdi="http://www.sat.gob.mx/cfd/4" Version="4.0" Fecha="2026-11-15T10:00:00" FormaPago="03" MetodoPago="PUE" Moneda="MXN" SubTotal="500.00" Total="580.00" TipoDeComprobante="I" Exportacion="01" LugarExpedicion="64000">
              <cfdi:Emisor Rfc="{rfcEmisor}" Nombre="{nombreSensible}" RegimenFiscal="601"/>
              <cfdi:Receptor Rfc="{rfcReceptorPf}" Nombre="PERSONA FISICA SINTETICA" DomicilioFiscalReceptor="64000" RegimenFiscalReceptor="601" UsoCFDI="G03"/>
              <cfdi:Complemento>
                <tfd:TimbreFiscalDigital xmlns:tfd="http://www.sat.gob.mx/TimbreFiscalDigital" Version="1.1" UUID="{uuid2}" FechaTimbrado="2026-11-15T10:05:00" RfcProvCertif="SAT970701NN3" SelloCFD="ABC" NoCertificadoSAT="00001000000504465028" SelloSAT="XYZ"/>
              </cfdi:Complemento>
            </cfdi:Comprobante>
            """, Encoding.UTF8);

        var csv69BPath = Path.Combine(tempDir, "art69b.csv");
        File.WriteAllText(csv69BPath, $"RFC,Nombre del Contribuyente,Situación del contribuyente,Oficio Definitivos\n{rfcEmisor},{nombreSensible},Definitivo,OF-777\n", Encoding.UTF8);

        var freePort = GetFreeTcpPort();
        var mockEndpoint = $"http://127.0.0.1:{freePort}/ConsultaCFDIService.svc";
        using var listener = StartMockSoapServer(freePort, out var serverCts, out var mockServerTask);
        using var process = StartStdioServer(tempDir, mockEndpoint, pseudonymize: true);
        var stderrLines = new List<string>();
        var stderrTask = ReadStderrAsync(process, stderrLines);

        try
        {
            _ = await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "initialize",
                @params = new
                {
                    protocolVersion = "2024-11-05",
                    capabilities = new { },
                    clientInfo = new { name = "pseudo-integration-test", version = "1.0.0" }
                }
            });
            await SendNotificationAsync(process, new { jsonrpc = "2.0", method = "notifications/initialized" });

            var auditJson = ExtractToolText(await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 2,
                method = "tools/call",
                @params = new { name = "auditar_carpeta_cfdi", arguments = new { rutaDirectorio = tempDir, rfcContribuyente = rfcEmisor } }
            }));

            var ppdJson = ExtractToolText(await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 3,
                method = "tools/call",
                @params = new { name = "conciliar_ppd_complementos", arguments = new { rutaDirectorio = tempDir, rfcReceptor = rfcReceptorPm } }
            }));

            var cohJson = ExtractToolText(await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 4,
                method = "tools/call",
                @params = new { name = "validar_coherencia_fiscal", arguments = new { rutaArchivoXml = pfXmlPath } }
            }));

            var satJson = ExtractToolText(await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 5,
                method = "tools/call",
                @params = new
                {
                    name = "verificar_estatus_sat",
                    arguments = new { uuid = uuid1, rfcEmisor, rfcReceptor = rfcReceptorPm, total = 1160.00m }
                }
            }));

            var satLoteJson = ExtractToolText(await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 6,
                method = "tools/call",
                @params = new { name = "verificar_estatus_sat_lote", arguments = new { rutaObjetivo = tempDir } }
            }));

            var listasJson = ExtractToolText(await SendRpcAsync(process, new
            {
                jsonrpc = "2.0",
                id = 7,
                method = "tools/call",
                @params = new { name = "cruzar_listas_sat", arguments = new { rutaOrigenCfdi = tempDir, rutaCsvArt69B = csv69BPath } }
            }));

            var responses = new[] { auditJson, ppdJson, cohJson, satJson, satLoteJson, listasJson };
            foreach (var json in responses)
            {
                Assert.DoesNotContain(rfcEmisor, json, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(rfcReceptorPm, json, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(rfcReceptorPf, json, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(nombreSensible, json, StringComparison.OrdinalIgnoreCase);
            }

            // Correlación determinista dentro de la sesión: mismo RFC_PM_... en auditar, verificar_estatus_sat (expresionImpresa) y cruzar_listas_sat
            using var auditDoc = JsonDocument.Parse(auditJson);
            var pseudoEmisor = auditDoc.RootElement.GetProperty("rfcContribuyenteFiltrado").GetString()!;
            Assert.StartsWith("RFC_PM_", pseudoEmisor, StringComparison.Ordinal);

            using var satDoc = JsonDocument.Parse(satJson);
            var expresion = satDoc.RootElement.GetProperty("expresionImpresa").GetString()!;
            Assert.Contains($"?re={pseudoEmisor}&rr=RFC_PM_", expresion, StringComparison.Ordinal);

            using var cohDoc = JsonDocument.Parse(cohJson);
            var detalleCoh = cohDoc.RootElement.GetProperty("hallazgos")[0].GetProperty("detalle").GetString()!;
            Assert.Contains("RFC_PF_", detalleCoh, StringComparison.Ordinal);

            using var listasDoc = JsonDocument.Parse(listasJson);
            var match = listasDoc.RootElement.GetProperty("coincidencias")[0];
            Assert.Equal(pseudoEmisor, match.GetProperty("rfc").GetString());
            Assert.StartsWith("ENTIDAD_", match.GetProperty("nombreEnLista").GetString(), StringComparison.Ordinal);
        }
        finally
        {
            await ShutdownAsync(process, serverCts, listener, stderrTask, mockServerTask);
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static HttpListener StartMockSoapServer(int freePort, out CancellationTokenSource serverCts, out Task mockServerTask)
    {
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{freePort}/");
        listener.Start();

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        serverCts = cts;
        mockServerTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    var ctx = await listener.GetContextAsync().WaitAsync(cts.Token);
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
                    await ctx.Response.OutputStream.WriteAsync(bytes, cts.Token);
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
        }, cts.Token);

        return listener;
    }

    private static Process StartStdioServer(string allowedDirectories, string mockEndpoint, bool pseudonymize)
    {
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

        psi.Environment["SATPORT_ALLOWED_DIRECTORIES"] = allowedDirectories;
        psi.Environment["SATPORT_SAT_ENDPOINT"] = mockEndpoint;
        if (pseudonymize)
        {
            psi.Environment["SATPORT_PSEUDONYMIZE"] = "true";
        }
        psi.Environment["NO_PROXY"] = "127.0.0.1,localhost";
        psi.Environment["no_proxy"] = "127.0.0.1,localhost";
        psi.Environment.Remove("HTTP_PROXY");
        psi.Environment.Remove("http_proxy");
        psi.Environment.Remove("HTTPS_PROXY");
        psi.Environment.Remove("https_proxy");

        return Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar SATPort.Mcp.Server.Stdio.");
    }

    private static Task ReadStderrAsync(Process process, List<string> stderrLines) =>
        Task.Run(async () =>
        {
            while (await process.StandardError.ReadLineAsync() is { } errLine)
            {
                stderrLines.Add(errLine);
            }
        });

    private static async Task ShutdownAsync(
        Process process,
        CancellationTokenSource serverCts,
        HttpListener listener,
        Task stderrTask,
        Task mockServerTask)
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
