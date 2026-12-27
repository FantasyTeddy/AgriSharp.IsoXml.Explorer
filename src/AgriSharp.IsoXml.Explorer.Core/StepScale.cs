namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// Raw values on a scale of five steps, from the least to the most: each value its own step if there are five or fewer,
/// spread over the scale; otherwise equal ranges. The value 0 is left out of it and has a colour of its own.
/// </summary>
internal sealed class StepScale
{
    /// <summary>How many steps the scale has.</summary>
    public const int Steps = 5;

    private readonly long[] _distinct;
    private readonly double _least;
    private readonly double _width;
    private readonly bool _less;
    private readonly bool _more;

    /// <summary>The scale of the values other than 0, or <see langword="null"/> if there are none.</summary>
    /// <param name="values">The values.</param>
    /// <param name="aside">
    /// The share of the values at each end that does not stretch the ranges: they belong to the first and the last step
    /// all the same. For recorded values, where a single spike would leave all others in one step.
    /// </param>
    public static StepScale? Of(IEnumerable<long> values, double aside = 0)
    {
        var others = values.Where(v => v != 0).ToArray();
        return others.Length == 0 ? null : new StepScale(others, aside);
    }

    private StepScale(long[] values, double aside)
    {
        // More than five are ranges: only the least and the most matter then.
        var distinct = new SortedSet<long>();
        var (least, most) = (values[0], values[0]);
        foreach (var value in values)
        {
            (least, most) = (Math.Min(least, value), Math.Max(most, value));
            if (distinct.Count <= Steps)
            {
                distinct.Add(value);
            }
        }

        _distinct = distinct.Count <= Steps ? [.. distinct] : [];
        if (aside > 0 && _distinct.Length == 0)
        {
            Array.Sort(values);
            var (low, high) = (values[(int)(aside * (values.Length - 1))], values[(int)((1 - aside) * (values.Length - 1))]);
            // Nearly all the same: the few others make the ranges.
            if (low < high)
            {
                // At least one raw value to a step, so that each step says something else.
                high = Math.Max(high, low + Steps);
                (_less, _more) = (least < low, most > high);
                (least, most) = (low, high);
            }
        }

        _least = least;
        _width = ((double)most - least) / Steps;
    }

    /// <summary>The step of a value, from 1 (least) to 5.</summary>
    public int StepOf(long value)
    {
        if (_distinct.Length > 0)
        {
            // One value is the middle step; two or more spread from the first step to the last.
            var index = Array.IndexOf(_distinct, value);
            return _distinct.Length == 1 ? (Steps + 1) / 2 : 1 + (int)Math.Round(index * (Steps - 1) / (double)(_distinct.Length - 1));
        }

        return 1 + (int)Math.Clamp((value - _least) / _width, 0, Steps - 1);
    }

    /// <summary>The same steps as <see cref="Labels"/>, for a legend with numbers below its colours.</summary>
    public IEnumerable<StripBlock> Blocks(ValueScale scale) => Labels().Select((step, i) =>
    {
        var (key, label) = ($"ramp-{step.Step}", step.Label(scale.Text));
        string Border(int at) => scale.Number((long)Math.Round(_least + (at * _width)));
        return _distinct.Length > 0
            ? new StripBlock(key, label, Middle: scale.Number(_distinct[i]))
            : new StripBlock(key, label, Start: i == 0 && _less ? null : Border(i), End: i == Steps - 1 && !_more ? Border(Steps) : null);
    });

    /// <summary>Each step that values have, with what it stands for, given how a value is written.</summary>
    public IEnumerable<(int Step, Func<Func<long, string>, string> Label)> Labels()
    {
        if (_distinct.Length > 0)
        {
            return [.. _distinct.Select(v => (StepOf(v), (Func<Func<long, string>, string>)(text => text(v))))];
        }

        return [.. Enumerable.Range(0, Steps).Select(i =>
        {
            var (from, to) = ((long)Math.Round(_least + (i * _width)), (long)Math.Round(_least + ((i + 1) * _width)));
            Func<Func<long, string>, string> label = i switch
            {
                0 when _less => text => $"under {text(to)}",
                Steps - 1 when _more => text => $"{text(from)} and more",
                Steps - 1 => text => $"{text(from)} to {text(to)}",
                _ => text => $"{text(from)} to under {text(to)}",
            };
            return (i + 1, label);
        })];
    }
}
