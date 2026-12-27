using System.IO.Compression;
using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class GridMapTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Offers_each_task_with_a_grid_with_the_area_its_layout_covers()
    {
        var set = await ExampleSet.CreateAsync(Token);

        var choices = GridChoice.Of(set);

        Assert.Equal(["Spring fertilizing", "Top dressing"], choices.Select(c => c.Title));
        var extent = choices[0].Extent!;
        Assert.Equal(choices[0].Grid.MinimumEastPosition, extent.West);
        Assert.Equal(choices[0].Grid.MinimumNorthPosition + (8 * 0.0003), extent.North, 9);
    }

    [Fact]
    public async Task Colours_zones_that_set_one_value_of_one_DDI_by_that_value()
    {
        var set = await ExampleSet.CreateAsync(Token);

        var map = await GridMap.ReadAsync(set, Fertilizing(set).Grids[0], Token);

        Assert.Equal((8, 11), (map.Rows, map.Columns));
        Assert.Equal("zones by DDI 1, from the least to the most", map.Legend(null).Caption);
        Assert.Equal(
            [new GridKey("ramp-1", "Zone 2 Low rate: 150 l/ha"), new GridKey("ramp-3", "Zone 1 Standard rate: 200 l/ha"), new GridKey("ramp-5", "Zone 3 High rate: 250 l/ha")],
            map.Legend(null).Keys);
        Assert.Equal("l/ha", map.Legend(null).Strip!.Unit);
        Assert.Equal(["150", "200", "250"], map.Legend(null).Strip!.Blocks.Select(b => b.Middle));
        Assert.Null(map.Legend(null).Note);
        Assert.Equal(UnitGap.None, map.Legend(null).NoUnit);
        // Low in the south-west corner, high in the north-east.
        Assert.Equal(0, map.Colours[0]);
        Assert.Equal(2, map.Colours[^1]);
        Assert.Equal(88, map.Colours.Length);
        Assert.Equal("Row 1, column 1 from the south-west corner: Zone 2 Low rate, DDI 1 = 150 l/ha", map.Describe(0, 0));
        Assert.Empty(map.Problems);
        Assert.Equal(new Dictionary<byte, string> { [1] = "ramp-3", [2] = "ramp-1", [3] = "ramp-5" }, map.ZoneKeys);
    }

    [Fact]
    public async Task Colours_values_in_five_equal_ranges_from_the_least_to_the_most()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var grid = set.TaskData.Tasks.Single(t => t.Designator == "Top dressing").Grids[0];

        var map = await GridMap.ReadAsync(set, grid, Token);

        Assert.Equal("DDI 1, from the least to the most", map.Legend(null).Caption);
        Assert.Equal(["ramp-1", "ramp-2", "ramp-3", "ramp-4", "ramp-5"], map.Legend(null).Keys.Select(k => k.Key));
        Assert.Equal(
            ["130 l/ha to under 152 l/ha", "152 l/ha to under 175 l/ha", "175 l/ha to under 197 l/ha", "197 l/ha to under 220 l/ha", "220 l/ha to 242 l/ha"],
            map.Legend(null).Keys.Select(k => k.Label));
        Assert.Equal(["130", "152", "175", "197", "220"], map.Legend(null).Strip!.Blocks.Select(b => b.Start));
        Assert.Equal([null, null, null, null, "242"], map.Legend(null).Strip!.Blocks.Select(b => b.End));
        // 150 l/ha in the south-west corner, 130 l/ha in the dip west of the middle rows, about 242 l/ha in the north-east.
        Assert.Equal(0, map.Colours[0]);
        Assert.Equal(0, map.Colours[7 * 13]);
        Assert.Equal(4, map.Colours[^1]);
        Assert.Equal("Row 1, column 1 from the south-west corner: DDI 1 = 150 l/ha", map.Describe(0, 0));
    }

    [Fact]
    public async Task Says_where_no_unit_is_known_for_the_values()
    {
        var (set, grid) = await WithValuesAsync(column => 1_000 + column);

        var map = await GridMap.ReadAsync(set, grid, Token);

        Assert.Equal(UnitGap.All, map.Legend(null).NoUnit);
        Assert.Equal("Row 1, column 1 from the south-west corner: DDI 1 = 1000, no unit known", map.Describe(0, 0));
    }

    [Theory]
    [InlineData(1, "ramp-3")]
    [InlineData(2, "ramp-1 ramp-5")]
    [InlineData(5, "ramp-1 ramp-2 ramp-3 ramp-4 ramp-5")]
    public async Task Gives_each_value_its_own_step_when_there_are_five_or_fewer(int distinct, string steps)
    {
        var (set, grid) = await WithValuesAsync(column => -500 + (column % distinct));

        var map = await GridMap.ReadAsync(set, grid, Token);

        Assert.Equal(steps.Split(' '), map.Legend(null).Keys.Select(k => k.Key));
        Assert.Equal(Enumerable.Range(-500, distinct).Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)), map.Legend(null).Keys.Select(k => k.Label));
        Assert.Equal(distinct - 1, map.Colours[distinct - 1]);
    }

    [Fact]
    public async Task Puts_six_values_in_five_ranges_with_the_most_in_the_last()
    {
        var (set, grid) = await WithValuesAsync(column => 10 + (column % 6 * 2));

        var map = await GridMap.ReadAsync(set, grid, Token);

        Assert.Equal(["10 to under 12", "12 to under 14", "14 to under 16", "16 to under 18", "18 to 20"], map.Legend(null).Keys.Select(k => k.Label));
        Assert.Equal([0, 1, 2, 3, 4, 4], map.Colours.Take(6).Select(c => (int)c));
    }

    [Fact]
    public async Task Gives_the_value_0_a_colour_of_its_own_outside_the_ranges()
    {
        var (set, grid) = await WithValuesAsync(column => column < 2 ? 0 : 1_000 + (column * 100));

        var map = await GridMap.ReadAsync(set, grid, Token);

        Assert.Equal(new GridKey("zero", "0"), map.Legend(null).Keys[0]);
        Assert.Equal("DDI 1, from the least to the most, 0 apart", map.Legend(null).Caption);
        // The ranges start at the least other value.
        Assert.Equal("1200 to under 1400", map.Legend(null).Keys[1].Label);
        Assert.Equal([0, 0, 1], map.Colours.Take(3).Select(c => (int)c));
    }

    [Fact]
    public async Task Spreads_negative_and_positive_values_over_the_ranges_with_0_apart()
    {
        var (set, grid) = await WithValuesAsync(column => column - 5);

        var map = await GridMap.ReadAsync(set, grid, Token);

        Assert.Equal(["zero", "ramp-1", "ramp-2", "ramp-3", "ramp-4", "ramp-5"], map.Legend(null).Keys.Select(k => k.Key));
        Assert.Equal("-5 to under -3", map.Legend(null).Keys[1].Label);
        Assert.Equal("5 to 7", map.Legend(null).Keys[^1].Label);
        // -5 in the first range, 0 in its own colour, 7 in the last.
        Assert.Equal([1, 0, 5], new[] { map.Colours[0], map.Colours[5], map.Colours[12] }.Select(c => (int)c));
    }

    [Fact]
    public async Task Holds_back_a_grid_asked_for_while_the_set_changes()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var opened = session.Current!;

        var release = await opened.HoldForChangeAsync();
        var read = opened.ReadGridAsync(opened.Grids[0].Grid);
        await Task.Delay(50, Token);
        Assert.False(read.IsCompleted);

        release();
        Assert.NotNull((await read).Map);
    }

    [Fact]
    public async Task Shows_only_the_value_0_when_every_cell_has_it()
    {
        var (set, grid) = await WithValuesAsync(_ => 0);

        var map = await GridMap.ReadAsync(set, grid, Token);

        Assert.Equal(new GridKey("zero", "0"), Assert.Single(map.Legend(null).Keys));
    }

    [Fact]
    public async Task Gives_a_zone_of_value_0_the_colour_of_0()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = Fertilizing(set);
        WithoutUnits(task);
        task.TreatmentZones.Single(z => z.Code == 2).ProcessDataVariables[0].Value = 0;

        var map = await GridMap.ReadAsync(set, task.Grids[0], Token);

        Assert.Equal(
            [new GridKey("zero", "Zone 2 Low rate: 0"), new GridKey("ramp-1", "Zone 1 Standard rate: 2000000"), new GridKey("ramp-5", "Zone 3 High rate: 2500000")],
            map.Legend(null).Keys);
    }

    [Fact]
    public async Task Says_when_only_some_zones_have_no_unit()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = Fertilizing(set);
        task.TreatmentZones.Single(z => z.Code == 3).ProcessDataVariables[0].ValuePresentation = null;

        var map = await GridMap.ReadAsync(set, task.Grids[0], Token);

        Assert.Equal(UnitGap.Some, map.Legend(null).NoUnit);
        // Not one unit for all: no strip.
        Assert.Null(map.Legend(null).Strip);
    }

    [Fact]
    public async Task Refuses_a_grid_too_large_to_draw_before_reading_it()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var grid = Fertilizing(set).Grids[0];
        grid.MaximumRow = GridMap.LargestSide + 1;

        var refused = await Assert.ThrowsAsync<NotSupportedException>(() => GridMap.ReadAsync(set, grid, Token));
        Assert.Contains("4097 rows", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_a_grid_file_too_long_to_read_before_reading_it()
    {
        // The example zip with the first grid's file longer than the map reads; zeros take little room in the zip.
        using var zip = new MemoryStream();
        await zip.WriteAsync(await TestFiles.ZipAsync(), Token);
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = archive.Entries.Single(e => e.Name == "GRD00001.BIN");
            var path = entry.FullName;
            entry.Delete();
            await using var content = await archive.CreateEntry(path).OpenAsync(Token);
            var zeros = new byte[1 << 20];
            for (var written = 0L; written <= GridMap.LargestFile; written += zeros.Length)
            {
                await content.WriteAsync(zeros, Token);
            }
        }

        zip.Position = 0;
        var opened = (await TaskDataOpener.OpenFileAsync("large.zip", zip.Length, zip, Token)).Opened!;

        var refused = await Assert.ThrowsAsync<NotSupportedException>(() => GridMap.ReadAsync(opened.Set, Fertilizing(opened.Set).Grids[0], Token));
        Assert.Equal("The grid's file is larger than the 64 MiB the map reads.", refused.Message);
    }

    [Fact]
    public async Task Gives_zones_colours_of_their_own_when_they_set_different_DDIs()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = Fertilizing(set);
        task.TreatmentZones.Single(z => z.Code == 3).ProcessDataVariables[0].Ddi = IsoDdi.Parse("0006");

        var map = await GridMap.ReadAsync(set, task.Grids[0], Token);

        Assert.Equal("zones, each in a colour of its own", map.Legend(null).Caption);
        Assert.Null(map.Legend(null).Strip);
        Assert.Equal(
            [new GridKey("zone-1", "Zone 1 Standard rate"), new GridKey("zone-2", "Zone 2 Low rate"), new GridKey("zone-3", "Zone 3 High rate")],
            map.Legend(null).Keys);
        Assert.Equal(1, map.Colours[0]);
    }

    [Fact]
    public async Task Shares_one_colour_among_the_zones_past_the_eighth()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = Fertilizing(set);
        for (byte code = 4; code <= 10; code++)
        {
            var zone = new IsoTreatmentZone { Code = code };
            zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = code * 1_000 });
            zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0006"), Value = 1 });
            task.TreatmentZones.Add(zone);
        }

        var cells = set.CreateZoneGridCells(task, task.Grids[0]);
        for (var row = 0; row < cells.Rows; row++)
        {
            for (var column = 0; column < cells.Columns; column++)
            {
                cells.SetZone(row, column, (byte)(1 + (column % 10)));
            }
        }

        set.SetGridCells(cells);

        var map = await GridMap.ReadAsync(set, task.Grids[0], Token);

        Assert.Equal(9, map.Legend(null).Keys.Count);
        Assert.Equal(new GridKey("zone-other", "Further zones"), map.Legend(null).Keys[^1]);
        // Zones 9 and 10 in columns 9 and 10.
        Assert.Equal(8, map.Colours[8]);
        Assert.Equal(8, map.Colours[9]);
        Assert.Equal(7, map.Colours[7]);
    }

    [Fact]
    public async Task Marks_cells_whose_zone_the_task_lacks_and_reports_them()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = Fertilizing(set);
        task.TreatmentZones.Remove(task.TreatmentZones.Single(z => z.Code == 3));

        var map = await GridMap.ReadAsync(set, task.Grids[0], Token);

        Assert.Equal(["ramp-1", "ramp-5", "none"], map.Legend(null).Keys.Select(k => k.Key));
        Assert.Equal(2, map.Colours[^1]);
        Assert.NotEmpty(map.Problems);
        Assert.Equal("Row 8, column 11 from the south-west corner: zone 3, which the task lacks or has more than once", map.Describe(7, 10));
    }

    [Fact]
    public async Task Shows_values_with_their_value_presentation()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = Fertilizing(set);
        var presentation = new IsoValuePresentation { Id = IsoId.Parse("VPN1"), Offset = 0, Scale = 0.0001, NumberOfDecimals = 0, UnitDesignator = "l/ha" };
        set.TaskData.ValuePresentations.Add(presentation);
        foreach (var zone in task.TreatmentZones)
        {
            zone.ProcessDataVariables[0].ValuePresentation = presentation;
        }

        var map = await GridMap.ReadAsync(set, task.Grids[0], Token);

        Assert.Equal("Zone 2 Low rate: 150 l/ha", map.Legend(null).Keys[0].Label);
        Assert.Equal("DDI 1 = 150 l/ha", ValueText.Quantity(task.TreatmentZones.Single(z => z.Code == 2).ProcessDataVariables[0], 1_500_000));
    }

    [Fact]
    public async Task Says_why_a_grid_cannot_be_read_and_reads_it_once_per_revision()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var opened = session.Current!;
        var grids = opened.Grids;
        var fileName = grids[1].Grid.FileName;
        grids[1].Grid.FileName = "GRD00099";

        var first = opened.ReadGridAsync(grids[0].Grid);
        Assert.Same(first, opened.ReadGridAsync(grids[0].Grid));
        Assert.NotNull((await first).Map);

        var missing = await opened.ReadGridAsync(grids[1].Grid);
        Assert.Null(missing.Map);
        Assert.Contains("GRD00099", missing.Failure, StringComparison.Ordinal);

        // A revision reads again.
        grids[1].Grid.FileName = fileName;
        await session.ConvertAsync(IsoVersion.V3);
        Assert.NotSame(first, session.Current!.ReadGridAsync(session.Current.Grids[0].Grid));
    }

    [Fact]
    public void Finds_the_area_around_several()
    {
        Assert.Null(MapBounds.Around([null]));
        Assert.Equal(
            new MapBounds(1, 2, 7, 8),
            MapBounds.Around([new MapBounds(1, 4, 5, 6), null, new MapBounds(3, 2, 7, 8)]));
    }

    // The top dressing's grid with a value for each column, the same in every row, and without a unit.
    private static async Task<(TaskDataSet Set, IsoGrid Grid)> WithValuesAsync(Func<int, int> value)
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = set.TaskData.Tasks.Single(t => t.Designator == "Top dressing");
        WithoutUnits(task);
        var cells = set.CreateValueGridCells(task, task.Grids[0]);
        for (var row = 0; row < cells.Rows; row++)
        {
            for (var column = 0; column < cells.Columns; column++)
            {
                cells.SetValues(row, column, value(column));
            }
        }

        set.SetGridCells(cells);
        return (set, task.Grids[0]);
    }

    // The values as the cells hold them: the example's value presentation removed.
    private static void WithoutUnits(IsoTask task)
    {
        foreach (var variable in task.TreatmentZones.SelectMany(z => z.ProcessDataVariables))
        {
            variable.ValuePresentation = null;
        }
    }

    private static IsoTask Fertilizing(TaskDataSet set) => set.TaskData.Tasks.Single(t => t.Designator == "Spring fertilizing");
}
