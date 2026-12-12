using System.Globalization;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>How the page writes a number of things, the same in every panel.</summary>
public static class Counts
{
    /// <summary>A count with its noun, thousands separated, e.g. "1 element" or "1,234 elements".</summary>
    public static string Of(long count, string one, string many) =>
        string.Create(CultureInfo.InvariantCulture, $"{count:N0} {(count == 1 ? one : many)}");

    /// <summary>A number of changes made in the tab, e.g. "1 change".</summary>
    public static string Changes(int count) => Of(count, "change", "changes");
}
