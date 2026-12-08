using AgriSharp.IsoXml;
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

var set = ExampleSet.Create();
var saveOptions = new SaveOptions { Overwrite = true };
(await set.SaveAsync(Path.Combine(output, "example"), saveOptions)).ThrowIfErrors();
(await set.SaveAsync(Path.Combine(output, ExampleFiles.ExampleName), saveOptions)).ThrowIfErrors();

var problems = 0;
problems += await Checks.ExpectAsync("example", Path.Combine(output, "example"), []);
problems += await Checks.ExpectAsync(ExampleFiles.ExampleName, Path.Combine(output, ExampleFiles.ExampleName), []);

var problemsPath = Path.Combine(output, ExampleFiles.ProblemsName);
await File.WriteAllBytesAsync(problemsPath, await ExampleFiles.ProblemsAsync());
problems += await Checks.ExpectAsync(ExampleFiles.ProblemsName, problemsPath, ProblemsVariant.Expected);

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
