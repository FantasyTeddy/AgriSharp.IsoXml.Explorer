namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>One colour of a <see cref="ScaleStrip"/>, with the numbers written below it.</summary>
/// <param name="Key">The colour, as <see cref="GridKey.Key"/>.</param>
/// <param name="Label">What it stands for, in full, e.g. "4.9 t/ha to under 6.0 t/ha".</param>
/// <param name="Middle">The number below its middle, for a colour that stands for one value.</param>
/// <param name="Start">The number where it starts, if known, for one that stands for a range.</param>
/// <param name="End">The number where the last one ends, if known.</param>
public sealed record StripBlock(string Key, string Label, string? Middle = null, string? Start = null, string? End = null);

/// <summary>
/// The legend of a scale as one row of colours from the least to the most, with numbers below it and one unit for all.
/// </summary>
/// <param name="Unit">The unit of the numbers, or <see langword="null"/> without one.</param>
/// <param name="Blocks">The colours in order; the value 0 first, if there is one.</param>
public sealed record ScaleStrip(string? Unit, IReadOnlyList<StripBlock> Blocks)
{
    // What fits side by side in the map's legend at its widest, in characters (see MapView.razor.css).
    private const double Widest = 39;

    /// <summary>How many characters the longest of its numbers has.</summary>
    public int Digits { get; } = LongestOf(Blocks);

    /// <summary>The strip of a scale, or <see langword="null"/> if it has no colours or its numbers are too long for one row.</summary>
    internal static ScaleStrip? Of(StepScale? steps, bool hasZero, ValueScale scale)
    {
        List<StripBlock> blocks = hasZero ? [new StripBlock("zero", scale.Text(0), Middle: scale.Number(0))] : [];
        blocks.AddRange(steps?.Blocks(scale) ?? []);
        return blocks.Count > 0 && WidthOf(blocks) <= Widest ? new ScaleStrip(scale.Unit, blocks) : null;
    }

    // Each colour is a character wider than the longest number, and a number at either end of the ranges stands half out.
    private static double WidthOf(List<StripBlock> blocks)
    {
        var digits = LongestOf(blocks);
        var ends = (blocks.FirstOrDefault(b => b.Key != "zero")?.Start is null ? 0 : 1) + (blocks[^1].End is null ? 0 : 1);
        return (blocks.Count * Math.Max(4, digits + 1)) + (ends * digits / 2.0);
    }

    private static int LongestOf(IEnumerable<StripBlock> blocks) =>
        blocks.SelectMany(b => new[] { b.Middle, b.Start, b.End }).Max(n => n?.Length ?? 0);
}
