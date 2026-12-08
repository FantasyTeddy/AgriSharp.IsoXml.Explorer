using System.Globalization;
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
/// <param name="Worked">When it was worked on, as a period.</param>
/// <param name="Rates">The values its treatment zones set, one line each.</param>
/// <param name="Products">The products allocated to it.</param>
/// <param name="Workers">The responsible worker and the allocated ones.</param>
/// <param name="Devices">The allocated devices.</param>
/// <param name="Grids">How many grids (e.g. a prescription map) it has.</param>
/// <param name="TimeLogs">How many TimeLogs (recorded data) it has.</param>
public sealed record TaskCard(
    IsoTask Task,
    string Title,
    string? Id,
    string Status,
    Named? Field,
    Named? Farm,
    Named? Customer,
    string? Planned,
    string? Worked,
    IReadOnlyList<string> Rates,
    IReadOnlyList<Named> Products,
    IReadOnlyList<Named> Workers,
    IReadOnlyList<Named> Devices,
    int Grids,
    int TimeLogs);

/// <summary>A partfield with what it belongs to and the tasks for it.</summary>
/// <param name="Partfield">The partfield.</param>
/// <param name="Title">Its name, or its ID if it has none.</param>
/// <param name="Area">Its stated area in hectares (see <see cref="TaskOverview.Area"/>).</param>
/// <param name="Field">The field it is part of (PFD.I), itself a partfield.</param>
/// <param name="Farm">The farm.</param>
/// <param name="Customer">The customer.</param>
/// <param name="Tasks">The tasks that refer to it.</param>
public sealed record FieldRow(
    IsoPartfield Partfield, string Title, string Area, Named? Field, Named? Farm, Named? Customer, IReadOnlyList<IsoTask> Tasks);

/// <summary>The tasks and fields of a set, described for reading rather than as elements.</summary>
public static class TaskOverview
{
    /// <summary>The tasks, in the order of the set.</summary>
    public static IReadOnlyList<TaskCard> Tasks(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return [.. set.TaskData.Tasks.Select(Card)];
    }

    /// <summary>The partfields, in the order of the set, each with the tasks that refer to it.</summary>
    public static IReadOnlyList<FieldRow> Fields(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        // Once for all partfields: a large set may have thousands of each.
        var tasks = set.TaskData.Tasks
            .Where(t => t.Partfield?.Target is not null)
            .ToLookup(t => (object)t.Partfield!.Target!, ReferenceEqualityComparer.Instance);
        return
        [
            .. set.TaskData.Partfields.Select(p => new FieldRow(
                p,
                ModelTree.Name(p),
                Area(p.Area),
                Name(p.Field),
                Name(p.Farm),
                Name(p.Customer),
                [.. tasks[p]])),
        ];
    }

    /// <summary>
    /// A stated area as hectares. The schema gives no unit; the implementations we know state square metres, so the
    /// page says that it reads them so.
    /// </summary>
    public static string Area(uint squareMetres) =>
        squareMetres == 0
            // The standard gives 0 no special meaning; some writers state it when the area is not known.
            ? "0 ha (stated; may mean not known)"
            : string.Create(CultureInfo.InvariantCulture, $"{squareMetres / 10_000.0:0.####} ha");

    private static TaskCard Card(IsoTask task)
    {
        var field = task.Partfield?.Target is { } partfield
            ? new Named($"{ModelTree.Name(partfield)} ({Area(partfield.Area)})", partfield)
            : Name(task.Partfield);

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
                details.Add(Quantity(ddi, quantity));
            }

            products.Add(details.Count == 0 ? product : product with { Text = $"{product.Text}: {string.Join(", ", details)}" });
        }

        return new TaskCard(
            task,
            string.IsNullOrWhiteSpace(task.Designator) ? task.Id?.ToString() ?? "Task without a name" : task.Designator,
            task.Id?.ToString(),
            ModelTree.EnumText(task.Status),
            field,
            Name(task.Farm),
            Name(task.Customer),
            Planned(task),
            Worked(task),
            Rates(task),
            products,
            workers,
            devices,
            task.Grids.Count,
            task.TimeLogs.Count);
    }

    // Each value a treatment zone sets: the default zone first, then the others by code.
    private static List<string> Rates(IsoTask task)
    {
        var lines = new List<string>();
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
                lines.Add($"{label}: {product}{Quantity(variable.Ddi, variable.Value)}");
            }
        }

        return lines;
    }

    // Without a DDI dictionary the meaning and unit of a value are not known here: show the DDI and the raw value. The
    // file writes DDIs in hexadecimal; isobus.net lists them by decimal number.
    private static string Quantity(IsoDdi ddi, int value) =>
        string.Create(CultureInfo.InvariantCulture, $"DDI {ddi.Value} (hex {ddi}) = {value}");

    private static string? Planned(IsoTask task) =>
        task.Times.Where(t => t.Type == IsoTimeType.Planned).MinBy(t => Instant(t.Start)) is { } planned ? Format(planned.Start) : null;

    // The effective times: from the first start to the last stop, if every period states its stop. Otherwise the
    // stated durations: the standard does not say that start plus duration is the stop (a duration may leave out
    // pauses), so no end is computed from them.
    private static string? Worked(IsoTask task)
    {
        var periods = task.Times.Where(t => t.Type == IsoTimeType.Effective).ToList();
        if (periods.Count == 0)
        {
            return null;
        }

        var first = periods.MinBy(t => Instant(t.Start))!.Start;
        string text;
        if (periods.All(p => p.Stop is not null))
        {
            text = $"{Format(first)} to {Format(periods.Select(p => p.Stop!.Value).MaxBy(Instant))}";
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

    // For ordering: a time with an offset as UTC; one without as written.
    private static DateTime Instant(IsoDateTime time) =>
        time.Offset is { } offset ? DateTime.SpecifyKind(time.Value, DateTimeKind.Unspecified) - offset : time.Value;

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
