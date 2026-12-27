using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class MapStateTests
{
    [Fact]
    public async Task A_chosen_task_shows_its_grid_and_marks_its_partfield_and_other_elements_show_no_grid()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, null);
        await state.ReadGridAsync();
        Assert.Null(state.GridChoice);

        var task = Task(opened, "Top dressing");
        state.Show(opened, task);
        Assert.True(state.GridPending);
        await state.ReadGridAsync();
        Assert.Same(opened.Grids[1], state.GridChoice);
        Assert.Same(state.GridChoice, state.TaskGrid);
        Assert.NotNull(state.GridMap);
        var changes = state.Changes();
        Assert.True(changes.Reveal);
        Assert.Same(task.Partfield!.Target, state.Chosen);
        Assert.Equal(("PFD2", true, true), (changes.Address, changes.Mark, changes.BringIntoView));
        Drawn(state);

        // A partfield, even the task's own: no grid, so that the map shows nothing of a task not chosen.
        state.Show(opened, task.Partfield.Target);
        Assert.True(state.GridPending);
        await state.ReadGridAsync();
        Assert.Null(state.GridChoice);
        Assert.Equal((true, null), (state.Changes().Grid, state.Changes().GridMap));

        // A task without a grid shows none either, and marks its partfield.
        state.Show(opened, Task(opened, "Spring fertilizing"));
        await state.ReadGridAsync();
        state.Show(opened, Task(opened, "Mowing"));
        Assert.True(state.GridPending);
        await state.ReadGridAsync();
        Assert.Null(state.GridMap);
        Assert.Null(state.TaskGrid);
        Assert.Equal("PFD3", state.Changes().Address);
    }

    [Fact]
    public async Task Offers_the_tracks_of_the_chosen_task()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, null);
        Assert.Empty(state.TaskTracks);

        state.Show(opened, Task(opened, "Top dressing"));
        Assert.Empty(state.TaskTracks);
        state.Show(opened, Task(opened, "Spring fertilizing"));
        Assert.Single(state.TaskTracks);
        state.Show(opened, Task(opened, "Mowing"));
        Assert.Equal("Mowing", Assert.Single(state.TaskTracks).Title);
    }

    [Fact]
    public async Task Brings_the_track_of_another_file_into_view()
    {
        var (_, first) = await OpenAsync();
        var (_, second) = await OpenAsync();
        var state = new MapState();
        state.Show(first, Task(first, "Mowing"));
        await state.ReadTrackAsync(() => { });
        Drawn(state);
        state.SendingTrack(state.Changes());
        Assert.False(state.Changes().RevealTrack);

        // Its task is chosen at once, without a moment in which nothing is.
        state.Show(second, Task(second, "Spring fertilizing"));
        Assert.True(state.TrackPending);
        await state.ReadTrackAsync(() => { });

        Assert.Same(Task(second, "Spring fertilizing"), state.TrackChoice!.Task);
        Assert.True(state.Changes().RevealTrack);
    }

    [Fact]
    public async Task The_grid_switch_hides_grids_until_it_is_switched_on_again()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        var task = Task(opened, "Spring fertilizing");
        state.Show(opened, task);
        await state.ReadGridAsync();
        Drawn(state);

        state.ShowGrid(false);
        Assert.True(state.GridPending);
        await state.ReadGridAsync();
        Assert.Equal((true, null), (state.Changes().Grid, state.Changes().GridMap));
        Assert.NotNull(state.TaskGrid);
        Drawn(state);

        // Choosing the task again, or another, keeps the grids hidden.
        state.Follow(task);
        Assert.False(state.GridPending);
        state.Show(opened, Task(opened, "Top dressing"));
        Assert.False(state.GridPending);

        state.ShowGrid(true);
        await state.ReadGridAsync();
        var changes = state.Changes();
        Assert.True(changes.Grid);
        Assert.Same(opened.Grids[1], state.GridChoice);
        Assert.True(changes.Reveal);
    }

    [Fact]
    public async Task A_revision_keeps_the_grid_of_the_same_task_read_again()
    {
        var (session, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Top dressing"));
        await state.ReadGridAsync();
        Drawn(state);

        await session.ConvertAsync(IsoVersion.V3);
        var revision = session.Current!;
        state.Show(revision, Task(revision, "Top dressing"));

        Assert.True(state.GridPending);
        Assert.Same(revision.Grids[1], state.GridChoice);
        await state.ReadGridAsync();
        var changes = state.Changes();
        Assert.True(changes.Fields);
        Assert.True(changes.Grid);
        Assert.False(changes.Reveal);
    }

    [Fact]
    public async Task Forgets_a_grid_read_that_ends_after_another_choice()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        // Reads wait while the set is held, e.g. during a conversion.
        var release = await opened.HoldForChangeAsync();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        var reading = state.ReadGridAsync();
        state.Show(opened, Task(opened, "Top dressing"));
        release();
        await reading;

        Assert.Same(opened.Grids[1], state.GridChoice);
        Assert.Null(state.GridMap);
        Assert.True(state.GridPending);
    }

    [Fact]
    public async Task Tells_the_map_the_partfields_related_to_the_scope_and_fits_to_them_once_per_element()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        var index = ScopeIndex.Build(opened.Set);
        var farm = opened.Set.TaskData.Farms.Single(f => f.Designator == "River Farm");
        state.Show(opened, null);
        var none = state.Changes();
        Assert.False(none.Scope);
        state.FieldsSent(none);

        state.Show(opened, farm, index.Of(farm));
        var scoped = state.Changes();
        Assert.Equal((true, true), (scoped.Scope, scoped.FitScope));
        Assert.Equal(["PFD3"], scoped.Related!);
        state.FieldsSent(scoped);
        Assert.False(state.Changes().Scope);

        // New contents of the same element, e.g. once the TimeLogs are read: told again, without moving the map.
        var again = ScopeIndex.Build(opened.Set).Of(farm);
        state.Show(opened, farm, again);
        Assert.Equal((true, false), (state.Changes().Scope, state.Changes().FitScope));
        state.FieldsSent(state.Changes());

        // Cleared: the map is told, and does not move.
        state.Show(opened, farm);
        var cleared = state.Changes();
        Assert.Equal((true, false, null), (cleared.Scope, cleared.FitScope, cleared.Related));
        state.FieldsSent(cleared);

        // A new map starts without one.
        state.Show(opened, farm, again);
        state.FieldsSent(state.Changes());
        Assert.False(state.Changes().Scope);
        state.MapRemoved();
        Assert.Equal((true, true, true), (state.Changes().Fields, state.Changes().Scope, state.Changes().FitScope));
    }

    [Fact]
    public async Task Brings_a_partfield_into_view_only_when_chosen_elsewhere()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        var partfields = opened.Set.TaskData.Partfields;
        state.Show(opened, partfields[0]);

        var first = state.Changes();
        Assert.Equal(new MapChanges(opened, true, opened.Fields, true, "PFD1", true, false, null, false, false, null, false, OtherTracks: [], AddedTracks: []), first);
        state.FieldsSent(first);
        Assert.Equal(new MapChanges(opened, false, opened.Fields, false, "PFD1", true, false, null, false, false, null, false, true, OtherTracks: [], AddedTracks: []), state.Changes());

        state.Clicked("PFD2");
        state.Show(opened, partfields[1]);
        var clicked = state.Changes();
        Assert.Equal((true, "PFD2", false), (clicked.Mark, clicked.Address, clicked.BringIntoView));
        state.FieldsSent(clicked);

        // Chosen elsewhere again: brought into view.
        state.Show(opened, partfields[0]);
        Assert.True(state.Changes().BringIntoView);

        // A new map is told everything again.
        state.MapRemoved();
        Assert.Equal((true, true), (state.Changes().Fields, state.Changes().Mark));
    }

    [Fact]
    public async Task Tries_a_failed_map_again_for_another_revision()
    {
        var (session, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, null);
        state.MapFailed("No WebGL.");

        state.Show(opened, null);
        Assert.Equal("No WebGL.", state.Failure);

        await session.ConvertAsync(IsoVersion.V3);
        state.Show(session.Current!, null);
        Assert.Null(state.Failure);
    }

    [Fact]
    public async Task Describes_a_clicked_cell_and_a_grid_the_map_cannot_draw()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        await state.ReadGridAsync();

        // A cell holds its south and west edge; the grid's east edge belongs to its last column.
        var bounds = state.GridMap!.Bounds;
        Assert.False(state.Inspect(new GeoPosition(bounds.South - 0.0001, bounds.West)));
        Assert.False(state.Inspect(new GeoPosition(bounds.North + 0.0001, bounds.West)));
        Assert.False(state.Inspect(new GeoPosition(bounds.South, bounds.East + 0.0001)));
        Assert.Null(state.ClickedCell);
        Assert.True(state.Inspect(new GeoPosition(bounds.South, bounds.West)));
        Assert.StartsWith("Row 1, column 1", state.CellText(null), StringComparison.Ordinal);
        Assert.True(state.Inspect(new GeoPosition(bounds.South, bounds.East)));
        Assert.Equal((0, state.GridMap.Columns - 1), state.ClickedCell);

        // Its tip closed: no cell is read.
        state.CloseCell();
        Assert.Null(state.CellText(null));

        var changes = state.Changes();
        state.SendingGrid(changes);
        state.GridNotDrawn(changes, "Too large for this device.");
        Assert.Null(state.GridMap);
        Assert.Equal("Too large for this device.", state.GridFailure);
    }

    [Fact]
    public async Task A_failure_to_draw_one_grid_leaves_a_grid_read_meanwhile()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        await state.ReadGridAsync();
        var first = state.Changes();
        state.SendingGrid(first);

        // While the map was told the first grid, the second was chosen and read.
        state.Show(opened, Task(opened, "Top dressing"));
        await state.ReadGridAsync();
        state.GridNotDrawn(first, "Too large for this device.");

        Assert.NotNull(state.GridMap);
        Assert.Null(state.GridFailure);
        var second = state.Changes();
        Assert.True(second.Grid);
        Assert.True(second.Reveal);
    }

    [Fact]
    public async Task Tells_the_map_a_revision_that_arrived_while_it_was_told_a_choice()
    {
        var (session, opened) = await OpenAsync();
        var state = new MapState();
        var partfields = opened.Set.TaskData.Partfields;
        state.Show(opened, partfields[0]);
        state.FieldsSent(state.Changes());
        state.Show(opened, partfields[1]);
        var changes = state.Changes();
        Assert.False(changes.Fields);

        await session.ConvertAsync(IsoVersion.V3);
        state.Show(session.Current!, session.Current!.Set.TaskData.Partfields[1]);
        state.FieldsSent(changes);

        Assert.True(state.Changes().Fields);
    }

    [Fact]
    public async Task Follows_a_task_to_its_track_and_tells_the_map_once()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        Assert.True(state.TrackPending);

        await state.ReadTrackAsync(() => { });

        Assert.Same(opened.Tracks[0], state.TrackChoice);
        Assert.Equal(ExampleSet.TimeLogRecords, state.Track!.Records);
        Assert.Null(state.TrackProgress);
        var changes = state.Changes();
        Assert.Equal((true, true), (changes.Track, changes.RevealTrack));
        state.SendingTrack(changes);
        Assert.False(state.Changes().Track);

        // A task without a TimeLog: the map is told to show no track.
        state.Show(opened, Task(opened, "Top dressing"));
        Assert.True(state.TrackPending);
        await state.ReadTrackAsync(() => { });
        Assert.Null(state.Track);
        changes = state.Changes();
        Assert.Equal((true, null), (changes.Track, changes.TimeLogTrack));
        state.SendingTrack(changes);

        // Switched off, the map draws no track, nor that of the next task chosen; the TimeLog is read all the same.
        state.Show(opened, Task(opened, "Spring fertilizing"));
        state.ShowTrack(false);
        await state.ReadTrackAsync(() => { });
        Assert.Same(state.TrackChoice, state.TimeLog!.Choice);
        Assert.False(state.Changes().Track);
        state.Show(opened, Task(opened, "Mowing"));
        await state.ReadTrackAsync(() => { });
        Assert.Equal(ExampleSet.MowingRecords, state.TimeLog!.Track.Records);
        Assert.False(state.Changes().Track);

        // Switched on again, it is drawn and brought into view, without reading it again.
        state.ShowTrack(true);
        Assert.False(state.TrackPending);
        changes = state.Changes();
        Assert.Equal((true, true), (changes.Track, changes.RevealTrack));
        Assert.Same(state.Track, changes.TimeLogTrack);
        state.SendingTrack(changes);

        // Switched off, the map is told to show none; the TimeLog stays.
        state.ShowTrack(false);
        Assert.Equal((true, null), (state.Changes().Track, state.Changes().TimeLogTrack));
        Assert.NotNull(state.TimeLog);
        Assert.True(state.HasTrack);
    }

    [Fact]
    public async Task Reads_a_TimeLog_again_after_a_change_that_did_not_come_about()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        var release = await opened.HoldForChangeAsync();
        var reading = state.ReadTrackAsync(() => { });
        var holding = opened.HoldForChangeAsync();
        await reading;
        Assert.Null(state.TimeLog);
        Assert.True(state.TrackPending);

        release();
        (await holding)();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        await state.ReadTrackAsync(() => { });
        Assert.NotNull(state.TimeLog);
        Assert.False(state.TrackPending);
    }

    [Fact]
    public async Task Does_not_draw_the_track_of_the_task_chosen_before()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.ShowTrack(false);
        state.Show(opened, Task(opened, "Spring fertilizing"));
        await state.ReadTrackAsync(() => { });

        // Switched on while the next task's TimeLog is still to be read.
        state.Show(opened, Task(opened, "Mowing"));
        state.ShowTrack(true);
        Assert.Null(state.Changes().TimeLogTrack);

        await state.ReadTrackAsync(() => { });
        Assert.Equal((true, true), (state.Changes().Track, state.Changes().RevealTrack));
        Assert.Equal(ExampleSet.MowingRecords, state.Changes().TimeLogTrack!.Records);
    }

    [Fact]
    public async Task Draws_the_tracks_of_the_other_TimeLogs_of_the_task_after_the_chosen_one()
    {
        var (opened, task) = await OpenSeveralAsync();
        var state = new MapState();
        state.Show(opened, task);
        await state.ReadTrackAsync(() => { });
        Assert.Empty(state.OthersOnMap);
        Assert.False(state.Changes().Others);
        Assert.True(state.OthersPending);

        // One after another; the one that cannot be read is left out.
        var drawn = new List<int>();
        await state.ReadOthersAsync(() => drawn.Add(state.OthersOnMap.Count));
        Assert.Equal([1, 1], drawn);
        var other = Assert.Single(state.OthersOnMap);
        Assert.StartsWith("TimeLog 20", other.Title, StringComparison.Ordinal);
        var changes = state.Changes();
        Assert.Equal((true, true), (changes.Others, changes.RevealOthers));
        Assert.Same(other.Track, Assert.Single(changes.AddedTracks!).Track);
        state.SendingOthers(changes);
        Assert.False(state.Changes().Others);

        // Switched off and on again, they do not move the map.
        state.ShowTrack(false);
        Assert.Equal((true, 0), (state.Changes().Others, state.Changes().OtherTracks!.Count));
        state.ShowTrack(true);
        Assert.False(state.Changes().RevealOthers);

        // Clicked on the map: it is the chosen one, at once, and the first one of the others.
        state.ChooseOther(other.Id);
        Assert.True(state.TrackPending);
        await state.ReadTrackAsync(() => { });
        Assert.Same(other.Track, state.TrackOnMap);
        changes = state.Changes();
        Assert.Equal((false, false), (changes.RevealTrack, changes.RevealOthers));
        Assert.Same(opened.Tracks[0].TimeLog, state.TaskTracks[0].TimeLog);
        Assert.Equal(0, Assert.Single(changes.AddedTracks!).Id);

        // Another task has its own.
        state.Show(opened, Task(opened, "Mowing"));
        Assert.Empty(state.OthersOnMap);
    }

    [Fact]
    public async Task Reads_the_other_TimeLogs_only_while_tracks_are_on()
    {
        var (opened, task) = await OpenSeveralAsync();
        var state = new MapState();
        state.ShowTrack(false);
        state.Show(opened, task);
        await state.ReadTrackAsync(() => { });
        await state.ReadOthersAsync(() => Assert.Fail("Not read while tracks are off."));
        Assert.Null(opened.ResultOf(task.TimeLogs[1]));
        Assert.True(state.HasTrack);

        // Switched on, and off again while one is read: that one is finished, the next waits.
        state.ShowTrack(true);
        var reading = state.ReadOthersAsync(() => { });
        state.ShowTrack(false);
        await reading;
        Assert.NotNull(opened.ResultOf(task.TimeLogs[1]));
        Assert.Null(opened.ResultOf(task.TimeLogs[2]));
        Assert.Empty(state.OthersOnMap);
        Assert.True(state.OthersPending);

        state.ShowTrack(true);
        await state.ReadOthersAsync(() => { });
        Assert.NotNull(opened.ResultOf(task.TimeLogs[2]));
        Assert.Single(state.OthersOnMap);
    }

    [Fact]
    public async Task Stops_reading_the_other_TimeLogs_for_one_just_chosen()
    {
        var (opened, task) = await OpenSeveralAsync();
        var state = new MapState();
        state.Show(opened, task);
        await state.ReadTrackAsync(() => { });
        var others = state.ReadOthersAsync(() => Assert.Fail("Stopped for the one chosen."));

        state.ChooseTrack(2);
        await state.ReadTrackAsync(() => { });
        await others;
        Assert.NotNull(state.TrackFailure);
        Assert.True(state.OthersPending);
        await state.ReadOthersAsync(() => { });
        Assert.Equal(2, state.OthersOnMap.Count);
    }

    [Fact]
    public async Task Stops_reading_the_TimeLogs_of_a_task_left_for_one_read_before()
    {
        var (opened, task) = await OpenSeveralAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Mowing"));
        await state.ReadTrackAsync(() => { });
        state.Show(opened, task);
        await state.ReadTrackAsync(() => { });

        // Held back, so that it is still being read when the task is left.
        var release = await opened.HoldForChangeAsync();
        var others = state.ReadOthersAsync(() => Assert.Fail("Stopped for the other task."));
        state.Show(opened, Task(opened, "Mowing"));
        await state.ReadTrackAsync(() => { });
        release();
        await others;
        Assert.Null(opened.ResultOf(task.TimeLogs[1]));
        Assert.NotNull(state.Track);
    }

    [Fact]
    public async Task Names_a_track_anew_when_another_turns_out_to_start_at_the_same_time()
    {
        var (opened, task) = await OpenSeveralAsync();
        task.TimeLogs[2].FileName = task.TimeLogs[1].FileName;
        var state = new MapState();
        state.Show(opened, task);
        await state.ReadTrackAsync(() => { });
        state.ChooseValue(0);
        var titles = new List<string[]>();
        await state.ReadOthersAsync(() =>
        {
            var changes = state.Changes();
            titles.Add([.. changes.AddedTracks!.Select(t => t.Title)]);
            Assert.True(changes.Colour);
            state.SendingOthers(changes);
            state.SendingColours(changes);
        });
        Assert.Equal([1, 2], titles.Select(t => t.Length));
        Assert.NotEqual(titles[0][0], titles[1][0]);
        Assert.False(state.Changes().Others);
    }

    // The example, whose first task with a TimeLog gets a second, that of another task, and a third that cannot be read.
    private static async Task<(OpenedTaskData Opened, IsoTask Task)> OpenSeveralAsync()
    {
        var (_, opened) = await OpenAsync();
        var task = opened.Set.TaskData.Tasks.First(t => t.TimeLogs.Count > 0);
        var other = opened.Set.TaskData.Tasks.Last(t => t.TimeLogs.Count > 0).TimeLogs[0];
        task.TimeLogs.Add(new IsoTimeLog { FileName = other.FileName, Type = IsoTimeLogType.Binary });
        task.TimeLogs.Add(new IsoTimeLog { FileName = "TLG09999", Type = IsoTimeLogType.Binary });
        return (opened, task);
    }

    [Fact]
    public async Task Keeps_pinned_values_in_their_order_and_through_a_task_that_does_not_log_them()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.TogglePin(0);
        Assert.Empty(state.Pinned);
        state.Show(opened, Task(opened, "Wheat harvest"));
        await state.ReadTrackAsync(() => { });

        var logged = state.Track!.Series.Logged;
        int IndexOf(ushort ddi) => Enumerable.Range(0, logged.Count).Single(i => logged[i].Definition.Ddi?.Value == ddi);
        var (moisture, yield) = (IndexOf(0x63), IndexOf(0x54));
        state.TogglePin(moisture);
        state.TogglePin(yield);
        state.TogglePin(99);
        Assert.Equal([moisture, yield], state.Pinned);
        // Another of its TimeLogs may list them elsewhere.
        var titles = state.Pinned.Select(i => state.Track!.Series.Logged[i].Title(null)).ToList();
        state.ChooseTrack(2);
        await state.ReadTrackAsync(() => { });
        Assert.Equal(titles, state.Pinned.Select(i => state.Track!.Series.Logged[i].Title(null)));

        state.Show(opened, Task(opened, "Mowing"));
        await state.ReadTrackAsync(() => { });
        Assert.Empty(state.Pinned);
        state.Show(opened, Task(opened, "Wheat harvest"));
        await state.ReadTrackAsync(() => { });
        Assert.Equal([moisture, yield], state.Pinned);
        state.TogglePin(moisture);
        Assert.Equal([yield], state.Pinned);

        // Another file starts without pins.
        var (_, another) = await OpenAsync();
        state.Show(another, Task(another, "Wheat harvest"));
        await state.ReadTrackAsync(() => { });
        Assert.Empty(state.Pinned);
    }

    [Fact]
    public async Task Colours_the_tracks_by_a_value_that_other_TimeLogs_and_tasks_keep_if_they_log_it()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Wheat harvest"));
        await state.ReadTrackAsync(() => { });
        Assert.Null(state.Colours);
        state.ChooseValue(0);
        var alone = state.Colours!;
        Assert.Equal("Yield", alone.Legend(null).Title);
        Assert.Equal(state.Track!.Points, alone.Codes!.Length);
        Assert.Same(alone, state.Changes().Colours);
        state.SendingColours(state.Changes());
        Assert.False(state.Changes().Colour);

        // The others once read: one scale for all.
        await state.ReadOthersAsync(() => { });
        Assert.True(state.Changes().Colour);
        Assert.Equal(state.OthersOnMap.Select(o => o.Track.Points), state.Colours!.OtherCodes.Select(c => c.Length));
        var labels = state.Colours.Legend(null).Keys.Select(k => k.Label).ToList();

        // Another of its TimeLogs keeps the value and the scale.
        state.ChooseTrack(2);
        await state.ReadTrackAsync(() => { });
        Assert.Contains(state.TimeLog!.Track.Series.Logged, v => ReferenceEquals(v, state.Value));
        Assert.Equal(labels, state.Colours!.Legend(null).Keys.Select(k => k.Label));

        // Tracks switched off: the value stays chosen, for its chart.
        state.ShowTrack(false);
        Assert.Null(state.Colours);
        Assert.NotNull(state.Value);
        state.ShowTrack(true);
        Assert.NotNull(state.Colours);

        // A task whose TimeLog does not log it: all values, until one that logs it is back.
        state.Show(opened, Task(opened, "Mowing"));
        await state.ReadTrackAsync(() => { });
        Assert.Null(state.Value);
        Assert.Null(state.Colours);
        state.Show(opened, Task(opened, "Wheat harvest"));
        await state.ReadTrackAsync(() => { });
        Assert.Equal("Yield", state.Colours!.Legend(null).Title);

        // One that cannot be read offers no values: none is chosen until another is.
        var (_, again) = await OpenAsync();
        Task(again, "Wheat harvest").TimeLogs.Add(new IsoTimeLog { FileName = "TLG09999", Type = IsoTimeLogType.Binary });
        state.Show(again, Task(again, "Wheat harvest"));
        await state.ReadTrackAsync(() => { });
        state.ChooseValue(0);
        state.ChooseTrack(3);
        await state.ReadTrackAsync(() => { });
        Assert.NotNull(state.TrackFailure);
        Assert.Null(state.Value);
        state.ChooseTrack(0);
        await state.ReadTrackAsync(() => { });
        Assert.NotNull(state.Value);

        state.ChooseValue(0);
        state.ChooseValue(99);
        Assert.NotNull(state.Value);
        state.ChooseValue(null);
        Assert.Null(state.Value);
    }

    [Fact]
    public async Task Keeps_a_TimeLog_whose_track_the_map_cannot_draw()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        await state.ReadTrackAsync(() => { });
        var changes = state.Changes();
        state.SendingTrack(changes);

        state.TrackNotDrawn(changes, "Too large for this device.");

        Assert.Equal("Too large for this device.", state.TrackNotDrawnReason);
        Assert.Null(state.TrackFailure);
        Assert.NotNull(state.TimeLog);
        Assert.Equal((true, null), (state.Changes().Track, state.Changes().TimeLogTrack));

        // Switched off and on, it is tried again; another TimeLog is not affected.
        state.ShowTrack(false);
        state.ShowTrack(true);
        Assert.NotNull(state.TrackOnMap);
        state.TrackNotDrawn(changes, "Too large for this device.");
        state.Show(opened, Task(opened, "Mowing"));
        await state.ReadTrackAsync(() => { });
        Assert.Null(state.TrackNotDrawnReason);
        Assert.NotNull(state.TrackOnMap);
    }

    [Fact]
    public async Task Keeps_the_track_for_a_new_revision_and_reads_it_again()
    {
        var (session, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        await state.ReadTrackAsync(() => { });
        var first = state.Track;

        await session.ConvertAsync(IsoVersion.V3);
        state.Show(session.Current!, Task(opened, "Spring fertilizing"));

        Assert.True(state.TrackPending);
        await state.ReadTrackAsync(() => { });
        Assert.NotNull(state.Track);
        Assert.NotSame(first, state.Track);
    }

    [Fact]
    public async Task Drops_a_track_read_for_a_choice_made_before()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        var release = await opened.HoldForChangeAsync();
        var reading = state.ReadTrackAsync(() => { });

        state.Show(opened, null);
        await state.ReadTrackAsync(() => { });
        release();
        await reading;

        Assert.Null(state.TrackChoice);
        Assert.Null(state.Track);
        Assert.Null(state.TrackProgress);
    }

    [Fact]
    public async Task Stops_a_read_when_no_track_is_chosen_and_keeps_progress_for_the_same_track_asked_again()
    {
        var (_, opened) = await OpenAsync();
        var state = new MapState();
        state.Show(opened, Task(opened, "Spring fertilizing"));
        var release = await opened.HoldForChangeAsync();
        var first = state.ReadTrackAsync(() => { });
        var timeLog = state.TrackChoice!.TimeLog;
        var reading = opened.ReadTrack(timeLog);

        // None stops the read.
        state.Show(opened, null);
        await state.ReadTrackAsync(() => { });
        Assert.Null(await reading.Completion);

        // The same track again, read anew: the first call, ending with the stopped read, leaves the new one alone.
        state.Show(opened, Task(opened, "Spring fertilizing"));
        var again = state.ReadTrackAsync(() => { });
        await first;
        Assert.NotNull(state.TrackProgress);
        release();
        await again;
        Assert.NotNull(state.Track);
        Assert.Null(state.TrackProgress);
    }

    [Fact]
    public async Task Keeps_the_map_in_place_between_tracks_of_a_set_without_boundaries_or_grids()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        foreach (var field in set.TaskData.Partfields)
        {
            field.Polygons.Clear();
            field.LineStrings.Clear();
            field.Points.Clear();
            field.GuidanceGroups.Clear();
        }

        foreach (var task in set.TaskData.Tasks)
        {
            task.Grids.Clear();
        }

        using var zip = new MemoryStream();
        await set.SaveZipAsync(zip, cancellationToken: TestContext.Current.CancellationToken);
        var bytes = zip.ToArray();
        var session = new TaskDataSession();
        await session.OpenAsync("tracks.zip", () => TaskDataOpener.OpenFileAsync("tracks.zip", bytes.Length, new MemoryStream(bytes)));
        var state = new MapState();
        state.Show(session.Current!, null);
        Assert.Null(state.Extent);

        var fertilizing = Task(session.Current!, "Spring fertilizing");
        state.Show(session.Current!, fertilizing);
        await state.ReadTrackAsync(() => { });
        var extent = state.Extent;
        Assert.NotNull(extent);

        // No track, or another being read: the map stays where it was rather than going away.
        state.Show(session.Current!, null);
        await state.ReadTrackAsync(() => { });
        Assert.Equal(extent, state.Extent);
        state.Show(session.Current!, fertilizing);
        Assert.True(state.TrackPending);
        Assert.Equal(extent, state.Extent);
        await state.ReadTrackAsync(() => { });

        // A converted revision reads the track again, in the same place.
        await session.ConvertAsync(IsoVersion.V3);
        state.Show(session.Current!, Task(session.Current!, "Spring fertilizing"));
        Assert.True(state.TrackPending);
        state.Show(session.Current!, null);
        await state.ReadTrackAsync(() => { });
        Assert.Equal(extent, state.Extent);

        // Another set does not lie where this one's track did.
        var other = new TaskDataSession();
        await other.OpenAsync("tracks.zip", () => TaskDataOpener.OpenFileAsync("tracks.zip", bytes.Length, new MemoryStream(bytes)));
        state.Show(other.Current!, null);
        await state.ReadTrackAsync(() => { });
        Assert.Null(state.Extent);
    }

    private static async Task<(TaskDataSession Session, OpenedTaskData Opened)> OpenAsync()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        return (session, session.Current!);
    }

    private static IsoTask Task(OpenedTaskData opened, string name) => opened.Set.TaskData.Tasks.Single(t => t.Designator == name);

    private static void Drawn(MapState state)
    {
        var changes = state.Changes();
        state.FieldsSent(changes);
        state.SendingGrid(changes);
    }
}
