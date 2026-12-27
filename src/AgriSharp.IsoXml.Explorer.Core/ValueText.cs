using System.Globalization;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Where a value's unit and scale come from.</summary>
public enum ValueSource
{
    /// <summary>The value presentation the file gives it (VPN or DVP).</summary>
    Device,

    /// <summary>The data dictionary the user loaded: the DDI's resolution and unit.</summary>
    Dictionary,

    /// <summary>Neither: the raw number.</summary>
    Raw,
}

/// <summary>
/// How the raw values of one DDI are shown: with the value presentation the file gives them if it has a usable one,
/// otherwise with the resolution and unit of the data dictionary the user loaded, otherwise raw.
/// </summary>
public sealed class ValueScale
{
    private readonly Func<long, double?>? _scale;

    private ValueScale(ValueSource source, Func<long, double?>? scale, int decimals, string? unit)
    {
        Source = source;
        _scale = scale;
        Decimals = decimals;
        Unit = string.IsNullOrWhiteSpace(unit) ? null : unit;
    }

    /// <summary>Raw values, without a unit.</summary>
    public static ValueScale Raw { get; } = new(ValueSource.Raw, null, 0, null);

    /// <summary>Where the unit and scale come from.</summary>
    public ValueSource Source { get; }

    /// <summary>How many decimals a value is shown with.</summary>
    public int Decimals { get; }

    /// <summary>The unit, or <see langword="null"/> if none is known.</summary>
    public string? Unit { get; }

    /// <summary>The scale of a process data variable's values: its value presentation (VPN), else the dictionary's.</summary>
    public static ValueScale Of(IsoProcessDataVariable variable, IDdiDictionary? names)
    {
        ArgumentNullException.ThrowIfNull(variable);
        return OfPresentation(variable.ValuePresentation?.Target) ?? OfDictionary(variable.Ddi, names, null);
    }

    /// <summary>
    /// The scale of values that name a value presentation: a device object's, e.g. a property or process data, with its
    /// device value presentation (DVP), or a product allocation's quantity with its value presentation (VPN); else the
    /// dictionary's for <paramref name="ddi"/>.
    /// </summary>
    public static ValueScale Of(IIsoValuePresentation? presentation, IsoDdi? ddi, IDdiDictionary? names, IsoDevice? device = null) =>
        OfPresentation(presentation) ?? (ddi is { } known ? OfDictionary(known, names, device) : Raw);

    // A presentation the file gives, if it can present a value: one whose offset or scale is missing or unusable (e.g.
    // a scale that is not positive) presents none.
    private static ValueScale? OfPresentation(IIsoValuePresentation? presentation) =>
        presentation?.GetDisplayValue(0) is not null
            ? new ValueScale(ValueSource.Device, presentation.GetDisplayValue, presentation.NumberOfDecimals, presentation.UnitDesignator)
            : null;

    // The dictionary scales a raw value by the DDI's resolution, the same for every device. Shown with as many
    // decimals as the resolution has, e.g. 2 for 0.01.
    private static ValueScale OfDictionary(IsoDdi ddi, IDdiDictionary? names, IsoDevice? device) =>
        names?.Find(ddi, device) is { Resolution: > 0 and var resolution } entry && double.IsFinite(resolution)
            ? new ValueScale(ValueSource.Dictionary, entry.GetScaledValue, DecimalsOf(resolution), UnitOf(entry))
            : Raw;

    // The dictionary writes "n.a." or "not defined" where a DDI has no unit.
    internal static string? UnitOf(DdiEntry entry) =>
        entry.UnitSymbol is "n.a." or "not defined" ? null : entry.UnitSymbol;

    internal static int DecimalsOf(double resolution)
    {
        for (var decimals = 0; decimals < 15; decimals++)
        {
            var scaled = resolution * Math.Pow(10, decimals);
            if (Math.Abs(scaled - Math.Round(scaled)) < 1e-9 * Math.Max(1, scaled))
            {
                return decimals;
            }
        }

        return 15;
    }

    /// <summary>A raw value in this scale, e.g. 2.5; the raw value itself for <see cref="ValueSource.Raw"/>.</summary>
    public double Value(long raw) => _scale?.Invoke(raw) ?? raw;

    /// <summary>A value with its unit, e.g. "2.00 kg"; raw values without a unit.</summary>
    public string Text(long raw) => _scale is null || Unit is null ? Number(raw) : $"{Number(raw)} {Unit}";

    /// <summary>A value without its unit, e.g. "2.00"; the raw value for <see cref="ValueSource.Raw"/>.</summary>
    public string Number(long raw)
    {
        if (_scale?.Invoke(raw) is not { } value)
        {
            return raw.ToString(CultureInfo.InvariantCulture);
        }

        // Rounded first, as the library advises: halves to the even digit on every .NET. Math.Round takes at most 15
        // decimals; a file may state more than the schema's 7.
        return Math.Round(value, Math.Min(Decimals, 15))
            .ToString("F" + Decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A value on its own: <see cref="Text"/>, marked if the dictionary scaled it, e.g. "0.20 mm³/m² (data dictionary)".
    /// </summary>
    public string Marked(long raw) => Source == ValueSource.Dictionary ? $"{Text(raw)} (data dictionary)" : Text(raw);

    /// <summary>Where the unit comes from, for a list of values: "", or "; in mm³/m² by the data dictionary".</summary>
    public string Note => Source == ValueSource.Dictionary
        ? Unit is null ? "; scaled by the data dictionary" : $"; in {Unit} by the data dictionary"
        : "";
}

/// <summary>
/// A DDI as the page names it: by its name if the data dictionary the user loaded lists it, otherwise by its decimal
/// number, the one isobus.net lists it by. The hexadecimal form the file writes is for the exact view.
/// </summary>
/// <param name="Ddi">The DDI.</param>
/// <param name="Name">Its name in the data dictionary, or <see langword="null"/> if none is loaded or it lacks the DDI.</param>
/// <param name="Unit">The unit the DDI's values are recorded in, from the data dictionary; <see langword="null"/> if not known or it has none.</param>
/// <param name="Resolution">The size of one step of a raw value in <paramref name="Unit"/>, from the data dictionary.</param>
public sealed record DdiLabel(IsoDdi Ddi, string? Name, string? Unit, double? Resolution)
{
    /// <summary>The DDI's decimal number, e.g. 116.</summary>
    public int Number => Ddi.Value;

    /// <summary>The DDI as the file writes it, four hexadecimal digits, e.g. "0074".</summary>
    public string Hex => Ddi.ToString();

    /// <summary>Whether manufacturers define the DDI themselves, so that no data dictionary names it.</summary>
    public bool IsProprietary => Ddi.IsProprietary;

    /// <summary>The DDI's number as text, e.g. "DDI 116".</summary>
    public string NumberText => string.Create(CultureInfo.InvariantCulture, $"DDI {Number}");

    /// <summary>The name if known, otherwise the number, e.g. "Total Area" or "DDI 116".</summary>
    public string Text => Name ?? NumberText;
}

/// <summary>How the page names DDIs and shows values.</summary>
public static partial class ValueText
{
    /// <summary>
    /// A unit with the litre written as "L", e.g. "L/ha" for "l/ha" or "mL" for "ml": the SI accepts both symbols, and
    /// a lone l reads like a 1 or a line next to a number. Other units as they are; "lb" or "gal" are not litres.
    /// </summary>
    public static string LitreAsL(string unit) => Litre().Replace(unit, "$1L");

    // An l that is the litre: alone or after a decimal prefix, not inside a word.
    [GeneratedRegex(@"(?<![A-Za-z])([mcdhµ]?)l(?![A-Za-z])")]
    private static partial Regex Litre();

    /// <summary>
    /// How a device's values are shown, for what is told about their DDI, e.g. "ha, by the Sprayer".
    /// </summary>
    /// <param name="source">Where the scale of the values comes from.</param>
    /// <param name="shown">The unit, or a value with it, if any.</param>
    /// <param name="device">The device the values belong to.</param>
    public static string ShownBy(ValueSource source, string? shown, IsoDevice device)
    {
        var by = string.IsNullOrWhiteSpace(device.Designator) ? "by the device" : $"by the {device.Designator}";
        return source switch
        {
            ValueSource.Device => shown is null ? $"without a unit, {by}" : $"{shown}, {by}",
            ValueSource.Dictionary => "in the DDI's unit, as the device gives no usable value presentation",
            _ => "raw, as the device gives no usable value presentation",
        };
    }

    /// <summary>A DDI with what the data dictionary the user loaded says about it.</summary>
    public static DdiLabel Label(IsoDdi ddi, IDdiDictionary? names = null, IsoDevice? device = null) =>
        names?.Find(ddi, device) is { } entry
            ? new DdiLabel(
                ddi,
                string.IsNullOrWhiteSpace(entry.Name) ? null : entry.Name,
                ValueScale.UnitOf(entry),
                entry.Resolution is > 0 and var resolution && double.IsFinite(resolution) ? resolution : null)
            : new DdiLabel(ddi, null, null, null);

    /// <summary>
    /// A DDI as the page names it in text: its name if the dictionary the user loaded lists it, otherwise "DDI 1".
    /// </summary>
    public static string Ddi(IsoDdi ddi, IDdiDictionary? names = null, IsoDevice? device = null) => Label(ddi, names, device).Text;

    /// <summary>A variable's DDI with a value, e.g. "DDI 1 = 20000".</summary>
    public static string Quantity(IsoProcessDataVariable variable, long raw, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(variable);
        return $"{Ddi(variable.Ddi, names)} = {ValueScale.Of(variable, names).Marked(raw)}";
    }
}
