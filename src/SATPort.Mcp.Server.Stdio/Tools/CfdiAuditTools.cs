using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Application.UseCases;
using SATPort.Mcp.Server.Stdio.Security;

namespace SATPort.Mcp.Server.Stdio.Tools;

[McpServerToolType]
public sealed class CfdiAuditTools(
    AuditarCarpetaCfdiUseCase auditarCarpetaUseCase,
    ILogger<CfdiAuditTools> logger,
    ISensitiveDataPseudonymizer? pseudonymizer = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [McpServerTool(
        Name = "auditar_carpeta_cfdi",
        Title = "Auditar Carpeta CFDI 4.0",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Escanea archivos .xml y .zip de comprobantes CFDI 4.0 (Anexo 20 SAT) dentro de un directorio autorizado. " +
        "Clasifica comprobantes por tipo (I=Ingreso, E=Egreso, P=Pago, N=Nómina, T=Traslado), valida versión 4.0, " +
        "extrae UUID, subtotal, descuento, total, IVA trasladado/retenido e ISR retenido con precisión decimal exacta, " +
        "detecta UUIDs duplicados y reporta archivos corruptos o intentos XXE.")]
    public string AuditarCarpetaCfdi(
        [Description("Ruta absoluta del directorio autorizado que contiene archivos .xml o .zip de CFDIs.")]
        string rutaDirectorio,
        [Description("Si es true, recorre también subcarpetas recursivamente. Por defecto true.")]
        bool incluirSubcarpetas = true,
        [Description("RFC opcional del contribuyente para filtrar únicamente comprobantes donde participe como Emisor o Receptor.")]
        string? rfcContribuyente = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Iniciando auditoría CFDI en '{Directorio}' (incluirSubcarpetas={Subcarpetas}, rfc={Rfc})",
            rutaDirectorio,
            incluirSubcarpetas,
            pseudonymizer?.PseudonymizeRfc(rfcContribuyente) ?? rfcContribuyente ?? "(todos)");

        try
        {
            var resultado = auditarCarpetaUseCase.Ejecutar(
                rutaDirectorio: rutaDirectorio,
                incluirSubcarpetas: incluirSubcarpetas,
                rfcContribuyente: rfcContribuyente,
                cancellationToken: cancellationToken);

            var scrubbed = McpResponseScrubber.Scrub(resultado, pseudonymizer, rfcContribuyente);

            logger.LogInformation(
                "Auditoría completada en {ElapsedMs} ms: {Escaneados} archivos, {Validos} CFDI 4.0 válidos, {Errores} incidencias.",
                scrubbed.TiempoProcesamientoMs,
                scrubbed.TotalArchivosEscaneados,
                scrubbed.TotalValidosCfdi40,
                scrubbed.TotalErroresEstructurales);

            return JsonSerializer.Serialize(scrubbed, JsonOptions);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or FileNotFoundException or ArgumentException)
        {
            var msg = McpResponseScrubber.ScrubExceptionMessage(ex.Message, pseudonymizer, rfcContribuyente);
            logger.LogWarning("Auditoría CFDI rechazada para '{Directorio}': {Mensaje}", rutaDirectorio, msg);
            throw new McpException(msg, ex);
        }
    }
}
