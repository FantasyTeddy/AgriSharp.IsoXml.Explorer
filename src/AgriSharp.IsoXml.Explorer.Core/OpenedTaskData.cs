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
    }

    /// <summary>The name of the file or folder that was opened.</summary>
    public string Name { get; }

    /// <summary>The loaded set. A zip archive is read from memory on demand, so the set keeps its content.</summary>
    public TaskDataSet Set { get; }

    /// <summary>The diagnostics that loading reported.</summary>
    public IReadOnlyList<Diagnostic> LoadDiagnostics { get; }
}
