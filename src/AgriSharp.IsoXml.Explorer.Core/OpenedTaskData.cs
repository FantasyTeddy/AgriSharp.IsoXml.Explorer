using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A task data set the user opened, with what loading it reported.</summary>
public sealed class OpenedTaskData
{
    internal OpenedTaskData(string name, LoadResult loaded)
    {
        Name = name;
        Set = loaded.TaskDataSet;
        LoadDiagnostics = loaded.Diagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, null);
    }

    /// <summary>The name of the file or folder that was opened.</summary>
    public string Name { get; }

    /// <summary>The loaded set. A zip archive is read from memory on demand, so the set keeps its content.</summary>
    public TaskDataSet Set { get; }

    /// <summary>The diagnostics that loading reported.</summary>
    public IReadOnlyList<Diagnostic> LoadDiagnostics { get; }

    /// <summary>The diagnostics of the last validation, or <see langword="null"/> if the set was not validated.</summary>
    public IReadOnlyList<Diagnostic>? ValidationDiagnostics { get; private set; }

    /// <summary>When the set was last validated.</summary>
    public DateTimeOffset? ValidatedAt { get; private set; }

    /// <summary>The diagnostics to show: those of loading, or after validation those of both (see <see cref="DiagnosticList"/>).</summary>
    public IReadOnlyList<DiagnosticEntry> Diagnostics { get; private set; } = [];

    /// <summary>Finds the elements diagnostics are about; built when first needed.</summary>
    public ElementLocator Locator => _locator ??= new ElementLocator(Set);

    private ElementLocator? _locator;

    internal void SetValidation(IReadOnlyList<Diagnostic> diagnostics, DateTimeOffset at)
    {
        ValidationDiagnostics = diagnostics;
        ValidatedAt = at;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, diagnostics);
    }
}
