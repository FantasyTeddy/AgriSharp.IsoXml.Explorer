using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>The files of an opened zip file or folder, as they are stored there.</summary>
/// <param name="Files">Every file, with its path in the zip file or folder and its length.</param>
/// <param name="TaskDataPath">The path of the TASKDATA.XML the set was read from.</param>
/// <param name="InSetWhenRead">The paths of the files that were part of the set when it was read.</param>
/// <param name="AttachedWhenRead">The names of the attached files the set stated when it was read, in any case.</param>
public sealed record SourceListing(
    IReadOnlyList<TaskDataFile> Files, string TaskDataPath, IReadOnlySet<string> InSetWhenRead, IReadOnlySet<string> AttachedWhenRead)
{
    // Of paths that differ only in case, the first in the order listed; looked up for every file, of which there may be thousands.
    private readonly HashSet<string> _firstPaths = new(Files.Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase), StringComparer.Ordinal);

    /// <summary>The folder of TASKDATA.XML, with a trailing <c>/</c>, or empty if it is at the top.</summary>
    public string Folder => TaskDataPath[..(TaskDataPath.LastIndexOf('/') + 1)];

    /// <summary>The name of a file in the folder of TASKDATA.XML, or <see langword="null"/> for a file elsewhere.</summary>
    public string? NameInFolder(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.StartsWith(Folder, StringComparison.Ordinal) && path.IndexOf('/', Folder.Length) < 0 ? path[Folder.Length..] : null;
    }

    /// <summary>Lists a source as the library loaded it, e.g. a zip archive through a <see cref="ZipTaskDataSource"/>.</summary>
    internal static async Task<SourceListing> CreateAsync(ITaskDataSource source, LoadResult loaded, CancellationToken cancellationToken)
    {
        var files = await source.ListFilesAsync(cancellationToken).ConfigureAwait(false);

        // With several TASKDATA.XML, loading names the one it used; otherwise there is one.
        var taskData = loaded.Diagnostics.FirstOrDefault(d => d.Descriptor == IsoXmlDiagnostics.MultipleTaskDataFiles)?.Location.FilePath
            ?? files.First(f => string.Equals(f.Path[(f.Path.LastIndexOf('/') + 1)..], "TASKDATA.XML", StringComparison.OrdinalIgnoreCase)).Path;
        var listing = new SourceListing(files, taskData, new HashSet<string>(StringComparer.Ordinal), AttachedTo(loaded.TaskDataSet));

        // A link list or external file that cannot be read stays part of the set, kept as stored.
        var unreadable = KeptUnread(loaded.Diagnostics);
        var external = ExternalFilesOf(loaded.TaskDataSet);
        return listing with
        {
            InSetWhenRead = new HashSet<string>(
                files.Where(f => listing.InSet(f.Path, loaded.TaskDataSet, external) || unreadable.Contains(f.Path)).Select(f => f.Path),
                StringComparer.Ordinal),
        };
    }

    /// <summary>
    /// The paths of the link list and external files that loading could not read. The set keeps them as they are
    /// stored, so a zip download writes them unchanged.
    /// </summary>
    internal static HashSet<string> KeptUnread(IEnumerable<Diagnostic> loadDiagnostics)
    {
        ArgumentNullException.ThrowIfNull(loadDiagnostics);
        return new HashSet<string>(
            loadDiagnostics
                .Where(d => d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable || d.Descriptor == IsoXmlDiagnostics.LinkListUnreadable)
                .Select(d => d.Location.FilePath)
                .OfType<string>(),
            StringComparer.Ordinal);
    }

    /// <summary>The names of the attached files a set states, in any case.</summary>
    internal static HashSet<string> AttachedTo(TaskDataSet set) =>
        new(set.TaskData.AttachedFiles.Select(f => f.FileNameWithExtension), StringComparer.OrdinalIgnoreCase);

    /// <summary>A single TASKDATA.XML file of the given length.</summary>
    internal static SourceListing SingleXml(long length) =>
        new([new TaskDataFile("TASKDATA.XML", length)], "TASKDATA.XML", new HashSet<string>(["TASKDATA.XML"], StringComparer.Ordinal), new HashSet<string>());

    /// <summary>
    /// The set's external files by file name, in any case. The set works its list out each time it is asked, which takes
    /// long in a large set: ask once for all files.
    /// </summary>
    internal static Dictionary<string, TaskDataSetExternalFile> ExternalFilesOf(TaskDataSet set)
    {
        var files = new Dictionary<string, TaskDataSetExternalFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in set.ExternalFiles)
        {
            files.TryAdd(file.Name + ".XML", file);
        }

        return files;
    }

    /// <summary>Whether a file of the source is part of the set as it is now, and so written by a save.</summary>
    /// <param name="path">The file's path in the source.</param>
    /// <param name="set">The set.</param>
    /// <param name="external">The set's external files, from <see cref="ExternalFilesOf"/>.</param>
    internal bool InSet(string path, TaskDataSet set, IReadOnlyDictionary<string, TaskDataSetExternalFile> external)
    {
        if (path == TaskDataPath)
        {
            return true;
        }

        if (NameInFolder(path) is not { } name)
        {
            return false;
        }

        if (string.Equals(name, "LINKLIST.XML", StringComparison.OrdinalIgnoreCase))
        {
            return set.LinkList is not null;
        }

        // Of two names that differ only in case, the set holds the first (in the order listed).
        return _firstPaths.Contains(path)
            && (external.ContainsKey(name) || set.Files.Find(name) is not null);
    }
}
