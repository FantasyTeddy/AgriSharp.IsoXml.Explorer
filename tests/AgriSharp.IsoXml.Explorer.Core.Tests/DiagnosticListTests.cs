using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class DiagnosticListTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task After_validation_the_list_keeps_what_only_loading_found()
    {
        var opened = await OpenProblemsAsync();
        var validation = (await opened.Set.ValidateAsync(cancellationToken: Token)).Diagnostics;

        var entries = DiagnosticList.Create(opened.LoadDiagnostics, validation);

        // Validation repeats 9 of the 11 load diagnostics and adds the north field's stated area; the two about
        // preserved unknown content come from loading only.
        Assert.Equal(12, entries.Count);
        Assert.Equal(10, entries.Count(e => e.Origin == DiagnosticOrigin.Validation));
        Assert.Equal(
            ["ISOX1003", "ISOX1004"],
            entries.Where(e => e.Origin == DiagnosticOrigin.Loading).Select(e => e.Diagnostic.Code).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Before_validation_the_list_is_what_loading_found()
    {
        var opened = await OpenProblemsAsync();

        Assert.All(opened.Diagnostics, e => Assert.Equal(DiagnosticOrigin.Loading, e.Origin));
        Assert.Equal(opened.LoadDiagnostics, opened.Diagnostics.Select(e => e.Diagnostic));
    }

    [Fact]
    public async Task A_scope_keeps_the_problems_of_its_elements_and_of_what_is_inside_them()
    {
        var opened = await OpenProblemsAsync();
        var fertilizing = opened.Set.TaskData.Tasks[0];
        var scope = ScopeIndex.Build(opened.Set).Of(fertilizing);

        var about = DiagnosticList.About(opened.Diagnostics, scope);

        // The task's own two, and its rate's, inside it; not the first customer's, which the task names, nor the set's.
        Assert.Equal(
            ["ISOX1003", "ISOX1005", "ISOX2006"],
            about.Select(e => e.Diagnostic.Code).Order(StringComparer.Ordinal));
        Assert.All(about, e => Assert.Contains(e, opened.Diagnostics));

        // A device: the problems of the tasks that use it; a partfield nothing refers to and that has none: nothing.
        var tractor = opened.Set.TaskData.Devices.Single(d => d.Designator == "Tractor");
        Assert.Equal(
            ["ISOX1003", "ISOX1005", "ISOX2001", "ISOX2006"],
            DiagnosticList.About(opened.Diagnostics, ScopeIndex.Build(opened.Set).Of(tractor)).Select(e => e.Diagnostic.Code).Order(StringComparer.Ordinal));
        var west = opened.Set.TaskData.Partfields.Single(p => p.Designator == "West field");
        Assert.Empty(DiagnosticList.About(opened.Diagnostics, ScopeIndex.Build(opened.Set).Of(west)));
    }

    [Fact]
    public void Two_problems_of_a_kind_on_one_element_stay_two()
    {
        var load = new[] { Diagnostic("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML"), Diagnostic("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML") };
        var validation = new[] { Diagnostic("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML") };

        var entries = DiagnosticList.Create(load, validation);

        Assert.Equal([DiagnosticOrigin.Validation, DiagnosticOrigin.Loading], entries.Select(e => e.Origin));
    }

    [Fact]
    public void A_problem_with_a_file_is_matched_on_its_path()
    {
        var load = new[] { Diagnostic("ISOX5016", null, "TASKDATA/CTR00001.XML"), Diagnostic("ISOX5016", null, "Other/CTR00001.XML") };
        var validation = new[] { Diagnostic("ISOX5016", null, "TASKDATA/CTR00001.XML") };

        var entries = DiagnosticList.Create(load, validation);

        Assert.Equal([DiagnosticOrigin.Validation, DiagnosticOrigin.Loading], entries.Select(e => e.Origin));
        Assert.Equal("Other/CTR00001.XML", entries[1].Diagnostic.Location.FilePath);
    }

    [Fact]
    public void Counts_each_severity()
    {
        var entries = new[]
        {
            new DiagnosticEntry(Diagnostic("ISOX1001", null, null, DiagnosticSeverity.Error), DiagnosticOrigin.Loading),
            new DiagnosticEntry(Diagnostic("ISOX1002", null, null, DiagnosticSeverity.Warning), DiagnosticOrigin.Loading),
            new DiagnosticEntry(Diagnostic("ISOX1003", null, null, DiagnosticSeverity.Info), DiagnosticOrigin.Loading),
            new DiagnosticEntry(Diagnostic("ISOX1004", null, null, DiagnosticSeverity.Info), DiagnosticOrigin.Loading),
        };

        Assert.Equal((1, 1, 2), DiagnosticList.Count(entries));
    }

    [Fact]
    public void Describes_the_counts_in_a_sentence()
    {
        static DiagnosticEntry Entry(DiagnosticSeverity severity) => new(Diagnostic("ISOX1001", null, null, severity), DiagnosticOrigin.Loading);

        Assert.Equal("No problems found.", DiagnosticList.Describe([]));
        Assert.Equal("1 warning.", DiagnosticList.Describe([Entry(DiagnosticSeverity.Warning)]));
        Assert.Equal(
            "2 errors and 1 note.",
            DiagnosticList.Describe([Entry(DiagnosticSeverity.Error), Entry(DiagnosticSeverity.Info), Entry(DiagnosticSeverity.Error)]));
        Assert.Equal(
            "1 error, 1 warning and 1 note.",
            DiagnosticList.Describe([Entry(DiagnosticSeverity.Info), Entry(DiagnosticSeverity.Warning), Entry(DiagnosticSeverity.Error)]));
    }

    [Theory]
    [InlineData(0, 0, "")]
    [InlineData(1, 0, "1 error")]
    [InlineData(0, 2, "2 warnings")]
    [InlineData(4, 1, "4 errors and 1 warning")]
    public void Describes_numbers_of_errors_and_warnings(int errors, int warnings, string expected) =>
        Assert.Equal(expected, DiagnosticList.DescribeCounts(errors, warnings));

    [Theory]
    [InlineData("TASKDATA/TASKDATA.XML", 9, "ISO11783_TaskData/CTR[1]", "CTR2", "TASKDATA/TASKDATA.XML, line 9 · CTR[1] · CTR2")]
    [InlineData("TASKDATA.XML", null, "ISO11783_TaskData/CTR[1]", "CTR2", "TASKDATA.XML · CTR[1] · CTR2")]
    [InlineData("TASKDATA.XML", 2, "ISO11783_TaskData", null, "TASKDATA.XML, line 2 · root element")]
    [InlineData("Export/sub", null, null, null, "Export/sub")]
    [InlineData(null, null, null, null, "")]
    public void Describes_where_a_problem_is(string? file, int? line, string? path, string? id, string expected)
    {
        var diagnostic = new Diagnostic(
            IsoXmlDiagnostics.UnknownElement, DiagnosticSeverity.Error, "message",
            new DiagnosticLocation(file, line, ElementPath: path, ElementId: id is null ? null : IsoId.Parse(id)));

        Assert.Equal(expected, new DiagnosticEntry(diagnostic, DiagnosticOrigin.Loading).LocationText);
    }

    [Fact]
    public void Names_the_file_without_its_folder_unless_another_file_has_the_name()
    {
        var entry = new DiagnosticEntry(At("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML", 9), DiagnosticOrigin.Loading);
        var atRoot = new DiagnosticEntry(At("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA.XML", null), DiagnosticOrigin.Loading);
        var nowhere = new DiagnosticEntry(Diagnostic("ISOX1005", null, null), DiagnosticOrigin.Loading);

        var one = DiagnosticList.SharedNames(["TASKDATA/TASKDATA.XML", "TASKDATA/PFD00001.XML"]);
        Assert.Empty(one);
        Assert.Equal("TASKDATA.XML, line 9", entry.ShortFileText(one));
        Assert.Equal("TASKDATA.XML", atRoot.ShortFileText(one));
        Assert.Null(nowhere.ShortFileText(one));

        var two = DiagnosticList.SharedNames(["TASKDATA/TASKDATA.XML", "Old/taskdata.xml"]);
        Assert.Equal("TASKDATA/TASKDATA.XML, line 9", entry.ShortFileText(two));
    }

    [Fact]
    public void Links_to_the_code_s_documentation_at_the_package_s_version_tag()
    {
        var builtIn = new DiagnosticEntry(
            new Diagnostic(IsoXmlDiagnostics.UnresolvedReference, DiagnosticSeverity.Error, "message", new DiagnosticLocation()),
            DiagnosticOrigin.Validation);
        var own = new DiagnosticEntry(Diagnostic("ISOX2001", null, null), DiagnosticOrigin.Validation);

        Assert.Equal(
            $"https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/v{LibraryInfo.Version}/docs/diagnostics.md#isox2001",
            builtIn.HelpUrl?.AbsoluteUri);
        Assert.Null(own.HelpUrl);
    }

    private static async Task<OpenedTaskData> OpenProblemsAsync()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        return (await TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip), Token)).Opened!;
    }

    [Fact]
    public async Task Groups_the_entries_by_the_element_they_lead_to()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var opened = (await TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip), TestContext.Current.CancellationToken)).Opened!;
        var tasks = opened.Set.TaskData.Tasks;

        var grouped = DiagnosticList.ByElement(opened.Diagnostics);

        // The fertilizing task: the farm matched only as a number, its own attribute, and its zone's missing value.
        Assert.Equal(3, grouped[tasks[0]].Count);
        Assert.Single(grouped[tasks[1]]);
        Assert.Equal(11, grouped.Values.Sum(g => g.Count));
    }

    [Fact]
    public async Task Groups_the_problems_by_kind_the_worst_and_most_frequent_first()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ProblemsZipAsync();
        await session.OpenAsync("problems.zip", () => TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip)));

        var kinds = ProblemKind.Of(session.Current!.Diagnostics);

        Assert.Equal(
            [
                (DiagnosticSeverity.Error, 2), (DiagnosticSeverity.Error, 2), (DiagnosticSeverity.Error, 1), (DiagnosticSeverity.Error, 1), (DiagnosticSeverity.Error, 1),
                (DiagnosticSeverity.Warning, 1), (DiagnosticSeverity.Warning, 1), (DiagnosticSeverity.Warning, 1),
                (DiagnosticSeverity.Info, 1), (DiagnosticSeverity.Info, 1),
            ],
            kinds.Select(k => (k.Severity, k.Entries.Count)));
        Assert.All(kinds, k => Assert.All(k.Entries, e => Assert.Equal(k.Descriptor.Id, e.Diagnostic.Code)));
    }

    [Fact]
    public void Lists_the_problems_of_a_kind_by_their_file_if_they_have_no_element()
    {
        var entries = new[] { "a", null, "b", "a" }.Select(file => new DiagnosticEntry(Diagnostic("ISOX5003", null, file), DiagnosticOrigin.Loading));

        var kind = Assert.Single(ProblemKind.Of(entries));

        Assert.Equal([("a", 2), (null, 1), ("b", 1)], kind.First(5).Select(s => (s.File, s.Entries.Count)));
        // The first problems, not the first files.
        Assert.Equal([("a", 2), (null, 1)], kind.First(3).Select(s => (s.File, s.Entries.Count)));
        Assert.All(kind.First(5), s => Assert.Null(s.Element));
    }

    [Fact]
    public void Keeps_where_loading_found_a_problem_that_validation_repeats()
    {
        var load = new[] { At("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML", 9) };
        var validation = new[] { At("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML", null) };

        var entry = Assert.Single(DiagnosticList.Create(load, validation));

        Assert.Equal(DiagnosticOrigin.Validation, entry.Origin);
        Assert.Equal("TASKDATA/TASKDATA.XML, line 9 · CTR[1]", entry.LocationText);
    }

    [Fact]
    public void Pairs_problems_of_one_kind_in_their_order()
    {
        var load = new[]
        {
            At("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML", 9),
            At("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML", 12),
        };
        var validation = new[] { At("ISOX1005", "ISO11783_TaskData/CTR[1]", "TASKDATA/TASKDATA.XML", null) };

        var entries = DiagnosticList.Create(load, validation);

        Assert.Equal(["TASKDATA/TASKDATA.XML, line 9 · CTR[1]", "TASKDATA/TASKDATA.XML, line 12 · CTR[1]"], entries.Select(e => e.LocationText));
        Assert.Equal([DiagnosticOrigin.Validation, DiagnosticOrigin.Loading], entries.Select(e => e.Origin));
    }

    [Fact]
    public void Describes_a_path_inside_an_element()
    {
        var target = new ElementTarget(new IsoTask(), "TZN[0]/PDV[1]");

        Assert.Equal("PDV 2 in TZN 1", target.WithinText);
        Assert.Equal("PDV 1 in XYZ", (target with { Within = "XYZ/PDV[0]" }).WithinText);
        Assert.Null((target with { Within = null }).WithinText);
    }

    private static Diagnostic At(string code, string path, string file, int? line) =>
        new(new DiagnosticDescriptor(code, "title", "message", DiagnosticSeverity.Error, DiagnosticCategory.Structure), DiagnosticSeverity.Error, "message", new DiagnosticLocation(file, line, ElementPath: path));

    private static Diagnostic Diagnostic(string code, string? path, string? file, DiagnosticSeverity severity = DiagnosticSeverity.Error) =>
        new(new DiagnosticDescriptor(code, "title", "message", severity, DiagnosticCategory.Structure), severity, "message", new DiagnosticLocation(file, ElementPath: path));
}
