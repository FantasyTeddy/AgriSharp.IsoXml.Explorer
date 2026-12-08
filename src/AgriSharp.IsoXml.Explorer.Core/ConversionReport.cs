using System.Globalization;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What converting a set to another version reported.</summary>
/// <param name="From">The version before the conversion, e.g. <c>4.3</c>.</param>
/// <param name="To">The version converted to.</param>
/// <param name="Entries">What the conversion changed, or with errors, why nothing changed.</param>
public sealed record ConversionReport(string From, IsoVersion To, IReadOnlyList<DiagnosticEntry> Entries)
{
    /// <summary>Whether the conversion was refused: it reported errors, and the set did not change.</summary>
    public bool Refused => Entries.Any(e => e.Diagnostic.Severity == DiagnosticSeverity.Error);

    /// <summary>The version converted to as the set states it after a conversion, e.g. <c>3.3</c>.</summary>
    public string ToText => string.Create(CultureInfo.InvariantCulture, $"{(int)To}.3");

    internal static ConversionReport Create(string from, IsoVersion to, IReadOnlyList<Diagnostic> diagnostics) =>
        new(from, to, [.. diagnostics.Select(d => new DiagnosticEntry(d, DiagnosticOrigin.Conversion))]);
}
