using System.Globalization;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What a task data set holds, at a glance.</summary>
/// <param name="Version">The ISOXML version, e.g. <c>4.3</c>.</param>
/// <param name="Elements">How many elements of each kind the root holds, for the kinds that occur.</param>
/// <param name="Files">
/// Every file of the opened zip file or folder, by its path there (TASKDATA.XML first, then in the order stored), each
/// with whether a zip download writes it; then the
/// files of the set that it does not hold (an external file that could not be found). Without a listing, the files of
/// the set as the library lists them: TASKDATA.XML; the external files that hold elements or unknown content, or could
/// not be read (an empty external file is not listed); LINKLIST.XML if it was read; and the other files, such as
/// TimeLogs.
/// </param>
public sealed partial record TaskDataSummary(
    string Version,
    IReadOnlyList<ElementCount> Elements,
    IReadOnlyList<SetFileInfo> Files)
{
    /// <summary>
    /// How many files a download of only TASKDATA.XML leaves out: those a zip holds besides the XML files whose elements
    /// it takes in, i.e. the link list, the other files, and an external file that could not be read (a zip keeps it
    /// unchanged; a single XML file leaves it out with its reference).
    /// </summary>
    public int LeftOutOfXml => Files.Count(f => f.InZip
        && (f.Kind is SetFileKind.LinkList or SetFileKind.Other || (f.Kind == SetFileKind.External && f.UnavailableReason is not null)));

    /// <summary>
    /// Whether the set states a version before 3, which the library reads only as far as it matches the later ones, except
    /// for TimeLogs whose header does not describe their records.
    /// </summary>
    public bool IsEarlyVersion { get; private init; }

    /// <summary>Summarizes a set.</summary>
    /// <param name="set">The set.</param>
    /// <param name="source">The files of the zip file or folder it was opened from, if known.</param>
    /// <param name="converted">Whether the set was converted since it was read.</param>
    /// <param name="loadDiagnostics">What loading reported, to tell which files could not be read.</param>
    public static TaskDataSummary Create(TaskDataSet set, SourceListing? source = null, bool converted = false, IEnumerable<Diagnostic>? loadDiagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        var root = set.TaskData;
        return new TaskDataSummary(
            Version: string.Create(CultureInfo.InvariantCulture, $"{(int)root.VersionMajor}.{root.VersionMinor}"),
            Elements: [.. CountElements(root).Where(e => e.Count > 0)],
            Files: source is null ? ListFiles(set) : ListFiles(set, source, converted, loadDiagnostics ?? []))
        {
            IsEarlyVersion = (int)root.VersionMajor is 1 or 2,
        };
    }

    // The main kinds first, in the order people look for them; then the others by code.
    private static ElementCount[] CountElements(IsoTaskData root) =>
        [
            new("TSK", "Tasks", root.Tasks.Count),
            new("PFD", "Partfields", root.Partfields.Count),
            new("FRM", "Farms", root.Farms.Count),
            new("CTR", "Customers", root.Customers.Count),
            new("DVC", "Devices", root.Devices.Count),
            new("PDT", "Products", root.Products.Count),
            new("WKR", "Workers", root.Workers.Count),
            new("AFE", "Attached files", root.AttachedFiles.Count),
            new("BSN", "Base stations", root.BaseStations.Count),
            new("CCG", "Coded comment groups", root.CodedCommentGroups.Count),
            new("CCT", "Coded comments", root.CodedComments.Count),
            new("CLD", "Colour legends", root.ColourLegends.Count),
            new("CPC", "Cultural practices", root.CulturalPractices.Count),
            new("CTP", "Crop types", root.CropTypes.Count),
            new("OTQ", "Operation techniques", root.OperationTechniques.Count),
            new("PGP", "Product groups", root.ProductGroups.Count),
            new("TCC", "Task controller capabilities", root.TaskControllerCapabilities.Count),
            new("VPN", "Value presentations", root.ValuePresentations.Count),
        ];

    private static List<SetFileInfo> ListFiles(TaskDataSet set)
    {
        var files = new List<SetFileInfo> { new("TASKDATA.XML", SetFileKind.TaskData, null, null, "TASKDATA.XML", "Main file") };
        files.AddRange(set.ExternalFiles.Select(f => new SetFileInfo(f.Name + ".XML", SetFileKind.External, null, f.UnavailableReason, f.Name + ".XML", Holds(set, f.Name + ".XML", attached: false))));
        if (set.LinkList is not null)
        {
            files.Add(new SetFileInfo("LINKLIST.XML", SetFileKind.LinkList, null, null, "LINKLIST.XML", "Link list"));
        }

        var attached = SourceListing.AttachedTo(set);
        files.AddRange(set.Files.Select(f => new SetFileInfo(f.Name, SetFileKind.Other, f.Length, f.UnavailableReason, f.Name, Holds(set, f.Name, attached.Contains(f.Name)))));
        return files;
    }

    // Every file of the source as the storage guide lists them, with what a zip download makes of it.
    private static List<SetFileInfo> ListFiles(TaskDataSet set, SourceListing source, bool converted, IEnumerable<Diagnostic> loadDiagnostics)
    {
        var diagnostics = loadDiagnostics.ToList();
        var keptUnread = SourceListing.KeptUnread(diagnostics);
        var external = SourceListing.ExternalFilesOf(set);
        var files = new List<SetFileInfo>();

        // TASKDATA.XML first, then the others in the order stored.
        foreach (var file in source.Files.OrderBy(f => f.Path == source.TaskDataPath ? 0 : 1))
        {
            var name = source.NameInFolder(file.Path);
            var kind = file.Path == source.TaskDataPath ? SetFileKind.TaskData : KindOf(external, name ?? "");
            var reason = kind switch
            {
                SetFileKind.External => external[name!].UnavailableReason,
                SetFileKind.Other => set.Files.Find(name ?? "")?.UnavailableReason,
                _ => null,
            } ?? diagnostics.FirstOrDefault(d => d.Location.FilePath == file.Path
                && (d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable || d.Descriptor == IsoXmlDiagnostics.LinkListUnreadable))?.Message;

            // The set keeps a link list or external file it cannot read as it is stored; another file that cannot be
            // read is left out of a save elsewhere.
            var inSet = source.InSet(file.Path, set, external);
            var (written, download) =
                keptUnread.Contains(file.Path) ? (true, "Yes, unchanged (not read)")
                : !inSet ? (false,
                    converted && source.InSetWhenRead.Contains(file.Path) ? "No: removed by the conversion" : "No: not part of the set")
                : reason is not null ? (false, "No: not read")
                : (true, "Yes");
            files.Add(new SetFileInfo(file.Path, kind, file.Length, reason, inSet ? name : null,
                kind == SetFileKind.TaskData ? "Main file" : Holds(set, DiagnosticList.FileName(file.Path), name is not null && source.AttachedWhenRead.Contains(name)),
                written, download));
        }

        // An external file the set refers to but the source does not hold: there is nothing to write.
        files.AddRange(set.ExternalFiles
            .Where(f => !source.Files.Any(s => Same(source.NameInFolder(s.Path), f.Name + ".XML")))
            .Select(f => new SetFileInfo(f.Name + ".XML", SetFileKind.External, null, f.UnavailableReason, f.Name + ".XML", Holds(set, f.Name + ".XML", attached: false), false, "No: missing")));
        return files;
    }

    private static SetFileKind KindOf(Dictionary<string, TaskDataSetExternalFile> external, string name) =>
        Same(name, "LINKLIST.XML") ? SetFileKind.LinkList
        : external.ContainsKey(name) ? SetFileKind.External
        : SetFileKind.Other;

    // What a file is, by the name the standard gives it, also where the set does not use the file: an external file's
    // starts with the code of the elements it holds, e.g. PFD00001.XML. An attached file has a name of its own.
    private static string Holds(TaskDataSet set, string name, bool attached)
    {
        if (Same(name, "LINKLIST.XML"))
        {
            return "Link list";
        }

        if (StandardName().Match(name) is { Success: true } parts)
        {
            var code = parts.Groups["code"].Value.ToUpperInvariant();
            var what = (code, parts.Groups["type"].Value.ToUpperInvariant()) switch
            {
                ("TLG", "XML") => "TimeLog header",
                ("TLG", "BIN") => "TimeLog records",
                ("GRD", "BIN") => "Grid",
                ("PNT", "BIN") => "Points",
                // Not the attached files themselves.
                ("AFE", "XML") => "List of attached files",
                (_, "XML") => CountElements(set.TaskData).FirstOrDefault(e => e.Code == code)?.Name,
                _ => null,
            };
            if (what is not null)
            {
                return what;
            }
        }

        return attached ? "Attached file" : "Other file";
    }

    [GeneratedRegex(@"^(?<code>[A-Z]{3})[0-9]{5}\.(?<type>XML|BIN)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StandardName();

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>How many elements of one kind the root of a set holds.</summary>
/// <param name="Code">The element's code in the XML, e.g. <c>TSK</c>.</param>
/// <param name="Name">The kind, in the plural.</param>
/// <param name="Count">How many there are.</param>
public sealed record ElementCount(string Code, string Name, int Count);

/// <summary>A file of a set, or of the zip file or folder it was opened from.</summary>
/// <param name="Name">The file name, or for a file of a zip file or folder its path there.</param>
/// <param name="Kind">What the file holds.</param>
/// <param name="Size">The size in bytes, if known.</param>
/// <param name="UnavailableReason">Why the file could not be read, or <see langword="null"/> if it could.</param>
/// <param name="NameInSet">
/// The name the set knows the file by, e.g. <c>TLG00001.BIN</c> for <c>Export/TASKDATA/TLG00001.BIN</c> in a zip file;
/// <see langword="null"/> for a file that is not part of the set.
/// </param>
/// <param name="Holds">What the file is, for the user, e.g. "TimeLog records".</param>
/// <param name="InZip">Whether a zip download writes the file.</param>
/// <param name="ZipDownload">What a zip download makes of the file, for the user, e.g. "No: removed by the conversion".</param>
public sealed record SetFileInfo(
    string Name, SetFileKind Kind, long? Size, string? UnavailableReason, string? NameInSet, string Holds, bool InZip = true, string ZipDownload = "Yes");

/// <summary>What a file of a set holds.</summary>
public enum SetFileKind
{
    /// <summary>The main file, TASKDATA.XML.</summary>
    TaskData,

    /// <summary>An external file with elements that TASKDATA.XML refers to.</summary>
    External,

    /// <summary>The link list, LINKLIST.XML.</summary>
    LinkList,

    /// <summary>Any other file, such as a TimeLog or a grid.</summary>
    Other,
}
