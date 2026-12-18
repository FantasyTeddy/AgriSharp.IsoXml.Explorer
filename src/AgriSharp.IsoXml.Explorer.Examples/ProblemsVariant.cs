using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace AgriSharp.IsoXml.Explorer.Examples;

/// <summary>
/// The example set with deliberate problems, as they occur in real files, and with content the standard does not
/// define, as proprietary extensions add it. Each change is meant to produce one diagnostic of the library's catalog,
/// on the element listed next to it.
/// </summary>
public static class ProblemsVariant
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
        ("ISOX1002", "TSK[2]"), // the spraying task has a status the standard does not define
        ("ISOX2002", "WKR[1]"), // the second worker has the same ID as the first
        ("ISOX2006", "TSK[0]"), // the fertilizing task refers to farm "FRM01", which matches FRM1 only as a number
        ("ISOX1003", "TSK[0]"), // the fertilizing task has an attribute the standard does not define
        ("ISOX1004", "CTR[0]"), // the first customer has a child element the standard does not define
        ("ISOX1005", "TSK[0]/TZN[0]/PDV[0]"), // the fertilizing task's rate has no value, which is required
        ("ISOX1011", "XFC/PFD[2]"), // the meadow's designator, in the external file, is longer than 32 characters
        ("ISOX1001", "XFC/PFD[1]"), // the south field's area, in the external file, is written with its unit
    ];

    /// <summary>
    /// The diagnostics validating the variant reports besides those of loading, as code and element path: problems that
    /// only checking the whole set finds.
    /// </summary>
    public static IReadOnlyList<(string Code, string Element)> ExpectedFromValidation { get; } =
    [
        ("ISOX3004", "XFC/PFD[0]"), // the north field's stated area is a fifth larger than its boundary
    ];

    /// <summary>Why converting the variant to version 3 is refused: the mowing task is a template.</summary>
    public static (string Code, string Element) ConversionToV3Refusal { get; } = ("ISOX7003", "TSK[1]");

    private const string TaskDataFile = "TASKDATA.XML";
    private const string PartfieldFile = "PFD00001.XML";

    /// <summary>Writes the variant of a set as a zip archive into a stream, which stays open.</summary>
    /// <param name="set">The example set (see <see cref="ExampleSet.CreateAsync"/>).</param>
    /// <param name="output">The stream to write to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task WriteAsync(TaskDataSet set, Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(output);
        // Start from the set as the library saves it, so that files besides TASKDATA.XML are included.
        using var saved = new MemoryStream();
        (await set.SaveZipAsync(saved, cancellationToken: cancellationToken).ConfigureAwait(false)).ThrowIfErrors();
        saved.Position = 0;
        using var source = new ZipArchive(saved, ZipArchiveMode.Read);

        var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        await using (target.ConfigureAwait(false))
        {
            foreach (var entry in source.Entries)
            {
                await CopyAsync(entry, target, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task CopyAsync(ZipArchiveEntry entry, ZipArchive target, CancellationToken cancellationToken)
    {
        // In a TASKDATA folder, as many terminals export it; the library writes the clean example without one.
        var copy = target.CreateEntry("TASKDATA/" + entry.FullName);
        var input = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (input.ConfigureAwait(false))
        {
            var output = await copy.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using (output.ConfigureAwait(false))
            {
                if (entry.FullName is TaskDataFile or PartfieldFile)
                {
                    var document = await XDocument.LoadAsync(input, default, cancellationToken).ConfigureAwait(false);
                    if (entry.FullName == TaskDataFile)
                    {
                        Change(document.Root!);
                    }
                    else
                    {
                        ChangePartfields(document.Root!);
                    }

                    await document.SaveAsync(output, default, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    private static void Change(XElement root)
    {
        Find(root, "TSK", "TSK2").SetAttributeValue("E", "PFD9");
        Find(root, "CTR", "CTR2").SetAttributeValue("B", null);
        Find(root, "FRM", "FRM2").SetAttributeValue("B", "River Farm with a designator that is far too long");
        Find(root, "TSK", "TSK3").SetAttributeValue("G", "9");
        // A template (version 4 only): no diagnostic when read, but converting the set to version 3 is refused.
        Find(root, "TSK", "TSK2").SetAttributeValue("G", "5");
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
        Find(root, "PFD", "PFD2").SetAttributeValue("D", FormattableString.Invariant($"{ExampleSet.SouthFieldArea / 10_000.0:0.##} ha"));
        Find(root, "PFD", "PFD1").SetAttributeValue("D", (ExampleSet.NorthFieldArea * 6 / 5).ToString(CultureInfo.InvariantCulture));
    }

    private static XElement Find(XElement root, string code, string id) =>
        root.Elements(code).Single(e => (string?)e.Attribute("A") == id);
}
