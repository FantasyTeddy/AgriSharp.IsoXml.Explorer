using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A text that may lead to an element of the model tree.</summary>
/// <param name="Text">The text, e.g. "North field".</param>
/// <param name="Target">The element it names, if the tree shows it.</param>
public sealed record Named(string Text, IsoElement? Target = null);

/// <summary>A task as a reader would describe it: what, where, for whom, when, with what.</summary>
/// <param name="Task">The task.</param>
/// <param name="Title">Its name, or its ID if it has none.</param>
/// <param name="Id">Its ID, if it has one.</param>
/// <param name="Status">Its status.</param>
/// <param name="Field">The partfield it is for, with its stated area.</param>
/// <param name="Farm">The farm.</param>
/// <param name="Customer">The customer.</param>
/// <param name="Planned">When it is planned to start.</param>
/// <param name="PlannedAt">
/// The same as a point in time, in ticks since 0001-01-01 UTC, for sorting; a time without an offset is read with the
/// offset most times of the set state.
/// </param>
/// <param name="Worked">When it was worked on, as a period.</param>
/// <param name="WorkedFrom">When the work started, as written.</param>
/// <param name="WorkedAt">The same as a point in time like <paramref name="PlannedAt"/>, for sorting.</param>
/// <param name="Rates">The values its treatment zones set, one line each.</param>
/// <param name="Products">The products allocated to it.</param>
/// <param name="Workers">The responsible worker and the allocated ones.</param>
/// <param name="Devices">The allocated devices.</param>
/// <param name="Grids">How many grids (e.g. a prescription map) it has.</param>
/// <param name="TimeLogs">How many TimeLogs (recorded data) it has.</param>
/// <param name="TimesNotRead">
/// How many of its times have a start that is missing or cannot be read; they are left out of <paramref name="Planned"/>
/// and <paramref name="Worked"/>.
/// </param>
/// <param name="Zones">The values its treatment zones set, as <paramref name="Rates"/> gives them, with their size.</param>
/// <param name="Progress">
/// How far it got, for a status line; <see langword="null"/> for a status the standard does not define.
/// </param>
public sealed record TaskCard(
    IsoTask Task,
    string Title,
    string? Id,
    string Status,
    Named? Field,
    Named? Farm,
    Named? Customer,
    string? Planned,
    long? PlannedAt,
    string? Worked,
    string? WorkedFrom,
    long? WorkedAt,
    IReadOnlyList<string> Rates,
    IReadOnlyList<Named> Products,
    IReadOnlyList<Named> Workers,
    IReadOnlyList<Named> Devices,
    int Grids,
    int TimeLogs,
    int TimesNotRead,
    IReadOnlyList<ZoneRate> Zones,
    TaskProgress? Progress);

/// <summary>A value a treatment zone of a task sets, e.g. for a bar by rate.</summary>
/// <param name="Code">The zone's code, as the cells of a type 1 grid name it.</param>
/// <param name="Zone">The zone, e.g. "Zone 1 Low (default)".</param>
/// <param name="Value">The product, if any, and the value, e.g. "Urea, Setpoint Mass Per Area (DDI 6, hex 0006) = 150 kg/ha".</param>
/// <param name="Share">
/// The value as a share of the largest value the task's zones set for the same DDI, from 0 to 1; 0 for a value of 0 or
/// less. <see langword="null"/> if no other zone value has the DDI: values of different DDIs are not compared.
/// </param>
public sealed record ZoneRate(byte Code, string Zone, string Value, double? Share);

/// <summary>How far a step of a task's status line got.</summary>
public enum StepState
{
    /// <summary>Passed.</summary>
    Done,

    /// <summary>Where the task is.</summary>
    Current,

    /// <summary>Not reached.</summary>
    Ahead,

    /// <summary>Where the task is, paused.</summary>
    Paused,

    /// <summary>Where the task ended, canceled.</summary>
    Canceled,
}

/// <summary>A step of a task's status line.</summary>
/// <param name="Label">E.g. "Running", or "Paused" in its place.</param>
/// <param name="State">How far it got.</param>
/// <param name="When">When the task reached it, if the task's times say so.</param>
public sealed record TaskStep(string Label, StepState State, string? When);

/// <summary>
/// A task's status (ISO 11783-10 TSK.G) as a line of steps: planned, running, completed. A paused task is in the
/// running step, paused; a canceled one ends where it got. A template has no steps, only a note.
/// </summary>
/// <param name="Steps">The steps, in order; none for a template.</param>
/// <param name="Note">What the status means when there are no steps, e.g. for a template.</param>
public sealed record TaskProgress(IReadOnlyList<TaskStep> Steps, string? Note);

/// <summary>A partfield with what it belongs to and the tasks for it.</summary>
/// <param name="Partfield">The partfield.</param>
/// <param name="Title">Its name, or its ID if it has none.</param>
/// <param name="Area">
/// Its stated area in hectares (see <see cref="TaskOverview.Area"/>), or what the diagnostics say about it, e.g.
/// "missing".
/// </param>
/// <param name="BoundaryArea">
/// The area of its boundary as the library computes it, compared with the stated area (see <see cref="AreaText.Of"/>);
/// <see langword="null"/> if it has no boundary or the map was not read.
/// </param>
/// <param name="Field">The field it is part of (PFD.I), itself a partfield.</param>
/// <param name="Farm">The farm.</param>
/// <param name="Customer">The customer.</param>
/// <param name="Tasks">The tasks that refer to it.</param>
/// <param name="StatedSquareMetres">
/// The stated area in square metres, to compare; <see langword="null"/> if it is missing, cannot be read or is 0.
/// </param>
/// <param name="BoundarySquareMetres">The area of its boundary in square metres, if it has one and the map was read.</param>
public sealed record FieldRow(
    IsoPartfield Partfield,
    string Title,
    string Area,
    string? BoundaryArea,
    Named? Field,
    Named? Farm,
    Named? Customer,
    IReadOnlyList<IsoTask> Tasks,
    double? StatedSquareMetres,
    double? BoundarySquareMetres);

/// <summary>The tasks and fields of a set, described for reading rather than as elements.</summary>
public static class TaskOverview
{
    /// <summary>The tasks, in the order of the set.</summary>
    /// <param name="set">The set.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set: values they report as missing or unreadable are described as such, not as the
    /// default the model holds.
    /// </param>
    /// <param name="names">The data dictionary the user loaded, if any: DDI names, and units where the file states none.</param>
    public static IReadOnlyList<TaskCard> Tasks(TaskDataSet set, IEnumerable<Diagnostic>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        var marks = ValueMarks.From(diagnostics);
        var assumed = AssumedOffset(set);
        return [.. set.TaskData.Tasks.Select(t => Card(t, assumed, marks, names))];
    }

    /// <summary>Some tasks of the set, as <see cref="Tasks"/> describes them, e.g. those of a partfield.</summary>
    /// <param name="set">The set; its times decide the offset assumed for a time without one.</param>
    /// <param name="tasks">The tasks, in the order wanted.</param>
    /// <param name="diagnostics">The diagnostics shown for the set (see <see cref="Tasks"/>).</param>
    /// <param name="names">The data dictionary the user loaded, if any.</param>
    public static IReadOnlyList<TaskCard> Cards(TaskDataSet set, IEnumerable<IsoTask> tasks, IEnumerable<Diagnostic>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(tasks);
        var marks = ValueMarks.From(diagnostics);
        var assumed = AssumedOffset(set);
        return [.. tasks.Select(t => Card(t, assumed, marks, names))];
    }

    /// <summary>One task of the set, as <see cref="Tasks"/> describes it.</summary>
    /// <param name="set">The set; its times decide the offset assumed for a time without one.</param>
    /// <param name="task">The task.</param>
    /// <param name="diagnostics">The diagnostics shown for the set (see <see cref="Tasks"/>).</param>
    /// <param name="names">The data dictionary the user loaded, if any.</param>
    public static TaskCard Task(TaskDataSet set, IsoTask task, IEnumerable<Diagnostic>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(task);
        return Card(task, AssumedOffset(set), ValueMarks.From(diagnostics), names);
    }

    /// <summary>A partfield with what it belongs to and the tasks that refer to it, in the order of the set.</summary>
    /// <param name="set">The set.</param>
    /// <param name="partfield">The partfield.</param>
    /// <param name="diagnostics">The diagnostics shown for the set (see <see cref="Tasks"/>).</param>
    /// <param name="map">The partfields as read for the map, for the area of its boundary.</param>
    public static FieldRow Field(TaskDataSet set, IsoPartfield partfield, IEnumerable<Diagnostic>? diagnostics = null, FieldMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(partfield);
        var marks = ValueMarks.From(diagnostics);
        return new FieldRow(
            partfield,
            ModelTree.Name(partfield),
            StatedArea(partfield, marks),
            BoundaryArea(partfield, marks, map),
            Name(partfield.Field),
            Name(partfield.Farm),
            Name(partfield.Customer),
            [.. set.TaskData.Tasks.Where(t => ReferenceEquals(t.Partfield?.Target, partfield))],
            marks.Of(partfield, nameof(partfield.Area)) is null && partfield.Area > 0 ? partfield.Area : null,
            map?.AreaOf(partfield));
    }

    /// <summary>The stated area of a partfield and the area of its boundary, as <see cref="FieldRow"/> gives them.</summary>
    /// <param name="partfield">The partfield.</param>
    /// <param name="diagnostics">The diagnostics shown for the set.</param>
    /// <param name="map">The partfields as read for the map.</param>
    public static (string Stated, string? Boundary) Areas(IsoPartfield partfield, IEnumerable<Diagnostic>? diagnostics, FieldMap map)
    {
        ArgumentNullException.ThrowIfNull(partfield);
        var marks = ValueMarks.From(diagnostics);
        return (StatedArea(partfield, marks), BoundaryArea(partfield, marks, map));
    }

    private static string StatedArea(IsoPartfield partfield, ValueMarks marks) =>
        marks.Of(partfield, nameof(partfield.Area)) is { } mark ? ValueMarks.Describe(mark) : Area(partfield.Area);

    // A stated area that is missing or cannot be read is not compared.
    private static string? BoundaryArea(IsoPartfield partfield, ValueMarks marks, FieldMap? map) =>
        map?.AreaOf(partfield) is { } computed
            ? AreaText.Of(computed, marks.Of(partfield, nameof(partfield.Area)) is null ? partfield.Area : null)
            : map?.CouldNotRead(partfield) == true ? "cannot be read (see the map)" : null;

    /// <summary>
    /// A stated area as hectares. The schema gives no unit; the implementations we know state square metres, so the
    /// page says that it reads them so.
    /// </summary>
    public static string Area(uint squareMetres) =>
        squareMetres == 0
            // The standard gives 0 no special meaning; some writers state it when the area is not known.
            ? "0 ha (stated; may mean not known)"
            : string.Create(CultureInfo.InvariantCulture, $"{squareMetres / 10_000.0:0.####} ha");

    private static TaskCard Card(IsoTask task, TimeSpan assumed, ValueMarks marks, IDdiDictionary? names)
    {
        var field = task.Partfield?.Target is { } partfield
            ? new Named(
                marks.Of(partfield, nameof(partfield.Area)) is { } area
                    ? $"{ModelTree.Name(partfield)} (area {ValueMarks.Describe(area)})"
                    : $"{ModelTree.Name(partfield)} ({Area(partfield.Area)})",
                partfield)
            : Name(task.Partfield);

        // A start that is missing or cannot be read holds the default (year 1), which would always come first.
        var times = task.Times.Where(t => t.Start != default).ToList();

        var workers = new List<Named>();
        if (Name(task.ResponsibleWorker) is { } responsible)
        {
            workers.Add(responsible with { Text = $"{responsible.Text} (responsible)" });
        }

        // A worker or device may be allocated several times, e.g. once per working period: list each once.
        var workerKeys = new HashSet<object>();
        if (Key(task.ResponsibleWorker) is { } responsibleKey)
        {
            workerKeys.Add(responsibleKey);
        }

        foreach (var allocation in task.WorkerAllocations)
        {
            if (Name(allocation.Worker) is { } worker && Key(allocation.Worker) is { } key && workerKeys.Add(key))
            {
                workers.Add(worker);
            }
        }

        var devices = new List<Named>();
        var deviceKeys = new HashSet<object>();
        foreach (var allocation in task.DeviceAllocations)
        {
            if (deviceKeys.Add(Key(allocation.Device) ?? allocation.ClientName))
            {
                devices.Add(Name(allocation.Device) ?? new Named($"Device with client NAME {allocation.ClientName}"));
            }
        }

        // Several allocations of one product are usual, e.g. a filling and an emptying: each is listed with its mode.
        var products = new List<Named>();
        foreach (var allocation in task.ProductAllocations)
        {
            if (Name(allocation.Product) is not { } product)
            {
                continue;
            }

            var details = new List<string>();
            if (allocation.TransferMode is { } mode)
            {
                details.Add(ModelTree.EnumText(mode).ToLowerInvariant());
            }

            if (allocation.QuantityDdi is { } ddi && allocation.QuantityValue is { } quantity)
            {
                details.Add($"{ValueText.Ddi(ddi, names)} = {ValueScale.Of(allocation.ValuePresentation?.Target, ddi, names).Marked(quantity)}");
            }

            products.Add(details.Count == 0 ? product : product with { Text = $"{product.Text}: {string.Join(", ", details)}" });
        }

        var planned = Planned(times, assumed);
        var started = times.Where(t => t.Type == IsoTimeType.Effective).MinBy(t => Instant(t.Start, assumed));
        var zones = Zones(task, names);
        return new TaskCard(
            task,
            ModelTree.Name(task),
            task.Id?.ToString(),
            ModelTree.EnumText(task.Status),
            field,
            Name(task.Farm),
            Name(task.Customer),
            planned is null ? null : Format(planned.Start),
            planned is null ? null : Instant(planned.Start, assumed),
            Worked(times, assumed),
            started is null ? null : Format(started.Start),
            started is null ? null : Instant(started.Start, assumed),
            [.. zones.Select(z => $"{z.Zone}: {z.Value}")],
            products,
            workers,
            devices,
            task.Grids.Count,
            task.TimeLogs.Count,
            task.Times.Count - times.Count,
            zones,
            Progress(task.Status, planned, times, assumed));
    }

    // The status as a line of steps, each with the time the task reached it, if its times say so.
    private static TaskProgress? Progress(IsoTaskStatus status, IsoTime? planned, List<IsoTime> times, TimeSpan assumed)
    {
        var periods = times.Where(t => t.Type == IsoTimeType.Effective).ToList();
        var plannedAt = planned is null ? null : Format(planned.Start);
        var started = periods.Count == 0 ? null : Format(periods.MinBy(t => Instant(t.Start, assumed))!.Start);
        // The end, or for a paused task when it paused, only if every period states its stop, as for the worked period.
        var ended = periods.Count > 0 && periods.All(p => p.Stop is not null)
            ? Format(periods.Select(p => p.Stop!.Value).MaxBy(t => Instant(t, assumed)))
            : null;
        return status switch
        {
            IsoTaskStatus.Planned => new(
                [new("Planned", StepState.Current, plannedAt), new("Running", StepState.Ahead, null), new("Completed", StepState.Ahead, null)], null),
            IsoTaskStatus.Running => new(
                [new("Planned", StepState.Done, plannedAt), new("Running", StepState.Current, started), new("Completed", StepState.Ahead, null)], null),
            IsoTaskStatus.Paused => new(
                [new("Planned", StepState.Done, plannedAt), new("Paused", StepState.Paused, ended), new("Completed", StepState.Ahead, null)], null),
            IsoTaskStatus.Completed => new(
                [new("Planned", StepState.Done, plannedAt), new("Running", StepState.Done, started), new("Completed", StepState.Current, ended)], null),
            // Running only if it was worked on.
            IsoTaskStatus.Canceled => new(
                periods.Count > 0
                    ? [new("Planned", StepState.Done, plannedAt), new("Running", StepState.Done, started), new("Canceled", StepState.Canceled, null)]
                    : [new("Planned", StepState.Done, plannedAt), new("Canceled", StepState.Canceled, null)],
                null),
            IsoTaskStatus.Template => new([], "A template for creating new tasks"),
            _ => null,
        };
    }

    // Each value a treatment zone sets: the default zone first, then the others by code.
    private static List<ZoneRate> Zones(IsoTask task, IDdiDictionary? names)
    {
        // The zones a type 2 grid takes as its template: they say what each cell holds, the cells hold the values. A
        // template value of 0, which implementations read alike, is neither shown nor measured; implementations differ
        // on other values, so those are shown as they are. A zone the task also applies as its default, where the
        // position is lost or out of the field, applies its 0 there, so it is shown.
        var perCell = task.Grids.Where(g => g.Type == IsoGridType.Type2 && g.TreatmentZoneCode is not null)
            .Select(g => g.TreatmentZoneCode!.Value).ToHashSet();
        perCell.ExceptWith(new[] { task.DefaultTreatmentZoneCode, task.PositionLostTreatmentZoneCode, task.OutOfFieldTreatmentZoneCode }
            .OfType<byte>());
        bool PerCell(IsoTreatmentZone zone, IsoProcessDataVariable variable) => variable.Value == 0 && perCell.Contains(zone.Code);

        // The largest value of each DDI, which the bars of that DDI are measured against.
        var largest = new Dictionary<ushort, (long Most, int Count)>();
        foreach (var variable in task.TreatmentZones.SelectMany(z => z.ProcessDataVariables.Where(v => !PerCell(z, v))))
        {
            var (most, count) = largest.GetValueOrDefault(variable.Ddi.Value);
            largest[variable.Ddi.Value] = (Math.Max(most, variable.Value), count + 1);
        }

        var rates = new List<ZoneRate>();
        foreach (var zone in task.TreatmentZones.OrderBy(z => z.Code != task.DefaultTreatmentZoneCode).ThenBy(z => z.Code))
        {
            // What the task uses the zone for (TSK.H, TSK.I, TSK.J), if anything.
            var uses = new List<string>(3);
            if (zone.Code == task.DefaultTreatmentZoneCode)
            {
                uses.Add("default");
            }

            if (zone.Code == task.PositionLostTreatmentZoneCode)
            {
                uses.Add("position lost");
            }

            if (zone.Code == task.OutOfFieldTreatmentZoneCode)
            {
                uses.Add("out of field");
            }

            var label = string.Create(CultureInfo.InvariantCulture, $"Zone {zone.Code}")
                + (string.IsNullOrWhiteSpace(zone.Designator) ? "" : $" {zone.Designator}")
                + (uses.Count == 0 ? "" : $" ({string.Join(", ", uses)})");
            foreach (var variable in zone.ProcessDataVariables)
            {
                var product = Name(variable.Product) is { } p ? $"{p.Text}, " : "";
                if (PerCell(zone, variable))
                {
                    rates.Add(new ZoneRate(zone.Code, label, $"{product}{ValueText.Ddi(variable.Ddi, names)}, one value per cell of the grid", null));
                    continue;
                }

                var (most, count) = largest[variable.Ddi.Value];
                rates.Add(new ZoneRate(
                    zone.Code,
                    label,
                    $"{product}{ValueText.Quantity(variable, variable.Value, names)}",
                    count < 2 ? null : variable.Value > 0 && most > 0 ? variable.Value / (double)most : 0));
            }
        }

        return rates;
    }

    private static IsoTime? Planned(List<IsoTime> times, TimeSpan assumed) =>
        times.Where(t => t.Type == IsoTimeType.Planned).MinBy(t => Instant(t.Start, assumed));

    // The effective times: from the first start to the last stop, if every period states its stop. Otherwise the
    // stated durations: the standard does not say that start plus duration is the stop (a duration may leave out
    // pauses), so no end is computed from them.
    private static string? Worked(List<IsoTime> times, TimeSpan assumed)
    {
        var periods = times.Where(t => t.Type == IsoTimeType.Effective).ToList();
        if (periods.Count == 0)
        {
            return null;
        }

        var first = periods.MinBy(t => Instant(t.Start, assumed))!.Start;
        string text;
        if (periods.All(p => p.Stop is not null))
        {
            text = $"{Format(first)} to {Format(periods.Select(p => p.Stop!.Value).MaxBy(t => Instant(t, assumed)))}";
        }
        else if (periods.All(p => p.Duration is not null))
        {
            var total = periods.Aggregate(TimeSpan.Zero, (sum, p) => sum + p.Duration!.Value);
            text = $"from {Format(first)}, stated duration {Duration(total)}";
        }
        else
        {
            text = $"from {Format(first)}, not every period states its stop or duration";
        }

        return periods.Count == 1 ? text : string.Create(CultureInfo.InvariantCulture, $"{text}, in {periods.Count} periods");
    }

    private static string Duration(TimeSpan duration) =>
        duration.Seconds == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{(long)duration.TotalHours} h {duration.Minutes:00} min")
            : string.Create(CultureInfo.InvariantCulture, $"{(long)duration.TotalHours} h {duration.Minutes:00} min {duration.Seconds:00} s");

    // For ordering, times without an offset are read with the offset the set's times state most often (on a tie, the
    // one stated first): one export usually comes from one writer and one clock. Without any stated offset the choice
    // does not matter, as all times are then compared as written. A missing or unreadable time states no offset, as it
    // holds the default.
    private static TimeSpan AssumedOffset(TaskDataSet set) =>
        set.TaskData.Tasks
            .SelectMany(t => t.Times)
            .SelectMany(t => new[] { t.Start.Offset, t.Stop?.Offset })
            .OfType<TimeSpan>()
            .GroupBy(o => o)
            .MaxBy(g => g.Count())?.Key ?? TimeSpan.Zero;

    // The point in time as ticks in UTC, ordered as ToDateTimeOffset(assumed) would be. Plain arithmetic, because
    // ToDateTimeOffset throws for a time before year 1 in UTC, which a file can state, e.g. 0001-01-01T00:30.
    private static long Instant(IsoDateTime time, TimeSpan assumed) => time.Value.Ticks - (time.Offset ?? assumed).Ticks;

    // As written, with the offset the file states, if any.
    private static string Format(IsoDateTime time)
    {
        var text = time.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        return time.Offset switch
        {
            null => text,
            { } offset when offset == TimeSpan.Zero => text + " UTC",
            { } offset => text + " UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
        };
    }

    // What identifies a referenced element: the element, or for an unresolved reference its ID.
    private static object? Key<T>(Ref<T>? reference)
        where T : IsoElement =>
        reference is null ? null : (object?)reference.Target ?? reference.Id?.ToString();

    private static Named? Name<T>(Ref<T>? reference)
        where T : IsoElement =>
        reference switch
        {
            null => null,
            { Target: { } target } => new Named(ModelTree.Name(target), ModelTree.Shows(target) ? target : null),
            _ => new Named($"{reference} (not found)"),
        };
}
