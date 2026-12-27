using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>One value of a TimeLog over time, as its chart shows it.</summary>
/// <param name="Title">What the value is: the name of its process data, or its DDI.</param>
/// <param name="Device">The device whose part logs it; <see langword="null"/> if the device as a whole does, or it is not found.</param>
/// <param name="Origin">What logs it: the device element, or the device as a whole, as far as known.</param>
/// <param name="Ddi">Its DDI, or <see langword="null"/> for a value of a PGN or one whose DDI cannot be read.</param>
/// <param name="Note">How it is scaled, if not by the device.</param>
/// <param name="Shown">How the device shows it, for what is told about the DDI; <see langword="null"/> if the device is not found.</param>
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
/// <param name="Least">The least value, without its unit.</param>
/// <param name="Most">The most value, without its unit.</param>
/// <param name="Constant">Whether it was the same each time it was logged: nothing to chart.</param>
public sealed record ValueSeries(
    string Title, string? Device, string Origin, DdiLabel? Ddi, string? Note, string? Shown, string? Unit, int Decimals, double?[] Values,
    string Range, string Least, string Most, bool Constant);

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
        var scale = Scale(names);
        var values = new double?[Raw.Length];
        for (var i = 0; i < Raw.Length; i++)
        {
            values[i] = Raw[i] is { } raw ? scale.Value((long)raw) : null;
        }

        var range = Lowest == Highest
            ? $"always {scale.Text(Lowest)}"
            : $"from {scale.Text(Lowest)} to {scale.Text(Highest)}";
        var note = scale.Source switch
        {
            ValueSource.Device => null,
            ValueSource.Dictionary => "scaled by the data dictionary",
            _ => "raw values",
        };
        // A value read from a PGN is described by it, whatever DDI the header also states: the library reads both.
        var label = Definition.Pgn is null && Definition.Ddi is { } ddi ? ValueText.Label(ddi, names, Device) : null;
        var device = Element is null || Device is null ? null : ModelTree.Name(Device);
        var origin = label is null || Element is not null
            ? ElementName ?? "no element"
            : $"{ElementName ?? "no element"} (not found in the devices)";
        return new ValueSeries(
            Title(names), string.Equals(device, origin, StringComparison.OrdinalIgnoreCase) ? null : device, origin, label, note, Device is null ? null : ValueText.ShownBy(scale.Source, scale.Unit, Device),
            scale.Unit, scale.Decimals, values, range, scale.Number(Lowest), scale.Number(Highest), Lowest == Highest);
    }

    /// <summary>How the value is scaled and in which unit it is shown (see <see cref="Show"/>).</summary>
    public ValueScale Scale(IDdiDictionary? names) =>
        Definition.Pgn is null && Definition.Ddi is { } ddi ? ValueScale.Of(Presentation, ddi, names, Device) : ValueScale.Raw;

    /// <summary>What the value is: the name of its process data, or its DDI.</summary>
    public string Title(IDdiDictionary? names) =>
        Definition.Pgn is { } number
            ? string.Create(CultureInfo.InvariantCulture, $"PGN {number}, bits {Definition.PgnStartBit} to {Definition.PgnStopBit}")
            // The header may state a DDI in a way that cannot be read.
            : Definition.Ddi is not { } ddi ? "A value whose DDI cannot be read"
            : string.IsNullOrWhiteSpace(Data?.ProcessData.Designator) ? ValueText.Ddi(ddi, names, Device)
            : Data.ProcessData.Designator;

    /// <summary>
    /// The device element that logs it: by its name, else its ID; the one that stands for the device is named as the device.
    /// </summary>
    public string? ElementName =>
        Device is not null && Element?.Element.Type == IsoDeviceElementType.Device ? ModelTree.Name(Device)
        : string.IsNullOrWhiteSpace(Element?.Element.Designator) ? Definition.DeviceElementId?.ToString()
        : Element.Element.Designator;

    /// <summary>Whether another TimeLog's value is this one: the same DDI, or part of a PGN, of the same device element.</summary>
    internal bool IsSameAs(LoggedValue other) =>
        Definition.DeviceElementId == other.Definition.DeviceElementId
        && Definition.Ddi == other.Definition.Ddi
        && Definition.Pgn == other.Definition.Pgn
        && Definition.PgnStartBit == other.Definition.PgnStartBit
        && Definition.PgnStopBit == other.Definition.PgnStopBit;

    /// <summary>
    /// Whether another TimeLog's value is this one of another machine, e.g. of a second combine: the same DDI of the
    /// same kind of element with the same number. A DDI states what its raw values are, so that they compare, except
    /// one that manufacturers define.
    /// </summary>
    internal bool IsLike(LoggedValue other) =>
        Definition.Pgn is null && other.Definition.Pgn is null
        && Definition.Ddi is { IsProprietary: false } ddi && ddi == other.Definition.Ddi
        && Element is { Element: var mine } && other.Element is { Element: var theirs }
        && !ReferenceEquals(Device, other.Device)
        && mine.Type == theirs.Type && mine.Number == theirs.Number;
}

/// <summary>The values of a TimeLog over time, reduced to the least and the most value per time bucket.</summary>
/// <param name="Start">The time of the first record, as the TimeLog writes it (it states no time zone).</param>
/// <param name="Step">How long each time bucket is.</param>
/// <param name="Buckets">How many time buckets there are, from <paramref name="Start"/>.</param>
/// <param name="Logged">The values logged at least once, in the order of their charts (see <see cref="ChartOrder"/>).</param>
/// <param name="NotLogged">How many values the header lists that no record holds.</param>
public sealed record TimeLogSeries(DateTime Start, TimeSpan Step, int Buckets, IReadOnlyList<LoggedValue> Logged, int NotLogged)
{
    /// <summary>The end of the last time bucket: the time axis reaches to it.</summary>
    public DateTime End => Start + (Step * Buckets);

    /// <summary>The values as their charts show them, with the data dictionary the user loaded, if any.</summary>
    public IReadOnlyList<ValueSeries> Show(IDdiDictionary? names) => [.. Logged.Select(v => v.Show(names))];

    /// <summary>
    /// How a picker names the values: by their titles, with the device element where several have the same, and numbered
    /// where that does not tell them apart either.
    /// </summary>
    public IReadOnlyList<string> Names(IDdiDictionary? names)
    {
        var titles = Logged.Select(v => v.Title(names)).ToList();
        var several = Repeated(titles);
        var full = titles.Select((t, i) => several.Contains(t) && Logged[i].ElementName is { } element ? $"{t}, {element}" : t).ToList();
        var still = Repeated(full);
        return [.. full.Select((t, i) => still.Contains(t) ? string.Create(CultureInfo.InvariantCulture, $"{t} ({full.Take(i + 1).Count(f => f == t)})") : t)];

        static HashSet<string> Repeated(IEnumerable<string> texts) =>
            texts.GroupBy(t => t, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>This TimeLog's value that is the given one, also one of another TimeLog; <see langword="null"/> if it logs none.</summary>
    public LoggedValue? Find(LoggedValue value) =>
        Logged.FirstOrDefault(v => ReferenceEquals(v, value)) ?? Logged.FirstOrDefault(value.IsSameAs) ?? Logged.FirstOrDefault(value.IsLike);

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

        var values = new List<LoggedValue>();
        var notLogged = 0;
        for (var d = 0; d < _definitions.Count; d++)
        {
            if (_has[d] is { } has)
            {
                values.Add(Series(_definitions[d], set.TaskData, has, _least[d]!, _most[d]!, _last[d]!));
            }
            else
            {
                notLogged++;
            }
        }

        return new TimeLogSeries(start, TimeSpan.FromTicks(_step), _used, ChartOrder.Sort(values), notLogged);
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

    private LoggedValue Series(TimeLogValueDefinition definition, IsoTaskData taskData, bool[] has, int[] least, int[] most, int[] last)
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

        // The element the value names, and its process data with the value's DDI (else a property with it), which give
        // its name and value presentation. None for a value of a PGN.
        var source = taskData.FindLoggedSource(definition);
        return new LoggedValue(definition, source?.Tree.Device, source?.Element, source?.ProcessData, source?.ValuePresentation, raw, lowest!.Value, highest!.Value);
    }
}
