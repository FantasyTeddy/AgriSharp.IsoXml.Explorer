using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The partfields of a set as the map shows them, read once per revision: each boundary with its holes, the other areas,
/// lines and points of the partfield, and the area of the boundary as the library computes it.
/// </summary>
/// <remarks>
/// The map gets it as GeoJSON (RFC 7946), longitude before latitude. Each feature has the properties <c>kind</c>
/// (<c>field</c>, <c>area</c>, <c>line</c>, <c>guidance</c> or <c>point</c>), <c>address</c> (the partfield's
/// <see cref="ElementAddress"/>, which the map hands back when a feature is clicked) and <c>title</c>.
/// </remarks>
public sealed class FieldMap
{
    // How long reading runs before the page gets a break: long enough that a set with little geometry takes none.
    private static readonly TimeSpan BetweenBreaks = TimeSpan.FromMilliseconds(50);

    private readonly Dictionary<IsoPartfield, double> _areas;
    private readonly Dictionary<IsoPartfield, FieldOutline> _outlines;
    private readonly Dictionary<IsoPartfield, IReadOnlyList<PointList>> _rings;
    private readonly HashSet<IsoPartfield> _failed;
    private readonly Dictionary<IsoPartfield, string> _addresses;
    private readonly Dictionary<IsoPartfield, string> _anyAddresses;
    private readonly Dictionary<IsoPartfield, IReadOnlySet<string>> _kindsOf;

    private FieldMap(
        string geoJson,
        IReadOnlySet<string> kinds,
        Dictionary<IsoPartfield, IReadOnlySet<string>> kindsOf,
        Dictionary<IsoPartfield, double> areas,
        Dictionary<IsoPartfield, FieldOutline> outlines,
        Dictionary<IsoPartfield, IReadOnlyList<PointList>> rings,
        HashSet<IsoPartfield> failed,
        Dictionary<IsoPartfield, string> addresses,
        Dictionary<IsoPartfield, string> anyAddresses,
        MapBounds? bounds,
        IReadOnlyList<string> failures)
    {
        GeoJson = geoJson;
        _addresses = addresses;
        _anyAddresses = anyAddresses;
        Kinds = kinds;
        _kindsOf = kindsOf;
        _areas = areas;
        _outlines = outlines;
        _rings = rings;
        _failed = failed;
        Bounds = bounds;
        Failures = failures;
    }

    /// <summary>A map of a set without partfields.</summary>
    public static FieldMap Empty { get; } = new("""{"type":"FeatureCollection","features":[]}""", new HashSet<string>(), [], [], [], [], [], [], [], null, []);

    /// <summary>The features, as a GeoJSON feature collection.</summary>
    public string GeoJson { get; }

    /// <summary>The kinds of the features (see the remarks), e.g. for a legend that lists only what the map shows.</summary>
    public IReadOnlySet<string> Kinds { get; }

    /// <summary>The kinds of a partfield's features: none for one the map draws nothing of.</summary>
    public IReadOnlySet<string> KindsOf(IsoPartfield partfield) =>
        _kindsOf.TryGetValue(partfield, out var kinds) ? kinds : Empty.Kinds;

    /// <summary>The area around every feature, or <see langword="null"/> if there is none: nothing to show.</summary>
    public MapBounds? Bounds { get; }

    /// <summary>What could not be read, one text per partfield, e.g. a point file the set lacks.</summary>
    public IReadOnlyList<string> Failures { get; }

    /// <summary>
    /// The area of a partfield's boundary in square metres, on the WGS 84 ellipsoid as the library computes it: its outer
    /// rings less its holes. <see langword="null"/> if no outer ring of the partfield encloses an area, e.g. one with
    /// fewer than three different readable positions, or it could not be read (see <see cref="CouldNotRead"/>).
    /// </summary>
    public double? AreaOf(IsoPartfield partfield) => _areas.TryGetValue(partfield, out var area) ? area : null;

    /// <summary>
    /// The outline of a partfield's boundary, for a small picture of it; <see langword="null"/> where
    /// <see cref="AreaOf"/> is.
    /// </summary>
    public FieldOutline? OutlineOf(IsoPartfield partfield) => _outlines.TryGetValue(partfield, out var outline) ? outline : null;

    /// <summary>
    /// How far a position lies from a partfield's boundary in metres: to the nearest point of its rings, 0 inside it;
    /// <see langword="null"/> where <see cref="AreaOf"/> is. Measured on a plane around the position, which is close
    /// enough for the tens of kilometres it is meant for, e.g. from a base station.
    /// </summary>
    /// <param name="partfield">The partfield.</param>
    /// <param name="latitude">The position's latitude in degrees.</param>
    /// <param name="longitude">The position's longitude in degrees.</param>
    public double? DistanceTo(IsoPartfield partfield, double latitude, double longitude)
    {
        if (!_rings.TryGetValue(partfield, out var rings))
        {
            return null;
        }

        var (east, north) = (GeoMeasure.MetresPerDegreeEast(latitude), GeoMeasure.MetresPerDegreeNorth(latitude));
        var nearest = double.PositiveInfinity;
        var inside = false;
        foreach (var ring in rings)
        {
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                // The ring's edge from b to a, in metres from the position.
                var (ax, ay) = ((ring[i].Longitude - longitude) * east, (ring[i].Latitude - latitude) * north);
                var (bx, by) = ((ring[j].Longitude - longitude) * east, (ring[j].Latitude - latitude) * north);
                if ((ay > 0) != (by > 0) && 0 < ((bx - ax) * (0 - ay) / (by - ay)) + ax)
                {
                    inside = !inside;
                }

                var (dx, dy) = (bx - ax, by - ay);
                var length = (dx * dx) + (dy * dy);
                var t = length > 0 ? Math.Clamp(-((ax * dx) + (ay * dy)) / length, 0, 1) : 0;
                nearest = Math.Min(nearest, Math.Sqrt(Math.Pow(ax + (t * dx), 2) + Math.Pow(ay + (t * dy), 2)));
            }
        }

        return inside ? 0 : nearest;
    }

    /// <summary>
    /// The address the map knows a partfield by (the features' <c>address</c>), of the partfield itself or of a task's
    /// partfield, for the map to outline it; <see langword="null"/> for other elements and for a partfield without a
    /// boundary the map draws.
    /// </summary>
    public string? AddressFor(IsoElement? element) =>
        (element switch { IsoPartfield partfield => partfield, IsoTask task => task.Partfield?.Target, _ => null }) is { } drawn
        && _addresses.TryGetValue(drawn, out var address)
            ? address
            : null;

    /// <summary>
    /// The address the map knows a partfield's features by, whatever it draws of it: a boundary, lines or points;
    /// <see langword="null"/> for a partfield it draws nothing of.
    /// </summary>
    public string? FeaturesOf(IsoPartfield partfield) => _anyAddresses.TryGetValue(partfield, out var address) ? address : null;

    /// <summary>Whether reading a partfield failed (see <see cref="Failures"/>); what was read before is shown.</summary>
    public bool CouldNotRead(IsoPartfield partfield) => _failed.Contains(partfield);

    /// <summary>Reads the partfields of a set.</summary>
    public static async Task<FieldMap> ReadAsync(TaskDataSet set, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        var partfields = set.TaskData.Partfields;
        if (partfields.Count == 0)
        {
            return Empty;
        }

        var areas = new Dictionary<IsoPartfield, double>(ReferenceEqualityComparer.Instance);
        var outlines = new Dictionary<IsoPartfield, FieldOutline>(ReferenceEqualityComparer.Instance);
        var rings = new Dictionary<IsoPartfield, IReadOnlyList<PointList>>(ReferenceEqualityComparer.Instance);
        var failed = new HashSet<IsoPartfield>(ReferenceEqualityComparer.Instance);
        var addresses = new Dictionary<IsoPartfield, string>(ReferenceEqualityComparer.Instance);
        var anyAddresses = new Dictionary<IsoPartfield, string>(ReferenceEqualityComparer.Instance);
        var failures = new List<string>();
        var buffer = new ArrayBufferWriter<byte>();
        var bounds = new BoundsBuilder();
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        var kindsOf = new Dictionary<IsoPartfield, IReadOnlySet<string>>(ReferenceEqualityComparer.Instance);
        var firstById = ElementAddress.FirstById(set);
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("type", "FeatureCollection");
            json.WriteStartArray("features");
            var lastBreak = Stopwatch.GetTimestamp();
            for (var i = 0; i < partfields.Count; i++)
            {
                // Reading runs without a break on a single-threaded host such as the browser: let the page breathe.
                if (Stopwatch.GetElapsedTime(lastBreak) > BetweenBreaks)
                {
                    await Task.Delay(1, cancellationToken).ConfigureAwait(false);
                    lastBreak = Stopwatch.GetTimestamp();
                }

                var partfield = partfields[i];
                // The address takes a search of the list for a partfield without a unique ID: only for one with something to draw.
                var own = new HashSet<string>(StringComparer.Ordinal);
                var feature = new FeatureWriter(json, bounds, own, () => ElementAddress.Of(set, new ElementTarget(partfield, null), firstById)?.ToString(), ModelTree.Name(partfield));
                try
                {
                    await WritePartfieldAsync(set, partfield, feature, areas, outlines, rings, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // E.g. a point file the set lacks. Each feature is written once its points are read, so what was
                    // read of this partfield stays, and the others follow.
                    failed.Add(partfield);
                    failures.Add($"{ModelTree.Name(partfield)}: {ErrorText.For(ex)}");
                }

                kindsOf[partfield] = own;
                kinds.UnionWith(own);
                if (feature.Address is { } address)
                {
                    anyAddresses[partfield] = address;
                    if (feature.HasBoundary)
                    {
                        addresses[partfield] = address;
                    }
                }
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return new FieldMap(Encoding.UTF8.GetString(buffer.WrittenSpan), kinds, kindsOf, areas, outlines, rings, failed, addresses, anyAddresses, bounds.Result, failures);
    }

    private static async Task WritePartfieldAsync(
        TaskDataSet set,
        IsoPartfield partfield,
        FeatureWriter feature,
        Dictionary<IsoPartfield, double> areas,
        Dictionary<IsoPartfield, FieldOutline> outlines,
        Dictionary<IsoPartfield, IReadOnlyList<PointList>> rings,
        CancellationToken cancellationToken)
    {
        var region = await set.ReadRegionAsync(partfield, cancellationToken).ConfigureAwait(false);
        // A ring keeps only the points with a readable position; one of fewer than three different ones has no area.
        if (region.Exteriors.Any(IsArea))
        {
            areas[partfield] = GeoMeasure.Area(region);
            rings[partfield] = [.. region.Exteriors.Where(IsArea), .. region.Interiors.Where(IsArea)];
            outlines[partfield] = FieldOutline.Of(rings[partfield]);
            feature.Field(region);
        }

        // Other areas, e.g. obstacles or water, as their outlines.
        foreach (var polygon in partfield.Polygons.Where(p => p.Type != IsoPolygonType.PartfieldBoundary))
        {
            foreach (var ring in polygon.LineStrings)
            {
                feature.Line("area", await set.ReadPointsAsync(ring.Points, cancellationToken).ConfigureAwait(false));
            }
        }

        foreach (var line in partfield.LineStrings)
        {
            feature.Line("line", await set.ReadPointsAsync(line.Points, cancellationToken).ConfigureAwait(false));
        }

        foreach (var pattern in partfield.GuidanceGroups.SelectMany(g => g.Patterns))
        {
            foreach (var line in pattern.LineStrings)
            {
                feature.Line("guidance", await set.ReadPointsAsync(line.Points, cancellationToken).ConfigureAwait(false));
            }
        }

        if (partfield.Points.Count > 0)
        {
            feature.Points(await set.ReadPointsAsync(partfield.Points, cancellationToken).ConfigureAwait(false));
        }
    }

    // Counting the points is not enough: a ring may repeat a position.
    private static bool IsArea(PointList ring) => GeoMeasure.Area(ring) > 0;

    // Writes the features of one partfield.
    private sealed class FeatureWriter(Utf8JsonWriter json, BoundsBuilder bounds, HashSet<string> kinds, Func<string?> addressOf, string title)
    {
        private string? _address;
        private bool _addressed;

        // The partfield's address, once a feature of it was written; null before and for none.
        public string? Address => _address;

        // Whether a boundary of the partfield was written, which the map can outline.
        public bool HasBoundary { get; private set; }

        // A boundary: each outer ring with the holes that lie in it. A hole may belong to another polygon of the
        // partfield than its outer ring, so each hole goes to the smallest outer ring around its first position, e.g.
        // an island in a hole. A hole outside every outer ring is shown as a line.
        public void Field(GeoRegion region)
        {
            var exteriors = region.Exteriors
                .Select(ring => (Ring: ring, Area: GeoMeasure.Area(ring), Holes: new List<PointList>()))
                .Where(e => e.Area > 0)
                .ToList();
            var outside = new List<PointList>();
            foreach (var hole in region.Interiors.Where(IsArea))
            {
                var around = exteriors.Where(e => Contains(e.Ring, hole[0])).OrderBy(e => e.Area).Select(e => e.Holes).FirstOrDefault();
                (around ?? outside).Add(hole);
            }

            Start("field");
            json.WriteString("type", "MultiPolygon");
            json.WriteStartArray("coordinates");
            foreach (var (exterior, _, holes) in exteriors)
            {
                json.WriteStartArray();
                Ring(exterior);
                foreach (var hole in holes)
                {
                    Ring(hole);
                }

                json.WriteEndArray();
            }

            json.WriteEndArray();
            End();

            foreach (var hole in outside)
            {
                Line("area", hole);
            }
        }

        public void Line(string kind, PointList points)
        {
            if (points.Count < 2)
            {
                return;
            }

            Start(kind);
            json.WriteString("type", "LineString");
            json.WriteStartArray("coordinates");
            foreach (var point in points)
            {
                Position(point);
            }

            json.WriteEndArray();
            End();
        }

        public void Points(PointList points)
        {
            if (points.Count == 0)
            {
                return;
            }

            Start("point");
            json.WriteString("type", "MultiPoint");
            json.WriteStartArray("coordinates");
            foreach (var point in points)
            {
                Position(point);
            }

            json.WriteEndArray();
            End();
        }

        // A closed ring, as GeoJSON requires: the first position again at the end if the task data does not repeat it.
        private void Ring(PointList ring)
        {
            json.WriteStartArray();
            foreach (var point in ring)
            {
                Position(point);
            }

            if (ring[0].Latitude != ring[^1].Latitude || ring[0].Longitude != ring[^1].Longitude)
            {
                Position(ring[0]);
            }

            json.WriteEndArray();
        }

        private void Position(PointRecord point)
        {
            bounds.Add(point);
            json.WriteStartArray();
            json.WriteNumberValue(point.Longitude);
            json.WriteNumberValue(point.Latitude);
            json.WriteEndArray();
        }

        private void Start(string kind)
        {
            kinds.Add(kind);
            HasBoundary |= kind == "field";
            json.WriteStartObject();
            json.WriteString("type", "Feature");
            json.WriteStartObject("properties");
            json.WriteString("kind", kind);
            if (!_addressed)
            {
                _address = addressOf();
                _addressed = true;
            }

            if (_address is not null)
            {
                json.WriteString("address", _address);
            }

            json.WriteString("title", title);
            json.WriteEndObject();
            json.WriteStartObject("geometry");
        }

        private void End()
        {
            json.WriteEndObject();
            json.WriteEndObject();
        }

        // Whether a position lies inside a ring (even-odd rule), in degrees: the rings of a field are small enough.
        private static bool Contains(PointList ring, PointRecord point)
        {
            var inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var (a, b) = (ring[i], ring[j]);
                if ((a.Latitude > point.Latitude) != (b.Latitude > point.Latitude)
                    && point.Longitude < ((b.Longitude - a.Longitude) * (point.Latitude - a.Latitude) / (b.Latitude - a.Latitude)) + a.Longitude)
                {
                    inside = !inside;
                }
            }

            return inside;
        }
    }

    private sealed class BoundsBuilder
    {
        private double _west = double.MaxValue, _south = double.MaxValue, _east = double.MinValue, _north = double.MinValue;

        public MapBounds? Result => _west <= _east ? new MapBounds(_west, _south, _east, _north) : null;

        public void Add(PointRecord point)
        {
            _west = Math.Min(_west, point.Longitude);
            _east = Math.Max(_east, point.Longitude);
            _south = Math.Min(_south, point.Latitude);
            _north = Math.Max(_north, point.Latitude);
        }
    }
}

/// <summary>An area of the map, in degrees.</summary>
public sealed record MapBounds(double West, double South, double East, double North)
{
    /// <summary>The area around all of the given ones, or <see langword="null"/> if none is given.</summary>
    public static MapBounds? Around(IEnumerable<MapBounds?> areas)
    {
        ArgumentNullException.ThrowIfNull(areas);
        MapBounds? around = null;
        foreach (var area in areas.OfType<MapBounds>())
        {
            around = around is null
                ? area
                : new MapBounds(Math.Min(around.West, area.West), Math.Min(around.South, area.South), Math.Max(around.East, area.East), Math.Max(around.North, area.North));
        }

        return around;
    }
}

/// <summary>How the map describes a computed area next to the stated one.</summary>
public static class AreaText
{
    /// <summary>
    /// The area of a boundary in hectares, and how it differs from the stated area: e.g. "12.5413 ha, 0.3 % more than
    /// stated".
    /// </summary>
    /// <param name="computed">The area of the boundary, in square metres.</param>
    /// <param name="stated">The stated area in square metres, or <see langword="null"/> if it cannot be read.</param>
    public static string Of(double computed, uint? stated)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{Math.Round(computed) / 10_000:0.####} ha");
        if (stated is not > 0)
        {
            return text;
        }

        var difference = (computed - stated.Value) / stated.Value * 100;
        var amount = Math.Abs(difference) < 0.05 ? "less than 0.1 %" : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(difference):0.0} %");
        return $"{text}, {amount} {(difference >= 0 ? "more" : "less")} than stated";
    }
}
