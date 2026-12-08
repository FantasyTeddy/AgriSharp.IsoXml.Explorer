using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// A task data set the user opened, with what loading it reported; or a revision of it, made by converting the set to
/// another version.
/// </summary>
/// <remarks>
/// A conversion changes the set in place, so it is shown as a new instance: everything the page derived from the
/// previous one is derived again. The source it was read from is kept, so that the original can be read again.
/// </remarks>
public sealed class OpenedTaskData
{
    internal OpenedTaskData(string name, LoadResult loaded, SourceListing source, Func<CancellationToken, Task<LoadResult>> reload)
    {
        Name = name;
        Source = source;
        Set = loaded.TaskDataSet;
        LoadDiagnostics = loaded.Diagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, null);
        Reload = reload;
    }

    private OpenedTaskData(OpenedTaskData converted, ConversionReport conversion, IReadOnlyList<Diagnostic> loadDiagnostics)
    {
        Name = converted.Name;
        Source = converted.Source;
        Set = converted.Set;
        LoadDiagnostics = loadDiagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, null);
        Reload = converted.Reload;
        Conversion = conversion;
    }

    /// <summary>The name of the file or folder that was opened.</summary>
    public string Name { get; }

    /// <summary>The files of the opened zip file or folder, as they are stored there; a conversion does not change them.</summary>
    public SourceListing Source { get; }

    /// <summary>The loaded set. A zip archive is read from memory on demand, so the set keeps its content.</summary>
    public TaskDataSet Set { get; }

    /// <summary>
    /// The diagnostics that loading reported. For a converted set, only what validation cannot repeat (see
    /// <see cref="LoadOnlyCodes"/>), and of that only what is not about an element the conversion removed: the rest no
    /// longer describes the set, and validating the converted set reports it again where it still applies.
    /// </summary>
    public IReadOnlyList<Diagnostic> LoadDiagnostics { get; }

    /// <summary>The diagnostics of the last validation, or <see langword="null"/> if the set was not validated.</summary>
    public IReadOnlyList<Diagnostic>? ValidationDiagnostics { get; private set; }

    /// <summary>When the set was last validated.</summary>
    public DateTimeOffset? ValidatedAt { get; private set; }

    /// <summary>The diagnostics to show: those of loading, or after validation those of both (see <see cref="DiagnosticList"/>).</summary>
    public IReadOnlyList<DiagnosticEntry> Diagnostics { get; private set; } = [];

    /// <summary>The conversion that made this revision, or <see langword="null"/> for the set as it was opened.</summary>
    public ConversionReport? Conversion { get; }

    /// <summary>Reads the opened file or folder again, as it was before any conversion.</summary>
    internal Func<CancellationToken, Task<LoadResult>> Reload { get; }

    internal void SetValidation(IReadOnlyList<Diagnostic> diagnostics, DateTimeOffset at)
    {
        ValidationDiagnostics = diagnostics;
        ValidatedAt = at;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, diagnostics);
    }

    /// <summary>
    /// The codes of what only reading the source can find, which validation does not repeat: values that cannot be
    /// read, preserved unknown content, the encoding, how the set's files were chosen, and the names of external files.
    /// The list is the one the library's guide to diagnostics gives.
    /// </summary>
    internal static readonly IReadOnlySet<string> LoadOnlyCodes = new HashSet<string>(
        ["ISOX1001", "ISOX1003", "ISOX1004", "ISOX5001", "ISOX5002", "ISOX5003", "ISOX5005", "ISOX5007", "ISOX5008", "ISOX5017", "ISOX5018"],
        StringComparer.Ordinal);

    /// <summary>The revision of this set after it was converted in place.</summary>
    internal OpenedTaskData Converted(ConversionReport conversion) =>
        new(this, conversion, [.. LoadDiagnostics.Where(d => LoadOnlyCodes.Contains(d.Code) && (d.Element is null || InSet(d.Element)))]);

    // Whether an element is still part of the set: the conversion detaches what it removes.
    private bool InSet(IsoElement element)
    {
        var top = element;
        while (top.Parent is { } parent)
        {
            top = parent;
        }

        return ReferenceEquals(top, Set.TaskData) || ReferenceEquals(top, Set.LinkList);
    }
}
