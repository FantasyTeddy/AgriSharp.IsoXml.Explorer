namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TaskDataSessionTests
{
    [Fact]
    public async Task A_failed_attempt_keeps_the_open_set()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var first = session.Current;

        var opened = await session.OpenAsync("empty.xml", () => TaskDataOpener.OpenFileAsync("empty.xml", 0, new MemoryStream()));

        Assert.False(opened);
        Assert.Same(first, session.Current);
        Assert.Equal("empty.xml", session.Failure?.Name);
    }

    [Fact]
    public async Task Closing_forgets_the_set_and_what_was_said_about_it()
    {
        var session = new TaskDataSession();
        var changes = 0;
        session.Close();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        await session.PreviewConversionAsync(IsoVersion.V3);
        await session.SaveAsync(DownloadFormat.Zip);
        await session.OpenAsync("empty.xml", () => TaskDataOpener.OpenFileAsync("empty.xml", 0, new MemoryStream()));
        Assert.NotNull(session.Preview);
        Assert.NotNull(session.LastSave);
        Assert.NotNull(session.Failure);
        session.Changed += () => changes++;

        session.Close();

        Assert.Null(session.Current);
        Assert.Null(session.Preview);
        Assert.Null(session.LastSave);
        Assert.Null(session.Failure);
        Assert.Equal(1, changes);
        Assert.True(await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip))));
    }

    [Fact]
    public async Task Does_not_close_the_set_while_busy()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var reading = new TaskCompletionSource<OpenOutcome>();
        var second = session.OpenAsync("slow.zip", () => reading.Task);

        session.Close();

        Assert.NotNull(session.Current);
        reading.SetResult(new OpenOutcome("slow.zip", null, "failed"));
        await second;
    }

    [Fact]
    public async Task Ignores_a_second_request_while_reading()
    {
        var session = new TaskDataSession();
        var reading = new TaskCompletionSource<OpenOutcome>();
        var first = session.OpenAsync("slow.zip", () => reading.Task);

        var second = await session.OpenAsync("other.zip", () => throw new InvalidOperationException("must not be called"));

        Assert.False(second);
        Assert.Equal("slow.zip", session.Reading);
        reading.SetResult(new OpenOutcome("slow.zip", null, "failed"));
        await first;
        Assert.Null(session.Reading);
    }

    [Fact]
    public async Task Reports_each_change()
    {
        var session = new TaskDataSession();
        var changes = 0;
        session.Changed += () => changes++;

        await session.OpenAsync("x.zip", () => Task.FromResult(new OpenOutcome("x.zip", null, "failed")));

        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task Opening_validates_the_set_before_it_is_shown()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ProblemsZipAsync();
        var shown = new List<int>();
        session.Changed += () =>
        {
            if (session.Current is { } open)
            {
                shown.Add(open.Diagnostics.Count);
            }
        };

        await session.OpenAsync("problems.zip", () => TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip)));

        var current = session.Current!;
        Assert.Equal(10, current.ValidationDiagnostics?.Count);
        Assert.Equal([12], shown);
        Assert.All(current.Diagnostics.Take(10), e => Assert.Equal(DiagnosticOrigin.Validation, e.Origin));
        Assert.All(current.Diagnostics.Skip(10), e => Assert.Equal(DiagnosticOrigin.Loading, e.Origin));
        Assert.Equal("7 errors, 3 warnings and 2 notes.", current.Describe(current.Diagnostics));
        Assert.Equal(SessionActivity.None, session.Activity);
        Assert.Null(session.ValidationFailure);
    }

    [Fact]
    public async Task A_set_not_validated_says_that_its_problems_were_found_when_read()
    {
        var zip = await TestFiles.ProblemsZipAsync();
        var opened = (await TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip), TestContext.Current.CancellationToken)).Opened!;

        Assert.Equal("When read: 7 errors, 2 warnings and 2 notes.", opened.Describe(opened.Diagnostics));
        Assert.Equal("When read: No problems found.", opened.Describe([]));
    }

    [Fact]
    public async Task A_set_that_cannot_be_validated_opens_and_says_why()
    {
        var token = TestContext.Current.CancellationToken;
        var zip = await TestFiles.ZipAsync();
        var source = (await TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip), token)).Opened!.Source;
        // Validation reads the files of the set again, which a closed stream no longer gives.
        LoadResult loaded;
        using (var stream = new MemoryStream(zip))
        {
            loaded = await TaskDataSet.LoadAsync(stream, cancellationToken: token);
        }

        var session = new TaskDataSession();

        var opened = await session.OpenAsync("closed.zip", () => Task.FromResult(new OpenOutcome("closed.zip", new OpenedTaskData("closed.zip", loaded, source, _ => Task.FromResult(loaded)), null)));

        Assert.True(opened);
        Assert.NotNull(session.ValidationFailure);
        Assert.Null(session.Current!.ValidationDiagnostics);
        Assert.StartsWith("When read: ", session.Current.Describe(session.Current.Diagnostics), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Converting_replaces_the_set_with_a_validated_revision()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var original = session.Current!;

        await session.ConvertAsync(IsoVersion.V3);

        var revision = session.Current!;
        Assert.NotSame(original, revision);
        Assert.Same(original.Set, revision.Set);
        Assert.Equal(IsoVersion.V3, revision.Set.TaskData.VersionMajor);
        var conversion = Assert.IsType<ConversionReport>(revision.Conversion);
        Assert.Equal(("4.3", "3.3", false), (conversion.From, conversion.ToText, conversion.Refused));
        Assert.Equal(Examples.ExampleSet.ConversionToV3.Count, conversion.Entries.Count);
        Assert.All(conversion.Entries, e => Assert.Equal(DiagnosticOrigin.Conversion, e.Origin));
        Assert.NotNull(revision.ValidationDiagnostics);
        Assert.Empty(revision.Diagnostics);
        Assert.Null(session.Preview);
        Assert.Equal(SessionActivity.None, session.Activity);
    }

    [Fact]
    public async Task A_preview_says_what_converting_would_change_and_changes_nothing()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var original = session.Current!;

        await session.PreviewConversionAsync(IsoVersion.V3);

        Assert.Same(original, session.Current);
        Assert.Equal(IsoVersion.V4, original.Set.TaskData.VersionMajor);
        var preview = Assert.IsType<ConversionReport>(session.Preview);
        Assert.Equal(("4.3", "3.3", false), (preview.From, preview.ToText, preview.Refused));
        Assert.Equal(Examples.ExampleSet.ConversionToV3.Count, preview.Entries.Count);

        // Converting then reports what the preview said, and the preview goes.
        await session.ConvertAsync(preview.To);
        Assert.Null(session.Preview);
        Assert.Equal(
            preview.Entries.Select(e => e.Diagnostic.Message),
            session.Current!.Conversion!.Entries.Select(e => e.Diagnostic.Message));
    }

    [Fact]
    public async Task Cancelling_a_preview_closes_it()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        await session.PreviewConversionAsync(IsoVersion.V3);

        session.CancelPreview();

        Assert.Null(session.Preview);
        Assert.Null(session.ConversionFailure);
        Assert.Equal(IsoVersion.V4, session.Current!.Set.TaskData.VersionMajor);

        // Opening a set closes a preview too.
        await session.PreviewConversionAsync(IsoVersion.V3);
        await session.OpenAsync("example.zip", () => TaskDataOpener.ReopenAsync(session.Current!));
        Assert.Null(session.Preview);
    }

    [Fact]
    public async Task A_refused_conversion_keeps_the_set_and_says_why()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ProblemsZipAsync();
        await session.OpenAsync("problems.zip", () => TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip)));
        var original = session.Current!;

        await session.PreviewConversionAsync(IsoVersion.V3);

        Assert.Same(original, session.Current);
        Assert.Equal(IsoVersion.V4, original.Set.TaskData.VersionMajor);
        var refusal = Assert.IsType<ConversionReport>(session.Preview);
        Assert.True(refusal.Refused);
        Assert.Equal(Examples.ProblemsVariant.ConversionToV3Refusal.Code, Assert.Single(refusal.Entries, e => e.Diagnostic.Severity == Diagnostics.DiagnosticSeverity.Error).Diagnostic.Code);

        // Converting anyway is refused too, and changes nothing.
        await session.ConvertAsync(IsoVersion.V3);
        Assert.Same(original, session.Current);
        Assert.True(session.Preview!.Refused);

        // Opening a set, or the same one again, starts without the refusal.
        await session.OpenAsync("problems.zip", () => TaskDataOpener.ReopenAsync(original));
        Assert.Null(session.Preview);
    }

    [Fact]
    public async Task A_converted_set_keeps_what_was_found_when_read_only_for_elements_still_in_it()
    {
        // An unknown attribute on a product relation, which converting to version 3 removes, and one on a task, which stays.
        var zip = await WithUnknownAttributesAsync(await TestFiles.ZipAsync(), "<PRN ", "<TSK ");
        var session = new TaskDataSession();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var read = session.Current!.LoadDiagnostics;

        await session.ConvertAsync(IsoVersion.V3);

        Assert.Equal(["PRN", "TSK"], read.Select(d => d.Location.ElementPath!.Split('/')[^1][..3]).Order(StringComparer.Ordinal));
        var kept = Assert.Single(session.Current!.LoadDiagnostics);
        Assert.StartsWith("ISO11783_TaskData/TSK[", kept.Location.ElementPath, StringComparison.Ordinal);
        var entry = Assert.Single(session.Current.Diagnostics);
        Assert.Equal(DiagnosticOrigin.Loading, entry.Origin);
    }

    [Fact]
    public async Task A_converted_set_keeps_only_what_validation_cannot_repeat()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ProblemsZipAsync();
        await session.OpenAsync("problems.zip", () => TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip)));
        // The template task is what refuses the conversion; make it a planned one.
        session.Current!.Set.TaskData.Tasks[1].Status = Model.IsoTaskStatus.Planned;

        await session.ConvertAsync(IsoVersion.V3);

        // Of the 11 found when read, the unknown element and attribute remain; validation reports the rest again
        // where it still applies.
        Assert.NotNull(session.Current!.Conversion);
        Assert.Equal(["ISOX1003", "ISOX1004"], session.Current.LoadDiagnostics.Select(d => d.Code).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Going_back_reads_the_original_again(bool asFolder)
    {
        var session = new TaskDataSession();
        if (asFolder)
        {
            var files = await TestFiles.FolderAsync("Export");
            await session.OpenAsync("Export", () => TaskDataOpener.OpenFolderAsync(files));
        }
        else
        {
            var zip = await TestFiles.ZipAsync();
            await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        }

        var name = session.Current!.Name;
        await session.ConvertAsync(IsoVersion.V3);
        var revision = session.Current!;

        var reopened = await session.OpenAsync(name, () => TaskDataOpener.ReopenAsync(revision));

        Assert.True(reopened);
        var original = session.Current!;
        Assert.Equal(name, original.Name);
        Assert.Null(original.Conversion);
        Assert.Equal(IsoVersion.V4, original.Set.TaskData.VersionMajor);
        Assert.NotNull(original.Set.LinkList);
        Assert.Equal(IsoVersion.V3, revision.Set.TaskData.VersionMajor);
    }

    [Fact]
    public async Task Refuses_to_open_while_converting_and_says_why()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var original = session.Current!;

        // The conversion waits for the grid being read, and that until it is released.
        var release = await original.HoldForChangeAsync();
        var grid = original.ReadGridAsync(original.Grids[0].Grid);
        var converting = session.ConvertAsync(IsoVersion.V3);
        var opened = await session.OpenAsync("other.zip", () => throw new InvalidOperationException("must not be called"));
        Assert.False(converting.IsCompleted);
        release();
        await grid;
        await converting;

        Assert.False(opened);
        Assert.Contains("converted", session.Failure?.Error, StringComparison.Ordinal);
        Assert.NotNull(session.Current!.Conversion);
        Assert.NotSame(original, session.Current);
    }

    // The zip with an unknown attribute added to the first element that each start tag opens.
    private static async Task<byte[]> WithUnknownAttributesAsync(byte[] zip, params string[] startTags)
    {
        var output = new MemoryStream();
        await output.WriteAsync(zip, TestContext.Current.CancellationToken);
        using (var archive = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = archive.Entries.Single(e => e.Name == "TASKDATA.XML");
            string xml;
            using (var reader = new StreamReader(await entry.OpenAsync(TestContext.Current.CancellationToken)))
            {
                xml = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
            }

            foreach (var tag in startTags)
            {
                var at = xml.IndexOf(tag, StringComparison.Ordinal);
                Assert.True(at >= 0, tag);
                xml = xml.Insert(at + tag.Length, "PExample=\"1\" ");
            }

            var path = entry.FullName;
            entry.Delete();
            await using var writer = new StreamWriter(await archive.CreateEntry(path).OpenAsync(TestContext.Current.CancellationToken));
            await writer.WriteAsync(xml);
        }

        return output.ToArray();
    }
}
