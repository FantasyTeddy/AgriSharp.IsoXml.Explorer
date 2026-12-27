using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TimeLogTrackTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_track_of_the_example()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var timeLog = set.TaskData.Tasks[0].TimeLogs[0];

        var track = await TimeLogTrack.ReadAsync(set, timeLog, null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal(ExampleSet.TimeLogRecords, track.Records);
        Assert.Equal(ExampleSet.TimeLogRecords, track.Positions);
        // The positions lie 2.5 m apart along a pass, so none is left out; from one pass to the next is less than 100 m,
        // so the track does not break.
        Assert.Equal(ExampleSet.TimeLogRecords, track.Points);
        Assert.Equal([0], track.Parts);
        Assert.Empty(track.Problems);
        Assert.Null(track.NoTrack);
        Assert.Null(track.Drawn);
        var fields = (await FieldMap.ReadAsync(set, Token)).Bounds!;
        Assert.InRange(track.Bounds!.West, fields.West, fields.East);
        Assert.InRange(track.Bounds.North, fields.South, fields.North);
    }

    [Fact]
    public async Task Reads_the_track_of_the_mowing_within_the_meadow()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var mowing = set.TaskData.Tasks.Single(t => t.Designator == "Mowing");

        var track = await TimeLogTrack.ReadAsync(set, mowing.TimeLogs[0], null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal(ExampleSet.MowingRecords, track.Records);
        Assert.Empty(track.Problems);
        var boundary = mowing.Partfield!.Target!.Polygons.Single(p => p.Type == IsoPolygonType.PartfieldBoundary).LineStrings[0].Points;
        var (latitudes, longitudes) = (boundary.Select(p => p.Latitude!.Value).ToList(), boundary.Select(p => p.Longitude!.Value).ToList());
        Assert.InRange(track.Bounds!.West, longitudes.Min(), longitudes.Max());
        Assert.InRange(track.Bounds.East, longitudes.Min(), longitudes.Max());
        Assert.InRange(track.Bounds.South, latitudes.Min(), latitudes.Max());
        Assert.InRange(track.Bounds.North, latitudes.Min(), latitudes.Max());
    }

    [Fact]
    public async Task Reads_the_harvest_whose_totals_go_on_from_one_TimeLog_to_the_next()
    {
        var set = await ExampleSet.CreateAsync(Token);
        var harvest = set.TaskData.Tasks.Single(t => t.Designator == "Wheat harvest");
        Assert.Equal(ExampleSet.HarvestRecords.Count, harvest.TimeLogs.Count);

        var totalArea = 0;
        var totalMass = 0;
        DateTime? last = null;
        for (var i = 0; i < harvest.TimeLogs.Count; i++)
        {
            await using var reader = await set.OpenTimeLogAsync(harvest.TimeLogs[i], cancellationToken: Token);
            var records = 0;
            var logged = new HashSet<string>();
            await foreach (var record in reader.WithCancellation(Token))
            {
                records++;
                Assert.True(last is null || record.Time > last);
                last = record.Time;
                foreach (var value in record.Values)
                {
                    logged.Add(value.Definition.Ddi.ToString()!);
                    if (value.Definition.Ddi == IsoDdi.Parse("0074"))
                    {
                        Assert.True(value.Value > totalArea);
                        totalArea = value.Value;
                    }
                    else if (value.Definition.Ddi == IsoDdi.Parse("005A"))
                    {
                        Assert.True(value.Value > totalMass);
                        totalMass = value.Value;
                    }
                }
            }

            Assert.Equal(ExampleSet.HarvestRecords[i], records);
            // Yield, moisture, speed, cutting width, area and mass.
            Assert.Equal(["0043", "0054", "005A", "0063", "0074", "018D"], logged.Order(StringComparer.Ordinal));
            Assert.Empty(reader.Diagnostics);
        }

        // The whole field is harvested, to a few percent, at a yield wheat may have.
        var stated = (double)harvest.Partfield!.Target!.Area;
        Assert.InRange(totalArea / stated, 0.97, 1.03);
        Assert.InRange(totalMass * 10.0 / totalArea, 6, 9); // kg/m² to t/ha
    }

    [Theory]
    [InlineData("Mowing", IsoPolygonType.WaterSurface, IsoLineStringType.PolygonExterior)]
    [InlineData("Wheat harvest", IsoPolygonType.PartfieldBoundary, IsoLineStringType.PolygonInterior)]
    public async Task Drives_around_what_cannot_be_driven_through(string name, IsoPolygonType polygon, IsoLineStringType ring)
    {
        var set = await ExampleSet.CreateAsync(Token);
        var task = set.TaskData.Tasks.Single(t => t.Designator == name);
        var obstacle = task.Partfield!.Target!.Polygons.Single(p => p.Type == polygon).LineStrings.Single(l => l.Type == ring)
            .Points.Select(p => (Latitude: p.Latitude!.Value, Longitude: p.Longitude!.Value)).ToList();
        foreach (var timeLog in task.TimeLogs)
        {
            await using var reader = await set.OpenTimeLogAsync(timeLog, cancellationToken: Token);
            GeoPosition? last = null;
            await foreach (var record in reader.WithCancellation(Token))
            {
                var position = record.Position!.Value;
                // Neither a position nor the line drawn from the one before.
                for (var i = 0; i <= 10; i++)
                {
                    var from = last ?? position;
                    Assert.False(Inside(
                        from.Latitude + ((position.Latitude - from.Latitude) * i / 10),
                        from.Longitude + ((position.Longitude - from.Longitude) * i / 10)));
                }

                last = position;
            }
        }

        bool Inside(double latitude, double longitude) => obstacle.Zip(obstacle.Skip(1)).Count(edge =>
            (edge.First.Latitude > latitude) != (edge.Second.Latitude > latitude)
            && longitude < ((edge.Second.Longitude - edge.First.Longitude) * (latitude - edge.First.Latitude)
                / (edge.Second.Latitude - edge.First.Latitude)) + edge.First.Longitude) % 2 == 1;
    }

    [Fact]
    public async Task Reports_progress_at_each_pause()
    {
        var set = await WithTimeLogAsync([.. Enumerable.Range(0, 20).Select(i => (IsoPositionStatus.GnssFix, i))]);
        var reported = new List<double>();

        // No time to work: a pause after each record.
        await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], reported.Add, TimeSpan.Zero, Token);

        Assert.Equal(20, reported.Count);
        Assert.Equal(reported.Order(), reported);
        Assert.InRange(reported[^1], 0.9, 1);
    }

    [Fact]
    public async Task Breaks_the_track_where_the_position_was_lost()
    {
        var set = await WithTimeLogAsync(
            (IsoPositionStatus.GnssFix, 0),
            (IsoPositionStatus.GnssFix, 1),
            (IsoPositionStatus.NoGnssFix, 2),
            (IsoPositionStatus.RtkFloat, 3),
            (IsoPositionStatus.RtkFloat, 4));

        var track = await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal(5, track.Records);
        Assert.Equal(4, track.Positions);
        Assert.Equal([0, 2], track.Parts);
        Assert.Equal("The track breaks where a record has no usable position or two in a row lie more than 100 m apart.", track.Drawn);
    }

    [Fact]
    public async Task Leaves_a_stray_position_out_of_where_the_track_lies()
    {
        // The third position lies 100 km off: its own part of one position, which draws no line.
        var set = await WithTimeLogAsync(
            (IsoPositionStatus.GnssFix, 0), (IsoPositionStatus.GnssFix, 1), (IsoPositionStatus.GnssFix, 100_000), (IsoPositionStatus.GnssFix, 2), (IsoPositionStatus.GnssFix, 3));

        var track = await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal(5, track.Positions);
        Assert.Equal(4, track.Points);
        Assert.InRange(track.Bounds!.North, 50, 50.0001);
        Assert.StartsWith("The map shows 4 of its 5 positions, without those less than 0.5 m from the one before and single ones, which make no line. The track breaks", track.Drawn, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Says_that_positions_at_a_standstill_are_left_out()
    {
        var set = await WithTimeLogAsync(
            (IsoPositionStatus.GnssFix, 0), (IsoPositionStatus.GnssFix, 0), (IsoPositionStatus.GnssFix, 0), (IsoPositionStatus.GnssFix, 1), (IsoPositionStatus.GnssFix, 2));

        var track = await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal("The map shows 3 of its 5 positions, without those less than 0.5 m from the one before and single ones, which make no line.", track.Drawn);
    }

    [Fact]
    public async Task Draws_positions_whose_status_is_logged_as_not_available()
    {
        var set = await WithTimeLogAsync((IsoPositionStatus.NotAvailable, 0), (IsoPositionStatus.NotAvailable, 1), (IsoPositionStatus.NotAvailable, 2));

        var track = await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal(3, track.Positions);
        Assert.Equal(3, track.Points);
    }

    [Theory]
    [InlineData(0, 0, IsoPositionStatus.NotAvailable, false)]
    [InlineData(0, 0, IsoPositionStatus.GnssFix, false)]
    [InlineData(0, 0, null, false)]
    [InlineData(10, 0, IsoPositionStatus.GnssFix, true)]
    [InlineData(0, 51.5, IsoPositionStatus.NotAvailable, true)]
    [InlineData(214.7483647, 214.7483647, IsoPositionStatus.NotAvailable, false)]
    public void Takes_an_empty_position_as_none_whatever_its_status(double longitude, double latitude, IsoPositionStatus? status, bool usable) =>
        Assert.Equal(usable, TimeLogTrack.Usable(longitude, latitude, status));

    [Fact]
    public async Task Says_when_no_record_has_a_position()
    {
        var set = await WithTimeLogAsync((IsoPositionStatus.NoGnssFix, 0), (IsoPositionStatus.Error, 1));

        var track = await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal(0, track.Points);
        Assert.Null(track.Bounds);
        Assert.Equal("2 records, none with a position", track.NoTrack);
    }

    [Fact]
    public async Task Reads_one_track_at_a_time_and_stops_one_for_a_change_of_the_set()
    {
        var (_, opened) = await OpenAsync();
        var timeLog = opened.Set.TaskData.Tasks[0].TimeLogs[0];

        var read = await opened.ReadTrack(timeLog).Completion;
        Assert.Same(opened.ReadTrack(timeLog), opened.ReadTrack(timeLog));
        Assert.Equal(ExampleSet.TimeLogRecords, read!.Track!.Records);

        // A change of the set waits for a read that has begun: one that waits for the change is stopped.
        var other = await OpenAsync();
        var release = await other.Opened.HoldForChangeAsync();
        var waiting = other.Opened.ReadTrack(other.Opened.Set.TaskData.Tasks[0].TimeLogs[0]);
        var holding = other.Opened.HoldForChangeAsync();
        release();
        (await holding)();

        Assert.Null(await waiting.Completion);
        Assert.NotSame(waiting, other.Opened.ReadTrack(waiting.TimeLog));
    }

    [Fact]
    public async Task Ends_a_change_that_stops_a_read_waiting_for_an_earlier_change()
    {
        var (_, opened) = await OpenAsync();
        var release = await opened.HoldForChangeAsync();
        var waiting = opened.ReadTrack(opened.Set.TaskData.Tasks[0].TimeLogs[0]);

        // The second change stops the read, which waits for the first: it must not wait for it in turn.
        var holding = opened.HoldForChangeAsync();
        Assert.Null(await waiting.Completion.WaitAsync(TimeSpan.FromSeconds(10), Token));
        release();
        (await holding)();
    }

    [Fact]
    public async Task Says_why_a_track_cannot_be_read()
    {
        var (_, opened) = await OpenAsync();
        var timeLog = opened.Set.TaskData.Tasks[0].TimeLogs[0];
        timeLog.FileName = "TLG09999";

        var read = await opened.ReadTrack(timeLog).Completion;

        Assert.Null(read!.Track);
        Assert.NotNull(read.Failure);
    }

    [Fact]
    public async Task Names_the_TimeLogs_of_a_task_by_when_they_start()
    {
        var (_, opened) = await OpenAsync();
        var task = opened.Set.TaskData.Tasks[0];
        // Another TimeLog with the same records, one more, and one whose files are missing.
        task.TimeLogs.Add(new IsoTimeLog { FileName = task.TimeLogs[0].FileName, Type = IsoTimeLogType.Binary });
        task.TimeLogs.Add(new IsoTimeLog { FileName = opened.Set.TaskData.Tasks.Last(t => t.TimeLogs.Count > 0).TimeLogs[0].FileName, Type = IsoTimeLogType.Binary });
        task.TimeLogs.Add(new IsoTimeLog { FileName = "TLG09999", Type = IsoTimeLogType.Binary });
        var choices = TrackChoice.Of(opened.Set).Where(t => ReferenceEquals(t.Task, task)).ToList();

        var starts = await opened.ReadStartsAsync(task);

        Assert.Equal(3, starts!.Count);
        var first = (await opened.ReadTrack(task.TimeLogs[0]).Completion)!.Track!.Series.Start;
        Assert.Equal(first, starts[task.TimeLogs[0]]);
        Assert.Same(await opened.ReadStartsAsync(task), starts);
        var labels = TrackChoice.Labels(choices, starts);
        var name = task.TimeLogs[0].FileName;
        Assert.Equal($"{first:yyyy-MM-dd HH:mm:ss} ({name})", labels[0]);
        Assert.Equal(labels[0], labels[1]);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d$", labels[2]);
        Assert.Equal("TLG09999", labels[3]);
        // Until they are read, by their files.
        Assert.Equal(choices.Select(c => c.TimeLog.FileName), TrackChoice.Labels(choices, new Dictionary<IsoTimeLog, DateTime>()));
    }

    [Fact]
    public async Task Stops_reading_the_starts_for_a_change_of_the_set_or_another_task()
    {
        var (_, opened) = await OpenAsync();
        var tasks = opened.Set.TaskData.Tasks.Where(t => t.TimeLogs.Count > 0).ToList();

        // One that waits for a change is stopped for the next, and read again when asked for again.
        var release = await opened.HoldForChangeAsync();
        var waiting = opened.ReadStartsAsync(tasks[0]);
        var holding = opened.HoldForChangeAsync();
        Assert.Null(await waiting.WaitAsync(TimeSpan.FromSeconds(10), Token));
        var again = opened.ReadStartsAsync(tasks[0]);
        var releaseNext = await holding;

        // Another task's stop it too.
        var other = opened.ReadStartsAsync(tasks[1]);
        Assert.Null(await again.WaitAsync(TimeSpan.FromSeconds(10), Token));
        release();
        releaseNext();
        Assert.Single((await other)!);
        Assert.Single((await opened.ReadStartsAsync(tasks[0]))!);
    }

    [Fact]
    public async Task Keeps_a_value_as_last_recorded_until_a_record_holds_another()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Designator = "Made-up task" };
        set.TaskData.Tasks.Add(task);
        var value = new TimeLogValueDefinition(new IsoDdi(1), new IsoId("DET", 1));
        var never = new TimeLogValueDefinition(new IsoDdi(2), new IsoId("DET", 1));
        var header = new TimeLogHeader([value, never], new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Logged });
        await using (var log = set.CreateTimeLog(task, header))
        {
            int?[] logged = [null, 5, null, null, 0, null];
            for (var i = 0; i < logged.Length; i++)
            {
                var entry = new TimeLogEntry { Time = new DateTime(2027, 1, 1, 8, 0, i), Position = new GeoPosition(50 + (i / 111_195.0), 10), PositionStatus = IsoPositionStatus.RtkFixedInteger };
                if (logged[i] is { } now)
                {
                    entry.Values.Add(value, now);
                }

                await log.WriteAsync(entry, Token);
            }

            await log.CommitAsync(Token);
        }

        var track = await TimeLogTrack.ReadAsync(set, task.TimeLogs[0], null, TimeSpan.FromSeconds(1), Token);

        Assert.Equal([TrackThinner.NoValue, 5, 5, 5, 0, 0], track.Values[0]!);
        Assert.Null(track.Values[1]);
    }

    [Theory]
    [InlineData(0, 250_000)]
    [InlineData(40, 250_000)]
    [InlineData(100, 100_000)]
    [InlineData(255, 50_000)]
    public void Keeps_fewer_positions_with_many_values(int values, int positions) =>
        Assert.Equal(positions, TimeLogTrack.CapacityFor(values));

    // A set with a task whose TimeLog logs a position 1 m further north in each record, with the given status.
    private static async Task<TaskDataSet> WithTimeLogAsync(params (IsoPositionStatus Status, int Metres)[] records)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Designator = "Made-up task" };
        set.TaskData.Tasks.Add(task);
        var header = new TimeLogHeader(
            [],
            new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Logged });
        await using (var log = set.CreateTimeLog(task, header))
        {
            var time = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Unspecified);
            foreach (var (status, metres) in records)
            {
                var entry = new TimeLogEntry { Time = time, Position = new GeoPosition(50 + (metres / 111_195.0), 10), PositionStatus = status };
                await log.WriteAsync(entry, Token);
                time = time.AddSeconds(1);
            }

            await log.CommitAsync(Token);
        }

        return set;
    }

    private static async Task<(TaskDataSession Session, OpenedTaskData Opened)> OpenAsync()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        return (session, session.Current!);
    }
}
