namespace SATPort.Mcp.Domain.Models;

public sealed record HallazgoCoherenciaFiscal(
    string Codigo,
    string Severidad,
    string Regla,
    string Detalle);

public sealed record ValidacionCoherenciaResultado(
    string ArchivoValidado,
    string? Uuid,
    string Version,
    string TipoComprobante,
    string RfcEmisor,
    string RfcReceptor,
    string? RegimenFiscalReceptor,
    string? UsoCfdi,
    string? MetodoPago,
    string? FormaPago,
    decimal SubTotal,
    decimal Descuento,
    decimal TotalImpuestosTrasladados,
    decimal TotalImpuestosRetenidos,
    decimal TotalDeclarado,
    decimal TotalCalculado,
    decimal DiferenciaAritmetica,
    bool EsCoherente,
    int TotalErrores,
    int TotalAdvertencias,
    IReadOnlyList<HallazgoCoherenciaFiscal> Hallazgos,
    decimal ImpuestosLocalesTrasladados = 0m,
    decimal ImpuestosLocalesRetenidos = 0m);

public sealed record ValidacionCoherenciaLoteResultado(
    string RutaValidada,
    int TotalArchivosEvaluados,
    int TotalCoherentes,
    int TotalIncoherentes,
    int TotalErrores,
    int TotalAdvertencias,
    long TiempoProcesamientoMs,
    IReadOnlyList<ValidacionCoherenciaResultado> Resultados);
