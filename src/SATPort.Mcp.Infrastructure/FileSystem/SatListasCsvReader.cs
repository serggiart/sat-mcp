using System.Globalization;
using System.Text;
using SATPort.Mcp.Application.Abstractions;
using SATPort.Mcp.Domain.Models;
using SATPort.Mcp.Infrastructure.Security;

namespace SATPort.Mcp.Infrastructure.FileSystem;

/// <summary>
/// Lector seguro y determinista de archivos CSV oficiales de Datos Abiertos del SAT
/// (Art. 69-B EFOS y Art. 69 Incumplidos), con detección automática UTF-8/Latin-1,
/// parser RFC-4180 acotado y salto de preámbulos institucionales.
/// </summary>
public sealed class SatListasCsvReader(SatPortSecurityOptions options) : ISatListasNegrasReader
{
    private const int MaxRecordCharacters = 65_536;

    public IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69B>> LeerArt69B(
        string normalizedCsvPath,
        CancellationToken cancellationToken = default)
    {
        return ParseWithEncodingFallback(
            normalizedCsvPath,
            (reader, ct) => ParseArt69BInternal(reader, ct),
            cancellationToken);
    }

    public IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69>> LeerArt69(
        string normalizedCsvPath,
        CancellationToken cancellationToken = default)
    {
        var fileNameHint = Path.GetFileNameWithoutExtension(normalizedCsvPath);
        return ParseWithEncodingFallback(
            normalizedCsvPath,
            (reader, ct) => ParseArt69Internal(reader, fileNameHint, ct),
            cancellationToken);
    }

    private T ParseWithEncodingFallback<T>(
        string normalizedCsvPath,
        Func<StreamReader, CancellationToken, T> parseFunc,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedCsvPath);

        var fileInfo = new FileInfo(normalizedCsvPath);
        if (!fileInfo.Exists)
        {
            throw new FileNotFoundException($"No se encontró el archivo CSV: '{normalizedCsvPath}'.", normalizedCsvPath);
        }

        if (fileInfo.Length > options.MaxCsvBytes)
        {
            throw new InvalidDataException(
                $"El archivo CSV '{Path.GetFileName(normalizedCsvPath)}' ({fileInfo.Length:N0} bytes) excede el límite permitido de {options.MaxCsvBytes:N0} bytes.");
        }

        using var stream = new FileStream(
            normalizedCsvPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 32_768,
            FileOptions.SequentialScan);

        var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        try
        {
            using var utf8Reader = new StreamReader(stream, strictUtf8, detectEncodingFromByteOrderMarks: false, bufferSize: 32_768, leaveOpen: true);
            return parseFunc(utf8Reader, cancellationToken);
        }
        catch (DecoderFallbackException)
        {
            stream.Position = 0;
            using var latin1Reader = new StreamReader(stream, Encoding.Latin1, detectEncodingFromByteOrderMarks: false, bufferSize: 32_768, leaveOpen: true);
            return parseFunc(latin1Reader, cancellationToken);
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69B>> ParseArt69BInternal(
        StreamReader streamReader,
        CancellationToken cancellationToken)
    {
        var csv = new Rfc4180RecordReader(streamReader);
        List<string>? headerRow = null;
        string[] normalizedHeaders = [];

        while (csv.TryReadRecord(cancellationToken, out var row))
        {
            var norm = row.Select(NormalizeHeader).ToArray();
            if (IsValidHeaderRow(norm))
            {
                headerRow = row;
                normalizedHeaders = norm;
                break;
            }
        }

        if (headerRow is null)
        {
            throw new InvalidDataException(
                "No se encontró una fila de encabezados válida con columna 'RFC' en el archivo CSV Art. 69-B.");
        }

        var idxRfc = FindExactOrPrefix(normalizedHeaders, static h => h == "rfc" || h == "rfc contribuyente" || h == "rfc del contribuyente");
        var idxNombre = FindIndex(normalizedHeaders, static h => h.Contains("nombre", StringComparison.Ordinal) || h.Contains("razon social", StringComparison.Ordinal));
        var idxSituacion = FindIndex(normalizedHeaders, static h => h.Contains("situacion", StringComparison.Ordinal) || h.Contains("estatus", StringComparison.Ordinal));

        var idxOficioPres = FindBestOficioIndex(normalizedHeaders, "presun");
        var idxPubSatPres = FindIndex(normalizedHeaders, static h => h.Contains("publicacion", StringComparison.Ordinal) && h.Contains("sat", StringComparison.Ordinal) && h.Contains("presunt", StringComparison.Ordinal));
        var idxPubDofPres = FindIndex(normalizedHeaders, static h => h.Contains("publicacion", StringComparison.Ordinal) && h.Contains("dof", StringComparison.Ordinal) && h.Contains("presunt", StringComparison.Ordinal));
        var idxOficioDesv = FindBestOficioIndex(normalizedHeaders, "desvirt");
        var idxOficioDef = FindBestOficioIndex(normalizedHeaders, "definitiv");
        var idxPubSatDef = FindIndex(normalizedHeaders, static h => h.Contains("publicacion", StringComparison.Ordinal) && h.Contains("sat", StringComparison.Ordinal) && h.Contains("definitiv", StringComparison.Ordinal));
        var idxPubDofDef = FindIndex(normalizedHeaders, static h => h.Contains("publicacion", StringComparison.Ordinal) && h.Contains("dof", StringComparison.Ordinal) && h.Contains("definitiv", StringComparison.Ordinal));
        var idxOficioSent = FindIndex(normalizedHeaders, static h => h.Contains("oficio", StringComparison.Ordinal) && (h.Contains("sentencia", StringComparison.Ordinal) || h.Contains("favorable", StringComparison.Ordinal)));

        var map = new Dictionary<string, List<RegistroArt69B>>(StringComparer.OrdinalIgnoreCase);

        while (csv.TryReadRecord(cancellationToken, out var row))
        {
            var rfc = GetCell(row, idxRfc)?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(rfc))
            {
                continue;
            }

            var nombre = GetCell(row, idxNombre)?.Trim() ?? string.Empty;
            var situacion = GetCell(row, idxSituacion)?.Trim();
            var oficioDef = GetNullableCell(row, idxOficioDef);
            var oficioPres = GetNullableCell(row, idxOficioPres);
            var oficioDesv = GetNullableCell(row, idxOficioDesv);
            var oficioSent = GetNullableCell(row, idxOficioSent);

            if (string.IsNullOrWhiteSpace(situacion))
            {
                situacion = oficioDef is not null ? "Definitivo"
                    : oficioSent is not null ? "Sentencia Favorable"
                    : oficioDesv is not null ? "Desvirtuado"
                    : oficioPres is not null ? "Presunto"
                    : "Desconocido";
            }

            var registro = new RegistroArt69B(
                Rfc: rfc,
                NombreContribuyente: nombre,
                Situacion: situacion,
                OficioPresuncion: oficioPres,
                PublicacionSatPresuntos: GetNullableCell(row, idxPubSatPres),
                PublicacionDofPresuntos: GetNullableCell(row, idxPubDofPres),
                OficioDesvirtuados: oficioDesv,
                OficioDefinitivos: oficioDef,
                PublicacionSatDefinitivos: GetNullableCell(row, idxPubSatDef),
                PublicacionDofDefinitivos: GetNullableCell(row, idxPubDofDef),
                OficioSentenciaFavorable: oficioSent);

            if (!map.TryGetValue(rfc, out var lista))
            {
                lista = [];
                map[rfc] = lista;
            }

            lista.Add(registro);
        }

        return map.ToDictionary(
            static kv => kv.Key,
            static kv => (IReadOnlyList<RegistroArt69B>)kv.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<RegistroArt69>> ParseArt69Internal(
        StreamReader streamReader,
        string fileNameHint,
        CancellationToken cancellationToken)
    {
        var csv = new Rfc4180RecordReader(streamReader);
        List<string>? headerRow = null;
        string[] normalizedHeaders = [];

        while (csv.TryReadRecord(cancellationToken, out var row))
        {
            var norm = row.Select(NormalizeHeader).ToArray();
            if (IsValidHeaderRow(norm))
            {
                headerRow = row;
                normalizedHeaders = norm;
                break;
            }
        }

        if (headerRow is null)
        {
            throw new InvalidDataException(
                "No se encontró una fila de encabezados válida con columna 'RFC' en el archivo CSV Art. 69.");
        }

        var idxRfc = FindExactOrPrefix(normalizedHeaders, static h => h == "rfc" || h == "rfc contribuyente" || h == "rfc del contribuyente");
        var idxRazon = FindIndex(normalizedHeaders, static h => h.Contains("razon social", StringComparison.Ordinal) || h.Contains("nombre", StringComparison.Ordinal));
        var idxTipoPersona = FindIndex(normalizedHeaders, static h => h.Contains("tipo", StringComparison.Ordinal) && h.Contains("persona", StringComparison.Ordinal));
        if (idxTipoPersona < 0)
        {
            idxTipoPersona = FindExactOrPrefix(normalizedHeaders, static h => h == "tipo");
        }

        var idxSupuesto = FindIndex(normalizedHeaders, static h => h.Contains("supuesto", StringComparison.Ordinal) || h.Contains("situacion", StringComparison.Ordinal) || h.Contains("estatus", StringComparison.Ordinal));
        var idxFecha = FindIndex(normalizedHeaders, static h => h.Contains("fecha", StringComparison.Ordinal));
        var idxEntidad = FindIndex(normalizedHeaders, static h => h.Contains("entidad", StringComparison.Ordinal) || h == "estado");

        var fallbackSupuesto = InferirSupuestoDesdeNombreArchivo(fileNameHint);
        var map = new Dictionary<string, List<RegistroArt69>>(StringComparer.OrdinalIgnoreCase);

        while (csv.TryReadRecord(cancellationToken, out var row))
        {
            var rfc = GetCell(row, idxRfc)?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(rfc))
            {
                continue;
            }

            var supuesto = GetNullableCell(row, idxSupuesto) ?? fallbackSupuesto;

            var registro = new RegistroArt69(
                Rfc: rfc,
                RazonSocial: GetCell(row, idxRazon)?.Trim() ?? string.Empty,
                TipoPersona: GetNullableCell(row, idxTipoPersona),
                Supuesto: supuesto,
                FechaPublicacion: GetNullableCell(row, idxFecha),
                EntidadFederativa: GetNullableCell(row, idxEntidad));

            if (!map.TryGetValue(rfc, out var lista))
            {
                lista = [];
                map[rfc] = lista;
            }

            lista.Add(registro);
        }

        return map.ToDictionary(
            static kv => kv.Key,
            static kv => (IReadOnlyList<RegistroArt69>)kv.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    private static string InferirSupuestoDesdeNombreArchivo(string fileNameHint)
    {
        var norm = NormalizeHeader(fileNameHint.Replace('_', ' ').Replace('-', ' '));
        if (norm.Contains("no localizado", StringComparison.Ordinal) || norm.Contains("nolocalizado", StringComparison.Ordinal))
        {
            return "No localizado";
        }

        if (norm.Contains("firme", StringComparison.Ordinal))
        {
            return "Firmes";
        }

        if (norm.Contains("exigible", StringComparison.Ordinal))
        {
            return "Exigibles";
        }

        if (norm.Contains("condonad", StringComparison.Ordinal))
        {
            return "Condonados";
        }

        if (norm.Contains("cancelad", StringComparison.Ordinal))
        {
            return "Cancelados";
        }

        if (norm.Contains("sentencia", StringComparison.Ordinal))
        {
            return "Sentencias";
        }

        return "Incumplido Art. 69";
    }

    private static bool IsValidHeaderRow(string[] normalizedHeaders)
    {
        var hasRfc = normalizedHeaders.Any(static h =>
            h == "rfc" || h == "rfc contribuyente" || h == "rfc del contribuyente");
        if (!hasRfc)
        {
            return false;
        }

        return normalizedHeaders.Any(static h =>
            h.Contains("nombre", StringComparison.Ordinal) ||
            h.Contains("contribuyente", StringComparison.Ordinal) ||
            h.Contains("razon social", StringComparison.Ordinal) ||
            h.Contains("situacion", StringComparison.Ordinal) ||
            h.Contains("supuesto", StringComparison.Ordinal));
    }

    private static int FindBestOficioIndex(string[] headers, string keyword)
    {
        var satIdx = FindIndex(headers, h =>
            h.Contains("oficio", StringComparison.Ordinal) &&
            h.Contains(keyword, StringComparison.Ordinal) &&
            !h.Contains("dof", StringComparison.Ordinal));

        if (satIdx >= 0)
        {
            return satIdx;
        }

        return FindIndex(headers, h =>
            h.Contains("oficio", StringComparison.Ordinal) &&
            h.Contains(keyword, StringComparison.Ordinal));
    }

    private static int FindExactOrPrefix(string[] headers, Func<string, bool> predicate)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            if (predicate(headers[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static int FindIndex(string[] headers, Func<string, bool> predicate)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            if (predicate(headers[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static string? GetCell(List<string> row, int index) =>
        index >= 0 && index < row.Count ? row[index] : null;

    private static string? GetNullableCell(List<string> row, int index)
    {
        var val = GetCell(row, index)?.Trim();
        return string.IsNullOrWhiteSpace(val) ? null : val;
    }

    private static string NormalizeHeader(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var trimmed = raw.Trim().TrimStart('\uFEFF').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(trimmed.Length);
        var prevSpace = false;

        foreach (var ch in trimmed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                sb.Append(char.ToLowerInvariant(ch));
                prevSpace = false;
            }
        }

        return sb.ToString().Trim().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Máquina de estados RFC-4180 en streaming sobre <see cref="StreamReader"/> con
    /// límite estricto de caracteres por registro y detección de comillas sin cerrar al EOF.
    /// </summary>
    private sealed class Rfc4180RecordReader(StreamReader reader)
    {
        private bool _hasLookahead;
        private int _lookaheadChar;
        private bool _isFirstChar = true;

        public bool TryReadRecord(CancellationToken cancellationToken, out List<string> fields)
        {
            fields = [];
            var first = ReadNextChar();
            if (first < 0)
            {
                return false;
            }

            if (_isFirstChar)
            {
                _isFirstChar = false;
                if (first == '\uFEFF')
                {
                    first = ReadNextChar();
                    if (first < 0)
                    {
                        return false;
                    }
                }
            }
            else
            {
                // Ignorar líneas completamente vacías entre registros si existieran? No, solo avanzar en el registro actual.
            }

            var currentField = new StringBuilder();
            var state = CsvState.StartOfField;
            var recordCharCount = 0;

            var chInt = first;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (chInt < 0)
                {
                    if (state == CsvState.InQuotes)
                    {
                        throw new InvalidDataException(
                            "CSV malformado: comillas dobles sin cerrar al final del archivo.");
                    }

                    fields.Add(currentField.ToString());
                    return true;
                }

                var ch = (char)chInt;
                recordCharCount++;
                if (recordCharCount > MaxRecordCharacters)
                {
                    throw new InvalidDataException(
                        $"CSV malformado: un registro excede el límite máximo de {MaxRecordCharacters:N0} caracteres.");
                }

                switch (state)
                {
                    case CsvState.StartOfField:
                        if (ch == '"')
                        {
                            state = CsvState.InQuotes;
                        }
                        else if (ch == ',')
                        {
                            fields.Add(string.Empty);
                        }
                        else if (ch == '\r')
                        {
                            ConsumeOptionalLineFeed();
                            fields.Add(string.Empty);
                            return true;
                        }
                        else if (ch == '\n')
                        {
                            fields.Add(string.Empty);
                            return true;
                        }
                        else
                        {
                            currentField.Append(ch);
                            state = CsvState.InUnquotedField;
                        }
                        break;

                    case CsvState.InUnquotedField:
                        if (ch == ',')
                        {
                            fields.Add(currentField.ToString());
                            currentField.Clear();
                            state = CsvState.StartOfField;
                        }
                        else if (ch == '\r')
                        {
                            ConsumeOptionalLineFeed();
                            fields.Add(currentField.ToString());
                            return true;
                        }
                        else if (ch == '\n')
                        {
                            fields.Add(currentField.ToString());
                            return true;
                        }
                        else
                        {
                            currentField.Append(ch);
                        }
                        break;

                    case CsvState.InQuotes:
                        if (ch == '"')
                        {
                            state = CsvState.QuoteInQuotes;
                        }
                        else
                        {
                            currentField.Append(ch);
                        }
                        break;

                    case CsvState.QuoteInQuotes:
                        if (ch == '"')
                        {
                            currentField.Append('"');
                            state = CsvState.InQuotes;
                        }
                        else if (ch == ',')
                        {
                            fields.Add(currentField.ToString());
                            currentField.Clear();
                            state = CsvState.StartOfField;
                        }
                        else if (ch == '\r')
                        {
                            ConsumeOptionalLineFeed();
                            fields.Add(currentField.ToString());
                            return true;
                        }
                        else if (ch == '\n')
                        {
                            fields.Add(currentField.ToString());
                            return true;
                        }
                        else
                        {
                            currentField.Append(ch);
                            state = CsvState.InUnquotedField;
                        }
                        break;
                }

                chInt = ReadNextChar();
            }
        }

        private void ConsumeOptionalLineFeed()
        {
            var next = PeekNextChar();
            if (next == '\n')
            {
                _ = ReadNextChar();
            }
        }

        private int PeekNextChar()
        {
            if (!_hasLookahead)
            {
                _lookaheadChar = reader.Read();
                _hasLookahead = true;
            }

            return _lookaheadChar;
        }

        private int ReadNextChar()
        {
            if (_hasLookahead)
            {
                _hasLookahead = false;
                return _lookaheadChar;
            }

            return reader.Read();
        }

        private enum CsvState
        {
            StartOfField,
            InUnquotedField,
            InQuotes,
            QuoteInQuotes
        }
    }
}
