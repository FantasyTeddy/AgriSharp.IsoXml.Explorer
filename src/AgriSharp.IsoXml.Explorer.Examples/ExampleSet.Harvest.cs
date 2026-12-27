using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Explorer.Examples;

// The wheat harvest on the Roadside field: a task whose work was recorded in several TimeLogs, as terminals do that start
// a new one when work goes on after a pause. The combine and its values are made up; their DDIs, with their units, are
// those the ISO 11783-11 data dictionary lists for harvesters.
public static partial class ExampleSet
{
    /// <summary>How many records each of the harvest task's TimeLogs holds.</summary>
    public static IReadOnlyList<int> HarvestRecords { get; } = [1316, 1344, 329];

    // The passes run from west to east and back, from the field's northern edge to the road in the south.
    private static readonly (double East, double North) HarvestA = (398.5, 46);
    private static readonly (double East, double North) HarvestB = (849, 46);

    // Where the yield is lowest: a patch near the south-east corner.
    private static readonly (double East, double North) WeakPatch = (775, 95);

    // Summer time.
    private static readonly TimeSpan HarvestOffset = TimeSpan.FromHours(2);

    private static IsoTask CreateHarvest(IsoPartfield partfield, IsoWorker worker, IsoDevice combine)
    {
        var task = new IsoTask
        {
            Id = new IsoId("TSK", 5),
            Designator = "Wheat harvest",
            Status = IsoTaskStatus.Completed,
            Customer = partfield.Customer?.Target,
            Farm = partfield.Farm?.Target,
            Partfield = partfield,
            ResponsibleWorker = worker,
        };
        task.Times.Add(new IsoTime { Start = new DateTimeOffset(2027, 8, 12, 13, 0, 0, HarvestOffset), Type = IsoTimeType.Planned });
        task.WorkerAllocations.Add(new IsoWorkerAllocation { Worker = worker });
        task.DeviceAllocations.Add(new IsoDeviceAllocation { ClientName = combine.ClientName, Device = combine });
        return task;
    }

    // The harvest as the combine's task controller logged it, in three TimeLogs: two afternoons, and the last strips
    // after a break. Passes 9 m apart, a 20 s turn between them, one record every 4 m. The combine drives around the
    // copse with the header lifted: only the position, the speed and a yield of 0 are recorded there. Every other
    // record holds the position and the yield, the grain's moisture and the speed there; the cutting width when it
    // changes; and the area and the mass harvested, which go on from one TimeLog to the next, as totals of the task do.
    // The combine drives slower where the yield is higher.
    private static async Task AddHarvestTimeLogsAsync(TaskDataSet set, IsoTask task, CancellationToken cancellationToken)
    {
        const double spacing = 9;
        const double step = 4;
        // About the width of the strip left for the last pass.
        const double lastWidth = 7;
        var machine = new IsoId("DET", 9);

        // The places by pass; then which passes each TimeLog holds, and when it starts.
        var passes = new List<List<(double East, double North, int Skipped, bool Around)>>();
        foreach (var place in Passes(RoadsideField, [Copse], HarvestA, HarvestB, spacing, step))
        {
            if (passes.Count == 0 || place.Skipped < 0)
            {
                passes.Add([]);
            }

            passes[^1].Add(place);
        }

        (int First, int End, DateTime Start, double Moisture)[] parts =
        [
            (0, 18, new DateTime(2027, 8, 12, 13, 30, 0, DateTimeKind.Unspecified), 14.6),
            (18, passes.Count - 3, new DateTime(2027, 8, 13, 14, 0, 0, DateTimeKind.Unspecified), 15.2),
            (passes.Count - 3, passes.Count, new DateTime(2027, 8, 13, 15, 40, 0, DateTimeKind.Unspecified), 14.4),
        ];

        var random = new ParkMiller(8);
        double area = 0, mass = 0, drift = 0;
        foreach (var (first, end, start, dampness) in parts)
        {
            // A header has value definitions of its own.
            var totalArea = new TimeLogValueDefinition(IsoDdi.Parse("0074"), machine);
            var totalMass = new TimeLogValueDefinition(IsoDdi.Parse("005A"), machine);
            var speed = new TimeLogValueDefinition(IsoDdi.Parse("018D"), machine);
            var width = new TimeLogValueDefinition(IsoDdi.Parse("0043"), new IsoId("DET", 10));
            var yield = new TimeLogValueDefinition(IsoDdi.Parse("0054"), new IsoId("DET", 11));
            var moisture = new TimeLogValueDefinition(IsoDdi.Parse("0063"), new IsoId("DET", 11));
            var (time, stop) = (start, start);
            await using (var log = set.CreateTimeLog(task, Header(yield, moisture, speed, width, totalArea, totalMass)))
            {
                double? lastCut = null;
                var entry = new TimeLogEntry { PositionStatus = IsoPositionStatus.RtkFixedInteger };
                for (var pass = first; pass < end; pass++)
                {
                    if (pass > first)
                    {
                        time = time.AddSeconds(20);
                    }

                    var cut = pass == passes.Count - 1 ? lastWidth : spacing;
                    foreach (var (east, north, skipped, around) in passes[pass])
                    {
                        if (around)
                        {
                            const double turning = 1.5;
                            time = time.AddMilliseconds(Math.Round(1000 * step / turning));
                            entry.Time = time;
                            entry.Position = Position(east, north);
                            entry.Values.Clear();
                            entry.Values.Add(yield, 0);
                            entry.Values.Add(speed, (int)(turning * 1000)); // mm/s
                            await log.WriteAsync(entry, cancellationToken).ConfigureAwait(false);
                            continue;
                        }

                        // Neighbouring readings are alike: each keeps most of how far the last was off.
                        drift = (0.8 * drift) + random.Next(-0.25, 0.25);
                        var tonnes = YieldAt(east, north) + drift;
                        var metresPerSecond = 2.6 - (0.1 * tonnes) + random.Next(-0.04, 0.04);
                        var seconds = step / metresPerSecond;
                        time = time.AddMilliseconds(Math.Round(1000 * seconds * (1 + Math.Max(0, skipped))));
                        area += cut * step;
                        mass += tonnes / 10 * cut * step;
                        // The grain dries as the afternoon goes on.
                        var percent = dampness - (0.4 * (time - start).TotalHours) + (0.3 * drift);

                        entry.Time = time;
                        entry.Position = Position(east, north);
                        entry.Values.Clear();
                        entry.Values.Add(yield, (int)Math.Round(tonnes * 100_000)); // mg/m²
                        entry.Values.Add(moisture, (int)Math.Round(percent * 10) * 1000); // ppm
                        entry.Values.Add(speed, (int)Math.Round(metresPerSecond * 1000)); // mm/s
                        if (cut != lastCut)
                        {
                            entry.Values.Add(width, (int)(cut * 1000)); // mm
                            lastCut = cut;
                        }

                        entry.Values.Add(totalArea, (int)Math.Round(area)); // m²
                        entry.Values.Add(totalMass, (int)Math.Round(mass)); // kg
                        await log.WriteAsync(entry, cancellationToken).ConfigureAwait(false);
                        stop = time;
                    }
                }

                await log.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            AddEffectiveTime(task, start, stop, HarvestOffset);
        }
    }

    // The wheat's yield at a place, in t/ha: about 8, varying gently over the field, down to about 3.5 in the weak patch.
    private static double YieldAt(double east, double north)
    {
        var distance = Distance((east, north), WeakPatch);
        return 8.2 + (0.6 * Math.Sin(east / 75)) + (0.4 * Math.Cos(north / 40)) - (4 * Math.Exp(-distance * distance / (2 * 60 * 60)));
    }

    // A combine harvester with a header and a grain tank. The NAME is made up; its device class is 7, harvesters.
    private static IsoDevice CreateCombine()
    {
        var device = new IsoDevice
        {
            Id = new IsoId("DVC", 3),
            Designator = "Combine harvester",
            SoftwareVersion = "1.0",
            SerialNumber = "EX-789",
            ClientName = IsoName.Parse("A00E00000E2A9B14"),
            StructureLabel = IsoStructureLabel.Parse("31303030303032"),
            LocalizationLabel = IsoLocalizationLabel.Parse("FF656E00000000"),
        };
        device.Elements.Add(Element(9, 1, IsoDeviceElementType.Device, "Combine harvester", 0, 0, 10, 11, 12));
        device.Elements.Add(Element(10, 2, IsoDeviceElementType.Function, "Header", 1, 1, 13));
        device.Elements.Add(Element(11, 3, IsoDeviceElementType.Bin, "Grain tank", 2, 1, 14, 15));
        // The totals can be set: the task controller sends them back when the task goes on.
        const IsoProcessDataProperties settable = IsoProcessDataProperties.DefaultSet | IsoProcessDataProperties.Settable;
        const IsoTriggerMethods total = IsoTriggerMethods.Total | IsoTriggerMethods.DistanceInterval;
        Add(10, "0074", "Harvested area", 30, 0.0001, 2, "ha", total, settable);
        Add(11, "005A", "Harvested mass", 31, 0.001, 1, "t", total, settable);
        Add(12, "018D", "Speed", 32, 0.0036, 1, "km/h", IsoTriggerMethods.DistanceInterval);
        Add(13, "0043", "Cutting width", 33, 0.001, 1, "m", IsoTriggerMethods.OnChange);
        Add(14, "0054", "Yield", 34, 0.00001, 1, "t/ha", IsoTriggerMethods.DistanceInterval);
        Add(15, "0063", "Grain moisture", 35, 0.0001, 1, "%", IsoTriggerMethods.DistanceInterval);
        return device;

        void Add(
            ushort id, string ddi, string designator, ushort presentation, double scale, byte decimals, string unit,
            IsoTriggerMethods trigger, IsoProcessDataProperties properties = IsoProcessDataProperties.DefaultSet)
        {
            device.ProcessData.Add(new IsoDeviceProcessData
            {
                ObjectId = id,
                Ddi = IsoDdi.Parse(ddi),
                Properties = properties,
                TriggerMethods = trigger,
                Designator = designator,
                ValuePresentationObjectId = presentation,
            });
            device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = presentation, Offset = 0, Scale = scale, NumberOfDecimals = decimals, UnitDesignator = unit });
        }
    }
}
