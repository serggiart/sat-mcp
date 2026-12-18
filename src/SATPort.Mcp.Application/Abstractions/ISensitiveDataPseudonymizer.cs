using System.Diagnostics.CodeAnalysis;

namespace SATPort.Mcp.Application.Abstractions;

public interface ISensitiveDataPseudonymizer
{
    bool IsEnabled { get; }

    [return: NotNullIfNotNull(nameof(rfc))]
    string? PseudonymizeRfc(string? rfc);

    [return: NotNullIfNotNull(nameof(name))]
    string? PseudonymizeName(string? name);

    [return: NotNullIfNotNull(nameof(text))]
    string? ScrubFreeText(
        string? text,
        IReadOnlyDictionary<string, string>? knownReplacements = null);
}
