namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class DownloadTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_every_file_of_the_zip_with_its_size_and_whether_a_download_writes_it()
    {
        var opened = await OpenExampleAsync();

        var summary = Summary(opened);

        Assert.Equal(
            ["TASKDATA.XML TaskData Yes", "PFD00001.XML External Yes", "GRD00001.BIN Other Yes", "GRD00002.BIN Other Yes", "TLG00001.XML Other Yes", "TLG00001.BIN Other Yes", "TLG00002.XML Other Yes", "TLG00002.BIN Other Yes", "TLG00003.XML Other Yes", "TLG00003.BIN Other Yes", "TLG00004.XML Other Yes", "TLG00004.BIN Other Yes", "TLG00005.XML Other Yes", "TLG00005.BIN Other Yes", "LINKLIST.XML LinkList Yes"],
            summary.Files.Select(f => $"{f.Name} {f.Kind} {f.ZipDownload}"));
        Assert.All(summary.Files, f => Assert.True(f.Size > 0));
        Assert.Equal(13, summary.LeftOutOfXml);
    }

    [Fact]
    public async Task After_a_conversion_the_files_it_removed_are_listed_as_not_downloaded()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));

        await session.ConvertAsync(IsoVersion.V3);

        var summary = Summary(session.Current!);
        Assert.Equal("No: removed by the conversion", summary.Files.Single(f => f.Kind == SetFileKind.LinkList).ZipDownload);
        // The grids' and the TimeLogs' files stay: version 3 has both.
        Assert.Equal(12, summary.LeftOutOfXml);
    }

    [Fact]
    public async Task Files_outside_the_folder_of_the_task_data_are_not_part_of_a_download()
    {
        var files = await TestFiles.FolderAsync("Export");
        files.Add(TestFiles.Entry("Export/Backup/notes.txt", [1, 2]));
        files.Add(TestFiles.Entry("Export/TLG00099.BIN", [1, 2, 3]));
        var opened = (await TaskDataOpener.OpenFolderAsync(files, Token)).Opened!;

        var summary = Summary(opened);

        Assert.Equal("No: not part of the set", summary.Files.Single(f => f.Name == "Export/Backup/notes.txt").ZipDownload);
        var log = summary.Files.Single(f => f.Name == "Export/TLG00099.BIN");
        Assert.Equal((SetFileKind.Other, 3L, "Yes"), (log.Kind, log.Size, log.ZipDownload));
        Assert.Equal(14, summary.LeftOutOfXml);

        // A scope knows the set's files by their names in the folder; a file outside it holds nothing of the set.
        var meadow = opened.Set.TaskData.Partfields.Single(p => p.Designator == "Meadow");
        var scope = ScopeIndex.Build(opened.Set).Of(meadow);
        Assert.Equal(
            ["Export/TASKDATA.XML", "Export/PFD00001.XML", "Export/TLG00002.XML", "Export/TLG00002.BIN"],
            summary.Files.Where(scope.Holds).Select(f => f.Name));
        Assert.Null(summary.Files.Single(f => f.Name == "Export/Backup/notes.txt").NameInSet);
    }

    [Fact]
    public async Task An_external_file_that_cannot_be_read_is_written_unchanged_to_a_zip()
    {
        var files = await TestFiles.FolderAsync("Export");
        var index = files.FindIndex(f => f.RelativePath.EndsWith("PFD00001.XML", StringComparison.Ordinal));
        files[index] = TestFiles.Entry(files[index].RelativePath, "<XFC><PFD"u8.ToArray());
        var session = new TaskDataSession();
        await session.OpenAsync("Export", () => TaskDataOpener.OpenFolderAsync(files));

        var row = Summary(session.Current!).Files.Single(f => f.Name == "Export/PFD00001.XML");
        var saved = await session.SaveAsync(DownloadFormat.Zip);

        Assert.Equal((SetFileKind.External, "Yes, unchanged (not read)"), (row.Kind, row.ZipDownload));
        Assert.NotNull(row.UnavailableReason);
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(saved!.Content));
        Assert.Contains(archive.Entries, e => e.Name == "PFD00001.XML");

        // Only TASKDATA.XML leaves it out, with its reference, as well as the link list, the grids' and the TimeLogs' files.
        var summary = Summary(session.Current!);
        var xml = await session.SaveAsync(DownloadFormat.Xml);
        Assert.Equal(14, summary.LeftOutOfXml);
        Assert.DoesNotContain("PFD00001", System.Text.Encoding.UTF8.GetString(xml!.Content), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_single_xml_file_lists_itself_and_the_external_files_it_misses()
    {
        var zip = await TestFiles.ZipAsync();
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(zip));
        using var xml = new MemoryStream();
        await using (var entry = await archive.Entries.Single(e => e.Name == "TASKDATA.XML").OpenAsync(Token))
        {
            await entry.CopyToAsync(xml, Token);
        }

        var opened = (await TaskDataOpener.OpenFileAsync("TASKDATA.XML", xml.Length, new MemoryStream(xml.ToArray()), Token)).Opened!;

        Assert.Equal(
            [$"TASKDATA.XML TaskData {xml.Length} Yes", "PFD00001.XML External  No: missing"],
            Summary(opened).Files.Select(f => $"{f.Name} {f.Kind} {f.Size} {f.ZipDownload}"));
    }

    [Fact]
    public async Task Downloads_a_zip_that_reads_back_as_the_set()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        await session.ConvertAsync(IsoVersion.V3);

        var saved = await session.SaveAsync(DownloadFormat.Zip);

        Assert.NotNull(saved);
        Assert.Equal("example-v3.zip", saved.FileName);
        Assert.Empty(saved.Report);
        var reread = await TaskDataSet.LoadAsync(new MemoryStream(saved.Content), cancellationToken: Token);
        Assert.Empty(reread.Diagnostics);
        Assert.Equal(IsoVersion.V3, reread.TaskDataSet.TaskData.VersionMajor);
        Assert.Equal(("example-v3.zip", 0), (session.LastSave?.FileName, session.LastSave?.Report.Count));
        Assert.Equal(SessionActivity.None, session.Activity);
    }

    [Fact]
    public async Task Downloading_only_the_xml_reports_the_files_it_leaves_out()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));

        var saved = await session.SaveAsync(DownloadFormat.Xml);

        Assert.Equal("TASKDATA.XML", saved?.FileName);
        var entry = Assert.Single(saved!.Report);
        Assert.Equal(("ISOX5010", DiagnosticOrigin.Saving), (entry.Diagnostic.Code, entry.Origin));
        Assert.Equal((byte)'<', saved.Content[0]);
    }

    [Fact]
    public async Task A_set_with_problems_is_downloaded_as_it_is()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ProblemsZipAsync();
        await session.OpenAsync("example-problems.zip", () => TaskDataOpener.OpenFileAsync("example-problems.zip", zip.Length, new MemoryStream(zip)));

        var saved = await session.SaveAsync(DownloadFormat.Zip);

        Assert.Equal("example-problems.zip", saved?.FileName);
        Assert.Contains(saved!.Report, e => e.Diagnostic.Severity == Diagnostics.DiagnosticSeverity.Error);
        Assert.NotEmpty(saved.Content);

        // Opening a set starts without the note on the last download.
        await session.OpenAsync("example-problems.zip", () => TaskDataOpener.ReopenAsync(session.Current!));
        Assert.Null(session.LastSave);
    }

    [Fact]
    public async Task A_download_the_browser_refused_is_not_reported_as_downloading()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        Assert.NotNull(await session.SaveAsync(DownloadFormat.Zip));
        Assert.NotNull(session.LastSave);

        session.DownloadFailed("Blocked.");

        Assert.Null(session.LastSave);
        Assert.Equal("The browser did not take the download. Blocked.", session.SaveFailure);
        await session.OpenAsync("example.zip", () => TaskDataOpener.ReopenAsync(session.Current!));
        Assert.Null(session.SaveFailure);
    }

    [Theory]
    [InlineData("example.zip", "example.zip")]
    [InlineData("Export", "Export.zip")]
    [InlineData("field.XML", "field.zip")]
    public async Task Names_a_zip_download_after_what_was_opened(string opened, string expected)
    {
        var set = await OpenExampleAsync(opened);

        Assert.Equal(expected, TaskDataDownload.FileName(set, DownloadFormat.Zip));
        Assert.Equal("TASKDATA.XML", TaskDataDownload.FileName(set, DownloadFormat.Xml));
    }

    private static TaskDataSummary Summary(OpenedTaskData opened) =>
        TaskDataSummary.Create(opened.Set, opened.Source, opened.Conversion is not null, opened.LoadDiagnostics);

    private static async Task<OpenedTaskData> OpenExampleAsync(string name = "example.zip")
    {
        var zip = await TestFiles.ZipAsync();
        return (await TaskDataOpener.OpenFileAsync(name, zip.Length, new MemoryStream(zip), Token)).Opened!;
    }
}
