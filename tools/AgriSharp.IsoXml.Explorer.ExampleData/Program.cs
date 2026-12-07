using AgriSharp.IsoXml;
using AgriSharp.IsoXml.Explorer.ExampleData;

// Writes the example task data sets and checks that the library reports exactly what each one is meant to show.
// Usage: dotnet run --project tools/AgriSharp.IsoXml.Explorer.ExampleData [-- <output folder>]
// The default output folder is artifacts/example-data below the current folder. Exits with 1 if a check fails.
var output = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine("artifacts", "example-data"));
Directory.CreateDirectory(output);

var set = ExampleSet.Create();
var saveOptions = new SaveOptions { Overwrite = true };
(await set.SaveAsync(Path.Combine(output, "example"), saveOptions)).ThrowIfErrors();
(await set.SaveAsync(Path.Combine(output, "example.zip"), saveOptions)).ThrowIfErrors();

var problems = 0;
problems += await Checks.ExpectAsync("example", Path.Combine(output, "example"), []);
problems += await Checks.ExpectAsync("example.zip", Path.Combine(output, "example.zip"), []);

var problemsPath = Path.Combine(output, "example-problems.zip");
await ProblemsVariant.WriteAsync(set, problemsPath);
problems += await Checks.ExpectAsync("example-problems.zip", problemsPath, ProblemsVariant.Expected);

Console.WriteLine(problems == 0 ? $"Written to {output}" : $"{problems} check(s) failed; the files in {output} are not as intended.");
return problems == 0 ? 0 : 1;
