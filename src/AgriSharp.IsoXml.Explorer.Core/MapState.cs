using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What the map must be told so that it shows what <see cref="MapState"/> holds.</summary>
/// <param name="Set">The set or revision the changes are for.</param>
/// <param name="Fields">Whether the map needs the partfields of the set: a new map, or another set or revision.</param>
/// <param name="Mark">Whether the chosen partfield changed.</param>
/// <param name="Address">The chosen partfield's address, or <see langword="null"/> for none.</param>
/// <param name="BringIntoView">
/// Whether to bring the chosen partfield into view: one chosen elsewhere on the page, not one clicked on the map.
/// </param>
/// <param name="Grid">Whether the grid the map shows changed.</param>
/// <param name="GridMap">The grid to show, or <see langword="null"/> for none.</param>
/// <param name="Reveal">Whether to bring the grid into view: it was just chosen.</param>
public sealed record MapChanges(OpenedTaskData? Set, bool Fields, bool Mark, string? Address, bool BringIntoView, bool Grid, GridMap? GridMap, bool Reveal);

/// <summary>
/// What the map shows of a set and what it was last told, without the map itself: the chosen partfield, the grid chosen
/// on the map or followed from the page's choice, its cells once read, a clicked cell, and why something cannot be shown.
/// </summary>
/// <remarks>
/// The page calls <see cref="Show"/> whenever it renders, reads a pending grid, and then asks for the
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

    // What the map was last told; null while there is no map.
    private OpenedTaskData? _drawn;
    private string? _marked;
    private string? _clicked;
    private GridMap? _gridDrawn;

    /// <summary>The set or revision shown, or <see langword="null"/> before <see cref="Show"/>.</summary>
    public OpenedTaskData? Set { get; private set; }

    /// <summary>The main element chosen on the page.</summary>
    public IsoElement? Selected { get; private set; }

    /// <summary>The chosen partfield, which the map marks.</summary>
    public IsoPartfield? Chosen => Selected as IsoPartfield;

    /// <summary>What the map shows at first: the partfields, or without them the grids; <see langword="null"/> for nothing.</summary>
    public MapBounds? Extent => Set is null ? null : Set.Fields.Bounds ?? MapBounds.Around(Set.Grids.Select(g => g.Extent));

    /// <summary>The grid chosen, or <see langword="null"/> for none.</summary>
    public GridChoice? GridChoice { get; private set; }

    /// <summary>The position of the chosen grid in the set's <see cref="OpenedTaskData.Grids"/>, or -1 for none.</summary>
    public int GridIndex => Set is null || GridChoice is null ? -1 : IndexOf(Set.Grids, GridChoice);

    /// <summary>The chosen grid's cells, once read and while they can be shown.</summary>
    public GridMap? GridMap { get; private set; }

    /// <summary>Why the chosen grid cannot be shown, or <see langword="null"/>.</summary>
    public string? GridFailure { get; private set; }

    /// <summary>Whether the chosen grid is still to be read (<see cref="ReadGridAsync"/>).</summary>
    public bool GridPending { get; private set; }

    /// <summary>What the last clicked cell holds, or <see langword="null"/>.</summary>
    public string? Cell { get; private set; }

    /// <summary>Why the map cannot be shown for this set, or <see langword="null"/>; tried again for another set or revision.</summary>
    public string? Failure { get; private set; }

    /// <summary>
    /// The set and the page's chosen element, each time the page renders. Another set or revision keeps the grid of the
    /// same task, read again, if it still has one; a newly chosen element is followed (see <see cref="Follow"/>).
    /// </summary>
    public void Show(OpenedTaskData set, IsoElement? selected)
    {
        ArgumentNullException.ThrowIfNull(set);
        Set = set;
        Selected = selected;
        if (Failure is not null && !ReferenceEquals(_failedFor, set))
        {
            Failure = null;
        }

        if (!ReferenceEquals(_gridFor, set))
        {
            _gridFor = set;
            GridChoice = GridChoice is { } kept ? set.Grids.FirstOrDefault(g => ReferenceEquals(g.Task, kept.Task)) : null;
            GridPending = true;
        }

        if (!ReferenceEquals(_followed, selected))
        {
            // E.g. after going back: what the address names now.
            _followed = selected;
            Follow(selected);
        }
    }

    /// <summary>
    /// An element was chosen on the page, also one chosen already: a task shows its grid, e.g. again after "None" was
    /// picked; other elements leave the grid as it is. The grid is read next (<see cref="GridPending"/>).
    /// </summary>
    public void Follow(IsoElement? element)
    {
        if (Set is not null && element is IsoTask task && Set.Grids.FirstOrDefault(g => ReferenceEquals(g.Task, task)) is { } choice
            && !ReferenceEquals(choice, GridChoice))
        {
            GridChoice = choice;
            GridPending = true;
            _reveal = true;
        }
    }

    /// <summary>A grid was picked on the map by its position in the set's grids, or none for any other value.</summary>
    public void ChooseGrid(int index)
    {
        var grids = Set?.Grids ?? [];
        GridChoice = index >= 0 && index < grids.Count ? grids[index] : null;
        GridPending = true;
        _reveal = true;
    }

    /// <summary>Reads the chosen grid's cells, or forgets the cells shown if none is chosen.</summary>
    public async Task ReadGridAsync()
    {
        GridPending = false;
        GridMap = null;
        GridFailure = null;
        Cell = null;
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

    /// <summary>A cell of the grid was clicked; returns whether there is something new to show.</summary>
    public bool Inspect(int row, int column)
    {
        if (GridMap is not { } grid || row < 0 || row >= grid.Rows || column < 0 || column >= grid.Columns)
        {
            return false;
        }

        Cell = grid.Describe(row, column);
        return true;
    }

    /// <summary>A partfield was clicked on the map: the page chooses it, and the map need not bring it into view.</summary>
    public void Clicked(string address) => _clicked = address;

    /// <summary>What the map must be told now.</summary>
    public MapChanges Changes()
    {
        var address = Chosen is { } chosen && Set is not null ? ElementAddress.Of(Set.Set, new ElementTarget(chosen, null))?.ToString() : null;
        return new MapChanges(
            Set,
            Fields: !ReferenceEquals(_drawn, Set),
            Mark: address != _marked,
            Address: address,
            BringIntoView: _clicked != address,
            Grid: !ReferenceEquals(GridMap, _gridDrawn),
            GridMap: GridMap,
            Reveal: _reveal && GridMap is not null);
    }

    /// <summary>The map was told the partfields and the chosen one, as <paramref name="changes"/> said.</summary>
    public void FieldsSent(MapChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Fields)
        {
            _drawn = changes.Set;
        }

        if (changes.Mark)
        {
            _marked = changes.Address;
            _clicked = null;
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
        _marked = null;
        _gridDrawn = null;
    }

    private static int IndexOf(IReadOnlyList<GridChoice> grids, GridChoice choice)
    {
        for (var i = 0; i < grids.Count; i++)
        {
            if (ReferenceEquals(grids[i], choice))
            {
                return i;
            }
        }

        return -1;
    }
}
