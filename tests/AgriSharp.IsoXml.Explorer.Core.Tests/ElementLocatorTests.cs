using System.Text;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ElementLocatorTests
{
    [Fact]
    public async Task Leads_each_diagnostic_of_the_example_to_its_element()
    {
        var set = await OpenProblemsAsync();
        var root = set.Set.TaskData;
        var validation = await set.Set.ValidateAsync(cancellationToken: TestContext.Current.CancellationToken);

        var all = set.LoadDiagnostics.Concat(validation.Diagnostics).ToList();
        Assert.Equal(18, all.Count);
        Assert.All(all, d => Assert.NotNull(set.Locator.Locate(d)));

        var child = set.LoadDiagnostics.Single(d => d.Location.ElementPath?.EndsWith("/PDV[0]", StringComparison.Ordinal) == true);
        Assert.Equal(new ElementTarget(root.Tasks[0], "TZN[0]/PDV[0]"), set.Locator.Locate(child));

        // In the external file PFD00001.XML, at the path that loading and validation give.
        var external = all.Where(d => d.Location.ElementPath == "XFC/PFD[2]").ToList();
        Assert.Equal(2, external.Count);
        Assert.All(external, d => Assert.Equal(new ElementTarget(root.Partfields[2], null), set.Locator.Locate(d)));
    }

    [Fact]
    public async Task Counts_positions_within_each_file()
    {
        // Partfields in TASKDATA.XML before and after the reference to an external file named in lower case, and two in
        // that file; all have the same ID, so that only the path can tell them apart.
        const string Root = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">";
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root
            + "<PFD A=\"PFD1\" C=\"Main 0\" D=\"1\"/><XFR A=\"pfd00001\" B=\"1\"/><PFD A=\"PFD1\" C=\"Main 1\" D=\"1\"/>"
            + "</ISO11783_TaskData>"));
        store.SetFile("pfd00001.xml", Encoding.UTF8.GetBytes(
            "<XFC><PFD A=\"PFD1\" C=\"External 0\" D=\"1\"/><PFD A=\"PFD1\" C=\"External 1\" D=\"1\"/></XFC>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);
        var locator = new ElementLocator(loaded.TaskDataSet);
        var id = new IsoId("PFD", 1);

        string? Designator(string path, string file) =>
            (locator.Locate(At(new DiagnosticLocation(file, ElementPath: path, ElementId: id)))?.Element as IsoPartfield)?.Designator;

        Assert.Equal("Main 0", Designator("ISO11783_TaskData/PFD[0]", "TASKDATA.XML"));
        Assert.Equal("Main 1", Designator("ISO11783_TaskData/PFD[1]", "TASKDATA/TASKDATA.XML"));
        Assert.Equal("External 0", Designator("XFC/PFD[0]", "PFD00001.XML"));
        Assert.Equal("External 1", Designator("XFC/PFD[1]", "TASKDATA/pfd00001.xml"));
    }

    [Fact]
    public async Task Tells_elements_with_the_same_ID_apart_by_their_path()
    {
        var set = await OpenProblemsAsync();
        var duplicate = set.LoadDiagnostics.Single(d => d.Code == "ISOX2002");

        // Both workers have the ID WKR1; the diagnostic is about the second one.
        Assert.Equal(new ElementTarget(set.Set.TaskData.Workers[1], null), set.Locator.Locate(duplicate));
    }

    [Fact]
    public async Task Uses_the_ID_when_the_path_leads_nowhere()
    {
        var set = await OpenProblemsAsync();
        var byId = At(new DiagnosticLocation(ElementPath: "ISO11783_TaskData/TSK[9]", ElementId: new IsoId("TSK", 2)));
        var nowhere = At(new DiagnosticLocation(ElementPath: "ISO11783_TaskData/CTP[0]"));

        Assert.Equal(new ElementTarget(set.Set.TaskData.Tasks[1], null), set.Locator.Locate(byId));
        Assert.Null(set.Locator.Locate(nowhere));
    }

    private static Diagnostic At(DiagnosticLocation location) =>
        new(new DiagnosticDescriptor("ISOX0000", "title", "message", DiagnosticSeverity.Info, DiagnosticCategory.Structure), DiagnosticSeverity.Info, "message", location);

    private static async Task<OpenedTaskData> OpenProblemsAsync()
    {
        var zip = await ExampleFiles.ProblemsZipAsync();
        var outcome = await TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip), TestContext.Current.CancellationToken);
        return outcome.Opened!;
    }
}
