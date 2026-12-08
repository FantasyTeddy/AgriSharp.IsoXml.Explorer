using System.Globalization;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Where a diagnostic leads in the model tree.</summary>
/// <param name="Element">The element the tree shows: the one the diagnostic is about, or the main element holding it.</param>
/// <param name="Within">
/// The path below <paramref name="Element"/> of the element the diagnostic is about, e.g. <c>TZN[0]/PDV[0]</c>, or
/// <see langword="null"/> if it is about <paramref name="Element"/> itself or the path is not known.
/// </param>
public sealed record ElementTarget(IsoElement Element, string? Within)
{
    /// <summary>
    /// <see cref="Within"/> for reading, e.g. "PDV 1 in TZN 1" for <c>TZN[0]/PDV[0]</c>: the innermost first, counted
    /// from 1 among the children with the same code.
    /// </summary>
    public string? WithinText => Within is null
        ? null
        : string.Join(" in ", Within.Split('/').Reverse().Select(segment =>
            segment.IndexOf('[', StringComparison.Ordinal) is var open and > 0
            && int.TryParse(segment.AsSpan(open + 1, segment.Length - open - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                ? string.Create(CultureInfo.InvariantCulture, $"{segment[..open]} {index + 1}")
                : segment));
}

/// <summary>Finds the element of the model tree a diagnostic is about.</summary>
/// <remarks>
/// The element path of a diagnostic counts the elements of each code in their file: <c>ISO11783_TaskData/TSK[1]</c>
/// is the second task in TASKDATA.XML, <c>XFC/PFD[2]</c> the third partfield of the external file the location names.
/// The path is followed first, because it tells duplicates of an ID apart; the element's ID, through
/// <see cref="IsoTaskData.Find(IsoId)"/>, is used when the path does not lead to an element.
/// </remarks>
public sealed class ElementLocator
{
    private const string ExternalFileRoot = "XFC";

    private readonly TaskDataSet _set;
    private readonly Dictionary<(string File, string Code, int Index), IsoElement> _byPosition = [];

    // The diagnostics list asks on every render; the ID fallback walks the whole model.
    private readonly Dictionary<Diagnostic, ElementTarget?> _located = new(ReferenceEqualityComparer.Instance);

    /// <summary>Indexes the main elements of a set by their position in their file.</summary>
    public ElementLocator(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        _set = set;
        var counts = new Dictionary<(string File, string Code), int>();
        foreach (var group in ModelTree.Groups(set))
        {
            foreach (var element in group.Elements)
            {
                // Assumption: the model keeps the elements of one file in their order in that file.
                var file = set.GetExternalFile(element)?.ToUpperInvariant() ?? "";
                counts.TryGetValue((file, group.Code), out var index);
                counts[(file, group.Code)] = index + 1;
                _byPosition[(file, group.Code, index)] = element;
            }
        }
    }

    /// <summary>The element a diagnostic is about, or <see langword="null"/> if the tree does not show it.</summary>
    public ElementTarget? Locate(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (!_located.TryGetValue(diagnostic, out var target))
        {
            target = Find(diagnostic.Location);
            _located[diagnostic] = target;
        }

        return target;
    }

    private ElementTarget? Find(DiagnosticLocation location)
    {
        if (location.ElementPath is { } path && ByPath(path, location.FilePath) is { } target)
        {
            return target;
        }

        return location.ElementId is { } id && _set.TaskData.Find(id) is { } found ? ByParent(found) : null;
    }

    private ElementTarget? ByPath(string path, string? filePath)
    {
        var segments = path.Split('/');
        if (segments.Length < 2 || Segment(segments[1]) is not { } top)
        {
            return null;
        }

        var file = segments[0] == ExternalFileRoot ? FileName(filePath) : "";
        if (file is null || !_byPosition.TryGetValue((file, top.Code, top.Index), out var element))
        {
            return null;
        }

        return new ElementTarget(element, segments.Length > 2 ? string.Join('/', segments[2..]) : null);
    }

    // Walks up to the element directly in TASKDATA, if the tree shows it.
    private static ElementTarget? ByParent(IsoElement element)
    {
        var top = element;
        while (top.Parent is { Parent: not null } parent)
        {
            top = parent;
        }

        return ModelTree.Shows(top) && top.Parent is IsoTaskData ? new ElementTarget(top, null) : null;
    }

    private static (string Code, int Index)? Segment(string segment)
    {
        var open = segment.IndexOf('[', StringComparison.Ordinal);
        return open > 0
            && segment.EndsWith(']')
            && int.TryParse(segment.AsSpan(open + 1, segment.Length - open - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            ? (segment[..open], index)
            : null;
    }

    // E.g. "TASKDATA/PFD00001.XML" -> "PFD00001".
    private static string? FileName(string? filePath) =>
        filePath is null ? null : Path.GetFileNameWithoutExtension(filePath.Replace('\\', '/')).ToUpperInvariant();
}
