namespace SATPort.Mcp.Application.Abstractions;

/// <summary>
/// Guardrail obligatorio contra Path Traversal: normaliza rutas con Path.GetFullPath()
/// y restringe el acceso únicamente a los directorios explícitamente autorizados.
/// </summary>
public interface IDirectoryAccessGuard
{
    IReadOnlyList<string> AllowedDirectories { get; }

    string ValidateAndNormalizeDirectory(string rutaDirectorio);

    string ValidateAndNormalizeFile(string rutaArchivo);
}
