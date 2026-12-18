using System.Diagnostics;
using System.Globalization;
using System.Text;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.UseCases;

/// <summary>
/// Caso de uso de Sprint 3: cruza determinísticamente RFCs provenientes de CFDIs locales (.xml/.zip/directorio)
/// o de una lista explícita contra archivos CSV oficiales de Datos Abiertos del SAT
/// (Art. 69-B EFOS y Art. 69 Incumplidos).
/// </summary>
public sealed class CruzarListasSatUseCase(
    IDirectoryAccessGuard directoryAccessGuard,
    ICfdiFileReader fileReader,
    ICfdiParser parser,
    ISatListasNegrasReader listasReader)
{
    private const string RfcGenericoNacional = "XAXX010101000";
    private const string RfcGenericoExtranjero = "XEXX010101000";

    public CruceListasSatResultado Ejecutar(
        string? rutaOrigenCfdi = null,
        string? rutaCsvArt69B = null,
        string? rutaCsvArt69 = null,
        IReadOnlyList<string>? rfcsAConsultar = null,
        bool incluirSubcarpetas = true,
        CancellationToken cancellationToken = default,
        IReadOnlyList<string>? rutasCsvArt69 = null)
    {
        var csv69Raw = new List<string>();
        if (!string.IsNullOrWhiteSpace(rutaCsvArt69))
        {
            csv69Raw.Add(rutaCsvArt69.Trim());
        }

        if (rutasCsvArt69 is not null)
        {
            foreach (var raw in rutasCsvArt69)
            {
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    csv69Raw.Add(raw.Trim());
                }
            }
        }

        var tieneCsv69B = !string.IsNullOrWhiteSpace(rutaCsvArt69B);
        var tieneCsv69 = csv69Raw.Count > 0;
        if (!tieneCsv69B && !tieneCsv69)
        {
            throw new ArgumentException(
                "Debe proporcionar al menos una ruta de archivo CSV oficial del SAT (rutaCsvArt69B, rutaCsvArt69 o rutasCsvArt69).");
        }

        var tieneOrigenCfdi = !string.IsNullOrWhiteSpace(rutaOrigenCfdi);
        var rfcsDirectos = rfcsAConsultar?
            .Where(static r => !string.IsNullOrWhiteSpace(r))
            .Select(static r => r.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];

        if (!tieneOrigenCfdi && rfcsDirectos.Length == 0)
        {
            throw new ArgumentException(
                "Debe proporcionar al menos una fuente de RFCs: rutaOrigenCfdi o rfcsAConsultar.");
        }

        var startTimestamp = Stopwatch.GetTimestamp();

        string? normalizedCsv69B = null;
        IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69B>> dict69B =
            new Dictionary<string, IReadOnlyList<RegistroArt69B>>(StringComparer.OrdinalIgnoreCase);
        var totalRegistros69B = 0;

        if (tieneCsv69B)
        {
            normalizedCsv69B = directoryAccessGuard.ValidateAndNormalizeFile(rutaCsvArt69B!);
            dict69B = listasReader.LeerArt69B(normalizedCsv69B, cancellationToken);
            totalRegistros69B = dict69B.Values.Sum(static lista => lista.Count);
        }

        var normalizedCsv69List = new List<string>();
        var mergedDict69 = new Dictionary<string, List<RegistroArt69>>(StringComparer.OrdinalIgnoreCase);
        var totalRegistros69 = 0;

        if (tieneCsv69)
        {
            var seenPaths = new HashSet<string>(
                OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

            foreach (var rawPath in csv69Raw)
            {
                var normalizedPath = directoryAccessGuard.ValidateAndNormalizeFile(rawPath);
                if (!seenPaths.Add(normalizedPath))
                {
                    continue;
                }

                normalizedCsv69List.Add(normalizedPath);
                var partial = listasReader.LeerArt69(normalizedPath, cancellationToken);
                foreach (var (rfc, registros) in partial)
                {
                    if (!mergedDict69.TryGetValue(rfc, out var bucket))
                    {
                        bucket = [];
                        mergedDict69[rfc] = bucket;
                    }

                    bucket.AddRange(registros);
                    totalRegistros69 += registros.Count;
                }
            }
        }

        string? normalizedCsv69 = normalizedCsv69List.Count > 0 ? normalizedCsv69List[0] : null;
        IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69>> dict69 =
            mergedDict69.ToDictionary(
                static kv => kv.Key,
                static kv => (IReadOnlyList<RegistroArt69>)kv.Value,
                StringComparer.OrdinalIgnoreCase);

        var rfcStats = new Dictionary<string, RfcExposicion>(StringComparer.OrdinalIgnoreCase);
        var erroresLectura = new List<ArchivoCfdiError>();
        string? normalizedOrigenCfdi = null;

        void RegistrarParticipacionCfdi(string rfc, string rol, string cfdiKey, string? uuid, decimal total)
        {
            if (string.IsNullOrWhiteSpace(rfc))
            {
                return;
            }

            var normalizedRfc = rfc.Trim().ToUpperInvariant();
            if (IsRfcGenerico(normalizedRfc))
            {
                return;
            }

            if (!rfcStats.TryGetValue(normalizedRfc, out var stats))
            {
                stats = new RfcExposicion();
                rfcStats[normalizedRfc] = stats;
            }

            stats.Roles.Add(rol);
            if (stats.CfdisUnicos.Add(cfdiKey))
            {
                stats.CantidadCfdis++;
                stats.MontoTotalExpuesto += total;
            }

            if (!string.IsNullOrWhiteSpace(uuid))
            {
                stats.Uuids.Add(uuid.Trim().ToUpperInvariant());
            }
        }

        void ProcesarXmlStream(string archivo, Stream stream)
        {
            var parseResult = parser.Parse(stream, archivo);
            if (!parseResult.EsExitoso || parseResult.Comprobante is null)
            {
                erroresLectura.Add(parseResult.Error ?? new ArchivoCfdiError(
                    archivo,
                    "ERROR_LECTURA_XML",
                    "No se pudo parsear el archivo XML como CFDI."));
                return;
            }

            var cfdi = parseResult.Comprobante;
            var cfdiKey = cfdi.TieneTimbreFiscal
                ? $"UUID:{cfdi.Uuid!.Trim().ToUpperInvariant()}"
                : $"FILE:{archivo}";

            RegistrarParticipacionCfdi(cfdi.Emisor.Rfc, "Emisor", cfdiKey, cfdi.Uuid, cfdi.Total);
            RegistrarParticipacionCfdi(cfdi.Receptor.Rfc, "Receptor", cfdiKey, cfdi.Uuid, cfdi.Total);
        }

        if (tieneOrigenCfdi)
        {
            var target = rutaOrigenCfdi!.Trim();
            try
            {
                normalizedOrigenCfdi = directoryAccessGuard.ValidateAndNormalizeDirectory(target);
                fileReader.EnumerateXmlSources(
                    normalizedOrigenCfdi,
                    incluirSubcarpetas,
                    onXmlStream: ProcesarXmlStream,
                    onError: err => erroresLectura.Add(err),
                    cancellationToken: cancellationToken);
            }
            catch (DirectoryNotFoundException)
            {
                normalizedOrigenCfdi = directoryAccessGuard.ValidateAndNormalizeFile(target);
                var ext = Path.GetExtension(normalizedOrigenCfdi);

                if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    fileReader.EnumerateZipXmlSources(
                        normalizedOrigenCfdi,
                        onXmlStream: ProcesarXmlStream,
                        onError: err => erroresLectura.Add(err),
                        cancellationToken: cancellationToken);
                }
                else if (ext.Equals(".xml", StringComparison.OrdinalIgnoreCase))
                {
                    using var stream = new FileStream(
                        normalizedOrigenCfdi,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        bufferSize: 16_384,
                        FileOptions.SequentialScan);

                    ProcesarXmlStream(normalizedOrigenCfdi, stream);
                }
                else
                {
                    throw new ArgumentException(
                        $"Formato no soportado '{ext}'. Proporcione un archivo .xml, un archivo .zip o un directorio autorizado.",
                        nameof(rutaOrigenCfdi));
                }
            }
        }

        foreach (var rfc in rfcsDirectos)
        {
            if (!rfcStats.ContainsKey(rfc))
            {
                rfcStats[rfc] = new RfcExposicion();
            }
        }

        var coincidencias = new List<CoincidenciaListaSat>();
        var alertasCriticas = 0;
        var alertasAltas = 0;
        var alertasMedias = 0;
        var alertasInformativas = 0;

        foreach (var (rfc, stats) in rfcStats.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            var roles = stats.Roles.OrderBy(static r => r, StringComparer.Ordinal).ToArray();
            var uuids = stats.Uuids.OrderBy(static u => u, StringComparer.Ordinal).ToArray();

            if (dict69B.TryGetValue(rfc, out var registros69B))
            {
                foreach (var reg in registros69B)
                {
                    var (severidad, detalle) = ClasificarArt69B(reg);
                    IncrementarSeveridad(severidad, ref alertasCriticas, ref alertasAltas, ref alertasMedias, ref alertasInformativas);

                    coincidencias.Add(new CoincidenciaListaSat(
                        Rfc: rfc,
                        NombreEnLista: string.IsNullOrWhiteSpace(reg.NombreContribuyente) ? null : reg.NombreContribuyente,
                        FuenteLista: "ART_69B",
                        EstatusOSupuesto: reg.Situacion,
                        Severidad: severidad,
                        DetalleFiscal: detalle,
                        CantidadCfdisAsociados: stats.CantidadCfdis,
                        MontoTotalExpuesto: stats.MontoTotalExpuesto,
                        RolesEnCfdis: roles,
                        UuidsAsociados: uuids));
                }
            }

            if (dict69.TryGetValue(rfc, out var registros69))
            {
                foreach (var reg in registros69)
                {
                    var (severidad, detalle) = ClasificarArt69(reg);
                    IncrementarSeveridad(severidad, ref alertasCriticas, ref alertasAltas, ref alertasMedias, ref alertasInformativas);

                    coincidencias.Add(new CoincidenciaListaSat(
                        Rfc: rfc,
                        NombreEnLista: string.IsNullOrWhiteSpace(reg.RazonSocial) ? null : reg.RazonSocial,
                        FuenteLista: "ART_69",
                        EstatusOSupuesto: reg.Supuesto,
                        Severidad: severidad,
                        DetalleFiscal: detalle,
                        CantidadCfdisAsociados: stats.CantidadCfdis,
                        MontoTotalExpuesto: stats.MontoTotalExpuesto,
                        RolesEnCfdis: roles,
                        UuidsAsociados: uuids));
                }
            }
        }

        var ordenadas = coincidencias
            .OrderBy(static c => SeveridadRank(c.Severidad))
            .ThenBy(static c => c.Rfc, StringComparer.Ordinal)
            .ThenBy(static c => c.FuenteLista, StringComparer.Ordinal)
            .ToArray();

        var elapsedMs = (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

        return new CruceListasSatResultado(
            RutaOrigenCfdi: normalizedOrigenCfdi,
            RutaCsvArt69B: normalizedCsv69B,
            RutaCsvArt69: normalizedCsv69,
            TotalRegistrosArt69BCargados: totalRegistros69B,
            TotalRegistrosArt69Cargados: totalRegistros69,
            TotalRfcsEvaluados: rfcStats.Count,
            TotalCoincidencias: ordenadas.Length,
            TotalAlertasCriticas: alertasCriticas,
            TotalAlertasAltas: alertasAltas,
            TotalAlertasMedias: alertasMedias,
            TotalAlertasInformativas: alertasInformativas,
            TiempoProcesamientoMs: elapsedMs,
            Coincidencias: ordenadas,
            ErroresLectura: erroresLectura,
            RutasCsvArt69: normalizedCsv69List);
    }

    private static bool IsRfcGenerico(string rfc) =>
        string.Equals(rfc, RfcGenericoNacional, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(rfc, RfcGenericoExtranjero, StringComparison.OrdinalIgnoreCase);

    private static (string Severidad, string DetalleFiscal) ClasificarArt69B(RegistroArt69B reg)
    {
        var norm = FoldAndLower(reg.Situacion);
        if (norm.Contains("definitiv", StringComparison.Ordinal))
        {
            return ("CRITICA",
                $"EFOS Definitivo (Art. 69-B CFF): '{reg.Situacion}'. Operaciones sin efectos fiscales; riesgo de no deducibilidad ISR y no acreditamiento de IVA. Oficio definitivos: {reg.OficioDefinitivos ?? "N/D"}, DOF: {reg.PublicacionDofDefinitivos ?? "N/D"}.");
        }

        if (norm.Contains("presunt", StringComparison.Ordinal))
        {
            return ("ALTA",
                $"EFOS Presunto (Art. 69-B CFF): '{reg.Situacion}'. Riesgo fiscal alto pendiente de desvirtuar. Oficio presunción: {reg.OficioPresuncion ?? "N/D"}, DOF: {reg.PublicacionDofPresuntos ?? "N/D"}.");
        }

        if (norm.Contains("desvirtuad", StringComparison.Ordinal) ||
            norm.Contains("sentencia favorable", StringComparison.Ordinal) ||
            norm.Contains("favorable", StringComparison.Ordinal))
        {
            return ("INFO",
                $"Art. 69-B CFF con resolución '{reg.Situacion}': el contribuyente desvirtuó o obtuvo sentencia favorable ({reg.OficioDesvirtuados ?? reg.OficioSentenciaFavorable ?? "N/D"}).");
        }

        return ("MEDIA",
            $"Situación no catalogada en Art. 69-B ('{reg.Situacion}'): requiere verificación manual del estatus publicado por el SAT y documentación soporte.");
    }

    private static (string Severidad, string DetalleFiscal) ClasificarArt69(RegistroArt69 reg)
    {
        var norm = FoldAndLower(reg.Supuesto);
        if (norm.Contains("no localizado", StringComparison.Ordinal))
        {
            return ("ALTA",
                $"Art. 69 CFF - Contribuyente No Localizado ('{reg.Supuesto}'): riesgo de restricción temporal de CSD, improcedencia de deducciones/acreditamiento y revisión materialidad.");
        }

        if (norm.Contains("firme", StringComparison.Ordinal) ||
            norm.Contains("exigible", StringComparison.Ordinal) ||
            norm.Contains("sentencia", StringComparison.Ordinal))
        {
            return ("MEDIA",
                $"Art. 69 CFF - Crédito fiscal '{reg.Supuesto}': validar cumplimiento de obligaciones, opinión 32-D y materialidad de operaciones (Fecha publicación: {reg.FechaPublicacion ?? "N/D"}).");
        }

        if (norm.Contains("condonad", StringComparison.Ordinal) ||
            norm.Contains("cancelad", StringComparison.Ordinal))
        {
            return ("INFO",
                $"Art. 69 CFF - Registro histórico '{reg.Supuesto}' (Fecha publicación: {reg.FechaPublicacion ?? "N/D"}).");
        }

        return ("MEDIA",
            $"Supuesto Art. 69 CFF no catalogado ('{reg.Supuesto}'): requiere verificación manual en el listado oficial del SAT.");
    }

    private static void IncrementarSeveridad(
        string severidad,
        ref int criticas,
        ref int altas,
        ref int medias,
        ref int informativas)
    {
        switch (severidad)
        {
            case "CRITICA":
                criticas++;
                break;
            case "ALTA":
                altas++;
                break;
            case "MEDIA":
                medias++;
                break;
            default:
                informativas++;
                break;
        }
    }

    private static int SeveridadRank(string severidad) => severidad switch
    {
        "CRITICA" => 0,
        "ALTA" => 1,
        "MEDIA" => 2,
        _ => 3
    };

    private static string FoldAndLower(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalized = value.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private sealed class RfcExposicion
    {
        public int CantidadCfdis { get; set; }
        public decimal MontoTotalExpuesto { get; set; }
        public HashSet<string> Roles { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Uuids { get; } = new(StringComparer.Ordinal);
        public HashSet<string> CfdisUnicos { get; } = new(StringComparer.Ordinal);
    }
}
