using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The offset from UTC of the clock a TimeLog was written with. The TimeLog states none, but the times worked of its
/// task may: the clock is then found by comparing the two.
/// </summary>
internal static class TimeLogClock
{
    // How far the TimeLog may begin from the period it belongs to, or lie outside the times worked.
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(1);

    // The offsets in use, in minutes: whole hours from UTC-12 to UTC+14, and these. Any other says that the TimeLog began
    // some time after its period, not on another clock.
    private static readonly int[] PartHours = [-570, -210, -150, 210, 270, 330, 345, 390, 525, 570, 630, 765, 825];

    private static readonly TimeSpan Quarter = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The offset with which the TimeLog begins when a period worked does and lies within the times worked;
    /// <see langword="null"/> if none fits, several do, or the task's times state no offset.
    /// </summary>
    /// <param name="task">The task of the TimeLog.</param>
    /// <param name="start">The time of the first record, as written.</param>
    /// <param name="end">The time of the last record, as written, or a little before it.</param>
    public static TimeSpan? OffsetOf(IsoTask task, DateTime start, DateTime end)
    {
        var periods = task.Times.Where(t => t.Type == IsoTimeType.Effective && t.Start.Offset is not null).ToList();
        if (periods.Count == 0)
        {
            return null;
        }

        var first = periods.Min(p => Utc(p.Start));
        // Open at the end if a period does not state its stop with an offset.
        long? last = periods.All(p => p.Stop?.Offset is not null) ? periods.Max(p => Utc(p.Stop!.Value)) : null;
        var offsets = new HashSet<TimeSpan>();
        foreach (var period in periods)
        {
            var ahead = start.Ticks - Utc(period.Start);
            var offset = Quarter * Math.Round((double)ahead / Quarter.Ticks);
            if (Math.Abs(ahead - offset.Ticks) <= Tolerance.Ticks
                && InUse((int)offset.TotalMinutes)
                && start.Ticks - offset.Ticks >= first - Tolerance.Ticks
                && (last is null || end.Ticks - offset.Ticks <= last + Tolerance.Ticks))
            {
                offsets.Add(offset);
            }
        }

        return offsets.Count == 1 ? offsets.Single() : null;
    }

    private static bool InUse(int minutes) => (minutes % 60 == 0 && minutes is >= -12 * 60 and <= 14 * 60) || PartHours.Contains(minutes);

    private static long Utc(IsoDateTime time) => time.Value.Ticks - time.Offset!.Value.Ticks;
}
