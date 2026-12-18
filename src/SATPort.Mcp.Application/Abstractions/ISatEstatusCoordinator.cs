using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.Abstractions;

public interface ISatEstatusCoordinator
{
    Task<EstatusSatResultado> ConsultarConControlAsync(
        string uuid,
        string rfcEmisor,
        string rfcReceptor,
        decimal total,
        string expresionImpresa,
        ISatConsultaClient client,
        CancellationToken cancellationToken = default);
}
