using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.Parsers;

/// <summary>
/// Parser determinista de CFDI 4.0 (Anexo 20 SAT) con protección estricta contra XXE,
/// lectura eficiente mediante System.Xml.Linq + ReadOnlySpan&lt;char&gt; y aritmética exclusivamente decimal.
/// </summary>
public sealed class Cfdi40XmlParser : ICfdiParser
{
    private static readonly XNamespace Cfdi40Ns = "http://www.sat.gob.mx/cfd/4";
    private static readonly XNamespace Cfdi33Ns = "http://www.sat.gob.mx/cfd/3";
    private static readonly XNamespace Tfd11Ns = "http://www.sat.gob.mx/TimbreFiscalDigital";
    private static readonly XNamespace Pago20Ns = "http://www.sat.gob.mx/Pagos20";
    private static readonly XNamespace Nomina12Ns = "http://www.sat.gob.mx/nomina12";
    private static readonly XNamespace ImplocalNs = "http://www.sat.gob.mx/implocal";

    private const long MaxDocumentCharacters = 10_000_000;

    private static XmlReaderSettings CreateSecureReaderSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
        MaxCharactersFromEntities = 0,
        MaxCharactersInDocument = MaxDocumentCharacters,
        CloseInput = false
    };

    public CfdiParseResult Parse(Stream xmlStream, string archivoOrigen)
    {
        ArgumentNullException.ThrowIfNull(xmlStream);

        XDocument document;
        try
        {
            using var reader = XmlReader.Create(xmlStream, CreateSecureReaderSettings());
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException ex)
        {
            var isDtdViolation = ex.Message.Contains("DTD", StringComparison.OrdinalIgnoreCase);
            return CfdiParseResult.Fail(
                archivoOrigen,
                isDtdViolation ? "XXE_DTD_PROHIBIDO" : "XML_CORRUPTO",
                ex.Message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            return CfdiParseResult.Fail(archivoOrigen, "ERROR_LECTURA_XML", ex.Message);
        }

        var root = document.Root;
        if (root is null || !string.Equals(root.Name.LocalName, "Comprobante", StringComparison.Ordinal))
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "NO_ES_CFDI",
                $"Elemento raíz inválido: '{root?.Name.LocalName ?? "(vacío)"}'. Se esperaba 'cfdi:Comprobante'.");
        }

        var cfdiNs = root.Name.Namespace;
        if (cfdiNs != Cfdi40Ns && cfdiNs != Cfdi33Ns)
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "NAMESPACE_CFDI_INVALIDO",
                $"Namespace '{cfdiNs.NamespaceName}' no corresponde al Anexo 20 del SAT.");
        }

        var version = GetAttribute(root, "Version");
        if (string.IsNullOrWhiteSpace(version))
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "ATRIBUTO_FALTANTE",
                "El atributo obligatorio 'Version' no está presente en cfdi:Comprobante.");
        }

        var tipoRaw = GetAttribute(root, "TipoDeComprobante");
        var tipo = CfdiTipoComprobanteExtensions.Parse(tipoRaw.AsSpan());
        if (tipo == CfdiTipoComprobante.Desconocido)
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "TIPO_COMPROBANTE_INVALIDO",
                $"TipoDeComprobante inválido: '{tipoRaw ?? "(vacío)"}'.");
        }

        if (!TryParseDate(GetAttribute(root, "Fecha").AsSpan(), out var fecha))
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "FECHA_INVALIDA",
                $"Fecha de comprobante inválida: '{GetAttribute(root, "Fecha") ?? "(vacío)"}'.");
        }

        if (!TryParseDecimal(GetAttribute(root, "SubTotal").AsSpan(), out var subTotal) ||
            !TryParseDecimal(GetAttribute(root, "Total").AsSpan(), out var total))
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "MONTO_INVALIDO",
                "Los atributos obligatorios 'SubTotal' o 'Total' no son valores decimales válidos.");
        }

        TryParseDecimal(GetAttribute(root, "Descuento").AsSpan(), out var descuento);
        var tipoCambio = TryParseDecimal(GetAttribute(root, "TipoCambio").AsSpan(), out var parsedTc) && parsedTc > 0m
            ? parsedTc
            : 1m;

        var emisorEl = root.Element(cfdiNs + "Emisor");
        var receptorEl = root.Element(cfdiNs + "Receptor");
        if (emisorEl is null || receptorEl is null)
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "NODOS_REQUERIDOS_FALTANTES",
                "Faltan los nodos obligatorios cfdi:Emisor o cfdi:Receptor.");
        }

        var rfcEmisor = GetAttribute(emisorEl, "Rfc")?.Trim().ToUpperInvariant() ?? string.Empty;
        var rfcReceptor = GetAttribute(receptorEl, "Rfc")?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rfcEmisor) || string.IsNullOrWhiteSpace(rfcReceptor))
        {
            return CfdiParseResult.Fail(
                archivoOrigen,
                "RFC_FALTANTE",
                "El RFC del emisor o del receptor está vacío.");
        }

        var emisor = new CfdiEmisor(
            Rfc: rfcEmisor,
            Nombre: GetAttribute(emisorEl, "Nombre"),
            RegimenFiscal: GetAttribute(emisorEl, "RegimenFiscal"));

        var receptor = new CfdiReceptor(
            Rfc: rfcReceptor,
            Nombre: GetAttribute(receptorEl, "Nombre"),
            DomicilioFiscalReceptor: GetAttribute(receptorEl, "DomicilioFiscalReceptor"),
            RegimenFiscalReceptor: GetAttribute(receptorEl, "RegimenFiscalReceptor"),
            UsoCfdi: GetAttribute(receptorEl, "UsoCFDI"));

        IReadOnlyList<XElement> complementos = [.. root.Elements(cfdiNs + "Complemento")];
        var uuid = ExtractUuid(complementos);
        var pagos = ExtractPagos20(complementos);
        var impuestos = ExtractImpuestos(root, cfdiNs, complementos, tipo);

        var comprobante = new CfdiComprobante(
            ArchivoOrigen: archivoOrigen,
            Version: version.Trim(),
            Uuid: uuid,
            TipoDeComprobante: tipo,
            Serie: GetAttribute(root, "Serie"),
            Folio: GetAttribute(root, "Folio"),
            Fecha: fecha,
            MetodoPago: GetAttribute(root, "MetodoPago")?.Trim().ToUpperInvariant(),
            FormaPago: GetAttribute(root, "FormaPago")?.Trim(),
            Moneda: GetAttribute(root, "Moneda")?.Trim().ToUpperInvariant() ?? "MXN",
            TipoCambio: tipoCambio,
            SubTotal: subTotal,
            Descuento: descuento,
            Total: total,
            LugarExpedicion: GetAttribute(root, "LugarExpedicion")?.Trim(),
            Emisor: emisor,
            Receptor: receptor,
            Impuestos: impuestos,
            Pagos: pagos);

        return CfdiParseResult.Ok(comprobante);
    }

    private static string? ExtractUuid(IReadOnlyList<XElement> complementos)
    {
        foreach (var complementoEl in complementos)
        {
            var tfd = complementoEl.Element(Tfd11Ns + "TimbreFiscalDigital")
                ?? complementoEl.Elements().FirstOrDefault(
                    static el => string.Equals(el.Name.LocalName, "TimbreFiscalDigital", StringComparison.Ordinal));

            var rawUuid = tfd is not null ? GetAttribute(tfd, "UUID") : null;
            if (!string.IsNullOrWhiteSpace(rawUuid))
            {
                return rawUuid.Trim().ToUpperInvariant();
            }
        }

        return null;
    }

    private static CfdiImpuestosResumen ExtractImpuestos(
        XElement root,
        XNamespace cfdiNs,
        IReadOnlyList<XElement> complementos,
        CfdiTipoComprobante tipo)
    {
        var impuestosEl = root.Element(cfdiNs + "Impuestos");
        decimal totalTrasladados = 0m;
        decimal totalRetenidos = 0m;
        decimal ivaTrasladado = 0m;
        decimal ivaRetenido = 0m;
        decimal isrRetenido = 0m;
        decimal iepsTrasladado = 0m;
        decimal impuestosLocalesTrasladados = 0m;
        decimal impuestosLocalesRetenidos = 0m;

        if (impuestosEl is not null)
        {
            TryParseDecimal(GetAttribute(impuestosEl, "TotalImpuestosTrasladados").AsSpan(), out totalTrasladados);
            TryParseDecimal(GetAttribute(impuestosEl, "TotalImpuestosRetenidos").AsSpan(), out totalRetenidos);

            var trasladosEl = impuestosEl.Element(cfdiNs + "Traslados");
            if (trasladosEl is not null)
            {
                foreach (var traslado in trasladosEl.Elements(cfdiNs + "Traslado"))
                {
                    if (!TryParseDecimal(GetAttribute(traslado, "Importe").AsSpan(), out var importe))
                    {
                        continue;
                    }

                    var impuesto = GetAttribute(traslado, "Impuesto").AsSpan().Trim();
                    if (impuesto.Equals("002".AsSpan(), StringComparison.Ordinal))
                    {
                        ivaTrasladado += importe;
                    }
                    else if (impuesto.Equals("003".AsSpan(), StringComparison.Ordinal))
                    {
                        iepsTrasladado += importe;
                    }
                }
            }

            var retencionesEl = impuestosEl.Element(cfdiNs + "Retenciones");
            if (retencionesEl is not null)
            {
                foreach (var retencion in retencionesEl.Elements(cfdiNs + "Retencion"))
                {
                    if (!TryParseDecimal(GetAttribute(retencion, "Importe").AsSpan(), out var importe))
                    {
                        continue;
                    }

                    var impuesto = GetAttribute(retencion, "Impuesto").AsSpan().Trim();
                    if (impuesto.Equals("001".AsSpan(), StringComparison.Ordinal))
                    {
                        isrRetenido += importe;
                    }
                    else if (impuesto.Equals("002".AsSpan(), StringComparison.Ordinal))
                    {
                        ivaRetenido += importe;
                    }
                }
            }
        }

        if (tipo == CfdiTipoComprobante.Nomina && isrRetenido == 0m)
        {
            foreach (var complementoEl in complementos)
            {
                var nominaEl = complementoEl.Element(Nomina12Ns + "Nomina");
                var deduccionesEl = nominaEl?.Element(Nomina12Ns + "Deducciones");
                if (deduccionesEl is not null)
                {
                    if (TryParseDecimal(GetAttribute(deduccionesEl, "TotalImpuestosRetenidos").AsSpan(), out var nominaIsr)
                        && nominaIsr > 0m)
                    {
                        isrRetenido = nominaIsr;
                        totalRetenidos = Math.Max(totalRetenidos, nominaIsr);
                    }
                    else
                    {
                        foreach (var ded in deduccionesEl.Elements(Nomina12Ns + "Deduccion"))
                        {
                            var tipoDed = GetAttribute(ded, "TipoDeduccion").AsSpan().Trim();
                            if (tipoDed.Equals("002".AsSpan(), StringComparison.Ordinal)
                                && TryParseDecimal(GetAttribute(ded, "Importe").AsSpan(), out var imp))
                            {
                                isrRetenido += imp;
                            }
                        }

                        totalRetenidos = Math.Max(totalRetenidos, isrRetenido);
                    }

                    break;
                }
            }
        }

        if (tipo == CfdiTipoComprobante.Pago)
        {
            foreach (var complementoEl in complementos)
            {
                var pagosEl = complementoEl.Element(Pago20Ns + "Pagos");
                var totalesEl = pagosEl?.Element(Pago20Ns + "Totales");
                if (totalesEl is not null)
                {
                    TryParseDecimal(GetAttribute(totalesEl, "TotalTrasladosImpuestoIVA16").AsSpan(), out var iva16);
                    TryParseDecimal(GetAttribute(totalesEl, "TotalTrasladosImpuestoIVA8").AsSpan(), out var iva8);
                    TryParseDecimal(GetAttribute(totalesEl, "TotalRetencionesIVA").AsSpan(), out var retIva);
                    TryParseDecimal(GetAttribute(totalesEl, "TotalRetencionesISR").AsSpan(), out var retIsr);

                    if (ivaTrasladado == 0m)
                    {
                        ivaTrasladado = iva16 + iva8;
                        totalTrasladados = Math.Max(totalTrasladados, ivaTrasladado);
                    }

                    if (ivaRetenido == 0m)
                    {
                        ivaRetenido = retIva;
                    }

                    if (isrRetenido == 0m)
                    {
                        isrRetenido = retIsr;
                    }

                    totalRetenidos = Math.Max(totalRetenidos, ivaRetenido + isrRetenido);
                }
            }
        }

        foreach (var complementoEl in complementos)
        {
            foreach (var impLocalEl in complementoEl.Elements(ImplocalNs + "ImpuestosLocales"))
            {
                if (TryParseDecimal(GetAttribute(impLocalEl, "TotaldeTraslados").AsSpan(), out var totalLocalTras))
                {
                    impuestosLocalesTrasladados += totalLocalTras;
                }
                else
                {
                    foreach (var trasladoLocal in impLocalEl.Elements(ImplocalNs + "TrasladosLocales"))
                    {
                        if (TryParseDecimal(GetAttribute(trasladoLocal, "Importe").AsSpan(), out var importeLocal))
                        {
                            impuestosLocalesTrasladados += importeLocal;
                        }
                    }
                }

                if (TryParseDecimal(GetAttribute(impLocalEl, "TotaldeRetenciones").AsSpan(), out var totalLocalRet))
                {
                    impuestosLocalesRetenidos += totalLocalRet;
                }
                else
                {
                    foreach (var retencionLocal in impLocalEl.Elements(ImplocalNs + "RetencionesLocales"))
                    {
                        if (TryParseDecimal(GetAttribute(retencionLocal, "Importe").AsSpan(), out var importeLocal))
                        {
                            impuestosLocalesRetenidos += importeLocal;
                        }
                    }
                }
            }
        }

        return new CfdiImpuestosResumen(
            TotalImpuestosTrasladados: totalTrasladados,
            TotalImpuestosRetenidos: totalRetenidos,
            IvaTrasladado: ivaTrasladado,
            IvaRetenido: ivaRetenido,
            IsrRetenido: isrRetenido,
            IepsTrasladado: iepsTrasladado,
            ImpuestosLocalesTrasladados: impuestosLocalesTrasladados,
            ImpuestosLocalesRetenidos: impuestosLocalesRetenidos);
    }

    private static IReadOnlyList<CfdiPagoResumen> ExtractPagos20(IReadOnlyList<XElement> complementos)
    {
        if (complementos.Count == 0)
        {
            return [];
        }

        var pagos = new List<CfdiPagoResumen>();
        foreach (var complementoEl in complementos)
        {
            foreach (var pagosEl in complementoEl.Elements(Pago20Ns + "Pagos"))
            {
                foreach (var pagoEl in pagosEl.Elements(Pago20Ns + "Pago"))
                {
                    TryParseDate(GetAttribute(pagoEl, "FechaPago").AsSpan(), out var fechaPago);
                    TryParseDecimal(GetAttribute(pagoEl, "Monto").AsSpan(), out var monto);
                    decimal? tipoCambioP = TryParseDecimal(GetAttribute(pagoEl, "TipoCambioP").AsSpan(), out var tcp)
                        ? tcp
                        : null;

                    var doctos = new List<CfdiPagoDoctoRelacionado>();
                    foreach (var dr in pagoEl.Elements(Pago20Ns + "DoctoRelacionado"))
                    {
                        var idDoc = GetAttribute(dr, "IdDocumento")?.Trim().ToUpperInvariant();
                        if (string.IsNullOrWhiteSpace(idDoc))
                        {
                            continue;
                        }

                        int? parcialidad = int.TryParse(
                            GetAttribute(dr, "NumParcialidad").AsSpan().Trim(),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out var p)
                            ? p
                            : null;

                        TryParseDecimal(GetAttribute(dr, "ImpSaldoAnt").AsSpan(), out var impSaldoAnt);
                        TryParseDecimal(GetAttribute(dr, "ImpPagado").AsSpan(), out var impPagado);
                        TryParseDecimal(GetAttribute(dr, "ImpSaldoInsoluto").AsSpan(), out var impSaldoInsoluto);
                        decimal? equivalenciaDr = TryParseDecimal(GetAttribute(dr, "EquivalenciaDR").AsSpan(), out var eq)
                            ? eq
                            : null;

                        doctos.Add(new CfdiPagoDoctoRelacionado(
                            IdDocumento: idDoc,
                            Serie: GetAttribute(dr, "Serie"),
                            Folio: GetAttribute(dr, "Folio"),
                            MonedaDr: GetAttribute(dr, "MonedaDR")?.Trim().ToUpperInvariant() ?? "MXN",
                            NumParcialidad: parcialidad,
                            ImpSaldoAnt: impSaldoAnt,
                            ImpPagado: impPagado,
                            ImpSaldoInsoluto: impSaldoInsoluto,
                            EquivalenciaDr: equivalenciaDr));
                    }

                    pagos.Add(new CfdiPagoResumen(
                        FechaPago: fechaPago,
                        FormaDePagoP: GetAttribute(pagoEl, "FormaDePagoP")?.Trim() ?? string.Empty,
                        MonedaP: GetAttribute(pagoEl, "MonedaP")?.Trim().ToUpperInvariant() ?? "MXN",
                        Monto: monto,
                        TipoCambioP: tipoCambioP,
                        DoctosRelacionados: doctos));
                }
            }
        }

        return pagos;
    }

    private static string? GetAttribute(XElement element, string attributeName) =>
        element.Attribute(attributeName)?.Value;

    private static bool TryParseDecimal(ReadOnlySpan<char> raw, out decimal value)
    {
        var trimmed = raw.Trim();
        if (trimmed.IsEmpty)
        {
            value = 0m;
            return false;
        }

        return decimal.TryParse(
            trimmed,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out value);
    }

    private static bool TryParseDate(ReadOnlySpan<char> raw, out DateTimeOffset value)
    {
        var trimmed = raw.Trim();
        if (trimmed.IsEmpty)
        {
            value = default;
            return false;
        }

        return DateTimeOffset.TryParse(
            trimmed,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal,
            out value);
    }
}
