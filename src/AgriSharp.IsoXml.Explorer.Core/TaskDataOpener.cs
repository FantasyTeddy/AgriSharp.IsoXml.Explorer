using AgriSharp.IsoXml.Explorer.Examples;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Opens task data the user chose: a zip archive or XML file, or a folder.</summary>
public static class TaskDataOpener
{
    /// <summary>Opens a zip archive or a TASKDATA.XML file.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="size">The file size in bytes, as the browser reports it.</param>
    /// <param name="content">The file's content. It is read to its end and not kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<OpenOutcome> OpenFileAsync(string name, long size, Stream content, CancellationToken cancellationToken = default)
    {
        if (size > Array.MaxLength)
        {
            return OpenOutcome.Failure(name, TooLarge);
        }

        return await OpenAsync(name, async () =>
        {
            // Read into memory at the known size first. The library then reads a zip archive in place, instead of
            // copying the browser's stream with a growing buffer, which needs up to three times the file size. The
            // set reads the archive from this stream on demand, so it is never disposed.
            var memory = new MemoryStream((int)size);
            await content.CopyToAsync(memory, cancellationToken).ConfigureAwait(false);
            memory.Position = 0;
            var bytes = memory.GetBuffer();
            var length = (int)memory.Length;

            // A zip archive is loaded through a source that can also list its files; anything else is read as
            // TASKDATA.XML, as the library does with a stream (it tells them apart by the same first bytes).
            if (IsZip(bytes.AsSpan(0, length)))
            {
                // Each set, and the original read again, uses the same bytes through a stream of its own, as a set
                // keeps reading from its stream.
                return await OpenSourceAsync(
                    name, () => new ZipTaskDataSource(new MemoryStream(bytes, 0, length, writable: false)), cancellationToken).ConfigureAwait(false);
            }

            var loaded = await TaskDataSet.LoadAsync(memory, cancellationToken: cancellationToken).ConfigureAwait(false);
            return OpenOutcome.Success(new OpenedTaskData(name, loaded, SourceListing.SingleXml(length), token =>
                TaskDataSet.LoadAsync(new MemoryStream(bytes, 0, length, writable: false), cancellationToken: token)));
        }).ConfigureAwait(false);
    }

    /// <summary>Opens one of the example sets, built here, as if its zip file had been chosen.</summary>
    /// <param name="withProblems">Whether to open the example with problems rather than the plain one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<OpenOutcome> OpenExampleAsync(bool withProblems, CancellationToken cancellationToken = default)
    {
        var name = ExampleFiles.Name(withProblems);
        byte[] zip;
        try
        {
            // Building and opening never wait on a single-threaded host such as the browser: let the page show that
            // the example is being read first.
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            zip = withProblems
                ? await ExampleFiles.ProblemsAsync(cancellationToken).ConfigureAwait(false)
                : await ExampleFiles.ExampleAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Not expected: the examples are built with the library and checked by the tests.
            return OpenOutcome.Failure(name, ErrorText.For(ex));
        }

        // The same path as a chosen file, copy included, so that the examples show what opening a file does.
        return await OpenFileAsync(name, zip.Length, new MemoryStream(zip, writable: false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens a folder from the files the user chose with it.</summary>
    /// <param name="files">The folder's files, including those of its subfolders.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<OpenOutcome> OpenFolderAsync(IReadOnlyList<FolderFile> files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        var name = FolderName(files);
        if (files.Count == 0)
        {
            return OpenOutcome.Failure(name, "The folder is empty.");
        }

        if (files.Sum(f => f.Size) > Array.MaxLength)
        {
            return OpenOutcome.Failure(name, TooLarge);
        }

        return await OpenAsync(name, async () =>
        {
            // The library finds TASKDATA.XML below the chosen folder, as it does in a zip archive, and reports
            // subfolders that are not part of the set.
            var store = new MemoryTaskDataStore();
            foreach (var file in files)
            {
                var content = new byte[file.Size];
                int read;
                var stream = file.OpenRead();
                await using (stream.ConfigureAwait(false))
                {
                    read = await stream.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                }

                if (read < content.Length)
                {
                    return OpenOutcome.Failure(name, $"'{file.RelativePath}' became shorter while it was read. Choose the folder again.");
                }

                store.SetFile(file.RelativePath, content);
            }

            // A conversion changes only the set, never the store it was read from.
            return await OpenSourceAsync(name, () => store, cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>Opens one set out of several.</summary>
    /// <param name="name">The set's name.</param>
    /// <param name="open">Gives a source with only the set's files, each time for a set of its own to read from.</param>
    /// <param name="sets">All sets of the file or folder.</param>
    /// <param name="chosen">The set.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal static Task<OpenOutcome> OpenSetAsync(
        string name, Func<ITaskDataSource> open, SourceSets sets, SourceSet chosen, CancellationToken cancellationToken) =>
        OpenAsync(name, async () =>
        {
            // Reading never waits on a single-threaded host such as the browser: let the page show it first.
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            return await LoadAsync(name, open, sets, chosen, cancellationToken).ConfigureAwait(false);
        });

    // Opens the set of a zip archive or folder, or gives the sets to choose from if it holds several.
    private static async Task<OpenOutcome> OpenSourceAsync(string name, Func<ITaskDataSource> open, CancellationToken cancellationToken) =>
        await SourceSets.FindAsync(name, open, cancellationToken).ConfigureAwait(false) is { } sets
            ? OpenOutcome.Several(sets)
            : await LoadAsync(name, open, null, null, cancellationToken).ConfigureAwait(false);

    private static async Task<OpenOutcome> LoadAsync(
        string name, Func<ITaskDataSource> open, SourceSets? sets, SourceSet? chosen, CancellationToken cancellationToken)
    {
        var source = open();
        var loaded = await TaskDataSet.LoadAsync(source, cancellationToken: cancellationToken).ConfigureAwait(false);
        var listing = await SourceListing.CreateAsync(source, loaded, cancellationToken).ConfigureAwait(false);
        return OpenOutcome.Success(new OpenedTaskData(
            name, loaded, listing, token => TaskDataSet.LoadAsync(open(), cancellationToken: token), sets, chosen));
    }

    /// <summary>Reads an opened set again from its file or folder, as it was before any conversion.</summary>
    /// <param name="opened">The set, or a revision of it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task<OpenOutcome> ReopenAsync(OpenedTaskData opened, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(opened);
        return OpenAsync(opened.Name, async () =>
        {
            // Reading never waits on a single-threaded host such as the browser: let the page show it first.
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            var loaded = await opened.Reload(cancellationToken).ConfigureAwait(false);
            return OpenOutcome.Success(new OpenedTaskData(opened.Name, loaded, opened.Source, opened.Reload, opened.Sets, opened.Chosen));
        });
    }

    // The first bytes of a zip archive: a local file header, or the end record of an empty archive.
    private static bool IsZip(ReadOnlySpan<byte> content) =>
        content.Length >= 4 && content[0] == (byte)'P' && content[1] == (byte)'K'
        && ((content[2] == 3 && content[3] == 4) || (content[2] == 5 && content[3] == 6));

    private const string TooLarge = "It is larger than 2 GB, more than a browser tab can hold.";

    /// <summary>The name of the chosen folder, or "The folder" if the paths do not include it.</summary>
    public static string FolderName(IReadOnlyList<FolderFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var first = files.Count > 0 ? files[0].RelativePath : "";
        var slash = first.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 ? first[..slash] : "The folder";
    }

    private static async Task<OpenOutcome> OpenAsync(string name, Func<Task<OpenOutcome>> open)
    {
        try
        {
            return await open().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return OpenOutcome.Failure(name, ErrorText.For(ex));
        }
    }
}
