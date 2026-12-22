using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ElementAddressTests
{
    [Fact]
    public async Task Addresses_an_element_by_its_ID_and_one_below_it_by_its_path()
    {
        var opened = await OpenAsync(withProblems: false);
        var partfield = opened.Set.TaskData.Partfields[0];

        var address = ElementAddress.Of(opened.Set, new ElementTarget(partfield, "PLN[0]"));

        Assert.Equal("PFD1/PLN[0]", address?.ToString());
        Assert.Equal(new ElementTarget(partfield, "PLN[0]"), address!.Find(opened.Set));
    }

    [Fact]
    public async Task Addresses_the_second_of_two_elements_with_the_same_ID_by_its_position()
    {
        var opened = await OpenAsync(withProblems: true);
        var workers = opened.Set.TaskData.Workers;
        Assert.Equal(workers[0].Id, workers[1].Id);

        var first = ElementAddress.Of(opened.Set, new ElementTarget(workers[0], null))!;
        var second = ElementAddress.Of(opened.Set, new ElementTarget(workers[1], null))!;

        Assert.Equal(("WKR1", "WKR[1]"), (first.ToString(), second.ToString()));
        Assert.Same(workers[0], first.Find(opened.Set)?.Element);
        Assert.Same(workers[1], second.Find(opened.Set)?.Element);
    }

    [Fact]
    public async Task Finds_the_element_again_after_a_conversion_and_in_the_original_read_again()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var selection = new ElementSelection();
        var task = session.Current!.Set.TaskData.Tasks[1];
        selection.Select(session.Current, new ElementTarget(task, null));

        await session.ConvertAsync(IsoVersion.V3);
        Assert.Same(task, selection.In(session.Current!)?.Element);

        await session.OpenAsync("example.zip", () => TaskDataOpener.ReopenAsync(session.Current!));
        var again = selection.In(session.Current!)?.Element;
        Assert.NotSame(task, again);
        Assert.Equal(task.Id, (again as IsoTask)?.Id);
    }

    [Fact]
    public async Task Gives_no_address_for_an_element_the_page_does_not_list()
    {
        var opened = await OpenAsync(withProblems: false);
        var zone = opened.Set.TaskData.Tasks[0].TreatmentZones[0];

        Assert.Null(ElementAddress.Of(opened.Set, new ElementTarget(zone, null)));
    }

    [Fact]
    public async Task Addresses_an_element_of_the_smaller_lists_by_its_ID_or_its_position()
    {
        var opened = await OpenAsync(withProblems: false);
        var crop = opened.Set.TaskData.CropTypes[0];
        var capabilities = new IsoTaskControllerCapabilities { Designator = "Terminal" };
        opened.Set.TaskData.TaskControllerCapabilities.Add(capabilities);

        var byId = ElementAddress.Of(opened.Set, new ElementTarget(crop, null))!;
        var byPosition = ElementAddress.Of(opened.Set, new ElementTarget(capabilities, null))!;

        Assert.Equal(("CTP1", "TCC[0]"), (byId.ToString(), byPosition.ToString()));
        Assert.Same(crop, byId.Find(opened.Set)?.Element);
        Assert.Same(capabilities, byPosition.Find(opened.Set)?.Element);
    }

    [Fact]
    public async Task Finds_nothing_for_an_element_the_set_does_not_have()
    {
        var opened = await OpenAsync(withProblems: false);

        Assert.Null(ElementAddress.Parse("PFD99")!.Find(opened.Set));
        Assert.Null(ElementAddress.Parse("WKR[7]")!.Find(opened.Set));
        Assert.Null(ElementAddress.Parse("XYZ1")!.Find(opened.Set));
    }

    [Theory]
    [InlineData("PFD3", "PFD3", null)]
    [InlineData("PFD-3", "PFD-3", null)]
    [InlineData("WKR[1]", "WKR[1]", null)]
    [InlineData("TSK1/TZN[0]/PDV[0]", "TSK1", "TZN[0]/PDV[0]")]
    public void Reads_its_own_text(string text, string main, string? within) =>
        Assert.Equal(new ElementAddress(main, within), ElementAddress.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("pfd3")]
    [InlineData("PFD")]
    [InlineData("PFD3/")]
    [InlineData("PFD3/PLN")]
    [InlineData("PFD3/../PLN[0]")]
    [InlineData("<script>")]
    [InlineData("PFD3\n")]
    public void Ignores_text_that_is_not_an_address(string text) => Assert.Null(ElementAddress.Parse(text));

    [Fact]
    public void Says_whether_a_choice_changed()
    {
        var selection = new ElementSelection();
        var changes = 0;
        selection.Changed += () => changes++;

        Assert.True(selection.Select(new ElementAddress("PFD1", null)));
        Assert.False(selection.Select(new ElementAddress("PFD1", null)));
        Assert.True(selection.Select(null));

        Assert.Equal(2, changes);
    }

    private static async Task<OpenedTaskData> OpenAsync(bool withProblems)
    {
        var zip = withProblems ? await TestFiles.ProblemsZipAsync() : await TestFiles.ZipAsync();
        return (await TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip), TestContext.Current.CancellationToken)).Opened!;
    }
}
