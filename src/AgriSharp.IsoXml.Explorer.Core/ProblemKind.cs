using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>The problems of one kind, i.e. with the same code, as the problems view groups them.</summary>
/// <param name="Descriptor">What the library says about the kind: its code, title and documentation.</param>
/// <param name="Severity">The severity of these problems.</param>
/// <param name="Entries">The problems; those about the same element, or the same file, follow each other.</param>
public sealed record ProblemKind(DiagnosticDescriptor Descriptor, DiagnosticSeverity Severity, IReadOnlyList<DiagnosticEntry> Entries)
{
    /// <summary>
    /// The entries by kind: errors before warnings before notes, and of the same severity the kind with the most
    /// problems first.
    /// </summary>
    public static IReadOnlyList<ProblemKind> Of(IEnumerable<DiagnosticEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return
        [
            .. entries
                .GroupBy(e => (e.Diagnostic.Code, e.Diagnostic.Severity))
                .Select(g => new ProblemKind(g.First().Diagnostic.Descriptor, g.Key.Severity, [.. g.GroupBy(Subject).SelectMany(s => s)]))
                .OrderByDescending(k => k.Severity)
                .ThenByDescending(k => k.Entries.Count),
        ];
    }

    /// <summary>The first problems of the kind, by what they are about.</summary>
    /// <param name="count">How many problems, not how many elements.</param>
    public IReadOnlyList<ProblemSubject> First(int count) =>
    [
        .. Entries.Take(count).GroupBy(Subject).Select(g => new ProblemSubject(g.Key.Element, g.Key.File, [.. g])),
    ];

    // The element the page shows for a problem; without one, the file. Elements are equal only if they are the same.
    private static (IsoElement? Element, string? File) Subject(DiagnosticEntry entry) =>
        ElementTarget.Of(entry.Diagnostic) is { } target ? (target.Element, null) : (null, entry.Diagnostic.Location.FilePath);
}

/// <summary>What some problems of a kind are about.</summary>
/// <param name="Element">The element that the page shows for them, if any.</param>
/// <param name="File">Without an element: the file or folder, if they are about one; else they are about the set.</param>
/// <param name="Entries">The problems.</param>
public sealed record ProblemSubject(IsoElement? Element, string? File, IReadOnlyList<DiagnosticEntry> Entries);
