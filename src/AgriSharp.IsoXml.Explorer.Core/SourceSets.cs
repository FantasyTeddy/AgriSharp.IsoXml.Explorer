using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The sets of a zip file or folder that holds several, e.g. a USB stick with an export per folder: each folder with a
/// TASKDATA.XML is one. The library reads one set of a source and would choose by path, so the user chooses instead.
/// </summary>
public sealed class SourceSets
{
    private const string TaskData = "TASKDATA.XML";

    private readonly Func<ITaskDataSource> _open;

    private SourceSets(string name, Func<ITaskDataSource> open, IReadOnlyList<SourceSet> sets, int otherFiles)
    {
        Name = name;
        _open = open;
        Sets = sets;
        OtherFiles = otherFiles;
    }

    /// <summary>The name of the zip file or folder.</summary>
    public string Name { get; }

    /// <summary>The sets, those closest to the top first, then by path.</summary>
    public IReadOnlyList<SourceSet> Sets { get; }

    /// <summary>How many files are in no set's folder.</summary>
    public int OtherFiles { get; }

    /// <summary>What a set is called once it is open, e.g. <c>usb.zip › 2024-CCI</c>.</summary>
    public string NameOf(SourceSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return $"{Name} › {set.Label}";
    }

    /// <summary>Opens one of the sets.</summary>
    /// <param name="set">One of <see cref="Sets"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<OpenOutcome> OpenAsync(SourceSet set, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        return TaskDataOpener.OpenSetAsync(NameOf(set), () => new SetSource(_open(), set.Paths), this, set, cancellationToken);
    }

    /// <summary>Finds and describes the sets of a source, or gives <see langword="null"/> if it does not hold several.</summary>
    /// <param name="name">The name of the zip file or folder.</param>
    /// <param name="open">Gives the source, each time for a set of its own to read from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal static async Task<SourceSets?> FindAsync(string name, Func<ITaskDataSource> open, CancellationToken cancellationToken)
    {
        IReadOnlyList<TaskDataFile> files;
        try
        {
            files = await open().ListFilesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // E.g. a damaged zip file: loading says what is wrong with it.
            return null;
        }

        var folders = files
            .Where(f => string.Equals(DiagnosticList.FileName(f.Path), TaskData, StringComparison.OrdinalIgnoreCase))
            .Select(f => FolderOf(f.Path))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(f => f.Count(c => c == '/')).ThenBy(f => f, StringComparer.Ordinal)
            .ToList();
        if (folders.Count < 2)
        {
            return null;
        }

        // A file belongs to the closest set above it: a set's folder may lie within another's.
        var known = folders.ToHashSet(StringComparer.Ordinal);
        var paths = files.ToLookup(f => Owner(f.Path, known), f => f.Path);
        var shared = SharedParts(folders);
        var sets = new List<SourceSet>();
        foreach (var folder in folders)
        {
            // Reading never waits on a single-threaded host such as the browser: let the page update between the sets.
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            var own = paths[folder].ToHashSet(StringComparer.Ordinal);
            var (description, error) = await DescribeAsync(new SetSource(open(), own), cancellationToken).ConfigureAwait(false);
            sets.Add(new SourceSet(folder, Label(folder, shared), own, description, error));
        }

        return new SourceSets(name, open, sets, paths[null].Count());
    }

    // Who wrote the set, its tasks and their days, as its details say them; or why it cannot be read.
    private static async Task<(string? Description, string? Error)> DescribeAsync(ITaskDataSource source, CancellationToken cancellationToken)
    {
        try
        {
            var loaded = await TaskDataSet.LoadAsync(source, cancellationToken: cancellationToken).ConfigureAwait(false);
            var set = loaded.TaskDataSet;
            var summary = TaskOverview.Summary(set, TaskDataSummary.Create(set), loaded.Diagnostics);
            return (string.Join(" · ", new[] { summary.Writer.Text, summary.Work.Text, summary.Work.Note }.OfType<string>()), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (null, ErrorText.For(ex));
        }
    }

    private static string FolderOf(string path) => path[..(path.LastIndexOf('/') + 1)];

    private static string? Owner(string path, HashSet<string> folders)
    {
        for (var folder = FolderOf(path); ; folder = FolderOf(folder[..^1]))
        {
            if (folders.Contains(folder))
            {
                return folder;
            }

            if (folder.Length == 0)
            {
                return null;
            }
        }
    }

    // How many folders all paths start with, e.g. 1 for USB/2023/ and USB/2024/: they tell no set from another.
    private static int SharedParts(List<string> folders)
    {
        var parts = folders.Select(f => f.Split('/')[..^1]).ToList();
        var shared = 0;
        while (parts.All(p => p.Length > shared && p[shared] == parts[0][shared]))
        {
            shared++;
        }

        return shared;
    }

    private static string Label(string folder, int shared) =>
        string.Join('/', folder.Split('/')[shared..^1]) is { Length: > 0 } label ? label : "top folder";

    // One set's files of a source, by the paths they have there.
    private sealed class SetSource(ITaskDataSource source, IReadOnlySet<string> paths) : ITaskDataSource
    {
        public async ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default) =>
            [.. (await source.ListFilesAsync(cancellationToken).ConfigureAwait(false)).Where(f => paths.Contains(f.Path))];

        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
            source.OpenReadAsync(path, cancellationToken);
    }
}

/// <summary>A set of a zip file or folder that holds several.</summary>
/// <param name="Folder">Its folder there, with a trailing <c>/</c>, or empty at the top.</param>
/// <param name="Label">The folder without what all sets' folders share, e.g. <c>2024-CCI</c>, or "top folder".</param>
/// <param name="Paths">The paths of its files, those in subfolders that are no set of their own included.</param>
/// <param name="Description">Who wrote it, its tasks and their days, or <see langword="null"/> if it cannot be read.</param>
/// <param name="Error">Why it cannot be read, as a sentence for the user.</param>
public sealed record SourceSet(string Folder, string Label, IReadOnlySet<string> Paths, string? Description, string? Error);
