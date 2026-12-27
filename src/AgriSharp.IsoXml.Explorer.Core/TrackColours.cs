using AgriSharp.IsoXml.DataDictionary;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What the colours of the tracks show, and their legend.</summary>
/// <param name="Title">The value, named as the page's picker names it.</param>
/// <param name="Unit">The unit of the labels, or <see langword="null"/> for raw values.</param>
/// <param name="Keys">The legend, in order; <see cref="GridKey.Key"/> is <c>none</c> where the value is not recorded.</param>
/// <param name="Raw">Whether the values are raw ones, as nothing says how to scale them; scaled ones may lack a unit too.</param>
/// <param name="Strip">The same as one row of colours, without <c>none</c>, if its numbers are short enough.</param>
public sealed record TrackLegend(string Title, string? Unit, IReadOnlyList<GridKey> Keys, bool Raw, ScaleStrip? Strip);

/// <summary>
/// The tracks of a task's TimeLogs coloured by one value: one scale for all of them, so that a colour means the same on
/// each.
/// </summary>
/// <remarks>
/// Five steps as a grid's (<see cref="GridMap"/>), but a fiftieth of the positions at each end does not stretch the
/// ranges [assumption, chosen on real recordings]: a recorded yield has single spikes many times the usual one.
/// </remarks>
public sealed class TrackColours
{
    /// <summary>The code of a position where the value is 0; 1 (least) to 5 (most) are the steps.</summary>
    public const byte Zero = StepScale.Steps + 1;

    /// <summary>The code of a position where the value was not recorded yet, or never is.</summary>
    public const byte None = 0;

    private const double Aside = 0.02;

    private readonly StepScale? _steps;
    private readonly bool _hasZero;
    private readonly bool _hasNone;

    /// <summary>Colours tracks by a value of the chosen TimeLog.</summary>
    /// <param name="value">The value.</param>
    /// <param name="track">The chosen TimeLog's track, or <see langword="null"/> while the map does not draw it.</param>
    /// <param name="others">The tracks of the task's other TimeLogs, coloured by the same value where they log it.</param>
    public TrackColours(LoggedValue value, TimeLogTrack? track, IReadOnlyList<OtherTrack> others)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(others);
        (Value, Track, Others) = (value, track, others);
        TimeLogTrack?[] tracks = [track, .. others.Select(o => o.Track)];
        var values = tracks.Select(t => t is null ? null : ValuesOf(t)).ToList();
        _steps = StepScale.Of(values.OfType<int[]>().SelectMany(v => v).Where(v => v != TrackThinner.NoValue).Select(v => (long)v), Aside);
        var codes = tracks.Select((t, i) => t is null ? null : CodesOf(t, values[i])).ToList();
        (Codes, OtherCodes) = (codes[0], [.. codes.Skip(1).Select(c => c!)]);
        _hasZero = tracks.Zip(codes).Any(t => Drawn(t.First, t.Second, Zero));
        _hasNone = tracks.Zip(codes).Any(t => Drawn(t.First, t.Second, None));
    }

    /// <summary>The value.</summary>
    public LoggedValue Value { get; }

    /// <summary>The chosen TimeLog's track.</summary>
    public TimeLogTrack? Track { get; }

    /// <summary>The tracks of the task's other TimeLogs.</summary>
    public IReadOnlyList<OtherTrack> Others { get; }

    /// <summary>One code for each position of <see cref="Track"/>: the colour of the way to it from the one before.</summary>
    public byte[]? Codes { get; }

    /// <summary>The same for each of <see cref="Others"/>.</summary>
    public IReadOnlyList<byte[]> OtherCodes { get; }

    /// <summary>The legend, with the data dictionary the user loaded, if any.</summary>
    public TrackLegend Legend(IDdiDictionary? names)
    {
        var scale = Value.Scale(names);
        var keys = new List<GridKey>();
        if (_hasZero)
        {
            keys.Add(new GridKey("zero", scale.Number(0)));
        }

        keys.AddRange((_steps?.Labels() ?? []).Select(s => new GridKey($"ramp-{s.Step}", s.Label(scale.Number))));
        if (_hasNone)
        {
            keys.Add(new GridKey("none", "Not recorded"));
        }

        return new TrackLegend(Title(names), scale.Unit, keys, scale.Source == ValueSource.Raw, ScaleStrip.Of(_steps, _hasZero, scale));
    }

    /// <summary>What the value is at a position of the chosen track, e.g. "Yield: 7.90 t/ha", or <see langword="null"/> without one.</summary>
    public string? Describe(int position, IDdiDictionary? names)
    {
        if (Track is null || position < 0 || position >= Track.Points)
        {
            return null;
        }

        var value = ValuesOf(Track)?[position] ?? TrackThinner.NoValue;
        return $"{Title(names)}: {(value == TrackThinner.NoValue ? "not recorded" : Value.Scale(names).Text(value))}";
    }

    private string Title(IDdiDictionary? names) =>
        Track is { Series: var series } && series.Logged.ToList().IndexOf(Value) is >= 0 and var index
            ? series.Names(names)[index]
            : Value.Title(names);

    private int[]? ValuesOf(TimeLogTrack track) =>
        track.Series.Find(Value) is { } same ? track.Values[same.Definition.Index] : null;

    // Whether a line of a colour is drawn: none leads to the first position of a part.
    private static bool Drawn(TimeLogTrack? track, byte[]? codes, byte code)
    {
        if (track is null || codes is null)
        {
            return false;
        }

        var starts = track.Parts.ToHashSet();
        return Enumerable.Range(0, codes.Length).Any(i => codes[i] == code && !starts.Contains(i));
    }

    private byte[] CodesOf(TimeLogTrack track, int[]? values)
    {
        var codes = new byte[track.Points];
        for (var i = 0; values is not null && i < codes.Length; i++)
        {
            codes[i] = values[i] switch
            {
                TrackThinner.NoValue => None,
                0 => Zero,
                var value => (byte)_steps!.StepOf(value),
            };
        }

        return codes;
    }
}
