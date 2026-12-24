using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TimeLogClockTests
{
    private static readonly DateTime Day = new(2027, 1, 2, 0, 0, 0, DateTimeKind.Unspecified);

    [Theory]
    [InlineData("19:30:25", "19:35:10", 120)] // begins 25 s before the first period
    [InlineData("19:35:50", "19:36:10", 120)] // begins with the second
    [InlineData("17:30:50", "17:35:00", 0)]
    [InlineData("23:15:50", "23:20:00", 345)] // UTC+5:45
    [InlineData("19:33:00", "19:35:00", null)] // begins with no period
    [InlineData("19:45:50", "19:46:00", null)] // a quarter of an hour late: UTC+2:15 is not in use
    [InlineData("19:30:50", "23:00:00", null)] // ends after the times worked
    public void Is_found_by_the_periods_worked(string start, string end, int? minutes)
    {
        var task = Task(TimeSpan.Zero, ("17:30:50", "17:35:39"), ("17:35:50", "17:36:17"));

        var offset = TimeLogClock.OffsetOf(task, Day + Time(start), Day + Time(end));

        Assert.Equal(minutes is { } m ? TimeSpan.FromMinutes(m) : null, offset);
    }

    [Fact]
    public void Is_the_offset_of_the_task_if_both_were_written_with_one_clock()
    {
        var task = Task(TimeSpan.FromHours(1), ("09:00:00", "09:39:12"));

        Assert.Equal(TimeSpan.FromHours(1), TimeLogClock.OffsetOf(task, Day + Time("09:00:00"), Day + Time("09:39:12")));
    }

    [Fact]
    public void Is_unknown_if_the_task_states_no_offset()
    {
        var task = Task(null, ("17:30:50", "17:35:39"));

        Assert.Null(TimeLogClock.OffsetOf(task, Day + Time("17:30:50"), Day + Time("17:35:00")));
    }

    [Fact]
    public void Is_unknown_if_several_offsets_fit()
    {
        var task = Task(TimeSpan.Zero, ("08:00:00", "08:10:00"), ("09:00:00", "12:00:00"));

        Assert.Null(TimeLogClock.OffsetOf(task, Day + Time("10:00:00"), Day + Time("10:05:00")));
    }

    private static TimeSpan Time(string text) => TimeSpan.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private static IsoTask Task(TimeSpan? offset, params (string Start, string Stop)[] periods)
    {
        var task = new IsoTask();
        foreach (var (start, stop) in periods)
        {
            task.Times.Add(new IsoTime
            {
                Start = new IsoDateTime(Day + Time(start), offset),
                Stop = new IsoDateTime(Day + Time(stop), offset),
                Type = IsoTimeType.Effective,
            });
        }

        return task;
    }
}
