using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Grids;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Examples;

/// <summary>
/// Builds the example task data set. Names, places and values are made up. Every element and attribute is defined by
/// the ISO 11783-10 schemas of version 4.3 (task data and link list). The sprayer and its DDIs are those of the
/// library's device tree sample, with the units its other samples state (total area in m², rate in mm³/m²); the
/// tractor and the combine harvester are made up after it. The product allocation states its quantity in DDI 80,
/// application total volume in l, as the ISO 11783-11 data dictionary on isobus.net lists it.
/// </summary>
public static partial class ExampleSet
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
        ("ISOX7001", "XFC/PFD[0]/GGP[0]"), // the North field's guidance group, new in version 4
    ];

    /// <summary>How many records the fertilizing task's TimeLog holds.</summary>
    public const int TimeLogRecords = 973;

    /// <summary>How many records the mowing task's TimeLog holds.</summary>
    public const int MowingRecords = 1456;

    /// <summary>Builds the set, as version 4.3.</summary>
    public static async Task<TaskDataSet> CreateAsync(CancellationToken cancellationToken = default)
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

        // Partfields with boundaries (see AddGeometry); the area is stated in square metres, that of the boundary
        // without its holes, to the nearest 100 m².
        var north = new IsoPartfield
        {
            Id = new IsoId("PFD", 1),
            Code = "N1",
            Designator = "North field",
            Area = NorthFieldArea,
            Customer = miller,
            Farm = hillside,
            CropType = wheat,
            CropVariety = variety,
        };
        var south = new IsoPartfield { Id = new IsoId("PFD", 2), Designator = "South field", Area = SouthFieldArea, Customer = miller, Farm = hillside };
        var meadow = new IsoPartfield { Id = new IsoId("PFD", 3), Designator = "Meadow", Area = StatedArea(Meadow), Customer = brook, Farm = river };
        var west = new IsoPartfield { Id = new IsoId("PFD", 4), Designator = "West field", Area = StatedArea(WestField), Customer = miller, Farm = hillside };
        var roadside = new IsoPartfield
        {
            Id = new IsoId("PFD", 5),
            Designator = "Roadside field",
            Area = StatedArea(RoadsideField, Copse),
            Customer = miller,
            Farm = hillside,
            CropType = wheat,
        };
        IsoPartfield[] partfields = [north, south, meadow, west, roadside];
        foreach (var partfield in partfields)
        {
            root.Partfields.Add(partfield);
        }

        AddGeometry(north, south, meadow, west, roadside);

        // In an external file, as many exports keep partfields.
        foreach (var partfield in partfields)
        {
            set.MoveToExternalFile(partfield, "PFD00001");
        }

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
        var tractor = CreateTractor();
        root.Devices.Add(sprayer);
        root.Devices.Add(tractor);
        var combine = CreateCombine();
        root.Devices.Add(combine);

        // Tasks in different states, with and without references.
        // Done: its TimeLog records the work (see AddTimeLogAsync).
        var fertilizing = new IsoTask
        {
            Id = new IsoId("TSK", 1),
            Designator = "Spring fertilizing",
            Status = IsoTaskStatus.Completed,
            Customer = miller,
            Farm = hillside,
            Partfield = north,
            ResponsibleWorker = taylor,
        };
        // The rates the tasks set are shown in l/ha, as the sprayer shows its own (see its device value presentation).
        // DDI 1 is in mm³/m² with a resolution of 0.01 (ISO 11783-11 data dictionary), so one raw unit is 0.0001 l/ha.
        var litresPerHectare = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = 0, Scale = 0.0001, NumberOfDecimals = 0, UnitDesignator = "l/ha" };
        root.ValuePresentations.Add(litresPerHectare);

        // One treatment zone with the rate in the sprayer's DDI 1 (volume per area): 200 l/ha.
        fertilizing.DefaultTreatmentZoneCode = 1;
        var zone = new IsoTreatmentZone { Code = 1, Designator = "Standard rate" };
        zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = Raw(litresPerHectare, 200), Product = nitrogen, ValuePresentation = litresPerHectare });
        fertilizing.TreatmentZones.Add(zone);
        fertilizing.Times.Add(new IsoTime { Start = new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.FromHours(1)), Type = IsoTimeType.Planned });
        fertilizing.WorkerAllocations.Add(new IsoWorkerAllocation { Worker = taylor });
        fertilizing.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = tractor.ClientName, Device = tractor });
        fertilizing.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = sprayer.ClientName, Device = sprayer });
        // The sprayer on the tractor's hitch, each at its connector.
        fertilizing.Connections.Add(new IsoConnection
        {
            FirstDevice = tractor,
            FirstDeviceElement = tractor.Elements.Single(e => e.Type == IsoDeviceElementType.Connector),
            SecondDevice = sprayer,
            SecondDeviceElement = sprayer.Elements.Single(e => e.Type == IsoDeviceElementType.Connector),
        });
        // The tank filled before the work: 1,200 l of the nitrogen fertilizer, as DDI 80 (hex 0050, application total
        // volume in l) states it.
        var litres = new IsoValuePresentation { Id = new IsoId("VPN", 2), Offset = 0, Scale = 1, NumberOfDecimals = 0, UnitDesignator = "l" };
        root.ValuePresentations.Add(litres);
        var filling = new IsoProductAllocation
        {
            Product = nitrogen,
            QuantityDdi = IsoDdi.Parse("0050"),
            QuantityValue = 1_200,
            TransferMode = IsoTransferMode.Filling,
            DeviceElement = sprayer.Elements.Single(e => e.Type == IsoDeviceElementType.Bin),
            ValuePresentation = litres,
        };
        filling.AllocationStamps.Add(new IsoAllocationStamp
        {
            Start = new DateTimeOffset(2027, 3, 16, 8, 40, 0, TimeSpan.FromHours(1)),
            Stop = new DateTimeOffset(2027, 3, 16, 8, 52, 0, TimeSpan.FromHours(1)),
            Type = IsoAllocationStampType.Effective,
        });
        fertilizing.ProductAllocations.Add(filling);

        // Done with the tractor alone; its TimeLog records the work (see AddMowingTimeLogAsync).
        var mowing = new IsoTask
        {
            Id = new IsoId("TSK", 2),
            Designator = "Mowing",
            Status = IsoTaskStatus.Completed,
            Customer = brook,
            Farm = river,
            Partfield = meadow,
            ResponsibleWorker = taylor,
        };
        mowing.Times.Add(new IsoTime { Start = new DateTimeOffset(2027, 6, 2, 9, 30, 0, TimeSpan.FromHours(2)), Type = IsoTimeType.Planned });
        mowing.WorkerAllocations.Add(new IsoWorkerAllocation { Worker = taylor });
        mowing.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = tractor.ClientName, Device = tractor });

        // A coded comment with its choices, in a group, and the one chosen for the mowing, with a free text.
        var notes = new IsoCodedCommentGroup { Id = new IsoId("CCG", 1), Designator = "Field notes" };
        root.CodedCommentGroups.Add(notes);
        var ground = new IsoCodedComment { Id = new IsoId("CCT", 1), Designator = "Ground conditions", Scope = IsoCodedCommentScope.Global, Group = notes };
        var dry = new IsoCodedCommentListValue { Id = new IsoId("CCL", 1), Designator = "Dry" };
        ground.ListValues.Add(dry);
        ground.ListValues.Add(new IsoCodedCommentListValue { Id = new IsoId("CCL", 2), Designator = "Wet" });
        ground.ListValues.Add(new IsoCodedCommentListValue { Id = new IsoId("CCL", 3), Designator = "Waterlogged" });
        root.CodedComments.Add(ground);
        mowing.CommentAllocations.Add(new IsoCommentAllocation { CodedComment = ground, ListValue = dry, FreeText = "Edge of the pond left standing" });
        // Without a field yet. Status 1, which both versions define (version 3 calls it Initial), so that the set converts
        // to version 3; the variant with problems makes another task a template, which version 3 does not define.
        var spraying = new IsoTask { Id = new IsoId("TSK", 3), Designator = "Spraying", Status = IsoTaskStatus.Planned };

        // A prescription map of rates for the tank mix, one per cell (grid type 2).
        var topDressing = new IsoTask
        {
            Id = new IsoId("TSK", 4),
            Designator = "Top dressing",
            Status = IsoTaskStatus.Planned,
            Customer = miller,
            Farm = hillside,
            Partfield = south,
            ResponsibleWorker = taylor,
        };
        root.Tasks.Add(fertilizing);
        root.Tasks.Add(mowing);
        root.Tasks.Add(spraying);
        root.Tasks.Add(topDressing);
        var harvest = CreateHarvest(roadside, taylor, combine);
        root.Tasks.Add(harvest);
        AddGrids(set, fertilizing, topDressing, nitrogen, tankMix, litresPerHectare);
        await AddTimeLogAsync(set, fertilizing, cancellationToken).ConfigureAwait(false);
        await AddMowingTimeLogAsync(set, mowing, cancellationToken).ConfigureAwait(false);
        await AddHarvestTimeLogsAsync(set, harvest, cancellationToken).ConfigureAwait(false);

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

    // By Arreskov lake on Funen, Denmark, south-west of the lake, between its woods, field paths and a country road,
    // read off the OpenStreetMap map. The fields are made up and drawn by eye between them; no coordinates are taken
    // from the map data. The origin is a round position south-west of all fields.
    private const double OriginLatitude = 55.1395;
    private const double OriginLongitude = 10.295;

    // Metres per degree near the origin, on a sphere: close enough to place made-up fields.
    private const double MetresPerDegreeLatitude = 111_250;
    private static readonly double MetresPerDegreeLongitude = 111_320 * Math.Cos(OriginLatitude * Math.PI / 180);

    // The fields' outlines, as drawn: corners in metres east and north of the origin, counter-clockwise, which Outline
    // turns into a boundary as a field's is recorded, with rounded corners and small bends along the edges. The pond
    // and the copse are drawn the same way; the holes run clockwise. The pylon and the farm track keep square corners.
    private static readonly (double East, double North)[] NorthField = Outline(
        [(358.5, 975), (355, 920.5), (365.5, 852.5), (420.5, 831.5), (493.5, 806), (557, 790.5), (582.5, 842.5), (617.5, 920.5),
         (652, 991), (678.5, 1045.5), (493.5, 1039.5), (357, 1027.5)],
        seed: 1);

    private static readonly (double East, double North)[] SouthField = Outline(
        [(575, 665), (577.5, 580), (569, 524), (525, 509.5), (501, 475.5), (510.5, 431.5), (591, 402.5), (737, 347.5), (878, 295.5),
         (907.5, 375.5), (902.5, 414.5), (846.5, 519), (785.5, 614), (739.5, 685.5), (664, 718.5), (581, 745.5)],
        seed: 2);

    // A power pylon in the South field, which is not worked: a hole, clockwise, its corners kept square.
    private static readonly (double East, double North)[] Pylon = [(706.5, 519), (727, 519), (727, 499.5), (706.5, 499.5)];

    private static readonly (double East, double North)[] Meadow = Outline(
        [(884, 475.5), (914.5, 409.5), (962, 372), (1029, 387.5), (1059.5, 409.5), (1064.5, 456), (1052, 497), (998.5, 540),
         (946.5, 569), (913.5, 555.5), (872, 527.5)],
        seed: 3, radius: 12, bend: 2.5);

    private static readonly (double East, double North)[] Pond = Outline(
        [(981.5, 426.5), (1000, 415.5), (1023, 424), (1030.5, 446), (1017, 465.5), (995, 468), (978, 456)],
        seed: 4, radius: 6, bend: 1);

    private static readonly (double East, double North)[] WestField = Outline(
        [(51.5, 726), (48, 665), (62.5, 606.5), (131, 602), (213.5, 609), (278, 616.5), (264.5, 643), (244, 752.5), (223.5, 869.5),
         (177, 853.5), (116, 830.5), (47, 799)],
        seed: 5);

    private static readonly (double East, double North)[] RoadsideField = Outline(
        [(375.5, 188.5), (384, 117.5), (398.5, 47), (493.5, 45), (664, 43.5), (849, 47), (861, 117.5), (868.5, 184.5), (785.5, 220),
         (664, 265), (542, 310), (476.5, 328), (432.5, 285.5), (385, 232)],
        seed: 6);

    // A copse in the Roadside field: a hole, clockwise.
    private static readonly (double East, double North)[] Copse = Outline(
        [(479, 164), (508, 171.5), (549.5, 166.5), (555.5, 142), (547, 119), (512, 114), (484, 120)],
        seed: 7, radius: 6, bend: 1.5);

    // A farm track in the South field, along its southern edge, from near its west corner to its east end. Not a hole:
    // the field's stated area includes it.
    private static readonly (double East, double North)[] FarmTrack =
        [(535, 430.5), (659, 384), (781, 339), (871, 304), (875.5, 321), (785.5, 356), (664, 401), (540, 447.5)];

    // The North field's AB line, along its length: the TimeLog drives along it.
    private static readonly (double East, double North) GuidanceA = (390, 862);
    private static readonly (double East, double North) GuidanceB = (652, 1032.5);

    /// <summary>The North field's stated area, in m².</summary>
    public static readonly uint NorthFieldArea = StatedArea(NorthField);

    /// <summary>The South field's stated area, in m².</summary>
    public static readonly uint SouthFieldArea = StatedArea(SouthField, Pylon);

    // Boundaries, holes, a water surface, a road, a drainage line, a gate, a flag and a guidance line. No line string
    // or point has an ID: most exports give them none.
    private static void AddGeometry(IsoPartfield north, IsoPartfield south, IsoPartfield meadow, IsoPartfield west, IsoPartfield roadside)
    {
        north.Polygons.Add(Boundary("North field", Ring(IsoLineStringType.PolygonExterior, NorthField)));

        // An AB line along the field, with its two reference points.
        var line = new IsoLineString { Type = IsoLineStringType.GuidancePattern };
        line.Points.Add(Point(IsoPointType.GuidanceReferenceA, null, GuidanceA.East, GuidanceA.North));
        line.Points.Add(Point(IsoPointType.GuidanceReferenceB, null, GuidanceB.East, GuidanceB.North));
        var pattern = new IsoGuidancePattern { Id = new IsoId("GPN", 1), Designator = "Tramlines 24 m", Type = IsoGuidancePatternType.AB };
        pattern.LineStrings.Add(line);
        var guidance = new IsoGuidanceGroup { Id = new IsoId("GGP", 1), Designator = "Spring 2027" };
        guidance.Patterns.Add(pattern);
        north.GuidanceGroups.Add(guidance);

        var hole = Ring(IsoLineStringType.PolygonInterior, Pylon);
        hole.Designator = "Pylon";
        south.Polygons.Add(Boundary("South field", Ring(IsoLineStringType.PolygonExterior, SouthField), hole));
        south.Polygons.Add(Area(IsoPolygonType.Road, "Farm track", FarmTrack));
        var drainage = new IsoLineString { Type = IsoLineStringType.Drainage, Designator = "Drainage" };
        foreach (var (east, northOf) in ((double, double)[])[(518, 468), (603, 446), (688.5, 424), (785.5, 395), (883, 366)])
        {
            drainage.Points.Add(Point(IsoPointType.Other, null, east, northOf));
        }

        south.LineStrings.Add(drainage);
        // At the field's west corner, from the road.
        south.Points.Add(Point(IsoPointType.Other, "Gate", 507, 426.5)); // field access (3) is new in version 4; "other" keeps the example convertible to version 3

        meadow.Polygons.Add(Boundary("Meadow", Ring(IsoLineStringType.PolygonExterior, Meadow)));
        meadow.Polygons.Add(Area(IsoPolygonType.WaterSurface, "Pond", Pond));

        west.Polygons.Add(Boundary("West field", Ring(IsoLineStringType.PolygonExterior, WestField)));
        west.Points.Add(Point(IsoPointType.Flag, "Stone", 165, 726));

        var copse = Ring(IsoLineStringType.PolygonInterior, Copse);
        copse.Designator = "Copse";
        roadside.Polygons.Add(Boundary("Roadside field", Ring(IsoLineStringType.PolygonExterior, RoadsideField), copse));
    }

    // A boundary as a field's is recorded, from the corners drawn: each corner rounded over about `radius` metres, and
    // a point every 30 m or so along the edges in between, up to `bend` metres off the straight line. The bends come
    // from a fixed seed, so that the example is the same every time.
    private static (double East, double North)[] Outline((double East, double North)[] corners, int seed, double radius = 11, double bend = 2)
    {
        var random = new ParkMiller(seed);
        var outline = new List<(double East, double North)>();
        var count = corners.Length;
        for (var i = 0; i < count; i++)
        {
            var (before, corner, after) = (corners[(i + count - 1) % count], corners[i], corners[(i + 1) % count]);
            var into = Toward(corner, before, Math.Min(radius, Distance(before, corner) / 3));
            var from = Toward(corner, after, Math.Min(radius, Distance(corner, after) / 3));
            // The corner as a quadratic curve from where it starts to where it ends.
            for (var step = 0; step <= 3; step++)
            {
                var t = step / 3.0;
                outline.Add((
                    Round(((1 - t) * (1 - t) * into.East) + (2 * (1 - t) * t * corner.East) + (t * t * from.East)),
                    Round(((1 - t) * (1 - t) * into.North) + (2 * (1 - t) * t * corner.North) + (t * t * from.North))));
            }

            var to = Toward(after, corner, Math.Min(radius, Distance(corner, after) / 3));
            var length = Distance(from, to);
            var (acrossEast, acrossNorth) = ((corner.North - after.North) / Distance(corner, after), (after.East - corner.East) / Distance(corner, after));
            var steps = (int)(length / 30);
            for (var step = 1; step < steps; step++)
            {
                var t = (double)step / steps;
                var offset = random.Next(-bend, bend);
                outline.Add((
                    Round(from.East + ((to.East - from.East) * t) + (acrossEast * offset)),
                    Round(from.North + ((to.North - from.North) * t) + (acrossNorth * offset))));
            }
        }

        return [.. outline];

        static double Round(double value) => Math.Round(value, 2);
    }

    private static double Distance((double East, double North) a, (double East, double North) b) =>
        Math.Sqrt(((b.East - a.East) * (b.East - a.East)) + ((b.North - a.North) * (b.North - a.North)));

    private static (double East, double North) Toward((double East, double North) from, (double East, double North) to, double metres)
    {
        var t = metres / Distance(from, to);
        return (from.East + ((to.East - from.East) * t), from.North + ((to.North - from.North) * t));
    }

    // The area of a boundary without its holes, to the nearest 100 m², as a partfield states it.
    private static uint StatedArea((double East, double North)[] boundary, params (double East, double North)[][] holes) =>
        (uint)(Math.Round((RingArea(boundary) - holes.Sum(RingArea)) / 100) * 100);

    // The area of a ring, from its corners (the shoelace formula).
    private static double RingArea((double East, double North)[] ring)
    {
        var sum = 0.0;
        for (var i = 0; i < ring.Length; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % ring.Length]);
            sum += (a.East * b.North) - (b.East * a.North);
        }

        return Math.Abs(sum) / 2;
    }

    // Whether a place lies inside a ring: a line from it to the east crosses the ring an odd number of times.
    private static bool Inside((double East, double North)[] ring, double east, double north)
    {
        var inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            var (a, b) = (ring[i], ring[j]);
            if ((a.North > north) != (b.North > north)
                && east < ((b.East - a.East) * (north - a.North) / (b.North - a.North)) + a.East)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    // The minimal standard random number generator (Park and Miller), so that the bends do not depend on how a
    // version of .NET implements Random.
    private sealed class ParkMiller(int seed)
    {
        private long _state = seed;

        public double Next(double minimum, double maximum)
        {
            _state = _state * 16_807 % int.MaxValue;
            return minimum + ((maximum - minimum) * _state / int.MaxValue);
        }
    }

    // A grid of each type over the fields' boundaries, in cells of about 33 m: zones for the fertilizing task (type 1),
    // rates for the top dressing (type 2). The rates are in the sprayer's DDI 1 (volume per area), as the fertilizing
    // task's standard rate, and lie between 130 and 250 l/ha.
    private const double CellNorthSize = 0.0003;
    private const double CellEastSize = 0.0005;

    private static void AddGrids(
        TaskDataSet set, IsoTask fertilizing, IsoTask topDressing, IsoProduct nitrogen, IsoProduct tankMix, IsoValuePresentation litresPerHectare)
    {
        var low = new IsoTreatmentZone { Code = 2, Designator = "Low rate" };
        low.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = Raw(litresPerHectare, 150), Product = nitrogen, ValuePresentation = litresPerHectare });
        var high = new IsoTreatmentZone { Code = 3, Designator = "High rate" };
        high.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = Raw(litresPerHectare, 250), Product = nitrogen, ValuePresentation = litresPerHectare });
        fertilizing.TreatmentZones.Add(low);
        fertilizing.TreatmentZones.Add(high);

        var zones = set.CreateZoneGridCells(fertilizing, GridOver(IsoGridType.Type1, NorthField));
        var bands = zones.Rows + zones.Columns - 2;
        for (var row = 0; row < zones.Rows; row++)
        {
            for (var column = 0; column < zones.Columns; column++)
            {
                // Bands across the field, e.g. from a soil map: low in the south-west, high in the north-east.
                var band = (double)(row + column) / bands;
                zones.SetZone(row, column, band switch { < 0.4 => (byte)2, < 0.8 => (byte)1, _ => (byte)3 });
            }
        }

        set.SetGridCells(zones);

        // The template zone states which value each cell holds; its own value is 0, which implementations read alike.
        var template = new IsoTreatmentZone { Code = 1, Designator = "Rates per cell" };
        template.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 0, Product = tankMix, ValuePresentation = litresPerHectare });
        topDressing.TreatmentZones.Add(template);

        var grid = GridOver(IsoGridType.Type2, SouthField);
        grid.TreatmentZoneCode = 1;
        var rates = set.CreateValueGridCells(topDressing, grid);
        for (var row = 0; row < rates.Rows; row++)
        {
            for (var column = 0; column < rates.Columns; column++)
            {
                // From 150 l/ha, rising by up to 100 l/ha from west to east, with a dip of 20 l/ha in the middle rows.
                var rate = 150 + (column * 100.0 / rates.Columns) - (Math.Abs(row - (rates.Rows / 2)) < 2 ? 20 : 0);
                rates.SetValues(row, column, Raw(litresPerHectare, rate));
            }
        }

        set.SetGridCells(rates);
    }

    // The raw value of a rate as presented.
    private static int Raw(IsoValuePresentation presentation, double shown) =>
        presentation.GetRawValue(shown) ?? throw new ArgumentOutOfRangeException(nameof(shown), shown, "The rate has no raw value.");

    // A grid over a boundary: from a little south-west of it, with as many cells as cover it.
    private static IsoGrid GridOver(IsoGridType type, (double East, double North)[] boundary)
    {
        var south = Math.Round(Math.Floor((OriginLatitude + (boundary.Min(p => p.North) / MetresPerDegreeLatitude)) * 10_000) / 10_000, 9);
        var west = Math.Round(Math.Floor((OriginLongitude + (boundary.Min(p => p.East) / MetresPerDegreeLongitude)) * 10_000) / 10_000, 9);
        var north = OriginLatitude + (boundary.Max(p => p.North) / MetresPerDegreeLatitude);
        var east = OriginLongitude + (boundary.Max(p => p.East) / MetresPerDegreeLongitude);
        return new IsoGrid
        {
            Type = type,
            MinimumNorthPosition = south,
            MinimumEastPosition = west,
            CellNorthSize = CellNorthSize,
            CellEastSize = CellEastSize,
            MaximumRow = (uint)Math.Ceiling((north - south) / CellNorthSize),
            MaximumColumn = (uint)Math.Ceiling((east - west) / CellEastSize),
        };
    }

    // An area that is not a field, e.g. water or a road: one closed ring.
    private static IsoPolygon Area(IsoPolygonType type, string designator, (double East, double North)[] ring)
    {
        var polygon = new IsoPolygon { Type = type, Designator = designator };
        polygon.LineStrings.Add(Ring(IsoLineStringType.PolygonExterior, ring));
        return polygon;
    }

    private static IsoPolygon Boundary(string designator, params IsoLineString[] rings)
    {
        var polygon = new IsoPolygon { Type = IsoPolygonType.PartfieldBoundary, Designator = designator };
        foreach (var ring in rings)
        {
            polygon.LineStrings.Add(ring);
        }

        return polygon;
    }

    // A closed ring: the first point is repeated at the end.
    private static IsoLineString Ring(IsoLineStringType type, params (double East, double North)[] corners)
    {
        var ring = new IsoLineString { Type = type };
        foreach (var (east, north) in corners.Append(corners[0]))
        {
            ring.Points.Add(Point(IsoPointType.Other, null, east, north));
        }

        return ring;
    }

    private static IsoPoint Point(IsoPointType type, string? designator, double east, double north) => new()
    {
        Type = type,
        Designator = designator,
        Latitude = Math.Round(OriginLatitude + (north / MetresPerDegreeLatitude), 9),
        Longitude = Math.Round(OriginLongitude + (east / MetresPerDegreeLongitude), 9),
    };

    // The fertilizing task as the sprayer's task controller logged it: passes 24 m apart along the North field's AB line,
    // from its north-west edge to its south-east edge, at 2.5 m/s, one record a second, a 25 s turn between passes. Each
    // record holds the position, the total area worked (DDI 0074, m²) and, when it changes, the rate of the zone of the
    // task's grid under the position (DDI 0001, as the zones state it). The times are those of the task controller's
    // clock (+01:00).
    private static async Task AddTimeLogAsync(TaskDataSet set, IsoTask task, CancellationToken cancellationToken)
    {
        const double spacing = 24;
        const double speed = 2.5;
        var start = new DateTime(2027, 3, 16, 9, 0, 0, DateTimeKind.Unspecified);
        var time = start;
        var stop = start;
        var totalArea = new TimeLogValueDefinition(IsoDdi.Parse("0074"), new IsoId("DET", 1));
        var rate = new TimeLogValueDefinition(IsoDdi.Parse("0001"), new IsoId("DET", 2));
        var zones = (ZoneGridCells)await set.ReadGridCellsAsync(task.Grids[0], cancellationToken).ConfigureAwait(false);
        await using (var log = set.CreateTimeLog(task, Header(totalArea, rate)))
        {
            var area = 0.0;
            int? lastRate = null;
            var entry = new TimeLogEntry { PositionStatus = IsoPositionStatus.RtkFixedInteger };
            foreach (var (east, north, skipped, _) in Passes(NorthField, [], GuidanceA, GuidanceB, spacing, speed))
            {
                time = time.AddSeconds(skipped < 0 ? 25 : skipped);
                area += spacing * speed;
                var position = Position(east, north);
                entry.Time = time;
                entry.Position = position;
                entry.Values.Clear();
                entry.Values.Add(totalArea, (int)Math.Round(area));
                var zoneRate = RateAt(zones, task, position);
                if (zoneRate != lastRate)
                {
                    entry.Values.Add(rate, zoneRate);
                    lastRate = zoneRate;
                }

                await log.WriteAsync(entry, cancellationToken).ConfigureAwait(false);
                stop = time;
                time = time.AddSeconds(1);
            }

            await log.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        AddEffectiveTime(task, start, stop, TimeSpan.FromHours(1));
    }

    // The mowing as the tractor's task controller logged it: passes 6 m apart from west to east, in turn towards the
    // south and the north, with a 15 s turn between them, at 3 m/s, one record a second. The tractor drives around
    // the pond with the mower lifted, so that the area stays the same there. Each record holds the position and the total area worked
    // (DDI 0074, m²) on the tractor. The times are those of the task controller's clock (+02:00, summer time).
    private static async Task AddMowingTimeLogAsync(TaskDataSet set, IsoTask task, CancellationToken cancellationToken)
    {
        const double spacing = 6;
        const double speed = 3;
        var start = new DateTime(2027, 6, 2, 10, 0, 0, DateTimeKind.Unspecified);
        var time = start;
        var stop = start;
        var totalArea = new TimeLogValueDefinition(IsoDdi.Parse("0074"), new IsoId("DET", 7));
        await using (var log = set.CreateTimeLog(task, Header(totalArea)))
        {
            var area = 0.0;
            var entry = new TimeLogEntry { PositionStatus = IsoPositionStatus.RtkFixedInteger };
            var west = Meadow.Min(p => p.East);
            foreach (var (east, north, skipped, around) in Passes(Meadow, [Pond], (west, 0), (west, 1), spacing, speed))
            {
                time = time.AddSeconds(skipped < 0 ? 15 : skipped);
                area += around ? 0 : spacing * speed;
                entry.Time = time;
                entry.Position = Position(east, north);
                entry.Values.Clear();
                entry.Values.Add(totalArea, (int)Math.Round(area));
                await log.WriteAsync(entry, cancellationToken).ConfigureAwait(false);
                stop = time;
                time = time.AddSeconds(1);
            }

            await log.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        AddEffectiveTime(task, start, stop, TimeSpan.FromHours(2));
    }

    private static TimeLogHeader Header(params TimeLogValueDefinition[] values) =>
        new(values, new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Logged });

    // As the file holds it (1e-7 degrees), so that a value read for a position is that of the cell it lies in.
    private static GeoPosition Position(double east, double north) => new(
        Math.Round(OriginLatitude + (north / MetresPerDegreeLatitude), 7),
        Math.Round(OriginLongitude + (east / MetresPerDegreeLongitude), 7));

    private static void AddEffectiveTime(IsoTask task, DateTime start, DateTime stop, TimeSpan offset) => task.Times.Add(new IsoTime
    {
        Start = new DateTimeOffset(start, offset),
        Stop = new DateTimeOffset(stop, offset),
        Type = IsoTimeType.Effective,
    });

    // The places a machine records on passes over a field: parallel to the line from a to b, `spacing` metres apart,
    // from the left of the line to the right, in turn forwards and back, one every `step` metres. Places outside the
    // field are skipped; where a pass meets an area left out, the machine drives around it, the shorter way. Each place
    // comes with how many steps were skipped since the last one in the same pass, or -1 for the first of a pass after the
    // first, and with whether it lies on the way around an area.
    private static IEnumerable<(double East, double North, int Skipped, bool Around)> Passes(
        (double East, double North)[] field,
        (double East, double North)[][] leftOut,
        (double East, double North) a,
        (double East, double North) b,
        double spacing,
        double step)
    {
        var length = Distance(a, b);
        var (alongEast, alongNorth) = ((b.East - a.East) / length, (b.North - a.North) / length);
        var (acrossEast, acrossNorth) = (alongNorth, -alongEast);
        // The passes and the stretch along them that cover the field.
        var across = field.Select(p => ((p.East - a.East) * acrossEast) + ((p.North - a.North) * acrossNorth)).ToArray();
        var along = field.Select(p => ((p.East - a.East) * alongEast) + ((p.North - a.North) * alongNorth)).ToArray();
        var (firstPass, lastPass) = ((int)Math.Ceiling(across.Min() / spacing), (int)Math.Floor(across.Max() / spacing));
        var (firstStep, lastStep) = ((int)Math.Floor(along.Min() / step), (int)Math.Ceiling(along.Max() / step));
        var ways = leftOut.Select(area => WayAround(area, step)).ToArray();
        var started = false;
        for (var pass = firstPass; pass <= lastPass; pass++)
        {
            var steps = Enumerable.Range(firstStep, lastStep - firstStep + 1).Select(i => i * step);
            int? skipped = null;
            (double East, double North)? last = null;
            (double East, double North)[]? met = null;
            foreach (var distance in (pass - firstPass) % 2 == 0 ? steps : steps.Reverse())
            {
                var east = a.East + (distance * alongEast) + (pass * spacing * acrossEast);
                var north = a.North + (distance * alongNorth) + (pass * spacing * acrossNorth);
                if (ways.FirstOrDefault(way => Inside(way, east, north)) is { } way)
                {
                    met = way;
                    continue;
                }

                if (!Inside(field, east, north))
                {
                    skipped++;
                    continue;
                }

                if (met is not null && last is { } from)
                {
                    foreach (var place in Along(met, from, (east, north)))
                    {
                        yield return (place.East, place.North, 0, true);
                    }
                }

                yield return (east, north, skipped ?? (started ? -1 : 0), false);
                started = true;
                skipped = 0;
                (last, met) = ((east, north), null);
            }
        }
    }

    // The way around an area, about 4 m off its edge: a ring with one place every `step` metres or so.
    private static (double East, double North)[] WayAround((double East, double North)[] area, double step)
    {
        var centre = (East: area.Average(p => p.East), North: area.Average(p => p.North));
        var ring = new List<(double East, double North)>();
        for (var i = 0; i < area.Length; i++)
        {
            var (a, b) = (Outside(area[i]), Outside(area[(i + 1) % area.Length]));
            var steps = Math.Max(1, (int)Math.Round(Distance(a, b) / step));
            for (var j = 0; j < steps; j++)
            {
                var t = (double)j / steps;
                ring.Add((a.East + ((b.East - a.East) * t), a.North + ((b.North - a.North) * t)));
            }
        }

        return [.. ring];

        (double East, double North) Outside((double East, double North) p) => Toward(p, centre, -4);
    }

    // The places along a ring from beside one place to beside another, the shorter way.
    private static IEnumerable<(double East, double North)> Along(
        (double East, double North)[] ring, (double East, double North) from, (double East, double North) to)
    {
        var start = Array.IndexOf(ring, ring.MinBy(p => Distance(p, from)));
        var end = Array.IndexOf(ring, ring.MinBy(p => Distance(p, to)));
        var onwards = (end - start + ring.Length) % ring.Length;
        var back = ring.Length - onwards;
        var direction = onwards <= back ? 1 : -1;
        return Enumerable.Range(0, Math.Min(onwards, back) + 1).Select(i => ring[(start + (i * direction) + ring.Length) % ring.Length]);
    }

    // The rate the zone of the grid cell under a position states, or that of the task's default zone outside the grid.
    private static int RateAt(ZoneGridCells zones, IsoTask task, GeoPosition position)
    {
        var zone = zones.TryGetCell(position, out var row, out var column)
            ? zones.GetZone(row, column)
            : task.TreatmentZones.Single(z => z.Code == task.DefaultTreatmentZoneCode);
        return zone!.ProcessDataVariables[0].Value;
    }

    // A sprayer with a boom of two sections and a tank, as in the library's device tree sample, plus a value
    // presentation of the rate in l/ha.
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
        device.Elements.Add(Element(6, 6, IsoDeviceElementType.Connector, "Drawbar", 5, 1));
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
            ValuePresentationObjectId = 31,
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
        // The rate as l/ha: DDI 1 is in mm³/m² with a resolution of 0.01, and 100 mm³/m² are 1 l/ha.
        device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = 31, Offset = 0, Scale = 0.0001, NumberOfDecimals = 0, UnitDesignator = "l/ha" });
        return device;
    }

    // A tractor with a hitch to connect a device to, which counts the area worked. The NAME is made up; its device class
    // is 1, which implementations read as tractor.
    private static IsoDevice CreateTractor()
    {
        var device = new IsoDevice
        {
            Id = new IsoId("DVC", 2),
            Designator = "Tractor",
            SoftwareVersion = "1.0",
            SerialNumber = "EX-456",
            ClientName = IsoName.Parse("A00200000E2A9B13"),
            StructureLabel = IsoStructureLabel.Parse("31303030303031"),
            LocalizationLabel = IsoLocalizationLabel.Parse("FF656E00000000"),
        };
        device.Elements.Add(Element(7, 1, IsoDeviceElementType.Device, "Tractor", 0, 0, 10));
        device.Elements.Add(Element(8, 2, IsoDeviceElementType.Connector, "Hitch", 1, 1));
        device.ProcessData.Add(new IsoDeviceProcessData
        {
            ObjectId = 10,
            Ddi = IsoDdi.Parse("0074"),
            Properties = IsoProcessDataProperties.DefaultSet,
            TriggerMethods = IsoTriggerMethods.Total,
            Designator = "Total area",
            ValuePresentationObjectId = 30,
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
