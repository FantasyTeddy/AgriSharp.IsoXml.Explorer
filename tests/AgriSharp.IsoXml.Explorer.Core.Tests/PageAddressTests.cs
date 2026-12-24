using System.Text;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class PageAddressTests
{
    private const string Root = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">";

    [Fact]
    public void Names_the_view_and_the_element_in_the_fragment()
    {
        var address = new PageAddress(WorkspaceView.Tasks, new ElementAddress("PFD3", "PLN[0]"));

        var uri = address.ApplyTo("https://example.org/app/#tasks-heading");

        Assert.Equal("https://example.org/app/#view=tasks&select=PFD3/PLN[0]", uri);
        Assert.Equal(address, PageAddress.FromUri(uri));
    }

    [Fact]
    public void Names_the_scope_after_the_element()
    {
        var address = new PageAddress(WorkspaceView.Tasks, new ElementAddress("TSK2", null), new ElementAddress("PFD3", null));

        var uri = address.ApplyTo("https://example.org/app/");

        Assert.Equal("https://example.org/app/#view=tasks&select=TSK2&scope=PFD3", uri);
        Assert.Equal(address, PageAddress.FromUri(uri));
        Assert.Equal(
            new PageAddress(null, null, new ElementAddress("FRM1", null)),
            PageAddress.FromUri("https://example.org/app/#scope=FRM1&scope=not%20an%20address&scope=FRM1"));

        // A scope is a main element: a path below it is dropped.
        Assert.Equal(new ElementAddress("PFD3", null), PageAddress.FromUri("https://example.org/app/#scope=PFD3/PLN[0]").Scope);
    }

    [Fact]
    public void Leaves_out_what_is_not_chosen()
    {
        Assert.Equal("https://example.org/app/#select=PFD3", new PageAddress(null, new ElementAddress("PFD3", null)).ApplyTo("https://example.org/app/"));
        Assert.Equal("https://example.org/app/#view=map", new PageAddress(WorkspaceView.Map, null).ApplyTo("https://example.org/app/"));
        Assert.Equal("https://example.org/app/", new PageAddress(null, null).ApplyTo("https://example.org/app/#view=map"));
    }

    [Fact]
    public void Reads_an_escaped_element_and_ignores_what_it_does_not_know()
    {
        Assert.Equal(
            new PageAddress(null, new ElementAddress("PFD3", "PLN[0]")),
            PageAddress.FromUri("https://example.org/app/#select=PFD3%2FPLN%5B0%5D"));
        Assert.Equal(new PageAddress(null, null), PageAddress.FromUri("https://example.org/app/#tasks-heading"));
        Assert.Equal(
            new PageAddress(WorkspaceView.Devices, null),
            PageAddress.FromUri("https://example.org/app/#view=devices&zoom=3&select=not%20an%20address"));
        Assert.Equal(new PageAddress(null, null), PageAddress.FromUri("https://example.org/app/#view=Tasks"));
        Assert.Equal(new PageAddress(null, null), PageAddress.FromUri("https://example.org/app/"));
    }

    [Fact]
    public async Task Opens_a_set_with_partfields_on_the_map()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));

        Assert.Equal(WorkspaceView.Map, PageAddress.OpensOn(session.Current!));
    }

    [Theory]
    [InlineData("<TSK A=\"TSK1\" B=\"Made-up task\" G=\"1\"/>", WorkspaceView.Tasks)]
    [InlineData("<PFD A=\"PFD1\" C=\"Field without a boundary\" D=\"10000\"/><TSK A=\"TSK1\" B=\"Made-up task\" E=\"PFD1\" G=\"1\"/>", WorkspaceView.Tasks)]
    [InlineData("<DVC A=\"DVC1\" B=\"Made-up device\" D=\"A00084000E2A9B12\" F=\"31303030303030\" G=\"FF656E00000000\"><DET A=\"DET1\" B=\"1\" C=\"1\" E=\"0\" F=\"0\"/></DVC>", WorkspaceView.Devices)]
    [InlineData("<CTR A=\"CTR1\" B=\"Made-up customer\"/>", WorkspaceView.Files)]
    public async Task Opens_a_set_without_anything_to_map_on_the_best_view(string content, WorkspaceView expected)
    {
        var xml = Encoding.UTF8.GetBytes(Root + content + "</ISO11783_TaskData>");
        var session = new TaskDataSession();
        await session.OpenAsync("TASKDATA.XML", () => TaskDataOpener.OpenFileAsync("TASKDATA.XML", xml.Length, new MemoryStream(xml)));

        Assert.Equal(expected, PageAddress.OpensOn(session.Current!));
    }

    [Theory]
    [InlineData("<TSK A=\"TSK1\" G=\"4\"><TLG A=\"TLG00001\" C=\"1\"/></TSK>", true)]
    [InlineData("<TSK A=\"TSK1\" G=\"4\"/>", false)]
    [InlineData("<TSK A=\"TSK1\" G=\"4\"><TLG A=\"TLG00001\" C=\"1\"/></TSK><TSK A=\"TSK2\" G=\"1\"/>", false)]
    [InlineData("<PFD A=\"PFD1\" C=\"Field\" D=\"0\"><PNT A=\"1\" C=\"50\" D=\"10\"/></PFD><TSK A=\"TSK1\" G=\"4\"><TLG A=\"TLG00001\" C=\"1\"/></TSK>", false)]
    public async Task Opens_at_the_only_task_if_the_map_would_be_empty_without_its_track(string content, bool atTheTask)
    {
        var xml = Encoding.UTF8.GetBytes(Root + content + "</ISO11783_TaskData>");
        var session = new TaskDataSession();
        await session.OpenAsync("TASKDATA.XML", () => TaskDataOpener.OpenFileAsync("TASKDATA.XML", xml.Length, new MemoryStream(xml)));

        var set = session.Current!;
        Assert.Same(atTheTask ? set.Set.TaskData.Tasks[0] : null, PageAddress.OpensAt(set));
    }
}
