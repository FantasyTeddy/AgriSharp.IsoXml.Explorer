using System.IO.Compression;
using System.Xml.Linq;

namespace AgriSharp.IsoXml.Explorer.ExampleData;

/// <summary>
/// The example set with deliberate problems, as they occur in real files, and with content the standard does not
/// define, as proprietary extensions add it. Each change is meant to produce one diagnostic of the library's catalog,
/// on the element listed next to it.
/// </summary>
internal static class ProblemsVariant
{
    /// <summary>
    /// The diagnostics loading the variant reports, one per change: code and element path, below the root of TASKDATA.XML
    /// or from the root of an external file (XFC).
    /// </summary>
    public static IReadOnlyList<(string Code, string Element)> Expected { get; } =
    [
        ("ISOX2001", "TSK[1]"), // the mowing task refers to a partfield that does not exist
        ("ISOX1005", "CTR[1]"), // the second customer has no last name, which is required
        ("ISOX1011", "FRM[1]"), // the second farm's designator is longer than 32 characters
        ("ISOX1002", "TSK[2]"), // the template task has a status the standard does not define
        ("ISOX2002", "WKR[1]"), // the second worker has the same ID as the first
        ("ISOX2006", "TSK[0]"), // the fertilizing task refers to farm "FRM01", which matches FRM1 only as a number
        ("ISOX1003", "TSK[0]"), // the fertilizing task has an attribute the standard does not define
        ("ISOX1004", "CTR[0]"), // the first customer has a child element the standard does not define
        ("ISOX1005", "TSK[0]/TZN[0]/PDV[0]"), // the fertilizing task's rate has no value, which is required
        ("ISOX1011", "XFC/PFD[2]"), // the meadow's designator, in the external file, is longer than 32 characters
        ("ISOX1001", "XFC/PFD[1]"), // the south field's area, in the external file, is written with its unit
    ];

    private const string TaskDataFile = "TASKDATA.XML";
    private const string PartfieldFile = "PFD00001.XML";

    public static async Task WriteAsync(TaskDataSet set, string path)
    {
        // Start from the set as the library saves it, so that files besides TASKDATA.XML are included.
        using var saved = new MemoryStream();
        (await set.SaveZipAsync(saved)).ThrowIfErrors();
        saved.Position = 0;
        using var source = new ZipArchive(saved, ZipArchiveMode.Read);

        await using var file = File.Create(path);
        await using var target = new ZipArchive(file, ZipArchiveMode.Create);
        foreach (var entry in source.Entries)
        {
            // In a TASKDATA folder, as many terminals export it; the library writes the clean example without one.
            var copy = target.CreateEntry("TASKDATA/" + entry.FullName);
            await using var input = await entry.OpenAsync();
            await using var output = await copy.OpenAsync();
            if (entry.FullName is TaskDataFile or PartfieldFile)
            {
                var document = await XDocument.LoadAsync(input, default, CancellationToken.None);
                if (entry.FullName == TaskDataFile)
                {
                    Change(document.Root!);
                }
                else
                {
                    ChangePartfields(document.Root!);
                }

                await document.SaveAsync(output, default, CancellationToken.None);
            }
            else
            {
                await input.CopyToAsync(output);
            }
        }
    }

    private static void Change(XElement root)
    {
        Find(root, "TSK", "TSK2").SetAttributeValue("E", "PFD9");
        Find(root, "CTR", "CTR2").SetAttributeValue("B", null);
        Find(root, "FRM", "FRM2").SetAttributeValue("B", "River Farm with a designator that is far too long");
        Find(root, "TSK", "TSK3").SetAttributeValue("G", "9");
        Find(root, "WKR", "WKR2").SetAttributeValue("A", "WKR1");
        var fertilizing = Find(root, "TSK", "TSK1");
        fertilizing.SetAttributeValue("D", "FRM01");
        fertilizing.SetAttributeValue("PExample", "content the standard does not define");
        Find(root, "CTR", "CTR1").Add(new XElement("PEX", new XAttribute("A", "1")));
        fertilizing.Element("TZN")!.Element("PDV")!.SetAttributeValue("B", null);
    }

    private static void ChangePartfields(XElement root)
    {
        Find(root, "PFD", "PFD3").SetAttributeValue("C", "Meadow with a designator that is far too long");
        Find(root, "PFD", "PFD2").SetAttributeValue("D", "8.25 ha");
    }

    private static XElement Find(XElement root, string code, string id) =>
        root.Elements(code).Single(e => (string?)e.Attribute("A") == id);
}
