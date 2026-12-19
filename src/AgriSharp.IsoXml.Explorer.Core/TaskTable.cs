using System.Globalization;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A column of the table of tasks, which it can be sorted by.</summary>
public enum TaskColumn
{
    Name,
    Status,
    Partfield,
    Farm,
    When,
    Data,
    Problems,
}

/// <summary>A task's farm as the table shows it.</summary>
/// <param name="Text">The farm's name.</param>
/// <param name="Via">
/// The partfield's name if the task names no farm and this is its partfield's, which the table marks as such.
/// </param>
/// <param name="PartfieldFarm">The name of its partfield's farm if that is another than the one the task names.</param>
public sealed record FarmCell(string Text, string? Via, string? PartfieldFarm);

/// <summary>The table of tasks: one row per task, sorted by a column.</summary>
public static class TaskTable
{
    /// <summary>The column's heading.</summary>
    public static string Label(TaskColumn column) => column.ToString();

    /// <summary>The partfield's name, without the area the task's facts add.</summary>
    public static string? Partfield(TaskCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return card.Task.Partfield?.Target is { } partfield ? ModelTree.Name(partfield) : card.Field?.Text;
    }

    /// <summary>
    /// The farm: the one the task names, else its partfield's, marked as coming through it; <see langword="null"/> if
    /// neither names one. A partfield on another farm than the task's is noted.
    /// </summary>
    public static FarmCell? Farm(TaskCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var partfield = card.Task.Partfield?.Target;
        var partfieldFarm = partfield?.Farm?.Target;
        if (card.Farm is { } own)
        {
            var other = partfieldFarm is not null && card.Task.Farm?.Target is { } named && !ReferenceEquals(named, partfieldFarm)
                ? ModelTree.Name(partfieldFarm)
                : null;
            return new FarmCell(own.Text, null, other);
        }

        return partfieldFarm is not null ? new FarmCell(ModelTree.Name(partfieldFarm), ModelTree.Name(partfield!), null) : null;
    }

    /// <summary>
    /// When the work on the task started, else when it is planned to, e.g. "Planned 2027-03-15 08:00 UTC+01:00";
    /// <see langword="null"/> for neither. The details give the whole period.
    /// </summary>
    public static string? When(TaskCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return card.WorkedFrom is { } worked ? $"Worked {worked}" : card.Planned is { } planned ? $"Planned {planned}" : null;
    }

    /// <summary>What data the task has, e.g. "Grid, TimeLog" or "2 TimeLogs"; <see langword="null"/> for none.</summary>
    public static string? Data(TaskCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var parts = new List<string>();
        if (card.Grids > 0)
        {
            parts.Add(card.Grids == 1 ? "Grid" : Counts.Of(card.Grids, "Grid", "Grids"));
        }

        if (card.TimeLogs > 0)
        {
            parts.Add(card.TimeLogs == 1 ? "TimeLog" : Counts.Of(card.TimeLogs, "TimeLog", "TimeLogs"));
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>
    /// The tasks sorted by <paramref name="column"/>, or in the order of the file for none. Tasks without a value in the
    /// column come last in either direction; tasks with the same value keep the order of the file.
    /// </summary>
    /// <param name="cards">The tasks, in the order of the file.</param>
    /// <param name="column">The column to sort by, if any.</param>
    /// <param name="descending">Whether the largest or last value comes first.</param>
    /// <param name="problems">The number of errors, warnings and notes found for a task.</param>
    public static IReadOnlyList<TaskCard> Sort(
        IReadOnlyList<TaskCard> cards,
        TaskColumn? column,
        bool descending,
        Func<TaskCard, (int Errors, int Warnings, int Infos)> problems)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(problems);
        return column switch
        {
            null => cards,
            TaskColumn.Name => By(cards, c => c.Title, Text, descending),
            TaskColumn.Status => By(cards, c => (int?)Stage(c.Task.Status), Comparer<int?>.Default, descending),
            TaskColumn.Partfield => By(cards, Partfield, Text, descending),
            TaskColumn.Farm => By(cards, c => Farm(c)?.Text, Text, descending),
            TaskColumn.When => By(cards, c => c.WorkedAt ?? c.PlannedAt, Comparer<long?>.Default, descending),
            TaskColumn.Data => By(cards, Data, Text, descending),
            TaskColumn.Problems => By(cards, c => ((int, int, int)?)problems(c), Problems, descending),
            _ => throw new ArgumentOutOfRangeException(nameof(column), column, null),
        };
    }

    // Numbers within the text by their value: "Task 2" before "Task 10".
    private static readonly StringComparer Text =
        StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    // The order of a task's life: planned, running, paused, completed, cancelled; then templates, which are not worked,
    // then statuses the standard does not define, by their number.
    private static int Stage(IsoTaskStatus status) => status switch
    {
        IsoTaskStatus.Planned => 0,
        IsoTaskStatus.Running => 1,
        IsoTaskStatus.Paused => 2,
        IsoTaskStatus.Completed => 3,
        IsoTaskStatus.Canceled => 4,
        IsoTaskStatus.Template => 5,
        _ => 6 + (int)status,
    };

    // By errors, then warnings, then notes: descending puts the most errors first.
    private static readonly Comparer<(int, int, int)?> Problems = Comparer<(int, int, int)?>.Create((x, y) => x!.Value.CompareTo(y!.Value));

    private static List<TaskCard> By<T>(IReadOnlyList<TaskCard> cards, Func<TaskCard, T?> key, IComparer<T?> comparer, bool descending)
    {
        var with = cards.Where(c => key(c) is not null);
        var sorted = descending ? with.OrderByDescending(key, comparer) : with.OrderBy(key, comparer);
        return [.. sorted, .. cards.Where(c => key(c) is null)];
    }
}
