namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TrackThinnerTests
{
    // About 0.1 m of latitude, in degrees.
    private const double Decimetre = 0.1 / 111_195;

    [Fact]
    public void Keeps_positions_at_least_the_spacing_apart_and_the_last_one()
    {
        var thinner = new TrackThinner(spacing: 0.5);
        for (var i = 0; i <= 12; i++)
        {
            thinner.Add(10, 50 + (i * Decimetre));
        }

        var (coordinates, parts, _, _) = thinner.Finish();

        // Every fifth position (0.5 m) and the last, 1.2 m from the first.
        Assert.Equal([0, 5, 10, 12], Latitudes(coordinates).Select(l => (int)Math.Round((l - 50) / Decimetre)));
        Assert.Equal([0], parts);
    }

    [Fact]
    public void Breaks_where_the_position_jumps_or_is_lost()
    {
        var thinner = new TrackThinner();
        thinner.Add(10, 50);
        thinner.Add(10, 50 + (10 * Decimetre));
        // 150 m on.
        thinner.Add(10, 50 + (1510 * Decimetre));
        thinner.Add(10, 50 + (1520 * Decimetre));
        thinner.Break();
        thinner.Add(10, 50 + (1530 * Decimetre));
        thinner.Add(10, 50 + (1540 * Decimetre));

        var (coordinates, parts, _, _) = thinner.Finish();

        Assert.Equal(6, coordinates.Length / 2);
        Assert.Equal([0, 2, 4], parts);
    }

    [Fact]
    public void Leaves_out_a_part_of_one_position()
    {
        var thinner = new TrackThinner();
        thinner.Add(10, 50);
        thinner.Break();
        thinner.Add(10, 51);
        thinner.Add(10, 51 + (10 * Decimetre));

        var (coordinates, parts, _, _) = thinner.Finish();

        Assert.Equal([51, 51 + (10 * Decimetre)], Latitudes(coordinates));
        Assert.Equal([0], parts);
    }

    [Fact]
    public void Doubles_the_spacing_to_stay_within_the_capacity()
    {
        var thinner = new TrackThinner(capacity: 100, spacing: 0.5);
        // 1,000 m in steps of 0.5 m.
        for (var i = 0; i <= 2_000; i++)
        {
            thinner.Add(10, 50 + (i * 5 * Decimetre));
            Assert.True(thinner.Count <= 100);
        }

        var (coordinates, parts, _, _) = thinner.Finish();

        Assert.Equal(16, thinner.Spacing);
        Assert.InRange(coordinates.Length / 2, 30, 100);
        Assert.Equal(50, Latitudes(coordinates)[0]);
        Assert.Equal(50 + (10_000 * Decimetre), Latitudes(coordinates)[^1], 12);
        Assert.Equal([0], parts);
        Assert.False(thinner.Cut);
    }

    [Fact]
    public void Thins_positions_that_lie_further_apart_than_the_spacing()
    {
        var thinner = new TrackThinner(capacity: 100, spacing: 0.5);
        // 3,000 m in steps of 3 m: doubling once to 1 m leaves out none.
        for (var i = 0; i <= 1_000; i++)
        {
            thinner.Add(10, 50 + (i * 30 * Decimetre));
        }

        var (coordinates, _, _, _) = thinner.Finish();

        Assert.False(thinner.Cut);
        Assert.InRange(coordinates.Length / 2, 30, 100);
        Assert.Equal(50 + (30_000 * Decimetre), Latitudes(coordinates)[^1], 12);
    }

    [Fact]
    public void Stops_taking_positions_when_only_the_ends_of_parts_are_left()
    {
        var thinner = new TrackThinner(capacity: 10);
        for (var i = 0; i < 20; i++)
        {
            thinner.Add(10, 50 + i);
            thinner.Add(10, 50 + i + (10 * Decimetre));
            thinner.Break();
        }

        Assert.True(thinner.Cut);
        Assert.Equal(11, thinner.Count);
    }

    [Fact]
    public void Keeps_the_time_of_each_kept_position_also_when_thinning_again()
    {
        // Positions a decimetre apart, each recorded at its index in seconds; too many for the capacity.
        var thinner = new TrackThinner(capacity: 4, spacing: 0.1);
        for (var i = 0; i <= 12; i++)
        {
            thinner.Add(10, 50 + (i * Decimetre), i * 1000);
        }

        var (coordinates, _, times, _) = thinner.Finish();

        Assert.Equal(coordinates.Length / 2, times.Length);
        Assert.Equal(Latitudes(coordinates).Select(l => Math.Round((l - 50) / Decimetre) * 1000), times);
    }

    private static double[] Latitudes(double[] coordinates) => [.. coordinates.Where((_, i) => i % 2 == 1)];

    [Fact]
    public void Keeps_the_values_with_their_positions_however_often_it_thins()
    {
        var thinner = new TrackThinner(capacity: 100, spacing: 0.5, values: 3);
        for (var i = 0; i < 1000; i++)
        {
            // A metre north each time. The first value is the position's number, the second begins at 500, the third never.
            thinner.Add(9, 47 + (i / 111_195.0), i, [i, i < 500 ? TrackThinner.NoValue : -i, TrackThinner.NoValue]);
        }

        var (_, _, times, values) = thinner.Finish();
        Assert.InRange(times.Length, 20, 101);
        Assert.Equal(times, values[0]!.Select(v => (double)v));
        Assert.Equal(times.Select(t => t < 500 ? TrackThinner.NoValue : -(int)t), values[1]!);
        Assert.Null(values[2]);
    }

    [Fact]
    public void Keeps_the_values_of_the_position_that_ends_a_part_and_leaves_out_those_of_a_lone_one()
    {
        var thinner = new TrackThinner(values: 1);
        thinner.Add(9, 47, 0, [1]);
        thinner.Break();
        thinner.Add(9, 47, 1, [2]);
        thinner.Add(9, 47.0001, 2, [3]);
        thinner.Add(9, 47.000101, 3, [4]);
        Assert.Equal([2, 3, 4], thinner.Finish().Values[0]!);
    }
}
