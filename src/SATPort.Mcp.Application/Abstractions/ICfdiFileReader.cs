using SATPort.Mcp.Domain.Models;

namespace SATPort.Mcp.Application.Abstractions;

/// <summary>
/// Lector desacoplado de archivos .xml y contenedores .zip con streaming seguro.
/// </summary>
public interface ICfdiFileReader
{
    void EnumerateXmlSources(
        string normalizedDirectory,
        bool incluirSubcarpetas,
        Action<string, Stream> onXmlStream,
        Action<ArchivoCfdiError> onError,
        CancellationToken cancellationToken = default);

    void EnumerateZipXmlSources(
        string normalizedZipFile,
        Action<string, Stream> onXmlStream,
        Action<ArchivoCfdiError> onError,
        CancellationToken cancellationToken = default);
}
