using SATPort.Mcp.Application.Abstractions;

namespace SATPort.Mcp.Infrastructure.Security;

/// <summary>
/// Guardrail determinista contra ataques de Path Traversal y symlinks fuera de ámbito.
/// </summary>
public sealed class AllowedDirectoryGuard : IDirectoryAccessGuard
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly IReadOnlyList<string> _normalizedAllowed;

    public AllowedDirectoryGuard(SatPortSecurityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _normalizedAllowed = options.AllowedDirectories
            .Where(static d => !string.IsNullOrWhiteSpace(d))
            .Select(NormalizeDirectoryPath)
            .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            .ToArray();
    }

    public IReadOnlyList<string> AllowedDirectories => _normalizedAllowed;

    public string ValidateAndNormalizeDirectory(string rutaDirectorio)
    {
        if (string.IsNullOrWhiteSpace(rutaDirectorio))
        {
            throw new ArgumentException("La ruta del directorio no puede estar vacía.", nameof(rutaDirectorio));
        }

        EnsureAllowedDirectoriesConfigured();

        var fullPath = NormalizeDirectoryPath(rutaDirectorio);
        EnsureWithinAllowed(fullPath);

        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"El directorio especificado no existe: '{fullPath}'.");
        }

        var dirInfo = new DirectoryInfo(fullPath);
        if (dirInfo.ResolveLinkTarget(returnFinalTarget: true) is { } resolvedTarget)
        {
            var resolvedPath = NormalizeDirectoryPath(resolvedTarget.FullName);
            EnsureWithinAllowed(resolvedPath);
            return resolvedPath;
        }

        return fullPath;
    }

    public string ValidateAndNormalizeFile(string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo))
        {
            throw new ArgumentException("La ruta del archivo no puede estar vacía.", nameof(rutaArchivo));
        }

        EnsureAllowedDirectoriesConfigured();

        var fullPath = Path.GetFullPath(rutaArchivo.Trim());
        EnsureWithinAllowed(fullPath);

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"El archivo especificado no existe: '{fullPath}'.", fullPath);
        }

        var fileInfo = new FileInfo(fullPath);
        if (fileInfo.ResolveLinkTarget(returnFinalTarget: true) is { } resolvedTarget)
        {
            var resolvedPath = Path.GetFullPath(resolvedTarget.FullName);
            EnsureWithinAllowed(resolvedPath);
            return resolvedPath;
        }

        return fullPath;
    }

    private void EnsureAllowedDirectoriesConfigured()
    {
        if (_normalizedAllowed.Count == 0)
        {
            throw new UnauthorizedAccessException(
                "Acceso denegado: no hay directorios configurados en AllowedDirectories (SatPort:AllowedDirectories o SATPORT_ALLOWED_DIRECTORIES).");
        }
    }

    private void EnsureWithinAllowed(string fullPath)
    {
        foreach (var allowed in _normalizedAllowed)
        {
            if (string.Equals(fullPath, allowed, PathComparison))
            {
                return;
            }

            var prefix = allowed.EndsWith(Path.DirectorySeparatorChar)
                ? allowed
                : allowed + Path.DirectorySeparatorChar;

            if (fullPath.StartsWith(prefix, PathComparison))
            {
                return;
            }
        }

        throw new UnauthorizedAccessException(
            $"Acceso denegado (Path Traversal bloqueado): la ruta '{fullPath}' está fuera de los directorios autorizados.");
    }

    private static string NormalizeDirectoryPath(string rawPath)
    {
        var full = Path.GetFullPath(rawPath.Trim());
        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) && string.Equals(full, root, PathComparison))
        {
            return full;
        }

        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
