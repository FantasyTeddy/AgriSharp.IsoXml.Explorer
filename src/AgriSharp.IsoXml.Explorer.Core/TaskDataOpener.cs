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
            var loaded = await TaskDataSet.LoadAsync(memory, cancellationToken: cancellationToken).ConfigureAwait(false);
            return OpenOutcome.Success(new OpenedTaskData(name, loaded));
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

            var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: cancellationToken).ConfigureAwait(false);
            return OpenOutcome.Success(new OpenedTaskData(name, loaded));
        }).ConfigureAwait(false);
    }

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
