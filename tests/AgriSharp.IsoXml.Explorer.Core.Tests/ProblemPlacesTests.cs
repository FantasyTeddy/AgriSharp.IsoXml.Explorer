using System.Text;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ProblemPlacesTests
{
    private const string Root = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">";

    [Fact]
    public async Task Shows_every_problem_of_the_example_once()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var set = (await TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip), TestContext.Current.CancellationToken)).Opened!;
        var validation = await set.Set.ValidateAsync(cancellationToken: TestContext.Current.CancellationToken);
        var entries = DiagnosticList.Create(set.LoadDiagnostics, validation.Diagnostics);

        var byElement = DiagnosticList.ByElement(entries);

        Assert.Equal(12, byElement.Values.Sum(e => e.Count));
        foreach (var (element, problems) in byElement)
        {
            var places = Create(set.Set, element, entries, problems);
            Assert.Equal(problems.Count, places.InOrder.Count);
            Assert.Equal(problems.ToHashSet(ReferenceEqualityComparer.Instance), places.InOrder.ToHashSet(ReferenceEqualityComparer.Instance));
            // Each has a place of its own among the values: none is about the element as a whole.
            Assert.Empty(places.At(new(ProblemArea.Element)));
        }
    }

    [Fact]
    public async Task Places_problems_at_values_child_elements_and_unknown_content()
    {
        var (set, entries) = await LoadAsync(
            "<TSK A=\"TSK1\" C=\"CTR9\" G=\"x\" p:B2=\"1\" xmlns:p=\"urn:p\"><TZN A=\"1\"><PDV A=\"0006\"/></TZN><PFirst/><PSecond/><PFirst/></TSK>");
        var task = set.TaskData.Tasks[0];
        var details = ModelTree.Details(set, task, entries.Select(e => e.Diagnostic));

        var places = Create(set, task, entries, DiagnosticList.ByElement(entries)[task]);

        string[] Codes(ProblemPlace place) => [.. places.At(place).Select(e => e.Diagnostic.Code)];
        Assert.Equal(["ISOX2001"], Codes(new(ProblemArea.Field, "Customer")));
        Assert.Equal(["ISOX1001"], Codes(new(ProblemArea.Field, "Status")));
        Assert.Equal(["ISOX1005"], Codes(new(ProblemArea.Children, "TreatmentZones")));
        Assert.Equal(["ISOX1003"], Codes(new(ProblemArea.UnknownAttribute, "{urn:p}B2")));
        // Two of the same name are one each.
        Assert.Equal([0, 1, 2], Enumerable.Range(0, 3).Where(i => Codes(new(ProblemArea.UnknownElement, Index: i)) is ["ISOX1004"]));
        // From top to bottom: values, references, child elements, then what the standard does not define.
        Assert.Equal(["ISOX1001", "ISOX2001", "ISOX1005", "ISOX1003", "ISOX1004", "ISOX1004", "ISOX1004"], places.InOrder.Select(e => e.Diagnostic.Code));
        Assert.Equal(3, details.UnknownElements.Count);
        Assert.Null(ProblemPlaces.None.Of(entries[0]));
    }

    [Fact]
    public async Task Places_a_repeated_ID_at_the_ID_and_the_most_severe_first()
    {
        var (set, entries) = await LoadAsync(
            "<TSK A=\"TSK1\" G=\"1\"><TZN A=\"1\"><PNote/><PDV A=\"0006\"/></TZN></TSK><TSK A=\"TSK1\" G=\"1\"/>");
        var byElement = DiagnosticList.ByElement(entries);

        var repeated = Create(set, set.TaskData.Tasks[1], entries, byElement[set.TaskData.Tasks[1]]);
        Assert.Equal("ISOX2002", Assert.Single(repeated.At(new(ProblemArea.Field, "Id"))).Diagnostic.Code);

        var first = Create(set, set.TaskData.Tasks[0], entries, byElement[set.TaskData.Tasks[0]]);
        Assert.Equal(
            [DiagnosticSeverity.Error, DiagnosticSeverity.Info],
            first.At(new(ProblemArea.Children, "TreatmentZones")).Select(e => e.Diagnostic.Severity));
    }

    [Fact]
    public async Task Places_a_child_count_at_the_kind_and_what_a_device_element_refers_to_at_its_references()
    {
        // Process data without its DDI, which the device element refers to.
        var (set, entries) = await LoadAsync(
            "<DVC A=\"DVC1\" D=\"A000000000000000\" F=\"00\" G=\"00\">"
            + "<DET A=\"DET1\" B=\"1\" C=\"1\" E=\"0\" F=\"0\"><DOR A=\"2\"/></DET><DPD A=\"2\" C=\"1\" D=\"1\"/></DVC>");
        var device = set.TaskData.Devices[0];
        var ofData = entries.Where(e => ReferenceEquals(e.Diagnostic.Element, device.ProcessData[0])).ToList();
        Assert.NotEmpty(ofData);

        Assert.Equal(ofData.Count, Create(set, device, entries, ofData).At(new(ProblemArea.Children, "ProcessData")).Count);
        Assert.Equal(ofData.Count, Create(set, device.Elements[0], entries, ofData).At(new(ProblemArea.Children, "ObjectReferences")).Count);

        var count = new DiagnosticEntry(Report(device, IsoXmlDiagnostics.ChildCount, "DVC", 0, "DET", ChildCountLimit.AtLeast, 4, 1), DiagnosticOrigin.Validation);
        Assert.Same(count, Assert.Single(Create(set, device, entries, [count]).At(new(ProblemArea.Children, "Elements"))));
    }

    [Theory]
    [InlineData("IsoTask.Status (TSK.G)", "Status")]
    [InlineData("Value 9 of IsoTask.Status (TSK.G)", "Status")]
    [InlineData("IsoTask.Status (TSK.G) of TSK1", "Status")]
    [InlineData("IsoTimeLog.Type (TLG.C)", null)]
    public async Task Reads_which_value_a_message_names(string argument, string? field)
    {
        var (set, _) = await LoadAsync("<TSK A=\"TSK1\" G=\"1\"/>");
        var task = set.TaskData.Tasks[0];
        var entry = new DiagnosticEntry(Report(task, IsoXmlDiagnostics.NotDefinedInVersion, argument, 3, 4), DiagnosticOrigin.Validation);

        var places = Create(set, task, [], [entry]);

        Assert.Equal(field is null ? new ProblemPlace(ProblemArea.Element) : new ProblemPlace(ProblemArea.Field, field), places.Of(entry));
    }

    [Fact]
    public async Task Places_problems_that_name_no_attribute_at_the_value_they_are_about()
    {
        var (set, _) = await LoadAsync(
            "<AFE A=\"plan.pdf\" B=\"1\" C=\"\" D=\"2\"/><DVC A=\"DVC1\" D=\"A000000000000000\" F=\"00\" G=\"00\"><DET A=\"DET1\" B=\"1\" C=\"1\" E=\"0\" F=\"0\"/></DVC>");
        string? FieldOf(IsoElement element, DiagnosticDescriptor descriptor)
        {
            var entry = new DiagnosticEntry(Report(element, descriptor, "x", "y"), DiagnosticOrigin.Validation);
            return Create(set, element, [], [entry]).Of(entry)?.Name;
        }

        var file = set.TaskData.AttachedFiles[0];
        var part = set.TaskData.Devices[0].Elements[0];
        Assert.Equal("FileNameWithExtension", FieldOf(file, IsoXmlDiagnostics.ReferencedFileMissing));
        Assert.Equal("FileLength", FieldOf(file, IsoXmlDiagnostics.FileLengthMismatch));
        Assert.Equal("ParentObjectId", FieldOf(part, IsoXmlDiagnostics.DeviceElementCycle));
        Assert.Equal("ObjectId", FieldOf(part, IsoXmlDiagnostics.DuplicateObjectId));
    }

    private static ProblemPlaces Create(TaskDataSet set, IsoElement element, IEnumerable<DiagnosticEntry> all, IEnumerable<DiagnosticEntry> problems) =>
        ProblemPlaces.Create(element, ModelTree.Details(set, element, all.Select(e => e.Diagnostic)), problems);

    private static Diagnostic Report(IsoElement element, DiagnosticDescriptor descriptor, params object?[] arguments) =>
        new(descriptor, descriptor.DefaultSeverity, "message", new DiagnosticLocation(), arguments) { Element = element };

    private static async Task<(TaskDataSet Set, IReadOnlyList<DiagnosticEntry> Entries)> LoadAsync(string content)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + content + "</ISO11783_TaskData>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);
        return (loaded.TaskDataSet, DiagnosticList.Create(loaded.Diagnostics, null));
    }
}
