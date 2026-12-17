using System.IO.Compression;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.Infrastructure.FileSystem;

/// <summary>
/// Escanea archivos .xml y archivos comprimidos .zip dentro de un directorio autorizado
/// aplicando límites de tamaño/entradas y sin cargar lotes masivos completos en memoria.
/// </summary>
public sealed class FileSystemCfdiReader(SatPortSecurityOptions options) : ICfdiFileReader
{
    public void EnumerateXmlSources(
        string normalizedDirectory,
        bool incluirSubcarpetas,
        Action<string, Stream> onXmlStream,
        Action<ArchivoCfdiError> onError,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(onXmlStream);
        ArgumentNullException.ThrowIfNull(onError);

        var searchOption = incluirSubcarpetas
            ? SearchOption.AllDirectories
            : SearchOption.TopDirectoryOnly;

        var files = Directory.EnumerateFiles(normalizedDirectory, "*.*", searchOption)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

        foreach (var filePath in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ext = Path.GetExtension(filePath);
            var relativeName = Path.GetRelativePath(normalizedDirectory, filePath);

            if (ext.Equals(".xml", StringComparison.OrdinalIgnoreCase))
            {
                ProcessXmlFile(filePath, relativeName, onXmlStream, onError);
            }
            else if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                ProcessZipFile(filePath, relativeName, onXmlStream, onError, cancellationToken);
            }
        }
    }

    public void EnumerateZipXmlSources(
        string normalizedZipFile,
        Action<string, Stream> onXmlStream,
        Action<ArchivoCfdiError> onError,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(onXmlStream);
        ArgumentNullException.ThrowIfNull(onError);

        var zipName = Path.GetFileName(normalizedZipFile);
        ProcessZipFile(normalizedZipFile, zipName, onXmlStream, onError, cancellationToken);
    }

    private void ProcessXmlFile(
        string filePath,
        string displayName,
        Action<string, Stream> onXmlStream,
        Action<ArchivoCfdiError> onError)
    {
        try
        {
            var info = new FileInfo(filePath);
            if (info.Length > options.MaxXmlBytes)
            {
                onError(new ArchivoCfdiError(
                    displayName,
                    "ARCHIVO_EXCEDE_LIMITE",
                    $"El archivo supera el límite permitido de {options.MaxXmlBytes:N0} bytes."));
                return;
            }

            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16_384,
                FileOptions.SequentialScan);

            onXmlStream(displayName, stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            onError(new ArchivoCfdiError(displayName, "ERROR_LECTURA_ARCHIVO", ex.Message));
        }
    }

    private void ProcessZipFile(
        string zipPath,
        string relativeZipName,
        Action<string, Stream> onXmlStream,
        Action<ArchivoCfdiError> onError,
        CancellationToken cancellationToken)
    {
        try
        {
            using var zipStream = new FileStream(
                zipPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 32_768,
                FileOptions.SequentialScan);

            using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: false);
            var xmlCount = 0;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrEmpty(entry.Name)
                    || entry.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                    || entry.Name.StartsWith("._", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var entryDisplayName = $"{relativeZipName}::{entry.FullName}";
                xmlCount++;
                if (xmlCount > options.MaxZipEntriesPerArchive)
                {
                    onError(new ArchivoCfdiError(
                        relativeZipName,
                        "ZIP_EXCEDE_ENTRADAS",
                        $"El archivo ZIP supera el máximo de {options.MaxZipEntriesPerArchive:N0} XMLs permitidos."));
                    break;
                }

                if (entry.Length > options.MaxXmlBytes)
                {
                    onError(new ArchivoCfdiError(
                        entryDisplayName,
                        "ARCHIVO_EXCEDE_LIMITE",
                        $"La entrada ZIP supera el límite permitido de {options.MaxXmlBytes:N0} bytes."));
                    continue;
                }

                using var entryStream = entry.Open();
                onXmlStream(entryDisplayName, entryStream);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            onError(new ArchivoCfdiError(relativeZipName, "ZIP_CORRUPTO", ex.Message));
        }
    }
}
