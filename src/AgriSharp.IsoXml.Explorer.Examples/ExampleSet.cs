using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Grids;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Examples;

/// <summary>
/// Builds the example task data set. Names, places and values are made up. Every element and attribute is defined by
/// the ISO 11783-10 schemas of version 4.3 (task data and link list); the device and its DDIs are those of the
/// library's device tree sample, with the units its other samples state (total area in m², rate in mm³/m²).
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
        ("ISOX7001", "XFC/PFD[0]/GGP[0]"), // the North field's guidance group, new in version 4
    ];

    /// <summary>How many records the fertilizing task's TimeLog holds.</summary>
    public const int TimeLogRecords = 2012;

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

        // Partfields with boundaries (see AddGeometry); the area is stated in square metres, close to the boundary's.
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
        AddGeometry(north, south, meadow);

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
        var litresPerHectare = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = 0, Scale = 0.01, NumberOfDecimals = 0, UnitDesignator = "l/ha" };
        root.ValuePresentations.Add(litresPerHectare);

        // One treatment zone with the rate in the sprayer's DDI 1 (volume per area, mm³/m²): 200 l/ha.
        fertilizing.DefaultTreatmentZoneCode = 1;
        var zone = new IsoTreatmentZone { Code = 1, Designator = "Standard rate" };
        zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 20_000, Product = nitrogen, ValuePresentation = litresPerHectare });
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
        AddGrids(set, fertilizing, topDressing, nitrogen, tankMix, litresPerHectare);
        await AddTimeLogAsync(set, fertilizing, cancellationToken).ConfigureAwait(false);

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

    // Where two farm tracks meet in open arable land in the Magdeburger Boerde, Germany, read off the OpenStreetMap map.
    // The fields are made up and placed by eye along the tracks: one runs north and a little east, the other east and a
    // little south. No coordinates are taken from the map data.
    private const double OriginLatitude = 52.04995;
    private const double OriginLongitude = 11.34891;

    // Metres per degree near the origin, on a sphere: close enough to place made-up fields.
    private const double MetresPerDegreeLatitude = 111_250;
    private static readonly double MetresPerDegreeLongitude = 111_320 * Math.Cos(OriginLatitude * Math.PI / 180);

    // Boundaries, a hole for an obstacle, a drainage line, a gate and a guidance line, given in metres east and north
    // of the origin. The fields keep 6 m from the tracks and 5 m from each other. No line string or point has an ID:
    // most exports give them none.
    // The North field's boundary, a convex quadrilateral counter-clockwise, and its AB line parallel to the west edge:
    // the TimeLog drives along them.
    private static readonly (double East, double North)[] NorthField = [(38.3, 202), (392, 205), (396, 589), (100.2, 589)];
    private static readonly (double East, double North) GuidanceA = (65.5, 222);
    private static readonly (double East, double North) GuidanceB = (121, 569);

    private static void AddGeometry(IsoPartfield north, IsoPartfield south, IsoPartfield meadow)
    {
        north.Polygons.Add(Boundary("North field", Ring(IsoLineStringType.PolygonExterior, NorthField)));
        // On the west edge, from the track.
        north.Points.Add(Point(IsoPointType.Other, "Gate", 47.9, 262)); // field access (3) is new in version 4; "other" keeps the example convertible to version 3

        // An AB line parallel to the west edge, with its two reference points.
        var line = new IsoLineString { Type = IsoLineStringType.GuidancePattern };
        line.Points.Add(Point(IsoPointType.GuidanceReferenceA, null, GuidanceA.East, GuidanceA.North));
        line.Points.Add(Point(IsoPointType.GuidanceReferenceB, null, GuidanceB.East, GuidanceB.North));
        var pattern = new IsoGuidancePattern { Id = new IsoId("GPN", 1), Designator = "Tramlines 24 m", Type = IsoGuidancePatternType.AB };
        pattern.LineStrings.Add(line);
        var guidance = new IsoGuidanceGroup { Id = new IsoId("GGP", 1), Designator = "Spring 2027" };
        guidance.Patterns.Add(pattern);
        north.GuidanceGroups.Add(guidance);

        // A hole around a power pylon, which is not worked.
        var hole = Ring(IsoLineStringType.PolygonInterior, (180, 80), (200, 80), (200, 100), (180, 100));
        hole.Designator = "Pylon";
        south.Polygons.Add(Boundary("South field", Ring(IsoLineStringType.PolygonExterior, (6.8, 4.8), (385, -61.8), (388, 197), (37.5, 197)), hole));
        var drainage = new IsoLineString { Type = IsoLineStringType.Drainage, Designator = "Drainage" };
        drainage.Points.Add(Point(IsoPointType.Other, null, 40, 120));
        drainage.Points.Add(Point(IsoPointType.Other, null, 370, 110));
        south.LineStrings.Add(drainage);

        meadow.Polygons.Add(Boundary("Meadow", Ring(IsoLineStringType.PolygonExterior, (393, -63.2), (592, -98.2), (594, 122), (395, 120))));
    }

    // A grid of each type over the fields' boundaries, in cells of about 33 m: zones for the fertilizing task (type 1),
    // rates for the top dressing (type 2). The rates are in the sprayer's DDI 1 (volume per area, mm³/m²), as the
    // fertilizing task's standard rate. All lie between 13,000 and 25,000, i.e. 130 to 250 l/ha.
    private const double CellNorthSize = 0.0003;
    private const double CellEastSize = 0.0005;

    private static void AddGrids(
        TaskDataSet set, IsoTask fertilizing, IsoTask topDressing, IsoProduct nitrogen, IsoProduct tankMix, IsoValuePresentation litresPerHectare)
    {
        var low = new IsoTreatmentZone { Code = 2, Designator = "Low rate" };
        low.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 15_000, Product = nitrogen, ValuePresentation = litresPerHectare });
        var high = new IsoTreatmentZone { Code = 3, Designator = "High rate" };
        high.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 25_000, Product = nitrogen, ValuePresentation = litresPerHectare });
        fertilizing.TreatmentZones.Add(low);
        fertilizing.TreatmentZones.Add(high);

        // Over the north field, which spans 38 to 396 m east and 202 to 589 m north.
        var zones = set.CreateZoneGridCells(fertilizing, Grid(IsoGridType.Type1, 38, 202, rows: 12, columns: 11));
        for (var row = 0; row < zones.Rows; row++)
        {
            for (var column = 0; column < zones.Columns; column++)
            {
                // Bands across the field, e.g. from a soil map: low in the south-west, high in the north-east.
                zones.SetZone(row, column, (row + column) switch { < 8 => (byte)2, < 15 => (byte)1, _ => (byte)3 });
            }
        }

        set.SetGridCells(zones);

        // The template zone states which value each cell holds; its own value is 0, which implementations read alike.
        var template = new IsoTreatmentZone { Code = 1, Designator = "Rates per cell" };
        template.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = IsoDdi.Parse("0001"), Value = 0, Product = tankMix, ValuePresentation = litresPerHectare });
        topDressing.TreatmentZones.Add(template);

        // Over the south field, which spans 6.8 to 388 m east and 61.8 m south to 197 m north.
        var grid = Grid(IsoGridType.Type2, 6, -62, rows: 8, columns: 12);
        grid.TreatmentZoneCode = 1;
        var rates = set.CreateValueGridCells(topDressing, grid);
        for (var row = 0; row < rates.Rows; row++)
        {
            for (var column = 0; column < rates.Columns; column++)
            {
                // Rising from west to east, with a dip in the middle rows.
                rates.SetValues(row, column, 15_000 + (column * 800) - (Math.Abs(row - 3) < 2 ? 2_000 : 0));
            }
        }

        set.SetGridCells(rates);
    }

    private static IsoGrid Grid(IsoGridType type, double east, double north, int rows, int columns) => new()
    {
        Type = type,
        MinimumNorthPosition = Math.Round(OriginLatitude + (north / MetresPerDegreeLatitude), 9),
        MinimumEastPosition = Math.Round(OriginLongitude + (east / MetresPerDegreeLongitude), 9),
        CellNorthSize = CellNorthSize,
        CellEastSize = CellEastSize,
        MaximumRow = (uint)rows,
        MaximumColumn = (uint)columns,
    };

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

    // The fertilizing task as the sprayer's task controller logged it: passes 24 m apart along the North field's AB line
    // at 2.5 m/s, one record a second, a 25 s turn between passes. Each record holds the position, the total area
    // worked (DDI 0074, m²) and, when it changes, the rate of the zone of the task's grid under the position (DDI 0001,
    // as the zones state it). The times are those of the task controller's clock (+01:00).
    private const double PassSpacing = 24;
    private const double Speed = 2.5;

    private static async Task AddTimeLogAsync(TaskDataSet set, IsoTask task, CancellationToken cancellationToken)
    {
        var start = new DateTime(2027, 3, 16, 9, 0, 0, DateTimeKind.Unspecified);
        var time = start;
        var stop = start;
        var totalArea = new TimeLogValueDefinition(IsoDdi.Parse("0074"), new IsoId("DET", 1));
        var rate = new TimeLogValueDefinition(IsoDdi.Parse("0001"), new IsoId("DET", 2));
        var header = new TimeLogHeader(
            [totalArea, rate],
            new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Logged });
        var zones = (ZoneGridCells)await set.ReadGridCellsAsync(task.Grids[0], cancellationToken).ConfigureAwait(false);
        await using (var log = set.CreateTimeLog(task, header))
        {
            // Along the AB line from A, and across it to the east.
            var ((aEast, aNorth), (bEast, bNorth)) = (GuidanceA, GuidanceB);
            var length = Math.Sqrt(((bEast - aEast) * (bEast - aEast)) + ((bNorth - aNorth) * (bNorth - aNorth)));
            var (alongEast, alongNorth) = ((bEast - aEast) / length, (bNorth - aNorth) / length);
            var (acrossEast, acrossNorth) = (alongNorth, -alongEast);
            var area = 0.0;
            int? lastRate = null;
            var entry = new TimeLogEntry { PositionStatus = IsoPositionStatus.RtkFixedInteger };
            for (var pass = 0; pass < 14; pass++)
            {
                var steps = Enumerable.Range(-20, 220).Select(i => i * Speed);
                foreach (var along in pass % 2 == 0 ? steps : steps.Reverse())
                {
                    var east = aEast + (along * alongEast) + (pass * PassSpacing * acrossEast);
                    var north = aNorth + (along * alongNorth) + (pass * PassSpacing * acrossNorth);
                    if (!InNorthField(east, north))
                    {
                        continue;
                    }

                    area += PassSpacing * Speed;
                    // As the file holds it (1e-7 degrees), so that the rate is that of the cell the logged position lies in.
                    var position = new GeoPosition(
                        Math.Round(OriginLatitude + (north / MetresPerDegreeLatitude), 7),
                        Math.Round(OriginLongitude + (east / MetresPerDegreeLongitude), 7));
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

                time = time.AddSeconds(25);
            }

            await log.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        var offset = TimeSpan.FromHours(1);
        task.Times.Add(new IsoTime
        {
            Start = new DateTimeOffset(start, offset),
            Stop = new DateTimeOffset(stop, offset),
            Type = IsoTimeType.Effective,
        });
    }

    // Whether a place lies in the North field: left of every edge of the counter-clockwise boundary.
    private static bool InNorthField(double east, double north)
    {
        var corners = NorthField;
        for (var i = 0; i < corners.Length; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);
            if (((b.East - a.East) * (north - a.North)) - ((b.North - a.North) * (east - a.East)) < 0)
            {
                return false;
            }
        }

        return true;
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
        // The rate in mm³/m² (see the treatment zones) as l/ha: 100 mm³/m² are 1 l/ha.
        device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = 31, Offset = 0, Scale = 0.01, NumberOfDecimals = 0, UnitDesignator = "l/ha" });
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
