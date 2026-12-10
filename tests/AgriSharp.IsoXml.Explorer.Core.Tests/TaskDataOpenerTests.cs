using System.Text;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TaskDataOpenerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Opens_a_zip_file()
    {
        var zip = await TestFiles.ZipAsync();

        var outcome = await TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new NonSeekableStream(zip), Token);

        Assert.Null(outcome.Error);
        Assert.Equal("example.zip", outcome.Name);
        var opened = Assert.IsType<OpenedTaskData>(outcome.Opened);
        Assert.Empty(opened.LoadDiagnostics);
        Assert.Equal(4, opened.Set.TaskData.Tasks.Count);
        Assert.Equal(3, opened.Set.TaskData.Partfields.Count);
    }

    [Fact]
    public async Task Opens_the_examples_as_files()
    {
        var plain = await TaskDataOpener.OpenExampleAsync(withProblems: false, Token);
        var problems = await TaskDataOpener.OpenExampleAsync(withProblems: true, Token);

        Assert.Equal("example.zip", plain.Name);
        Assert.Empty(Assert.IsType<OpenedTaskData>(plain.Opened).LoadDiagnostics);
        Assert.Equal("example-problems.zip", problems.Name);
        Assert.Equal(Examples.ProblemsVariant.Expected.Count, Assert.IsType<OpenedTaskData>(problems.Opened).LoadDiagnostics.Count);
    }

    [Fact]
    public async Task The_examples_convert_to_version_3_as_described()
    {
        // The plain example converts, with what it reports; the one with problems is refused for its template task.
        var plain = await Examples.ExampleSet.CreateAsync(Token);
        var converted = await plain.ConvertAsync(IsoVersion.V3, cancellationToken: Token);
        var problems = Assert.IsType<OpenedTaskData>((await TaskDataOpener.OpenExampleAsync(withProblems: true, Token)).Opened).Set;
        var refused = await problems.ConvertAsync(IsoVersion.V3, cancellationToken: Token);

        Assert.False(converted.HasErrors);
        Assert.Equal(
            Examples.ExampleSet.ConversionToV3.Select(e => e.Code + " " + e.Element).Order(StringComparer.Ordinal),
            converted.Diagnostics.Select(d => d.Code + " " + Where(d.Location)).Order(StringComparer.Ordinal));
        var refusal = Assert.Single(refused.Diagnostics, d => d.Severity == Diagnostics.DiagnosticSeverity.Error);
        Assert.Equal(Examples.ProblemsVariant.ConversionToV3Refusal, (refusal.Code, Where(refusal.Location)));
        Assert.Equal(IsoVersion.V4, problems.TaskData.VersionMajor);

        var v3 = await Examples.ExampleFiles.ExampleV3Async(Token);
        var opened = Assert.IsType<OpenedTaskData>((await TaskDataOpener.OpenFileAsync("example-v3.zip", v3.Length, new MemoryStream(v3), Token)).Opened);
        Assert.Equal(IsoVersion.V3, opened.Set.TaskData.VersionMajor);
        Assert.Empty(opened.LoadDiagnostics);
        // Loading does not report content the version does not define; validation does.
        Assert.Empty((await opened.Set.ValidateAsync(cancellationToken: Token)).Diagnostics);
    }

    // The element path below the root, or the file for a diagnostic without an element.
    private static string? Where(Diagnostics.DiagnosticLocation location) =>
        location.ElementPath is { } path && path.StartsWith("ISO11783_TaskData/", StringComparison.Ordinal)
            ? path["ISO11783_TaskData/".Length..]
            : location.ElementPath ?? location.FilePath;

    [Fact]
    public async Task Files_of_a_zip_can_be_read_after_opening()
    {
        // The set reads a zip archive's other files on demand, from the copy of the browser's stream.
        var set = await Examples.ExampleSet.CreateAsync(Token);
        set.Files.Set("TLG00099.BIN", [1, 2, 3]);
        using var saved = new MemoryStream();
        (await set.SaveZipAsync(saved, cancellationToken: Token)).ThrowIfErrors();
        var zip = saved.ToArray();
        var opened = (await TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new NonSeekableStream(zip), Token)).Opened!;

        await using var file = await opened.Set.Files.OpenReadAsync("TLG00099.BIN", Token);
        using var content = new MemoryStream();
        await file.CopyToAsync(content, Token);

        Assert.Equal([1, 2, 3], content.ToArray());
    }

    [Fact]
    public async Task Keeps_what_loading_reported()
    {
        var zip = await TestFiles.ProblemsZipAsync();

        var outcome = await TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new NonSeekableStream(zip), Token);

        Assert.Equal(11, Assert.IsType<OpenedTaskData>(outcome.Opened).LoadDiagnostics.Count);
    }

    [Fact]
    public async Task An_empty_file_is_reported_in_the_library_s_words()
    {
        var outcome = await TaskDataOpener.OpenFileAsync("empty.xml", 0, new NonSeekableStream([]), Token);

        Assert.Null(outcome.Opened);
        Assert.Equal("empty.xml", outcome.Name);
        Assert.Contains("empty", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_not_task_data_is_reported()
    {
        var text = Encoding.UTF8.GetBytes("This is not XML.");

        var outcome = await TaskDataOpener.OpenFileAsync("notes.txt", text.Length, new NonSeekableStream(text), Token);

        Assert.Null(outcome.Opened);
        Assert.Contains("not well-formed XML", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_size_that_differs_from_the_content_does_no_harm()
    {
        var zip = await TestFiles.ZipAsync();

        var outcome = await TaskDataOpener.OpenFileAsync("example.zip", 10, new NonSeekableStream(zip), Token);

        Assert.NotNull(outcome.Opened);
    }

    [Fact]
    public async Task A_file_larger_than_a_browser_tab_can_hold_is_refused_before_reading()
    {
        var outcome = await TaskDataOpener.OpenFileAsync("huge.zip", 3L << 30, new NonSeekableStream([]), Token);

        Assert.Contains("larger than 2 GB", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opens_a_folder_named_after_the_chosen_folder()
    {
        var files = await TestFiles.FolderAsync("Export");

        var outcome = await TaskDataOpener.OpenFolderAsync(files, Token);

        Assert.Equal("Export", outcome.Name);
        var opened = Assert.IsType<OpenedTaskData>(outcome.Opened);
        Assert.Empty(opened.LoadDiagnostics);
        Assert.Equal(3, opened.Set.TaskData.Partfields.Count);
    }

    [Fact]
    public async Task Opens_a_folder_whose_task_data_is_in_a_subfolder()
    {
        var files = await TestFiles.FolderAsync("Export/TASKDATA");

        var outcome = await TaskDataOpener.OpenFolderAsync(files, Token);

        Assert.Equal("Export", outcome.Name);
        Assert.Equal(4, Assert.IsType<OpenedTaskData>(outcome.Opened).Set.TaskData.Tasks.Count);
    }

    [Fact]
    public async Task A_subfolder_next_to_the_task_data_is_reported_by_the_library()
    {
        var files = await TestFiles.FolderAsync("Export");
        files.Add(TestFiles.Entry("Export/Backup/notes.txt", [1]));

        var outcome = await TaskDataOpener.OpenFolderAsync(files, Token);

        var diagnostic = Assert.Single(Assert.IsType<OpenedTaskData>(outcome.Opened).LoadDiagnostics);
        Assert.Equal("ISOX5003", diagnostic.Code);
    }

    [Fact]
    public async Task A_folder_without_task_data_is_reported()
    {
        var outcome = await TaskDataOpener.OpenFolderAsync([TestFiles.Entry("Photos/field.jpg", [1, 2, 3])], Token);

        Assert.Equal("Photos", outcome.Name);
        Assert.Contains("TASKDATA.XML", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_given_without_its_paths_is_opened_by_file_names()
    {
        var files = (await TestFiles.FolderAsync("Export")).Select(f => f with { RelativePath = f.RelativePath.Split('/')[^1] }).ToList();

        var outcome = await TaskDataOpener.OpenFolderAsync(files, Token);

        Assert.Equal("The folder", outcome.Name);
        Assert.Equal(4, Assert.IsType<OpenedTaskData>(outcome.Opened).Set.TaskData.Tasks.Count);
    }

    [Fact]
    public async Task An_empty_folder_is_reported()
    {
        var outcome = await TaskDataOpener.OpenFolderAsync([], Token);

        Assert.Equal("The folder is empty.", outcome.Error);
    }

    [Fact]
    public async Task A_file_that_became_shorter_is_reported()
    {
        var outcome = await TaskDataOpener.OpenFolderAsync([new FolderFile("Export/TASKDATA.XML", 100, () => new MemoryStream([1, 2]))], Token);

        Assert.Contains("became shorter", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unexpected_error_is_shown_without_the_lines_after_its_message()
    {
        var outcome = await TaskDataOpener.OpenFolderAsync(
            [new FolderFile("Export/TASKDATA.XML", 10, () => throw new InvalidOperationException("Could not read.\n    at readFileData (blazor.js:1)"))],
            Token);

        Assert.Equal("Something went wrong: Could not read.", outcome.Error);
    }

    /// <summary>A stream that cannot seek, as the browser gives a chosen file.</summary>
    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content, writable: false)
    {
        public override bool CanSeek => false;
    }
}
