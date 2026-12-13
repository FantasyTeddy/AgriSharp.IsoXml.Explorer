using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

/// <summary>Every partfield of a set as <see cref="TaskOverview.Field"/> describes it, in the order of the set.</summary>
internal static class FieldRows
{
    public static IReadOnlyList<FieldRow> Of(TaskDataSet set, IEnumerable<Diagnostic>? diagnostics = null, FieldMap? map = null)
    {
        var listed = diagnostics?.ToList();
        return [.. set.TaskData.Partfields.Select(p => TaskOverview.Field(set, p, listed, map))];
    }
}
