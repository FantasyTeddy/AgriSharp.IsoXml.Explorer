using System.IO.Compression;
using System.Text;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class SourceSetsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Asks_which_set_of_a_zip_file_to_open()
    {
        var outcome = await OpenAsync(Zip(
            ("USB/2024/TASKDATA.XML", Set("Baling")), ("USB/2024/PNT00001.BIN", "x"),
            ("USB/2023/taskdata.xml", Set("Sowing", "Mowing")), ("USB/2023/Old/notes.txt", "x"),
            ("USB/Broken/TASKDATA.XML", "not XML"), ("USB/readme.txt", "x")));

        Assert.Null(outcome.Opened);
        Assert.Null(outcome.Error);
        var sets = Assert.IsType<SourceSets>(outcome.Sets);
        Assert.Equal(["2023", "2024", "Broken"], sets.Sets.Select(s => s.Label));
        Assert.Equal([2, 2, 1], sets.Sets.Select(s => s.Paths.Count));
        Assert.Equal("Office 1 · 2 tasks planned", sets.Sets[0].Description);
        Assert.Null(sets.Sets[2].Description);
        Assert.Contains("not well-formed XML", sets.Sets[2].Error, StringComparison.Ordinal);
        Assert.Equal(1, sets.OtherFiles);
    }

    [Fact]
    public async Task Opens_the_chosen_set_with_only_its_files()
    {
        var sets = (await OpenAsync(Zip(
            ("2023/TASKDATA.XML", Set("Sowing")), ("2024/TASKDATA.XML", Set("Baling")), ("2024/PNT00001.BIN", "x")))).Sets!;

        var opened = Assert.IsType<OpenedTaskData>((await sets.OpenAsync(sets.Sets[1], Token)).Opened);

        Assert.Equal("usb.zip › 2024", opened.Name);
        Assert.Equal("Baling", Assert.Single(opened.Set.TaskData.Tasks).Designator);
        // The others are not a problem of this set.
        Assert.Empty(opened.LoadDiagnostics);
        Assert.Equal(["2024/TASKDATA.XML", "2024/PNT00001.BIN"], opened.Summary.Files.Select(f => f.Name));
        Assert.Equal("usb-2024.zip", TaskDataDownload.FileName(opened, DownloadFormat.Zip));

        // The original read again is the same set, and the others can still be chosen.
        var again = Assert.IsType<OpenedTaskData>((await TaskDataOpener.ReopenAsync(opened, Token)).Opened);
        Assert.Equal("Baling", Assert.Single(again.Set.TaskData.Tasks).Designator);
        Assert.Same(sets, again.Sets);
        Assert.Same(sets.Sets[1], again.Chosen);
    }

    [Fact]
    public async Task Keeps_a_set_within_the_folder_of_another_apart()
    {
        var files = await TestFiles.FolderAsync("Export");
        var count = files.Count;
        files.Add(TestFiles.Entry("Export/Backup/TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(Set("Old"))));

        var sets = (await TaskDataOpener.OpenFolderAsync(files, Token)).Sets!;
        var opened = (await sets.OpenAsync(sets.Sets[0], Token)).Opened!;

        Assert.Equal(["top folder", "Backup/TASKDATA"], sets.Sets.Select(s => s.Label));
        Assert.Equal([count, 1], sets.Sets.Select(s => s.Paths.Count));
        Assert.Empty(opened.LoadDiagnostics);
        Assert.Equal("Export-top-folder.zip", TaskDataDownload.FileName(opened, DownloadFormat.Zip));
        Assert.Equal("Export-Backup-TASKDATA.zip", TaskDataDownload.FileName((await sets.OpenAsync(sets.Sets[1], Token)).Opened!, DownloadFormat.Zip));
    }

    [Fact]
    public async Task Does_not_ask_for_one_set()
    {
        var outcome = await OpenAsync(Zip(("TASKDATA/TASKDATA.XML", Set("Sowing")), ("readme.txt", "x")));

        Assert.Null(outcome.Sets);
        Assert.Equal("usb.zip", outcome.Opened!.Name);
        Assert.Null(outcome.Opened.Sets);
    }

    [Fact]
    public async Task Of_two_names_that_differ_only_in_case_the_first_is_in_the_set()
    {
        var opened = (await OpenAsync(Zip(("TASKDATA.XML", Set("Sowing")), ("pnt00001.bin", "x"), ("PNT00001.BIN", "x")))).Opened!;

        Assert.Equal(["TASKDATA.XML", "pnt00001.bin"], opened.Summary.Files.Where(f => f.InZip).Select(f => f.Name));
        Assert.Equal(3, opened.Summary.Files.Count);
    }

    [Fact]
    public async Task The_open_set_stays_until_another_is_chosen()
    {
        var session = new TaskDataSession();
        var example = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", example.Length, new MemoryStream(example)));
        var first = session.Current;
        session.ChooseAnotherSet();
        Assert.Null(session.Choice);

        var zip = Zip(("2023/TASKDATA.XML", Set("Sowing")), ("2024/TASKDATA.XML", Set("Baling")));
        Assert.False(await session.OpenAsync("usb.zip", () => OpenAsync(zip)));

        var sets = Assert.IsType<SourceSets>(session.Choice);
        Assert.Null(session.Failure);
        Assert.Same(first, session.Current);
        session.CancelChoice();
        Assert.Null(session.Choice);
        Assert.Same(first, session.Current);

        Assert.True(await session.OpenAsync("2024", () => sets.OpenAsync(sets.Sets[1])));
        Assert.Same(sets.Sets[1], session.Current!.Chosen);
        session.ChooseAnotherSet();
        Assert.Same(sets, session.Choice);

        // A conversion is still of the same set.
        await session.ConvertAsync(IsoVersion.V3);
        Assert.Same(sets.Sets[1], session.Current!.Chosen);
        Assert.Equal("usb-2024-v3.zip", TaskDataDownload.FileName(session.Current, DownloadFormat.Zip));
    }

    private static Task<OpenOutcome> OpenAsync(byte[] zip) =>
        TaskDataOpener.OpenFileAsync("usb.zip", zip.Length, new MemoryStream(zip), Token);

    private static string Set(params string[] tasks) =>
        "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Office\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
        + string.Concat(tasks.Select((name, i) => $"<TSK A=\"TSK{i + 1}\" B=\"{name}\" G=\"1\"/>")) + "</ISO11783_TaskData>";

    private static byte[] Zip(params (string Path, string Content)[] files)
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var entry = archive.CreateEntry(path).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return zip.ToArray();
    }
}
