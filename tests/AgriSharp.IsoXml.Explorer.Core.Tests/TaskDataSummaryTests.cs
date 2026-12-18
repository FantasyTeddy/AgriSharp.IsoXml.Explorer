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
        Assert.Equal("Farm management software", summary.Origin);
        Assert.Equal("ISOXML Explorer Example data 1", summary.ManagementSoftware);
        Assert.Null(summary.TaskController);
        Assert.Equal(
            ["TSK 4", "PFD 5", "FRM 2", "CTR 2", "DVC 2", "PDT 4", "WKR 2", "AFE 1", "CCG 1", "CCT 1", "CTP 1", "PGP 2", "VPN 2"],
            summary.Elements.Select(e => $"{e.Code} {e.Count}"));
        // The attached file announces the link list; the cells of each grid and the records of each TimeLog are in binary files.
        Assert.Equal(
            ["TASKDATA.XML TaskData", "PFD00001.XML External", "LINKLIST.XML LinkList", "GRD00001.BIN Other", "GRD00002.BIN Other", "TLG00001.XML Other", "TLG00001.BIN Other", "TLG00002.XML Other", "TLG00002.BIN Other"],
            summary.Files.Select(f => $"{f.Name} {f.Kind}"));
    }

    [Fact]
    public void States_a_task_controller_only_when_the_file_does()
    {
        var set = new TaskDataSet(IsoVersion.V3, Model.IsoDataTransferOrigin.Mics);
        set.TaskData.ManagementSoftwareManufacturer = "Maker";
        set.TaskData.ManagementSoftwareVersion = "2";
        set.TaskData.TaskControllerManufacturer = "Terminal";

        var summary = TaskDataSummary.Create(set);

        Assert.Equal("Task controller", summary.Origin);
        Assert.Equal("Maker 2", summary.ManagementSoftware);
        Assert.Equal("Terminal", summary.TaskController);
        Assert.Empty(summary.Elements);
    }
}
