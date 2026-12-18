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
public sealed class SatListasTools(
    CruzarListasSatUseCase cruzarListasUseCase,
    ILogger<SatListasTools> logger,
    ISensitiveDataPseudonymizer? pseudonymizer = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [McpServerTool(
        Name = "cruzar_listas_sat",
        Title = "Cruzar RFCs contra Listas Oficiales SAT (Art. 69-B y Art. 69)",
        ReadOnly = true,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Cruza de forma local, determinista y sin red los RFCs extraídos de CFDIs autorizados (.xml, .zip o directorio) " +
        "y/o una lista explícita de RFCs contra archivos CSV oficiales de Datos Abiertos del SAT: " +
        "Art. 69-B CFF (EFOS Presuntos, Definitivos, Desvirtuados, Sentencia Favorable) y Art. 69 CFF " +
        "(No localizados, Firmes, Exigibles, Condonados, Cancelados, Sentencias).")]
    public string CruzarListasSat(
        [Description("Ruta opcional de un archivo .xml, .zip o directorio autorizado con CFDIs para extraer RFCs y calcular exposición.")]
        string? rutaOrigenCfdi = null,
        [Description("Ruta opcional del archivo CSV oficial del SAT Art. 69-B (EFOS) dentro de SATPORT_ALLOWED_DIRECTORIES.")]
        string? rutaCsvArt69B = null,
        [Description("Ruta opcional del archivo CSV oficial del SAT Art. 69 (Incumplidos) dentro de SATPORT_ALLOWED_DIRECTORIES.")]
        string? rutaCsvArt69 = null,
        [Description("Lista opcional de RFCs adicionales o directos a cruzar contra las listas del SAT.")]
        IReadOnlyList<string>? rfcsAConsultar = null,
        [Description("Si rutaOrigenCfdi es un directorio, recorre subcarpetas recursivamente. Por defecto true.")]
        bool incluirSubcarpetas = true,
        [Description("Lista opcional de múltiples archivos CSV oficiales del SAT Art. 69 (p. ej. Firmes.csv, No_localizados.csv, Exigibles.csv) para cruzar en una sola pasada.")]
        IReadOnlyList<string>? rutasCsvArt69 = null,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Iniciando cruce local de listas SAT (origenCfdi={Origen}, csv69B={Csv69B}, csv69={Csv69}, csv69Multi={Csv69Multi}, rfcsDirectos={Count})",
            rutaOrigenCfdi ?? "(ninguno)",
            rutaCsvArt69B ?? "(ninguno)",
            rutaCsvArt69 ?? "(ninguno)",
            rutasCsvArt69?.Count ?? 0,
            rfcsAConsultar?.Count ?? 0);

        try
        {
            var resultado = cruzarListasUseCase.Ejecutar(
                rutaOrigenCfdi: rutaOrigenCfdi,
                rutaCsvArt69B: rutaCsvArt69B,
                rutaCsvArt69: rutaCsvArt69,
                rfcsAConsultar: rfcsAConsultar,
                incluirSubcarpetas: incluirSubcarpetas,
                cancellationToken: cancellationToken,
                rutasCsvArt69: rutasCsvArt69);

            var scrubbed = McpResponseScrubber.Scrub(resultado, pseudonymizer, rfcsAConsultar);

            logger.LogInformation(
                "Cruce de listas SAT completado en {ElapsedMs} ms: {Rfcs} RFCs evaluados, {Coincidencias} coincidencias ({Criticas} críticas, {Altas} altas, {Medias} medias).",
                scrubbed.TiempoProcesamientoMs,
                scrubbed.TotalRfcsEvaluados,
                scrubbed.TotalCoincidencias,
                scrubbed.TotalAlertasCriticas,
                scrubbed.TotalAlertasAltas,
                scrubbed.TotalAlertasMedias);

            return JsonSerializer.Serialize(scrubbed, JsonOptions);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or FileNotFoundException or ArgumentException or InvalidDataException)
        {
            var msg = McpResponseScrubber.ScrubExceptionMessage(ex.Message, pseudonymizer, rfcsAConsultar?.ToArray() ?? []);
            logger.LogWarning("Cruce de listas SAT rechazado: {Mensaje}", msg);
            throw new McpException(msg, ex);
        }
    }
}
