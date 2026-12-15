using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TaskTableTests
{
    private static readonly (int, int, int) None = (0, 0, 0);

    [Fact]
    public void Keeps_the_order_of_the_file_until_a_column_is_chosen()
    {
        TaskCard[] cards = [Card("b"), Card("a"), Card("c")];

        Assert.Equal(["b", "a", "c"], Titles(TaskTable.Sort(cards, null, descending: false, _ => None)));
    }

    [Fact]
    public void Sorts_by_name_either_way_ignoring_case()
    {
        TaskCard[] cards = [Card("beta"), Card("Alpha"), Card("gamma")];

        Assert.Equal(["Alpha", "beta", "gamma"], Titles(TaskTable.Sort(cards, TaskColumn.Name, descending: false, _ => None)));
        Assert.Equal(["gamma", "beta", "Alpha"], Titles(TaskTable.Sort(cards, TaskColumn.Name, descending: true, _ => None)));
    }

    [Fact]
    public void Sorts_planned_starts_by_time_not_text_and_puts_tasks_without_one_last_either_way()
    {
        // 08:00 at UTC+01:00 is 07:00 UTC: before 07:30 UTC, although its text sorts after.
        var early = Card("early", planned: ("2027-03-15 08:00 UTC+01:00", new DateTime(2027, 3, 15, 7, 0, 0).Ticks));
        var later = Card("later", planned: ("2027-03-15 07:30 UTC", new DateTime(2027, 3, 15, 7, 30, 0).Ticks));
        TaskCard[] cards = [Card("none"), later, early];

        Assert.Equal(["early", "later", "none"], Titles(TaskTable.Sort(cards, TaskColumn.Planned, descending: false, _ => None)));
        Assert.Equal(["later", "early", "none"], Titles(TaskTable.Sort(cards, TaskColumn.Planned, descending: true, _ => None)));
    }

    [Fact]
    public void Sorts_numbers_in_names_by_their_value()
    {
        TaskCard[] cards = [Card("Task 10"), Card("Task 2"), Card("Task 1")];

        Assert.Equal(["Task 1", "Task 2", "Task 10"], Titles(TaskTable.Sort(cards, TaskColumn.Name, descending: false, _ => None)));
    }

    [Fact]
    public void Sorts_status_in_the_order_of_a_task_s_life_then_templates_then_undefined_ones()
    {
        TaskCard[] cards =
        [
            Card("odd", (IsoTaskStatus)9),
            Card("template", IsoTaskStatus.Template),
            Card("cancelled", IsoTaskStatus.Canceled),
            Card("done", IsoTaskStatus.Completed),
            Card("new", IsoTaskStatus.Planned),
            Card("on", IsoTaskStatus.Running),
        ];

        Assert.Equal(
            ["new", "on", "done", "cancelled", "template", "odd"],
            Titles(TaskTable.Sort(cards, TaskColumn.Status, descending: false, _ => None)));
    }

    [Fact]
    public void Sorts_problems_by_errors_then_warnings_and_keeps_the_file_order_of_equals()
    {
        TaskCard[] cards = [Card("clean"), Card("warned"), Card("broken"), Card("also clean")];
        var found = new Dictionary<string, (int, int, int)>
        {
            ["warned"] = (0, 3, 0),
            ["broken"] = (1, 0, 0),
        };

        Assert.Equal(
            ["broken", "warned", "clean", "also clean"],
            Titles(TaskTable.Sort(cards, TaskColumn.Problems, descending: true, c => found.GetValueOrDefault(c.Title))));
    }

    [Fact]
    public void Names_the_data_a_task_has()
    {
        Assert.Null(TaskTable.Data(Card("none")));
        Assert.Equal("Grid, TimeLog", TaskTable.Data(Card("both") with { Grids = 1, TimeLogs = 1 }));
        Assert.Equal("2 Grids, 2 TimeLogs", TaskTable.Data(Card("many") with { Grids = 2, TimeLogs = 2 }));
    }

    private static string[] Titles(IEnumerable<TaskCard> cards) => [.. cards.Select(c => c.Title)];

    private static TaskCard Card(string title, IsoTaskStatus status = IsoTaskStatus.Planned, (string Text, long At)? planned = null) =>
        new(
            new IsoTask { Status = status },
            title,
            null,
            status.ToString(),
            null,
            null,
            null,
            planned?.Text,
            planned?.At,
            null,
            [],
            [],
            [],
            [],
            0,
            0,
            0,
            [],
            null);
}
