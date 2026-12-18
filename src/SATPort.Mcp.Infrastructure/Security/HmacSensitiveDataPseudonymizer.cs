using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SATPort.Mcp.Application.Abstractions;

namespace SATPort.Mcp.Infrastructure.Security;

/// <summary>
/// Seudonimizador determinista por proceso mediante HMAC-SHA256 (LFPDPPP 2025)
/// para ocultar RFCs y razones sociales antes de enviar respuestas al LLM cliente.
/// </summary>
public sealed partial class HmacSensitiveDataPseudonymizer : ISensitiveDataPseudonymizer
{
    private const string RfcGenericoNacional = "XAXX010101000";
    private const string RfcGenericoExtranjero = "XEXX010101000";

    private readonly byte[] _key;

    public HmacSensitiveDataPseudonymizer(SatPortSecurityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        IsEnabled = options.PseudonymizeSensitiveData;

        if (!IsEnabled)
        {
            _key = [];
            return;
        }

        _key = !string.IsNullOrWhiteSpace(options.PseudonymizationSalt)
            ? Encoding.UTF8.GetBytes(options.PseudonymizationSalt)
            : RandomNumberGenerator.GetBytes(32);
    }

    public bool IsEnabled { get; }

    [return: NotNullIfNotNull(nameof(rfc))]
    public string? PseudonymizeRfc(string? rfc)
    {
        if (!IsEnabled || string.IsNullOrWhiteSpace(rfc))
        {
            return rfc;
        }

        var normalized = rfc.Trim().ToUpperInvariant();
        if (IsGenericSatRfc(normalized))
        {
            return rfc;
        }

        var hex = ComputeShortHex("RFC:", normalized);
        var prefix = normalized.Length switch
        {
            12 => "RFC_PM_",
            13 => "RFC_PF_",
            _ => "RFC_XX_"
        };

        return string.Concat(prefix, hex);
    }

    [return: NotNullIfNotNull(nameof(name))]
    public string? PseudonymizeName(string? name)
    {
        if (!IsEnabled || string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        var normalized = name.Trim().ToUpperInvariant();
        var hex = ComputeShortHex("NAME:", normalized);
        return string.Concat("ENTIDAD_", hex);
    }

    [return: NotNullIfNotNull(nameof(text))]
    public string? ScrubFreeText(
        string? text,
        IReadOnlyDictionary<string, string>? knownReplacements = null)
    {
        if (!IsEnabled || string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        var result = text;
        if (knownReplacements is not null && knownReplacements.Count > 0)
        {
            foreach (var (original, replacement) in knownReplacements
                         .Where(static kv => !string.IsNullOrWhiteSpace(kv.Key))
                         .OrderByDescending(static kv => kv.Key.Length))
            {
                result = result.Replace(original, replacement, StringComparison.OrdinalIgnoreCase);
            }
        }

        result = SatRfcRegex().Replace(result, match =>
        {
            var candidate = match.Value;
            return IsGenericSatRfc(candidate.Trim().ToUpperInvariant())
                ? candidate
                : PseudonymizeRfc(candidate);
        });

        return result;
    }

    private string ComputeShortHex(string domainPrefix, string normalizedValue)
    {
        var payload = Encoding.UTF8.GetBytes(string.Concat(domainPrefix, normalizedValue));
        Span<byte> hash = stackalloc byte[32];
        HMACSHA256.HashData(_key, payload, hash);
        return Convert.ToHexString(hash[..4]);
    }

    private static bool IsGenericSatRfc(string normalizedRfc) =>
        string.Equals(normalizedRfc, RfcGenericoNacional, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(normalizedRfc, RfcGenericoExtranjero, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?<![A-Z0-9])[A-Z&Ñ]{3,4}\d{6}[A-Z0-9]{3}(?![A-Z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SatRfcRegex();
}
