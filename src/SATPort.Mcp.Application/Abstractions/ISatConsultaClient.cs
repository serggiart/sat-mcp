using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.Abstractions;

/// <summary>
/// Cliente desacoplado para consulta síncrona de estatus de CFDI ante el Web Service SOAP oficial del SAT
/// (<c>ConsultaCFDIService.svc</c>).
/// </summary>
public interface ISatConsultaClient
{
    Task<EstatusSatResultado> ConsultarEstatusAsync(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string expresionImpresa,
        CancellationToken cancellationToken = default);
}
