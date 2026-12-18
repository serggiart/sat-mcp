using System.Diagnostics;
using System.Globalization;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.UseCases;

/// <summary>
/// Caso de uso de Sprint 2/3: valida parámetros fiscales, construye la expresión impresa estándar
/// del SAT y delega la consulta SOAP síncrona a <see cref="ISatConsultaClient"/> (con soporte opcional
/// de coordinador TTL/concurrencia y auditoría por lote).
/// </summary>
public sealed class VerificarEstatusSatUseCase(
    ISatConsultaClient satConsultaClient,
    ISatEstatusCoordinator? coordinator = null,
    IDirectoryAccessGuard? directoryAccessGuard = null,
    ICfdiFileReader? fileReader = null,
    ICfdiParser? parser = null)
{
    public Task<EstatusSatResultado> EjecutarAsync(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(uuid) || !Guid.TryParse(uuid.Trim(), out var parsedGuid))
        {
            throw new ArgumentException(
                $"El UUID proporcionado no tiene un formato válido (36 caracteres): '{uuid}'.",
                nameof(uuid));
        }

        var normalizedUuid = parsedGuid.ToString("D").ToUpperInvariant();
        var normalizedEmisor = NormalizeAndValidateRfc(rfcEmisor, nameof(rfcEmisor));
        var normalizedReceptor = NormalizeAndValidateRfc(rfcReceptor, nameof(rfcReceptor));

        if (total < 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(total),
                total,
                "El monto total del comprobante no puede ser negativo.");
        }

        var expresionImpresa = ConstruirExpresionImpresa(
            normalizedEmisor,
            normalizedReceptor,
            total,
            normalizedUuid);

        return coordinator is not null
            ? coordinator.ConsultarConControlAsync(
                normalizedUuid,
                normalizedEmisor,
                normalizedReceptor,
                total,
                expresionImpresa,
                satConsultaClient,
                cancellationToken)
            : satConsultaClient.ConsultarEstatusAsync(
                normalizedUuid,
                normalizedEmisor,
                normalizedReceptor,
                total,
                expresionImpresa,
                cancellationToken);
    }

    /// <summary>
    /// Escanea un directorio, archivo .zip o archivo .xml autorizado, extrae los CFDIs válidos,
    /// deduplica por (Uuid, Total, RfcEmisor, RfcReceptor) y consulta su estatus ante el SAT
    /// respetando el control de concurrencia y caché TTL cuando hay <see cref="ISatEstatusCoordinator"/>.
    /// </summary>
    public async Task<EstatusSatLoteResultado> EjecutarLoteAsync(
        string rutaObjetivo,
        bool incluirSubcarpetas = true,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rutaObjetivo))
        {
            throw new ArgumentException("La ruta del archivo, ZIP o directorio no puede estar vacía.", nameof(rutaObjetivo));
        }

        var guard = directoryAccessGuard ?? throw new InvalidOperationException(
            "No se configuró IDirectoryAccessGuard para verificar lotes de CFDIs.");
        var cfdiParser = parser ?? throw new InvalidOperationException(
            "No se configuró ICfdiParser para verificar lotes de CFDIs.");

        var sw = Stopwatch.StartNew();
        var erroresLectura = new List<ArchivoCfdiError>();
        var clavesVistas = new HashSet<ConsultaLoteKey>();
        var consultasUnicas = new List<ConsultaLoteKey>();
        var totalComprobantesEvaluados = 0;

        void ProcesarXmlStream(string archivo, Stream stream)
        {
            totalComprobantesEvaluados++;
            var parseResult = cfdiParser.Parse(stream, archivo);
            if (!parseResult.EsExitoso || parseResult.Comprobante is null)
            {
                erroresLectura.Add(parseResult.Error ?? new ArchivoCfdiError(
                    archivo,
                    "ERROR_LECTURA_XML",
                    "No se pudo parsear el archivo XML como CFDI."));
                return;
            }

            var cfdi = parseResult.Comprobante;
            if (!cfdi.TieneTimbreFiscal || !Guid.TryParse(cfdi.Uuid!.Trim(), out var parsedGuid))
            {
                erroresLectura.Add(new ArchivoCfdiError(
                    archivo,
                    !cfdi.TieneTimbreFiscal ? "SIN_TIMBRE_FISCAL" : "UUID_INVALIDO",
                    "El comprobante no contiene un UUID válido en tfd:TimbreFiscalDigital para consulta SAT."));
                return;
            }

            var rfcEmisor = cfdi.Emisor.Rfc.Trim().ToUpperInvariant();
            var rfcReceptor = cfdi.Receptor.Rfc.Trim().ToUpperInvariant();
            if (rfcEmisor.Length is not (12 or 13) || rfcReceptor.Length is not (12 or 13))
            {
                erroresLectura.Add(new ArchivoCfdiError(
                    archivo,
                    "RFC_INVALIDO",
                    $"RFC emisor ('{rfcEmisor}') o receptor ('{rfcReceptor}') no cumple longitud de 12 o 13 caracteres."));
                return;
            }

            if (cfdi.Total < 0m)
            {
                erroresLectura.Add(new ArchivoCfdiError(
                    archivo,
                    "MONTO_NEGATIVO",
                    $"El comprobante registra Total negativo ({cfdi.Total:0.00})."));
                return;
            }

            var key = new ConsultaLoteKey(
                parsedGuid.ToString("D").ToUpperInvariant(),
                cfdi.Total,
                rfcEmisor,
                rfcReceptor);

            if (clavesVistas.Add(key))
            {
                consultasUnicas.Add(key);
            }
        }

        void RegistrarErrorLectura(ArchivoCfdiError error)
        {
            totalComprobantesEvaluados++;
            erroresLectura.Add(error);
        }

        string rutaNormalizada;
        try
        {
            rutaNormalizada = guard.ValidateAndNormalizeDirectory(rutaObjetivo);
            var reader = fileReader ?? throw new InvalidOperationException(
                "No se configuró ICfdiFileReader para verificar directorios o archivos ZIP.");

            reader.EnumerateXmlSources(
                rutaNormalizada,
                incluirSubcarpetas,
                onXmlStream: ProcesarXmlStream,
                onError: RegistrarErrorLectura,
                cancellationToken: cancellationToken);
        }
        catch (DirectoryNotFoundException)
        {
            rutaNormalizada = guard.ValidateAndNormalizeFile(rutaObjetivo);
            var ext = Path.GetExtension(rutaNormalizada);

            if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var reader = fileReader ?? throw new InvalidOperationException(
                    "No se configuró ICfdiFileReader para verificar directorios o archivos ZIP.");

                reader.EnumerateZipXmlSources(
                    rutaNormalizada,
                    onXmlStream: ProcesarXmlStream,
                    onError: RegistrarErrorLectura,
                    cancellationToken: cancellationToken);
            }
            else if (ext.Equals(".xml", StringComparison.OrdinalIgnoreCase))
            {
                using var stream = new FileStream(
                    rutaNormalizada,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 16_384,
                    FileOptions.SequentialScan);

                ProcesarXmlStream(rutaNormalizada, stream);
            }
            else
            {
                throw new ArgumentException(
                    $"Formato no soportado '{ext}'. Proporcione un archivo .xml, un archivo .zip o un directorio autorizado.",
                    nameof(rutaObjetivo));
            }
        }

        var tareas = consultasUnicas.Select(k =>
        {
            var expr = ConstruirExpresionImpresa(k.RfcEmisor, k.RfcReceptor, k.Total, k.Uuid);
            return coordinator is not null
                ? coordinator.ConsultarConControlAsync(
                    k.Uuid,
                    k.RfcEmisor,
                    k.RfcReceptor,
                    k.Total,
                    expr,
                    satConsultaClient,
                    cancellationToken)
                : satConsultaClient.ConsultarEstatusAsync(
                    k.Uuid,
                    k.RfcEmisor,
                    k.RfcReceptor,
                    k.Total,
                    expr,
                    cancellationToken);
        }).ToArray();

        var resultados = tareas.Length == 0
            ? []
            : await Task.WhenAll(tareas).ConfigureAwait(false);

        sw.Stop();

        var desdeCache = 0;
        var vigentes = 0;
        var cancelados = 0;
        var noEncontrados = 0;
        var erroresConsulta = 0;
        var alertasEfos = 0;

        foreach (var r in resultados)
        {
            if (r.DesdeCache)
            {
                desdeCache++;
            }

            if (!r.ConsultaExitosa)
            {
                erroresConsulta++;
                continue;
            }

            if (r.EsVigente)
            {
                vigentes++;
            }
            else if (r.EsCancelado)
            {
                cancelados++;
            }
            else if (string.Equals(r.Estado, "No Encontrado", StringComparison.OrdinalIgnoreCase))
            {
                noEncontrados++;
            }

            if (!string.IsNullOrWhiteSpace(r.ValidacionEfos))
            {
                var efos = r.ValidacionEfos.Trim();
                if (!string.Equals(efos, "200", StringComparison.Ordinal) &&
                    !string.Equals(efos, "201", StringComparison.Ordinal))
                {
                    alertasEfos++;
                }
            }
        }

        return new EstatusSatLoteResultado(
            RutaValidada: rutaNormalizada,
            TotalComprobantesEvaluados: totalComprobantesEvaluados,
            TotalConsultasUnicas: consultasUnicas.Count,
            TotalConsultasDesdeCache: desdeCache,
            TotalVigentes: vigentes,
            TotalCancelados: cancelados,
            TotalNoEncontrados: noEncontrados,
            TotalErroresConsulta: erroresConsulta,
            TotalAlertasEfos: alertasEfos,
            TiempoProcesamientoMs: sw.ElapsedMilliseconds,
            Resultados: resultados,
            ErroresLectura: erroresLectura);
    }

    /// <summary>
    /// Construye la expresión impresa estándar SAT (<c>?re=...&amp;rr=...&amp;tt=...&amp;id=...</c>).
    /// Si un RFC contiene el carácter '&amp;', se escapa a '&amp;amp;' para preservar el delimitador
    /// de parámetros conforme a las reglas del servicio WCF del SAT.
    /// </summary>
    public static string ConstruirExpresionImpresa(
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string uuid)
    {
        var re = rfcEmisor.Trim().ToUpperInvariant().Replace("&", "&amp;", StringComparison.Ordinal);
        var rr = rfcReceptor.Trim().ToUpperInvariant().Replace("&", "&amp;", StringComparison.Ordinal);
        var tt = FormatearTotalSat(total);
        var id = uuid.Trim().ToUpperInvariant();

        return $"?re={re}&rr={rr}&tt={tt}&id={id}";
    }

    /// <summary>
    /// Formatea el total decimal con <see cref="CultureInfo.InvariantCulture"/> (hasta 6 decimales,
    /// sin notación científica). Si es cero devuelve "0".
    /// </summary>
    public static string FormatearTotalSat(decimal total)
    {
        if (total == 0m)
        {
            return "0";
        }

        return total.ToString("0.00####", CultureInfo.InvariantCulture);
    }

    private static string NormalizeAndValidateRfc(string rfc, string paramName)
    {
        if (string.IsNullOrWhiteSpace(rfc))
        {
            throw new ArgumentException("El RFC no puede estar vacío.", paramName);
        }

        var normalized = rfc.Trim().ToUpperInvariant();
        if (normalized.Length is < 12 or > 13)
        {
            throw new ArgumentException(
                $"El RFC '{normalized}' debe tener 12 (Persona Moral) o 13 (Persona Física) caracteres.",
                paramName);
        }

        return normalized;
    }

    private readonly record struct ConsultaLoteKey(
        string Uuid,
        decimal Total,
        string RfcEmisor,
        string RfcReceptor);
}
