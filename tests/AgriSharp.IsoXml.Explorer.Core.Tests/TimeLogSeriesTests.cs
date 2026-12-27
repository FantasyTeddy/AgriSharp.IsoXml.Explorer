using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TimeLogSeriesTests
{
    private static readonly DateTime Start = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Unspecified);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Charts_the_values_of_the_example_in_the_device_units()
    {
        var set = await ExampleSet.CreateAsync(Token);

        var series = (await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token)).Series;

        // 21 min 14 s: beyond 1,024 steps of 1 s, so steps of 2 s.
        Assert.Equal(new DateTime(2027, 3, 16, 9, 0, 0), series.Start);
        Assert.Equal(TimeSpan.FromSeconds(2), series.Step);
        Assert.Equal(637, series.Buckets);
        Assert.Equal(0, series.NotLogged);
        Assert.Equal(
            [
                ("Rate", "Sprayer", "Boom", "DDI 1", "l/ha, by the Sprayer", "l/ha", 0, "from 150 l/ha to 250 l/ha"),
                ("Total area", null, "Sprayer", "DDI 116", "ha, by the Sprayer", "ha", 2, "from 0.01 ha to 5.84 ha"),
            ],
            series.Show(null).Select(v => (v.Title, v.Device, v.Origin, v.Ddi?.Text, v.Shown, v.Unit, v.Decimals, v.Range)));
        Assert.Equal([("150", "250", false), ("0.01", "5.84", false)], series.Show(null).Select(v => (v.Least, v.Most, v.Constant)));
        Assert.All(series.Show(null), v => Assert.Equal(2 * 637, v.Values.Length));
        // The rate is recorded only when it changes, and holds until the next; nothing is recorded in the 25 s turns,
        // where the line breaks: the same steps for both values.
        Assert.Equal(288, series.Show(null)[0].Values.Count(v => v is null));
        Assert.Equal(series.Show(null)[0].Values.Select(v => v is null), series.Show(null)[1].Values.Select(v => v is null));
        Assert.Equal(250, series.Show(null)[0].Values.Max());
    }

    [Fact]
    public void Merges_steps_beyond_the_last()
    {
        var (collector, _) = Collector(new TimeLogValueDefinition(new IsoDdi(0xFF00), new IsoId("DET", 1)));

        // Records at 0 s, 10 s, 11 s, 1,500 s, 2,500 s and 3,000 s; the value is in four of them.
        Add(collector, 0, null);
        Add(collector, 10, 5);
        Add(collector, 11, 7);
        Add(collector, 1_500, 3);
        Add(collector, 2_500, 9);
        Add(collector, 3_000, null);
        var series = collector.Finish(new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis));

        Assert.Equal(TimeSpan.FromSeconds(4), series.Step);
        Assert.Equal(751, series.Buckets);
        var values = Assert.Single(series.Show(null)).Values;
        // Steps of 4 s: 0-3 s a record, but no value yet; 8-11 s from 5 to 7; no record in the steps between.
        Assert.Equal([null, null, null, null, 5, 7, null, null], values[..8]);
        Assert.Equal([null, null, 3, 3, null, null], values[(2 * 374)..(2 * 377)]);
        // The last record holds no value: the value stays as last recorded.
        Assert.Equal([null, null, 9, 9], values[^4..]);
        Assert.Equal("from 3 to 9", series.Show(null)[0].Range);
        Assert.Equal(0, series.Show(null)[0].Decimals);
    }

    [Fact]
    public void Breaks_the_line_where_no_record_was_made()
    {
        var (collector, _) = Collector(new TimeLogValueDefinition(new IsoDdi(0xFF00), new IsoId("DET", 1)));

        // A record each second for 10 s, a pause, then records again without the value: it is still 5.
        for (var s = 0; s < 10; s++)
        {
            Add(collector, s, s == 0 ? 5 : null);
        }

        Add(collector, 100, null);
        var values = Assert.Single(collector.Finish(new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis)).Show(null)).Values;

        Assert.All(values[..20], v => Assert.Equal(5, v));
        Assert.All(values[20..200], v => Assert.Null(v));
        Assert.Equal([5, 5], values[200..]);
    }

    [Fact]
    public async Task Names_the_element_that_stands_for_the_device_as_the_device()
    {
        var set = await ExampleSet.CreateAsync(Token);
        set.TaskData.Devices.SelectMany(d => d.Elements).Single(e => e.Designator == "Sprayer").Designator = "Main";
        foreach (var data in set.TaskData.Devices.SelectMany(d => d.ProcessData))
        {
            data.Designator = "Logged";
        }

        var series = (await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token)).Series;

        Assert.Equal([("Sprayer", "Boom"), (null, "Sprayer")], series.Show(null).Select(v => (v.Device, v.Origin)));
        Assert.Equal(["Logged, Boom", "Logged, Sprayer"], series.Names(null));
    }

    [Fact]
    public void Names_values_it_cannot_relate_to_a_device_and_counts_those_never_recorded()
    {
        var (collector, _) = Collector(
            new TimeLogValueDefinition(new IsoDdi(0xFF00), new IsoId("DET", 9)),
            new TimeLogValueDefinition(new IsoDdi(0xFF01), new IsoId("DET", 9)));
        Add(collector, 0, 42);

        var series = collector.Finish(new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis));

        var value = Assert.Single(series.Show(null));
        Assert.Equal(("DDI 65280", "DET9 (not found in the devices)", "raw values", null, null, "always 42"),
            (value.Title, value.Origin, value.Note, value.Shown, value.Unit, value.Range));
        Assert.True(value.Constant);
        Assert.Equal(1, series.NotLogged);
    }

    [Fact]
    public void Shows_rate_yield_speed_and_area_first_and_values_that_stay_the_same_last()
    {
        var boom = new IsoId("DET", 1);
        var section = new IsoId("DET", 2);
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var device = new IsoDevice { Id = new IsoId("DVC", 1) };
        device.Elements.Add(new IsoDeviceElement { Id = boom, ObjectId = 1, Type = IsoDeviceElementType.Function });
        device.Elements.Add(new IsoDeviceElement { Id = section, ObjectId = 2, Type = IsoDeviceElementType.Section });
        var own = new IsoDeviceProcessData { ObjectId = 3, Ddi = new IsoDdi(0xEA7E), ValuePresentationObjectId = 4 };
        device.ProcessData.Add(own);
        device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = 4, Scale = 1, UnitDesignator = "km/h" });
        device.Elements[0].ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = 3 });
        set.TaskData.Devices.Add(device);
        // The DDI, the element, and the first and last value of each.
        (int Ddi, IsoId Element, int First, int Last)[] values =
        [
            (134, boom, 5, 5), // an offset of the machine
            (84, boom, 0, 0), // a yield that stays 0
            (149, boom, 1, 9), // fuel
            (7, section, 1, 9), // rate of a section
            (116, boom, 1, 9), // area
            (0xEA7E, boom, 1, 9), // speed, by its unit
            (90, boom, 1, 9), // yield
            (6, boom, 200, 200), // a rate that stays the same
            (7, boom, 1, 9), // rate
        ];
        var collector = new SeriesCollector(
            new TimeLogHeader(values.Select(v => new TimeLogValueDefinition(new IsoDdi((ushort)v.Ddi), v.Element))).ValueDefinitions);
        var first = collector.Record(Start);
        var last = collector.Record(Start.AddSeconds(5));
        for (var i = 0; i < values.Length; i++)
        {
            collector.Add(first, i, values[i].First);
            collector.Add(last, i, values[i].Last);
        }

        var logged = collector.Finish(set).Logged;

        Assert.Equal(
            [(7, boom), (6, boom), (90, boom), (0xEA7E, boom), (116, boom), (7, section), (149, boom), (84, boom), (134, boom)],
            logged.Select(v => ((int)v.Definition.Ddi!.Value.Value, v.Definition.DeviceElementId!.Value)));
    }

    [Fact]
    public void Has_no_values_without_records()
    {
        var (collector, _) = Collector(new TimeLogValueDefinition(new IsoDdi(0xFF00), new IsoId("DET", 1)));

        Assert.Same(TimeLogSeries.Empty, collector.Finish(new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis)));
    }

    private static (SeriesCollector Collector, TimeLogHeader Header) Collector(params TimeLogValueDefinition[] definitions)
    {
        var header = new TimeLogHeader(definitions);
        return (new SeriesCollector(header.ValueDefinitions), header);
    }

    private static void Add(SeriesCollector collector, int seconds, int? value)
    {
        var bucket = collector.Record(Start.AddSeconds(seconds));
        if (value is { } v)
        {
            collector.Add(bucket, 0, v);
        }
    }
}
