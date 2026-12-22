using System.Globalization;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Where a diagnostic leads in the model tree.</summary>
/// <param name="Element">The element the page shows: the one the diagnostic is about, or the element of the root holding it.</param>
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

    /// <summary>
    /// Where a diagnostic leads: the element of the root that holds its <see cref="Diagnostic.Element"/>, or
    /// <see langword="null"/> if it has none or the page does not show it (e.g. the link list or the root).
    /// </summary>
    public static ElementTarget? Of(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (diagnostic.Element is not { } element)
        {
            return null;
        }

        var top = element;
        while (top.Parent is { Parent: not null } parent)
        {
            top = parent;
        }

        if (top.Parent is not IsoTaskData || !ModelTree.Shows(top))
        {
            return null;
        }

        // The element path names the element below the root's, e.g. ISO11783_TaskData/TSK[0]/TZN[0]/PDV[0] or, in an
        // external file, XFC/PFD[2]/PLN[0]: the segments after the root's element.
        var within = !ReferenceEquals(top, element) && diagnostic.Location.ElementPath?.Split('/') is { Length: > 2 } segments
            ? string.Join('/', segments[2..])
            : null;
        return new ElementTarget(top, within);
    }
}
