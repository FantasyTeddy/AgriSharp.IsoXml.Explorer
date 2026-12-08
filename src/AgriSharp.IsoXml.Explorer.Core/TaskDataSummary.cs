using System.Globalization;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What a task data set holds, at a glance.</summary>
/// <param name="Version">The ISOXML version, e.g. <c>4.3</c>.</param>
/// <param name="Origin">Which kind of system created the data.</param>
/// <param name="ManagementSoftware">The farm management software's manufacturer and version, as the file states them.</param>
/// <param name="TaskController">The task controller's manufacturer and version, if the file states them.</param>
/// <param name="Language">The language of the texts, if the file states it.</param>
/// <param name="Elements">How many elements of each kind the root holds, for the kinds that occur.</param>
/// <param name="Files">The files of the set as the library lists them: TASKDATA.XML; the external files that hold
/// elements or unknown content, or could not be read (an empty external file is not listed); LINKLIST.XML if it was
/// read; and the other files, such as TimeLogs. External files are named as TASKDATA.XML refers to them.</param>
public sealed record TaskDataSummary(
    string Version,
    string Origin,
    string ManagementSoftware,
    string? TaskController,
    string? Language,
    IReadOnlyList<ElementCount> Elements,
    IReadOnlyList<SetFileInfo> Files)
{
    /// <summary>Summarizes a set.</summary>
    public static TaskDataSummary Create(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var root = set.TaskData;
        return new TaskDataSummary(
            Version: string.Create(CultureInfo.InvariantCulture, $"{(int)root.VersionMajor}.{root.VersionMinor}"),
            Origin: root.DataTransferOrigin switch
            {
                IsoDataTransferOrigin.Fmis => "Farm management software",
                IsoDataTransferOrigin.Mics => "Task controller",
                var other => string.Create(CultureInfo.InvariantCulture, $"Not defined by the standard ({(int)other})"),
            },
            ManagementSoftware: Join(root.ManagementSoftwareManufacturer, root.ManagementSoftwareVersion) ?? "",
            TaskController: Join(root.TaskControllerManufacturer, root.TaskControllerVersion),
            Language: root.Language,
            Elements: CountElements(root),
            Files: ListFiles(set));
    }

    private static string? Join(string? manufacturer, string? version) =>
        string.Join(" ", new[] { manufacturer, version }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } text ? text : null;

    // The main kinds first, in the order people look for them; then the others by code.
    private static List<ElementCount> CountElements(IsoTaskData root) =>
        new ElementCount[]
        {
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
        }.Where(c => c.Count > 0).ToList();

    private static List<SetFileInfo> ListFiles(TaskDataSet set)
    {
        var files = new List<SetFileInfo> { new("TASKDATA.XML", SetFileKind.TaskData, null, null) };
        files.AddRange(set.ExternalFiles.Select(f => new SetFileInfo(f.Name + ".XML", SetFileKind.External, null, f.UnavailableReason)));
        if (set.LinkList is not null)
        {
            files.Add(new SetFileInfo("LINKLIST.XML", SetFileKind.LinkList, null, null));
        }

        files.AddRange(set.Files.Select(f => new SetFileInfo(f.Name, SetFileKind.Other, f.Length, f.UnavailableReason)));
        return files;
    }
}

/// <summary>How many elements of one kind the root of a set holds.</summary>
/// <param name="Code">The element's code in the XML, e.g. <c>TSK</c>.</param>
/// <param name="Name">The kind, in the plural.</param>
/// <param name="Count">How many there are.</param>
public sealed record ElementCount(string Code, string Name, int Count);

/// <summary>A file of a set.</summary>
/// <param name="Name">The file name.</param>
/// <param name="Kind">What the file holds.</param>
/// <param name="Size">The size in bytes, if known.</param>
/// <param name="UnavailableReason">Why the file could not be read, or <see langword="null"/> if it could.</param>
public sealed record SetFileInfo(string Name, SetFileKind Kind, long? Size, string? UnavailableReason);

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
