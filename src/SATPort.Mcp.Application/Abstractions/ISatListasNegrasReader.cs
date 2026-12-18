using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.Abstractions;

public interface ISatListasNegrasReader
{
    IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69B>> LeerArt69B(
        string normalizedCsvPath,
        CancellationToken cancellationToken = default);

    IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69>> LeerArt69(
        string normalizedCsvPath,
        CancellationToken cancellationToken = default);
}
