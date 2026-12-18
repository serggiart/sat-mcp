namespace SATPort.Mcp.Domain.Models;

public sealed record ArchivoCfdiError(
    string Archivo,
    string CodigoError,
    string Detalle);

public sealed record ResumenTipoCfdi(
    string TipoCodigo,
    string TipoDescripcion,
    int Cantidad,
    decimal SubTotal,
    decimal Descuento,
    decimal Total,
    decimal IvaTrasladado,
    decimal IvaRetenido,
    decimal IsrRetenido,
    decimal ImpuestosLocalesTrasladados = 0m,
    decimal ImpuestosLocalesRetenidos = 0m);

public sealed record CfdiResumenItem(
    string Archivo,
    string? Uuid,
    string Version,
    string Tipo,
    string Fecha,
    string RfcEmisor,
    string RfcReceptor,
    string? MetodoPago,
    string? FormaPago,
    string Moneda,
    decimal SubTotal,
    decimal Descuento,
    decimal Total,
    decimal IvaTrasladado,
    decimal IvaRetenido,
    decimal IsrRetenido,
    string? RolContribuyente,
    decimal ImpuestosLocalesTrasladados = 0m,
    decimal ImpuestosLocalesRetenidos = 0m);

public sealed record AuditoriaCarpetaResultado(
    string DirectorioAuditado,
    bool IncluyoSubcarpetas,
    string? RfcContribuyenteFiltrado,
    int TotalArchivosEscaneados,
    int TotalValidosCfdi40,
    int TotalVersionDistinta40,
    int TotalErroresEstructurales,
    int TotalDuplicadosUuid,
    decimal SumaSubTotal,
    decimal SumaDescuento,
    decimal SumaTotal,
    decimal SumaIvaTrasladado,
    decimal SumaIvaRetenido,
    decimal SumaIsrRetenido,
    IReadOnlyList<ResumenTipoCfdi> ResumenPorTipo,
    IReadOnlyList<CfdiResumenItem> Comprobantes,
    IReadOnlyList<ArchivoCfdiError> Errores,
    long TiempoProcesamientoMs,
    decimal SumaImpuestosLocalesTrasladados = 0m,
    decimal SumaImpuestosLocalesRetenidos = 0m);
