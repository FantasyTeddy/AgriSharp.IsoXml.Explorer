using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The values that loading or validation reported as missing (ISOX1005) or unreadable (ISOX1001), by element and
/// property name. The model holds a default (or nothing) in their place, which must not be shown as the file's value.
/// </summary>
internal sealed class ValueMarks
{
    private static readonly IReadOnlyDictionary<string, ModelField> None = new Dictionary<string, ModelField>();

    private readonly Dictionary<IsoElement, Dictionary<string, ModelField>> _byElement = new(ReferenceEqualityComparer.Instance);

    private ValueMarks()
    {
    }

    /// <summary>Collects the marks from the diagnostics shown for a set.</summary>
    public static ValueMarks From(IEnumerable<Diagnostic>? diagnostics)
    {
        var marks = new ValueMarks();
        foreach (var diagnostic in diagnostics ?? [])
        {
            if (diagnostic.Element is not { } element)
            {
                continue;
            }

            // Both name the attribute as "IsoPartfield.Area (PFD.D)"; the library promises that format.
            if (diagnostic.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute
                && Property(diagnostic.Arguments[0]) is { } missing)
            {
                marks.Add(element, new ModelField(missing, "missing", null, ValueProblem.Missing));
            }
            else if (diagnostic.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue
                && Property(diagnostic.Arguments[1]) is { } unreadable)
            {
                // The text as written, possibly empty.
                marks.Add(element, new ModelField(unreadable, (string)diagnostic.Arguments[0]!, null, ValueProblem.Unreadable));
            }
        }

        return marks;
    }

    /// <summary>The marked values of an element, by property name.</summary>
    public IReadOnlyDictionary<string, ModelField> Of(IsoElement element) =>
        _byElement.TryGetValue(element, out var marks) ? marks : None;

    /// <summary>The mark of one value, or <see langword="null"/> if the value was read.</summary>
    public ModelField? Of(IsoElement element, string property) => Of(element).GetValueOrDefault(property);

    /// <summary>A marked value as a short phrase, e.g. "cannot be read: '8.25 ha' as written".</summary>
    public static string Describe(ModelField mark) => mark.Problem switch
    {
        ValueProblem.Missing => "missing",
        _ when mark.Value.Length == 0 => "cannot be read: empty",
        _ => $"cannot be read: '{mark.Value}' as written",
    };

    private void Add(IsoElement element, ModelField mark)
    {
        if (!_byElement.TryGetValue(element, out var marks))
        {
            marks = new Dictionary<string, ModelField>(StringComparer.Ordinal);
            _byElement.Add(element, marks);
        }

        marks[mark.Name] = mark;
    }

    // "IsoPartfield.Area (PFD.D)" -> "Area".
    private static string? Property(object? attribute) =>
        attribute is string text
            && text.IndexOf(" (", StringComparison.Ordinal) is var end and > 0
            && text[..end].Split('.') is [_, var property]
            ? property
            : null;
}
