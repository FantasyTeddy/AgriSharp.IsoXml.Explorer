using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Examples;

/// <summary>
/// Builds the example task data set. Names, places and values are made up. Every element and attribute is defined by
/// the ISO 11783-10 schema of version 4.3; the device and its DDIs are those of the library's device tree sample.
/// </summary>
public static class ExampleSet
{
    /// <summary>Builds the set, as version 4.3.</summary>
    public static TaskDataSet Create()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var root = set.TaskData;
        root.VersionMinor = 3;
        root.ManagementSoftwareManufacturer = "ISOXML Explorer";
        root.ManagementSoftwareVersion = "Example data 1";

        // Customers: one with every contact field, one with only the required name.
        var miller = new IsoCustomer
        {
            Id = new IsoId("CTR", 1),
            LastName = "Miller",
            FirstName = "Sam",
            Street = "1 Orchard Lane",
            POBox = "PO Box 12",
            PostalCode = "12345",
            City = "Greenfield",
            State = "Example State",
            Country = "Example Country",
            Phone = "+00 000 000 001",
            Mobile = "+00 000 000 002",
            Fax = "+00 000 000 003",
            EMail = "sam.miller@example.com",
        };
        var brook = new IsoCustomer { Id = new IsoId("CTR", 2), LastName = "Brook Agriculture" };
        root.Customers.Add(miller);
        root.Customers.Add(brook);

        var hillside = new IsoFarm
        {
            Id = new IsoId("FRM", 1),
            Designator = "Hillside Farm",
            Street = "1 Orchard Lane",
            PostalCode = "12345",
            City = "Greenfield",
            Country = "Example Country",
            Customer = miller,
        };
        var river = new IsoFarm { Id = new IsoId("FRM", 2), Designator = "River Farm", Customer = brook };
        root.Farms.Add(hillside);
        root.Farms.Add(river);

        // Product groups, a crop type with a variety, and products.
        var fertilizers = new IsoProductGroup { Id = new IsoId("PGP", 1), Designator = "Fertilizers", Type = IsoProductGroupType.ProductGroup };
        var cereals = new IsoProductGroup { Id = new IsoId("PGP", 2), Designator = "Cereals", Type = IsoProductGroupType.CropType };
        root.ProductGroups.Add(fertilizers);
        root.ProductGroups.Add(cereals);

        var nitrogen = new IsoProduct { Id = new IsoId("PDT", 1), Designator = "Nitrogen fertilizer", ProductGroup = fertilizers, Type = IsoProductType.Single };
        var seed = new IsoProduct { Id = new IsoId("PDT", 2), Designator = "Wheat seed", ProductGroup = cereals, Type = IsoProductType.Single };
        root.Products.Add(nitrogen);
        root.Products.Add(seed);

        var wheat = new IsoCropType { Id = new IsoId("CTP", 1), Designator = "Winter wheat", ProductGroup = cereals };
        var variety = new IsoCropVariety { Id = new IsoId("CVT", 1), Designator = "Example variety", Product = seed };
        wheat.Varieties.Add(variety);
        root.CropTypes.Add(wheat);

        // Partfields without geometry; the area is stated in square metres.
        var north = new IsoPartfield
        {
            Id = new IsoId("PFD", 1),
            Code = "N1",
            Designator = "North field",
            Area = 125_000,
            Customer = miller,
            Farm = hillside,
            CropType = wheat,
            CropVariety = variety,
        };
        var south = new IsoPartfield { Id = new IsoId("PFD", 2), Designator = "South field", Area = 82_500, Customer = miller, Farm = hillside };
        var meadow = new IsoPartfield { Id = new IsoId("PFD", 3), Designator = "Meadow", Area = 40_000, Customer = brook, Farm = river };
        root.Partfields.Add(north);
        root.Partfields.Add(south);
        root.Partfields.Add(meadow);

        // In an external file, as many exports keep partfields.
        set.MoveToExternalFile(north, "PFD00001");
        set.MoveToExternalFile(south, "PFD00001");
        set.MoveToExternalFile(meadow, "PFD00001");

        var taylor = new IsoWorker
        {
            Id = new IsoId("WKR", 1),
            LastName = "Taylor",
            FirstName = "Robin",
            City = "Greenfield",
            Mobile = "+00 000 000 004",
            LicenseNumber = "EX-0001",
            EMail = "robin.taylor@example.com",
        };
        // Not referenced by any task: the variant with problems gives it the first worker's ID.
        var lee = new IsoWorker { Id = new IsoId("WKR", 2), LastName = "Lee" };
        root.Workers.Add(taylor);
        root.Workers.Add(lee);

        var sprayer = CreateSprayer();
        root.Devices.Add(sprayer);

        // Tasks in different states, with and without references.
        var fertilizing = new IsoTask
        {
            Id = new IsoId("TSK", 1),
            Designator = "Spring fertilizing",
            Status = IsoTaskStatus.Planned,
            Customer = miller,
            Farm = hillside,
            Partfield = north,
            ResponsibleWorker = taylor,
        };
        // One treatment zone with the rate in the sprayer's DDI 1 (volume per area, mm³/m²): 200 l/ha.
        fertilizing.DefaultTreatmentZoneCode = 1;
        var zone = new IsoTreatmentZone { Code = 1, Designator = "Standard rate" };
        zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 20_000, Product = nitrogen });
        fertilizing.TreatmentZones.Add(zone);
        fertilizing.Times.Add(new IsoTime { Start = new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.FromHours(1)), Type = IsoTimeType.Planned });
        fertilizing.WorkerAllocations.Add(new IsoWorkerAllocation { Worker = taylor });
        fertilizing.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = sprayer.ClientName, Device = sprayer });
        var mowing = new IsoTask
        {
            Id = new IsoId("TSK", 2),
            Designator = "Mowing",
            Status = IsoTaskStatus.Planned,
            Customer = brook,
            Farm = river,
            Partfield = meadow,
            ResponsibleWorker = taylor,
        };
        var template = new IsoTask { Id = new IsoId("TSK", 3), Designator = "Spraying template", Status = IsoTaskStatus.Template };
        root.Tasks.Add(fertilizing);
        root.Tasks.Add(mowing);
        root.Tasks.Add(template);

        return set;
    }

    // A sprayer with a boom of two sections and a tank, as in the library's device tree sample.
    private static IsoDevice CreateSprayer()
    {
        var device = new IsoDevice
        {
            Id = new IsoId("DVC", 1),
            Designator = "Sprayer",
            SoftwareVersion = "1.0",
            SerialNumber = "EX-123",
            ClientName = IsoName.Parse("A00084000E2A9B12"),
            StructureLabel = IsoStructureLabel.Parse("31303030303030"),
            LocalizationLabel = IsoLocalizationLabel.Parse("FF656E00000000"),
        };
        device.Elements.Add(Element(1, 1, IsoDeviceElementType.Device, "Sprayer", 0, 0, 10));
        device.Elements.Add(Element(2, 2, IsoDeviceElementType.Function, "Boom", 1, 1, 11));
        device.Elements.Add(Element(3, 3, IsoDeviceElementType.Section, "Section 1", 2, 2, 12));
        device.Elements.Add(Element(4, 4, IsoDeviceElementType.Section, "Section 2", 3, 2, 12));
        device.Elements.Add(Element(5, 5, IsoDeviceElementType.Bin, "Tank", 4, 1));
        device.ProcessData.Add(new IsoDeviceProcessData
        {
            ObjectId = 10,
            Ddi = IsoDdi.Parse("0074"),
            Properties = IsoProcessDataProperties.DefaultSet,
            TriggerMethods = IsoTriggerMethods.Total,
            Designator = "Total area",
            ValuePresentationObjectId = 30,
        });
        device.ProcessData.Add(new IsoDeviceProcessData
        {
            ObjectId = 11,
            Ddi = IsoDdi.Parse("0001"),
            Properties = IsoProcessDataProperties.Settable,
            TriggerMethods = IsoTriggerMethods.OnChange,
            Designator = "Rate",
        });
        device.ProcessData.Add(new IsoDeviceProcessData
        {
            ObjectId = 12,
            Ddi = IsoDdi.Parse("00A1"),
            Properties = IsoProcessDataProperties.None,
            TriggerMethods = IsoTriggerMethods.OnChange,
            Designator = "Section state",
        });
        device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = 30, Offset = 0, Scale = 0.0001, NumberOfDecimals = 2, UnitDesignator = "ha" });
        return device;
    }

    private static IsoDeviceElement Element(
        int id, ushort objectId, IsoDeviceElementType type, string designator, ushort number, ushort parentObjectId, params ushort[] objectReferences)
    {
        var element = new IsoDeviceElement
        {
            Id = new IsoId("DET", id),
            ObjectId = objectId,
            Type = type,
            Designator = designator,
            Number = number,
            ParentObjectId = parentObjectId,
        };
        foreach (var reference in objectReferences)
        {
            element.ObjectReferences.Add(new IsoDeviceObjectReference { ObjectId = reference });
        }

        return element;
    }
}
