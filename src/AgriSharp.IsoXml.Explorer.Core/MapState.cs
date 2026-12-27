using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What the map must be told so that it shows what <see cref="MapState"/> holds.</summary>
/// <param name="Set">The set or revision the changes are for.</param>
/// <param name="Fields">
/// Whether the map needs the partfields of the set: a new map, another set or revision, or the partfields read again
/// after a rename.
/// </param>
/// <param name="Partfields">The partfields to send.</param>
/// <param name="Mark">Whether the chosen partfield changed.</param>
/// <param name="Address">The chosen partfield's address, or <see langword="null"/> for none.</param>
/// <param name="BringIntoView">
/// Whether to bring the chosen partfield into view: one chosen elsewhere on the page, not one clicked on the map.
/// </param>
/// <param name="Grid">Whether the grid the map shows changed.</param>
/// <param name="GridMap">The grid to show, or <see langword="null"/> for none.</param>
/// <param name="Reveal">Whether to bring the grid into view: it was just chosen.</param>
/// <param name="Track">Whether the track the map shows changed.</param>
/// <param name="TimeLogTrack">The track to show, or <see langword="null"/> for none, e.g. while tracks are switched off.</param>
/// <param name="RevealTrack">Whether to bring the track into view: it was just chosen.</param>
/// <param name="KeepView">
/// Whether the map keeps its view when it is told the partfields: they were read again for the set it shows, e.g.
/// after a partfield was renamed.
/// </param>
/// <param name="Scope">Whether the partfields related to the scope changed.</param>
/// <param name="Related">
/// The addresses of the partfields related to the scope, or <see langword="null"/> without a scope.
/// </param>
/// <param name="FitScope">Whether to show all of them: the scope is another element, or the partfields were shown in full.</param>
/// <param name="ScopeShown">The scope the related partfields are of.</param>
/// <param name="OtherTracks">
/// The tracks of the task's other TimeLogs to show; empty for none, e.g. while tracks are switched off.
/// </param>
/// <param name="AddedTracks">Those of them that the map does not show yet.</param>
/// <param name="Others">Whether they are other ones than the map shows.</param>
/// <param name="RevealOthers">Whether to bring them into view with the chosen one's: their task was just chosen.</param>
/// <param name="Colour">Whether the tracks' colours changed; told once the map shows the tracks they are for.</param>
/// <param name="Colours">The colours of a chosen value, or <see langword="null"/> for plain tracks.</param>
public sealed record MapChanges(
    OpenedTaskData? Set,
    bool Fields,
    FieldMap? Partfields,
    bool Mark,
    string? Address,
    bool BringIntoView,
    bool Grid,
    GridMap? GridMap,
    bool Reveal,
    bool Track,
    TimeLogTrack? TimeLogTrack,
    bool RevealTrack,
    bool KeepView = false,
    bool Scope = false,
    IReadOnlyList<string>? Related = null,
    bool FitScope = false,
    ScopeContents? ScopeShown = null,
    IReadOnlyList<OtherTrack>? OtherTracks = null,
    IReadOnlyList<OtherTrack>? AddedTracks = null,
    bool Others = false,
    bool RevealOthers = false,
    bool Colour = false,
    TrackColours? Colours = null);

/// <summary>
/// What the map shows of a set and what it was last told, without the map itself: the chosen partfield, or the chosen
/// task's partfield; the chosen task's grid and TimeLog; their content once read, a clicked cell, and why something
/// cannot be shown. Only the chosen task's grid and TimeLog are shown, so that the map, the TimeLog below it and the
/// details are about the same task. If the task has several TimeLogs, one is chosen; the tracks of the others are read
/// after it, one after another, and drawn paler. One of its values can be chosen, which
/// then colours the tracks. The grid and the TimeLog's track can be switched off; the TimeLog is read and shown
/// below the map all the same.
/// </summary>
/// <remarks>
/// The page calls <see cref="Show"/> whenever it renders, reads a pending grid and track, and then asks for the
/// <see cref="Changes"/> to send to the map, reporting back what was sent (<see cref="FieldsSent"/>,
/// <see cref="SendingGrid"/>) or what failed. The map is told in awaits, during which the state may change: each
/// report names the changes it is about, and a change made meanwhile is still found by the next <see cref="Changes"/>.
/// </remarks>
public sealed class MapState
{
    private OpenedTaskData? _gridFor;
    private IsoElement? _followed;
    private OpenedTaskData? _failedFor;
    private bool _reveal;
    private OpenedTaskData? _trackFor;
    private bool _revealTrack;
    private bool _revealOthers;
    private int _othersTurn;
    private TrackReading? _listening;
    private Action? _onProgress;

    // The track asked for last, and the set it was asked of.
    private TrackReading? _reading;
    private OpenedTaskData? _readFrom;

    // What the map was last told; null while there is no map.
    private OpenedTaskData? _drawn;
    private FieldMap? _drawnFields;
    private string? _marked;
    private string? _clicked;
    private GridMap? _gridDrawn;
    private TimeLogTrack? _trackDrawn;
    private IReadOnlyList<OtherTrack> _othersDrawn = [];
    private TrackColours? _coloursDrawn;
    private TrackColours? _colours;
    private ScopeContents? _scopeDrawn;
    private IsoElement? _scopeFitted;
    private IReadOnlyList<string>? _related;
    private ScopeContents? _relatedFor;
    private FieldMap? _relatedIn;

    /// <summary>The set or revision shown, or <see langword="null"/> before <see cref="Show"/>.</summary>
    public OpenedTaskData? Set { get; private set; }

    /// <summary>The main element chosen on the page.</summary>
    public IsoElement? Selected { get; private set; }

    /// <summary>What the page is narrowed to, or <see langword="null"/>: the map dims the partfields not related to it.</summary>
    public ScopeContents? Scope { get; private set; }

    /// <summary>The partfield the map marks: the chosen one, or the chosen task's.</summary>
    public IsoPartfield? Chosen => Selected switch
    {
        IsoPartfield partfield => partfield,
        IsoTask task => task.Partfield?.Target,
        _ => null,
    };

    /// <summary>The chosen task, whose grid and track the map shows; <see langword="null"/> while no task is chosen.</summary>
    public IsoTask? Task => Selected as IsoTask;

    /// <summary>The chosen task's grid, shown or not, or <see langword="null"/>.</summary>
    public GridChoice? TaskGrid => GridOf(Task);

    /// <summary>The chosen task's TimeLogs.</summary>
    public IReadOnlyList<TrackChoice> TaskTracks => Set is { } set && Task is { } task
        ? [.. set.Tracks.Where(t => ReferenceEquals(t.Task, task))]
        : [];

    /// <summary>Whether the chosen task's grid is shown when it has one; on until the user switches it off.</summary>
    public bool GridOn { get; private set; } = true;

    /// <summary>Whether the map draws the chosen TimeLog's track; on until the user switches it off.</summary>
    public bool TrackOn { get; private set; } = true;

    /// <summary>
    /// What the map shows at first: the partfields, or without them the grids and the tracks read; <see langword="null"/>
    /// for nothing. The last track read of the set still counts until another is read, also while it is read again for
    /// a converted revision, so that the map stays.
    /// </summary>
    public MapBounds? Extent => Set is null ? null : Set.Fields.Bounds ?? MapBounds.Around(Set.Grids.Select(g => g.Extent)
        .Append(Track?.Bounds ?? (_lastTrack is { } last && ReferenceEquals(last.Set, Set) ? last.Bounds : null))
        .Concat(OthersRead().Select(o => o.Track.Bounds)));

    // Where the last track read of a set lies.
    private (OpenedTaskData Set, MapBounds Bounds)? _lastTrack;

    /// <summary>The grid chosen, or <see langword="null"/> for none.</summary>
    public GridChoice? GridChoice { get; private set; }

    /// <summary>The chosen grid's cells, once read and while they can be shown.</summary>
    public GridMap? GridMap { get; private set; }

    /// <summary>Why the chosen grid cannot be shown, or <see langword="null"/>.</summary>
    public string? GridFailure { get; private set; }

    /// <summary>Whether the chosen grid is still to be read (<see cref="ReadGridAsync"/>).</summary>
    public bool GridPending { get; private set; }

    /// <summary>The last clicked cell of the grid shown, or <see langword="null"/>.</summary>
    public (int Row, int Column)? ClickedCell { get; private set; }

    /// <summary>What the last clicked cell holds, with the data dictionary the user loaded, or <see langword="null"/>.</summary>
    public string? CellText(IDdiDictionary? names) =>
        ClickedCell is { } cell && GridMap is { } grid ? grid.Describe(cell.Row, cell.Column, names) : null;

    /// <summary>The TimeLog chosen: the chosen task's first, or the one picked; <see langword="null"/> for none.</summary>
    public TrackChoice? TrackChoice { get; private set; }

    /// <summary>The chosen TimeLog's track and values, once read; also while the map does not draw the track.</summary>
    public ShownTrack? TimeLog { get; private set; }

    /// <summary>The track of <see cref="TimeLog"/>.</summary>
    public TimeLogTrack? Track => TimeLog?.Track;

    /// <summary>The track the map draws: the chosen one once read, unless tracks are switched off or the map could not draw it.</summary>
    public TimeLogTrack? TrackOnMap => TrackOn && !TrackPending && TrackNotDrawnReason is null ? Track : null;

    /// <summary>
    /// The tracks of the chosen task's other TimeLogs that the map draws, as far as they are read
    /// (<see cref="ReadOthersAsync"/>).
    /// </summary>
    public IReadOnlyList<OtherTrack> OthersOnMap => TrackOn ? OthersRead().ToArray() : [];

    /// <summary>
    /// The value chosen among those of the TimeLog, which colours the tracks; <see langword="null"/> for all, which
    /// leaves them plain. Another TimeLog or task keeps it if it logs it too; else it is back with one that logs it.
    /// </summary>
    public LoggedValue? Value { get; private set; }

    // The value last chosen, also while the TimeLog does not log it.
    private LoggedValue? _chosenValue;

    /// <summary>
    /// The pinned values, whose charts stay on top: their positions among those of the TimeLog, in the order they were
    /// pinned. Another TimeLog or task keeps those it logs too; the others are back with one that logs them.
    /// </summary>
    public IReadOnlyList<int> Pinned { get; private set; } = [];

    // Also those that the TimeLog does not log.
    private readonly List<LoggedValue> _pins = [];

    /// <summary>The colours of the tracks on the map by <see cref="Value"/>, or <see langword="null"/> for plain ones.</summary>
    public TrackColours? Colours
    {
        get
        {
            var (track, others) = (TrackOnMap is { Points: > 0 } drawn ? drawn : null, OthersOnMap);
            if (Value is not { } value || (track is null && others.Count == 0))
            {
                return _colours = null;
            }

            return _colours is { } last && ReferenceEquals(last.Value, value) && ReferenceEquals(last.Track, track)
                    && last.Others.SequenceEqual(others)
                ? last
                : _colours = new TrackColours(value, track, others);
        }
    }

    /// <summary>Whether other TimeLogs of the chosen task may still be to be read (<see cref="ReadOthersAsync"/>).</summary>
    public bool OthersPending { get; private set; }

    /// <summary>Why the chosen TimeLog cannot be read, or <see langword="null"/>.</summary>
    public string? TrackFailure { get; private set; }

    /// <summary>Why the map could not draw the track read, or <see langword="null"/>; its values can still be shown.</summary>
    public string? TrackNotDrawnReason { get; private set; }

    /// <summary>
    /// Whether there is a track to switch on or off: a TimeLog of the chosen task is still to be read, or its positions
    /// make a line.
    /// </summary>
    public bool HasTrack => TrackChoice is not null
        && (TrackPending || (TrackFailure is null && Track is not { Points: 0 })
            || Others().Any(o => Set!.ResultOf(o.Choice.TimeLog) is null or { Track.Points: > 0 }));

    /// <summary>Whether the chosen TimeLog is still to be read (<see cref="ReadTrackAsync"/>).</summary>
    public bool TrackPending { get; private set; }

    /// <summary>While the chosen TimeLog is read: the share of its file read, 0 to 1; otherwise <see langword="null"/>.</summary>
    public double? TrackProgress { get; private set; }

    /// <summary>Why the map cannot be shown for this set, or <see langword="null"/>; tried again for another set or revision.</summary>
    public string? Failure { get; private set; }

    /// <summary>
    /// The set, the page's chosen element and what the page is narrowed to, each time the page renders. Another set or
    /// revision keeps the grid and the track of the same task, read again, if it still has them; a newly chosen element
    /// is followed (see <see cref="Follow"/>).
    /// </summary>
    public void Show(OpenedTaskData set, IsoElement? selected, ScopeContents? scope = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        Set = set;
        Selected = selected;
        Scope = scope;
        if (Failure is not null && !ReferenceEquals(_failedFor, set))
        {
            Failure = null;
        }

        if (!ReferenceEquals(_gridFor, set))
        {
            _gridFor = set;
            GridChoice = GridChoice is { } kept ? set.Grids.FirstOrDefault(g => ReferenceEquals(g.Task, kept.Task)) ?? GridFor(selected) : null;
            GridPending = true;
        }

        if (!ReferenceEquals(_trackFor, set))
        {
            if (!ReferenceEquals(_trackFor?.Source, set.Source))
            {
                // Another file: its track lies elsewhere, and is brought into view like one just chosen.
                TrackChoice = null;
                Value = _chosenValue = null;
                Pinned = [];
                _pins.Clear();
            }

            var bounds = Track?.Bounds ?? (_lastTrack is { } last && ReferenceEquals(last.Set, _trackFor) ? last.Bounds : null);
            _trackFor = set;
            TrackChoice = TrackChoice is { } kept
                ? set.Tracks.FirstOrDefault(t => ReferenceEquals(t.TimeLog, kept.TimeLog)) ?? TrackFor(selected)
                : null;
            TrackPending = true;

            // The same TimeLog in another revision lies where it did while it is read again.
            _lastTrack = TrackChoice is not null && bounds is not null ? (set, bounds) : null;
            _revealOthers = false;
        }

        if (!ReferenceEquals(_followed, selected))
        {
            // E.g. after going back: what the address names now.
            _followed = selected;
            Follow(selected);
        }
    }

    /// <summary>
    /// An element was chosen on the page, also one chosen already: a task shows its grid, if switched on, and its first
    /// TimeLog, or the one of it already shown; anything else shows neither. They are read next
    /// (<see cref="GridPending"/>, <see cref="TrackPending"/>).
    /// </summary>
    public void Follow(IsoElement? element)
    {
        if (Set is null)
        {
            return;
        }

        if (GridFor(element) is var grid && !ReferenceEquals(grid, GridChoice))
        {
            GridChoice = grid;
            GridPending = true;
            _reveal = grid is not null;
        }

        if (TrackFor(element) is var track && !ReferenceEquals(track, TrackChoice))
        {
            TrackChoice = track;
            TrackPending = true;
            _revealTrack = track is not null;
            _revealOthers = track is not null;
        }
    }

    /// <summary>Switches the chosen task's grid on or off; the setting stays for the tasks chosen next.</summary>
    public void ShowGrid(bool on)
    {
        GridOn = on;
        Follow(Selected);
    }

    /// <summary>
    /// Switches the tracks on the map on or off; the setting stays for the tasks chosen next. The TimeLog stays chosen.
    /// While they are off, the task's other TimeLogs are not read.
    /// </summary>
    public void ShowTrack(bool on)
    {
        TrackOn = on;
        TrackNotDrawnReason = null;
        // Those shown before are not brought into view again.
        _revealOthers &= Others().Any(o => Set!.ResultOf(o.Choice.TimeLog) is null);
        _revealTrack = on && (TrackPending || TrackProgress is not null || Track?.Bounds is not null);
    }

    /// <summary>Chooses one of the chosen task's TimeLogs (<see cref="TaskTracks"/>), by its position there.</summary>
    public void ChooseTrack(int index)
    {
        var tracks = TaskTracks;
        if (index >= 0 && index < tracks.Count)
        {
            Choose(tracks[index], reveal: true);
        }
    }

    /// <summary>
    /// Chooses one of the TimeLog's values, by its position among those logged (<see cref="TimeLogSeries.Logged"/>);
    /// <see langword="null"/> for all of them.
    /// </summary>
    public void ChooseValue(int? index)
    {
        if (TimeLog is { Track.Series.Logged: var logged } && (index is null || (index >= 0 && index < logged.Count)))
        {
            Value = _chosenValue = index is { } chosen ? logged[chosen] : null;
        }
    }

    /// <summary>Pins one of the TimeLog's values, by its position among those logged, or takes its pin away.</summary>
    public void TogglePin(int index)
    {
        if (TimeLog is not { Track.Series: var series } || index < 0 || index >= series.Logged.Count)
        {
            return;
        }

        var value = series.Logged[index];
        if (Pinned.Contains(index))
        {
            // Also that of another machine's value, which this one stands for here.
            _pins.RemoveAll(p => ReferenceEquals(series.Find(p), value));
        }
        else
        {
            _pins.Add(value);
        }

        FindPinned();
    }

    private void FindPinned() => Pinned = Track?.Series is { } series
        ? [.. _pins.Select(series.Find).OfType<LoggedValue>().Select(v => series.Logged.TakeWhile(l => !ReferenceEquals(l, v)).Count()).Distinct()]
        : [];

    /// <summary>
    /// The track of another TimeLog of the chosen task was clicked on the map (<see cref="OtherTrack.Id"/>): it is chosen,
    /// and the map need not bring it into view.
    /// </summary>
    public void ChooseOther(int id)
    {
        if (Others().FirstOrDefault(o => o.Id == id) is { Choice: { } choice })
        {
            Choose(choice, reveal: false);
        }
    }

    private void Choose(TrackChoice choice, bool reveal)
    {
        if (!ReferenceEquals(choice, TrackChoice))
        {
            TrackChoice = choice;
            TrackPending = true;
            _revealTrack = reveal;
            _revealOthers = false;
        }
    }

    // The chosen task's TimeLogs but the chosen one, with their positions among the set's.
    private IEnumerable<(int Id, TrackChoice Choice)> Others() => Set is { } set && TrackChoice is { } chosen
        ? set.Tracks.Select((t, i) => (i, t)).Where(o => ReferenceEquals(o.t.Task, chosen.Task) && !ReferenceEquals(o.t, chosen))
        : [];

    // Those of them that are read and have a line to draw.
    private IEnumerable<OtherTrack> OthersRead()
    {
        var others = Others().Where(o => Set!.ResultOf(o.Choice.TimeLog)?.Track is { Points: > 0 }).ToList();
        if (others.Count == 0)
        {
            yield break;
        }

        // Named as the picker names them.
        var tracks = TaskTracks;
        var starts = new Dictionary<IsoTimeLog, DateTime>(ReferenceEqualityComparer.Instance);
        foreach (var timeLog in tracks.Select(t => t.TimeLog))
        {
            if (Set!.ResultOf(timeLog)?.Track?.Series is { Buckets: > 0 } series)
            {
                starts[timeLog] = series.Start;
            }
        }

        var titles = tracks.Zip(TrackChoice.Labels(tracks, starts)).ToDictionary(t => t.First, t => t.Second);
        foreach (var (id, choice) in others)
        {
            yield return new OtherTrack(id, $"TimeLog {titles[choice]}", Set!.ResultOf(choice.TimeLog)!.Track!);
        }
    }

    // The grid to show for a chosen element: the task's, while grids are switched on.
    private GridChoice? GridFor(IsoElement? element) => GridOn ? GridOf(element as IsoTask) : null;

    private GridChoice? GridOf(IsoTask? task) =>
        Set is { } set && task is not null ? set.Grids.FirstOrDefault(g => ReferenceEquals(g.Task, task)) : null;

    // The TimeLog to show for a chosen element: the task's shown already, else its first.
    private TrackChoice? TrackFor(IsoElement? element)
    {
        if (element is not IsoTask task || Set is not { } set)
        {
            return null;
        }

        return ReferenceEquals(TrackChoice?.Task, task) && set.Tracks.Contains(TrackChoice)
            ? TrackChoice
            : set.Tracks.FirstOrDefault(t => ReferenceEquals(t.Task, task));
    }

    /// <summary>
    /// Reads the chosen TimeLog, or forgets the one shown if none is chosen. While it is read, <see cref="TrackProgress"/>
    /// follows it and <paramref name="progressed"/> is called; a TimeLog chosen meanwhile is read by the next call.
    /// </summary>
    public async Task ReadTrackAsync(Action progressed)
    {
        ArgumentNullException.ThrowIfNull(progressed);
        TrackPending = false;
        TimeLog = null;
        TrackFailure = null;
        TrackNotDrawnReason = null;
        TrackProgress = null;
        OthersPending = false;
        _othersTurn++;
        StopListening();
        _reading = null;
        if (TrackChoice is not { } choice || Set is not { } set)
        {
            _revealTrack = false;
            // A long read nobody waits for any more would slow down the page.
            StopReading();
            return;
        }

        if (_readFrom is { } previous && !ReferenceEquals(previous, set))
        {
            previous.StopTrack();
        }

        // Asking for a track read before stops none.
        set.StopTrackOutside(choice.Task);
        var reading = set.ReadTrack(choice.TimeLog);
        _reading = reading;
        _readFrom = set;
        if (!reading.Completion.IsCompleted)
        {
            TrackProgress = reading.Progress;
            _listening = reading;
            _onProgress = () =>
            {
                TrackProgress = reading.Progress;
                progressed();
            };
            reading.ProgressChanged += _onProgress;
        }

        // The page's state: carry on where the page runs.
        var read = await reading.Completion.ConfigureAwait(true);
        if (ReferenceEquals(_listening, reading))
        {
            StopListening();
        }

        // Another track or set may have been chosen meanwhile, also the same track again, read anew. A read stopped for a
        // conversion is read again for the new revision.
        if (ReferenceEquals(reading, _reading) && ReferenceEquals(choice, TrackChoice) && ReferenceEquals(set, Set))
        {
            TrackProgress = null;
            if (read is null)
            {
                // Stopped for a change of the set that did not come about: read again when the page renders next.
                TrackPending = true;
                return;
            }

            TimeLog = read.Track is { } track ? new ShownTrack(set, choice, track) : null;
            TrackFailure = read.Failure;
            // None for a TimeLog that cannot be read, too: it offers no values, and so no way back to all of them.
            Value = _chosenValue is { } value ? Track?.Series.Find(value) : null;
            FindPinned();

            if (Track?.Bounds is { } bounds)
            {
                _lastTrack = (set, bounds);
            }

            _revealTrack &= Track?.Bounds is not null;
            OthersPending = true;
        }
    }

    /// <summary>
    /// Reads the chosen task's other TimeLogs, one after another, once the chosen one is read and while tracks are
    /// switched on; <paramref name="read"/> is called after each. It ends when another TimeLog is chosen, which starts it
    /// anew after that one.
    /// </summary>
    public async Task ReadOthersAsync(Action read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (!OthersPending || !TrackOn || TrackPending || Set is not { } set)
        {
            return;
        }

        OthersPending = false;
        var turn = ++_othersTurn;
        while (Others().Select(o => o.Choice.TimeLog).FirstOrDefault(t => set.ResultOf(t) is null) is { } next)
        {
            if (!TrackOn)
            {
                // Read on once they are switched on again.
                OthersPending = true;
                return;
            }

            // The page's state: carry on where the page runs.
            var result = await set.ReadTrack(next).Completion.ConfigureAwait(true);
            if (turn != _othersTurn || TrackPending || !ReferenceEquals(set, Set))
            {
                return;
            }

            if (result is null)
            {
                // Stopped for a change of the set that did not come about: read again when the page renders next.
                OthersPending = true;
                return;
            }

            read();
        }
    }

    /// <summary>Reads the chosen grid's cells, or forgets the cells shown if none is chosen.</summary>
    public async Task ReadGridAsync()
    {
        GridPending = false;
        GridMap = null;
        GridFailure = null;
        ClickedCell = null;
        if (GridChoice is not { } choice || Set is not { } set)
        {
            _reveal = false;
            return;
        }

        // The page's state: carry on where the page runs.
        var read = await set.ReadGridAsync(choice.Grid).ConfigureAwait(true);
        // Another grid or set may have been chosen meanwhile.
        if (ReferenceEquals(choice, GridChoice) && ReferenceEquals(set, Set))
        {
            (GridMap, GridFailure) = (read.Map, read.Failure);
            _reveal &= read.Map is not null;
        }
    }

    /// <summary>The map was clicked at a position; returns whether a cell of the grid shown lies there.</summary>
    public bool Inspect(GeoPosition position)
    {
        if (GridMap?.CellAt(position) is not { } cell)
        {
            return false;
        }

        ClickedCell = cell;
        return true;
    }

    /// <summary>The clicked cell's tip was closed: no cell is read.</summary>
    public void CloseCell() => ClickedCell = null;

    /// <summary>A partfield was clicked on the map: the page chooses it, and the map need not bring it into view.</summary>
    public void Clicked(string address) => _clicked = address;

    /// <summary>What the map must be told now.</summary>
    public MapChanges Changes()
    {
        var address = Chosen is { } chosen && Set is not null ? ElementAddress.Of(Set.Set, new ElementTarget(chosen, null))?.ToString() : null;
        var fields = !ReferenceEquals(_drawn, Set) || !ReferenceEquals(_drawnFields, Set?.Fields);
        var others = OthersOnMap;
        var colours = Colours;
        return new MapChanges(
            Set,
            Fields: fields,
            Partfields: Set?.Fields,
            Mark: address != _marked,
            Address: address,
            BringIntoView: _clicked != address,
            Grid: !ReferenceEquals(GridMap, _gridDrawn),
            GridMap: GridMap,
            Reveal: _reveal && GridMap is not null,
            Track: !ReferenceEquals(TrackOnMap, _trackDrawn),
            TimeLogTrack: TrackOnMap,
            RevealTrack: _revealTrack && TrackOnMap is not null,
            KeepView: ReferenceEquals(_drawn, Set),
            // A new map starts without a scope; new partfields may have other addresses.
            Scope: !ReferenceEquals(_scopeDrawn, Scope) || (fields && Scope is not null),
            Related: Related(),
            FitScope: Scope is not null && (!ReferenceEquals(_scopeFitted, Scope.Scope) || (fields && !ReferenceEquals(_drawn, Set))),
            ScopeShown: Scope,
            OtherTracks: others,
            AddedTracks: Without(others, _othersDrawn),
            Others: !others.SequenceEqual(_othersDrawn),
            RevealOthers: _revealOthers,
            Colour: !ReferenceEquals(colours, _coloursDrawn),
            Colours: colours);

        // One whose title changed is added anew, as when another turns out to start at the same time.
        static OtherTrack[] Without(IReadOnlyList<OtherTrack> some, IReadOnlyList<OtherTrack> those) =>
            some.Where(s => !those.Contains(s)).ToArray();
    }

    // The addresses the map knows the related partfields by; those with nothing to draw have none.
    private IReadOnlyList<string>? Related()
    {
        if (!ReferenceEquals(_relatedFor, Scope) || !ReferenceEquals(_relatedIn, Set?.Fields))
        {
            (_relatedFor, _relatedIn) = (Scope, Set?.Fields);
            _related = Scope is { } scope && Set is { } set
                ? [.. scope.Partfields.Select(set.Fields.FeaturesOf).OfType<string>().Distinct(StringComparer.Ordinal)]
                : null;
        }

        return _related;
    }

    /// <summary>The map was told the partfields and the chosen one, as <paramref name="changes"/> said.</summary>
    public void FieldsSent(MapChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Fields)
        {
            (_drawn, _drawnFields) = (changes.Set, changes.Partfields);
        }

        if (changes.Mark)
        {
            _marked = changes.Address;
            _clicked = null;
        }

        if (changes.Scope)
        {
            _scopeDrawn = changes.ScopeShown;
            _scopeFitted = changes.ScopeShown?.Scope;
        }
    }

    /// <summary>The map is about to be told the grid, as <paramref name="changes"/> said; it is not told again if that fails.</summary>
    public void SendingGrid(MapChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        _gridDrawn = changes.GridMap;
        // Hiding the previous grid is not what was to be revealed.
        if (changes.GridMap is not null)
        {
            _reveal = false;
        }
    }

    /// <summary>The map could not show the grid of <paramref name="changes"/>, e.g. one the device cannot draw.</summary>
    public void GridNotDrawn(MapChanges changes, string reason)
    {
        ArgumentNullException.ThrowIfNull(changes);
        // Another grid may have been read meanwhile: its failure is its own.
        if (changes.GridMap is not null && ReferenceEquals(changes.GridMap, GridMap))
        {
            GridFailure = reason;
            GridMap = null;
        }
    }

    /// <summary>The map is about to be told the track, as <paramref name="changes"/> said; it is not told again if that fails.</summary>
    public void SendingTrack(MapChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        _trackDrawn = changes.TimeLogTrack;
        if (changes.TimeLogTrack is not null)
        {
            _revealTrack = false;
        }
    }

    /// <summary>The map is about to be told the tracks of the other TimeLogs, as <paramref name="changes"/> said.</summary>
    public void SendingOthers(MapChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        _othersDrawn = changes.OtherTracks ?? [];
    }

    /// <summary>The map is about to be told the tracks' colours, as <paramref name="changes"/> said.</summary>
    public void SendingColours(MapChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        _coloursDrawn = changes.Colours;
    }

    /// <summary>The map could not show the track of <paramref name="changes"/>; the TimeLog's values stay.</summary>
    public void TrackNotDrawn(MapChanges changes, string reason)
    {
        ArgumentNullException.ThrowIfNull(changes);
        // Switched off meanwhile, it is not missed; switched on again, it is tried again.
        if (changes.TimeLogTrack is not null && ReferenceEquals(changes.TimeLogTrack, TrackOnMap))
        {
            TrackNotDrawnReason = reason;
        }
    }

    /// <summary>The map could not be shown, e.g. in a browser without WebGL; it is tried again for another set or revision.</summary>
    public void MapFailed(string reason)
    {
        Failure = reason;
        _failedFor = Set;
    }

    /// <summary>The map is gone, e.g. as there is nothing to show: a new one is told everything.</summary>
    public void MapRemoved()
    {
        _drawn = null;
        _drawnFields = null;
        _marked = null;
        _gridDrawn = null;
        _trackDrawn = null;
        _othersDrawn = [];
        _coloursDrawn = null;
        _scopeDrawn = null;
        _scopeFitted = null;
    }

    /// <summary>Stops the track being read, e.g. as the map is gone.</summary>
    public void StopReading()
    {
        _readFrom?.StopTrack();
        _readFrom = null;
    }

    private void StopListening()
    {
        if (_listening is { } reading)
        {
            reading.ProgressChanged -= _onProgress;
        }

        _listening = null;
        _onProgress = null;
    }
}
