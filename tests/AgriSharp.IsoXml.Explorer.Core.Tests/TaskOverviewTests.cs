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
        Assert.Equal(new Named("North field", root.Partfields[0], "5.81 ha"), card.Field);
        Assert.Equal(new Named("Hillside Farm", root.Farms[0], "12345 Greenfield"), card.Farm);
        Assert.Equal(new Named("Sam Miller", root.Customers[0], "12345 Greenfield"), card.Customer);
        Assert.Equal(new CustomerContact("+00 000 000 001", "+00 000 000 002", "sam.miller@example.com"), card.Contact);
        Assert.Equal("2027-03-15 08:00 UTC+01:00", card.Planned);
        Assert.Equal(new DateTime(2027, 3, 15, 7, 0, 0).Ticks, card.PlannedAt);
        // The date and the offset that both ends share, once.
        Assert.Equal(("16 Mar 2027, 09:00–09:21", "UTC+1", 1), (card.Worked!.Text, card.Worked.Offset, card.Worked.Periods));
        // One period: no timeline, the text says it.
        Assert.Null(card.Worked.Timeline);
        Assert.Equal(new TimeSpan(0, 21, 12), card.WorkedFor);
        Assert.Equal(
            [
                "Zone 1 Standard rate (default): Nitrogen fertilizer, DDI 1 = 200 l/ha",
                "Zone 2 Low rate: Nitrogen fertilizer, DDI 1 = 150 l/ha",
                "Zone 3 High rate: Nitrogen fertilizer, DDI 1 = 250 l/ha",
            ],
            card.Rates);
        // The responsible worker is also allocated: listed once.
        Assert.Equal([new Named("Robin Taylor", root.Workers[0], "responsible")], card.Workers);
        Assert.Equal([new Named("Tractor", root.Devices[1]), new Named("Sprayer", root.Devices[0])], card.Devices);
        // The sprayer on the tractor's hitch.
        Assert.Equal([new DeviceLink(0, 1)], card.Links);
        // The quantity in the unit of the allocation's value presentation.
        var use = Assert.Single(card.Products);
        Assert.Equal(new Named("Nitrogen fertilizer", root.Products[0]), use.Product);
        Assert.Equal(new ProductAmount("1200", "l", false), use.Amount);
        Assert.Equal("filling", use.Mode);
        Assert.Equal(("DDI 80", 80), (use.Ddi!.Text, use.Ddi.Number));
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
            ["Zone 1 Rates per cell: Nitrogen solution, DDI 1, one value per cell of the grid"],
            topDressing.Zones.Select(z => $"{z.Zone}: {z.Value}"));
        Assert.Null(Assert.Single(topDressing.Zones).Share);

        // Also the default zone: the task applies its 0 where no cell does, so it is shown.
        root.Tasks.Single(t => t.Designator == "Top dressing").DefaultTreatmentZoneCode = 1;
        Assert.EndsWith(
            "DDI 1 = 0 l/ha", Assert.Single(TaskOverview.Tasks(set).Single(t => t.Title == "Top dressing").Zones).Value, StringComparison.Ordinal);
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

        // The timeline shows the two periods and the pause between them, so the text does not count them.
        Assert.Equal("1 Aug 2027, 09:30 – 2 Aug 2027, 16:00", card.Worked!.Text);
        Assert.Null(card.Worked.Offset);
        Assert.Equal(2, card.Worked.Periods);
        double[] shares = [0, 150 / 1830.0, 1710 / 1830.0, 1];
        var timeline = card.Worked.Timeline!;
        Assert.Equal(("1 Aug 2027 – 2 Aug 2027", "09:30", "16:00"), (timeline.Dates, timeline.From, timeline.To));
        Assert.Equal(["1 Aug 2027, 09:30–12:00", "2 Aug 2027, 14:00–16:00"], timeline.Pieces.Select(p => p.Times));
        Assert.Collection(
            timeline.Pieces.SelectMany(p => new[] { p.From, p.To }).Zip(shares),
            [.. shares.Select(_ => (Action<(double Actual, double Expected)>)(pair => Assert.Equal(pair.Expected, pair.Actual, 1e-9)))]);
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

        var worked = Card(task).Worked!;

        Assert.Equal("from 1 Aug 2027, 09:30, stated duration 4 h 30 min, in 2 periods", worked.Text);
        Assert.Null(worked.Timeline);
    }

    [Fact]
    public void Leaves_the_end_open_when_a_period_has_none()
    {
        var task = Task(
            new IsoTime { Start = Local(2027, 8, 1, 9, 0), Stop = Local(2027, 8, 1, 10, 0), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 1, 11, 0), Type = IsoTimeType.Effective });

        Assert.Equal("from 1 Aug 2027, 09:00, not every period states its stop or duration, in 2 periods", Card(task).Worked!.Text);
    }

    [Fact]
    public void Does_not_mix_stated_stops_and_durations()
    {
        var task = Task(
            new IsoTime { Start = Local(2027, 8, 1, 9, 0), Stop = Local(2027, 8, 1, 10, 0), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 1, 11, 0), Duration = TimeSpan.FromSeconds(45), Type = IsoTimeType.Effective });
        var seconds = Task(new IsoTime { Start = Local(2027, 8, 1, 11, 0), Duration = TimeSpan.FromSeconds(45), Type = IsoTimeType.Effective });

        Assert.Equal("from 1 Aug 2027, 09:00, not every period states its stop or duration, in 2 periods", Card(task).Worked!.Text);
        Assert.Equal("from 1 Aug 2027, 11:00, stated duration 0 h 00 min 45 s", Card(seconds).Worked!.Text);
    }

    [Fact]
    public void Counts_the_periods_in_the_text_when_no_timeline_can_show_them()
    {
        // A stop before its start: the periods cannot be drawn along a timeline.
        var task = Task(
            new IsoTime { Start = Local(2027, 8, 1, 9, 0), Stop = Local(2027, 8, 1, 10, 0), Type = IsoTimeType.Effective },
            new IsoTime { Start = Local(2027, 8, 1, 12, 0), Stop = Local(2027, 8, 1, 11, 0), Type = IsoTimeType.Effective });

        var worked = Card(task).Worked!;

        Assert.Null(worked.Timeline);
        Assert.Equal("1 Aug 2027, 09:00–11:00, in 2 periods", worked.Text);
    }

    [Fact]
    public void Draws_periods_within_a_day_on_a_timeline()
    {
        var task = Task(
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T10:00:00+02:00"), Stop = IsoDateTime.Parse("2027-08-01T11:00:00+02:00"), Type = IsoTimeType.Effective },
            new IsoTime { Start = IsoDateTime.Parse("2027-08-01T08:00:00+02:00"), Stop = IsoDateTime.Parse("2027-08-01T09:00:00+02:00"), Type = IsoTimeType.Effective });

        var worked = Card(task).Worked!;

        Assert.Equal(("1 Aug 2027, 08:00–11:00", "UTC+2"), (worked.Text, worked.Offset));
        Assert.Equal(("1 Aug 2027", "08:00", "11:00"), (worked.Timeline!.Dates, worked.Timeline.From, worked.Timeline.To));
        Assert.Equal(
            [new WorkedPiece(0, 1 / 3.0, "08:00–09:00"), new WorkedPiece(2 / 3.0, 1, "10:00–11:00")],
            worked.Timeline.Pieces);
    }

    [Fact]
    public void Writes_the_offset_after_the_start_when_words_follow_it()
    {
        var task = Task(new IsoTime
        {
            Start = IsoDateTime.Parse("2027-08-01T09:30:00+02:00"), Duration = TimeSpan.FromMinutes(90), Type = IsoTimeType.Effective,
        });

        var worked = Card(task).Worked!;

        Assert.Equal("from 1 Aug 2027, 09:30 UTC+2, stated duration 1 h 30 min", worked.Text);
        Assert.Null(worked.Offset);
    }

    [Fact]
    public void Gives_no_duration_for_stated_durations_beyond_any_real_time()
    {
        // TIM.C allows 4294967294 s, about 136 years, per period: enough of them add up beyond what a TimeSpan holds.
        var times = Enumerable.Range(0, 300)
            .Select(i => new IsoTime { Start = Local(2027, 8, 1, 9, 0), Duration = TimeSpan.FromSeconds(4294967294), Type = IsoTimeType.Effective })
            .ToArray();

        var card = Card(Task(times));

        Assert.Equal("from 1 Aug 2027, 09:00, in 300 periods", card.Worked!.Text);
        Assert.Null(card.WorkedFor);
    }

    [Theory]
    [InlineData(0, 0, "UTC")]
    [InlineData(1, 0, "UTC+1")]
    [InlineData(5, 30, "UTC+5:30")]
    [InlineData(-3, 0, "UTC-3")]
    [InlineData(-9, -30, "UTC-9:30")]
    public void Writes_an_offset_short(int hours, int minutes, string text) =>
        Assert.Equal(text, TaskOverview.Short(new TimeSpan(hours, minutes, 0)));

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
        // Ends with different offsets each show theirs, and no timeline: its ends would need them too.
        Assert.Equal("1 Aug 2027, 08:00 UTC+2 – 1 Aug 2027, 09:00 UTC, in 2 periods", card.Worked!.Text);
        Assert.Null(card.Worked.Offset);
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

        var worked = Card(task).Worked!;
        // Words after the times: the offset is written after them, not as a chip at the end.
        Assert.Equal("1 Aug 2027, 05:00–08:00 UTC, in 3 periods", worked.Text);
        Assert.Null(worked.Offset);
        // The periods are written in other offsets than the chip: no timeline.
        Assert.Null(worked.Timeline);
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
        Assert.Equal(new Named("Field", loaded.TaskDataSet.TaskData.Partfields[0], "area cannot be read: empty"), card.Field);
    }

    [Fact]
    public async Task Does_not_say_how_long_when_a_worked_period_cannot_be_read()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<TSK A=\"TSK1\" G=\"4\">"
            + "<TIM A=\"soon\" B=\"2027-08-01T09:00:00+02:00\" D=\"4\"/>"
            + "<TIM A=\"2027-08-01T10:00:00+02:00\" B=\"2027-08-01T10:25:00+02:00\" D=\"4\"/>"
            + "</TSK></ISO11783_TaskData>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);

        var card = Assert.Single(TaskOverview.Tasks(loaded.TaskDataSet, loaded.Diagnostics));

        // The readable period alone would say 25 minutes, too short.
        Assert.Equal(1, card.TimesNotRead);
        Assert.Null(card.WorkedFor);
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
        Assert.Equal([new Named("WKR9 (not found)", null, "responsible")], card.Workers);
        Assert.Equal(
            [
                // No value presentation and no data dictionary: the raw number, without a unit.
                new ProductUse(new Named("Seed", product), new ProductAmount("1000", null, false), "filling", ValueText.Label(new IsoDdi(0x50))),
                new ProductUse(new Named("Seed", product), null, "emptying", null),
            ],
            card.Products);
        Assert.Equal([new Named("Device with client NAME A00084000E2A9B12")], card.Devices);
    }

    [Fact]
    public void Joins_the_devices_that_connections_join_once_each()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        IsoDevice Device(int number) => new() { Id = new IsoId("DVC", number), Designator = $"Device {number}", ClientName = IsoName.Parse("A00084000E2A9B12") };
        var (tractor, sprayer, trailer) = (Device(1), Device(2), Device(3));
        set.TaskData.Devices.Add(tractor);
        set.TaskData.Devices.Add(sprayer);
        set.TaskData.Devices.Add(trailer);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Running };
        task.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = tractor.ClientName, Device = tractor });
        task.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = sprayer.ClientName, Device = sprayer });
        task.Connections.Add(new IsoConnection { FirstDevice = tractor, SecondDevice = sprayer });
        // The same pair the other way round, a device the task does not allocate, and a device joined to itself.
        task.Connections.Add(new IsoConnection { FirstDevice = sprayer, SecondDevice = tractor });
        task.Connections.Add(new IsoConnection { FirstDevice = sprayer, SecondDevice = trailer });
        task.Connections.Add(new IsoConnection { FirstDevice = tractor, SecondDevice = tractor });
        set.TaskData.Tasks.Add(task);

        var card = Assert.Single(TaskOverview.Tasks(set));

        Assert.Equal([new DeviceLink(0, 1)], card.Links);
    }

    [Theory]
    // A tractor listed first, with a front and a rear implement: both below the tractor.
    [InlineData(3, "0-1 0-2", "0(1,2)")]
    // A device without connections stands apart.
    [InlineData(3, "0-1", "0(1)|2")]
    // Trees in the order the task lists their first device.
    [InlineData(3, "0-2", "0(2)|1")]
    // A line of three: each below the one it is connected to.
    [InlineData(3, "0-1 1-2", "0(1(2))")]
    // Listed later than what it is connected to: still below the first listed.
    [InlineData(3, "2-1 1-0", "0(1(2))")]
    // A circle: each device once, the closing connection left out.
    [InlineData(3, "0-1 1-2 2-0", "0(1,2)")]
    public void Groups_the_devices_that_connections_join(int devices, string links, string expected)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Running };
        var listed = new List<IsoDevice>();
        for (var i = 1; i <= devices; i++)
        {
            var device = new IsoDevice { Id = new IsoId("DVC", i), Designator = $"Device {i}", ClientName = IsoName.Parse("A00084000E2A9B12") };
            set.TaskData.Devices.Add(device);
            task.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = device.ClientName, Device = device });
            listed.Add(device);
        }

        foreach (var pair in links.Split(' '))
        {
            var ends = pair.Split('-').Select(int.Parse).ToArray();
            task.Connections.Add(new IsoConnection { FirstDevice = listed[ends[0]], SecondDevice = listed[ends[1]] });
        }

        set.TaskData.Tasks.Add(task);
        var card = Assert.Single(TaskOverview.Tasks(set));

        static string Tree(DeviceNode node) =>
            node.Connected.Count == 0 ? $"{node.Device}" : $"{node.Device}({string.Join(",", node.Connected.Select(Tree))})";

        Assert.Equal(expected, string.Join("|", TaskOverview.Hitches(card).Select(Tree)));
    }

    [Fact]
    public void Sums_the_worked_periods_without_the_pauses_between_them()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Completed };
        var day = new DateTimeOffset(2027, 5, 1, 8, 0, 0, TimeSpan.FromHours(2));
        task.Times.Add(new IsoTime { Start = day, Stop = day.AddMinutes(50), Type = IsoTimeType.Effective });
        task.Times.Add(new IsoTime { Start = day.AddHours(2), Stop = day.AddHours(2).AddMinutes(25), Type = IsoTimeType.Effective });
        set.TaskData.Tasks.Add(task);

        var card = Assert.Single(TaskOverview.Tasks(set));

        Assert.Equal(TimeSpan.FromMinutes(75), card.WorkedFor);
    }

    [Theory]
    [InlineData(45, "45 s")]
    [InlineData(21 * 60, "21 min")]
    [InlineData(21 * 60 + 30, "22 min")]
    [InlineData(65 * 60, "1 h 05 min")]
    [InlineData(59 * 60 + 40, "1 h 00 min")]
    public void Writes_a_length_of_time_to_take_in_at_a_glance(int seconds, string expected) =>
        Assert.Equal(expected, TaskOverview.Glance(TimeSpan.FromSeconds(seconds)));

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
            ["Zone 2 (default): DDI 1 = 200", "Zone 1 (position lost, out of field): DDI 1 = 100", "Zone 3: DDI 1 = 300"],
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
        var second = new IsoTask { Id = new IsoId("TSK", 6), Designator = "Second", Partfield = north };
        root.Tasks.Insert(0, second);
        root.Tasks.Add(new IsoTask { Id = new IsoId("TSK", 7), Partfield = Ref.Unresolved<IsoPartfield>(new IsoId("PFD", 9)) });

        var fields = FieldRows.Of(set);

        Assert.Equal([second, root.Tasks[1]], fields[0].Tasks);
        // Of the seven tasks, the spraying task has no partfield and the last refers to one that does not exist.
        Assert.Equal(5, fields.Sum(f => f.Tasks.Count));
    }

    [Fact]
    public async Task Shows_what_refers_to_an_element()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var miller = ModelTree.Details(set, root.Customers[0]);
        var nitrogen = ModelTree.Details(set, root.Products[0]);

        Assert.Equal([root.Partfields[0], root.Partfields[1], root.Partfields[3], root.Partfields[4], root.Tasks[0], root.Tasks[3], root.Tasks[4], root.Farms[0]], miller.ReferencedBy);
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

    [Theory]
    [InlineData("12345", "Greenfield", "Example Country", "12345 Greenfield")]
    [InlineData(null, "Greenfield", "Example Country", "Greenfield")]
    [InlineData("12345", null, "Example Country", "Example Country")]
    [InlineData("12345", " ", null, null)]
    public void Says_where_the_farm_and_customer_are_from_what_the_file_states(
        string? postalCode, string? city, string? country, string? place)
    {
        var farm = new IsoFarm { Id = new IsoId("FRM", 1), Designator = "Farm", PostalCode = postalCode, City = city, Country = country };
        var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller", PostalCode = postalCode, City = city, Country = country };

        var card = Card(new IsoTask { Id = new IsoId("TSK", 1), Farm = farm, Customer = customer });

        Assert.Equal(place, card.Farm?.Note);
        Assert.Equal(place, card.Customer?.Note);
    }

    [Fact]
    public void Gives_no_contact_when_the_customer_states_none()
    {
        var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller", Phone = " ", EMail = "" };
        var reached = new IsoCustomer { Id = new IsoId("CTR", 2), LastName = "Brook", EMail = "brook@example.com" };

        Assert.Null(Card(new IsoTask { Id = new IsoId("TSK", 1), Customer = customer }).Contact);
        Assert.Equal(new CustomerContact(null, null, "brook@example.com"), Card(new IsoTask { Id = new IsoId("TSK", 2), Customer = reached }).Contact);
    }

    [Theory]
    // Both known: the stated area, and the boundary's compared with it.
    [InlineData(58_100u, 58_120d, "5.81 ha", "boundary 5.812 ha, matches")]
    [InlineData(58_100u, 49_000d, "5.81 ha", "boundary 4.9 ha, stated 18.6 % more")]
    // No boundary.
    [InlineData(24_000u, null, "2.4 ha", "no boundary area to compare")]
    // The library's limit: within 1 % of the boundary's area.
    [InlineData(10_000u, 9_901d, "1 ha", "boundary 0.9901 ha, matches")]
    [InlineData(10_000u, 9_900d, "1 ha", "boundary 0.99 ha, stated 1.0 % more")]
    // A stated 0 may mean not known: the boundary's area instead.
    [InlineData(0u, 57_900d, "5.79 ha", "from the boundary; the file states 0")]
    [InlineData(0u, null, "0 ha (stated; may mean not known)", null)]
    public void Gives_the_area_as_a_figure_with_how_the_boundary_compares(uint stated, double? boundary, string figure, string? note)
    {
        var partfield = new IsoPartfield { Id = new IsoId("PFD", 1), Designator = "Field", Area = stated };
        var row = new FieldRow(partfield, "Field", TaskOverview.Area(stated), null, null, null, null, [], stated > 0 ? stated : null, boundary);
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.Partfields.Add(partfield);

        var area = TaskOverview.Summary(set, row, []).Area;

        Assert.Equal(new AreaLine(figure, note), area);
    }

    [Fact]
    public async Task Sums_up_a_set_by_who_wrote_it_its_work_its_fields_what_else_it_holds_and_its_files()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);

        var summary = TaskOverview.Summary(set, TaskDataSummary.Create(set));

        Assert.Equal(SetOrigin.Office, summary.Origin);
        Assert.Equal(new SummaryLine("ISOXML Explorer Example data 1", "written in the office"), summary.Writer);
        // The statuses in the standard's order, the first naming the tasks; the days of the effective times below.
        Assert.Equal(new SummaryLine("2 tasks planned, 3 completed", "16 Mar 2027 – 13 Aug 2027"), summary.Work);
        Assert.Equal(new AreaLine("33.14 ha", "5 partfields; 2 farms, 2 customers"), summary.Area);
        Assert.Null(summary.Fields);
        Assert.Equal(
            new SummaryLine("3 devices, 4 products, 2 workers", "1 attached file, 1 coded comment group, 1 coded comment, 1 crop type, 2 product groups, 2 value presentations"),
            summary.Holds);
        Assert.Equal(new SummaryLine("15 files", "5 TimeLogs, 2 grids, 1 link list"), summary.Files);
    }

    [Fact]
    public void Sums_up_an_empty_set_written_on_the_machine()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Mics);
        set.TaskData.ManagementSoftwareManufacturer = "FarmOffice";
        set.TaskData.TaskControllerManufacturer = "TC Vendor";
        set.TaskData.TaskControllerVersion = "2.0";
        set.TaskData.Language = "en";

        var summary = TaskOverview.Summary(set, TaskDataSummary.Create(set));

        Assert.Equal(SetOrigin.Machine, summary.Origin);
        Assert.Equal(new SummaryLine("TC Vendor 2.0", "written on the machine; farm software FarmOffice; language en"), summary.Writer);
        Assert.Equal(new SummaryLine("No tasks", null), summary.Work);
        Assert.Equal((null, null, null), (summary.Area, summary.Fields, summary.Holds));
    }

    [Fact]
    public void Names_both_systems_when_the_origin_is_not_defined()
    {
        var set = new TaskDataSet(IsoVersion.V4, (IsoDataTransferOrigin)7);
        set.TaskData.ManagementSoftwareManufacturer = "FarmOffice";
        set.TaskData.TaskControllerManufacturer = "TC Vendor";

        var summary = TaskOverview.Summary(set, TaskDataSummary.Create(set));

        Assert.Equal(SetOrigin.Undefined, summary.Origin);
        Assert.Equal(
            new SummaryLine("Origin not known", "origin 7 (not defined by the standard); farm software FarmOffice; task controller TC Vendor"),
            summary.Writer);
    }

    [Fact]
    public void Says_from_when_while_a_task_is_running()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Running };
        task.Times.Add(new IsoTime { Type = IsoTimeType.Effective, Start = IsoDateTime.Parse("2027-03-16T09:00:00+01:00"), Stop = IsoDateTime.Parse("2027-03-16T10:00:00+01:00") });
        set.TaskData.Tasks.Add(task);

        Assert.Equal(new SummaryLine("1 task running", "from 16 Mar 2027"), TaskOverview.Summary(set, TaskDataSummary.Create(set)).Work);
    }

    [Fact]
    public void Ends_a_period_after_its_duration_and_names_a_status_the_standard_does_not_define()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Completed };
        task.Times.Add(new IsoTime { Type = IsoTimeType.Effective, Start = IsoDateTime.Parse("2027-03-16T22:00:00+01:00"), Duration = TimeSpan.FromHours(4) });
        set.TaskData.Tasks.Add(task);
        set.TaskData.Tasks.Add(new IsoTask { Id = new IsoId("TSK", 2), Status = (IsoTaskStatus)7 });

        Assert.Equal(
            new SummaryLine("1 task completed, 1 with status 7 (not defined by the standard)", "16 Mar 2027 – 17 Mar 2027"),
            TaskOverview.Summary(set, TaskDataSummary.Create(set)).Work);
    }

    [Fact]
    public void Counts_a_field_by_its_partfields_and_says_when_only_some_have_an_area()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var field = new IsoPartfield { Id = new IsoId("PFD", 1), Designator = "Field", Area = 100_000 };
        set.TaskData.Partfields.Add(field);
        set.TaskData.Partfields.Add(new IsoPartfield { Id = new IsoId("PFD", 2), Designator = "North", Area = 60_000, Field = field });
        set.TaskData.Partfields.Add(new IsoPartfield { Id = new IsoId("PFD", 3), Designator = "South", Field = field });

        var summary = TaskOverview.Summary(set, TaskDataSummary.Create(set));

        // The field's own 10 ha are its partfields'; South has no area.
        Assert.Equal(new AreaLine("6 ha", "3 partfields, area of 1 of 2"), summary.Area);
    }

    [Fact]
    public void Counts_a_field_itself_when_not_all_its_partfields_are_listed()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var farm = new IsoFarm { Id = new IsoId("FRM", 1), Designator = "Farm" };
        set.TaskData.Farms.Add(farm);
        var field = new IsoPartfield { Id = new IsoId("PFD", 1), Designator = "Field", Area = 100_000, Farm = farm };
        set.TaskData.Partfields.Add(field);
        set.TaskData.Partfields.Add(new IsoPartfield { Id = new IsoId("PFD", 2), Designator = "North", Area = 30_000, Field = field, Farm = farm });
        set.TaskData.Partfields.Add(new IsoPartfield { Id = new IsoId("PFD", 3), Designator = "South", Area = 70_000, Field = field });

        // South is not the farm's, so the field counts itself: 10 ha and North's 3 ha, as listed.
        Assert.Equal(new AreaLine("13 ha", null), TaskOverview.Summary(set, farm).Partfields.Area);
    }

    [Fact]
    public async Task Sums_up_a_farm_by_its_address_its_customer_its_partfields_and_its_tasks()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var farm = TaskOverview.Summary(set, root.Farms[0]);

        Assert.Equal(new SummaryLine("1 Orchard Lane", "12345 Greenfield, Example Country"), farm.Address);
        Assert.Equal(new Named("Sam Miller", root.Customers[0], "12345 Greenfield"), farm.Customer);
        Assert.Equal(new CustomerContact("+00 000 000 001", "+00 000 000 002", "sam.miller@example.com"), farm.Contact);
        Assert.Equal(new AreaLine("30.58 ha", null), farm.Partfields.Area);
        Assert.Equal(["North field 5.81 ha", "South field 10.02 ha", "West field 4.59 ha", "Roadside field 10.16 ha"], farm.Partfields.Shown.Select(p => $"{p.Text} {p.Note}"));
        Assert.Equal(["Spring fertilizing", "Top dressing", "Wheat harvest"], farm.Tasks.Select(t => t.Designator));

        // Little known: no address, one partfield.
        var river = TaskOverview.Summary(set, root.Farms[1]);
        Assert.Null(river.Address);
        Assert.Equal((new AreaLine("2.56 ha", null), 1), (river.Partfields.Area, river.Partfields.Count));
    }

    [Fact]
    public async Task Sums_up_a_customer_by_their_address_how_to_reach_them_their_farms_partfields_and_tasks()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var customer = TaskOverview.Summary(set, root.Customers[0], shown: 2);

        // The PO box is written with its words, so it is shown as written.
        Assert.Equal(new SummaryLine("1 Orchard Lane, PO Box 12", "12345 Greenfield, Example State, Example Country"), customer.Address);
        Assert.Equal(
            [new ContactNumber("+00 000 000 001", NumberKind.Phone), new ContactNumber("+00 000 000 002", NumberKind.Mobile), new ContactNumber("+00 000 000 003", NumberKind.Fax)],
            customer.Numbers);
        Assert.Equal("sam.miller@example.com", customer.EMail);
        Assert.Equal([new Named("Hillside Farm", root.Farms[0], "12345 Greenfield")], customer.Farms);
        Assert.Equal([root.Farms[0]], customer.AllFarms);
        // Two of four shown; the area of all four.
        Assert.Equal((4, 2, "30.58 ha"), (customer.Partfields.Count, customer.Partfields.Shown.Count, customer.Partfields.Area?.Figure));
        Assert.Equal(["Spring fertilizing", "Top dressing", "Wheat harvest"], customer.Tasks.Select(t => t.Designator));

        var brook = TaskOverview.Summary(set, root.Customers[1]);
        Assert.Equal((null, 0, null), (brook.Address, brook.Numbers.Count, brook.EMail));
    }

    [Fact]
    public void Says_a_PO_box_is_one_and_leads_with_the_place_without_a_street()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var farm = new IsoFarm { Id = new IsoId("FRM", 1), Designator = "Farm", POBox = "12A", City = "Greenfield" };
        var other = new IsoFarm { Id = new IsoId("FRM", 2), Designator = "Other", PostalCode = "12345", Country = "Example Country" };
        set.TaskData.Farms.Add(farm);
        set.TaskData.Farms.Add(other);

        Assert.Equal(new SummaryLine("PO box 12A", "Greenfield"), TaskOverview.Summary(set, farm).Address);
        Assert.Equal(new SummaryLine("12345, Example Country", null), TaskOverview.Summary(set, other).Address);
    }

    [Fact]
    public async Task Sums_up_a_product_by_its_group_what_a_mixture_is_made_of_and_its_tasks()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var solution = TaskOverview.Summary(set, root.Products[3]);

        Assert.Equal((new Named("Fertilizers", root.ProductGroups[0]), false), (solution.Group, solution.CropType));
        var mixture = Assert.IsType<MixtureParts>(solution.Mixture);
        Assert.Equal(("Mixture", "1000", (DdiLabel?)null), (mixture.Kind, mixture.Total, mixture.Ddi));
        Assert.Equal([new Named("Nitrogen fertilizer", root.Products[0], "300"), new Named("Water", root.Products[2], "700")], mixture.Parts);
        // A treatment zone sets a value for it.
        Assert.Equal(["Top dressing"], solution.Tasks.Select(t => t.Designator));

        // Water: a single product, part of the mixture.
        var water = TaskOverview.Summary(set, root.Products[2]);
        Assert.Null(water.Mixture);
        Assert.Equal([new MixtureUse(new Named("Nitrogen solution", root.Products[3]), "700", "1000")], water.PartOf);
        Assert.Empty(water.Tasks);

        // Wheat seed is in a crop type.
        Assert.True(TaskOverview.Summary(set, root.Products[1]).CropType);
        // Allocated and set by its zones: once.
        Assert.Equal(["Spring fertilizing"], TaskOverview.Summary(set, root.Products[0]).Tasks.Select(t => t.Designator));
    }

    [Fact]
    public async Task Sums_up_a_worker_by_their_address_how_to_reach_them_their_licence_and_their_tasks()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var robin = TaskOverview.Summary(set, root.Workers[0]);

        Assert.Equal(new SummaryLine("Greenfield", null), robin.Address);
        Assert.Equal([new ContactNumber("+00 000 000 004", NumberKind.Mobile)], robin.Numbers);
        Assert.Equal(("robin.taylor@example.com", "EX-0001"), (robin.EMail, robin.Licence));
        Assert.Equal(["Spring fertilizing", "Mowing", "Top dressing", "Wheat harvest"], robin.Tasks.Select(t => t.Designator));
        Assert.Equal(4, robin.Responsible.Count);

        var lee = TaskOverview.Summary(set, root.Workers[1]);
        Assert.Equal((null, 0, null, null, 0), (lee.Address, lee.Numbers.Count, lee.EMail, lee.Licence, lee.Tasks.Count));
    }

    [Fact]
    public async Task Sums_up_a_value_presentation_by_its_steps_and_what_uses_it()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;

        var litresPerHectare = TaskOverview.Summary(set, root.ValuePresentations[0]);

        // No offset: the steps alone; the example is the stored value that shows as one unit.
        Assert.Equal(
            ("L/ha", new SummaryLine("Steps of 0.0001 L/ha", null), new SummaryLine("Shown as whole numbers", "e.g. stored 10000 → 1 L/ha")),
            (litresPerHectare.Unit, litresPerHectare.Steps, litresPerHectare.Shown));
        Assert.Null(litresPerHectare.Legend);
        Assert.Equal(
            [("Spring fertilizing", "setpoints in 3 treatment zones"), ("Top dressing", "setpoints in 1 treatment zone")],
            litresPerHectare.Tasks.Select(t => (t.Task.Designator, t.Uses)));
        Assert.Equal("quantity of 1 product allocation", Assert.Single(TaskOverview.Summary(set, root.ValuePresentations[1]).Tasks).Uses);
    }

    [Fact]
    public void Sums_up_a_value_presentation_with_an_offset_a_legend_and_products()
    {
        var legend = new IsoColourLegend { Id = new IsoId("CLD", 1) };
        var kilograms = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = -5, Scale = 0.001, NumberOfDecimals = 2, UnitDesignator = "kg", ColourLegend = legend };
        var seed = new IsoProduct { Id = new IsoId("PDT", 1), Designator = "Seed", ValuePresentation = kilograms };
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Planned };
        task.DataLogTriggers.Add(new IsoDataLogTrigger { Ddi = IsoDdi.Parse("0001"), ValuePresentation = kilograms });
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ColourLegends.Add(legend);
        set.TaskData.ValuePresentations.Add(kilograms);
        set.TaskData.Products.Add(seed);
        set.TaskData.Tasks.Add(task);

        var summary = TaskOverview.Summary(set, kilograms);

        // The offset as where zero is stored; the example makes up for it, so that it still shows one unit.
        Assert.Equal(new SummaryLine("Steps of 0.001 kg", "stored 5 → 0.00 kg"), summary.Steps);
        Assert.Equal(new SummaryLine("Shown with 2 decimals", "e.g. stored 1005 → 1.00 kg"), summary.Shown);
        // A legend without ranges has no bar.
        Assert.Equal((new Named("CLD1", legend), null, null), (summary.Legend?.Legend, summary.Legend?.From, summary.Legend?.To));
        Assert.Empty(summary.Legend!.Pieces);
        Assert.Equal("values of 1 log trigger", Assert.Single(summary.Tasks).Uses);
        Assert.Equal([new Named("Seed", seed, "quantities")], summary.Products);
    }

    [Fact]
    public void Draws_a_colour_legend_s_ranges_as_a_bar_in_the_terminal_s_colours()
    {
        var legend = new IsoColourLegend { Id = new IsoId("CLD", 1), DefaultColour = 1 };
        legend.Ranges.Add(new IsoColourRange { Minimum = 301, Maximum = 600, Colour = 2 });
        legend.Ranges.Add(new IsoColourRange { Minimum = 0, Maximum = 300, Colour = 1 });
        legend.Ranges.Add(new IsoColourRange { Minimum = 601, Maximum = 999, Colour = 240 });
        legend.Ranges.Add(new IsoColourRange { Minimum = 900, Maximum = 800, Colour = 16 });
        var presentation = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = 0, Scale = 0.0001, NumberOfDecimals = 4, UnitDesignator = "l/ha", ColourLegend = legend };
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ColourLegends.Add(legend);
        set.TaskData.ValuePresentations.Add(presentation);

        var bar = TaskOverview.Summary(set, presentation).Legend!;

        // In the order of their lowest values, each as wide as its values, ranges that follow on meeting; a proprietary
        // code without a colour; a range whose highest value is below its lowest without width.
        Assert.Equal(("0", "999"), (bar.From, bar.To));
        Assert.Equal(
            [
                new LegendPiece(0, 0.301, "#ffffff", "0 to 300: colour 1"),
                new LegendPiece(0.301, 0.601, "#009900", "301 to 600: colour 2"),
                new LegendPiece(0.601, 1, null, "601 to 999: colour 240"),
                new LegendPiece(0.9, 0.9, "#000000", "900 to 800: colour 16"),
            ],
            bar.Pieces.Select(p => p with { From = Math.Round(p.From, 6), To = Math.Round(p.To, 6) }));
    }

    [Fact]
    public async Task Sums_up_the_example_s_crop_type_and_product_groups_by_what_they_hold_and_who_uses_them()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;
        var (fertilizers, cereals, wheat) = (root.ProductGroups[0], root.ProductGroups[1], root.CropTypes[0]);

        // The crop type: its variety with its product, its group, the partfields growing it, one with the variety below.
        var crop = TaskOverview.Summary(set, wheat);
        Assert.Equal([new CropVarietyLine("Example variety", new Named("Wheat seed", root.Products[1]))], crop.Varieties);
        Assert.Equal(new Named("Cereals", cereals), crop.Group);
        Assert.Equal([new Named("North field", root.Partfields[0], "variety Example variety"), new Named("Roadside field", root.Partfields[4])], crop.Partfields);

        // The groups: their products, and the crop types in them.
        var products = TaskOverview.Summary(set, fertilizers);
        Assert.Contains(new Named("Nitrogen fertilizer", root.Products[0]), products.Products);
        Assert.Empty(products.CropTypes);
        var crops = TaskOverview.Summary(set, cereals);
        Assert.Equal([new Named("Wheat seed", root.Products[1])], crops.Products);
        Assert.Equal([new Named("Winter wheat", wheat)], crops.CropTypes);
    }

    [Fact]
    public void Sums_up_a_crop_type_with_varieties_the_file_leaves_bare_or_lacks()
    {
        var crop = new IsoCropType { Id = new IsoId("CTP", 1), Designator = "Corn" };
        crop.Varieties.Add(new IsoCropVariety { Id = new IsoId("CVT", 1), Designator = "PopCorn" });
        crop.Varieties.Add(new IsoCropVariety { Id = new IsoId("CVT", 2), Designator = "Golden Bantam", Product = Ref.Unresolved<IsoProduct>(new IsoId("PDT", 9)) });
        var other = new IsoPartfield { Id = new IsoId("PFD", 3), Designator = "Wheat field", Area = 1, CropType = new IsoCropType { Id = new IsoId("CTP", 2), Designator = "Wheat" } };
        var field = new IsoPartfield { Id = new IsoId("PFD", 1), Designator = "Near the Highway", Area = 1, CropType = crop, CropVariety = Ref.Unresolved<IsoCropVariety>(new IsoId("CVT", 9)) };
        var bare = new IsoPartfield { Id = new IsoId("PFD", 2), Designator = "Subfield", Area = 1, CropType = crop };
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.CropTypes.Add(crop);
        set.TaskData.Partfields.Add(field);
        set.TaskData.Partfields.Add(bare);
        set.TaskData.Partfields.Add(other);

        // A variety without a product, one with a product the file lacks; a partfield naming a variety the file lacks,
        // one naming none; a partfield of another crop type not at all.
        var summary = TaskOverview.Summary(set, crop);
        Assert.Equal([new CropVarietyLine("PopCorn", null), new CropVarietyLine("Golden Bantam", new Named("PDT9 (not found)"))], summary.Varieties);
        Assert.Null(summary.Group);
        Assert.Equal([new Named("Near the Highway", field, "variety CVT9 (not found)"), new Named("Subfield", bare)], summary.Partfields);
    }

    [Fact]
    public async Task Sums_up_an_attached_file_by_what_it_is_and_whether_it_is_kept()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<CTR A=\"CTR1\" B=\"Hansen\"/><PFD A=\"PFD1\" C=\"North\" D=\"1\"/>"
            + "<AFE A=\"LINKLIST.XML\" B=\"1\" C=\"\" D=\"1\"/><AFE A=\"TEST1234.BIN\" B=\"2\" C=\"0614141000111\" D=\"128\" F=\"400\"/>"
            + "<AFE A=\"GONE0001.BIN\" B=\"2\" C=\"0614141000111\" D=\"128\" F=\"1\"/></ISO11783_TaskData>"));
        store.SetFile("LINKLIST.XML", Encoding.UTF8.GetBytes(
            "<ISO11783LinkList VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<LGP A=\"LGP1\" B=\"1\"><LNK A=\"CTR1\" B=\"{1059B14E-929F-4C4C-BCD4-C4F52A6A076A}\"/></LGP>"
            + "<LGP A=\"LGP2\" B=\"1\"><LNK A=\"PFD1\" B=\"{92043685-072D-4CAA-B3A8-C1E9D23BDB31}\"/><LNK A=\"CTR1\" B=\"{1059B14E-929F-4C4C-BCD4-C4F5286A07DA}\"/></LGP>"
            + "</ISO11783LinkList>"));
        store.SetFile("TEST1234.BIN", new byte[400]);
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);
        var set = loaded.TaskDataSet;
        var files = set.TaskData.AttachedFiles;

        // The link list by its groups and links; another file by its size; one the set lacks by the length it states.
        Assert.Equal(
            new AttachedFileSummary(
                new SummaryLine("Link list", "2 groups, 3 links"),
                new SummaryLine("May be discarded", "the task controller need not keep it")),
            TaskOverview.Summary(set, files[0], loaded.Diagnostics));
        Assert.Equal(
            new AttachedFileSummary(
                new SummaryLine("400 B", null),
                new SummaryLine("Kept by the task controller", "and sent back to the farm management software")),
            TaskOverview.Summary(set, files[1], loaded.Diagnostics));
        Assert.Equal(new SummaryLine("Not in the set", "stated as 1 byte"), TaskOverview.Summary(set, files[2], loaded.Diagnostics).Holds);

        // A Preserve value the schema does not name says nothing about keeping the file.
        files[2].Preserve = (IsoAttachedFilePreserve)3;
        Assert.Null(TaskOverview.Summary(set, files[2], loaded.Diagnostics).Kept);
    }

    [Fact]
    public async Task Says_whether_an_attached_link_list_is_empty_could_not_be_read_or_is_missing()
    {
        const string TaskData =
            "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<AFE A=\"LINKLIST.XML\" B=\"2\" C=\"\" D=\"1\"/></ISO11783_TaskData>";
        async Task<SummaryLine> Holds(string? linkList)
        {
            var store = new MemoryTaskDataStore();
            store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
            if (linkList is not null)
            {
                store.SetFile("LINKLIST.XML", Encoding.UTF8.GetBytes(linkList));
            }

            var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);
            return TaskOverview.Summary(loaded.TaskDataSet, loaded.TaskDataSet.TaskData.AttachedFiles[0], loaded.Diagnostics).Holds;
        }

        Assert.Equal(
            new SummaryLine("Link list", "empty"),
            await Holds("<ISO11783LinkList VersionMajor=\"4\" VersionMinor=\"2\" ManagementSoftwareManufacturer=\"CNH\" ManagementSoftwareVersion=\"2\" DataTransferOrigin=\"2\"/>"));
        Assert.Equal(new SummaryLine("Link list", "could not be read"), await Holds("<ISO11783LinkList"));
        Assert.Equal(new SummaryLine("Not in the set", null), await Holds(null));
    }

    [Theory]
    [InlineData(400, "400 B")]
    [InlineData(6400, "6.4 kB")]
    [InlineData(1_234_567, "1.2 MB")]
    public void Writes_a_file_size_as_the_files_list_does(long bytes, string text) => Assert.Equal(text, Counts.Size(bytes));

    [Fact]
    public void Sums_up_a_cultural_practice_and_an_operation_technique_by_each_other_and_their_tasks()
    {
        var deep = new IsoOperationTechnique { Id = new IsoId("OTQ", 1), Designator = "Deep Drilling" };
        var shallow = new IsoOperationTechnique { Id = new IsoId("OTQ", 2), Designator = "Shallow Drilling" };
        var drilling = new IsoCulturalPractice { Id = new IsoId("CPC", 1), Designator = "Drilling" };
        drilling.OperationTechniqueReferences.Add(new IsoOperationTechniqueReference { OperationTechnique = deep });
        drilling.OperationTechniqueReferences.Add(new IsoOperationTechniqueReference { OperationTechnique = shallow });
        var rolling = new IsoCulturalPractice { Id = new IsoId("CPC", 2), Designator = "Care work" };
        rolling.OperationTechniqueReferences.Add(new IsoOperationTechniqueReference { OperationTechnique = deep });
        var named = new IsoTask { Id = new IsoId("TSK", 1), Designator = "Sowing", Status = IsoTaskStatus.Planned };
        named.OperationTechniquePractices.Add(new IsoOperationTechniquePractice { CulturalPractice = drilling, OperationTechnique = deep });
        var bare = new IsoTask { Id = new IsoId("TSK", 2), Designator = "Sowing again", Status = IsoTaskStatus.Planned };
        bare.OperationTechniquePractices.Add(new IsoOperationTechniquePractice { CulturalPractice = drilling });
        var other = new IsoTask { Id = new IsoId("TSK", 3), Designator = "Rolling", Status = IsoTaskStatus.Planned };
        other.OperationTechniquePractices.Add(new IsoOperationTechniquePractice { CulturalPractice = rolling });
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.OperationTechniques.Add(deep);
        set.TaskData.OperationTechniques.Add(shallow);
        set.TaskData.CulturalPractices.Add(drilling);
        set.TaskData.CulturalPractices.Add(rolling);
        set.TaskData.Tasks.Add(named);
        set.TaskData.Tasks.Add(bare);
        set.TaskData.Tasks.Add(other);

        // A practice: its techniques, then the tasks that name it, with the technique where the task names one.
        var practice = TaskOverview.Summary(set, drilling);
        Assert.Equal("Operation techniques", practice.RelatedKind);
        Assert.Equal([new Named("Deep Drilling", deep), new Named("Shallow Drilling", shallow)], practice.Related);
        Assert.Equal([(named, "with Deep Drilling"), (bare, (string?)null)], practice.Tasks);

        // A technique: the practices it belongs to, then the tasks that name it, with their practice.
        var technique = TaskOverview.Summary(set, deep);
        Assert.Equal("Cultural practices", technique.RelatedKind);
        Assert.Equal([new Named("Drilling", drilling), new Named("Care work", rolling)], technique.Related);
        Assert.Equal([(named, (string?)"for Drilling")], technique.Tasks);

        // A technique listed twice once; one the file lacks by its ID, not linked. A task naming the practice twice, with
        // two techniques, names both; a practice the file lacks by its ID.
        drilling.OperationTechniqueReferences.Add(new IsoOperationTechniqueReference { OperationTechnique = deep });
        drilling.OperationTechniqueReferences.Add(new IsoOperationTechniqueReference { OperationTechnique = Ref.Unresolved<IsoOperationTechnique>(new IsoId("OTQ", 9)) });
        bare.OperationTechniquePractices.Add(new IsoOperationTechniquePractice { CulturalPractice = drilling, OperationTechnique = shallow });
        bare.OperationTechniquePractices.Add(new IsoOperationTechniquePractice { CulturalPractice = drilling, OperationTechnique = deep });
        other.OperationTechniquePractices.Add(new IsoOperationTechniquePractice { CulturalPractice = Ref.Unresolved<IsoCulturalPractice>(new IsoId("CPC", 9)), OperationTechnique = deep });
        Assert.Equal(
            [new Named("Deep Drilling", deep), new Named("Shallow Drilling", shallow), new Named("OTQ9 (not found)")],
            TaskOverview.Summary(set, drilling).Related);
        Assert.Equal((bare, (string?)"with Shallow Drilling, Deep Drilling"), TaskOverview.Summary(set, drilling).Tasks[1]);
        Assert.Equal(
            [(named, (string?)"for Drilling"), (bare, "for Drilling"), (other, "for CPC9 (not found)")],
            TaskOverview.Summary(set, deep).Tasks);

        // A technique no practice lists and no task names says nothing.
        var unused = TaskOverview.Summary(set, new IsoOperationTechnique { Id = new IsoId("OTQ", 3), Designator = "Roling" });
        Assert.Equal((0, 0), (unused.Related.Count, unused.Tasks.Count));
    }

    [Fact]
    public void Sums_up_a_task_controller_s_capabilities_by_stage_what_it_announces_and_section_control()
    {
        // As Topcon's X25 writes them (deutz_export): every named capability but peer control assignment, and bit 5.
        var topcon = new IsoTaskControllerCapabilities
        {
            ControlFunctionName = IsoName.Parse("A00082001CE00014"),
            Designator = "X25*Topcon Precision Agriculture*X25",
            VersionNumber = IsoTaskControllerVersion.E2Dis,
            ProvidedCapabilities = 55,
            NumberOfBoomsSectionControl = 6,
            NumberOfSectionsSectionControl = 254,
            NumberOfControlChannels = 2,
        };

        var summary = TaskOverview.Summary(topcon);

        Assert.Equal(new SummaryLine("Second edition, draft", "of ISO 11783-10 (E2.DIS)"), summary.Stage);
        Assert.Equal(
            [new Capability("Documentation", 0), new Capability("TC-GEO without position-based control", 1), new Capability("TC-GEO with position-based control", 2),
                new Capability("Implement section control", 4), new Capability("Reserved", 5)],
            summary.Capabilities);
        Assert.Equal(new SummaryLine("6 booms, 254 sections", "2 control channels"), summary.SectionControl);

        // None announced, one of each, a stage the schema does not label; beyond the schema's range, the last bits too.
        topcon.ProvidedCapabilities = 0;
        topcon.NumberOfBoomsSectionControl = topcon.NumberOfSectionsSectionControl = topcon.NumberOfControlChannels = 1;
        topcon.VersionNumber = (IsoTaskControllerVersion)9;
        var bare = TaskOverview.Summary(topcon);
        Assert.Equal((null, 0), (bare.Stage, bare.Capabilities!.Count));
        Assert.Equal(new SummaryLine("1 boom, 1 section", "1 control channel"), bare.SectionControl);
        topcon.ProvidedCapabilities = 0xC8;
        Assert.Equal([3, 6, 7], TaskOverview.Summary(topcon).Capabilities!.Select(c => c.Bit));
    }

    [Fact]
    public async Task Leaves_out_a_task_controller_s_values_the_file_does_not_give()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="Test" ManagementSoftwareVersion="1" DataTransferOrigin="2">"""
            + """<TCC A="A00086000C20011A" B="Without booms" C="4" F="16" G="16"/><TCC A="A00086000C20011A" B="Only channels" C="x" D="x" G="2"/>"""
            + """<TCC A="A00086000C20011A" B="Nothing readable" C="x" D="x" E="x" F="x" G="x"/></ISO11783_TaskData>"""));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);

        var summary = TaskOverview.Summary(loaded.TaskDataSet.TaskData.TaskControllerCapabilities[0], loaded.Diagnostics);

        // Missing capabilities and booms are not read as none.
        Assert.Null(summary.Capabilities);
        Assert.Equal(new SummaryLine("16 sections", "16 control channels"), summary.SectionControl);
        Assert.Equal(new SummaryLine("Second edition", "of ISO 11783-10 (E2.FDIS)"), summary.Stage);

        // An unreadable stage is none; without booms and sections the channels lead; nothing readable, nothing at all.
        var channels = TaskOverview.Summary(loaded.TaskDataSet.TaskData.TaskControllerCapabilities[1], loaded.Diagnostics);
        Assert.Equal((null, null, new SummaryLine("2 control channels", null)), (channels.Stage, channels.Capabilities, channels.SectionControl));
        var nothing = TaskOverview.Summary(loaded.TaskDataSet.TaskData.TaskControllerCapabilities[2], loaded.Diagnostics);
        Assert.Equal((null, null, null), (nothing.Stage, nothing.Capabilities, nothing.SectionControl));
    }

    [Fact]
    public async Task Sums_up_a_base_station_by_where_it_is_and_the_partfields_whose_patterns_name_it()
    {
        const string Square = """<PLN A="1"><LSG A="1"><PNT A="2" C="52.1" D="7"/><PNT A="2" C="52.1" D="7.01"/><PNT A="2" C="52.11" D="7.01"/><PNT A="2" C="52.11" D="7"/></LSG></PLN>""";
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="Test" ManagementSoftwareVersion="1" DataTransferOrigin="1">"""
            + """<BSN A="BSN1" B="RTK base" C="52" D="7.005" E="400"/><BSN A="BSN2" B="Far base" C="-33.8688" D="-151.2093" E="12500"/><BSN A="BSN3" B="Yard base" C="52.105" D="-0.00003" E="-400"/>"""
            + $"""<PFD A="PFD1" C="Square" D="1">{Square}<GGP A="GGP1" B="Guidance"><GPN A="GPN1" B="AB line" C="1" L="BSN1"/><GPN A="GPN2" B="Headland" C="1" L="BSN1"/><GPN A="GPN3" B="Other" C="1"/><GPN A="GPN5" B="AB line" C="1" L="BSN1"/></GGP></PFD>"""
            + """<PFD A="PFD2" C="Bare" D="1"><GGP A="GGP2"><GPN A="GPN4" B="Curve 1" C="1" L="BSN1"/></GGP></PFD><PFD A="PFD3" C="Unguided" D="1"/>"""
            + "</ISO11783_TaskData>"));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken)).TaskDataSet;
        var (near, far) = (set.TaskData.BaseStations[0], set.TaskData.BaseStations[1]);
        var fields = await FieldMap.ReadAsync(set, TestContext.Current.CancellationToken);

        // The degrees as the file gives them, the altitude from millimetres; each partfield with its distance, if it has
        // a boundary, and the patterns naming the station.
        var summary = TaskOverview.Summary(set, near, fields: fields);
        Assert.Equal(("52° N, 7.005° E", "altitude 0.4 m"), (summary.Position, summary.Altitude));
        Assert.Equal(
            [new Named("Square", set.TaskData.Partfields[0], "11.1 km away, AB line, Headland"), new Named("Bare", set.TaskData.Partfields[1], "Curve 1")],
            summary.Partfields);

        // South and west; unused; without the boundaries, no distances.
        var other = TaskOverview.Summary(set, far);
        Assert.Equal(("33.8688° S, 151.2093° W", "altitude 12.5 m"), (other.Position, other.Altitude));
        Assert.Empty(other.Partfields);
        Assert.Equal("AB line, Headland", TaskOverview.Summary(set, near).Partfields[0].Note);

        // Near the prime meridian in plain degrees; a station in the field it serves.
        var yard = set.TaskData.BaseStations[2];
        set.TaskData.Partfields[0].GuidanceGroups[0].Patterns[2].BaseStation = yard;
        yard.Longitude = 7.005;
        var inField = TaskOverview.Summary(set, yard, fields: fields);
        Assert.Equal(("52.105° N, 7.005° E", "altitude -0.4 m", "in the field, Other"), (inField.Position, inField.Altitude, inField.Partfields[0].Note));
        yard.Longitude = -0.00003;
        Assert.Equal("52.105° N, 0.00003° W", TaskOverview.Summary(set, yard).Position);
    }

    [Fact]
    public async Task Sums_up_the_example_s_coded_comment_and_its_group()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var root = set.TaskData;
        var (ground, notes) = (root.CodedComments[0], root.CodedCommentGroups[0]);

        var comment = TaskOverview.Summary(set, ground);
        Assert.Equal("Global scope", comment.Scope);
        Assert.Equal(["Dry", "Wet", "Waterlogged"], comment.Values);
        Assert.Equal(new Named("Field notes", notes), comment.Group);
        Assert.Equal([(root.Tasks[1], (string?)"Dry, Edge of the pond left standing")], comment.Tasks);

        Assert.Equal([new Named("Ground conditions", ground, "Global")], TaskOverview.Summary(set, notes).Comments);
    }

    [Fact]
    public void Sums_up_the_tasks_of_a_coded_comment_however_their_allocations_name_it()
    {
        var emoji = new IsoCodedComment { Id = new IsoId("CCT", 1), Designator = "Emoji comments", Scope = IsoCodedCommentScope.Point };
        var smile = new IsoCodedCommentListValue { Id = new IsoId("CCL", 1), Designator = ":)" };
        emoji.ListValues.Add(smile);
        var (byComment, byValue, both, other) = (Task(1), Task(2), Task(3), Task(4));
        byComment.CommentAllocations.Add(new IsoCommentAllocation { CodedComment = emoji });
        byValue.CommentAllocations.Add(new IsoCommentAllocation { ListValue = smile });
        byValue.CommentAllocations.Add(new IsoCommentAllocation { CodedComment = emoji, ListValue = smile });
        both.CommentAllocations.Add(new IsoCommentAllocation { CodedComment = emoji, FreeText = "late" });
        both.CommentAllocations.Add(new IsoCommentAllocation { ListValue = smile, FreeText = " " });
        other.CommentAllocations.Add(new IsoCommentAllocation { FreeText = "Driver wrote this" });
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.CodedComments.Add(emoji);
        foreach (var task in new[] { byComment, byValue, both, other })
        {
            set.TaskData.Tasks.Add(task);
        }

        // Naming the comment alone chooses nothing; a value alone counts; several allocations of a task join, the same
        // choice once; a free text alone is no one's.
        var summary = TaskOverview.Summary(set, emoji);
        Assert.Equal("Point scope", summary.Scope);
        Assert.Null(summary.Group);
        Assert.Equal([(byComment, (string?)null), (byValue, ":)"), (both, "late; :)")], summary.Tasks);

        // A scope the schema does not name is not shown.
        emoji.Scope = (IsoCodedCommentScope)9;
        Assert.Null(TaskOverview.Summary(set, emoji).Scope);

        static IsoTask Task(int n) => new() { Id = new IsoId("TSK", n), Designator = $"Task {n}", Status = IsoTaskStatus.Planned };
    }

    [Fact]
    public void Sums_up_a_colour_legend_by_its_ranges_its_default_and_who_uses_it()
    {
        var legend = new IsoColourLegend { Id = new IsoId("CLD", 1), DefaultColour = 232 };
        legend.Ranges.Add(new IsoColourRange { Minimum = 301, Maximum = 600, Colour = 2 });
        legend.Ranges.Add(new IsoColourRange { Minimum = 0, Maximum = 300, Colour = 1 });
        legend.Ranges.Add(new IsoColourRange { Minimum = 601, Maximum = 1300, Colour = 240 });
        var litres = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = 0, Scale = 0.0001, NumberOfDecimals = 4, UnitDesignator = "l/ha", ColourLegend = legend };
        var other = new IsoValuePresentation { Id = new IsoId("VPN", 2), Offset = 0, Scale = 1, NumberOfDecimals = 0, UnitDesignator = "kg" };
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ColourLegends.Add(legend);
        set.TaskData.ValuePresentations.Add(litres);
        set.TaskData.ValuePresentations.Add(other);

        var summary = TaskOverview.Summary(set, legend);

        // The ranges from the lowest, as lines and along the bar alike; codes the app cannot know are said to be proprietary.
        Assert.Equal(
            [new ColourLine("0 to 300", "colour 1", "#ffffff"), new ColourLine("301 to 600", "colour 2", "#009900"), new ColourLine("601 to 1300", "colour 240, proprietary", null)],
            summary.Ranges);
        Assert.Equal(["0 to 300: colour 1", "301 to 600: colour 2", "601 to 1300: colour 240"], summary.Pieces.Select(p => p.Text));
        Assert.Equal(new ColourLine("Default", "colour 232, proprietary", null), summary.Default);
        Assert.Equal([new Named("L/ha", litres)], summary.Presentations);

        // Without ranges, nothing of them; a default colour the app knows in its colour; a value presentation without a
        // unit by its name.
        var bare = new IsoColourLegend { Id = new IsoId("CLD", 2), DefaultColour = 2 };
        var unnamed = new IsoValuePresentation { Id = new IsoId("VPN", 3), Offset = 0, Scale = 1, NumberOfDecimals = 0, UnitDesignator = " ", ColourLegend = bare };
        set.TaskData.ValuePresentations.Add(unnamed);
        var empty = TaskOverview.Summary(set, bare);
        Assert.Equal((0, 0), (empty.Pieces.Count, empty.Ranges.Count));
        Assert.Equal(new ColourLine("Default", "colour 2", "#009900"), empty.Default);
        Assert.Equal([new Named("VPN3", unnamed)], empty.Presentations);
    }

    [Fact]
    public void Keeps_every_colour_legend_range_on_its_bar()
    {
        var legend = new IsoColourLegend { Id = new IsoId("CLD", 1) };
        legend.Ranges.Add(new IsoColourRange { Minimum = 0, Maximum = 99, Colour = 1 });
        legend.Ranges.Add(new IsoColourRange { Minimum = 0, Maximum = 199, Colour = 2 });
        legend.Ranges.Add(new IsoColourRange { Minimum = 399, Maximum = 300, Colour = 3 });
        var presentation = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = 0, Scale = 1, NumberOfDecimals = 0, ColourLegend = legend };
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ColourLegends.Add(legend);
        set.TaskData.ValuePresentations.Add(presentation);

        var bar = TaskOverview.Summary(set, presentation).Legend!;

        // The wider of two ranges that start together first, the narrower over it; a range whose highest value is below
        // its lowest, the highest of all, still on the bar, at its end.
        Assert.Equal(("0", "399"), (bar.From, bar.To));
        Assert.Equal(
            [(0.0, 0.5, "#009900"), (0.0, 0.25, "#ffffff"), (0.9975, 0.9975, "#009999")],
            bar.Pieces.Select(p => (Math.Round(p.From, 6), Math.Round(p.To, 6), p.Colour)));
    }

    [Theory]
    [InlineData(0, "#000000")]
    [InlineData(15, "#000099")]
    [InlineData(16, "#000000")]
    [InlineData(17, "#000033")]
    [InlineData(52, "#330000")]
    [InlineData(231, "#ffffff")]
    [InlineData(232, null)]
    [InlineData(254, null)]
    public void Gives_a_colour_code_its_terminal_colour(int code, string? colour) =>
        Assert.Equal(colour, TerminalColours.Of(code));

    [Fact]
    public void Writes_a_value_presentation_s_steps_as_its_values_allow()
    {
        var bare = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = 1, Scale = 0.000000001, NumberOfDecimals = 0 };
        var large = new IsoValuePresentation { Id = new IsoId("VPN", 2), Offset = -1, Scale = 100000000, NumberOfDecimals = 1, UnitDesignator = " " };
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Planned };
        // Only a value nested in another uses it; two allocations use the other.
        var zone = new IsoTreatmentZone { Code = 1 };
        var outer = new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 1 };
        outer.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 1, ValuePresentation = bare });
        zone.ProcessDataVariables.Add(outer);
        task.TreatmentZones.Add(zone);
        task.ProductAllocations.Add(new IsoProductAllocation { ValuePresentation = large });
        task.ProductAllocations.Add(new IsoProductAllocation { ValuePresentation = large });
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ValuePresentations.Add(bare);
        set.TaskData.ValuePresentations.Add(large);
        set.TaskData.Tasks.Add(task);

        var small = TaskOverview.Summary(set, bare);
        var big = TaskOverview.Summary(set, large);

        Assert.Equal(
            (null, new SummaryLine("Steps of 0.000000001", "stored -1 → 0"), new SummaryLine("Shown as whole numbers", "e.g. stored 999999999 → 1")),
            (small.Unit, small.Steps, small.Shown));
        Assert.Equal("setpoints in 1 treatment zone", Assert.Single(small.Tasks).Uses);
        // A step larger than the unit: the example is one step.
        Assert.Equal(
            (null, new SummaryLine("Steps of 100000000", "stored 1 → 0.0"), new SummaryLine("Shown with 1 decimal", "e.g. stored 2 → 100000000.0")),
            (big.Unit, big.Steps, big.Shown));
        Assert.Equal("quantities of 2 product allocations", Assert.Single(big.Tasks).Uses);

        // No whole number of steps makes a unit: the example is one step.
        var thirds = new IsoValuePresentation { Id = new IsoId("VPN", 4), Offset = 0, Scale = 0.3, NumberOfDecimals = 1, UnitDesignator = "kg" };
        Assert.Equal(new SummaryLine("Shown with 1 decimal", "e.g. stored 1 → 0.3 kg"), TaskOverview.Summary(set, thirds).Shown);

        // A scale with more than 9 decimals, as stated.
        var fine = new IsoValuePresentation { Id = new IsoId("VPN", 5), Offset = 0, Scale = 0.1234567891, NumberOfDecimals = 2 };
        Assert.Equal("Steps of 0.1234567891", TaskOverview.Summary(set, fine).Steps?.Text);

        // An example that rounds to 0 is left out, as is a stored value no file can hold.
        var coarse = new IsoValuePresentation { Id = new IsoId("VPN", 6), Offset = 0, Scale = 0.3, NumberOfDecimals = 0, UnitDesignator = "kg" };
        Assert.Equal(new SummaryLine("Shown as whole numbers", null), TaskOverview.Summary(set, coarse).Shown);
        var far = new IsoValuePresentation { Id = new IsoId("VPN", 7), Offset = int.MinValue, Scale = 0.00000000025, NumberOfDecimals = 0 };
        var farSummary = TaskOverview.Summary(set, far);
        Assert.Equal((new SummaryLine("Steps of 0.00000000025", null), new SummaryLine("Shown as whole numbers", null)), (farSummary.Steps, farSummary.Shown));

        // No steps, and so no example, without a usable scale.
        var unusable = TaskOverview.Summary(set, new IsoValuePresentation { Id = new IsoId("VPN", 3), Scale = 0 });
        Assert.Equal((null, null), (unusable.Steps, unusable.Shown));
    }

    [Fact]
    public async Task Leaves_out_the_values_of_a_value_presentation_the_file_lacks()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<VPN A=\"VPN1\" B=\"0\" D=\"2\" E=\"kg\"/></ISO11783_TaskData>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);

        var summary = TaskOverview.Summary(loaded.TaskDataSet, loaded.TaskDataSet.TaskData.ValuePresentations[0], loaded.Diagnostics);

        Assert.Equal(("kg", null, null), (summary.Unit, summary.Steps, summary.Shown));

        // Decimals missing: the steps stay, how a value is written goes.
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<VPN A=\"VPN1\" B=\"0\" C=\"0.01\" E=\"kg\"/></ISO11783_TaskData>"));
        var noDecimals = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);
        var partly = TaskOverview.Summary(noDecimals.TaskDataSet, noDecimals.TaskDataSet.TaskData.ValuePresentations[0], noDecimals.Diagnostics);
        Assert.Equal((new SummaryLine("Steps of 0.01 kg", null), null), (partly.Steps, partly.Shown));
    }

    [Fact]
    public void Names_what_a_partfield_holds_its_crop_and_its_tasks()
    {
        var variety = new IsoCropVariety { Id = new IsoId("CVT", 1), Designator = "Early" };
        var crop = new IsoCropType { Id = new IsoId("CTP", 1), Designator = "Winter wheat" };
        crop.Varieties.Add(variety);
        var partfield = new IsoPartfield { Id = new IsoId("PFD", 1), Designator = "Field", CropType = crop, CropVariety = variety };
        partfield.Polygons.Add(new IsoPolygon { Type = IsoPolygonType.Obstacle });
        partfield.Polygons.Add(new IsoPolygon { Type = IsoPolygonType.PartfieldBoundary });
        partfield.Polygons.Add(new IsoPolygon { Type = IsoPolygonType.Obstacle });
        partfield.Points.Add(new IsoPoint { Type = IsoPointType.Flag });
        var day = new DateTimeOffset(2027, 3, 16, 9, 0, 0, TimeSpan.FromHours(1));
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Running, Partfield = partfield };
        task.Times.Add(new IsoTime { Start = day, Type = IsoTimeType.Effective });
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.CropTypes.Add(crop);
        set.TaskData.Partfields.Add(partfield);
        set.TaskData.Tasks.Add(task);
        var row = TaskOverview.Field(set, partfield);

        var summary = TaskOverview.Summary(set, row, TaskOverview.Cards(set, row.Tasks));

        Assert.Equal(("Winter wheat", "Early"), (summary.Crop?.Text, summary.Variety?.Text));
        Assert.Equal(("boundary, 2 obstacles", "1 point"), (summary.Areas, summary.Others));
        Assert.Equal("running, 16 Mar 2027", Assert.Single(summary.Tasks).Note);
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
