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
    /// would disappear. A repeated problem has the same code, file, element path and element ID in both lists (only the
    /// line differs), so it is matched on those.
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
        var parts = Counted(entries).Select(c => c.Text).ToList();
        return parts.Count == 0 ? "No problems found." : $"{Joined(parts)}.";
    }

    /// <summary>Numbers of errors and warnings as text, e.g. "4 errors and 2 warnings"; empty without any.</summary>
    public static string DescribeCounts(int errors, int warnings) => Joined(Counted((errors, warnings, 0)).Select(c => c.Text).ToList());

    private static string Joined(List<string> parts) =>
        parts.Count < 2 ? string.Concat(parts) : $"{string.Join(", ", parts[..^1])} and {parts[^1]}";

    /// <summary>How many problems of each severity a list holds, as text, e.g. "4 errors"; the most severe first, none left out.</summary>
    public static IReadOnlyList<(DiagnosticSeverity Severity, string Text)> Counted(IEnumerable<DiagnosticEntry> entries) => Counted(Count(entries));

    private static IReadOnlyList<(DiagnosticSeverity Severity, string Text)> Counted((int Errors, int Warnings, int Infos) counts)
    {
        var (errors, warnings, infos) = counts;
        (DiagnosticSeverity Severity, int Count, string One, string Many)[] all =
        [
            (DiagnosticSeverity.Error, errors, "error", "errors"),
            (DiagnosticSeverity.Warning, warnings, "warning", "warnings"),
            (DiagnosticSeverity.Info, infos, "note", "notes"),
        ];
        return [.. all.Where(c => c.Count > 0).Select(c => (c.Severity, Counts.Of(c.Count, c.One, c.Many)))];
    }

    // The file is part of the key: elements of external files have the same paths in every file. Loading and
    // validation name a file alike, with its folder in the zip file or folder.
    private static (string Code, string? File, string? Path, string? Id) Key(Diagnostic diagnostic)
    {
        var location = diagnostic.Location;
        return (diagnostic.Code, location.FilePath, location.ElementPath, location.ElementId?.ToString());
    }

    /// <summary>
    /// The diagnostics about what <see cref="ScopeContents.Covers"/> (the scope, its tasks, partfields and devices) or
    /// anything inside it, in their order; not those about the set as a whole, its files or another element.
    /// </summary>
    public static IReadOnlyList<DiagnosticEntry> About(IReadOnlyList<DiagnosticEntry> entries, ScopeContents scope)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(scope);
        return [.. entries.Where(e => ElementTarget.Of(e.Diagnostic)?.Element is { } element && scope.Covers(element))];
    }

    /// <summary>The names that files in several folders share, ignoring case, e.g. a second TASKDATA.XML in a zip file.</summary>
    /// <param name="paths">The files' paths, as <see cref="SetFileInfo.Name"/> gives them.</param>
    public static IReadOnlySet<string> SharedNames(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return paths.GroupBy(FileName, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Skip(1).Any())
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    internal static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>The entries by the element they lead to (see <see cref="ElementTarget.Of"/>); others are left out.</summary>
    public static IReadOnlyDictionary<IsoElement, IReadOnlyList<DiagnosticEntry>> ByElement(IReadOnlyList<DiagnosticEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var result = new Dictionary<IsoElement, IReadOnlyList<DiagnosticEntry>>(ReferenceEqualityComparer.Instance);
        foreach (var group in entries.GroupBy(e => ElementTarget.Of(e.Diagnostic)?.Element))
        {
            if (group.Key is { } element)
            {
                result[element] = [.. group];
            }
        }

        return result;
    }
}
