using System.Text;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ElementTargetTests
{
    private const string Root = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">";

    [Fact]
    public async Task Leads_each_diagnostic_of_the_example_to_its_element()
    {
        var set = await OpenProblemsAsync();
        var root = set.Set.TaskData;
        var validation = await set.Set.ValidateAsync(cancellationToken: TestContext.Current.CancellationToken);

        var all = set.LoadDiagnostics.Concat(validation.Diagnostics).ToList();
        Assert.Equal(21, all.Count);
        Assert.All(all, d => Assert.NotNull(ElementTarget.Of(d)));

        var child = set.LoadDiagnostics.Single(d => d.Location.ElementPath?.EndsWith("/PDV[0]", StringComparison.Ordinal) == true);
        Assert.Equal(new ElementTarget(root.Tasks[0], "TZN[0]/PDV[0]"), ElementTarget.Of(child));

        // In the external file PFD00001.XML.
        var external = all.Where(d => d.Location.ElementPath == "XFC/PFD[2]").ToList();
        Assert.Equal(2, external.Count);
        Assert.All(external, d => Assert.Equal(new ElementTarget(root.Partfields[2], null), ElementTarget.Of(d)));
    }

    [Fact]
    public async Task Tells_elements_with_the_same_ID_apart()
    {
        // Partfields with the same ID in TASKDATA.XML and in an external file: each duplicate leads to its own.
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root
            + "<PFD A=\"PFD1\" C=\"Main 0\" D=\"1\"/><XFR A=\"pfd00001\" B=\"1\"/><PFD A=\"PFD1\" C=\"Main 1\" D=\"1\"/>"
            + "</ISO11783_TaskData>"));
        store.SetFile("pfd00001.xml", Encoding.UTF8.GetBytes(
            "<XFC><PFD A=\"PFD1\" C=\"External 0\" D=\"1\"/><PFD A=\"PFD1\" C=\"External 1\" D=\"1\"/></XFC>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);

        var duplicates = loaded.Diagnostics.Where(d => d.Code == "ISOX2002")
            .Select(d => (ElementTarget.Of(d)?.Element as IsoPartfield)?.Designator)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["External 0", "External 1", "Main 1"], duplicates);
    }

    [Fact]
    public async Task Names_the_element_inside_a_main_element()
    {
        // A polygon without its type in a partfield of an external file, and an unknown element in a treatment zone.
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root
            + "<XFR A=\"PFD00001\" B=\"1\"/><TSK A=\"TSK1\" G=\"1\"><TZN A=\"1\"><PExample/></TZN></TSK>"
            + "</ISO11783_TaskData>"));
        store.SetFile("PFD00001.XML", Encoding.UTF8.GetBytes("<XFC><PFD A=\"PFD1\" C=\"Field\" D=\"1\"><PLN/></PFD></XFC>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);
        var root = loaded.TaskDataSet.TaskData;

        var polygon = loaded.Diagnostics.Single(d => d.Code == "ISOX1005" && d.Element is IsoPolygon);
        var unknown = loaded.Diagnostics.Single(d => d.Code == "ISOX1004");

        Assert.Equal(new ElementTarget(root.Partfields[0], "PLN[0]"), ElementTarget.Of(polygon));
        Assert.Same(root.Tasks[0].TreatmentZones[0], unknown.Element);
        Assert.Equal(new ElementTarget(root.Tasks[0], "TZN[0]"), ElementTarget.Of(unknown));
    }

    [Fact]
    public async Task Leads_to_an_element_of_the_smaller_lists()
    {
        var set = await OpenProblemsAsync();
        var crop = set.Set.TaskData.CropTypes[0];

        Assert.Equal(new ElementTarget(crop, null), ElementTarget.Of(At(crop)));
    }

    [Fact]
    public async Task Leads_nowhere_without_an_element_the_tree_shows()
    {
        var set = await OpenProblemsAsync();
        var noElement = At(null);
        var root = At(set.Set.TaskData);

        Assert.Null(ElementTarget.Of(noElement));
        Assert.Null(ElementTarget.Of(root));
    }

    private static Diagnostic At(IsoElement? element) =>
        new(
            new DiagnosticDescriptor("ISOX0000", "title", "message", DiagnosticSeverity.Info, DiagnosticCategory.Structure),
            DiagnosticSeverity.Info,
            "message",
            new DiagnosticLocation())
        {
            Element = element,
        };

    private static async Task<OpenedTaskData> OpenProblemsAsync()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var outcome = await TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip), TestContext.Current.CancellationToken);
        return outcome.Opened!;
    }
}
