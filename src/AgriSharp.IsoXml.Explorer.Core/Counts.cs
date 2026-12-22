using System.Globalization;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>How the page writes a number of things, the same in every panel.</summary>
public static class Counts
{
    /// <summary>A count with its noun, thousands separated, e.g. "1 element" or "1,234 elements".</summary>
    public static string Of(long count, string one, string many) =>
        string.Create(CultureInfo.InvariantCulture, $"{count:N0} {(count == 1 ? one : many)}");

    /// <summary>The size of a file, e.g. "400 B", "6.4 kB" or "1.2 MB".</summary>
    public static string Size(long bytes) => bytes switch
    {
        < 1000 => string.Create(CultureInfo.InvariantCulture, $"{bytes} B"),
        < 1_000_000 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1000.0:0.#} kB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000_000.0:0.#} MB"),
    };

    /// <summary>A number of changes made in the tab, e.g. "1 change".</summary>
    public static string Changes(int count) => Of(count, "change", "changes");
}
