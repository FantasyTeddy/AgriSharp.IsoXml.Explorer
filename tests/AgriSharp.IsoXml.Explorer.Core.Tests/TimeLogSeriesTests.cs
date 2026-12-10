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

        // 38 min 56 s: beyond 1,024 steps of 1 s, so steps of 4 s.
        Assert.Equal(new DateTime(2027, 3, 16, 9, 0, 0), series.Start);
        Assert.Equal(TimeSpan.FromSeconds(4), series.Step);
        Assert.Equal(585, series.Buckets);
        Assert.Equal(0, series.NotLogged);
        Assert.Equal(
            [
                ("Total area", "of Sprayer, DDI 116 (hex 0074), in ha", "ha", 2, "from 0.01 ha to 12.07 ha"),
                ("Rate", "of Boom, DDI 1 (hex 0001), in l/ha", "l/ha", 0, "from 150 l/ha to 250 l/ha"),
            ],
            series.Show(null).Select(v => (v.Title, v.Detail, v.Unit, v.Decimals, v.Range)));
        Assert.All(series.Show(null), v => Assert.Equal(2 * 585, v.Values.Length));
        // The rate is recorded only when it changes, and holds until the next; nothing is recorded in the 25 s turns,
        // where the line breaks: the same steps for both values.
        Assert.Equal(142, series.Show(null)[1].Values.Count(v => v is null));
        Assert.Equal(series.Show(null)[0].Values.Select(v => v is null), series.Show(null)[1].Values.Select(v => v is null));
        Assert.Equal(250, series.Show(null)[1].Values.Max());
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
    public void Names_values_it_cannot_relate_to_a_device_and_counts_those_never_recorded()
    {
        var (collector, _) = Collector(
            new TimeLogValueDefinition(new IsoDdi(0xFF00), new IsoId("DET", 9)),
            new TimeLogValueDefinition(new IsoDdi(0xFF01), new IsoId("DET", 9)));
        Add(collector, 0, 42);

        var series = collector.Finish(new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis));

        var value = Assert.Single(series.Show(null));
        Assert.Equal(("DDI 65280 (hex FF00)", "of DET9 (not found in the devices), raw values", null, "always 42"), (value.Title, value.Detail, value.Unit, value.Range));
        Assert.Equal(1, series.NotLogged);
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
