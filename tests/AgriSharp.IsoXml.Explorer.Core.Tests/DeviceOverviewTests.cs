using System.Text;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class DeviceOverviewTests
{
    private const string Root = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Describes_a_device_with_the_tasks_that_use_it()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var root = set.TaskData;

        var cards = DeviceOverview.Devices(set);
        var card = cards[0];

        Assert.Same(root.Devices[0], card.Device);
        Assert.Equal("Sprayer", card.Title);
        Assert.Equal("DVC1", card.Id);
        Assert.Equal("EX-123", card.SerialNumber);
        Assert.Equal("1.0", card.SoftwareVersion);
        var name = Assert.Single(ModelTree.Details(set, card.Device).Fields, f => f.Name == nameof(IsoDevice.ClientName));
        Assert.Equal(("A00084000E2A9B12", "manufacturer code 113, device class 0, function 132, identity number 695058"), (name.Value, name.Note));
        Assert.Equal([new Named("Spring fertilizing", root.Tasks[0])], card.Tasks);
        Assert.Equal(6, card.Elements);
        // The tractor pulls the sprayer and mows alone; the combine harvests.
        Assert.Equal(["Sprayer", "Tractor", "Combine harvester"], cards.Select(c => c.Title));
        Assert.Equal([new Named("Spring fertilizing", root.Tasks[0]), new Named("Mowing", root.Tasks[1])], cards[1].Tasks);
        Assert.Equal([new Named("Wheat harvest", root.Tasks[4])], cards[2].Tasks);
    }

    [Fact]
    public async Task Sums_up_a_device_by_its_machine_its_elements_what_it_records_and_its_tasks()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var cards = DeviceOverview.Devices(set);
        var tasks = TaskOverview.Cards(set, set.TaskData.Tasks);

        var sprayer = DeviceOverview.Summary(set, cards[0], tasks.Take(1));
        Assert.Equal(new SummaryLine("Serial number EX-123", "software 1.0"), sprayer.Machine);
        // The working parts first; the function, the connector and the device element itself only in the total.
        Assert.Equal(new SummaryLine("2 sections, 1 bin", "1 function, 1 connector; 6 elements in all"), sprayer.Elements);
        Assert.Equal(new SummaryLine("3 process data", "1 logged by default"), sprayer.Records);
        Assert.Equal(["Spring fertilizing"], sprayer.Tasks.Select(t => t.Card.Title));

        // Without a working part the others lead.
        var tractor = DeviceOverview.Summary(set, cards[1], []);
        Assert.Equal(new SummaryLine("1 connector", "2 elements in all"), tractor.Elements);
        Assert.Empty(tractor.Tasks);
    }

    [Fact]
    public void Leaves_out_a_line_the_device_says_nothing_for()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var device = new IsoDevice { Id = new IsoId("DVC", 1), SoftwareVersion = "4.0" };
        set.TaskData.Devices.Add(device);

        var summary = DeviceOverview.Summary(set, DeviceOverview.Devices(set)[0], []);

        // Only the software: it leads the line.
        Assert.Equal(new SummaryLine("Software 4.0", null), summary.Machine);
        Assert.Null(summary.Elements);
        Assert.Null(summary.Records);
    }

    [Fact]
    public void Lists_a_task_once_that_allocates_and_connects_a_device()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var device = new IsoDevice { Id = new IsoId("DVC", 1), Designator = "Made-up device" };
        set.TaskData.Devices.Add(device);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Designator = "Made-up task" };
        task.DeviceAllocations.Add(new IsoDeviceAllocation { Device = device });
        task.DeviceAllocations.Add(new IsoDeviceAllocation { Device = device });
        task.Connections.Add(new IsoConnection { FirstDevice = device, SecondDevice = device });
        set.TaskData.Tasks.Add(task);

        Assert.Equal([new Named("Made-up task", task)], DeviceOverview.Devices(set)[0].Tasks);
        Assert.Equal([new Named("Made-up task", task)], DeviceOverview.Device(set, device).Tasks);
    }

    [Fact]
    public async Task Describes_one_device_as_the_list_does()
    {
        var set = await ExampleSet.CreateAsync(Token);

        Assert.Equal(DeviceOverview.Devices(set)[0] with { Tasks = [] }, DeviceOverview.Device(set, set.TaskData.Devices[0]) with { Tasks = [] });
        Assert.Equal(DeviceOverview.Devices(set)[0].Tasks, DeviceOverview.Device(set, set.TaskData.Devices[0]).Tasks);
    }

    [Fact]
    public async Task Gives_the_structure_as_boxes_within_boxes_as_far_as_asked()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var device = set.TaskData.Devices[0];

        var structure = DeviceOverview.Structure(device);
        var sprayer = Assert.Single(structure.Roots);

        Assert.Equal(("Sprayer", "Device"), (sprayer.Title, sprayer.Kind));
        Assert.Equal(["Boom", "Tank", "Drawbar"], sprayer.Children.Select(c => c.Title));
        Assert.Equal([IsoDeviceElementType.Section, IsoDeviceElementType.Section], sprayer.Children[0].Children.Select(c => c.Type));
        Assert.Equal(0, structure.Left);

        // At most three elements, or one level.
        var three = DeviceOverview.Structure(device, most: 3);
        Assert.Equal(3, three.Left);
        Assert.Equal(["Sprayer", "Boom", "Section 1"], Titles(three.Roots));
        // Each box says how many of the elements directly below it are left out: the tank, the drawbar and the second
        // section.
        Assert.Equal((2, 1), (three.Roots[0].Hidden, three.Roots[0].Children[0].Hidden));
        var one = DeviceOverview.Structure(device, deepest: 1);
        Assert.Equal(5, one.Left);
        Assert.Equal(3, one.Roots[0].Hidden);

        static IEnumerable<string> Titles(IEnumerable<DeviceBox> boxes) => boxes.SelectMany(b => Titles(b.Children).Prepend(b.Title));
    }

    [Fact]
    public async Task Groups_alike_elements_next_to_each_other()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var device = WithSections(set.TaskData.Devices[0], 6);

        var tree = DeviceOverview.Tree(device);

        // The boom's six sections are alike; the tank and the drawbar differ in type, and the boom has children.
        var group = Assert.Single(tree.Groups);
        Assert.Equal((2, 6, "Section 1 – Section 6"), (group.First, group.Count, group.Title));
        Assert.Equal([("Section state", "DDI 161", (string?)null, ValueSource.Raw)], Rows(group.ProcessData));
        // The width differs from section to section; the state's raw values do not.
        var width = Assert.Single(group.Properties);
        Assert.Equal(("Made-up width", true, (string?)null), (width.Name, width.Varies, width.Shown));
        Assert.False(group.ProcessData[0].Varies);

        // Fewer than three alike elements are no group.
        Assert.Empty(DeviceOverview.Tree((await ExampleSet.CreateAsync(Token)).TaskData.Devices[0]).Groups);

        // Elements of the same name show it once.
        var same = WithSections((await ExampleSet.CreateAsync(Token)).TaskData.Devices[0], 4);
        foreach (var section in same.Elements.Where(e => e.Type == IsoDeviceElementType.Section))
        {
            section.Designator = "Section";
        }

        Assert.Equal("Section", Assert.Single(DeviceOverview.Tree(same).Groups).Title);

        // A property of another name keeps an element apart: three alike remain.
        same.Properties[^1].Designator = "Made-up length";
        Assert.Equal(3, Assert.Single(DeviceOverview.Tree(same).Groups).Count);
    }

    [Fact]
    public async Task Draws_the_rows_with_runs_closed_until_opened_or_chosen_inside()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var tree = DeviceOverview.Tree(WithSections(set.TaskData.Devices[0], 4));
        static IEnumerable<string> Drawn(IEnumerable<DeviceTreeRow> rows) => rows.Select(r =>
            $"{new string(' ', r.Depth)}{r.Group?.Title ?? r.Line.Title}{(r.Last ? " (last)" : "")}{(r.Open ? " (open)" : "")}{(r.Chosen ? " (chosen)" : "")}");

        // The sprayer element stands for the device: the tree starts below it.
        Assert.Equal(["Boom", " Section 1 – Section 4 (last)", "Tank", "Drawbar (last)"], Drawn(tree.Rows(_ => null, null)));

        // Opened, the run holds its elements a level deeper; the rails go on beside them to the tank and the drawbar.
        var open = tree.Rows(path => path == "DET[2]" ? true : null, null);
        Assert.Equal(
            ["Boom", " Section 1 – Section 4 (last) (open)", "  Section 1", "  Section 2", "  Section 3", "  Section 4 (last)", "Tank", "Drawbar (last)"],
            Drawn(open));
        Assert.Equal([true, false], open[3].Rails);

        // A choice inside opens the run, unless the user closed it: then the run is marked.
        Assert.Contains("  Section 2 (chosen)", Drawn(tree.Rows(_ => null, "DET[3]/DOR[0]")));
        Assert.Contains(" Section 1 – Section 4 (last) (chosen)", Drawn(tree.Rows(_ => false, "DET[3]")));
    }

    // The example's sprayer with this many sections on its boom, each with a made-up width property of its own value.
    private static IsoDevice WithSections(IsoDevice device, int count)
    {
        foreach (var element in device.Elements.Where(e => e.Type == IsoDeviceElementType.Section))
        {
            element.ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = (ushort)(40 + element.Number) });
        }

        for (var number = 4; number <= count + 1; number++)
        {
            var section = new IsoDeviceElement
            {
                Id = new IsoId("DET", 10 + number),
                ObjectId = (ushort)(10 + number),
                Type = IsoDeviceElementType.Section,
                Designator = $"Section {number - 1}",
                Number = (ushort)(10 + number),
                ParentObjectId = 2,
            };
            section.ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = 12 });
            section.ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = (ushort)(40 + section.Number) });
            device.Elements.Add(section);
        }

        foreach (var section in device.Elements.Where(e => e.Type == IsoDeviceElementType.Section))
        {
            device.Properties.Add(new IsoDeviceProperty
            {
                ObjectId = (ushort)(40 + section.Number),
                Ddi = IsoDdi.Parse("E001"),
                Value = 500 + section.Number,
                Designator = "Made-up width",
            });
        }

        return device;
    }

    [Fact]
    public async Task Finds_a_chosen_element_with_its_parent_and_children()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var device = set.TaskData.Devices[0];

        var boom = DeviceOverview.Element(device, "DET[1]");
        Assert.NotNull(boom);
        Assert.Equal(("Boom", "Function", "1", "DET[1]"), (boom.Line.Title, boom.Line.Type, boom.Line.Number, boom.Line.Within));
        // The sprayer element stands for the device: the boom lies in no other element.
        Assert.Null(boom.Parent);
        Assert.Equal([("Section 1", "Section", "DET[2]"), ("Section 2", "Section", "DET[3]")], boom.Children.Select(c => (c.Title, c.Type, c.Within)));
        Assert.Equal([("Rate", "DDI 1", "l/ha", ValueSource.Device)], Rows(boom.Line.ProcessData));
        // Its process data lie in the device: problems about them are found by these.
        Assert.Equal([device.ProcessData.Single(d => d.Designator == "Rate")], boom.Objects);
        Assert.False(boom.StandsForDevice);
        Assert.True(DeviceOverview.Element(device, "DET[0]")!.StandsForDevice);

        // A path to something inside an element leads to the element.
        var section = DeviceOverview.Element(device, "DET[3]/DOR[0]");
        Assert.Equal(("Section 2", "Boom", "DET[1]"), (section!.Line.Title, section.Parent?.Title, section.Parent?.Within));
        Assert.Empty(section.Children);

        Assert.Null(DeviceOverview.Element(device, null));
        Assert.Null(DeviceOverview.Element(device, "DET[99]"));
        Assert.Null(DeviceOverview.Element(device, "DPD[0]"));
        Assert.Null(DeviceOverview.Element(device, "DET[x]"));
        Assert.Equal("DET[3]", DeviceOverview.ElementPath("DET[3]/DOR[0]"));
        Assert.Null(DeviceOverview.ElementPath("DPD[0]"));
    }

    [Fact]
    public async Task Shows_the_elements_depth_first_with_their_process_data_and_units()
    {
        var set = await ExampleSet.CreateAsync(Token);

        var tree = DeviceOverview.Tree(set.TaskData.Devices[0]);

        Assert.Equal(
            [
                (0, "Sprayer", "Device, number 0", (string?)null),
                (1, "Boom", "Function, number 1", "Sprayer"),
                (2, "Section 1", "Section, number 2", "Boom"),
                (2, "Section 2", "Section, number 3", "Boom"),
                (1, "Tank", "Bin, number 4", "Sprayer"),
                (1, "Drawbar", "Connector, number 5", "Sprayer"),
            ],
            tree.Lines.Select(l => (l.Depth, l.Title, l.Kind, l.Parent?.Title)));
        Assert.Equal([("Total area", "DDI 116", "ha", ValueSource.Device)], Rows(tree.Lines[0].ProcessData));
        Assert.Equal([("Rate", "DDI 1", "l/ha", ValueSource.Device)], Rows(tree.Lines[1].ProcessData));
        // No value presentation and no dictionary: the values are raw.
        Assert.Equal([("Section state", "DDI 161", (string?)null, ValueSource.Raw)], Rows(tree.Lines[2].ProcessData));
        Assert.Equal(("Section", "Device"), (tree.Lines[2].Type, tree.Lines[0].Type));
        // The sprayer element stands for the device; each line knows whether it is its parent's last child.
        Assert.True(tree.RootIsDevice);
        Assert.Equal([(true, true), (false, true), (false, false), (true, false), (false, false), (true, false)], tree.Lines.Select(l => (l.Last, l.HasChildren)));
        Assert.Equal(["DET[0]", "DET[1]", "DET[2]", "DET[3]", "DET[4]", "DET[5]"], tree.Lines.Select(l => l.Within));
        Assert.Empty(tree.Lines[4].ProcessData);
        Assert.Empty(tree.BrokenLinks);
    }

    [Fact]
    public void Shows_a_property_in_the_device_units_and_raw_without_a_usable_presentation()
    {
        var device = Device();
        device.Elements[0].ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = 21 });
        device.Elements[0].ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = 22 });
        device.Elements[0].ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = 23 });
        device.Properties.Add(new IsoDeviceProperty { ObjectId = 21, Ddi = new IsoDdi(0xFF00), Value = 6125, Designator = "Shown", ValuePresentationObjectId = 30 });
        device.Properties.Add(new IsoDeviceProperty { ObjectId = 22, Ddi = new IsoDdi(0xFF01), Value = 6125 });
        device.Properties.Add(new IsoDeviceProperty { ObjectId = 23, Ddi = new IsoDdi(0xFF02), Value = 6125, Designator = "No scale", ValuePresentationObjectId = 31 });
        device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = 30, Offset = 0, Scale = 0.001, NumberOfDecimals = 2, UnitDesignator = "m" });
        device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = 31, Offset = 0, Scale = 0, NumberOfDecimals = 2, UnitDesignator = "m" });

        // 6.125 m rounds its half to the even digit.
        Assert.Equal(
            [
                ("Shown", "DDI 65280", "6.12 m", ValueSource.Device),
                ("Property without a name", "DDI 65281", "6125", ValueSource.Raw),
                ("No scale", "DDI 65282", "6125", ValueSource.Raw),
            ],
            Rows(DeviceOverview.Tree(device).Lines[0].Properties));
        Assert.True(DeviceOverview.Tree(device).Lines[0].Properties[0].Ddi!.IsProprietary);
    }

    [Fact]
    public async Task Lists_a_broken_link_and_shows_its_element_at_the_top_level()
    {
        var device = Device();
        device.Elements.Add(new IsoDeviceElement { Id = new IsoId("DET", 2), ObjectId = 2, Type = IsoDeviceElementType.Section, Designator = "Lost", Number = 1, ParentObjectId = 99 });
        var other = Device();
        other.Id = new IsoId("DVC", 2);
        other.Elements[0].Id = new IsoId("DET", 3);
        other.Elements[0].ParentObjectId = 98;

        var tree = DeviceOverview.Tree(device, await ValidateAsync(device, other));

        Assert.Equal([(0, "Main"), (0, "Lost")], tree.Lines.Select(l => (l.Depth, l.Title)));
        Assert.False(tree.RootIsDevice);
        var broken = Assert.Single(tree.BrokenLinks);
        Assert.Equal(IsoXmlDiagnostics.UnresolvedObjectId, broken.Diagnostic.Descriptor);
        Assert.Same(device.Elements[1], broken.Diagnostic.Element);
    }

    [Fact]
    public async Task Says_when_a_DDI_or_value_is_missing_or_cannot_be_read_instead_of_showing_the_default()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root
            + "<DVC A=\"DVC1\" B=\"Made-up device\" D=\"A00084000E2A9B12\" F=\"31303030303030\" G=\"FF656E00000000\">"
            + "<DET A=\"DET1\" B=\"1\" C=\"1\" D=\"Main\" E=\"0\" F=\"0\"><DOR A=\"10\"/><DOR A=\"20\"/></DET>"
            + "<DPD A=\"10\" B=\"zz12\" C=\"1\" D=\"1\" E=\"Made-up data\"/>"
            + "<DPT A=\"20\" C=\"six\" D=\"Made-up property\"/>"
            + "</DVC></ISO11783_TaskData>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Token);

        var line = DeviceOverview.Tree(loaded.TaskDataSet.TaskData.Devices[0], [.. loaded.Diagnostics.Select(d => new DiagnosticEntry(d, DiagnosticOrigin.Loading))]).Lines[0];

        var data = Assert.Single(line.ProcessData);
        Assert.Equal(("Made-up data", null, "cannot be read: 'zz12' as written", null), (data.Name, data.Ddi, data.DdiProblem, data.Problem));
        var property = Assert.Single(line.Properties);
        Assert.Equal(("Made-up property", null, "missing", null, "value cannot be read: 'six' as written"), (property.Name, property.Ddi, property.DdiProblem, property.Shown, property.Problem));
    }

    [Fact]
    public async Task Says_when_the_client_NAME_is_missing_instead_of_showing_the_default()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root
            + "<DVC A=\"DVC1\" B=\"Made-up device\" F=\"31303030303030\" G=\"FF656E00000000\">"
            + "<DET A=\"DET1\" B=\"1\" C=\"1\" D=\"Main\" E=\"0\" F=\"0\"/>"
            + "</DVC></ISO11783_TaskData>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Token);

        var device = loaded.TaskDataSet.TaskData.Devices[0];
        var name = Assert.Single(ModelTree.Details(loaded.TaskDataSet, device, loaded.Diagnostics).Fields, f => f.Name == nameof(IsoDevice.ClientName));
        Assert.Equal((ValueProblem.Missing, null), (name.Problem, name.Note));
    }

    [Fact]
    public async Task Lists_a_broken_link_loading_reports_and_counts_one_not_yet_validated()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root
            + "<DVC A=\"DVC1\" B=\"Made-up device\" D=\"A00084000E2A9B12\" F=\"31303030303030\" G=\"FF656E00000000\">"
            + "<DET A=\"DET1\" B=\"1\" C=\"1\" D=\"Main\" E=\"0\" F=\"0\"/>"
            + "<DET A=\"DET2\" B=\"2\" C=\"3\" D=\"Lost\" E=\"1\" F=\"99\"/>"
            + "</DVC></ISO11783_TaskData>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Token);
        var device = loaded.TaskDataSet.TaskData.Devices[0];

        var tree = DeviceOverview.Tree(device, [.. loaded.Diagnostics.Select(d => new DiagnosticEntry(d, DiagnosticOrigin.Loading))]);
        var broken = Assert.Single(tree.BrokenLinks);
        Assert.Equal(IsoXmlDiagnostics.UnresolvedObjectId, broken.Diagnostic.Descriptor);
        Assert.Equal(1, tree.Unfollowed);

        // As a converted revision before its validation: nothing listed, still counted.
        var unvalidated = DeviceOverview.Tree(device, []);
        Assert.Empty(unvalidated.BrokenLinks);
        Assert.Equal(1, unvalidated.Unfollowed);
    }

    [Fact]
    public async Task Says_when_a_named_value_presentation_cannot_be_found()
    {
        var device = Device();
        device.Elements[0].ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = 10 });
        device.ProcessData.Add(new IsoDeviceProcessData { ObjectId = 10, Ddi = new IsoDdi(0xFF00), Designator = "Made-up data", ValuePresentationObjectId = 99 });

        var tree = DeviceOverview.Tree(device, await ValidateAsync(device));

        var data = Assert.Single(tree.Lines[0].ProcessData);
        Assert.Equal(("DDI 65280", "its value presentation cannot be found"), (data.Ddi?.Text, data.Problem));
        var broken = Assert.Single(tree.BrokenLinks);
        Assert.Contains("DVC[0]/DPD[0]", broken.LocationText, StringComparison.Ordinal);
    }

    [Fact]
    public void Shows_a_long_chain_of_elements_without_running_out_of_stack()
    {
        var device = Device();
        for (ushort i = 2; i <= 20_000; i++)
        {
            device.Elements.Add(new IsoDeviceElement { ObjectId = i, Type = IsoDeviceElementType.Function, Number = i, ParentObjectId = (ushort)(i - 1) });
        }

        var lines = DeviceOverview.Tree(device).Lines;

        Assert.Equal(20_000, lines.Count);
        Assert.Equal(19_999, lines[^1].Depth);
        Assert.Equal("Device element without a name", lines[^1].Title);
    }

    // What validating a set of the devices reports, as the app lists it.
    private static async Task<IReadOnlyList<DiagnosticEntry>> ValidateAsync(params IsoDevice[] devices)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        foreach (var device in devices)
        {
            set.TaskData.Devices.Add(device);
        }

        var result = await set.ValidateAsync(cancellationToken: Token);
        return [.. result.Diagnostics.Select(d => new DiagnosticEntry(d, DiagnosticOrigin.Validation))];
    }

    // A device with one top-level element, object ID 1.
    private static IsoDevice Device()
    {
        var device = new IsoDevice { Id = new IsoId("DVC", 1), Designator = "Made-up device" };
        device.Elements.Add(new IsoDeviceElement { Id = new IsoId("DET", 1), ObjectId = 1, Type = IsoDeviceElementType.Device, Designator = "Main", Number = 0, ParentObjectId = 0 });
        return device;
    }

    private static List<(string Name, string? Ddi, string? Shown, ValueSource Source)> Rows(IEnumerable<DeviceValueLine> values) =>
        [.. values.Select(v => (v.Name, v.Ddi?.Text, v.Shown, v.Source))];
}
