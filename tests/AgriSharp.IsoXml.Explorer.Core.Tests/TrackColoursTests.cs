using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TrackColoursTests
{
    [Fact]
    public void A_few_spikes_do_not_stretch_the_ranges_and_end_in_open_steps()
    {
        // 1 to 1000, a low and a high spike, and 0 apart.
        var value = Value();
        var colours = new TrackColours(value, Track(value, [0, 0, .. Enumerable.Range(1001, 1000), 1, 1_000_000]), []);

        Assert.Equal(["zero", "ramp-1", "ramp-2", "ramp-3", "ramp-4", "ramp-5"], colours.Legend(null).Keys.Select(k => k.Key));
        Assert.Equal(["0", "under 1212", "1212 to under 1404", "1404 to under 1596", "1596 to under 1788", "1788 and more"], colours.Legend(null).Keys.Select(k => k.Label));
        // As a strip: 0 apart, a number at each border between two steps, none at the open ends.
        var strip = colours.Legend(null).Strip!;
        Assert.Equal(["0", null, null, null, null, null], strip.Blocks.Select(b => b.Middle));
        Assert.Equal([null, null, "1212", "1404", "1596", "1788"], strip.Blocks.Select(b => b.Start));
        Assert.All(strip.Blocks, b => Assert.Null(b.End));
        Assert.Equal(colours.Legend(null).Keys, strip.Blocks.Select(b => new GridKey(b.Key, b.Label)));
        Assert.Equal(4, strip.Digits);
        Assert.Equal([TrackColours.Zero, 1], colours.Codes![1..3]);
        Assert.Equal([5, 1, 5], colours.Codes[^3..]);
    }

    [Fact]
    public void Few_values_have_a_step_each_and_nearly_constant_ones_are_ranges_up_to_the_most()
    {
        var value = Value();
        Assert.Equal(["ramp-3"], new TrackColours(value, Track(value, [9, 9, 9]), []).Legend(null).Keys.Select(k => k.Key));

        var nearly = new TrackColours(value, Track(value, [.. Enumerable.Repeat(100, 1000), 1, 2, 3, 4, 5, 501]), []);
        Assert.Equal("1 to under 101", nearly.Legend(null).Keys[0].Label);
        Assert.Equal("401 to 501", nearly.Legend(null).Keys[^1].Label);
    }

    [Fact]
    public void Numbers_too_long_for_a_strip_leave_the_list()
    {
        var value = Value();
        Assert.NotNull(new TrackColours(value, Track(value, [9, 9, 1_234_567]), []).Legend(null).Strip);
        Assert.NotNull(new TrackColours(value, Track(value, [.. Enumerable.Range(12_345, 9)]), []).Legend(null).Strip);
        Assert.Null(new TrackColours(value, Track(value, [.. Enumerable.Range(1_234_567, 9)]), []).Legend(null).Strip);
    }

    [Fact]
    public void A_value_recorded_nowhere_along_the_track_has_no_strip()
    {
        var value = Value();
        var legend = new TrackColours(value, Track(value, [TrackThinner.NoValue, TrackThinner.NoValue, TrackThinner.NoValue]), []).Legend(null);

        Assert.Equal(["Not recorded"], legend.Keys.Select(k => k.Label));
        Assert.Null(legend.Strip);
        Assert.True(legend.Raw);
    }

    [Fact]
    public void Steps_of_nearly_the_same_values_stand_for_different_ones()
    {
        var value = Value();
        var colours = new TrackColours(value, Track(value, [.. Enumerable.Range(0, 900).Select(i => 100 + (i % 3)), 1, 2, 3, 500]), []);

        Assert.Equal(["under 101", "101 to under 102", "102 to under 103", "103 to under 104", "104 and more"], colours.Legend(null).Keys.Select(k => k.Label));
        Assert.Equal([1, 2, 3], colours.Codes![..3]);
    }

    [Fact]
    public void Names_only_colours_that_a_line_has()
    {
        // No line leads to the first position.
        var value = Value();
        Assert.Equal(["7"], new TrackColours(value, Track(value, [TrackThinner.NoValue, 7, 7]), []).Legend(null).Keys.Select(k => k.Label));
    }

    [Fact]
    public void One_scale_for_all_tracks_and_none_where_the_value_is_not_recorded()
    {
        var (value, same, another) = (Value(), Value(), Value(ddi: 2));
        var colours = new TrackColours(
            value,
            Track(value, [TrackThinner.NoValue, 10, 20]),
            [new OtherTrack(1, "Second", Track(same, [30, 20, 10])), new OtherTrack(2, "Third", Track(another, [10, 10, 10]))]);

        Assert.Equal([TrackColours.None, 1, 3], colours.Codes!);
        Assert.Equal([5, 3, 1], colours.OtherCodes[0]);
        Assert.Equal([TrackColours.None, TrackColours.None, TrackColours.None], colours.OtherCodes[1]);
        Assert.Equal(["10", "20", "30", "Not recorded"], colours.Legend(null).Keys.Select(k => k.Label));
        Assert.Equal(["10", "20", "30"], colours.Legend(null).Strip!.Blocks.Select(b => b.Middle));
        Assert.Equal("DDI 1: not recorded", colours.Describe(0, null));
        Assert.Equal("DDI 1: 20", colours.Describe(2, null));
        Assert.Null(colours.Describe(3, null));
    }

    [Fact]
    public void Finds_a_value_of_another_machine_by_its_DDI_unless_a_manufacturer_defines_that()
    {
        var mine = Value(device: 1);
        Assert.NotNull(Series(Value(device: 2)).Find(mine));
        Assert.Null(Series(Value(device: 2, number: 3)).Find(mine));
        Assert.Null(Series(Value(device: 2, ddi: 0xE000)).Find(Value(device: 1, ddi: 0xE000)));
        Assert.NotNull(Series(Value(device: 1, ddi: 0xE000)).Find(Value(device: 1, ddi: 0xE000)));
    }

    [Fact]
    public void Names_values_with_the_same_title_by_their_elements_and_then_by_number()
    {
        var series = Series(Value(device: 1), Value(device: 2), Value(device: 2), Value(device: 1, ddi: 5));
        Assert.Equal(["DDI 1, DVC1", "DDI 1, DVC2 (1)", "DDI 1, DVC2 (2)", "DDI 5"], series.Names(null));
    }

    private static LoggedValue Value(int device = 1, ushort ddi = 1, ushort number = 0)
    {
        // Its own objects each time, as another TimeLog's header has; collected as from a file.
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Mics);
        var owner = new IsoDevice { Id = new IsoId("DVC", device) };
        owner.Elements.Add(new IsoDeviceElement { Id = new IsoId("DET", device), ObjectId = 1, Type = IsoDeviceElementType.Device, Number = number });
        set.TaskData.Devices.Add(owner);
        var header = new TimeLogHeader([new TimeLogValueDefinition(new IsoDdi(ddi), new IsoId("DET", device))]);
        var collector = new SeriesCollector(header.ValueDefinitions);
        collector.Add(collector.Record(new DateTime(2027, 8, 12)), 0, 1);
        return collector.Finish(set).Logged[0];
    }

    private static TimeLogSeries Series(params LoggedValue[] values) => new(default, TimeSpan.FromSeconds(1), 1, values, 0);

    private static TimeLogTrack Track(LoggedValue value, int[] values) => new(
        new byte[values.Length * 16], [0], new byte[values.Length * 8], values.Length, values.Length, 0.5, false, null, [], Series(value), [values]);
}
