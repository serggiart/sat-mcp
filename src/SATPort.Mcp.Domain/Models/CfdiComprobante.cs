namespace SATPort.Mcp.Domain.Models;

public sealed record CfdiEmisor(
    string Rfc,
    string? Nombre,
    string? RegimenFiscal);

public sealed record CfdiReceptor(
    string Rfc,
    string? Nombre,
    string? DomicilioFiscalReceptor,
    string? RegimenFiscalReceptor,
    string? UsoCfdi);

public sealed record CfdiImpuestosResumen(
    decimal TotalImpuestosTrasladados,
    decimal TotalImpuestosRetenidos,
    decimal IvaTrasladado,
    decimal IvaRetenido,
    decimal IsrRetenido,
    decimal IepsTrasladado,
    decimal ImpuestosLocalesTrasladados = 0m,
    decimal ImpuestosLocalesRetenidos = 0m)
{
    public static CfdiImpuestosResumen Empty { get; } = new(0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);
}

public sealed record CfdiPagoDoctoRelacionado(
    string IdDocumento,
    string? Serie,
    string? Folio,
    string MonedaDr,
    int? NumParcialidad,
    decimal ImpSaldoAnt,
    decimal ImpPagado,
    decimal ImpSaldoInsoluto,
    decimal? EquivalenciaDr);

public sealed record CfdiPagoResumen(
    DateTimeOffset FechaPago,
    string FormaDePagoP,
    string MonedaP,
    decimal Monto,
    decimal? TipoCambioP,
    IReadOnlyList<CfdiPagoDoctoRelacionado> DoctosRelacionados);

/// <summary>
/// Representación inmutable de un comprobante CFDI 4.0 (Anexo 20 SAT).
/// Todos los montos financieros se representan estrictamente con <see cref="decimal"/>.
/// </summary>
public sealed record CfdiComprobante(
    string ArchivoOrigen,
    string Version,
    string? Uuid,
    CfdiTipoComprobante TipoDeComprobante,
    string? Serie,
    string? Folio,
    DateTimeOffset Fecha,
    string? MetodoPago,
    string? FormaPago,
    string Moneda,
    decimal TipoCambio,
    decimal SubTotal,
    decimal Descuento,
    decimal Total,
    string? LugarExpedicion,
    CfdiEmisor Emisor,
    CfdiReceptor Receptor,
    CfdiImpuestosResumen Impuestos,
    IReadOnlyList<CfdiPagoResumen> Pagos)
{
    public bool EsVersion40 => string.Equals(Version, "4.0", StringComparison.Ordinal);

    public bool TieneTimbreFiscal => !string.IsNullOrWhiteSpace(Uuid);
}
