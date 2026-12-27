using AgriSharp.IsoXml;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Explorer.ExampleData;
using AgriSharp.IsoXml.Explorer.Examples;

// Writes the example task data sets and checks that the library reports exactly what each one is meant to show.
// Usage: dotnet run --project tools/AgriSharp.IsoXml.Explorer.ExampleData [-- [<output folder>] [--large]]
// The default output folder is artifacts/example-data below the current folder. --large also writes
// example-large.zip, a set with thousands of tasks and diagnostics for checking how the app copes. Exits with 1 if a
// check fails.
var large = args.Contains("--large");
var folders = args.Where(a => a != "--large").ToList();
var output = Path.GetFullPath(folders.Count > 0 ? folders[0] : Path.Combine("artifacts", "example-data"));
Directory.CreateDirectory(output);

var set = await ExampleSet.CreateAsync();
await RetryAsync(() => SaveAsync(set, Path.Combine(output, "example")));
await RetryAsync(() => SaveAsync(set, Path.Combine(output, ExampleFiles.ExampleName)));

var problems = 0;
problems += await Checks.ExpectAsync("example", Path.Combine(output, "example"), []);
problems += await Checks.ExpectAsync(ExampleFiles.ExampleName, Path.Combine(output, ExampleFiles.ExampleName), []);
problems += await Checks.ExpectTimeLogsAsync(ExampleFiles.ExampleName, Path.Combine(output, ExampleFiles.ExampleName), [ExampleSet.TimeLogRecords, ExampleSet.MowingRecords, .. ExampleSet.HarvestRecords]);

var problemsPath = Path.Combine(output, ExampleFiles.ProblemsName);
var problemsZip = await ExampleFiles.ProblemsAsync();
await RetryAsync(() => File.WriteAllBytesAsync(problemsPath, problemsZip));
problems += await Checks.ExpectAsync(ExampleFiles.ProblemsName, problemsPath, ProblemsVariant.Expected, ProblemsVariant.ExpectedFromValidation);

// The example as version 3, converted by the library: the report lists the version 4 content removed, and the result
// is a clean version 3 set.
var converted = await ExampleSet.CreateAsync();
problems += Checks.ExpectConversion("example -> version 3", (await converted.ConvertAsync(IsoVersion.V3)).Diagnostics, ExampleSet.ConversionToV3);
var v3Path = Path.Combine(output, ExampleFiles.ExampleV3Name);
await RetryAsync(() => SaveAsync(converted, v3Path));
problems += await Checks.ExpectAsync(ExampleFiles.ExampleV3Name, v3Path, []);
problems += await Checks.ExpectTimeLogsAsync(ExampleFiles.ExampleV3Name, v3Path, [ExampleSet.TimeLogRecords, ExampleSet.MowingRecords, .. ExampleSet.HarvestRecords]);

// Converting the variant with problems is refused, for its template task alone.
var problemsSet = (await TaskDataSet.LoadAsync(problemsPath)).TaskDataSet;
var refused = (await problemsSet.ConvertAsync(IsoVersion.V3)).Diagnostics
    .Where(d => d.Severity == DiagnosticSeverity.Error)
    .ToList();
problems += Checks.ExpectConversion("example-problems -> version 3, refusals", refused, [ProblemsVariant.ConversionToV3Refusal]);

if (large)
{
    var largePath = Path.Combine(output, "example-large.zip");
    await LargeSet.WriteAsync(largePath);
    var count = (await TaskDataSet.LoadAsync(largePath)).Diagnostics.Count;
    Console.WriteLine($"example-large.zip: {count} diagnostics when read");
    if (count != LargeSet.ExpectedDiagnostics)
    {
        Console.WriteLine($"  FAILED: expected {LargeSet.ExpectedDiagnostics}");
        problems++;
    }
}

Console.WriteLine(problems == 0 ? $"Written to {output}" : $"{problems} check(s) failed; the files in {output} are not as intended.");
return problems == 0 ? 0 : 1;

static async Task SaveAsync(TaskDataSet set, string path) =>
    (await set.SaveAsync(path, new SaveOptions { Overwrite = true })).ThrowIfErrors();

// Writes over the previous run's files. On Windows, replacing a file fails now and then while another program (e.g. an
// editor watching the folder) still looks at it; a moment later it works.
static async Task RetryAsync(Func<Task> write)
{
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await write();
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 5)
        {
            await Task.Delay(50);
        }
    }
}
