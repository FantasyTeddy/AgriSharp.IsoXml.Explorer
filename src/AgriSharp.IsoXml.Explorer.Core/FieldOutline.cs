using System.Globalization;
using System.Text;
using AgriSharp.IsoXml.Geometry;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The outline of a partfield's boundary as an SVG path, for a small picture of it: north up, the longitude scaled by
/// the cosine of the middle latitude so that the shape keeps its proportions, the longer side <see cref="Size"/> units.
/// </summary>
/// <param name="Path">The path data: one closed figure per ring, holes included; draw it with the even-odd rule.</param>
/// <param name="Width">The width in the path's units.</param>
/// <param name="Height">The height in the path's units.</param>
public sealed record FieldOutline(string Path, double Width, double Height)
{
    /// <summary>The longer side of the picture, in the path's units.</summary>
    public const double Size = 100;

    // A boundary may have thousands of positions; a picture this small shows no more than these per ring.
    private const int MostPositions = 200;

    /// <summary>The outline of rings, each with at least three positions.</summary>
    public static FieldOutline Of(IReadOnlyList<PointList> rings)
    {
        ArgumentNullException.ThrowIfNull(rings);
        var all = rings.SelectMany(r => r).ToList();
        if (all.Count == 0)
        {
            return new FieldOutline("", Size, Size);
        }

        var south = all.Min(p => p.Latitude);
        var north = all.Max(p => p.Latitude);
        var west = all.Min(p => p.Longitude);
        var east = all.Max(p => p.Longitude);
        var shrink = Math.Cos((south + north) / 2 * Math.PI / 180);
        var width = (east - west) * shrink;
        var height = north - south;
        var scale = Math.Max(width, height) is > 0 and var longest ? Size / longest : 1;

        var path = new StringBuilder();
        foreach (var ring in rings)
        {
            var step = Math.Max(1, (int)Math.Ceiling(ring.Count / (double)MostPositions));
            for (var i = 0; i < ring.Count; i += step)
            {
                var x = (ring[i].Longitude - west) * shrink * scale;
                var y = (north - ring[i].Latitude) * scale;
                path.Append(i == 0 ? 'M' : 'L').Append(x.ToString("0.#", CultureInfo.InvariantCulture))
                    .Append(' ').Append(y.ToString("0.#", CultureInfo.InvariantCulture));
            }

            path.Append('Z');
        }

        return new FieldOutline(path.ToString(), Math.Max(width * scale, 1), Math.Max(height * scale, 1));
    }
}
