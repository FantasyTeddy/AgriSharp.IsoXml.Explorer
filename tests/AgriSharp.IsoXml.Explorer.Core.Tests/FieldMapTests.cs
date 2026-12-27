using System.Text;
using System.Text.Json;
using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class FieldMapTests
{
    private const string Root = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">";

    // A square ring of type 1 (outer) or 2 (hole), from south-west to north-east, in degrees.
    private static string Ring(int type, double south, double west, double size) =>
        FormattableString.Invariant(
            $"""<LSG A="{type}"><PNT A="2" C="{south}" D="{west}"/><PNT A="2" C="{south}" D="{west + size}"/><PNT A="2" C="{south + size}" D="{west + size}"/><PNT A="2" C="{south + size}" D="{west}"/></LSG>""");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_example_partfields_with_their_areas_and_addresses()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var root = set.TaskData;

        var map = await FieldMap.ReadAsync(set, Token);

        Assert.Equal(58_296, Math.Round(map.AreaOf(root.Partfields[0])!.Value));
        Assert.Equal(100_455, Math.Round(map.AreaOf(root.Partfields[1])!.Value));
        Assert.Equal(["area", "field", "guidance", "line", "point"], map.Kinds.Order(StringComparer.Ordinal));
        Assert.Equal(["field"], map.KindsOf(root.Partfields.Single(p => p.Designator == "Roadside field")));
        Assert.Contains("guidance", map.KindsOf(root.Partfields.Single(p => p.Designator == "North field")));
        Assert.Empty(map.KindsOf(new AgriSharp.IsoXml.Model.IsoPartfield()));
        Assert.Empty(map.Failures);

        using var json = JsonDocument.Parse(map.GeoJson);
        var features = json.RootElement.GetProperty("features").EnumerateArray().ToList();
        var fields = features.Where(f => Kind(f) == "field").ToList();
        Assert.Equal(["PFD1", "PFD2", "PFD3", "PFD4", "PFD5"], fields.Select(f => f.GetProperty("properties").GetProperty("address").GetString()));
        Assert.Equal("South field", fields[1].GetProperty("properties").GetProperty("title").GetString());
        // The south field: one polygon of the outer ring and the hole around the pylon, each closed.
        var south = Assert.Single(fields[1].GetProperty("geometry").GetProperty("coordinates").EnumerateArray());
        Assert.All(south.EnumerateArray(), ring => Assert.Equal(ring[0].ToString(), ring[ring.GetArrayLength() - 1].ToString()));
        Assert.Equal(2, south.GetArrayLength());

        // The map knows a partfield, and a task by its partfield, by the features' address; other elements not at all.
        Assert.Equal("PFD2", map.AddressFor(root.Partfields[1]));
        Assert.Equal("PFD1", map.AddressFor(root.Tasks.First(t => t.Designator == "Spring fertilizing")));
        Assert.Null(map.AddressFor(root.Customers[0]));
        Assert.Null(map.AddressFor(null));

        // Every position lies within the bounds.
        var bounds = map.Bounds!;
        Assert.All(Positions(json.RootElement), p =>
        {
            Assert.InRange(p.Longitude, bounds.West, bounds.East);
            Assert.InRange(p.Latitude, bounds.South, bounds.North);
        });
    }

    [Fact]
    public async Task Outlines_a_boundary_with_its_holes_north_up_within_the_picture()
    {
        var set = await ExampleSet.CreateAsync(Token);

        var map = await FieldMap.ReadAsync(set, Token);
        var south = map.OutlineOf(set.TaskData.Partfields[1])!;

        // The outer ring and the hole around the pylon, each closed.
        Assert.Equal(2, south.Path.Count(c => c == 'M'));
        Assert.Equal(2, south.Path.Count(c => c == 'Z'));
        Assert.Equal(FieldOutline.Size, Math.Max(south.Width, south.Height), 6);
        Assert.All(Numbers(south.Path), n => Assert.InRange(n, 0, FieldOutline.Size));
        Assert.Null(FieldMap.Empty.OutlineOf(set.TaskData.Partfields[1]));

        static IEnumerable<double> Numbers(string path) =>
            path.Split(['M', 'L', 'Z', ' '], StringSplitOptions.RemoveEmptyEntries).Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Places_a_hole_written_in_another_polygon_in_the_outer_ring_around_it()
    {
        var set = await LoadAsync(
            $"""<PFD A="PFD1" C="Field" D="1"><PLN A="1">{Ring(1, 47, 8, 0.01)}</PLN><PLN A="1">{Ring(2, 47.004, 8.004, 0.002)}{Ring(2, 48, 9, 0.001)}</PLN></PFD>""");

        var map = await FieldMap.ReadAsync(set, Token);

        using var json = JsonDocument.Parse(map.GeoJson);
        var features = json.RootElement.GetProperty("features").EnumerateArray().ToList();
        var polygon = Assert.Single(Assert.Single(features, f => Kind(f) == "field").GetProperty("geometry").GetProperty("coordinates").EnumerateArray());
        Assert.Equal(2, polygon.GetArrayLength());
        // The hole outside every outer ring is shown as a line.
        Assert.Equal("LineString", Assert.Single(features, f => Kind(f) == "area").GetProperty("geometry").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Places_a_hole_in_the_smallest_outer_ring_around_it()
    {
        // A small outer ring inside the large one, e.g. an island in a lake, with the hole inside both.
        var set = await LoadAsync(
            $"""<PFD A="PFD1" C="Field" D="1"><PLN A="1">{Ring(1, 47, 8, 0.01)}{Ring(1, 47.003, 8.003, 0.004)}{Ring(2, 47.004, 8.004, 0.002)}</PLN></PFD>""");

        var map = await FieldMap.ReadAsync(set, Token);

        using var json = JsonDocument.Parse(map.GeoJson);
        var field = Assert.Single(json.RootElement.GetProperty("features").EnumerateArray(), f => Kind(f) == "field");
        Assert.Equal([1, 2], field.GetProperty("geometry").GetProperty("coordinates").EnumerateArray().Select(p => p.GetArrayLength()));
    }

    [Fact]
    public async Task Has_no_area_for_a_ring_that_repeats_a_position()
    {
        var set = await LoadAsync(
            """<PFD A="PFD1" C="Field" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="47" D="8"/><PNT A="2" C="47.01" D="8"/><PNT A="2" C="47" D="8"/></LSG></PLN></PFD>""");

        var map = await FieldMap.ReadAsync(set, Token);

        Assert.Null(map.AreaOf(set.TaskData.Partfields[0]));
        Assert.DoesNotContain("field", map.Kinds);
    }

    [Fact]
    public async Task Reports_a_partfield_whose_points_cannot_be_read_and_reads_the_others()
    {
        var set = await LoadAsync(
            """<PFD A="PFD1" C="Broken" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN></PFD>"""
            + $"""<PFD A="PFD2" C="Whole" D="1"><PLN A="1">{Ring(1, 47, 8, 0.01)}</PLN></PFD>""");

        var map = await FieldMap.ReadAsync(set, Token);

        Assert.StartsWith("Broken: ", Assert.Single(map.Failures), StringComparison.Ordinal);
        Assert.Null(map.AreaOf(set.TaskData.Partfields[0]));
        Assert.Equal("cannot be read (see the map)", FieldRows.Of(set, null, map)[0].BoundaryArea);
        Assert.True(map.CouldNotRead(set.TaskData.Partfields[0]));
        Assert.False(map.CouldNotRead(set.TaskData.Partfields[1]));
        Assert.NotNull(map.AreaOf(set.TaskData.Partfields[1]));
        Assert.NotNull(map.Bounds);
    }

    [Fact]
    public async Task Has_nothing_to_show_for_partfields_without_geometry()
    {
        // The second partfield's ring has no readable position: it has no area either.
        var set = await LoadAsync("""<PFD A="PFD1" C="Field" D="1"/><PFD A="PFD2" C="Field" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="" D=""/></LSG></PLN></PFD>""");

        var map = await FieldMap.ReadAsync(set, Token);

        Assert.Null(map.Bounds);
        Assert.Empty(map.Kinds);
        Assert.Null(map.AreaOf(set.TaskData.Partfields[0]));
        Assert.Null(map.AreaOf(set.TaskData.Partfields[1]));
        Assert.Null(FieldRows.Of(set, null, map)[1].BoundaryArea);
    }

    [Fact]
    public async Task Knows_a_partfield_with_only_a_line_by_its_features_but_outlines_none()
    {
        // A fence (line string type 7), and no boundary.
        var set = await LoadAsync("""<PFD A="PFD1" C="Field" D="1"><LSG A="7"><PNT A="2" C="47" D="8"/><PNT A="2" C="47.01" D="8.01"/></LSG></PFD>""");

        var map = await FieldMap.ReadAsync(set, Token);

        Assert.Equal(["line"], map.Kinds);
        Assert.Equal("PFD1", map.FeaturesOf(set.TaskData.Partfields[0]));
        Assert.Null(map.AddressFor(set.TaskData.Partfields[0]));
    }

    [Theory]
    [InlineData(125_413.4, 125_000u, "12.5413 ha, 0.3 % more than stated")]
    [InlineData(82_506.0, 82_500u, "8.2506 ha, less than 0.1 % more than stated")]
    [InlineData(100_000.0, 150_000u, "10 ha, 33.3 % less than stated")]
    [InlineData(40_261.0, 0u, "4.0261 ha")]
    [InlineData(40_261.0, null, "4.0261 ha")]
    public void Compares_the_area_of_the_boundary_with_the_stated_one(double computed, uint? stated, string expected) =>
        Assert.Equal(expected, AreaText.Of(computed, stated));

    [Fact]
    public async Task Does_not_compare_with_a_stated_area_that_cannot_be_read()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var loaded = await TaskDataSet.LoadAsync(new MemoryStream(zip), cancellationToken: Token);
        var map = await FieldMap.ReadAsync(loaded.TaskDataSet, Token);

        var rows = FieldRows.Of(loaded.TaskDataSet, loaded.Diagnostics, map);

        Assert.Equal("10.0455 ha", rows[1].BoundaryArea);
        Assert.Equal("5.8296 ha, 16.4 % less than stated", rows[0].BoundaryArea);
    }

    [Fact]
    public async Task The_session_reads_the_map_again_for_a_converted_revision()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var opened = session.Current!;
        Assert.Contains("guidance", opened.Fields.Kinds);

        await session.ConvertAsync(IsoVersion.V3);

        // Version 3 has no guidance patterns: the conversion removed them, and the revision's map shows none.
        Assert.DoesNotContain("guidance", session.Current!.Fields.Kinds);
        Assert.Contains("guidance", opened.Fields.Kinds);
    }

    [Fact]
    public async Task Measures_how_far_a_position_lies_from_a_partfield_s_boundary()
    {
        var set = await LoadAsync(
            $"""<PFD A="PFD1" C="Square" D="1"><PLN A="1">{Ring(1, 52.1, 7.0, 0.01)}</PLN></PFD><PFD A="PFD2" C="Holed" D="1"><PLN A="1">{Ring(1, 52.0, 7.0, 0.04)}{Ring(2, 52.01, 7.01, 0.02)}</PLN></PFD><PFD A="PFD3" C="Bare" D="1"/>""");
        var (square, holed, bare) = (set.TaskData.Partfields[0], set.TaskData.Partfields[1], set.TaskData.Partfields[2]);

        var map = await FieldMap.ReadAsync(set, Token);

        // From the south: to the nearest edge, not a corner; a tenth of a degree north is about 11.1 km.
        Assert.Equal(GeoMeasure.MetresPerDegreeNorth(52.0) * 0.1, map.DistanceTo(square, 52.0, 7.005)!.Value, 1);
        // Beside it to the west: to the edge's nearest point.
        Assert.Equal(GeoMeasure.MetresPerDegreeEast(52.105) * 0.01, map.DistanceTo(square, 52.105, 6.99)!.Value, 1);
        // Inside it no distance; in the middle of a hole the distance to the hole's nearer edges, east and west.
        Assert.Equal(0, map.DistanceTo(square, 52.105, 7.005));
        Assert.Equal(GeoMeasure.MetresPerDegreeEast(52.02) * 0.01, map.DistanceTo(holed, 52.02, 7.02)!.Value, 1);
        // Without a boundary, none.
        Assert.Null(map.DistanceTo(bare, 52.0, 7.0));
    }

    private static async Task<TaskDataSet> LoadAsync(string partfields)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + partfields + "</ISO11783_TaskData>"));
        return (await TaskDataSet.LoadAsync(store, cancellationToken: Token)).TaskDataSet;
    }

    private static string? Kind(JsonElement feature) => feature.GetProperty("properties").GetProperty("kind").GetString();

    private static IEnumerable<(double Longitude, double Latitude)> Positions(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array && element.GetArrayLength() == 2 && element[0].ValueKind == JsonValueKind.Number)
        {
            yield return (element[0].GetDouble(), element[1].GetDouble());
        }
        else if (element.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
        {
            var children = element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().ToList() : [.. element.EnumerateObject().Select(p => p.Value)];
            foreach (var position in children.SelectMany(Positions))
            {
                yield return position;
            }
        }
    }
}
