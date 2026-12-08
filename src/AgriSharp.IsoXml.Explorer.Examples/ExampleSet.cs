using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Examples;

/// <summary>
/// Builds the example task data set. Names, places and values are made up. Every element and attribute is defined by
/// the ISO 11783-10 schemas of version 4.3 (task data and link list); the device and its DDIs are those of the
/// library's device tree sample.
/// </summary>
public static class ExampleSet
{
    /// <summary>
    /// What converting the set to version 3 reports, as code and element path: the version 4 content it removes. The
    /// link list is a file, without an element.
    /// </summary>
    public static IReadOnlyList<(string Code, string Element)> ConversionToV3 { get; } =
    [
        ("ISOX7001", "LINKLIST.XML"), // the link list, with the attached file that announces it
        ("ISOX7001", "CTP[0]"), // the crop type's product group (CTP.C)
        ("ISOX7001", "CTP[0]/CVT[0]"), // the variety's product (CVT.C)
        ("ISOX7001", "PDT[0]"), // the product type (PDT.F) of every product
        ("ISOX7001", "PDT[3]"), // the tank mix's recipe quantity (PDT.G)
        ("ISOX7001", "PDT[3]/PRN[0]"), // the tank mix's product relations
        ("ISOX7001", "PGP[0]"), // the product group type (PGP.C) of both groups
    ];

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

        // A tank mix (version 4: product type and product relations). The schema gives the recipe quantity (PDT.G) and
        // the quantities of the relations (PRN.B) as plain numbers; the made-up values add up to the recipe quantity.
        // No quantity DDI (PDT.E) is given.
        var water = new IsoProduct { Id = new IsoId("PDT", 3), Designator = "Water", Type = IsoProductType.Single };
        var tankMix = new IsoProduct
        {
            Id = new IsoId("PDT", 4),
            Designator = "Nitrogen solution",
            ProductGroup = fertilizers,
            Type = IsoProductType.Mixture,
            MixtureRecipeQuantity = 1000,
        };
        tankMix.ProductRelations.Add(new IsoProductRelation { Product = nitrogen, QuantityValue = 300 });
        tankMix.ProductRelations.Add(new IsoProductRelation { Product = water, QuantityValue = 700 });
        root.Products.Add(water);
        root.Products.Add(tankMix);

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
        // Without a field yet. Status 1, which both versions define (version 3 calls it Initial), so that the set converts
        // to version 3; the variant with problems makes another task a template, which version 3 does not define.
        var spraying = new IsoTask { Id = new IsoId("TSK", 3), Designator = "Spraying", Status = IsoTaskStatus.Planned };
        root.Tasks.Add(fertilizing);
        root.Tasks.Add(mowing);
        root.Tasks.Add(spraying);

        // A link list (version 4) gives the first task an ID of another system, as a UUID (made up).
        var links = new IsoLinkGroup { Id = new IsoId("LGP", 1), Type = IsoLinkGroupType.Uuids, Designator = "Farm system IDs" };
        links.Links.Add(new IsoLink { Element = fertilizing, Value = "{7a3c1e52-0d4b-4f6e-9b21-5c8d2e4f6a10}" });
        var linkList = new IsoLinkList
        {
            VersionMajor = IsoVersion.V4,
            VersionMinor = 3,
            ManagementSoftwareManufacturer = root.ManagementSoftwareManufacturer,
            ManagementSoftwareVersion = root.ManagementSoftwareVersion,
            DataTransferOrigin = IsoDataTransferOrigin.Fmis,
        };
        linkList.Groups.Add(links);
        set.LinkList = linkList;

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
