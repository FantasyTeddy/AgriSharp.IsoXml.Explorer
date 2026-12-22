using System.Globalization;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The colours of an ISOXML colour code, e.g. a colour legend's, as an ISOBUS terminal shows them. The schema states no
/// meaning; the implementations we know (isoxml-go's color_helper.go, isobus-studio) agree on codes 0 to 231: 16 named
/// colours, then a cube of 6 levels for red, green and blue. Codes from 232 are proprietary and have no colour here.
/// </summary>
public static class TerminalColours
{
    // Black, white, green, teal, maroon, purple, olive, silver, grey, blue, lime, cyan, red, magenta, yellow, navy.
    private static readonly string[] NamedColours =
    [
        "#000000", "#ffffff", "#009900", "#009999", "#990000", "#990099", "#999900", "#cccccc",
        "#999999", "#0000ff", "#00ff00", "#00ffff", "#ff0000", "#ff00ff", "#ffff00", "#000099",
    ];

    private static readonly int[] Levels = [0x00, 0x33, 0x66, 0x99, 0xcc, 0xff];

    /// <summary>The colour of a code as CSS, e.g. "#009900" for 2; none for a proprietary code, 232 or above.</summary>
    public static string? Of(int code)
    {
        if (code is < 0 or >= 232)
        {
            return null;
        }

        if (code < 16)
        {
            return NamedColours[code];
        }

        var n = code - 16;
        return string.Create(CultureInfo.InvariantCulture, $"#{Levels[n / 36]:x2}{Levels[n / 6 % 6]:x2}{Levels[n % 6]:x2}");
    }
}
