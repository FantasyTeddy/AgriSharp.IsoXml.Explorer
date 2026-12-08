using System.IO.Compression;
using System.Xml.Linq;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.ExampleData;

/// <summary>
/// A large set for checking how the app copes: many partfields and tasks, and many diagnostics. Each task has an
/// attribute the standard does not define (a note each), and every other task refers to a partfield that does not
/// exist (an error each). Names and values are made up.
/// </summary>
internal static class LargeSet
{
    public const int Partfields = 5_000;
    public const int Tasks = 10_000;

    /// <summary>The diagnostics loading reports: one note per task, one error per second task.</summary>
    public const int ExpectedDiagnostics = Tasks + (Tasks / 2);

    public static async Task WriteAsync(string path)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var root = set.TaskData;
        root.VersionMinor = 3;
        root.ManagementSoftwareManufacturer = "ISOXML Explorer";
        root.ManagementSoftwareVersion = "Large example data 1";
        var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Large Farming" };
        root.Customers.Add(customer);
        for (var i = 1; i <= Partfields; i++)
        {
            root.Partfields.Add(new IsoPartfield { Id = new IsoId("PFD", i), Designator = $"Field {i}", Area = (uint)(10_000 + i), Customer = customer });
        }

        for (var i = 1; i <= Tasks; i++)
        {
            root.Tasks.Add(new IsoTask
            {
                Id = new IsoId("TSK", i),
                Designator = $"Task {i}",
                Status = IsoTaskStatus.Planned,
                Customer = customer,
                Partfield = root.Partfields[(i - 1) % Partfields],
            });
        }

        using var saved = new MemoryStream();
        (await set.SaveZipAsync(saved)).ThrowIfErrors();
        saved.Position = 0;
        using var source = new ZipArchive(saved, ZipArchiveMode.Read);
        var entry = source.GetEntry("TASKDATA.XML")!;
        XDocument document;
        await using (var input = await entry.OpenAsync())
        {
            document = await XDocument.LoadAsync(input, default, CancellationToken.None);
        }

        var number = 0;
        foreach (var task in document.Root!.Elements("TSK"))
        {
            number++;
            task.SetAttributeValue("PLarge", "content the standard does not define");
            if (number % 2 == 0)
            {
                task.SetAttributeValue("E", $"PFD{Partfields + number}");
            }
        }

        await using var file = File.Create(path);
        await using var target = new ZipArchive(file, ZipArchiveMode.Create);
        await using var output = await target.CreateEntry("TASKDATA.XML").OpenAsync();
        await document.SaveAsync(output, default, CancellationToken.None);
    }
}
