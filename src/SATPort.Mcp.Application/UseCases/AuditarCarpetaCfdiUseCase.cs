using System.Diagnostics;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.UseCases;

/// <summary>
/// Caso de uso principal de Sprint 1: escanea directorios autorizados (.xml y .zip),
/// clasifica comprobantes CFDI 4.0, acumula impuestos con precisión decimal y reporta anomalías.
/// </summary>
public sealed class AuditarCarpetaCfdiUseCase(
    IDirectoryAccessGuard directoryAccessGuard,
    ICfdiFileReader fileReader,
    ICfdiParser parser)
{
    public AuditoriaCarpetaResultado Ejecutar(
        string rutaDirectorio,
        bool incluirSubcarpetas = true,
        string? rfcContribuyente = null,
        CancellationToken cancellationToken = default)
    {
        var startTimestamp = Stopwatch.GetTimestamp();
        var normalizedDir = directoryAccessGuard.ValidateAndNormalizeDirectory(rutaDirectorio);
        var normalizedRfc = string.IsNullOrWhiteSpace(rfcContribuyente)
            ? null
            : rfcContribuyente.Trim().ToUpperInvariant();

        var totalEscaneados = 0;
        var totalValidos40 = 0;
        var totalVersionDistinta40 = 0;
        var totalDuplicadosUuid = 0;

        decimal sumaSubTotal = 0m;
        decimal sumaDescuento = 0m;
        decimal sumaTotal = 0m;
        decimal sumaIvaTrasladado = 0m;
        decimal sumaIvaRetenido = 0m;
        decimal sumaIsrRetenido = 0m;
        decimal sumaImpuestosLocalesTrasladados = 0m;
        decimal sumaImpuestosLocalesRetenidos = 0m;

        var uuidsVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var acumuladorPorTipo = new Dictionary<CfdiTipoComprobante, TipoAccumulator>();
        var comprobantes = new List<CfdiResumenItem>();
        var errores = new List<ArchivoCfdiError>();

        fileReader.EnumerateXmlSources(
            normalizedDir,
            incluirSubcarpetas,
            onXmlStream: (archivo, stream) =>
            {
                totalEscaneados++;
                var parseResult = parser.Parse(stream, archivo);
                if (!parseResult.EsExitoso || parseResult.Comprobante is null)
                {
                    errores.Add(parseResult.Error ?? new ArchivoCfdiError(archivo, "ERROR_DESCONOCIDO", "Error inesperado al parsear XML."));
                    return;
                }

                var cfdi = parseResult.Comprobante;
                string? rol = null;
                if (normalizedRfc is not null)
                {
                    var esEmisor = string.Equals(cfdi.Emisor.Rfc, normalizedRfc, StringComparison.OrdinalIgnoreCase);
                    var esReceptor = string.Equals(cfdi.Receptor.Rfc, normalizedRfc, StringComparison.OrdinalIgnoreCase);
                    if (!esEmisor && !esReceptor)
                    {
                        return;
                    }

                    rol = (esEmisor, esReceptor) switch
                    {
                        (true, true) => "Emisor/Receptor",
                        (true, false) => "Emisor",
                        _ => "Receptor"
                    };
                }

                if (!cfdi.EsVersion40)
                {
                    totalVersionDistinta40++;
                    errores.Add(new ArchivoCfdiError(
                        archivo,
                        "VERSION_NO_40",
                        $"Se encontró versión '{cfdi.Version}'. La auditoría exige CFDI 4.0."));
                }
                else
                {
                    totalValidos40++;
                }

                if (!cfdi.TieneTimbreFiscal)
                {
                    errores.Add(new ArchivoCfdiError(
                        archivo,
                        "SIN_TIMBRE_FISCAL",
                        "El comprobante no contiene nodo tfd:TimbreFiscalDigital con UUID."));
                }
                else if (!uuidsVistos.Add(cfdi.Uuid!))
                {
                    totalDuplicadosUuid++;
                    errores.Add(new ArchivoCfdiError(
                        archivo,
                        "UUID_DUPLICADO",
                        $"El UUID '{cfdi.Uuid}' ya fue procesado en otro archivo de esta carpeta."));
                    return;
                }

                sumaSubTotal += cfdi.SubTotal;
                sumaDescuento += cfdi.Descuento;
                sumaTotal += cfdi.Total;
                sumaIvaTrasladado += cfdi.Impuestos.IvaTrasladado;
                sumaIvaRetenido += cfdi.Impuestos.IvaRetenido;
                sumaIsrRetenido += cfdi.Impuestos.IsrRetenido;
                sumaImpuestosLocalesTrasladados += cfdi.Impuestos.ImpuestosLocalesTrasladados;
                sumaImpuestosLocalesRetenidos += cfdi.Impuestos.ImpuestosLocalesRetenidos;

                if (!acumuladorPorTipo.TryGetValue(cfdi.TipoDeComprobante, out var acc))
                {
                    acc = new TipoAccumulator();
                    acumuladorPorTipo[cfdi.TipoDeComprobante] = acc;
                }

                acc.Cantidad++;
                acc.SubTotal += cfdi.SubTotal;
                acc.Descuento += cfdi.Descuento;
                acc.Total += cfdi.Total;
                acc.IvaTrasladado += cfdi.Impuestos.IvaTrasladado;
                acc.IvaRetenido += cfdi.Impuestos.IvaRetenido;
                acc.IsrRetenido += cfdi.Impuestos.IsrRetenido;
                acc.ImpuestosLocalesTrasladados += cfdi.Impuestos.ImpuestosLocalesTrasladados;
                acc.ImpuestosLocalesRetenidos += cfdi.Impuestos.ImpuestosLocalesRetenidos;

                comprobantes.Add(new CfdiResumenItem(
                    Archivo: cfdi.ArchivoOrigen,
                    Uuid: cfdi.Uuid,
                    Version: cfdi.Version,
                    Tipo: cfdi.TipoDeComprobante.ToSatCode(),
                    Fecha: cfdi.Fecha.ToString("yyyy-MM-ddTHH:mm:ss"),
                    RfcEmisor: cfdi.Emisor.Rfc,
                    RfcReceptor: cfdi.Receptor.Rfc,
                    MetodoPago: cfdi.MetodoPago,
                    FormaPago: cfdi.FormaPago,
                    Moneda: cfdi.Moneda,
                    SubTotal: cfdi.SubTotal,
                    Descuento: cfdi.Descuento,
                    Total: cfdi.Total,
                    IvaTrasladado: cfdi.Impuestos.IvaTrasladado,
                    IvaRetenido: cfdi.Impuestos.IvaRetenido,
                    IsrRetenido: cfdi.Impuestos.IsrRetenido,
                    RolContribuyente: rol,
                    ImpuestosLocalesTrasladados: cfdi.Impuestos.ImpuestosLocalesTrasladados,
                    ImpuestosLocalesRetenidos: cfdi.Impuestos.ImpuestosLocalesRetenidos));
            },
            onError: error =>
            {
                totalEscaneados++;
                errores.Add(error);
            },
            cancellationToken: cancellationToken);

        var resumenPorTipo = acumuladorPorTipo
            .OrderBy(static kv => kv.Key)
            .Select(static kv => new ResumenTipoCfdi(
                TipoCodigo: kv.Key.ToSatCode(),
                TipoDescripcion: kv.Key.ToDescripcion(),
                Cantidad: kv.Value.Cantidad,
                SubTotal: kv.Value.SubTotal,
                Descuento: kv.Value.Descuento,
                Total: kv.Value.Total,
                IvaTrasladado: kv.Value.IvaTrasladado,
                IvaRetenido: kv.Value.IvaRetenido,
                IsrRetenido: kv.Value.IsrRetenido,
                ImpuestosLocalesTrasladados: kv.Value.ImpuestosLocalesTrasladados,
                ImpuestosLocalesRetenidos: kv.Value.ImpuestosLocalesRetenidos))
            .ToList();

        var elapsedMs = (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

        return new AuditoriaCarpetaResultado(
            DirectorioAuditado: normalizedDir,
            IncluyoSubcarpetas: incluirSubcarpetas,
            RfcContribuyenteFiltrado: normalizedRfc,
            TotalArchivosEscaneados: totalEscaneados,
            TotalValidosCfdi40: totalValidos40,
            TotalVersionDistinta40: totalVersionDistinta40,
            TotalErroresEstructurales: errores.Count,
            TotalDuplicadosUuid: totalDuplicadosUuid,
            SumaSubTotal: sumaSubTotal,
            SumaDescuento: sumaDescuento,
            SumaTotal: sumaTotal,
            SumaIvaTrasladado: sumaIvaTrasladado,
            SumaIvaRetenido: sumaIvaRetenido,
            SumaIsrRetenido: sumaIsrRetenido,
            ResumenPorTipo: resumenPorTipo,
            Comprobantes: comprobantes,
            Errores: errores,
            TiempoProcesamientoMs: elapsedMs,
            SumaImpuestosLocalesTrasladados: sumaImpuestosLocalesTrasladados,
            SumaImpuestosLocalesRetenidos: sumaImpuestosLocalesRetenidos);
    }

    private sealed class TipoAccumulator
    {
        public int Cantidad;
        public decimal SubTotal;
        public decimal Descuento;
        public decimal Total;
        public decimal IvaTrasladado;
        public decimal IvaRetenido;
        public decimal IsrRetenido;
        public decimal ImpuestosLocalesTrasladados;
        public decimal ImpuestosLocalesRetenidos;
    }
}
