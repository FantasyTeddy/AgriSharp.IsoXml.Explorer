using System.Text;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Explorer.TestData;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

/// <summary>DDI names and units from an export the user loads; the export here is made up.</summary>
public class DdiNamesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<DdiDictionary> MadeUpAsync()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(MadeUpExport.Text));
        return (await DdiDictionary.LoadIsobusNetExportAsync(stream, Token)).Dictionary;
    }

    [Fact]
    public async Task Names_a_DDI_the_dictionary_lists()
    {
        var names = await MadeUpAsync();

        Assert.Equal("Made-up Rate", ValueText.Ddi(new IsoDdi(1), names));
        Assert.Equal("DDI 2", ValueText.Ddi(new IsoDdi(2), names));
        Assert.Equal("DDI 57345", ValueText.Ddi(new IsoDdi(0xE001), names));
        Assert.Equal("DDI 1", ValueText.Ddi(new IsoDdi(1)));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(0.5, 1)]
    [InlineData(0.01, 2)]
    [InlineData(0.0001, 4)]
    [InlineData(1e-7, 7)]
    public void Shows_as_many_decimals_as_the_resolution_has(double resolution, int decimals) =>
        Assert.Equal(decimals, ValueScale.DecimalsOf(resolution));

    [Fact]
    public async Task Scales_by_the_dictionary_only_without_a_usable_value_presentation()
    {
        var names = await MadeUpAsync();
        var presentation = new IsoDeviceValuePresentation { ObjectId = 1, Offset = 0, Scale = 0.1, NumberOfDecimals = 1, UnitDesignator = "dv" };

        var device = ValueScale.Of(presentation, new IsoDdi(1), names);
        var dictionary = ValueScale.Of(null, new IsoDdi(1), names);
        var unreadable = ValueScale.Of(null, new IsoDdi(162), names);

        Assert.Equal((ValueSource.Device, "1.5 dv", "1.5 dv"), (device.Source, device.Text(15), device.Marked(15)));
        Assert.Equal((ValueSource.Dictionary, "0.15 mu", "0.15 mu (data dictionary)"), (dictionary.Source, dictionary.Text(15), dictionary.Marked(15)));
        Assert.Equal(("0.15", "mu"), (dictionary.Number(15), dictionary.Unit));
        Assert.Equal("; in mu by the data dictionary", dictionary.Note);
        Assert.Equal((ValueSource.Raw, "15", ""), (unreadable.Source, unreadable.Marked(15), unreadable.Note));
        Assert.Equal(ValueSource.Raw, ValueScale.Of(null, new IsoDdi(1), null).Source);
    }

    [Fact]
    public async Task Describes_the_example_with_names_and_units()
    {
        var names = await MadeUpAsync();
        var set = await ExampleSet.CreateAsync(Token);
        // Without the example's value presentation for the tasks' rates: the dictionary scales them.
        foreach (var variable in set.TaskData.Tasks.SelectMany(t => t.TreatmentZones).SelectMany(z => z.ProcessDataVariables))
        {
            variable.ValuePresentation = null;
        }

        var card = TaskOverview.Tasks(set, null, names)[0];
        Assert.Contains(card.Rates, r => r.EndsWith("Made-up Rate = 20000.00 mu (data dictionary)", StringComparison.Ordinal));

        // The section states have no value presentation of the device: the dictionary's unit is named. Units the device
        // states are kept.
        var lines = DeviceOverview.Tree(set.TaskData.Devices[0], null, names).Lines.SelectMany(l => l.ProcessData).ToList();
        Assert.Contains(lines, l => (l.Name, l.Ddi?.Text, l.Shown, l.Source) == ("Rate", "Made-up Rate", "l/ha", ValueSource.Device));
        // The dictionary writes "n.a." where a DDI has no unit: no unit is named, and the values are not raw.
        Assert.Contains(lines, l => (l.Ddi?.Text, l.Shown, l.Source) == ("Made-up States", null, ValueSource.Dictionary));
        Assert.Equal((ValueSource.Dictionary, null, "7 (data dictionary)"), (ValueScale.Of(null, new IsoDdi(161), names).Source, ValueScale.Of(null, new IsoDdi(161), names).Unit, ValueScale.Of(null, new IsoDdi(161), names).Marked(7)));

        var map = await GridMap.ReadAsync(set, GridChoice.Of(set)[0].Grid, Token);
        var legend = map.Legend(names);
        Assert.Equal("zones by Made-up Rate, from the least to the most; in mu by the data dictionary", legend.Caption);
        Assert.Equal(("zones by ", "Made-up Rate"), (legend.Before, legend.Ddi!.Text));
        Assert.Equal("Zone 2 Low rate: 15000.00 mu", legend.Keys[0].Label);
        Assert.Same(legend, map.Legend(names));
        Assert.EndsWith("Made-up Rate = 15000.00 mu (data dictionary)", map.Describe(0, 0, names), StringComparison.Ordinal);
        Assert.Equal("zones by DDI 1, from the least to the most", map.Legend(null).Caption);
    }

    [Fact]
    public async Task Charts_keep_the_device_units_and_name_the_DDIs()
    {
        var names = await MadeUpAsync();
        var set = await ExampleSet.CreateAsync(Token);
        var series = (await TimeLogTrack.ReadAsync(set, set.TaskData.Tasks[0].TimeLogs[0], null, TimeSpan.FromSeconds(1), Token)).Series;

        var shown = series.Show(names);

        Assert.Equal(
            [
                ("Rate", "Boom", "Made-up Rate", null, "l/ha"),
                ("Total area", "Sprayer", "Made-up Area", null, "ha"),
            ],
            shown.Select(v => (v.Title, v.Origin, v.Ddi?.Name, v.Note, v.Unit)));
        Assert.Equal(series.Show(null)[1].Values, shown[1].Values);
    }

    [Fact]
    public async Task Charts_raw_values_in_the_dictionary_unit()
    {
        var names = await MadeUpAsync();
        var definition = new AgriSharp.IsoXml.TimeLogs.TimeLogValueDefinition(new IsoDdi(1), new IsoId("DET", 9));
        var logged = new LoggedValue(definition, null, null, null, null, [100, 300, null, null], 100, 300);

        var raw = logged.Show(null);
        var scaled = logged.Show(names);

        Assert.Equal(("DDI 1", "DET9 (not found in the devices)", "raw values", null, 0, "from 100 to 300"), (raw.Title, raw.Origin, raw.Note, raw.Unit, raw.Decimals, raw.Range));
        Assert.Equal(("Made-up Rate", "DET9 (not found in the devices)", "scaled by the data dictionary", "mu", 2, "from 1.00 mu to 3.00 mu"),
            (scaled.Title, scaled.Origin, scaled.Note, scaled.Unit, scaled.Decimals, scaled.Range));
        Assert.Equal([1.0, 3.0, null, null], scaled.Values);
    }

    [Fact]
    public async Task Charts_a_PGN_value_by_its_PGN_whatever_DDI_it_also_states()
    {
        var names = await MadeUpAsync();
        var definition = new AgriSharp.IsoXml.TimeLogs.TimeLogValueDefinition(new IsoDdi(1), new IsoId("DET", 9)) { Pgn = 1000, PgnStartBit = 0, PgnStopBit = 15 };
        var logged = new LoggedValue(definition, null, null, null, null, [100, 300], 100, 300);

        var shown = logged.Show(names);

        Assert.Equal(("PGN 1000, bits 0 to 15", "DET9", null, "raw values", null, "from 100 to 300"),
            (shown.Title, shown.Origin, shown.Ddi, shown.Note, shown.Unit, shown.Range));
    }

    [Fact]
    public async Task Loads_an_export_and_keeps_it_for_the_next_visit()
    {
        var store = new MemoryStore();
        var names = new DdiNames(store);
        var changes = 0;
        names.Changed += () => changes++;

        await names.LoadAsync("export.txt", null, Open(MadeUpExport.Text));

        Assert.Equal(4, names.Dictionary!.Entries.Count);
        Assert.Equal(("2099010101", "export.txt", true, null), (names.Dictionary.Version, names.FileName, names.Kept, names.Failure));
        Assert.Equal("ISOX6001", Assert.Single(names.Warnings).Code);
        Assert.Equal(2, changes);

        var next = new DdiNames(store);
        await next.RestoreAsync();
        Assert.Equal(("export.txt", 4, true), (next.FileName, next.Dictionary!.Entries.Count, next.Kept));

        await next.ForgetAsync();
        Assert.Null(store.Stored);
        Assert.Equal((null, null, false), (next.Dictionary, next.FileName, next.Kept));
    }

    [Fact]
    public async Task Refuses_a_file_that_is_not_an_export_and_keeps_the_names_before()
    {
        var store = new MemoryStore();
        var names = new DdiNames(store);
        await names.LoadAsync("export.txt", null, Open(MadeUpExport.Text));

        await names.LoadAsync("notes.txt", null, Open("Some text\nwithout entries\n"));
        Assert.StartsWith("notes.txt is not an isobus.net export of the data dictionary.", names.Failure, StringComparison.Ordinal);
        Assert.Equal("export.txt", names.FileName);
        Assert.Equal("export.txt", store.Stored!.FileName);

        await names.LoadAsync("big.txt", DdiNames.LargestExport + 1, () => throw new InvalidOperationException("Not opened."));
        Assert.StartsWith("big.txt is larger than 16 MiB", names.Failure, StringComparison.Ordinal);
        Assert.False(names.Busy);
    }

    [Fact]
    public async Task Shows_the_names_for_the_visit_when_the_browser_cannot_keep_them()
    {
        var names = new DdiNames(new MemoryStore { Broken = true });

        await names.LoadAsync("export.txt", null, Open(MadeUpExport.Text));

        // Nor could an export kept before be removed: it may come back, so it can still be forgotten.
        Assert.NotNull(names.Dictionary);
        Assert.True(names.Kept);
        Assert.StartsWith("The export could not be kept in this browser", names.Failure, StringComparison.Ordinal);
        Assert.EndsWith("forget it to remove it.", names.Failure, StringComparison.Ordinal);

        // An export kept before does not come back in place of the one shown.
        var store = new MemoryStore();
        var before = new DdiNames(store);
        await before.LoadAsync("before.txt", null, Open(MadeUpExport.Text));
        store.Broken = true;
        store.DeletesWhenBroken = true;
        await before.LoadAsync("export.txt", null, Open(MadeUpExport.Text));
        Assert.Equal(("export.txt", false), (before.FileName, before.Kept));
        Assert.Null(store.Stored);

        var next = new DdiNames(new MemoryStore { Broken = true });
        await next.RestoreAsync();
        Assert.Null(next.Dictionary);
        Assert.StartsWith("The DDI export kept in this browser could not be read.", next.Failure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forgets_a_kept_export_that_cannot_be_read_any_more()
    {
        var store = new MemoryStore();
        await store.WriteAsync(new StoredExport("old.txt", Encoding.UTF8.GetBytes("No entries\n")));
        var names = new DdiNames(store);

        await names.RestoreAsync();
        Assert.Equal((null, true), (names.Dictionary, names.Kept));
        Assert.StartsWith("The DDI export kept in this browser could not be read.", names.Failure, StringComparison.Ordinal);

        await names.ForgetAsync();
        Assert.Equal((null, false, null), (store.Stored, names.Kept, names.Failure));
    }

    [Fact]
    public async Task Says_when_the_chosen_file_cannot_be_read()
    {
        var names = new DdiNames(new MemoryStore());

        await names.LoadAsync("moved.txt", null, () => throw new InvalidOperationException("The file is gone."));

        Assert.Equal("moved.txt could not be read. Something went wrong: The file is gone.", names.Failure);
        Assert.False(names.Busy);
    }

    [Fact]
    public async Task Loads_a_file_chosen_while_the_kept_export_is_looked_up()
    {
        var store = new MemoryStore { Reading = new TaskCompletionSource() };
        await store.WriteAsync(new StoredExport("kept.txt", Encoding.UTF8.GetBytes(MadeUpExport.Text)));
        var names = new DdiNames(store);
        var restoring = names.RestoreAsync();
        Assert.True(names.Busy);

        var loading = names.LoadAsync("export.txt", null, Open(MadeUpExport.Text));
        store.Reading.SetResult();
        await restoring;
        await loading;

        // The file chosen follows the kept one, and takes its place.
        Assert.Equal(("export.txt", 4, true, null), (names.FileName, names.Dictionary!.Entries.Count, names.Kept, names.Failure));
        Assert.Equal("export.txt", store.Stored!.FileName);
    }

    [Fact]
    public async Task Loads_a_file_after_the_kept_export_failed_unexpectedly()
    {
        var store = new MemoryStore { Reading = new TaskCompletionSource() };
        var names = new DdiNames(store);
        var restoring = names.RestoreAsync();
        var loading = names.LoadAsync("export.txt", null, Open(MadeUpExport.Text));
        store.Reading.SetException(new InvalidOperationException("Made-up failure."));
        await restoring;
        await loading;

        Assert.Equal(("export.txt", null), (names.FileName, names.Failure));
        await names.RestoreAsync();
    }

    private static Func<Stream> Open(string text) => () => new MemoryStream(Encoding.UTF8.GetBytes(text));

    private sealed class MemoryStore : IExportStore
    {
        public StoredExport? Stored { get; private set; }

        public bool Broken { get; set; }

        public bool DeletesWhenBroken { get; set; }

        // Holds a read back until it is set, as a slow browser storage would.
        public TaskCompletionSource? Reading { get; init; }

        public async Task<StoredExport?> ReadAsync()
        {
            if (Reading is not null)
            {
                await Reading.Task;
            }

            return Broken ? throw new ExportStoreException("Switched off.") : Stored;
        }

        public Task WriteAsync(StoredExport stored)
        {
            if (Broken)
            {
                throw new ExportStoreException("Switched off.");
            }

            Stored = stored;
            return Task.CompletedTask;
        }

        public Task DeleteAsync()
        {
            if (Broken && !DeletesWhenBroken)
            {
                throw new ExportStoreException("Switched off.");
            }

            Stored = null;
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData("l", "L")]
    [InlineData("l/ha", "L/ha")]
    [InlineData("ml", "mL")]
    [InlineData("ml/m²", "mL/m²")]
    [InlineData("kg", "kg")]
    [InlineData("lb", "lb")]
    [InlineData("gal", "gal")]
    [InlineData("L", "L")]
    public void Writes_the_litre_as_a_capital_L(string unit, string text) => Assert.Equal(text, ValueText.LitreAsL(unit));
}
