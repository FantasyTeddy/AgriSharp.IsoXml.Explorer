using AgriSharp.IsoXml.Explorer.Examples;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ModelTreeTests
{
    [Fact]
    public async Task Lists_the_main_elements_by_kind()
    {
        var groups = ModelTree.Groups(await ExampleSet.CreateAsync(TestContext.Current.CancellationToken));

        Assert.Equal(["PFD", "TSK", "DVC", "PDT", "FRM", "CTR", "WKR"], groups.Select(g => g.Code));
        Assert.Equal([5, 4, 2, 4, 2, 2, 2], groups.Select(g => g.Elements.Count));
        Assert.Equal("TSK1 · Spring fertilizing", ModelTree.Title(groups[1].Elements[0]));
        Assert.Equal("CTR1 · Sam Miller", ModelTree.Title(groups[5].Elements[0]));
    }

    [Fact]
    public async Task Shows_a_device_elements_values()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var boom = set.TaskData.Devices[0].Elements[1];

        var details = ModelTree.Details(set, boom);

        Assert.Equal(("DET", "DET2 · Boom", "Device element"), (details.Code, details.Title, ModelTree.Kind(boom)));
        Assert.Equal(
            [("Id", "DET2"), ("ObjectId", "2"), ("Type", "Function"), ("Designator", "Boom"), ("Number", "1"), ("ParentObjectId", "1")],
            details.Fields.Select(f => (f.Name, f.Value)));
        Assert.Equal([("ObjectReferences", "DOR", 1)], details.Children.Select(c => (c.Name, c.Code, c.Count)));
        Assert.Empty(details.ReferencedBy);
    }

    [Fact]
    public async Task Shows_the_roots_values_and_what_it_holds()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);

        var details = ModelTree.Details(set, set.TaskData);

        Assert.Null(details.File);
        Assert.Empty(details.ReferencedBy);
        Assert.Equal(
            ["VersionMajor", "VersionMinor", "ManagementSoftwareManufacturer", "ManagementSoftwareVersion", "DataTransferOrigin"],
            details.Fields.Select(f => f.Name));
        Assert.Equal(["4", "3"], details.Fields.Take(2).Select(f => f.Value));
        Assert.Contains(new ModelChildren("Tasks", "TSK", 4), details.Children);
    }

    [Fact]
    public async Task Shows_values_references_and_child_counts()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);
        var task = set.TaskData.Tasks[0];

        var details = ModelTree.Details(set, task);

        Assert.Equal("TSK", details.Code);
        Assert.Null(details.File);
        Assert.Contains(new ModelField("Status", "Completed"), details.Fields);
        var customer = Assert.Single(details.Fields, f => f.Name == "Customer");
        Assert.Equal("CTR1", customer.Value);
        Assert.Same(set.TaskData.Customers[0], customer.Target);
        Assert.Equal(
            [
                new("TreatmentZones", "TZN", 3),
                new("Times", "TIM", 2),
                new("WorkerAllocations", "WAN", 1),
                new("DeviceAllocations", "DAN", 2),
                new("Connections", "CNN", 1),
                new("ProductAllocations", "PAN", 1),
                new("TimeLogs", "TLG", 1),
                new("Grids", "GRD", 1),
            ],
            details.Children);
        Assert.Empty(details.UnknownAttributes);
    }

    [Fact]
    public async Task Names_the_external_file_and_leaves_out_values_that_are_not_set()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);

        var details = ModelTree.Details(set, set.TaskData.Partfields[1]);

        Assert.Equal("PFD00001", details.File);
        Assert.Equal(["Id", "Designator", "Area", "Customer", "Farm"], details.Fields.Select(f => f.Name));
        Assert.Contains(new ModelField("Area", "100200"), details.Fields);
    }

    [Fact]
    public async Task Shows_what_the_file_has_but_the_standard_does_not_define()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var loaded = await TaskDataSet.LoadAsync(new MemoryStream(zip), cancellationToken: TestContext.Current.CancellationToken);
        var root = loaded.TaskDataSet.TaskData;

        var task = ModelTree.Details(loaded.TaskDataSet, root.Tasks[0]);
        var customer = ModelTree.Details(loaded.TaskDataSet, root.Customers[0]);
        var spraying = ModelTree.Details(loaded.TaskDataSet, root.Tasks[2]);
        var brook = ModelTree.Details(loaded.TaskDataSet, root.Customers[1]);
        var mowing = ModelTree.Details(loaded.TaskDataSet, root.Tasks[1]);

        Assert.Equal([new("PExample", "content the standard does not define")], task.UnknownAttributes);
        Assert.Equal("<PEX A=\"1\" />", Assert.Single(customer.UnknownElements));
        Assert.Contains(new ModelField("Status", "9 (not defined by the standard)"), spraying.Fields);
        Assert.Contains(new ModelField("LastName", "(empty)"), brook.Fields);
        Assert.Contains(new ModelField("Partfield", "PFD9 (not found)"), mowing.Fields);
    }

    [Fact]
    public async Task Marks_values_the_diagnostics_report_as_missing_or_unreadable()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var loaded = await TaskDataSet.LoadAsync(new MemoryStream(zip), cancellationToken: TestContext.Current.CancellationToken);
        var root = loaded.TaskDataSet.TaskData;

        var brook = ModelTree.Details(loaded.TaskDataSet, root.Customers[1], loaded.Diagnostics);
        var south = ModelTree.Details(loaded.TaskDataSet, root.Partfields[1], loaded.Diagnostics);
        var north = ModelTree.Details(loaded.TaskDataSet, root.Partfields[0], loaded.Diagnostics);

        // The model holds "" and 0 in their place; the file has no last name, and the area with its unit.
        Assert.Contains(new ModelField("LastName", "missing", null, ValueProblem.Missing), brook.Fields);
        Assert.Contains(new ModelField("Area", "10.02 ha", null, ValueProblem.Unreadable), south.Fields);
        Assert.Equal(["Id", "Designator", "Area", "Customer", "Farm"], south.Fields.Select(f => f.Name));
        Assert.DoesNotContain(north.Fields, f => f.Problem != ValueProblem.None);

        // After validation the page shows the merged list: validation reports the missing value and the unreadable
        // one again.
        var validation = await loaded.TaskDataSet.ValidateAsync(cancellationToken: TestContext.Current.CancellationToken);
        var shown = DiagnosticList.Create(loaded.Diagnostics, validation.Diagnostics).Select(e => e.Diagnostic).ToList();
        Assert.Contains(new ModelField("LastName", "missing", null, ValueProblem.Missing), ModelTree.Details(loaded.TaskDataSet, root.Customers[1], shown).Fields);
        Assert.Contains(new ModelField("Area", "10.02 ha", null, ValueProblem.Unreadable), ModelTree.Details(loaded.TaskDataSet, root.Partfields[1], shown).Fields);
    }

    [Fact]
    public async Task Refuses_an_element_it_does_not_show()
    {
        var set = await ExampleSet.CreateAsync(TestContext.Current.CancellationToken);

        Assert.False(ModelTree.Shows(set.TaskData.CropTypes[0]));
        Assert.Throws<ArgumentException>(() => ModelTree.Details(set, set.TaskData.CropTypes[0]));
    }
}
