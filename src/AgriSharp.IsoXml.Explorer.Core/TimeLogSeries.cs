using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>One value of a TimeLog over time, as its chart shows it.</summary>
/// <param name="Title">What the value is: the name of its process data, or its DDI.</param>
/// <param name="Detail">Where it comes from: the device element, the DDI and the unit, as far as known.</param>
/// <param name="Unit">
/// The unit of <paramref name="Values"/>: the device's, else the data dictionary's, or <see langword="null"/> for raw
/// values.
/// </param>
/// <param name="Decimals">How many decimals the value is shown with.</param>
/// <param name="Values">
/// Two values per time bucket, the least and the most, in <paramref name="Unit"/>; both <see langword="null"/> before
/// the value is first logged and in a bucket without any record, e.g. a pause in recording. A bucket with records but
/// without a logged value holds the last value before it, as a record holds only the values that changed or were due.
/// </param>
/// <param name="Range">The least and the most value, for reading, e.g. "from 150 l/ha to 250 l/ha".</param>
public sealed record ValueSeries(string Title, string Detail, string? Unit, int Decimals, double?[] Values, string Range);

/// <summary>
/// One value of a TimeLog as it was collected: its raw values per time bucket, and what the device says about it.
/// </summary>
/// <param name="Definition">The value as the TimeLog's header lists it.</param>
/// <param name="Device">The device whose element logs it, if found.</param>
/// <param name="Element">The element that logs it, if found in its device's tree.</param>
/// <param name="Data">The element's process data with the value's DDI, if any.</param>
/// <param name="Presentation">The device's value presentation of it, if any.</param>
/// <param name="Raw">Two raw values per time bucket, as <see cref="ValueSeries.Values"/> holds them scaled.</param>
/// <param name="Lowest">The least raw value logged.</param>
/// <param name="Highest">The most raw value logged.</param>
public sealed record LoggedValue(
    TimeLogValueDefinition Definition,
    IsoDevice? Device,
    DeviceElementNode? Element,
    DeviceProcessDataNode? Data,
    IsoDeviceValuePresentation? Presentation,
    double?[] Raw,
    long Lowest,
    long Highest)
{
    /// <summary>
    /// The value as its chart shows it: in the device's unit where the device states it, else in the unit of the data
    /// dictionary the user loaded, else raw; named by its process data, else by its DDI. A value of a PGN is named by
    /// the PGN and shown raw.
    /// </summary>
    public ValueSeries Show(IDdiDictionary? names)
    {
        var scale = Definition.Pgn is null && Definition.Ddi is { } ddi ? ValueScale.Of(Presentation, ddi, names, Device) : ValueScale.Raw;
        var values = new double?[Raw.Length];
        for (var i = 0; i < Raw.Length; i++)
        {
            values[i] = Raw[i] is { } raw ? scale.Value((long)raw) : null;
        }

        var range = Lowest == Highest
            ? $"always {scale.Text(Lowest)}"
            : $"from {scale.Text(Lowest)} to {scale.Text(Highest)}";
        var (title, detail) = Describe(scale, names);
        return new ValueSeries(title, detail, scale.Unit, scale.Decimals, values, range);
    }

    private (string Title, string Detail) Describe(ValueScale scale, IDdiDictionary? names)
    {
        // A value read from a PGN is described by it, whatever DDI the header also states: the library reads both.
        if (Definition.Pgn is not null || Definition.Ddi is not { } ddi)
        {
            // A value of a PGN, or one whose DDI the header states in a way that cannot be read.
            return Definition.Pgn is { } number
                ? (string.Create(CultureInfo.InvariantCulture, $"PGN {number}, bits {Definition.PgnStartBit} to {Definition.PgnStopBit}"),
                    $"of {Definition.DeviceElementId?.ToString() ?? "no element"}, raw values")
                : ("A value whose DDI cannot be read", $"of {Definition.DeviceElementId?.ToString() ?? "no element"}, raw values");
        }

        var title = string.IsNullOrWhiteSpace(Data?.ProcessData.Designator) ? ValueText.Ddi(ddi, names, Device) : Data.ProcessData.Designator;
        var parts = new List<string>(3);
        parts.Add(Element is not null
            ? $"of {(string.IsNullOrWhiteSpace(Element.Element.Designator) ? Definition.DeviceElementId.ToString() : Element.Element.Designator)}"
            : $"of {Definition.DeviceElementId?.ToString() ?? "no element"} (not found in the devices)");
        if (Data is not null)
        {
            parts.Add(ValueText.Ddi(ddi, names, Device));
        }

        parts.Add(scale.Source switch
        {
            ValueSource.Device => scale.Unit is { } unit ? $"in {unit}" : "as the device shows it",
            ValueSource.Dictionary => scale.Unit is { } unit ? $"in {unit} by the data dictionary" : "scaled by the data dictionary",
            _ => "raw values",
        });
        return (title, string.Join(", ", parts));
    }
}

/// <summary>The values of a TimeLog over time, reduced to the least and the most value per time bucket.</summary>
/// <param name="Start">The time of the first record, as the TimeLog writes it (it states no time zone).</param>
/// <param name="Step">How long each time bucket is.</param>
/// <param name="Buckets">How many time buckets there are, from <paramref name="Start"/>.</param>
/// <param name="Logged">The values logged at least once, in the order of the header.</param>
/// <param name="NotLogged">How many values the header lists that no record holds.</param>
public sealed record TimeLogSeries(DateTime Start, TimeSpan Step, int Buckets, IReadOnlyList<LoggedValue> Logged, int NotLogged)
{
    /// <summary>The end of the last time bucket: the time axis reaches to it.</summary>
    public DateTime End => Start + (Step * Buckets);

    /// <summary>The values as their charts show them, with the data dictionary the user loaded, if any.</summary>
    public IReadOnlyList<ValueSeries> Show(IDdiDictionary? names) => [.. Logged.Select(v => v.Show(names))];

    /// <summary>A TimeLog without records.</summary>
    public static TimeLogSeries Empty { get; } = new(default, TimeSpan.FromSeconds(1), 0, [], 0);
}

/// <summary>
/// Collects the values of a TimeLog while it is read, in a fixed number of time buckets, so that the memory it takes
/// stays bounded for any length: when a time lies beyond the last bucket, pairs of buckets are merged and each covers
/// twice the time.
/// </summary>
internal sealed class SeriesCollector
{
    /// <summary>The number of time buckets: two values each, about one or two per pixel of a chart's width.</summary>
    public const int Capacity = 1024;

    private readonly IReadOnlyList<TimeLogValueDefinition> _definitions;
    private readonly int[]?[] _least;
    private readonly int[]?[] _most;
    private readonly int[]?[] _last;
    private readonly bool[]?[] _has;
    private readonly bool[] _recorded = new bool[Capacity];
    private DateTime? _start;
    private long _step = TimeSpan.TicksPerSecond;
    private int _used;

    public SeriesCollector(IReadOnlyList<TimeLogValueDefinition> definitions)
    {
        _definitions = definitions;
        _least = new int[]?[definitions.Count];
        _most = new int[]?[definitions.Count];
        _last = new int[]?[definitions.Count];
        _has = new bool[]?[definitions.Count];
    }

    /// <summary>A record at a time: the time axis reaches it. Returns its time bucket.</summary>
    public int Record(DateTime time)
    {
        _start ??= time;
        // A time before the first record (the reader reports it) is counted in the first bucket.
        var ticks = Math.Max(0, (time - _start.Value).Ticks);
        while (ticks / _step >= Capacity)
        {
            Merge();
        }

        var bucket = (int)(ticks / _step);
        _used = Math.Max(_used, bucket + 1);
        _recorded[bucket] = true;
        return bucket;
    }

    /// <summary>A value logged in the record of <paramref name="bucket"/>.</summary>
    public void Add(int bucket, int definition, int value)
    {
        if (definition < 0 || definition >= _definitions.Count)
        {
            return;
        }

        var has = _has[definition] ??= new bool[Capacity];
        var least = _least[definition] ??= new int[Capacity];
        var most = _most[definition] ??= new int[Capacity];
        var last = _last[definition] ??= new int[Capacity];
        if (!has[bucket])
        {
            has[bucket] = true;
            least[bucket] = most[bucket] = value;
        }
        else
        {
            least[bucket] = Math.Min(least[bucket], value);
            most[bucket] = Math.Max(most[bucket], value);
        }

        last[bucket] = value;
    }

    /// <summary>The values as collected, each with the device element that logs it.</summary>
    public TimeLogSeries Finish(TaskDataSet set)
    {
        if (_start is not { } start)
        {
            return TimeLogSeries.Empty;
        }

        var trees = set.TaskData.Devices.Select(d => d.GetElementTree()).ToList();
        var values = new List<LoggedValue>();
        var notLogged = 0;
        for (var d = 0; d < _definitions.Count; d++)
        {
            if (_has[d] is { } has)
            {
                values.Add(Series(_definitions[d], trees, has, _least[d]!, _most[d]!, _last[d]!));
            }
            else
            {
                notLogged++;
            }
        }

        return new TimeLogSeries(start, TimeSpan.FromTicks(_step), _used, values, notLogged);
    }

    // Each bucket takes in the next one; the step doubles.
    private void Merge()
    {
        for (var d = 0; d < _definitions.Count; d++)
        {
            if (_has[d] is not { } has)
            {
                continue;
            }

            var (least, most, last) = (_least[d]!, _most[d]!, _last[d]!);
            for (var i = 0; i < Capacity / 2; i++)
            {
                var (a, b) = (2 * i, (2 * i) + 1);
                if (has[a] && has[b])
                {
                    (least[i], most[i], last[i]) = (Math.Min(least[a], least[b]), Math.Max(most[a], most[b]), last[b]);
                }
                else if (has[a] || has[b])
                {
                    var from = has[a] ? a : b;
                    (least[i], most[i], last[i]) = (least[from], most[from], last[from]);
                }

                has[i] = has[a] || has[b];
            }

            Array.Clear(has, Capacity / 2, Capacity / 2);
        }

        for (var i = 0; i < Capacity / 2; i++)
        {
            _recorded[i] = _recorded[2 * i] || _recorded[(2 * i) + 1];
        }

        Array.Clear(_recorded, Capacity / 2, Capacity / 2);
        _step *= 2;
        _used = (_used + 1) / 2;
    }

    private LoggedValue Series(TimeLogValueDefinition definition, List<DeviceElementTree> trees, bool[] has, int[] least, int[] most, int[] last)
    {
        var raw = new double?[_used * 2];
        double? carried = null;
        int? lowest = null, highest = null;
        for (var i = 0; i < _used; i++)
        {
            if (has[i])
            {
                raw[2 * i] = least[i];
                raw[(2 * i) + 1] = most[i];
                carried = last[i];
                lowest = lowest is { } low ? Math.Min(low, least[i]) : least[i];
                highest = highest is { } high ? Math.Max(high, most[i]) : most[i];
            }
            else if (_recorded[i])
            {
                raw[2 * i] = raw[(2 * i) + 1] = carried;
            }
        }

        // The element the value names is found in the tree of the device that has it; the value's process data with
        // that DDI gives its name and value presentation. Without process data, a property with the DDI (isoxml-go,
        // following IO-Tool).
        DeviceElementTree? tree = null;
        DeviceElementNode? element = null;
        if (definition.Pgn is null && definition.Ddi is not null && definition.DeviceElementId is { } id)
        {
            foreach (var candidate in trees)
            {
                if (candidate.FindElement(id) is { } found)
                {
                    (tree, element) = (candidate, found);
                    break;
                }
            }
        }

        var data = definition.Ddi is { } ddi ? element?.FindProcessData(ddi) : null;
        var presentation = data?.ValuePresentation ?? (data is null && definition.Ddi is { } propertyDdi ? element?.FindProperty(propertyDdi)?.ValuePresentation : null);
        return new LoggedValue(definition, tree?.Device, element, data, presentation, raw, lowest!.Value, highest!.Value);
    }
}
