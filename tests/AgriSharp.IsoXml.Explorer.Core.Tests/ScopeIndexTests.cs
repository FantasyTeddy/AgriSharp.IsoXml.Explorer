using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ScopeIndexTests
{
    [Fact]
    public async Task A_partfield_takes_its_tasks_their_devices_and_their_files()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var meadow = Partfield(set, "Meadow");

        var contents = ScopeIndex.Build(set).Of(meadow);

        Assert.Equal([new ScopedTask(Task(set, "Mowing"), ScopeLink.Direct, null)], contents.Tasks);
        Assert.Equal([meadow], contents.Partfields);
        Assert.Equal([Device(set, "Tractor")], contents.Devices);
        Assert.Equal(
            ["PFD00001.XML", "TASKDATA.XML", "TLG00002.BIN", "TLG00002.XML"],
            contents.Files.Order(StringComparer.Ordinal));

        // A partfield without tasks still takes itself, e.g. for the map.
        var west = Partfield(set, "West field");
        var empty = ScopeIndex.Build(set).Of(west);
        Assert.Empty(empty.Tasks);
        Assert.Equal([west], empty.Partfields);
        Assert.Empty(empty.Devices);
        Assert.Equal(["PFD00001.XML"], empty.Files);
    }

    [Fact]
    public async Task A_farm_takes_the_tasks_on_its_partfields_also_if_they_do_not_name_it()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var mowing = Task(set, "Mowing");
        var river = Farm(set, "River Farm");
        mowing.Farm = null;

        var contents = ScopeIndex.Build(set).Of(river);

        Assert.Equal([new ScopedTask(mowing, ScopeLink.ThroughPartfield, Partfield(set, "Meadow"))], contents.Tasks);
        Assert.Equal([Partfield(set, "Meadow")], contents.Partfields);
    }

    [Fact]
    public async Task A_task_naming_another_farm_than_its_partfield_relates_to_both()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var mowing = Task(set, "Mowing");
        var hillside = Farm(set, "Hillside Farm");
        mowing.Farm = hillside;
        var index = ScopeIndex.Build(set);

        Assert.Equal(
            ["Spring fertilizing", "Mowing", "Top dressing", "Wheat harvest"],
            index.Of(hillside).Tasks.Select(t => t.Task.Designator));
        Assert.Equal(ScopeLink.Direct, index.Of(hillside).Tasks[1].Link);
        Assert.Equal(
            [new ScopedTask(mowing, ScopeLink.ThroughPartfield, Partfield(set, "Meadow"))],
            index.Of(Farm(set, "River Farm")).Tasks);
    }

    [Fact]
    public async Task A_customer_takes_tasks_through_their_farm_and_partfield()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var mowing = Task(set, "Mowing");
        var meadow = Partfield(set, "Meadow");
        var brook = set.TaskData.Customers.Single(c => ModelTree.Name(c) == "Brook Agriculture");

        // Only the farm names the customer, which the task names.
        mowing.Customer = null;
        meadow.Customer = null;
        Assert.Equal(
            [new ScopedTask(mowing, ScopeLink.ThroughFarm, Farm(set, "River Farm"))],
            ScopeIndex.Build(set).Of(brook).Tasks);

        // A customer also takes the partfields of its farms.
        Assert.Equal([meadow], ScopeIndex.Build(set).Of(brook).Partfields);

        // Only the partfield's farm names it.
        mowing.Farm = null;
        Assert.Equal(
            [new ScopedTask(mowing, ScopeLink.ThroughFarm, Farm(set, "River Farm"))],
            ScopeIndex.Build(set).Of(brook).Tasks);

        // The more direct link wins: here the partfield names it.
        meadow.Customer = brook;
        Assert.Equal([new ScopedTask(mowing, ScopeLink.ThroughPartfield, meadow)], ScopeIndex.Build(set).Of(brook).Tasks);
    }

    [Fact]
    public async Task A_product_takes_the_tasks_that_use_it_or_a_mix_of_it()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var products = set.TaskData.Products;
        var nitrogen = products.Single(p => p.Designator == "Nitrogen fertilizer");
        var water = products.Single(p => p.Designator == "Water");
        var solution = products.Single(p => p.Designator == "Nitrogen solution");
        var index = ScopeIndex.Build(set);

        // Allocated to fertilizing and the value of its zones; a component of the mix top dressing applies.
        Assert.Equal(
            [
                new ScopedTask(Task(set, "Spring fertilizing"), ScopeLink.Direct, null),
                new ScopedTask(Task(set, "Top dressing"), ScopeLink.ThroughMix, solution),
            ],
            index.Of(nitrogen).Tasks);
        Assert.Equal([new ScopedTask(Task(set, "Top dressing"), ScopeLink.ThroughMix, solution)], index.Of(water).Tasks);
        Assert.Equal([new ScopedTask(Task(set, "Top dressing"), ScopeLink.Direct, null)], index.Of(solution).Tasks);

        // Used directly as well as in the mix: the direct link wins.
        var topDressing = Task(set, "Top dressing");
        topDressing.ProductAllocations.Add(new IsoProductAllocation { Product = water });
        Assert.Equal([new ScopedTask(topDressing, ScopeLink.Direct, null)], ScopeIndex.Build(set).Of(water).Tasks);

        // A product in a nested process data variable of a zone.
        var seed = products.Single(p => p.Designator == "Wheat seed");
        var spraying = Task(set, "Spraying");
        var zone = new IsoTreatmentZone { Code = 1 };
        var outer = new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 0 };
        outer.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 0, Product = seed });
        zone.ProcessDataVariables.Add(outer);
        spraying.TreatmentZones.Add(zone);
        Assert.Equal([new ScopedTask(spraying, ScopeLink.Direct, null)], ScopeIndex.Build(set).Of(seed).Tasks);
    }

    [Fact]
    public async Task A_device_takes_the_tasks_that_allocate_connect_or_log_it()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var tractor = Device(set, "Tractor");
        var sprayer = Device(set, "Sprayer");
        var mowing = Task(set, "Mowing");

        var allocated = ScopeIndex.Build(set);
        Assert.Equal([Task(set, "Spring fertilizing"), mowing], allocated.Of(tractor).Tasks.Select(t => t.Task));
        // Its own devices only: not the sprayer, which the tractor's tasks also use.
        Assert.Equal([tractor], allocated.Of(tractor).Devices);
        // The devices follow the tasks: fertilizing uses both, in the order of the set.
        Assert.Equal([sprayer, tractor], allocated.Of(Task(set, "Spring fertilizing")).Devices);

        // Without its allocation, mowing still relates to the tractor through its TimeLog.
        mowing.DeviceAllocations.Clear();
        Assert.DoesNotContain(mowing, ScopeIndex.Build(set).Of(tractor).Tasks.Select(t => t.Task));
        var logged = await ScopeIndex.LoggedDevicesAsync(set, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([tractor], logged[mowing]);
        Assert.Contains(new ScopedTask(mowing, ScopeLink.Direct, null), ScopeIndex.Build(set, logged).Of(tractor).Tasks);
        Assert.False(logged.ContainsKey(Task(set, "Spraying")));

        // The tasks whose TimeLogs log a device, whether they allocate it or not; none before the TimeLogs are read.
        Assert.Equal([mowing], ScopeIndex.Build(set, logged).LoggedBy(tractor));
        Assert.Equal([Task(set, "Spring fertilizing")], ScopeIndex.Build(set, logged).LoggedBy(sprayer));
        Assert.Empty(ScopeIndex.Build(set).LoggedBy(tractor));

        // A device takes the files of its tasks and its own.
        Assert.Equal(
            ["GRD00001.BIN", "PFD00001.XML", "TASKDATA.XML", "TLG00001.BIN", "TLG00001.XML", "TLG00002.BIN", "TLG00002.XML"],
            ScopeIndex.Build(set, logged).Of(tractor).Files.Order(StringComparer.Ordinal));

        // Without its binary file a TimeLog's header still counts; without its header the TimeLog adds no devices.
        Assert.True(set.Files.Remove("TLG00002.BIN"));
        Assert.Equal([tractor], (await ScopeIndex.LoggedDevicesAsync(set, TimeSpan.FromTicks(1), TestContext.Current.CancellationToken))[mowing]);
        Assert.True(set.Files.Remove("TLG00002.XML"));
        Assert.False((await ScopeIndex.LoggedDevicesAsync(set, TimeSpan.FromTicks(1), TestContext.Current.CancellationToken)).ContainsKey(mowing));
    }

    [Fact]
    public async Task A_connected_device_relates_to_its_task()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var sprayer = Device(set, "Sprayer");
        var fertilizing = Task(set, "Spring fertilizing");

        // The example connects the sprayer to the tractor: without its allocation, the connection relates it.
        Assert.True(fertilizing.DeviceAllocations.Remove(fertilizing.DeviceAllocations.Single(a => ReferenceEquals(a.Device?.Target, sprayer))));
        Assert.Equal([new ScopedTask(fertilizing, ScopeLink.Direct, null)], ScopeIndex.Build(set).Of(sprayer).Tasks);
    }

    [Fact]
    public async Task A_worker_takes_the_tasks_it_is_responsible_for_or_allocated_to()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var taylor = set.TaskData.Workers.Single(w => ModelTree.Name(w) == "Robin Taylor");
        var other = set.TaskData.Workers.Single(w => !ReferenceEquals(w, taylor));
        var spraying = Task(set, "Spraying");
        spraying.WorkerAllocations.Add(new IsoWorkerAllocation { Worker = other });
        var index = ScopeIndex.Build(set);

        Assert.Equal(
            ["Spring fertilizing", "Mowing", "Top dressing", "Wheat harvest"],
            index.Of(taylor).Tasks.Select(t => t.Task.Designator));
        Assert.Equal([new ScopedTask(spraying, ScopeLink.Direct, null)], index.Of(other).Tasks);

        // A task without a partfield brings none.
        Assert.Empty(index.Of(other).Partfields);
        Assert.Equal(["TASKDATA.XML"], index.Of(other).Files);
    }

    [Fact]
    public async Task Covers_the_scope_and_the_elements_related_to_it()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var contents = ScopeIndex.Build(set).Of(Partfield(set, "Meadow"));

        Assert.True(contents.Covers(Partfield(set, "Meadow")));
        Assert.True(contents.Covers(Task(set, "Mowing")));
        Assert.True(contents.Covers(Device(set, "Tractor")));
        Assert.False(contents.Covers(Task(set, "Spring fertilizing")));
        Assert.False(contents.Covers(Device(set, "Sprayer")));
        Assert.False(contents.Covers(Farm(set, "River Farm")));
    }

    private static IsoPartfield Partfield(TaskDataSet set, string name) => set.TaskData.Partfields.Single(p => p.Designator == name);

    private static IsoTask Task(TaskDataSet set, string name) => set.TaskData.Tasks.Single(t => t.Designator == name);

    private static IsoDevice Device(TaskDataSet set, string name) => set.TaskData.Devices.Single(d => d.Designator == name);

    private static IsoFarm Farm(TaskDataSet set, string name) => set.TaskData.Farms.Single(f => f.Designator == name);
}
