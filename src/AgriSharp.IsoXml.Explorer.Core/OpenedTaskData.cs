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
/// Renaming changes the set in place without a new instance (<see cref="Changes"/>): the partfields are read again
/// after a partfield is renamed, and the grids' and tracks' titles take the names as they are.
/// </remarks>
public sealed class OpenedTaskData
{
    private TaskDataSummary? _summary;
    private IReadOnlyList<GridChoice>? _grids;
    private readonly Dictionary<IsoGrid, Task<GridRead>> _gridMaps = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyList<TrackChoice>? _tracks;
    private readonly Dictionary<IsoTimeLog, TrackReading> _trackReads = new(ReferenceEqualityComparer.Instance);
    private TrackReading? _trackRunning;
    private readonly Dictionary<IsoTask, StartsReading> _starts = new(ReferenceEqualityComparer.Instance);
    private StartsReading? _startsRunning;
    private readonly List<NameChange> _changes = [];
    private int _downloadedAt = -1;
    private int _downloadedBefore = -1;

    // How long reading a track works before it pauses for the page: short enough that the page stays responsive,
    // long enough that the pauses (a browser waits at least a few milliseconds) cost little.
    private static readonly TimeSpan TrackWorkSlice = TimeSpan.FromMilliseconds(50);

    // Completes when the set may be read: a grid asked for while the set changes is read after the change.
    private Task _unchanging = Task.CompletedTask;

    internal OpenedTaskData(string name, LoadResult loaded, SourceListing source, Func<CancellationToken, Task<LoadResult>> reload,
        SourceSets? sets = null, SourceSet? chosen = null)
    {
        Name = name;
        Source = source;
        Set = loaded.TaskDataSet;
        LoadDiagnostics = loaded.Diagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, null);
        Reload = reload;
        Sets = sets;
        Chosen = chosen;
    }

    private OpenedTaskData(OpenedTaskData converted, ConversionReport conversion, IReadOnlyList<Diagnostic> loadDiagnostics, List<NameChange> changes)
    {
        Name = converted.Name;
        Source = converted.Source;
        Set = converted.Set;
        LoadDiagnostics = loadDiagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, null);
        Reload = converted.Reload;
        Sets = converted.Sets;
        Chosen = converted.Chosen;
        Conversion = conversion;
        _changes = changes;
    }

    /// <summary>The name of the file or folder that was opened; of one with several sets, with the set's (<see cref="SourceSets.NameOf"/>).</summary>
    public string Name { get; }

    /// <summary>All sets of the file or folder it was opened from, if that holds several.</summary>
    public SourceSets? Sets { get; }

    /// <summary>Which of <see cref="Sets"/> this is.</summary>
    public SourceSet? Chosen { get; }

    /// <summary>The files of the opened zip file or folder, as they are stored there; a conversion does not change them.</summary>
    public SourceListing Source { get; }

    /// <summary>The loaded set. A zip archive is read from memory on demand, so the set keeps its content.</summary>
    public TaskDataSet Set { get; }

    /// <summary>
    /// The diagnostics that loading reported. For a converted set, only what validation cannot repeat (those the library
    /// marks as load-only), and of that only what is not about an element the conversion removed: the rest no longer
    /// describes the set, and validating the converted set reports it again where it still applies.
    /// </summary>
    /// <remarks>What loading said about a name the user changed since is left out: it described the name as read.</remarks>
    public IReadOnlyList<Diagnostic> LoadDiagnostics { get; private set; }

    /// <summary>The names the user changed, in the order first changed; a name changed back is no longer listed.</summary>
    public IReadOnlyList<NameChange> Changes => _changes;

    /// <summary>How many times the names were changed or changes undone: what shows names must show them again when it grows.</summary>
    public int EditCount { get; private set; }

    /// <summary>
    /// Whether there are changes that no download holds yet: none was saved since the last change. Closing the tab
    /// or the set, or opening another one, would lose them.
    /// </summary>
    public bool HasChangesNotDownloaded => _changes.Count > 0 && _downloadedAt != EditCount;

    /// <summary>The diagnostics of the last validation, or <see langword="null"/> if validating the set stopped.</summary>
    public IReadOnlyList<Diagnostic>? ValidationDiagnostics { get; private set; }

    /// <summary>The diagnostics to show: those of loading, or after validation those of both (see <see cref="DiagnosticList"/>).</summary>
    public IReadOnlyList<DiagnosticEntry> Diagnostics { get; private set; } = [];

    /// <summary>
    /// A sentence on how many problems some of <see cref="Diagnostics"/> are, e.g. those about one element. If the set
    /// could not be validated, it says that only reading the files found them.
    /// </summary>
    public string Describe(IEnumerable<DiagnosticEntry> entries) =>
        (ValidationDiagnostics is null ? "When read: " : null) + DiagnosticList.Describe(entries);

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

    /// <summary>The TimeLogs of the set, in the order of the tasks.</summary>
    public IReadOnlyList<TrackChoice> Tracks => _tracks ??= TrackChoice.Of(Set);

    /// <summary>
    /// When each TimeLog of a task starts, as it writes the time of its first record; one that cannot be read or has no
    /// record is left out. One task's are read at a time: asking for another's, or a change of the set, stops a read
    /// that has not finished, whose result is then <see langword="null"/>; it is read again when it is asked for again.
    /// </summary>
    public Task<IReadOnlyDictionary<IsoTimeLog, DateTime>?> ReadStartsAsync(IsoTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (_starts.TryGetValue(task, out var known))
        {
            return known.Completion;
        }

        StopRunningStarts();
        var reading = new StartsReading(task);
        _starts[task] = reading;
        _startsRunning = reading;
        reading.Completion = ReadAsync(Set, [.. task.TimeLogs], _unchanging, reading.Stop.Token);
        return reading.Completion;

        static async Task<IReadOnlyDictionary<IsoTimeLog, DateTime>?> ReadAsync(
            TaskDataSet set, List<IsoTimeLog> timeLogs, Task unchanging, CancellationToken cancellationToken)
        {
            var starts = new Dictionary<IsoTimeLog, DateTime>(ReferenceEqualityComparer.Instance);
            try
            {
#pragma warning disable VSTHRD003 // See ReadGridAsync.
                await unchanging.WaitAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore VSTHRD003
                foreach (var timeLog in timeLogs)
                {
                    try
                    {
                        if (await TimeLogTrack.ReadStartAsync(set, timeLog, cancellationToken).ConfigureAwait(false) is { } start)
                        {
                            starts[timeLog] = start;
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Said once the TimeLog is chosen.
                    }

                    // Lets the browser render, as Task.Yield does not reliably.
                    await Task.Delay(1, cancellationToken).ConfigureAwait(false);
                }

                return starts;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
        }
    }

    /// <summary>Stops reading when TimeLogs start, if that has not finished, e.g. as their task is not chosen any more.</summary>
    public void StopStarts() => StopRunningStarts();

    private StartsReading? StopRunningStarts()
    {
        var running = _startsRunning;
        _startsRunning = null;
        if (running is null || running.Completion.IsCompleted)
        {
            return null;
        }

        running.Stop.Cancel();
        _starts.Remove(running.Task);
        return running;
    }

    // The read of when a task's TimeLogs start, with the way to stop it.
    private sealed class StartsReading(IsoTask task)
    {
        public IsoTask Task { get; } = task;

        public CancellationTokenSource Stop { get; } = new();

        public Task<IReadOnlyDictionary<IsoTimeLog, DateTime>?> Completion { get; set; } = null!;
    }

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
                return reading.Result = new TrackRead(await TimeLogTrack.ReadAsync(set, reading.TimeLog, reading.Report, TrackWorkSlice, reading.Stop.Token).ConfigureAwait(false), null);
            }
            catch (OperationCanceledException) when (reading.Stop.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return reading.Result = new TrackRead(null, ErrorText.For(ex));
            }
        }
    }

    /// <summary>What reading a TimeLog gave, or <see langword="null"/> while it is not read.</summary>
    public TrackRead? ResultOf(IsoTimeLog timeLog) => _trackReads.GetValueOrDefault(timeLog)?.Result;

    /// <summary>
    /// Stops the track being read, if any, e.g. when no track is chosen any more or another set is shown; it is read
    /// anew when asked for again.
    /// </summary>
    public void StopTrack() => StopRunningTrack();

    /// <summary>
    /// Stops the track being read, if any, unless it is one of the task's: a long read nobody waits for would slow down
    /// the page.
    /// </summary>
    public void StopTrackOutside(IsoTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (_trackRunning is { } running && !task.TimeLogs.Any(t => ReferenceEquals(t, running.TimeLog)))
        {
            StopRunningTrack();
        }
    }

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
    /// Prepares the set for a change in place, e.g. a conversion: waits for the grids being read, stops the track and the
    /// starts of TimeLogs being read, and holds back what is asked for from now on until the returned action is called,
    /// when the change is done.
    /// </summary>
    internal async Task<Action> HoldForChangeAsync()
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _unchanging = changed.Task;
        // A read never fails: it has its failure as its result. Those asked for from now on wait for the change.
        await Task.WhenAll(_gridMaps.Values.Where(r => !r.IsCompleted).ToList()).ConfigureAwait(false);
        if (StopRunningStarts() is { } starts)
        {
#pragma warning disable VSTHRD003 // As the track below.
            await starts.Completion.ConfigureAwait(false);
#pragma warning restore VSTHRD003
        }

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

    /// <summary>Takes the result of a validation, or <see langword="null"/> if it stopped: an earlier result may no longer apply.</summary>
    internal void SetValidation(IReadOnlyList<Diagnostic>? diagnostics)
    {
        ValidationDiagnostics = diagnostics;
        Diagnostics = DiagnosticList.Create(LoadDiagnostics, diagnostics);
    }

    /// <summary>The revision of this set after it was converted in place; the changed names stay changed.</summary>
    internal OpenedTaskData Converted(ConversionReport conversion) =>
        new(
            this,
            conversion,
            [.. LoadDiagnostics.Where(d => d.Descriptor.IsLoadOnly && (d.Element is null || Set.Contains(d.Element)))],
            [.. _changes.Where(c => Set.Contains(c.Field.Element))]);

    /// <summary>
    /// Changes a name in place and lists the change. Returns whether anything changed. The diagnostics are those of
    /// before until the set is validated again.
    /// </summary>
    internal bool Rename(NameField field, string? value)
    {
        var before = field.Value;
        if (before == value)
        {
            return false;
        }

        var index = _changes.FindIndex(c => c.Field.IsSameAs(field));
        var original = index >= 0
            ? _changes[index]
            : new NameChange(field, before, before, field.Required && Diagnostics.Any(d => d.Diagnostic.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute && field.IsAbout(d.Diagnostic)));
        field.Set(value);
        if (index >= 0)
        {
            _changes.RemoveAt(index);
        }

        // A missing name set to empty is still a change: the file then states an empty name.
        if (original.Before != value || original.WasMissing)
        {
            _changes.Insert(index >= 0 ? index : _changes.Count, original with { After = value });
        }

        // What loading reported about the name, e.g. that it was too long, described the name as read.
        if (LoadDiagnostics.Any(field.IsAbout))
        {
            LoadDiagnostics = [.. LoadDiagnostics.Where(d => !field.IsAbout(d))];
            Diagnostics = DiagnosticList.Create(LoadDiagnostics, ValidationDiagnostics);
        }

        EditCount++;
        return true;
    }

    /// <summary>Puts a changed name back as it was; returns whether it was listed and could be put back.</summary>
    internal bool Undo(NameChange change)
    {
        var listed = _changes.Find(c => c.Field.IsSameAs(change.Field));
        return listed is { CanUndo: true } && Rename(listed.Field, listed.Before);
    }

    /// <summary>
    /// Records that the set as it is now was saved for a download, or that the browser did not take that download: an
    /// earlier one it took still holds the changes it held.
    /// </summary>
    internal void SetDownloaded(bool downloaded)
    {
        if (downloaded)
        {
            _downloadedBefore = _downloadedAt;
            _downloadedAt = EditCount;
        }
        else
        {
            _downloadedAt = _downloadedBefore;
        }
    }
}
