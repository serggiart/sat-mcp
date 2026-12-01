namespace SATPort.Mcp.Infrastructure.Security;

public sealed class SatPortSecurityOptions
{
    public const string SectionName = "SatPort";

    /// <summary>
    /// Lista blanca de directorios que el servidor MCP tiene autorizado leer.
    /// </summary>
    public List<string> AllowedDirectories { get; set; } = [];

    /// <summary>
    /// Límite de archivos XML procesables por archivo ZIP para prevenir Zip Bombs.
    /// </summary>
    public int MaxZipEntriesPerArchive { get; set; } = 10_000;

    /// <summary>
    /// Tamaño máximo permitido por archivo XML (por defecto 10 MB).
    /// </summary>
    public long MaxXmlBytes { get; set; } = 10 * 1024 * 1024;
}
