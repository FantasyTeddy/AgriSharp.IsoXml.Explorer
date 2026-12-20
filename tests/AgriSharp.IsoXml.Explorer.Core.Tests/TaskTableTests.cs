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

        Assert.Equal(["early", "later", "none"], Titles(TaskTable.Sort(cards, TaskColumn.When, descending: false, _ => None)));
        Assert.Equal(["later", "early", "none"], Titles(TaskTable.Sort(cards, TaskColumn.When, descending: true, _ => None)));
    }

    [Fact]
    public void Shows_and_sorts_when_a_task_was_worked_else_when_it_is_planned()
    {
        // Worked late, though planned first: the work counts.
        var worked = Card("worked", planned: ("2027-03-15 06:00 UTC", new DateTime(2027, 3, 15, 6, 0, 0).Ticks)) with
        {
            Worked = new WorkedSpan("15 Mar 2027, 09:00–10:00", "UTC", null, 1),
            WorkedFrom = "2027-03-15 09:00 UTC",
            WorkedAt = new DateTime(2027, 3, 15, 9, 0, 0).Ticks,
        };
        var planned = Card("planned", planned: ("2027-03-15 08:00 UTC", new DateTime(2027, 3, 15, 8, 0, 0).Ticks));

        Assert.Equal("Worked 2027-03-15 09:00 UTC", TaskTable.When(worked));
        Assert.Equal("Planned 2027-03-15 08:00 UTC", TaskTable.When(planned));
        Assert.Null(TaskTable.When(Card("none")));
        Assert.Equal(["planned", "worked"], Titles(TaskTable.Sort([worked, planned], TaskColumn.When, descending: false, _ => None)));
    }

    [Fact]
    public void Shows_the_task_s_farm_else_its_partfield_s_and_notes_a_partfield_on_another_farm()
    {
        var hillside = new IsoFarm { Designator = "Hillside" };
        var river = new IsoFarm { Designator = "River" };
        var meadow = new IsoPartfield { Designator = "Meadow", Farm = river };

        Assert.Equal(new FarmCell("River", "Meadow", null), TaskTable.Farm(Card("via", task: new IsoTask { Partfield = meadow })));
        Assert.Equal(
            new FarmCell("Hillside", null, "River"),
            TaskTable.Farm(Card("differs", task: new IsoTask { Partfield = meadow, Farm = hillside }) with { Farm = new Named("Hillside", hillside) }));
        Assert.Equal(
            new FarmCell("River", null, null),
            TaskTable.Farm(Card("same", task: new IsoTask { Partfield = meadow, Farm = river }) with { Farm = new Named("River", river) }));
        Assert.Null(TaskTable.Farm(Card("none")));

        // Sorted by what the cell shows, the partfield's farm included.
        var via = Card("via", task: new IsoTask { Partfield = meadow });
        var own = Card("own", task: new IsoTask { Farm = hillside }) with { Farm = new Named("Hillside", hillside) };
        Assert.Equal(["own", "via", "none"], Titles(TaskTable.Sort([Card("none"), via, own], TaskColumn.Farm, descending: false, _ => None)));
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

    private static TaskCard Card(
        string title, IsoTaskStatus status = IsoTaskStatus.Planned, (string Text, long At)? planned = null, IsoTask? task = null) =>
        new(
            task ?? new IsoTask { Status = status },
            title,
            null,
            status.ToString(),
            null,
            null,
            null,
            null,
            planned?.Text,
            planned?.At,
            null,
            null,
            null,
            null,
            [],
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
