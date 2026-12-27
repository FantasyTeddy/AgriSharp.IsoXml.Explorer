using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The order of a TimeLog's values, in the picker, the charts and the list of those that stay the same: first what most
/// people look for, the rate, yield, speed and area; then the other values that change; last those that stay the same.
/// The header's order is that of the file's writer, which often begins with values that never change.
/// </summary>
internal static class ChartOrder
{
    // The DDIs of ISO 11783-11 for the values looked for, in the order of their charts.
    private static readonly int[] Wanted =
    [
        2, 7, 12, // actual application rate: volume, mass and count per area
        1, 6, 11, // its setpoints
        83, 84, 85, // yield per area
        86, 87, 88, // yield per time
        89, 90, 91, // total yield
        397, // actual speed
        116, // total area
    ];

    private static readonly int Speed = Array.IndexOf(Wanted, 397);

    /// <summary>The values in that order; those that rank the same stay in the header's order.</summary>
    public static IReadOnlyList<LoggedValue> Sort(IEnumerable<LoggedValue> values) => [.. values.OrderBy(Group).ThenBy(Place)];

    // Values of the whole machine come before the same values of each of its sections.
    private static int Group(LoggedValue value)
    {
        var same = value.Lowest == value.Highest;
        // One of them that stays the same is worth a look too, e.g. a constant rate, but not if it stays 0.
        if (Place(value) < Wanted.Length && !(same && value.Lowest == 0))
        {
            return value.Element?.Element.Type is IsoDeviceElementType.Section or IsoDeviceElementType.Unit ? 1 : 0;
        }

        return same ? 3 : 2;
    }

    private static int Place(LoggedValue value)
    {
        if (value.Definition.Pgn is not null || value.Definition.Ddi is not { } ddi)
        {
            return Wanted.Length;
        }

        var place = Array.IndexOf(Wanted, (int)ddi.Value);
        if (place >= 0)
        {
            return place;
        }

        // Some machines log their speed with a DDI of the manufacturer's own: its unit tells.
        return value.Presentation?.UnitDesignator?.Trim().ToUpperInvariant() is "KM/H" or "MPH" ? Speed : Wanted.Length;
    }
}
