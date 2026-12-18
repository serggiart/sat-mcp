namespace SATPort.Mcp.Domain.Models;

/// <summary>
/// Resultado estructurado e inmutable de la consulta síncrona al servicio SOAP oficial del SAT
/// (<c>ConsultaCFDIService.svc</c>).
/// </summary>
public sealed record EstatusSatResultado(
    string Uuid,
    string RfcEmisor,
    string RfcReceptor,
    decimal Total,
    string ExpresionImpresa,
    string? CodigoEstatus,
    string Estado,
    string? EsCancelable,
    string? EstatusCancelacion,
    string? ValidacionEfos,
    string? InterpretacionEfos,
    bool EsVigente,
    bool EsCancelado,
    bool ConsultaExitosa,
    string? MensajeError,
    DateTimeOffset FechaConsultaUtc,
    bool DesdeCache = false);
