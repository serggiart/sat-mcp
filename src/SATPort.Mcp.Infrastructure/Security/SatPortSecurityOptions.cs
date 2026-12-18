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

    /// <summary>
    /// Tamaño máximo permitido por archivo CSV de listas del SAT (por defecto 100 MB).
    /// </summary>
    public long MaxCsvBytes { get; set; } = 100L * 1024 * 1024;

    /// <summary>
    /// Activa la seudonimización determinista (HMAC-SHA256) de RFCs y nombres en respuestas MCP (LFPDPPP 2025).
    /// </summary>
    public bool PseudonymizeSensitiveData { get; set; } = false;

    /// <summary>
    /// Clave/salt opcional para seudonimización HMAC-SHA256. Si se omite, se genera una clave aleatoria por proceso.
    /// </summary>
    public string? PseudonymizationSalt { get; set; }
}
