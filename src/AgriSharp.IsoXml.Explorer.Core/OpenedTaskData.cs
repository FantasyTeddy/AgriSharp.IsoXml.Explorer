using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// A task data set the user opened, with what loading it reported; or a revision of it, made by converting the set to
/// another version.
/// </summary>
/// <remarks>
/// A conversion changes the set in place, so it is shown as a new instance: everything the page derived from the
/// previous one is derived again. The source it was read from is kept, so that the original can be read again. What
/// the page derives from a revision is held here, once: <see cref="Summary"/>, <see cref="Fields"/>, <see cref="Grids"/>,
/// the grids' cells (<see cref="ReadGridAsync"/>), <see cref="Tracks"/> and the TimeLogs' tracks (<see cref="ReadTrack"/>).
/// </remarks>
public sealed class OpenedTaskData
{
    private TaskDataSummary? _summary;
    private IReadOnlyList<GridChoice>? _grids;
    private readonly Dictionary<IsoGrid, Task<GridRead>> _gridMaps = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyList<TrackChoice>? _tracks;
    private readonly Dictionary<IsoTimeLog, TrackReading> _trackReads = new(ReferenceEqualityComparer.Instance);
    private TrackReading? _trackRunning;

    // How long reading a track works before it pauses for the page: short enough that the page stays responsive,
    // long enough that the pauses (a browser waits at least a few milliseconds) cost little.
    private static readonly TimeSpan TrackWorkSlice = TimeSpan.FromMilliseconds(50);

    // Completes when the set may be read: a grid asked for while the set changes is read after the change.
    private Task _unchanging = Task.CompletedTask;

    internal OpenedTaskData(string name, LoadResult loaded, SourceListing source, Func<CancellationToken, Task<LoadResult>> reload)
    {
        Name = name;
        Source = source;
        Set = loaded.TaskDataSet;
        LoadDiagnostics = loaded.Diagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, null);
        Reload = reload;
    }

    private OpenedTaskData(OpenedTaskData converted, ConversionReport conversion, IReadOnlyList<Diagnostic> loadDiagnostics)
    {
        Name = converted.Name;
        Source = converted.Source;
        Set = converted.Set;
        LoadDiagnostics = loadDiagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, null);
        Reload = converted.Reload;
        Conversion = conversion;
    }

    /// <summary>The name of the file or folder that was opened.</summary>
    public string Name { get; }

    /// <summary>The files of the opened zip file or folder, as they are stored there; a conversion does not change them.</summary>
    public SourceListing Source { get; }

    /// <summary>The loaded set. A zip archive is read from memory on demand, so the set keeps its content.</summary>
    public TaskDataSet Set { get; }

    /// <summary>
    /// The diagnostics that loading reported. For a converted set, only what validation cannot repeat (those the library
    /// marks as load-only), and of that only what is not about an element the conversion removed: the rest no longer
    /// describes the set, and validating the converted set reports it again where it still applies.
    /// </summary>
    public IReadOnlyList<Diagnostic> LoadDiagnostics { get; }

    /// <summary>The diagnostics of the last validation, or <see langword="null"/> if the set was not validated.</summary>
    public IReadOnlyList<Diagnostic>? ValidationDiagnostics { get; private set; }

    /// <summary>When the set was last validated.</summary>
    public DateTimeOffset? ValidatedAt { get; private set; }

    /// <summary>The diagnostics to show: those of loading, or after validation those of both (see <see cref="DiagnosticList"/>).</summary>
    public IReadOnlyList<DiagnosticEntry> Diagnostics { get; private set; } = [];

    /// <summary>The conversion that made this revision, or <see langword="null"/> for the set as it was opened.</summary>
    public ConversionReport? Conversion { get; }

    /// <summary>The set's version, origin, elements and files.</summary>
    public TaskDataSummary Summary => _summary ??= TaskDataSummary.Create(Set, Source, Conversion is not null, LoadDiagnostics);

    /// <summary>
    /// The partfields as the map shows them. <see cref="TaskDataSession"/> reads them when it opens or converts the set,
    /// as part of that; until then, and for a set opened without the session, the map is empty.
    /// </summary>
    public FieldMap Fields { get; private set; } = FieldMap.Empty;

    /// <summary>The grids of the set, one for each task that has one.</summary>
    public IReadOnlyList<GridChoice> Grids => _grids ??= GridChoice.Of(Set);

    /// <summary>
    /// The cells of a grid as the map draws them, read the first time they are asked for; or why they cannot be read,
    /// e.g. a grid file the set lacks. While they are read, the set must not change.
    /// </summary>
    public Task<GridRead> ReadGridAsync(IsoGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (!_gridMaps.TryGetValue(grid, out var read))
        {
            read = ReadAsync(Set, grid, _unchanging);
            _gridMaps[grid] = read;
        }

        return read;

        static async Task<GridRead> ReadAsync(TaskDataSet set, IsoGrid grid, Task unchanging)
        {
            // The gate of HoldForChangeAsync: completed by the session, with continuations that run on their own.
#pragma warning disable VSTHRD003
            await unchanging.ConfigureAwait(false);
#pragma warning restore VSTHRD003
            try
            {
                return new GridRead(await GridMap.ReadAsync(set, grid).ConfigureAwait(false), null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new GridRead(null, ErrorText.For(ex));
            }
        }
    }

    /// <summary>The TimeLogs of the set whose tracks the map can show, in the order of the tasks.</summary>
    public IReadOnlyList<TrackChoice> Tracks => _tracks ??= TrackChoice.Of(Set);

    /// <summary>
    /// The track of a TimeLog as the map draws it, read the first time it is asked for. A large TimeLog takes a minute
    /// or more, so one track is read at a time: asking for another stops a read that has not finished, and that track is
    /// read again when it is asked for again. While a track is read, the set must not change.
    /// </summary>
    public TrackReading ReadTrack(IsoTimeLog timeLog)
    {
        ArgumentNullException.ThrowIfNull(timeLog);
        if (_trackReads.TryGetValue(timeLog, out var reading))
        {
            return reading;
        }

        StopRunningTrack();
        reading = new TrackReading(timeLog);
        _trackReads[timeLog] = reading;
        _trackRunning = reading;
        reading.Completion = ReadAsync(Set, reading, _unchanging);
        return reading;

        static async Task<TrackRead?> ReadAsync(TaskDataSet set, TrackReading reading, Task unchanging)
        {
            // The page subscribes to the progress once this returns.
            await Task.Yield();
            try
            {
                // A read stopped while it waits for a change ends at once: the change waits for it.
#pragma warning disable VSTHRD003 // See ReadGridAsync.
                await unchanging.WaitAsync(reading.Stop.Token).ConfigureAwait(false);
#pragma warning restore VSTHRD003
                return new TrackRead(await TimeLogTrack.ReadAsync(set, reading.TimeLog, reading.Report, TrackWorkSlice, reading.Stop.Token).ConfigureAwait(false), null);
            }
            catch (OperationCanceledException) when (reading.Stop.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new TrackRead(null, ErrorText.For(ex));
            }
        }
    }

    /// <summary>
    /// Stops the track being read, if any, e.g. when no track is chosen any more or another set is shown; it is read
    /// anew when asked for again.
    /// </summary>
    public void StopTrack() => StopRunningTrack();

    private TrackReading? StopRunningTrack()
    {
        var running = _trackRunning;
        _trackRunning = null;
        if (running is null || running.Completion.IsCompleted)
        {
            return null;
        }

        running.Stop.Cancel();
        _trackReads.Remove(running.TimeLog);
        return running;
    }

    /// <summary>Reads the opened file or folder again, as it was before any conversion.</summary>
    internal Func<CancellationToken, Task<LoadResult>> Reload { get; }

    /// <summary>
    /// Prepares the set for a change in place, e.g. a conversion: waits for the grids being read, stops the track being
    /// read, and holds back grids and tracks asked for from now on until the returned action is called, when the change
    /// is done.
    /// </summary>
    internal async Task<Action> HoldForChangeAsync()
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _unchanging = changed.Task;
        // A read never fails: it has its failure as its result. Those asked for from now on wait for the change.
        await Task.WhenAll(_gridMaps.Values.Where(r => !r.IsCompleted).ToList()).ConfigureAwait(false);
        if (StopRunningTrack() is { } stopped)
        {
            // Started here; it ends soon after it is stopped.
#pragma warning disable VSTHRD003
            await stopped.Completion.ConfigureAwait(false);
#pragma warning restore VSTHRD003
        }

        return () =>
        {
            _unchanging = Task.CompletedTask;
            changed.TrySetResult();
        };
    }

    /// <summary>Reads the partfields for the map; while it runs, the set must not change.</summary>
    internal async Task ReadFieldsAsync() => Fields = await FieldMap.ReadAsync(Set).ConfigureAwait(false);

    internal void SetValidation(IReadOnlyList<Diagnostic> diagnostics, DateTimeOffset at)
    {
        ValidationDiagnostics = diagnostics;
        ValidatedAt = at;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, diagnostics);
    }

    /// <summary>The revision of this set after it was converted in place.</summary>
    internal OpenedTaskData Converted(ConversionReport conversion) =>
        new(this, conversion, [.. LoadDiagnostics.Where(d => d.Descriptor.IsLoadOnly && (d.Element is null || InSet(d.Element)))]);

    // Whether an element is still part of the set: the conversion detaches what it removes.
    private bool InSet(IsoElement element)
    {
        var top = element;
        while (top.Parent is { } parent)
        {
            top = parent;
        }

        return ReferenceEquals(top, Set.TaskData) || ReferenceEquals(top, Set.LinkList);
    }
}
