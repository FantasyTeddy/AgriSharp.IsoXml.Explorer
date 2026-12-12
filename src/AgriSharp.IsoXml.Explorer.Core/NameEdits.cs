using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A name of an element that the user can change, e.g. a partfield's name or a worker's first name.</summary>
public sealed class NameField
{
    private readonly Func<string?> _get;
    private readonly Action<string?> _set;

    internal NameField(IsoElement element, string label, string property, bool required, Func<string?> get, Action<string?> set)
    {
        Element = element;
        Label = label;
        Property = property;
        Required = required;
        _get = get;
        _set = set;
    }

    /// <summary>The element the name belongs to.</summary>
    public IsoElement Element { get; }

    /// <summary>What the name is called on the page, e.g. "Name" or "Last name".</summary>
    public string Label { get; }

    /// <summary>The library's property that holds it, e.g. "Designator"; diagnostics name it so.</summary>
    public string Property { get; }

    /// <summary>Whether the schema requires the name: it cannot be removed, only changed.</summary>
    public bool Required { get; }

    /// <summary>
    /// The name as the set holds it now: <see langword="null"/> if an optional name is absent, empty if a required one is
    /// missing.
    /// </summary>
    public string? Value => _get();

    internal void Set(string? value) => _set(value);

    /// <summary>Whether a diagnostic is about this name: on its element, naming its attribute.</summary>
    public bool IsAbout(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (!ReferenceEquals(diagnostic.Element, Element))
        {
            return false;
        }

        // Diagnostics name an attribute as "IsoPartfield.Designator (PFD.C)"; the library promises that format.
        var prefix = $"{Element.GetType().Name}.{Property} (";
        return diagnostic.Arguments.Any(a => a is string text && text.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>Whether two fields are the same name of the same element.</summary>
    internal bool IsSameAs(NameField other) =>
        other is not null && ReferenceEquals(Element, other.Element) && Property == other.Property;
}

/// <summary>A name the user changed: from what it was when the set was opened to what it is now.</summary>
/// <param name="Field">The name.</param>
/// <param name="Before">The name as the set was opened, <see langword="null"/> if there was none.</param>
/// <param name="After">The name now, <see langword="null"/> if it was removed.</param>
/// <param name="WasMissing">
/// Whether the set lacked this required name. Such a change cannot be undone on its own: the library cannot make a
/// required name missing again, so only going back to the original restores it.
/// </param>
public sealed record NameChange(NameField Field, string? Before, string? After, bool WasMissing = false)
{
    /// <summary>Whether <see cref="TaskDataSession.UndoAsync"/> can put the name back.</summary>
    public bool CanUndo => !WasMissing;
}

/// <summary>Which names of which elements the user can change.</summary>
public static class NameEdits
{
    /// <summary>
    /// The names of an element that can be changed: those the task overview shows, of customers, farms, partfields,
    /// tasks, products and workers. None for other elements.
    /// </summary>
    public static IReadOnlyList<NameField> Of(IsoElement element) => element switch
    {
        IsoCustomer customer =>
        [
            new(customer, "Last name", nameof(IsoCustomer.LastName), true, () => customer.LastName, v => customer.LastName = v ?? ""),
            new(customer, "First name", nameof(IsoCustomer.FirstName), false, () => customer.FirstName, v => customer.FirstName = v),
        ],
        IsoFarm farm => [new(farm, "Name", nameof(IsoFarm.Designator), true, () => farm.Designator, v => farm.Designator = v ?? "")],
        IsoPartfield field => [new(field, "Name", nameof(IsoPartfield.Designator), true, () => field.Designator, v => field.Designator = v ?? "")],
        IsoTask task => [new(task, "Name", nameof(IsoTask.Designator), false, () => task.Designator, v => task.Designator = v)],
        IsoProduct product => [new(product, "Name", nameof(IsoProduct.Designator), true, () => product.Designator, v => product.Designator = v ?? "")],
        IsoWorker worker =>
        [
            new(worker, "Last name", nameof(IsoWorker.LastName), true, () => worker.LastName, v => worker.LastName = v ?? ""),
            new(worker, "First name", nameof(IsoWorker.FirstName), false, () => worker.FirstName, v => worker.FirstName = v),
        ],
        _ => [],
    };

    /// <summary>
    /// A name as the user typed it, as the set will hold it: without spaces around it; an empty optional name is
    /// removed. Returns why it cannot be used instead, e.g. an empty required name.
    /// </summary>
    internal static (string? Value, string? Problem) Clean(NameField field, string? typed)
    {
        ArgumentNullException.ThrowIfNull(field);
        var value = typed?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return field.Required ? (null, $"The {field.Label.ToLowerInvariant()} cannot be empty.") : (null, null);
        }

        return IsXmlText(value)
            ? (value, null)
            : (null, $"The {field.Label.ToLowerInvariant()} contains a character that an ISOXML file cannot hold, such as a control character.");
    }

    // What XML 1.0 can hold: no control characters other than tab, line feed and carriage return, no U+FFFE or U+FFFF,
    // and no unpaired surrogate. The library refuses other text, and has no public check for it.
    private static bool IsXmlText(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (!System.Xml.XmlConvert.IsXmlChar(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
