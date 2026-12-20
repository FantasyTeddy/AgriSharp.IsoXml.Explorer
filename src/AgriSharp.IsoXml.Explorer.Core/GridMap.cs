using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Grids;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A task's grid, as the map offers it before its cells are read.</summary>
/// <param name="Task">The task the grid belongs to.</param>
/// <param name="Grid">The grid.</param>
/// <param name="Extent">The area the grid's layout covers, or <see langword="null"/> if the layout is incomplete.</param>
public sealed record GridChoice(IsoTask Task, IsoGrid Grid, MapBounds? Extent)
{
    /// <summary>The task's name as it is now, for the map's choice of grid.</summary>
    public string Title => ModelTree.Name(Task);

    /// <summary>The grids of a set, one for each task that has one, in the order of the tasks.</summary>
    public static IReadOnlyList<GridChoice> Of(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var choices = new List<GridChoice>();
        foreach (var task in set.TaskData.Tasks)
        {
            // A task has at most one grid; validation reports a second.
            if (task.Grids.Count > 0)
            {
                choices.Add(new GridChoice(task, task.Grids[0], ExtentOf(task.Grids[0])));
            }
        }

        return choices;
    }

    private static MapBounds? ExtentOf(IsoGrid grid)
    {
        var (west, south) = (grid.MinimumEastPosition, grid.MinimumNorthPosition);
        var east = west + (grid.CellEastSize * grid.MaximumColumn);
        var north = south + (grid.CellNorthSize * grid.MaximumRow);
        return double.IsFinite(east) && double.IsFinite(north) && east > west && north > south
            && west >= -180 && east <= 180 && south >= -90 && north <= 90
            ? new MapBounds(west, south, east, north)
            : null;
    }
}

/// <summary>The cells of a grid as the map draws them, or why they cannot be read.</summary>
/// <param name="Map">The cells, or <see langword="null"/> if they cannot be read.</param>
/// <param name="Failure">Why the cells cannot be read, e.g. a grid file the set lacks.</param>
public sealed record GridRead(GridMap? Map, string? Failure);

/// <summary>One colour of a grid on the map, as its legend lists it.</summary>
/// <param name="Key">
/// The colour: <c>zero</c> (the value 0), <c>ramp-1</c> (least) to <c>ramp-5</c> (most), <c>zone-1</c> to <c>zone-8</c>,
/// <c>zone-other</c> (further zones), or <c>none</c> (a zone the task lacks or has more than once).
/// </param>
/// <param name="Label">What the colour stands for, e.g. "Zone 2 Low: 15000" or "13000 to 15160".</param>
public sealed record GridKey(string Key, string Label);

/// <summary>What the colours of a grid show, and its legend.</summary>
/// <param name="Before">What the caption says before the DDI, or all of it without one, e.g. "zones by ".</param>
/// <param name="Ddi">
/// The DDI the colours show, if one, named in the caption by <see cref="DdiLabel.Text"/>, so that the page can offer what
/// is known about it there.
/// </param>
/// <param name="After">What the caption says after the DDI, e.g. ", from the least to the most".</param>
/// <param name="Keys">The legend, in order: each zone or value the cells have, or the five ranges of values.</param>
/// <param name="NoUnit">
/// Which of the values are shown without a unit, as neither the file nor the data dictionary the user loaded states one.
/// </param>
public sealed record GridLegend(string Before, DdiLabel? Ddi, string After, IReadOnlyList<GridKey> Keys, UnitGap NoUnit = UnitGap.None)
{
    /// <summary>What the colours show, e.g. "DDI 1, from the least to the most".</summary>
    public string Caption => $"{Before}{Ddi?.Text}{After}";
}

/// <summary>Which values of a grid have no unit known.</summary>
public enum UnitGap
{
    /// <summary>Every value has a unit, or none is shown by DDI.</summary>
    None,

    /// <summary>Some of the values.</summary>
    Some,

    /// <summary>All of them.</summary>
    All,
}

/// <summary>
/// The cells of a grid as the map draws them: each cell's colour, the legend, and what a cell holds when it is clicked.
/// </summary>
/// <remarks>
/// Values are coloured in up to five steps of one hue, from the least to the most (the page's colours make less lighter
/// on a light background and darker on a dark one): each value its own step if there are five or fewer, otherwise five
/// equal ranges between the least and the most. The value 0 has a colour of its own and is left out of the steps: in the
/// grids we have seen it fills many cells, often around the field, which would otherwise stretch the ranges. A type 1 grid is coloured that way by its zones' values if every zone
/// it names sets one value of the same DDI, which states the value's unit (ISO 11783-11); otherwise each zone has a
/// colour of its own.
/// </remarks>
public sealed class GridMap
{
    private const int Steps = 5;

    /// <summary>The most rows or columns the map draws: an image of one pixel per cell, which most devices draw up to this size.</summary>
    public const int LargestSide = 4096;

    /// <summary>
    /// The longest grid file the map reads: one 4-byte value for each cell of the largest grid it draws. A type 2 grid
    /// may hold several values per cell, so its rows and columns alone do not bound what reading holds in memory.
    /// </summary>
    public const long LargestFile = 4L * LargestSide * LargestSide;

    /// <summary>The colours a zone can have of its own; further zones share <c>zone-other</c>.</summary>
    public const int ZoneColours = 8;

    private readonly GridCells _cells;
    private readonly Func<IDdiDictionary?, GridLegend> _legend;
    private (IDdiDictionary? Names, GridLegend Legend)? _lastLegend;

    private GridMap(GridCells cells, MapBounds bounds, Func<IDdiDictionary?, GridLegend> legend, byte[] colours, IReadOnlyList<string> problems)
    {
        _cells = cells;
        Bounds = bounds;
        _legend = legend;
        Colours = colours;
        Problems = problems;
    }

    /// <summary>The number of rows; row 0 is the southernmost.</summary>
    public int Rows => _cells.Rows;

    /// <summary>The number of columns; column 0 is the westernmost.</summary>
    public int Columns => _cells.Columns;

    /// <summary>The area the cells cover.</summary>
    public MapBounds Bounds { get; }

    /// <summary>
    /// What the colours show and the legend, with the DDI names and units of the data dictionary the user loaded, if
    /// any. The colours do not depend on it.
    /// </summary>
    public GridLegend Legend(IDdiDictionary? names)
    {
        if (_lastLegend is not { } last || !ReferenceEquals(last.Names, names))
        {
            last = (names, _legend(names));
            _lastLegend = last;
        }

        return last.Legend;
    }

    /// <summary>
    /// For each cell, row by row from the south and west, the index of its colour in the keys of <see cref="Legend"/>.
    /// </summary>
    public byte[] Colours { get; }

    /// <summary>What reading the cells reported, e.g. cells that name a zone the task lacks. The cells are drawn.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// For a type 1 grid, the colour (see <see cref="GridKey.Key"/>) of each zone of the task its cells name, by the
    /// zone's code; empty for a type 2 grid.
    /// </summary>
    public IReadOnlyDictionary<byte, string> ZoneKeys { get; private init; } = new Dictionary<byte, string>();

    /// <summary>Reads the cells of a grid.</summary>
    /// <exception cref="IsoXmlFormatException">The layout is incomplete, or the file is missing or too short.</exception>
    /// <exception cref="NotSupportedException">
    /// The grid has no cells, more rows or columns than the map draws, or a file longer than it reads.
    /// </exception>
    public static async Task<GridMap> ReadAsync(TaskDataSet set, IsoGrid grid, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(grid);
        // Checked before reading: a grid too large to draw may also be too large to hold.
        if (grid.MaximumRow == 0 || grid.MaximumColumn == 0)
        {
            throw new NotSupportedException("The grid has no cells.");
        }

        if (grid.MaximumRow > LargestSide || grid.MaximumColumn > LargestSide)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The grid has {grid.MaximumRow} rows and {grid.MaximumColumn} columns; the map draws at most {LargestSide} of each."));
        }

        // The length is unknown for a source that does not tell it before reading.
        if (set.Files.Find(grid.FileName + ".BIN")?.Length > LargestFile)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The grid's file is larger than the {LargestFile / 1_048_576} MiB the map reads."));
        }

        var cells = await set.ReadGridCellsAsync(grid, cancellationToken).ConfigureAwait(false);
        var south = cells.GetBounds(0, 0);
        var north = cells.GetBounds(cells.Rows - 1, cells.Columns - 1);
        var bounds = new MapBounds(south.West, south.South, north.East, north.North);
        var problems = cells.Diagnostics.Select(d => d.Message).ToList();
        return cells switch
        {
            ZoneGridCells zones => ByZone(zones, bounds, problems),
            ValueGridCells values => ByValue(values, bounds, problems),
            _ => throw new NotSupportedException($"Grids of type {grid.Type} are not supported."),
        };
    }

    /// <summary>The cell a position lies in, as the library places it, or <see langword="null"/> outside the grid.</summary>
    public (int Row, int Column)? CellAt(GeoPosition position) =>
        _cells.TryGetCell(position, out var row, out var column) ? (row, column) : null;

    /// <summary>
    /// What a cell holds, e.g. "Row 3, column 5: Zone 2 Low, DDI 1 = 15000, no unit known"; the unit is
    /// missing where neither the file nor the data dictionary the user loaded states one.
    /// </summary>
    /// <param name="row">The row, from 0 in the south.</param>
    /// <param name="column">The column, from 0 in the west.</param>
    /// <param name="names">The data dictionary the user loaded, if any.</param>
    public string Describe(int row, int column, IDdiDictionary? names = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns);
        var place = string.Create(CultureInfo.InvariantCulture, $"Row {row + 1}, column {column + 1} from the south-west corner");
        var values = string.Join("; ", _cells.GetValues(row, column).Select(v => ValueText.Quantity(v.Variable, v.Value, names)
            + (NoUnitKnown(v.Variable, names) ? ", no unit known" : "")));
        if (_cells is ZoneGridCells zones)
        {
            var code = zones.GetZoneCode(row, column);
            return zones.GetZone(row, column) is { } zone
                ? $"{place}: {ZoneName(zone)}{(values.Length == 0 ? ", no values" : $", {values}")}"
                : string.Create(CultureInfo.InvariantCulture, $"{place}: zone {code}, which the task lacks or has more than once");
        }

        return $"{place}: {values}";
    }

    private static GridMap ByZone(ZoneGridCells cells, MapBounds bounds, List<string> problems)
    {
        // The zones the cells name, each found once in the task or not.
        var zones = new Dictionary<byte, IsoTreatmentZone?>();
        for (var row = 0; row < cells.Rows; row++)
        {
            for (var column = 0; column < cells.Columns; column++)
            {
                var code = cells.GetZoneCode(row, column);
                if (!zones.ContainsKey(code))
                {
                    zones[code] = cells.GetZone(row, column);
                }
            }
        }

        var found = zones.Values.OfType<IsoTreatmentZone>().ToList();
        // Each colour's label, given the dictionary.
        var keys = new List<string>();
        var labels = new List<Func<IDdiDictionary?, bool, string>>();
        var colourOf = new Dictionary<byte, byte>();
        // The caption: what it says before the DDI, if one, and after.
        string before;
        Func<IDdiDictionary?, bool, string> caption;
        Func<IDdiDictionary?, bool> allByDictionary = _ => false;
        Func<IDdiDictionary?, UnitGap> noUnit = _ => UnitGap.None;
        var variable = found.Count > 0 && found.All(z => z.ProcessDataVariables.Count == 1)
            && found.All(z => z.ProcessDataVariables[0].Ddi.Value == found[0].ProcessDataVariables[0].Ddi.Value)
                ? found[0].ProcessDataVariables[0]
                : null;
        if (variable is not null)
        {
            var steps = StepScale.Of(found.Select(z => (long)z.ProcessDataVariables[0].Value));
            var ordered = found.OrderBy(z => z.ProcessDataVariables[0].Value).ThenBy(z => z.Code).ToList();
            // Zones may present their values differently: the caption notes the dictionary's unit if it scales them all,
            // otherwise each value it scales is marked.
            bool AllByDictionary(IDdiDictionary? names) =>
                ordered.All(z => ValueScale.Of(z.ProcessDataVariables[0], names).Source == ValueSource.Dictionary);
            allByDictionary = AllByDictionary;
            noUnit = names => GapOf(ordered.Select(z => NoUnitKnown(z.ProcessDataVariables[0], names)));
            before = "zones by ";
            caption = (names, all) => ", from the least to the most"
                + (all ? ValueScale.Of(variable, names).Note
                    : ordered.Any(z => ValueScale.Of(z.ProcessDataVariables[0], names).Source == ValueSource.Dictionary)
                        ? "; values marked (data dictionary) are scaled by it" : "");
            foreach (var zone in ordered)
            {
                var value = zone.ProcessDataVariables[0];
                colourOf[zone.Code] = (byte)keys.Count;
                var key = value.Value == 0 ? Zero : Ramp(steps!.StepOf(value.Value));
                keys.Add(key);
                // Marked only where the caption does not say it for all.
                labels.Add((names, all) => $"{ZoneName(zone)}: {(all ? ValueScale.Of(value, names).Text(value.Value) : ValueScale.Of(value, names).Marked(value.Value))}");
            }
        }
        else
        {
            before = "zones, each in a colour of its own";
            caption = (_, _) => "";
            var ordered = found.OrderBy(z => z.Code).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                if (i < ZoneColours)
                {
                    colourOf[ordered[i].Code] = (byte)keys.Count;
                    keys.Add(string.Create(CultureInfo.InvariantCulture, $"zone-{i + 1}"));
                    var name = ZoneName(ordered[i]);
                    labels.Add((_, _) => name);
                }
                else
                {
                    if (i == ZoneColours)
                    {
                        keys.Add("zone-other");
                        labels.Add((_, _) => "Further zones");
                    }

                    colourOf[ordered[i].Code] = (byte)(keys.Count - 1);
                }
            }
        }

        if (zones.ContainsValue(null))
        {
            var none = (byte)keys.Count;
            keys.Add("none");
            labels.Add((_, _) => "A zone the task does not have, or has more than once");
            foreach (var (code, zone) in zones.Where(z => z.Value is null))
            {
                colourOf[code] = none;
            }
        }

        var colours = new byte[cells.Rows * cells.Columns];
        for (var row = 0; row < cells.Rows; row++)
        {
            for (var column = 0; column < cells.Columns; column++)
            {
                colours[(row * cells.Columns) + column] = colourOf[cells.GetZoneCode(row, column)];
            }
        }

        return new GridMap(cells, bounds, LegendOf(before, variable?.Ddi, caption, keys, labels, allByDictionary, noUnit), colours, problems)
        {
            ZoneKeys = found.ToDictionary(z => z.Code, z => keys[colourOf[z.Code]]),
        };
    }

    // The legend for a dictionary; whether the dictionary scales every value is found once, for the caption and labels.
    private static Func<IDdiDictionary?, GridLegend> LegendOf(
        string before,
        IsoDdi? ddi,
        Func<IDdiDictionary?, bool, string> after,
        List<string> keys,
        List<Func<IDdiDictionary?, bool, string>> labels,
        Func<IDdiDictionary?, bool> allByDictionary,
        Func<IDdiDictionary?, UnitGap> noUnit) =>
        names =>
        {
            var all = allByDictionary(names);
            return new GridLegend(
                before,
                ddi is { } shown ? ValueText.Label(shown, names) : null,
                after(names, all),
                [.. keys.Select((key, i) => new GridKey(key, labels[i](names, all)))],
                noUnit(names));
        };

    private static GridMap ByValue(ValueGridCells cells, MapBounds bounds, List<string> problems)
    {
        // The first of the template zone's values; a click on a cell shows them all.
        var variable = cells.Variables[0];
        var values = new int[cells.Rows * cells.Columns];
        for (var row = 0; row < cells.Rows; row++)
        {
            for (var column = 0; column < cells.Columns; column++)
            {
                values[(row * cells.Columns) + column] = cells.GetValue(row, column, 0);
            }
        }

        var steps = StepScale.Of(values.Select(v => (long)v));
        var keys = new List<string>();
        var labels = new List<Func<IDdiDictionary?, bool, string>>();
        byte zero = 0;
        var hasZero = values.Contains(0);
        if (hasZero)
        {
            zero = (byte)keys.Count;
            keys.Add(Zero);
            labels.Add((names, _) => ValueScale.Of(variable, names).Text(0));
        }

        var colourOf = new Dictionary<int, byte>();
        foreach (var (step, label) in steps?.Labels() ?? [])
        {
            colourOf[step] = (byte)keys.Count;
            keys.Add(Ramp(step));
            labels.Add((names, _) => label(ValueScale.Of(variable, names).Text));
        }

        var colours = new byte[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            colours[i] = values[i] == 0 ? zero : colourOf[steps!.StepOf(values[i])];
        }

        var more = cells.Variables.Count > 1
            ? string.Create(CultureInfo.InvariantCulture, $"; the first of the {cells.Variables.Count} values of each cell (click a cell for all)")
            : "";
        string After(IDdiDictionary? names, bool all) =>
            $", from the least to the most{(hasZero ? ", 0 apart" : "")}{ValueScale.Of(variable, names).Note}{more}";

        // One variable: the caption notes where its unit comes from, the labels need no mark.
        return new GridMap(
            cells, bounds, LegendOf("", variable.Ddi, After, keys, labels, _ => true, names => GapOf([NoUnitKnown(variable, names)])), colours, problems);
    }

    private const string Zero = "zero";

    // No unit is known where the file's presentation names none and the dictionary does not scale the value: a DDI
    // the dictionary lists without a unit has none.
    private static bool NoUnitKnown(IsoProcessDataVariable variable, IDdiDictionary? names) =>
        ValueScale.Of(variable, names) is { Unit: null, Source: not ValueSource.Dictionary };

    private static UnitGap GapOf(IEnumerable<bool> missing)
    {
        var all = missing.ToList();
        return all.All(m => m) ? UnitGap.All : all.Any(m => m) ? UnitGap.Some : UnitGap.None;
    }

    private static string Ramp(int step) => string.Create(CultureInfo.InvariantCulture, $"ramp-{step}");

    private static string ZoneName(IsoTreatmentZone zone) =>
        string.Create(CultureInfo.InvariantCulture, $"Zone {zone.Code}") + (string.IsNullOrWhiteSpace(zone.Designator) ? "" : $" {zone.Designator}");

    // Values on a scale of five steps: each value its own step if there are five or fewer, spread over the scale;
    // otherwise five equal ranges between the least and the most.
    private sealed class StepScale
    {
        private readonly long[] _distinct;
        private readonly long _least;
        private readonly double _width;

        /// <summary>The scale of the values other than 0, or <see langword="null"/> if there are none.</summary>
        public static StepScale? Of(IEnumerable<long> values)
        {
            var others = values.Where(v => v != 0).ToList();
            return others.Count == 0 ? null : new StepScale(others);
        }

        private StepScale(List<long> values)
        {
            var distinct = new SortedSet<long>();
            foreach (var value in values)
            {
                // More than five are ranges: only the least and the most matter then.
                if (distinct.Count <= Steps || value < distinct.Min || value > distinct.Max)
                {
                    distinct.Add(value);
                }
            }

            _least = distinct.Min;
            _width = (distinct.Max - distinct.Min) / (double)Steps;
            _distinct = distinct.Count <= Steps ? [.. distinct] : [];
        }

        /// <summary>The step of a value, from 1 (least) to 5.</summary>
        public int StepOf(long value)
        {
            if (_distinct.Length > 0)
            {
                // One value is the middle step; two or more spread from the first step to the last.
                var index = Array.IndexOf(_distinct, value);
                return _distinct.Length == 1 ? (Steps + 1) / 2 : 1 + (int)Math.Round(index * (Steps - 1) / (double)(_distinct.Length - 1));
            }

            return 1 + Math.Min(Steps - 1, (int)((value - _least) / _width));
        }

        /// <summary>Each step that values have, with what it stands for, given how a value is written.</summary>
        public IEnumerable<(int Step, Func<Func<long, string>, string> Label)> Labels()
        {
            if (_distinct.Length > 0)
            {
                return [.. _distinct.Select(v => (StepOf(v), (Func<Func<long, string>, string>)(text => text(v))))];
            }

            return [.. Enumerable.Range(0, Steps).Select(i =>
            {
                var (from, to) = ((long)Math.Round(_least + (i * _width)), (long)Math.Round(_least + ((i + 1) * _width)));
                var under = i < Steps - 1 ? "under " : "";
                return (i + 1, (Func<Func<long, string>, string>)(text => $"{text(from)} to {under}{text(to)}"));
            })];
        }
    }
}
