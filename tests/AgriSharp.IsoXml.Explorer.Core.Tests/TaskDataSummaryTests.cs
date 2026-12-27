namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TaskDataSummaryTests
{
    [Fact]
    public async Task Summarizes_the_example_set()
    {
        var zip = await TestFiles.ZipAsync();
        var opened = (await TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip), TestContext.Current.CancellationToken)).Opened!;

        var summary = TaskDataSummary.Create(opened.Set);

        Assert.Equal("4.3", summary.Version);
        Assert.Equal(
            ["TSK 5", "PFD 5", "FRM 2", "CTR 2", "DVC 3", "PDT 4", "WKR 2", "AFE 1", "CCG 1", "CCT 1", "CTP 1", "PGP 2", "VPN 2"],
            summary.Elements.Select(e => $"{e.Code} {e.Count}"));
        // The attached file announces the link list; the cells of each grid and the records of each TimeLog are in binary files.
        Assert.Equal(
            ["TASKDATA.XML TaskData", "PFD00001.XML External", "LINKLIST.XML LinkList", "GRD00001.BIN Other", "GRD00002.BIN Other", "TLG00001.XML Other", "TLG00001.BIN Other", "TLG00002.XML Other", "TLG00002.BIN Other", "TLG00003.XML Other", "TLG00003.BIN Other", "TLG00004.XML Other", "TLG00004.BIN Other", "TLG00005.XML Other", "TLG00005.BIN Other"],
            summary.Files.Select(f => $"{f.Name} {f.Kind}"));
        Assert.Equal(
            ["Main file", "Partfields", "Link list", "Grid", "Grid", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records"],
            summary.Files.Select(f => f.Holds));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    public void Tells_a_version_before_3(int version, bool early)
    {
        var set = new TaskDataSet(IsoVersion.V4, Model.IsoDataTransferOrigin.Fmis);
        set.TaskData.VersionMajor = (IsoVersion)version;

        Assert.Equal(early, TaskDataSummary.Create(set).IsEarlyVersion);
    }

    [Fact]
    public void Says_what_a_file_is_by_its_name_or_the_attached_file_that_names_it()
    {
        var set = new TaskDataSet(IsoVersion.V4, Model.IsoDataTransferOrigin.Fmis);
        set.TaskData.AttachedFiles.Add(new Model.IsoAttachedFile { FileNameWithExtension = "Plan.pdf" });
        foreach (var name in new[] { "PNT00001.BIN", "tlg00001.bin", "GRD00001.XML", "GRD1.BIN", "plan.pdf", "notes.txt" })
        {
            set.Files.Set(name, [1]);
        }

        var files = TaskDataSummary.Create(set).Files.ToDictionary(f => f.Name, f => f.Holds);

        Assert.Equal("Points", files["PNT00001.BIN"]);
        Assert.Equal("TimeLog records", files["tlg00001.bin"]);
        Assert.Equal("Other file", files["GRD00001.XML"]);
        Assert.Equal("Other file", files["GRD1.BIN"]);
        Assert.Equal("Attached file", files["plan.pdf"]);
        Assert.Equal("Other file", files["notes.txt"]);
    }

    [Fact]
    public async Task Names_files_alike_wherever_they_are_but_only_the_sets_own_as_attached()
    {
        var files = await TestFiles.FolderAsync("Export");
        var index = files.FindIndex(f => f.RelativePath == "Export/TASKDATA.XML");
        using var reader = new StreamReader(files[index].OpenRead());
        var xml = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        files[index] = TestFiles.Entry(files[index].RelativePath, System.Text.Encoding.UTF8.GetBytes(
            xml.Replace("</ISO11783_TaskData>", "<AFE A=\"Plan.pdf\" B=\"1\" C=\"\" D=\"9\"/></ISO11783_TaskData>", StringComparison.Ordinal)));
        foreach (var path in new[] { "Export/plan.pdf", "Export/Backup/Plan.pdf", "Export/Backup/LINKLIST.XML", "Export/Backup/TLG00001.BIN", "Export/FRM00007.XML", "Export/AFE00000.XML" })
        {
            files.Add(TestFiles.Entry(path, [1]));
        }

        var session = new TaskDataSession();
        await session.OpenAsync("Export", () => TaskDataOpener.OpenFolderAsync(files));
        var read = Holds(session);
        await session.ConvertAsync(IsoVersion.V3);
        var converted = Holds(session);

        Assert.Equal("Attached file", read["Export/plan.pdf"]);
        Assert.Equal("Other file", read["Export/Backup/Plan.pdf"]);
        Assert.Equal("Link list", read["Export/Backup/LINKLIST.XML"]);
        Assert.Equal("TimeLog records", read["Export/Backup/TLG00001.BIN"]);
        Assert.Equal("Farms", read["Export/FRM00007.XML"]);
        Assert.Equal("List of attached files", read["Export/AFE00000.XML"]);
        // Version 3 has no attached files: what the conversion removes keeps its name.
        Assert.Equal(read, converted);
    }

    private static Dictionary<string, string> Holds(TaskDataSession session) =>
        session.Current!.Summary.Files.ToDictionary(f => f.Name, f => f.Holds);
}
