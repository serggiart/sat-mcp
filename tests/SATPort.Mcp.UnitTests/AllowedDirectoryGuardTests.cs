using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.UnitTests;

public sealed class AllowedDirectoryGuardTests : IDisposable
{
    private readonly string _rootTemp;
    private readonly string _allowedDir;
    private readonly string _nestedDir;
    private readonly string _siblingDir;

    public AllowedDirectoryGuardTests()
    {
        _rootTemp = Path.Combine(Path.GetTempPath(), $"satport-guard-{Guid.NewGuid():N}");
        _allowedDir = Path.Combine(_rootTemp, "permitido");
        _nestedDir = Path.Combine(_allowedDir, "2026", "noviembre");
        _siblingDir = Path.Combine(_rootTemp, "permitido-malicioso");

        Directory.CreateDirectory(_nestedDir);
        Directory.CreateDirectory(_siblingDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootTemp))
        {
            Directory.Delete(_rootTemp, recursive: true);
        }
    }

    [Fact]
    public void ValidateAndNormalizeDirectory_PermiteDirectorioYSubcarpetasAutorizadas()
    {
        var guard = new AllowedDirectoryGuard(new SatPortSecurityOptions
        {
            AllowedDirectories = [_allowedDir]
        });

        var normalizedRoot = guard.ValidateAndNormalizeDirectory(_allowedDir);
        var normalizedNested = guard.ValidateAndNormalizeDirectory(_nestedDir);

        Assert.Equal(Path.GetFullPath(_allowedDir), normalizedRoot);
        Assert.Equal(Path.GetFullPath(_nestedDir), normalizedNested);
    }

    [Fact]
    public void ValidateAndNormalizeDirectory_BloqueaPathTraversalConPuntoPunto()
    {
        var guard = new AllowedDirectoryGuard(new SatPortSecurityOptions
        {
            AllowedDirectories = [_allowedDir]
        });

        var traversalPath = Path.Combine(_allowedDir, "..", "permitido-malicioso");

        Assert.Throws<UnauthorizedAccessException>(() => guard.ValidateAndNormalizeDirectory(traversalPath));
    }

    [Fact]
    public void ValidateAndNormalizeDirectory_BloqueaPrefijoHermanoEnganoso()
    {
        var guard = new AllowedDirectoryGuard(new SatPortSecurityOptions
        {
            AllowedDirectories = [_allowedDir]
        });

        Assert.Throws<UnauthorizedAccessException>(() => guard.ValidateAndNormalizeDirectory(_siblingDir));
    }

    [Fact]
    public void ValidateAndNormalizeDirectory_SinDirectoriosConfigurados_DeniegaTodo()
    {
        var guard = new AllowedDirectoryGuard(new SatPortSecurityOptions());

        Assert.Throws<UnauthorizedAccessException>(() => guard.ValidateAndNormalizeDirectory(_allowedDir));
    }

    [Fact]
    public void ValidateAndNormalizeFile_PermiteArchivoAutorizadoYBloqueaTraversalOInexistente()
    {
        var validFile = Path.Combine(_nestedDir, "factura.xml");
        File.WriteAllText(validFile, "<xml/>");
        var siblingFile = Path.Combine(_siblingDir, "secreto.xml");
        File.WriteAllText(siblingFile, "<xml/>");

        var guard = new AllowedDirectoryGuard(new SatPortSecurityOptions
        {
            AllowedDirectories = [_allowedDir]
        });

        Assert.Equal(Path.GetFullPath(validFile), guard.ValidateAndNormalizeFile(validFile));
        Assert.Throws<UnauthorizedAccessException>(() => guard.ValidateAndNormalizeFile(siblingFile));
        Assert.Throws<FileNotFoundException>(() => guard.ValidateAndNormalizeFile(Path.Combine(_nestedDir, "no_existe.xml")));
        Assert.Throws<ArgumentException>(() => guard.ValidateAndNormalizeFile(" "));
    }
}
