using System.Runtime.InteropServices;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// Thins the positions of a track while they are read, so that the memory it takes stays bounded for any number of
/// positions: a position is kept if it lies at least <see cref="Spacing"/> from the last kept one. Whenever more than
/// the capacity are kept, the spacing doubles until the kept positions, thinned again, fit; at most one more than the
/// capacity is kept. The first and last position of each part are always kept, so the last may lie closer.
/// </summary>
/// <remarks>
/// Distances are computed on a sphere with the equirectangular approximation, which is close enough over the few
/// metres compared here. A track breaks into parts where <see cref="Break"/> is called, e.g. where the position was
/// lost, and where two positions in a row lie further apart than the break distance: a gap in the recording or a jump.
/// </remarks>
public sealed class TrackThinner
{
    private const double EarthRadius = 6_371_008.8;
    private const double MetresPerDegree = EarthRadius * Math.PI / 180;

    private readonly int _capacity;
    private readonly double _breakDistance;

    // Longitude and latitude of each kept position, in turn; the time of each; the index of each part's first position.
    private readonly List<double> _coordinates = [];
    private readonly List<double> _times = [];
    private readonly List<int> _parts = [];

    private bool _inPart;
    private (double Longitude, double Latitude) _lastKept;
    private (double Longitude, double Latitude) _lastAdded;

    // The values recorded at each kept position, a list for each value once it was recorded.
    private readonly List<int>?[] _values;
    private readonly int[] _endValues;

    // The last position added that was not kept, with its time: it ends the part if no other follows.
    private ((double Longitude, double Latitude) Position, double Time)? _end;

    // The defaults [assumption, chosen for the map, not from the standard]: 250,000 positions, with their times, is 6 MB
    // to send to the map and draws without delay; 0.5 m is finer than a map shows at any field-sized zoom; 100 m is more
    // than a machine at work covers between two records logged a second or so apart, so a longer gap is a pause or a
    // lost position.

    /// <summary>The distance in metres between two positions in a row above which the track breaks, by default.</summary>
    public const double DefaultBreakDistance = 100;

    /// <summary>
    /// Stands for a value not recorded yet at a position. A raw value may be this number too, and is then taken as not
    /// recorded; no value we know of comes near it.
    /// </summary>
    public const int NoValue = int.MinValue;

    /// <summary>Creates a thinner.</summary>
    /// <param name="capacity">How many positions to keep at most, at least 2.</param>
    /// <param name="spacing">The distance in metres a kept position lies at least from the one before, to start with.</param>
    /// <param name="breakDistance">The distance in metres between two positions in a row above which the track breaks.</param>
    /// <param name="values">How many values are recorded with each position.</param>
    public TrackThinner(int capacity = 250_000, double spacing = 0.5, double breakDistance = DefaultBreakDistance, int values = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 2);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(spacing);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(breakDistance);
        _capacity = capacity;
        Spacing = spacing;
        _breakDistance = breakDistance;
        _values = new List<int>?[values];
        _endValues = new int[values];
    }

    /// <summary>The distance in metres that kept positions lie at least apart within a part.</summary>
    public double Spacing { get; private set; }

    /// <summary>How many positions are kept.</summary>
    public int Count => _coordinates.Count / 2;

    /// <summary>
    /// Whether positions were left out at the end because the track could not be thinned below the capacity: its parts
    /// are so many and so short that each keeps only its ends.
    /// </summary>
    public bool Cut { get; private set; }

    /// <summary>Adds a position in degrees.</summary>
    /// <param name="longitude">The longitude.</param>
    /// <param name="latitude">The latitude.</param>
    /// <param name="time">When the position was recorded, kept with it, e.g. milliseconds since 1970.</param>
    /// <param name="values">The values as last recorded then, kept with it; <see cref="NoValue"/> for one not recorded yet.</param>
    public void Add(double longitude, double latitude, double time = 0, ReadOnlySpan<int> values = default)
    {
        if (Cut)
        {
            return;
        }

        var position = (longitude, latitude);
        if (_inPart && Distance(_lastAdded, position) > _breakDistance)
        {
            Break();
        }

        _lastAdded = position;
        if (!_inPart)
        {
            _inPart = true;
            _parts.Add(Count);
            Keep(position, time, values);
        }
        else if (Distance(_lastKept, position) >= Spacing)
        {
            Keep(position, time, values);
        }
        else
        {
            _end = (position, time);
            values.CopyTo(_endValues);
        }

        if (Count > _capacity)
        {
            Thin();
        }
    }

    /// <summary>Ends the current part: the next position starts a new one.</summary>
    public void Break()
    {
        if (_end is { } end)
        {
            Keep(end.Position, end.Time, _endValues);
        }

        _inPart = false;
    }

    /// <summary>
    /// The kept positions as longitude and latitude in turn, the index of each part's first position, and the time of
    /// each kept position; and each value at them, or <see langword="null"/> for one never recorded. A part of one
    /// position, which no line can be drawn through, is left out. Nothing can be added after it.
    /// </summary>
    public (double[] Coordinates, int[] Parts, double[] Times, int[]?[] Values) Finish()
    {
        Break();
        var coordinates = new List<double>(_coordinates.Count);
        var times = new List<double>(_times.Count);
        var parts = new List<int>(_parts.Count);
        var ranges = new List<(int Start, int End)>(_parts.Count);
        for (var part = 0; part < _parts.Count; part++)
        {
            var (start, end) = Range(part);
            if (end - start >= 2)
            {
                ranges.Add((start, end));
                parts.Add(coordinates.Count / 2);
                coordinates.AddRange(CollectionsMarshal.AsSpan(_coordinates)[(start * 2)..(end * 2)]);
                times.AddRange(CollectionsMarshal.AsSpan(_times)[start..end]);
            }
        }

        // One value after another, each let go once copied: many of a long track take much memory.
        var values = new int[]?[_values.Length];
        for (var v = 0; v < values.Length; v++)
        {
            if (_values[v] is { } kept)
            {
                var copy = values[v] = new int[times.Count];
                var at = 0;
                foreach (var (start, end) in ranges)
                {
                    CollectionsMarshal.AsSpan(kept)[start..end].CopyTo(copy.AsSpan(at));
                    at += end - start;
                }

                _values[v] = null;
            }
        }

        return ([.. coordinates], [.. parts], [.. times], values);
    }

    private void Keep((double Longitude, double Latitude) position, double time, ReadOnlySpan<int> values)
    {
        for (var v = 0; v < values.Length; v++)
        {
            if (_values[v] is null && values[v] != NoValue)
            {
                _values[v] = [.. Enumerable.Repeat(NoValue, Count)];
            }

            _values[v]?.Add(values[v]);
        }

        _coordinates.Add(position.Longitude);
        _coordinates.Add(position.Latitude);
        _times.Add(time);
        _lastKept = position;
        _end = null;
    }

    // Doubles the spacing and thins the kept positions again, until they fit.
    private void Thin()
    {
        while (Count > _capacity)
        {
            // Each part keeps its ends: with no more than those, nothing is left to thin. Keep what there is and take no
            // more, at the spacing that thinned it.
            if (Count <= 2 * _parts.Count)
            {
                Cut = true;
                return;
            }

            Spacing *= 2;
            var kept = 0;
            for (var part = 0; part < _parts.Count; part++)
            {
                var (start, end) = Range(part);
                _parts[part] = kept;
                var last = Position(start);
                Move(start, kept++);
                for (var i = start + 1; i < end; i++)
                {
                    var position = Position(i);
                    // The last position of a part ends it; for the part still open, it is where the next is measured from.
                    if (i == end - 1 || Distance(last, position) >= Spacing)
                    {
                        Move(i, kept++);
                        last = position;
                    }
                }
            }

            _coordinates.RemoveRange(kept * 2, _coordinates.Count - (kept * 2));
            _times.RemoveRange(kept, _times.Count - kept);
            foreach (var values in _values)
            {
                values?.RemoveRange(kept, values.Count - kept);
            }
        }
    }

    private (int Start, int End) Range(int part) => (_parts[part], part + 1 < _parts.Count ? _parts[part + 1] : Count);

    private (double Longitude, double Latitude) Position(int index) => (_coordinates[index * 2], _coordinates[(index * 2) + 1]);

    private void Move(int from, int to)
    {
        _coordinates[to * 2] = _coordinates[from * 2];
        _coordinates[(to * 2) + 1] = _coordinates[(from * 2) + 1];
        _times[to] = _times[from];
        foreach (var values in _values)
        {
            if (values is not null)
            {
                values[to] = values[from];
            }
        }
    }

    private static double Distance((double Longitude, double Latitude) a, (double Longitude, double Latitude) b)
    {
        var north = (b.Latitude - a.Latitude) * MetresPerDegree;
        var east = (b.Longitude - a.Longitude) * MetresPerDegree * Math.Cos((a.Latitude + b.Latitude) * Math.PI / 360);
        return Math.Sqrt((north * north) + (east * east));
    }
}
