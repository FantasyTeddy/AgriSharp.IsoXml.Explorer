using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class NavigatorTreeTests
{
    [Fact]
    public async Task Shows_the_set_its_groups_and_the_partfields_and_tasks_at_first()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var tree = new NavigatorTree("example.zip", ModelTree.Groups(set));

        var items = tree.Items();

        Assert.Equal(
            [
                "example.zip",
                "Partfields", "North field", "South field", "Meadow", "West field", "Roadside field",
                "Tasks", "Spring fertilizing", "Mowing", "Spraying", "Top dressing", "Wheat harvest",
                "Devices", "Products", "Farms", "Customers", "Workers",
            ],
            items.Select(i => i.Label));
        Assert.Equal(1, items[0].Level);
        Assert.Equal([true, true, false, false, false, false, false], items.Where(i => i.Kind == NavigatorItemKind.Group).Select(i => i.Expanded));
        Assert.Equal(3, items.Single(i => i.Label == "Meadow").Level);
    }

    [Fact]
    public void Shows_long_groups_a_page_at_a_time_and_the_page_of_a_revealed_element()
    {
        var tasks = Enumerable.Range(1, 120).Select(i => (IsoElement)new IsoTask { Designator = $"Task {i}" }).ToList();
        var tree = new NavigatorTree("big", [new ModelGroup("TSK", "Tasks", tasks)]);

        var more = Assert.Single(tree.Items(), i => i.Kind == NavigatorItemKind.More);
        Assert.Equal(70, more.Count);
        // The set, the group, 50 tasks and the "more" row.
        Assert.Equal(53, tree.Items().Count);

        tree.ShowMore("TSK");
        Assert.Equal(20, Assert.Single(tree.Items(), i => i.Kind == NavigatorItemKind.More).Count);

        var other = new NavigatorTree("big", [new ModelGroup("TSK", "Tasks", tasks)]);
        Assert.Equal("e:TSK:110", other.Reveal(tasks[110]));
        Assert.Contains(other.Items(), i => ReferenceEquals(i.Element, tasks[110]));
        Assert.DoesNotContain(other.Items(), i => i.Kind == NavigatorItemKind.More);
    }

    [Fact]
    public async Task Searches_names_and_IDs_and_expands_the_groups_with_matches()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var tree = new NavigatorTree("example.zip", ModelTree.Groups(set));
        tree.Toggle("TSK");

        tree.Query = "spr";
        Assert.Equal(["example.zip", "Tasks", "Spring fertilizing", "Spraying", "Devices", "Sprayer"], tree.Items().Select(i => i.Label));
        Assert.Equal(3, tree.MatchCount);

        // While searching, groups stay expanded.
        tree.Toggle("TSK");
        Assert.True(tree.Items().Single(i => i.Label == "Tasks").Expanded);

        tree.Query = "pfd3";
        Assert.Equal(["example.zip", "Partfields", "Meadow"], tree.Items().Select(i => i.Label));

        // Without a search, the tasks are collapsed again, as they were.
        tree.Query = "";
        Assert.False(tree.Items().Single(i => i.Label == "Tasks").Expanded);
    }

    [Fact]
    public async Task Keeps_what_is_expanded_and_searched_for_another_revision()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var tree = new NavigatorTree("example.zip", ModelTree.Groups(set));
        tree.SetExpanded("DVC", true);
        tree.Query = "s";

        var next = new NavigatorTree("example.zip", ModelTree.Groups(set), tree);

        Assert.Equal("s", next.Query);
        next.Query = "";
        Assert.True(next.Items().Single(i => i.Label == "Devices").Expanded);
    }

    [Fact]
    public async Task Finds_the_parent_and_the_next_row_by_typed_letters()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var items = new NavigatorTree("example.zip", ModelTree.Groups(set)).Items();
        int Index(string label) => items.ToList().FindIndex(i => i.Label == label);

        Assert.Equal(Index("Tasks"), NavigatorTree.Parent(items, Index("Mowing")));
        Assert.Equal(0, NavigatorTree.Parent(items, Index("Tasks")));
        Assert.Equal(-1, NavigatorTree.Parent(items, 0));

        // The next name starting with the letter, going round; typed again, the one after; more letters narrow it.
        Assert.Equal(Index("South field"), NavigatorTree.Find(items, Index("North field"), "s"));
        Assert.Equal(Index("Spring fertilizing"), NavigatorTree.Find(items, Index("South field"), "ss"));
        Assert.Equal(Index("Spraying"), NavigatorTree.Find(items, Index("Spring fertilizing"), "spra"));
        Assert.Equal(Index("Customers"), NavigatorTree.Find(items, Index("Workers"), "c"));
        Assert.Equal(-1, NavigatorTree.Find(items, 0, "zz"));
    }
}
