using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A TimeLog that can be shown: its track on the map, its values below it.</summary>
/// <param name="Task">The task the TimeLog belongs to.</param>
/// <param name="TimeLog">The TimeLog.</param>
public sealed record TrackChoice(IsoTask Task, IsoTimeLog TimeLog)
{
    /// <summary>How the page names it: the task as it is named now, and the TimeLog's file if the task has several.</summary>
    public string Title => Task.TimeLogs.Count == 1 ? ModelTree.Name(Task) : $"{ModelTree.Name(Task)}, {TimeLog.FileName}";

    /// <summary>The TimeLogs of a set, in the order of the tasks.</summary>
    public static IReadOnlyList<TrackChoice> Of(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var choices = new List<TrackChoice>();
        foreach (var task in set.TaskData.Tasks)
        {
            foreach (var timeLog in task.TimeLogs)
            {
                choices.Add(new TrackChoice(task, timeLog));
            }
        }

        return choices;
    }

    /// <summary>
    /// How a picker names each of a task's TimeLogs: when it starts, as it writes the time, or its file while that is
    /// not known; with both if several start at the same time.
    /// </summary>
    /// <param name="choices">The TimeLogs of a task.</param>
    /// <param name="starts">When they start, as far as known (<see cref="OpenedTaskData.ReadStartsAsync"/>).</param>
    public static IReadOnlyList<string> Labels(IReadOnlyList<TrackChoice> choices, IReadOnlyDictionary<IsoTimeLog, DateTime> starts)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(starts);
        var times = choices.Select(c => starts.TryGetValue(c.TimeLog, out var start) ? start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : null).ToList();
        var several = times.OfType<string>().GroupBy(t => t, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        return [.. choices.Select((c, i) => times[i] is not { } time ? c.TimeLog.FileName
            : several.Contains(time) ? $"{time} ({c.TimeLog.FileName})" : time)];
    }
}

/// <summary>The track of a TimeLog as the map draws it: its positions thinned (see <see cref="TrackThinner"/>).</summary>
/// <param name="Coordinates">
/// The kept positions as little-endian 64-bit floating-point numbers, longitude and latitude in turn: the map's script
/// reads them as they are.
/// </param>
/// <param name="Parts">The index of each part's first position; the track breaks between parts.</param>
/// <param name="Times">
/// When each kept position was recorded, as little-endian 64-bit floating-point milliseconds since 1970, the time as the
/// TimeLog writes it read as UTC, as the charts take it: the map's script reads them as they are.
/// </param>
/// <param name="Records">How many records were read.</param>
/// <param name="Positions">How many of them have a position that the track uses.</param>
/// <param name="Spacing">
/// The distance in metres the track was thinned to: within a part, each kept position lies at least as far from the
/// one before, except the last.
/// </param>
/// <param name="Cut">Whether positions were left out at the end, as the track breaks too often to be thinned further.</param>
/// <param name="Bounds">Where the track lies, or <see langword="null"/> if it has no line to draw.</param>
/// <param name="Problems">What reading the TimeLog reported.</param>
/// <param name="Series">The values the TimeLog logged over time, read in the same pass.</param>
/// <param name="Values">
/// Each value of the TimeLog's header at each kept position, raw, as last recorded there
/// (<see cref="TrackThinner.NoValue"/> before it first was); <see langword="null"/> for a value never recorded.
/// </param>
public sealed record TimeLogTrack(
    byte[] Coordinates,
    int[] Parts,
    byte[] Times,
    long Records,
    long Positions,
    double Spacing,
    bool Cut,
    MapBounds? Bounds,
    IReadOnlyList<Diagnostic> Problems,
    TimeLogSeries Series,
    IReadOnlyList<int[]?> Values)
{
    /// <summary>How many positions the map draws.</summary>
    public int Points => Coordinates.Length / 16;

    /// <summary>Why the map draws nothing of it, e.g. "2,012 records, none with a position"; <see langword="null"/> if it draws a track.</summary>
    public string? NoTrack =>
        Points > 0 ? null
        : Positions == 0 ? $"{Counts.Of(Records, "record", "records")}, none with a position"
        : $"{Counts.Of(Records, "record", "records")}; their positions make no line to draw";

    /// <summary>
    /// How the map draws the track where it is not simply all of it, in sentences: that positions are left out, and why it
    /// breaks; <see langword="null"/> if neither.
    /// </summary>
    public string? Drawn
    {
        get
        {
            var left = Points == 0 || Points >= Positions ? null
                : string.Create(CultureInfo.InvariantCulture, $"The map shows {Points:N0} of its {Positions:N0} positions, without those less than {Spacing:0.###} m from the one before and single ones, which make no line.");
            var breaks = Parts.Length <= 1 ? null
                : string.Create(CultureInfo.InvariantCulture, $"The track breaks where a record has no usable position or two in a row lie more than {TrackThinner.DefaultBreakDistance:0} m apart.");
            return left is null ? breaks : breaks is null ? left : $"{left} {breaks}";
        }
    }

    /// <summary>
    /// Whether a position may be drawn: within the range of the coordinates, unless its status says there was no fix or
    /// an error. A status that is not logged is taken as usable, and so is one logged as not available: some terminals
    /// write it with every position, though the positions are good. 0, 0 is never a position: some terminals write it
    /// with the status of a fix before they have one.
    /// </summary>
    internal static bool Usable(double longitude, double latitude, IsoPositionStatus? status) =>
        status is not (IsoPositionStatus.NoGnssFix or IsoPositionStatus.Error)
        && !(longitude == 0 && latitude == 0)
        && double.IsFinite(longitude) && double.IsFinite(latitude)
        && longitude is >= -180 and <= 180 && latitude is >= -90 and <= 90;

    // Where the drawn positions lie: a stray position that makes no line does not count.
    private static MapBounds? BoundsOf(double[] coordinates)
    {
        if (coordinates.Length == 0)
        {
            return null;
        }

        double west = double.MaxValue, south = double.MaxValue, east = double.MinValue, north = double.MinValue;
        for (var i = 0; i < coordinates.Length; i += 2)
        {
            west = Math.Min(west, coordinates[i]);
            east = Math.Max(east, coordinates[i]);
            south = Math.Min(south, coordinates[i + 1]);
            north = Math.Max(north, coordinates[i + 1]);
        }

        return new MapBounds(west, south, east, north);
    }

    // How many positions to keep of a TimeLog with so many values: all values together take at most about 40 MB, unless
    // there are more than 200 of them [assumption: bounds chosen for a browser's memory]. Most recordings have fewer
    // positions than either bound.
    internal static int CapacityFor(int values) => Math.Clamp(10_000_000 / Math.Max(1, values), 50_000, 250_000);

    /// <summary>The time of a TimeLog's first record, as written, or <see langword="null"/> without a record.</summary>
    internal static async Task<DateTime?> ReadStartAsync(TaskDataSet set, IsoTimeLog timeLog, CancellationToken cancellationToken)
    {
        var reader = await set.OpenTimeLogAsync(timeLog, cancellationToken).ConfigureAwait(false);
        await using (((IAsyncDisposable)reader).ConfigureAwait(false))
        {
            await foreach (var record in reader.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                return record.Time;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the track of a TimeLog and its values over time. The loop pauses for the page whenever it has worked for <paramref name="workSlice"/>,
    /// as a binary file in memory never makes the reader wait, and reports how far it has come then.
    /// </summary>
    /// <param name="set">The set.</param>
    /// <param name="timeLog">A TimeLog of a task of the set.</param>
    /// <param name="progress">Called with the share of the file read, 0 to 1, when the loop pauses.</param>
    /// <param name="workSlice">How long the loop works before it pauses.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    public static async Task<TimeLogTrack> ReadAsync(
        TaskDataSet set, IsoTimeLog timeLog, Action<double>? progress, TimeSpan workSlice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(timeLog);
        long records = 0, positions = 0;
        var reader = await set.OpenTimeLogAsync(timeLog, cancellationToken).ConfigureAwait(false);
        await using (((IAsyncDisposable)reader).ConfigureAwait(false))
        {
            var definitions = reader.Header.ValueDefinitions;
            var series = new SeriesCollector(definitions);
            var thinner = new TrackThinner(CapacityFor(definitions.Count), values: definitions.Count);
            // A record holds only the values that changed or were due: the others stay as last recorded.
            var current = new int[definitions.Count];
            Array.Fill(current, TrackThinner.NoValue);
            var worked = Stopwatch.StartNew();
            await foreach (var record in reader.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                records++;
                var bucket = series.Record(record.Time);
                foreach (var value in record.Values)
                {
                    series.Add(bucket, value.Definition.Index, value.Value);
                    if (value.Definition.Index >= 0 && value.Definition.Index < current.Length)
                    {
                        current[value.Definition.Index] = value.Value;
                    }
                }

                if (record.Position is { } position)
                {
                    if (Usable(position.Longitude, position.Latitude, record.PositionStatus))
                    {
                        positions++;
                        thinner.Add(position.Longitude, position.Latitude, (record.Time - DateTime.UnixEpoch).TotalMilliseconds, current);
                    }
                    else
                    {
                        thinner.Break();
                    }
                }

                if (worked.Elapsed >= workSlice)
                {
                    if (reader.Length is > 0 and var length)
                    {
                        progress?.Invoke(Math.Clamp((double)record.ByteOffset / length, 0, 1));
                    }

                    // Task.Yield does not reliably let a browser render; a short delay does.
                    await Task.Delay(1, cancellationToken).ConfigureAwait(false);
                    worked.Restart();
                }
            }

            var (coordinates, parts, times, values) = thinner.Finish();
            return new TimeLogTrack(
                MemoryMarshal.AsBytes(coordinates.AsSpan()).ToArray(),
                parts,
                MemoryMarshal.AsBytes(times.AsSpan()).ToArray(),
                records,
                positions,
                thinner.Spacing,
                thinner.Cut,
                BoundsOf(coordinates),
                // After the loop, the reader's diagnostics sum up the problems in the records too.
                [.. reader.Diagnostics],
                series.Finish(set),
                values);
        }
    }
}

/// <summary>
/// A TimeLog as it was read, with the set and the choice it was read for: its track for the map, and its values.
/// </summary>
/// <param name="Set">The set or revision.</param>
/// <param name="Choice">The TimeLog.</param>
/// <param name="Track">Its track and values.</param>
public sealed record ShownTrack(OpenedTaskData Set, TrackChoice Choice, TimeLogTrack Track)
{
    /// <summary>
    /// The offset of the TimeLog's times, short, e.g. "UTC+2", as far as the task's times tell it (see
    /// <see cref="TimeLogClock"/>); <see langword="null"/> if they do not.
    /// </summary>
    public string? Offset { get; } = Track.Series.Buckets == 0
        ? null
        : TaskOverview.Short(TimeLogClock.OffsetOf(Choice.Task, Track.Series.Start, Track.Series.End - Track.Series.Step));
}

/// <summary>The track of one of the chosen task's other TimeLogs, which the map draws paler, or coloured by a value thinner, than the chosen one's.</summary>
/// <param name="Id">The TimeLog's position in <see cref="OpenedTaskData.Tracks"/>, by which the map knows it.</param>
/// <param name="Title">How the map names it, e.g. "TimeLog 2027-06-02 08:00:00".</param>
/// <param name="Track">The track.</param>
public sealed record OtherTrack(int Id, string Title, TimeLogTrack Track);

/// <summary>The track of a TimeLog as the map draws it, or why it cannot be read.</summary>
/// <param name="Track">The track, or <see langword="null"/> if it cannot be read.</param>
/// <param name="Failure">Why it cannot be read, e.g. a TimeLog file the set lacks.</param>
public sealed record TrackRead(TimeLogTrack? Track, string? Failure);

/// <summary>A track being read, or read: how far it has come, and its result.</summary>
public sealed class TrackReading
{
    internal TrackReading(IsoTimeLog timeLog) => TimeLog = timeLog;

    /// <summary>The TimeLog read.</summary>
    public IsoTimeLog TimeLog { get; }

    /// <summary>The share of the file read, 0 to 1.</summary>
    public double Progress { get; private set; }

    /// <summary>Raised when <see cref="Progress"/> changed.</summary>
    public event Action? ProgressChanged;

    /// <summary>
    /// The track, or why it cannot be read; <see langword="null"/> as its result if the read was stopped, e.g. for
    /// another track.
    /// </summary>
    public Task<TrackRead?> Completion { get; internal set; } = null!;

    /// <summary>The result, once there is one; <see langword="null"/> until then, and for a read that was stopped.</summary>
    public TrackRead? Result { get; internal set; }

    internal CancellationTokenSource Stop { get; } = new();

    internal void Report(double progress)
    {
        Progress = progress;
        ProgressChanged?.Invoke();
    }
}
