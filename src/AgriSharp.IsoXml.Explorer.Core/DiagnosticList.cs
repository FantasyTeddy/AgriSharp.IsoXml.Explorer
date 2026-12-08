using System.Globalization;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Builds the one list of diagnostics the app shows for a set.</summary>
public static class DiagnosticList
{
    /// <summary>
    /// The diagnostics of loading, or after validation: the validation result, followed by each load diagnostic that
    /// validation does not repeat.
    /// </summary>
    /// <remarks>
    /// The library's guide advises replacing the load diagnostics with the validation result. But validation does not
    /// repeat what only reading the files can find, such as preserved unknown content or a stray subfolder, and those
    /// would disappear. A repeated problem has the same code, element path and element ID in both lists (only the
    /// folder and the line differ), so it is matched on those; a problem without an element on its code and file name.
    /// Each validation diagnostic matches at most one load diagnostic, so that two of a kind stay two.
    /// </remarks>
    public static IReadOnlyList<DiagnosticEntry> Create(IReadOnlyList<Diagnostic> loading, IReadOnlyList<Diagnostic>? validation)
    {
        ArgumentNullException.ThrowIfNull(loading);
        if (validation is null)
        {
            return [.. loading.Select(d => new DiagnosticEntry(d, DiagnosticOrigin.Loading))];
        }

        // Load diagnostics by key, in their order; each validation diagnostic takes the first unmatched one.
        var read = loading.GroupBy(Key).ToDictionary(g => g.Key, g => new Queue<Diagnostic>(g));
        var matched = new HashSet<Diagnostic>(ReferenceEqualityComparer.Instance);
        var entries = new List<DiagnosticEntry>(validation.Count + loading.Count);
        foreach (var diagnostic in validation)
        {
            Diagnostic? readAt = null;
            if (read.TryGetValue(Key(diagnostic), out var queue) && queue.Count > 0)
            {
                readAt = queue.Dequeue();
                matched.Add(readAt);
            }

            entries.Add(new DiagnosticEntry(diagnostic, DiagnosticOrigin.Validation, readAt?.Location));
        }

        entries.AddRange(loading.Where(d => !matched.Contains(d)).Select(d => new DiagnosticEntry(d, DiagnosticOrigin.Loading)));
        return entries;
    }

    /// <summary>How many entries have each severity.</summary>
    public static (int Errors, int Warnings, int Infos) Count(IEnumerable<DiagnosticEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var errors = 0;
        var warnings = 0;
        var infos = 0;
        foreach (var entry in entries)
        {
            switch (entry.Diagnostic.Severity)
            {
                case DiagnosticSeverity.Error:
                    errors++;
                    break;
                case DiagnosticSeverity.Warning:
                    warnings++;
                    break;
                default:
                    infos++;
                    break;
            }
        }

        return (errors, warnings, infos);
    }

    /// <summary>A sentence on how many problems a list holds, e.g. "4 errors, 2 warnings and 2 notes."</summary>
    public static string Describe(IEnumerable<DiagnosticEntry> entries)
    {
        var (errors, warnings, infos) = Count(entries);
        var parts = new List<string>(3);
        if (errors > 0)
        {
            parts.Add(Plural(errors, "error", "errors"));
        }

        if (warnings > 0)
        {
            parts.Add(Plural(warnings, "warning", "warnings"));
        }

        if (infos > 0)
        {
            parts.Add(Plural(infos, "note", "notes"));
        }

        return parts.Count switch
        {
            0 => "No problems found.",
            1 => $"{parts[0]}.",
            _ => $"{string.Join(", ", parts[..^1])} and {parts[^1]}.",
        };
    }

    private static string Plural(int count, string one, string many) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? one : many)}");

    // The file is part of the key: elements of external files have the same paths in every file.
    private static (string Code, string? File, string? Path, string? Id) Key(Diagnostic diagnostic)
    {
        var location = diagnostic.Location;
        return (diagnostic.Code, FileName(location.FilePath), location.ElementPath, location.ElementId?.ToString());
    }

    // Loading names the file with its folder inside the archive, validation without; names match ignoring case.
    private static string? FileName(string? path) =>
        path is null ? null : path[(path.LastIndexOfAny(['/', '\\']) + 1)..].ToUpperInvariant();

    /// <summary>The entries by the main element they lead to (see <see cref="ElementLocator"/>); others are left out.</summary>
    public static IReadOnlyDictionary<IsoElement, IReadOnlyList<DiagnosticEntry>> ByElement(
        IReadOnlyList<DiagnosticEntry> entries, ElementLocator locator)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(locator);
        var result = new Dictionary<IsoElement, IReadOnlyList<DiagnosticEntry>>(ReferenceEqualityComparer.Instance);
        foreach (var group in entries.GroupBy(e => locator.Locate(e.Diagnostic)?.Element))
        {
            if (group.Key is { } element)
            {
                result[element] = [.. group];
            }
        }

        return result;
    }
}
