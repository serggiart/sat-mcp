namespace SATPort.Mcp.Domain.Models;

public sealed record EstatusSatLoteResultado(
    string RutaValidada,
    int TotalComprobantesEvaluados,
    int TotalConsultasUnicas,
    int TotalConsultasDesdeCache,
    int TotalVigentes,
    int TotalCancelados,
    int TotalNoEncontrados,
    int TotalErroresConsulta,
    int TotalAlertasEfos,
    long TiempoProcesamientoMs,
    IReadOnlyList<EstatusSatResultado> Resultados,
    IReadOnlyList<ArchivoCfdiError> ErroresLectura);
