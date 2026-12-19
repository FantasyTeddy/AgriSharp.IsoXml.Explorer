using System.Text;
using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TaskOverviewTests
{
    [Fact]
    public async Task Describes_a_task_with_what_it_refers_to()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var card = TaskOverview.Tasks(set)[0];

        Assert.Equal("Spring fertilizing", card.Title);
        Assert.Equal("TSK1", card.Id);
        Assert.Equal("Completed", card.Status);
        Assert.Equal(new Named("North field (5.81 ha)", root.Partfields[0]), card.Field);
        Assert.Equal(new Named("Hillside Farm", root.Farms[0]), card.Farm);
        Assert.Equal(new Named("Sam Miller", root.Customers[0]), card.Customer);
        Assert.Equal("2027-03-15 08:00 UTC+01:00", card.Planned);
        Assert.Equal(new DateTime(2027, 3, 15, 7, 0, 0).Ticks, card.PlannedAt);
        Assert.Equal("2027-03-16 09:00 UTC+01:00 to 2027-03-16 09:21 UTC+01:00", card.Worked);
        Assert.Equal(
            [
                "Zone 1 Standard rate (default): Nitrogen fertilizer, DDI 1 (hex 0001) = 200 l/ha",
                "Zone 2 Low rate: Nitrogen fertilizer, DDI 1 (hex 0001) = 150 l/ha",
                "Zone 3 High rate: Nitrogen fertilizer, DDI 1 (hex 0001) = 250 l/ha",
            ],
            card.Rates);
        // The responsible worker is also allocated: listed once.
        Assert.Equal([new Named("Robin Taylor (responsible)", root.Workers[0])], card.Workers);
        Assert.Equal([new Named("Tractor", root.Devices[1]), new Named("Sprayer", root.Devices[0])], card.Devices);
        // The quantity in the unit of the allocation's value presentation.
        Assert.Equal([new Named("Nitrogen fertilizer: filling, DDI 80 (hex 0050) = 1200 l", root.Products[0])], card.Products);
        Assert.Equal(1, card.Grids);
        Assert.Equal(1, card.TimeLogs);
        Assert.Equal(
            [
                (1, "Zone 1 Standard rate (default)", (double?)0.8),
                (2, "Zone 2 Low rate", 0.6),
                (3, "Zone 3 High rate", 1.0),
            ],
            card.Zones.Select(z => ((int)z.Code, z.Zone, z.Share)));

        // A type 2 grid's template zone: the cells hold the rates, so the zone's own value of 0 is not shown.
        var topDressing = TaskOverview.Tasks(set).Single(t => t.Title == "Top dressing");
        Assert.Equal(
            ["Zone 1 Rates per cell: Nitrogen solution, DDI 1 (hex 0001), one value per cell of the grid"],
            topDressing.Zones.Select(z => $"{z.Zone}: {z.Value}"));
        Assert.Null(Assert.Single(topDressing.Zones).Share);

        // Also the default zone: the task applies its 0 where no cell does, so it is shown.
        root.Tasks.Single(t => t.Designator == "Top dressing").DefaultTreatmentZoneCode = 1;
        Assert.EndsWith(
            "DDI 1 (hex 0001) = 0 l/ha", Assert.Single(TaskOverview.Tasks(set).Single(t => t.Title == "Top dressing").Zones).Value, StringComparison.Ordinal);
        Assert.Equal(
            [
                new TaskStep("Planned", StepState.Done, "2027-03-15 08:00 UTC+01:00"),
                new TaskStep("Running", StepState.Done, "2027-03-16 09:00 UTC+01:00"),
                new TaskStep("Completed", StepState.Current, "2027-03-16 09:21 UTC+01:00"),
            ],
            card.Progress!.Steps);
    }

    [Theory]
    [InlineData(IsoTaskStatus.Planned, false, "Planned:Current Running:Ahead Completed:Ahead")]
    [InlineData(IsoTaskStatus.Running, true, "Planned:Done Running:Current Completed:Ahead")]
    [InlineData(IsoTaskStatus.Paused, true, "Planned:Done Paused:Paused Completed:Ahead")]
    [InlineData(IsoTaskStatus.Completed, true, "Planned:Done Running:Done Completed:Current")]
    [InlineData(IsoTaskStatus.Canceled, true, "Planned:Done Running:Done Canceled:Canceled")]
    [InlineData(IsoTaskStatus.Canceled, false, "Planned:Done Canceled:Canceled")]
    public void Shows_the_status_as_the_steps_the_task_got_to(IsoTaskStatus status, bool worked, string steps)
    {
        var task = worked
            ? Task(new IsoTime { Start = Local(2027, 8, 1, 9, 30), Type = IsoTimeType.Effective })
            : Task();
        task.Status = status;

        var progress = Card(task).Progress!;

        Assert.Equal(steps, string.Join(' ', progress.Steps.Select(s => $"{s.Label}:{s.State}")));
        Assert.Null(progress.Note);
        // Without a stop, neither the end of the work nor when it paused is known.
        Assert.DoesNotContain(progress.Steps, s => s.Label is "Completed" or "Paused" && s.When is not null);
    }

    [Fact]
    public void Notes_a_template_and_leaves_an_undefined_status_without_steps()
    {
        var template = Task();
        template.Status = IsoTaskStatus.Template;
        var undefined = Task();
        undefined.Status = (IsoTaskStatus)9;

        var progress = Card(template).Progress!;

        Assert.Equal("A template for creating new tasks", progress.Note);
        Assert.Empty(progress.Steps);
        Assert.Null(Card(undefined).Progress);
    }

    [Fact]
    public void Compares_each_zone_value_with_the_largest_of_its_DDI_only()
    {
        var task = Task();
        task.DefaultTreatmentZoneCode = 2;
        task.TreatmentZones.Add(Zone(1, (1, 100), (6, 30)));
        task.TreatmentZones.Add(Zone(2, (1, 200), (6, -5)));
        task.TreatmentZones.Add(Zone(3, (1, 0), (7, 40)));

        var zones = Card(task).Zones;

        // The default zone first; the only value of DDI 7 has nothing to be compared with.
        Assert.Equal([(2, (double?)1.0), (2, 0.0), (1, 0.5), (1, 1.0), (3, 0.0), (3, null)], zones.Select(z => ((int)z.Code, z.Share)));
    }

    [Fact]
    public void Gives_the_worked_period_from_the_stated_stops()
    {
        var task = Task(
            new IsoTime { Start = Local(2027, 8, 2, 14, 0), Stop = Local(2027, 8, 2, 16, 0), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 1, 9, 30), Stop = Local(2027, 8, 1, 12, 0), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 1, 12, 0), Type = IsoTimeType.Ineffective });
        task.Status = IsoTaskStatus.Completed;

        var card = Card(task);

        Assert.Equal("2027-08-01 09:30 to 2027-08-02 16:00, in 2 periods", card.Worked);
        Assert.Equal("2027-08-01 09:30", card.WorkedFrom);
        Assert.Equal(new DateTime(2027, 8, 1, 9, 30, 0).Ticks, card.WorkedAt);
        Assert.Null(card.Planned);
        Assert.Null(card.Field);
        Assert.Equal("Completed", card.Status);
    }

    [Fact]
    public void Gives_the_stated_durations_without_computing_an_end()
    {
        var task = Task(
            new IsoTime { Start = Local(2027, 8, 1, 9, 30), Duration = TimeSpan.FromMinutes(150), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 2, 14, 0), Duration = TimeSpan.FromHours(2), Type = IsoTimeType.Effective });

        Assert.Equal("from 2027-08-01 09:30, stated duration 4 h 30 min, in 2 periods", Card(task).Worked);
    }

    [Fact]
    public void Leaves_the_end_open_when_a_period_has_none()
    {
        var task = Task(
            new IsoTime { Start = Local(2027, 8, 1, 9, 0), Stop = Local(2027, 8, 1, 10, 0), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 1, 11, 0), Type = IsoTimeType.Effective });

        Assert.Equal("from 2027-08-01 09:00, not every period states its stop or duration, in 2 periods", Card(task).Worked);
    }

    [Fact]
    public void Does_not_mix_stated_stops_and_durations()
    {
        var task = Task(
            new IsoTime { Start = Local(2027, 8, 1, 9, 0), Stop = Local(2027, 8, 1, 10, 0), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 1, 11, 0), Duration = TimeSpan.FromSeconds(45), Type = IsoTimeType.Effective });
        var seconds = Task(new IsoTime { Start = Local(2027, 8, 1, 11, 0), Duration = TimeSpan.FromSeconds(45), Type = IsoTimeType.Effective });

        Assert.Equal("from 2027-08-01 09:00, not every period states its stop or duration, in 2 periods", Card(task).Worked);
        Assert.Equal("from 2027-08-01 11:00, stated duration 0 h 00 min 45 s", Card(seconds).Worked);
    }

    [Fact]
    public void Orders_times_by_their_offsets_and_shows_them()
    {
        // 08:00 at +02:00 is 06:00 UTC, before 07:00 UTC.
        var task = Task(
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T07:00:00Z"), Type = IsoTimeType.Planned },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00+02:00"), Type = IsoTimeType.Planned },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00+02:00"), Stop = IsoDateTime.Parse("2027-08-01T09:00:00Z"), Type = IsoTimeType.Effective },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:30:00Z"), Stop = IsoDateTime.Parse("2027-08-01T10:30:00+02:00"), Type = IsoTimeType.Effective });

        var card = Card(task);

        Assert.Equal("2027-08-01 08:00 UTC+02:00", card.Planned);
        Assert.Equal("2027-08-01 08:00 UTC+02:00 to 2027-08-01 09:00 UTC, in 2 periods", card.Worked);
    }

    [Fact]
    public void Reads_times_without_an_offset_with_the_offset_the_set_states_most_often()
    {
        // With +02:00 assumed, 07:30 without an offset is 05:30 UTC, before 06:00 UTC (08:00+02:00); read as UTC it
        // would come after it.
        var task = Task(
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00+02:00"), Type = IsoTimeType.Planned },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T07:30:00"), Type = IsoTimeType.Planned },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T09:00:00+02:00"), Stop = IsoDateTime.Parse("2027-08-01T10:00:00+02:00"), Type = IsoTimeType.Effective },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00Z"), Type = IsoTimeType.Planned });

        Assert.Equal("2027-08-01 07:30", Card(task).Planned);
    }

    [Fact]
    public void Reads_a_stop_without_an_offset_with_the_offset_the_set_states_most_often()
    {
        // With +02:00 assumed, the stop 09:30 without an offset is 07:30 UTC, before the stop 08:00 UTC; read as UTC it
        // would be the last one.
        var task = Task(
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00+02:00"), Stop = IsoDateTime.Parse("2027-08-01T09:00:00+02:00"), Type = IsoTimeType.Effective },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:30:00+02:00"), Stop = IsoDateTime.Parse("2027-08-01T09:30:00"), Type = IsoTimeType.Effective },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T05:00:00Z"), Stop = IsoDateTime.Parse("2027-08-01T08:00:00Z"), Type = IsoTimeType.Effective });

        Assert.Equal("2027-08-01 05:00 UTC to 2027-08-01 08:00 UTC, in 3 periods", Card(task).Worked);
    }

    [Fact]
    public void Leaves_out_a_time_without_a_value()
    {
        // A start that is missing or cannot be read holds the default, year 1, which would come first. Left out even
        // without the diagnostics that report it.
        var task = Task(
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00+02:00"), Type = IsoTimeType.Planned },
            new IsoTime { Start = default, Type = IsoTimeType.Planned });

        Assert.Equal("2027-08-01 08:00 UTC+02:00", Card(task).Planned);
    }

    [Fact]
    public void Orders_a_time_early_in_year_1_without_failing()
    {
        // With +02:00 assumed, 00:30 on the first day of year 1 lies before year 1 in UTC.
        var task = Task(
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00+02:00"), Type = IsoTimeType.Planned },
            new IsoTime { Start = IsoDateTime.Parse("0001-01-01T00:30:00"), Type = IsoTimeType.Planned });

        Assert.Equal("0001-01-01 00:30", Card(task).Planned);
    }

    [Fact]
    public async Task Says_when_an_area_cannot_be_read_instead_of_showing_the_default()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var loaded = await TaskDataSet.LoadAsync(new MemoryStream(zip), cancellationToken: TestContext.Current.CancellationToken);

        var rows = FieldRows.Of(loaded.TaskDataSet, loaded.Diagnostics);

        // The south field's area is written with its unit; the model holds 0 in its place.
        Assert.Equal("cannot be read: '10.02 ha' as written", rows[1].Area);
        // The north field states a fifth more than its boundary holds; the stated value is shown as it is.
        Assert.Equal("6.972 ha", rows[0].Area);
        Assert.Equal("0 ha (stated; may mean not known)", FieldRows.Of(loaded.TaskDataSet)[1].Area);
        // Neither has an area to compare in a bar.
        Assert.Null(rows[1].StatedSquareMetres);
        Assert.Null(FieldRows.Of(loaded.TaskDataSet)[1].StatedSquareMetres);
        Assert.Equal(69_720, rows[0].StatedSquareMetres);
    }

    [Fact]
    public async Task Leaves_out_times_whose_start_cannot_be_read()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<PFD A=\"PFD1\" C=\"Field\" D=\"\"/>"
            + "<TSK A=\"TSK1\" E=\"PFD1\" G=\"1\"><TIM A=\"soon\" D=\"1\"/><TIM A=\"2027-08-01T08:00:00+02:00\" D=\"1\"/></TSK>"
            + "</ISO11783_TaskData>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);

        var card = Assert.Single(TaskOverview.Tasks(loaded.TaskDataSet, loaded.Diagnostics));

        Assert.Equal("2027-08-01 08:00 UTC+02:00", card.Planned);
        Assert.Equal(1, card.TimesNotRead);
        Assert.Equal("Field (area cannot be read: empty)", card.Field?.Text);
    }

    [Fact]
    public void Lists_allocations_once_each_with_the_transfer_mode()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var product = new IsoProduct { Id = new IsoId("PDT", 1), Designator = "Seed" };
        set.TaskData.Products.Add(product);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Running };
        task.ResponsibleWorker = Ref.Unresolved<IsoWorker>(new IsoId("WKR", 9));
        task.WorkerAllocations.Add(new IsoWorkerAllocation { Worker = Ref.Unresolved<IsoWorker>(new IsoId("WKR", 9)) });
        task.ProductAllocations.Add(new IsoProductAllocation { Product = product, TransferMode = IsoTransferMode.Filling, QuantityDdi = new IsoDdi(0x50), QuantityValue = 1000 });
        task.ProductAllocations.Add(new IsoProductAllocation { Product = product, TransferMode = IsoTransferMode.Emptying });
        var name = IsoName.Parse("A00084000E2A9B12");
        task.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = name });
        task.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = name });
        set.TaskData.Tasks.Add(task);

        var card = Assert.Single(TaskOverview.Tasks(set));

        Assert.Equal("TSK1", card.Title);
        Assert.Equal([new Named("WKR9 (not found) (responsible)")], card.Workers);
        Assert.Equal([new Named("Seed: filling, DDI 80 (hex 0050) = 1000", product), new Named("Seed: emptying", product)], card.Products);
        Assert.Equal([new Named("Device with client NAME A00084000E2A9B12")], card.Devices);
    }

    [Fact]
    public void Lists_the_default_zone_first()
    {
        var task = Task();
        task.DefaultTreatmentZoneCode = 2;
        task.PositionLostTreatmentZoneCode = 1;
        task.OutOfFieldTreatmentZoneCode = 1;
        foreach (var code in new byte[] { 3, 1, 2 })
        {
            var zone = new IsoTreatmentZone { Code = code };
            zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(1), Value = code * 100 });
            task.TreatmentZones.Add(zone);
        }

        Assert.Equal(
            ["Zone 2 (default): DDI 1 (hex 0001) = 200", "Zone 1 (position lost, out of field): DDI 1 (hex 0001) = 100", "Zone 3: DDI 1 (hex 0001) = 300"],
            Card(task).Rates);
    }

    [Fact]
    public void Finds_references_through_sub_types_and_nested_values()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var mixture = new IsoProduct { Id = new IsoId("PDT", 1), Designator = "Mixture" };
        var water = new IsoProduct { Id = new IsoId("PDT", 2), Designator = "Water" };
        var additive = new IsoProduct { Id = new IsoId("PDT", 3), Designator = "Additive" };
        set.TaskData.Products.Add(mixture);
        set.TaskData.Products.Add(water);
        set.TaskData.Products.Add(additive);
        var task = Task();
        task.ProductAllocations.Add(new IsoProductAllocation { Product = mixture, ProductSubType = water });
        var zone = new IsoTreatmentZone { Code = 1 };
        var outer = new IsoProcessDataVariable { Ddi = new IsoDdi(1), Value = 1, Product = mixture };
        outer.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(1), Value = 1, Product = additive });
        zone.ProcessDataVariables.Add(outer);
        task.TreatmentZones.Add(zone);
        set.TaskData.Tasks.Add(task);

        Assert.Equal([task], ModelTree.Details(set, water).ReferencedBy);
        Assert.Equal([task], ModelTree.Details(set, additive).ReferencedBy);
    }

    [Theory]
    [InlineData(125_000u, "12.5 ha")]
    [InlineData(45u, "0.0045 ha")]
    [InlineData(0u, "0 ha (stated; may mean not known)")]
    public void Gives_the_area_in_hectares(uint squareMetres, string expected) =>
        Assert.Equal(expected, TaskOverview.Area(squareMetres));

    [Fact]
    public async Task Says_when_a_reference_leads_nowhere()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var loaded = await TaskDataSet.LoadAsync(new MemoryStream(zip), cancellationToken: TestContext.Current.CancellationToken);

        var mowing = TaskOverview.Tasks(loaded.TaskDataSet)[1];

        Assert.Equal(new Named("PFD9 (not found)"), mowing.Field);
    }

    [Fact]
    public async Task Describes_one_task_as_the_list_does()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var listed = TaskOverview.Tasks(set);

        foreach (var (task, card) in set.TaskData.Tasks.Zip(listed))
        {
            Assert.Equivalent(card, TaskOverview.Task(set, task), strict: true);
        }

        Assert.Equivalent(listed.Skip(1).Take(2), TaskOverview.Cards(set, set.TaskData.Tasks.Skip(1).Take(2)), strict: true);
    }

    [Fact]
    public async Task Lists_the_fields_with_their_tasks()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);

        var fields = FieldRows.Of(set);

        Assert.Equal(["North field", "South field", "Meadow", "West field", "Roadside field"], fields.Select(f => f.Title));
        Assert.Equal(["5.81 ha", "10.02 ha", "2.56 ha", "4.59 ha", "10.16 ha"], fields.Select(f => f.Area));
        // Without the map, no boundary to compare.
        Assert.All(fields, f => Assert.Null(f.BoundarySquareMetres));
        Assert.Same(set.TaskData.Tasks[0], Assert.Single(fields[0].Tasks));
        Assert.Same(set.TaskData.Tasks[3], Assert.Single(fields[1].Tasks));
        Assert.Equal(new Named("Brook Agriculture", set.TaskData.Customers[1]), fields[2].Customer);
    }

    [Fact]
    public async Task Keeps_the_order_of_several_tasks_and_leaves_out_unresolved_ones()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;
        var north = root.Partfields[0];
        var second = new IsoTask { Id = new IsoId("TSK", 5), Designator = "Second", Partfield = north };
        root.Tasks.Insert(0, second);
        root.Tasks.Add(new IsoTask { Id = new IsoId("TSK", 6), Partfield = Ref.Unresolved<IsoPartfield>(new IsoId("PFD", 9)) });

        var fields = FieldRows.Of(set);

        Assert.Equal([second, root.Tasks[1]], fields[0].Tasks);
        // Of the six tasks, the spraying task has no partfield and the last refers to one that does not exist.
        Assert.Equal(4, fields.Sum(f => f.Tasks.Count));
    }

    [Fact]
    public async Task Shows_what_refers_to_an_element()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var miller = ModelTree.Details(set, root.Customers[0]);
        var nitrogen = ModelTree.Details(set, root.Products[0]);

        Assert.Equal([root.Partfields[0], root.Partfields[1], root.Partfields[3], root.Partfields[4], root.Tasks[0], root.Tasks[3], root.Farms[0]], miller.ReferencedBy);
        // Through the rate of the task's treatment zone, and as part of the tank mix.
        Assert.Equal([root.Tasks[0], root.Products[3]], nitrogen.ReferencedBy);
    }

    private static IsoTask Task(params IsoTime[] times)
    {
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Running };
        foreach (var time in times)
        {
            task.Times.Add(time);
        }

        return task;
    }

    private static IsoTreatmentZone Zone(byte code, params (ushort Ddi, int Value)[] values)
    {
        var zone = new IsoTreatmentZone { Code = code };
        foreach (var (ddi, value) in values)
        {
            zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(ddi), Value = value });
        }

        return zone;
    }

    private static TaskCard Card(IsoTask task)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.Tasks.Add(task);
        return Assert.Single(TaskOverview.Tasks(set));
    }

    private static IsoDateTime Local(int year, int month, int day, int hour, int minute) =>
        new(new DateTime(year, month, day, hour, minute, 0));
}
