using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What part of an element's values a problem is shown at.</summary>
public enum ProblemArea
{
    /// <summary>The element as a whole: nothing it lists is what the problem is about.</summary>
    Element,

    /// <summary>One of its values or references.</summary>
    Field,

    /// <summary>A kind of its child elements: how many there are, or something inside one of them.</summary>
    Children,

    /// <summary>An attribute the standard does not define.</summary>
    UnknownAttribute,

    /// <summary>A child element the standard does not define.</summary>
    UnknownElement,
}

/// <summary>A place among an element's values.</summary>
/// <param name="Area">What part of them.</param>
/// <param name="Name">The name of the value, kind of child element or attribute there, as the details list it.</param>
/// <param name="Index">For <see cref="ProblemArea.UnknownElement"/>: its position in the details' list.</param>
public readonly record struct ProblemPlace(ProblemArea Area, string? Name = null, int Index = 0);

/// <summary>The one place each problem of an element is shown at among the element's values.</summary>
public sealed class ProblemPlaces
{
    /// <summary>The places of an element without problems.</summary>
    public static ProblemPlaces None { get; } = new();

    private readonly Dictionary<ProblemPlace, List<DiagnosticEntry>> _entries = [];

    // By reference: two entries can be equal, e.g. the same diagnostic of two loads.
    private readonly Dictionary<DiagnosticEntry, ProblemPlace> _places = new(ReferenceEqualityComparer.Instance);

    private ProblemPlaces()
    {
    }

    /// <summary>All problems in the order of their places from top to bottom, the most severe of each place first.</summary>
    public IReadOnlyList<DiagnosticEntry> InOrder { get; private set; } = [];

    /// <summary>The problems at a place, the most severe first.</summary>
    public IReadOnlyList<DiagnosticEntry> At(ProblemPlace place) => _entries.TryGetValue(place, out var entries) ? entries : [];

    /// <summary>Where a problem is shown, or <see langword="null"/> if it is not one of these.</summary>
    public ProblemPlace? Of(DiagnosticEntry entry) => _places.TryGetValue(entry, out var place) ? place : null;

    /// <summary>Gives each problem its place.</summary>
    /// <param name="element">The element whose values are shown.</param>
    /// <param name="details">Its values.</param>
    /// <param name="problems">
    /// The problems about it or something inside it; for a device element also those about the process data and
    /// properties it refers to.
    /// </param>
    public static ProblemPlaces Create(IsoElement element, ModelDetails details, IEnumerable<DiagnosticEntry> problems)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(problems);
        var result = new ProblemPlaces();
        // The unknown child elements not taken yet, by name: each of several with the same name takes one problem.
        var unknown = details.UnknownElements.Select((xml, index) => (Name: TagName(xml), Index: index))
            .GroupBy(e => e.Name, e => e.Index)
            .ToDictionary(g => g.Key, g => new Queue<int>(g));
        foreach (var entry in problems.OrderByDescending(p => p.Diagnostic.Severity))
        {
            var place = PlaceOf(element, details, unknown, entry.Diagnostic);
            result._places[entry] = place;
            if (!result._entries.TryGetValue(place, out var entries))
            {
                result._entries.Add(place, entries = []);
            }

            entries.Add(entry);
        }

        IEnumerable<ProblemPlace> order =
        [
            new(ProblemArea.Element),
            .. details.Fields.OrderBy(f => f.IsReference).Select(f => new ProblemPlace(ProblemArea.Field, f.Name)),
            .. details.Children.Select(c => new ProblemPlace(ProblemArea.Children, c.Name)),
            .. details.UnknownAttributes.Select(a => new ProblemPlace(ProblemArea.UnknownAttribute, a.Key)),
            .. details.UnknownElements.Select((_, i) => new ProblemPlace(ProblemArea.UnknownElement, Index: i)),
        ];
        result.InOrder = [.. order.SelectMany(result.At)];
        return result;
    }

    private static ProblemPlace PlaceOf(IsoElement element, ModelDetails details, Dictionary<string, Queue<int>> unknown, Diagnostic diagnostic)
    {
        var whole = new ProblemPlace(ProblemArea.Element);
        if (!ReferenceEquals(diagnostic.Element, element))
        {
            // Something inside: at its kind of child element. A device element refers to its process data and
            // properties with its object references.
            var child = diagnostic.Element;
            while (child is not null && !ReferenceEquals(child.Parent, element))
            {
                child = child.Parent;
            }

            return OfChildren(details, child?.ElementCode ?? (element is IsoDeviceElement ? "DOR" : null)) ?? whole;
        }

        if (diagnostic.Descriptor == IsoXmlDiagnostics.UnknownAttribute)
        {
            // As written, with a prefix if it has one; the details give the namespace in place of the prefix.
            var name = LocalName((string)diagnostic.Arguments[0]!);
            return details.UnknownAttributes.FirstOrDefault(a => LocalName(a.Key) == name).Key is { } key
                ? new ProblemPlace(ProblemArea.UnknownAttribute, key)
                : whole;
        }

        if (diagnostic.Descriptor == IsoXmlDiagnostics.UnknownElement)
        {
            return unknown.TryGetValue((string)diagnostic.Arguments[0]!, out var left) && left.TryDequeue(out var index)
                ? new ProblemPlace(ProblemArea.UnknownElement, Index: index)
                : whole;
        }

        if (diagnostic.Descriptor == IsoXmlDiagnostics.ChildCount)
        {
            return OfChildren(details, (string)diagnostic.Arguments[2]!) ?? whole;
        }

        // These name a value, a file or the element, not the attribute they are about.
        var field = diagnostic.Descriptor == IsoXmlDiagnostics.DuplicateId || diagnostic.Descriptor == IsoXmlDiagnostics.IdsDifferOnlyInSpelling ? "Id"
            : diagnostic.Descriptor == IsoXmlDiagnostics.DuplicateObjectId ? "ObjectId"
            : diagnostic.Descriptor == IsoXmlDiagnostics.DeviceElementCycle ? "ParentObjectId"
            : diagnostic.Descriptor == IsoXmlDiagnostics.ReferencedFileMissing ? "FileNameWithExtension"
            : diagnostic.Descriptor == IsoXmlDiagnostics.FileLengthMismatch ? "FileLength"
            : details.Fields.FirstOrDefault(f => Names(diagnostic, element, f.Name))?.Name;
        return field is not null && details.Fields.Any(f => f.Name == field) ? new ProblemPlace(ProblemArea.Field, field) : whole;
    }

    private static ProblemPlace? OfChildren(ModelDetails details, string? code) =>
        details.Children.FirstOrDefault(c => c.Code == code) is { } kind ? new ProblemPlace(ProblemArea.Children, kind.Name) : null;

    /// <summary>
    /// Whether a diagnostic about an element names one of its properties: "IsoPartfield.Area (PFD.D)", the format the
    /// library promises, or a value of it, e.g. "Value 5 of IsoTask.Status (TSK.G)".
    /// </summary>
    internal static bool Names(Diagnostic diagnostic, IsoElement element, string property)
    {
        var attribute = $"{element.GetType().Name}.{property} (";
        return diagnostic.Arguments.Any(a => a is string text
            && (text.StartsWith(attribute, StringComparison.Ordinal) || text.Contains(" of " + attribute, StringComparison.Ordinal)));
    }

    // "p:name" and "{namespace}name" -> "name".
    private static string LocalName(string name) => name[(name.LastIndexOfAny([':', '}']) + 1)..];

    // "<p:name attribute=..." -> "name".
    private static string TagName(string xml) =>
        LocalName(xml[1..(xml.IndexOfAny([' ', '/', '>', '\r', '\n', '\t'], 1) is var end and > 0 ? end : xml.Length)]);
}
