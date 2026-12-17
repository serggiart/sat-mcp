using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using SATPort.Mcp.Application.UseCases;

namespace SATPort.Mcp.Server.Stdio.Tools;

[McpServerToolType]
public sealed class CfdiAuditTools(
    AuditarCarpetaCfdiUseCase auditarCarpetaUseCase,
    ILogger<CfdiAuditTools> logger)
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
            rfcContribuyente ?? "(todos)");

        try
        {
            var resultado = auditarCarpetaUseCase.Ejecutar(
                rutaDirectorio: rutaDirectorio,
                incluirSubcarpetas: incluirSubcarpetas,
                rfcContribuyente: rfcContribuyente,
                cancellationToken: cancellationToken);

            logger.LogInformation(
                "Auditoría completada en {ElapsedMs} ms: {Escaneados} archivos, {Validos} CFDI 4.0 válidos, {Errores} incidencias.",
                resultado.TiempoProcesamientoMs,
                resultado.TotalArchivosEscaneados,
                resultado.TotalValidosCfdi40,
                resultado.TotalErroresEstructurales);

            return JsonSerializer.Serialize(resultado, JsonOptions);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or FileNotFoundException or ArgumentException)
        {
            logger.LogWarning("Auditoría CFDI rechazada para '{Directorio}': {Mensaje}", rutaDirectorio, ex.Message);
            throw new McpException(ex.Message, ex);
        }
    }
}
