using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.ExampleData;

internal static class Checks
{
    private const string RootPath = "ISO11783_TaskData/";

    /// <summary>
    /// Loads a written file and compares the diagnostics that loading reports, as code and element, with the expected
    /// ones, and what validation reports besides them with <paramref name="expectedFromValidation"/> (none if omitted).
    /// Returns the number of failed checks.
    /// </summary>
    public static async Task<int> ExpectAsync(
        string name,
        string path,
        IReadOnlyList<(string Code, string Element)> expected,
        IReadOnlyList<(string Code, string Element)>? expectedFromValidation = null)
    {
        var loaded = await TaskDataSet.LoadAsync(path);
        var validated = await loaded.TaskDataSet.ValidateAsync();
        Console.WriteLine($"{name}:");
        Print("load", loaded.Diagnostics);
        Print("validate", validated.Diagnostics);

        var failed = 0;
        var fromLoading = loaded.Diagnostics.Select(d => $"{d.Code} at {Element(d)}").ToList();
        failed += Compare("loading", fromLoading, expected);

        // Each load diagnostic accounts for one validation diagnostic with the same code and element, not for all.
        var unmatched = new List<string>(fromLoading);
        var besides = validated.Diagnostics.Select(d => $"{d.Code} at {Element(d)}").Where(d => !unmatched.Remove(d));
        failed += Compare("validation, besides loading,", besides.ToList(), expectedFromValidation ?? []);
        return failed;
    }

    /// <summary>
    /// Compares what a conversion reported, as code and element (or file, for diagnostics without an element), with the
    /// expected list. Returns the number of failed checks.
    /// </summary>
    public static int ExpectConversion(string name, IReadOnlyList<Diagnostic> reported, IReadOnlyList<(string Code, string Element)> expected)
    {
        Console.WriteLine($"{name}:");
        Print("convert", reported);
        var actualList = reported.Select(d => $"{d.Code} at {ElementOrFile(d)}").Order(StringComparer.Ordinal).ToList();
        var expectedList = expected.Select(e => $"{e.Code} at {e.Element}").Order(StringComparer.Ordinal).ToList();
        if (actualList.SequenceEqual(expectedList))
        {
            return 0;
        }

        Console.WriteLine($"  FAILED: converting reported [{string.Join(", ", actualList)}], expected [{string.Join(", ", expectedList)}]");
        return 1;
    }

    private static int Compare(string step, IEnumerable<string> reported, IReadOnlyList<(string Code, string Element)> expected)
    {
        var actualList = reported.Order(StringComparer.Ordinal).ToList();
        var expectedList = expected.Select(e => $"{e.Code} at {e.Element}").Order(StringComparer.Ordinal).ToList();
        if (actualList.SequenceEqual(expectedList))
        {
            return 0;
        }

        Console.WriteLine($"  FAILED: {step} reported [{string.Join(", ", actualList)}], expected [{string.Join(", ", expectedList)}]");
        return 1;
    }

    private static string ElementOrFile(Diagnostic diagnostic) =>
        diagnostic.Location.ElementPath is null ? diagnostic.Location.FilePath ?? "(no file)" : Element(diagnostic);

    private static string Element(Diagnostic diagnostic) =>
        diagnostic.Location.ElementPath is { } elementPath && elementPath.StartsWith(RootPath, StringComparison.Ordinal)
            ? elementPath[RootPath.Length..]
            : diagnostic.Location.ElementPath ?? "(no element)";

    private static void Print(string step, IReadOnlyList<Diagnostic> diagnostics)
    {
        Console.WriteLine($"  {step}: {(diagnostics.Count == 0 ? "no diagnostics" : $"{diagnostics.Count} diagnostics")}");
        foreach (var diagnostic in diagnostics)
        {
            Console.WriteLine($"    {diagnostic}");
        }
    }
}
