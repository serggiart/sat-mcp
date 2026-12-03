namespace SATPort.Mcp.Domain.Models;

public sealed record AlertaConciliacionPpd(
    string Codigo,
    string Severidad,
    string? UuidFactura,
    string? UuidPago,
    string Detalle);

public sealed record PagoAplicadoItem(
    string UuidPago,
    string ArchivoPago,
    string FechaPago,
    string FormaDePagoP,
    string MonedaP,
    string MonedaDr,
    int? NumParcialidad,
    decimal ImpSaldoAnt,
    decimal ImpPagado,
    decimal ImpSaldoInsoluto,
    decimal? EquivalenciaDr);

public sealed record FacturaPpdConciliadaItem(
    string ArchivoFactura,
    string UuidFactura,
    string? Serie,
    string? Folio,
    string FechaFactura,
    string RfcEmisor,
    string RfcReceptor,
    string Moneda,
    decimal TotalFactura,
    decimal IvaTrasladadoFactura,
    decimal TotalPagado,
    decimal SaldoInsolutoCalculado,
    decimal? UltimoSaldoInsolutoReportado,
    int NumeroComplementos,
    string Estado,
    IReadOnlyList<PagoAplicadoItem> PagosAplicados);

public sealed record ConciliacionPpdResultado(
    string DirectorioAuditado,
    string RfcReceptor,
    int TotalFacturasPpd,
    int TotalSinComplemento,
    int TotalPagosParciales,
    int TotalLiquidadas,
    int TotalConSobrepago,
    int TotalComplementosPagoAnalizados,
    decimal MontoTotalFacturadoPpd,
    decimal MontoTotalPagado,
    decimal MontoTotalSaldoInsoluto,
    IReadOnlyList<FacturaPpdConciliadaItem> FacturasSinComplemento,
    IReadOnlyList<FacturaPpdConciliadaItem> FacturasPagoParcial,
    IReadOnlyList<FacturaPpdConciliadaItem> FacturasLiquidadas,
    IReadOnlyList<FacturaPpdConciliadaItem> FacturasConSobrepago,
    IReadOnlyList<AlertaConciliacionPpd> Alertas,
    IReadOnlyList<ArchivoCfdiError> ErroresLectura,
    long TiempoProcesamientoMs);
