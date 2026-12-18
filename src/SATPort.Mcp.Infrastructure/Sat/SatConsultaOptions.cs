namespace SATPort.Mcp.Infrastructure.Sat;

/// <summary>
/// Configuración del cliente SOAP síncrono hacia el servicio oficial del SAT
/// (<c>ConsultaCFDIService.svc</c>) y parámetros de resiliencia (Polly).
/// </summary>
public sealed class SatConsultaOptions
{
    public const string SectionName = "SatConsulta";

    public string EndpointUrl { get; set; } =
        "https://consultaqr.facturaelectronica.sat.gob.mx/ConsultaCFDIService.svc";

    public string SoapAction { get; set; } =
        "\"http://tempuri.org/IConsultaCFDIService/Consulta\"";

    public int MaxRetryAttempts { get; set; } = 3;

    public int BaseRetryDelayMs { get; set; } = 500;

    public int AttemptTimeoutSeconds { get; set; } = 10;

    public int TotalRequestTimeoutSeconds { get; set; } = 30;

    public int CircuitBreakerBreakSeconds { get; set; } = 15;

    public int CacheTtlMinutes { get; set; } = 30;

    public int MaxConcurrentRequests { get; set; } = 4;

    public int MaxCacheEntries { get; set; } = 10_000;
}
