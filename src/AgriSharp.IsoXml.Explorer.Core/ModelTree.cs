using System.Globalization;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A kind of element the model tree shows, with the elements of that kind in the set.</summary>
/// <param name="Code">The element code, e.g. <c>TSK</c>.</param>
/// <param name="Name">The plural name, e.g. "Tasks".</param>
/// <param name="Elements">The elements, in the order of the model.</param>
public sealed record ModelGroup(string Code, string Name, IReadOnlyList<IsoElement> Elements);

/// <summary>What the file has for a value, if not a value the library could read.</summary>
public enum ValueProblem
{
    /// <summary>A value as read.</summary>
    None,

    /// <summary>A required value the file does not have; the model holds a default instead.</summary>
    Missing,

    /// <summary>A value that cannot be read as its type; the model holds a default or nothing instead.</summary>
    Unreadable,
}

/// <summary>A value of an element.</summary>
/// <param name="Name">The library's property name, e.g. <c>LastName</c>.</param>
/// <param name="Value">The value as text; for an unreadable value the text as written; for a missing one "missing".</param>
/// <param name="Target">For a reference to an element the tree shows: that element.</param>
/// <param name="Problem">Whether the value is missing or cannot be read, as the diagnostics say.</param>
public sealed record ModelField(string Name, string Value, IsoElement? Target = null, ValueProblem Problem = ValueProblem.None);

/// <summary>A list of child elements, counted.</summary>
/// <param name="Name">The library's property name, e.g. <c>TreatmentZones</c>.</param>
/// <param name="Code">The element code of the children, e.g. <c>TZN</c>.</param>
/// <param name="Count">How many there are.</param>
public sealed record ModelChildren(string Name, string Code, int Count);

/// <summary>What the model tree shows of one element.</summary>
/// <param name="Code">The element code.</param>
/// <param name="Title">The ID and name, as in the list of elements.</param>
/// <param name="File">The external file the element is saved in, e.g. <c>PFD00001</c>, or <see langword="null"/>.</param>
/// <param name="Fields">
/// The values that are present, in the order of the standard's attributes, and those the diagnostics report as missing
/// or unreadable.
/// </param>
/// <param name="Children">The child lists that are not empty.</param>
/// <param name="UnknownAttributes">Attributes the standard does not define, as read.</param>
/// <param name="UnknownElements">Child elements the standard does not define, as XML.</param>
/// <param name="ReferencedBy">The main elements that refer to this one, directly or from their child elements.</param>
public sealed record ModelDetails(
    string Code,
    string Title,
    string? File,
    IReadOnlyList<ModelField> Fields,
    IReadOnlyList<ModelChildren> Children,
    IReadOnlyList<KeyValuePair<string, string>> UnknownAttributes,
    IReadOnlyList<string> UnknownElements,
    IReadOnlyList<IsoElement> ReferencedBy);

/// <summary>
/// The typed view of the main elements: customers, farms, partfields, tasks, devices, products and workers. The library
/// has no generic way to walk its model, so each kind is written out here.
/// </summary>
public static class ModelTree
{
    /// <summary>
    /// The groups of the set, including empty ones, in a fixed order: what is worked on and with first, the people
    /// last.
    /// </summary>
    public static IReadOnlyList<ModelGroup> Groups(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var root = set.TaskData;
        return
        [
            new("PFD", "Partfields", [.. root.Partfields]),
            new("TSK", "Tasks", [.. root.Tasks]),
            new("DVC", "Devices", [.. root.Devices]),
            new("PDT", "Products", [.. root.Products]),
            new("FRM", "Farms", [.. root.Farms]),
            new("CTR", "Customers", [.. root.Customers]),
            new("WKR", "Workers", [.. root.Workers]),
        ];
    }

    /// <summary>Whether the tree shows this element, i.e. it is one of the main kinds.</summary>
    public static bool Shows(IsoElement element) =>
        element is IsoCustomer or IsoFarm or IsoPartfield or IsoTask or IsoDevice or IsoProduct or IsoWorker;

    /// <summary>The ID and the name, e.g. "TSK1 · Spring fertilizing".</summary>
    public static string Title(IsoElement element)
    {
        var id = Id(element) ?? "(no ID)";
        var name = NameOrNull(element);
        return string.IsNullOrWhiteSpace(name) ? id : $"{id} · {name}";
    }

    /// <summary>
    /// The name, e.g. "Spring fertilizing", or the ID if it has none, or what it is if it has neither, e.g. "Task without
    /// a name".
    /// </summary>
    public static string Name(IsoElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var name = NameOrNull(element);
        return string.IsNullOrWhiteSpace(name) ? Id(element) ?? Unnamed(Kind(element)) : name;
    }

    /// <summary>How the page names an element that has no name and no ID, e.g. "Task without a name".</summary>
    public static string Unnamed(string kind) => $"{kind} without a name";

    /// <summary>What kind of element it is, as the page calls it, e.g. "Partfield"; "Element" for kinds the tree does not show.</summary>
    public static string Kind(IsoElement element) => element switch
    {
        IsoCustomer => "Customer",
        IsoFarm => "Farm",
        IsoPartfield => "Partfield",
        IsoTask => "Task",
        IsoDevice => "Device",
        IsoProduct => "Product",
        IsoWorker => "Worker",
        IsoDeviceElement => "Device element",
        _ => "Element",
    };

    private static string? Id(IsoElement element) => (element as IIsoIdentifiable)?.Id?.ToString();

    private static string? NameOrNull(IsoElement element) =>
        element switch
        {
            IsoCustomer c => Name(c.FirstName, c.LastName),
            IsoWorker w => Name(w.FirstName, w.LastName),
            IIsoDesignated d => d.Designator,
            _ => null,
        };

    /// <summary>What the tree shows of an element.</summary>
    /// <param name="set">The set the element belongs to.</param>
    /// <param name="element">An element the tree shows (see <see cref="Shows"/>), or the root of the set.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set. Those about a missing or unreadable value of the element mark that value, as
    /// the model holds a default (or nothing) in its place.
    /// </param>
    public static ModelDetails Details(TaskDataSet set, IsoElement element, IEnumerable<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(element);
        var fields = new Fields(ValueMarks.From(diagnostics?.Where(d => ReferenceEquals(d.Element, element))).Of(element));
        var children = new List<ModelChildren>();
        void Count(string name, string code, int count)
        {
            if (count > 0)
            {
                children.Add(new(name, code, count));
            }
        }

        switch (element)
        {
            case IsoCustomer c:
                fields.Add(nameof(c.Id), c.Id);
                fields.Add(nameof(c.LastName), c.LastName);
                fields.Add(nameof(c.FirstName), c.FirstName);
                fields.Add(nameof(c.Street), c.Street);
                fields.Add(nameof(c.POBox), c.POBox);
                fields.Add(nameof(c.PostalCode), c.PostalCode);
                fields.Add(nameof(c.City), c.City);
                fields.Add(nameof(c.State), c.State);
                fields.Add(nameof(c.Country), c.Country);
                fields.Add(nameof(c.Phone), c.Phone);
                fields.Add(nameof(c.Mobile), c.Mobile);
                fields.Add(nameof(c.Fax), c.Fax);
                fields.Add(nameof(c.EMail), c.EMail);
                break;

            case IsoFarm f:
                fields.Add(nameof(f.Id), f.Id);
                fields.Add(nameof(f.Designator), f.Designator);
                fields.Add(nameof(f.Street), f.Street);
                fields.Add(nameof(f.POBox), f.POBox);
                fields.Add(nameof(f.PostalCode), f.PostalCode);
                fields.Add(nameof(f.City), f.City);
                fields.Add(nameof(f.State), f.State);
                fields.Add(nameof(f.Country), f.Country);
                fields.Add(nameof(f.Customer), f.Customer);
                break;

            case IsoPartfield p:
                fields.Add(nameof(p.Id), p.Id);
                fields.Add(nameof(p.Code), p.Code);
                fields.Add(nameof(p.Designator), p.Designator);
                fields.Add(nameof(p.Area), Number<uint>(p.Area));
                fields.Add(nameof(p.Customer), p.Customer);
                fields.Add(nameof(p.Farm), p.Farm);
                fields.Add(nameof(p.CropType), p.CropType);
                fields.Add(nameof(p.CropVariety), p.CropVariety);
                fields.Add(nameof(p.Field), p.Field);
                Count(nameof(p.Polygons), "PLN", p.Polygons.Count);
                Count(nameof(p.LineStrings), "LSG", p.LineStrings.Count);
                Count(nameof(p.Points), "PNT", p.Points.Count);
                Count(nameof(p.GuidanceGroups), "GGP", p.GuidanceGroups.Count);
                break;

            case IsoTask t:
                fields.Add(nameof(t.Id), t.Id);
                fields.Add(nameof(t.Designator), t.Designator);
                fields.Add(nameof(t.Customer), t.Customer);
                fields.Add(nameof(t.Farm), t.Farm);
                fields.Add(nameof(t.Partfield), t.Partfield);
                fields.Add(nameof(t.ResponsibleWorker), t.ResponsibleWorker);
                fields.Add(nameof(t.Status), EnumText(t.Status));
                fields.Add(nameof(t.DefaultTreatmentZoneCode), Number(t.DefaultTreatmentZoneCode));
                fields.Add(nameof(t.PositionLostTreatmentZoneCode), Number(t.PositionLostTreatmentZoneCode));
                fields.Add(nameof(t.OutOfFieldTreatmentZoneCode), Number(t.OutOfFieldTreatmentZoneCode));
                Count(nameof(t.TreatmentZones), "TZN", t.TreatmentZones.Count);
                Count(nameof(t.Times), "TIM", t.Times.Count);
                Count(nameof(t.OperationTechniquePractices), "OTP", t.OperationTechniquePractices.Count);
                Count(nameof(t.WorkerAllocations), "WAN", t.WorkerAllocations.Count);
                Count(nameof(t.DeviceAllocations), "DAN", t.DeviceAllocations.Count);
                Count(nameof(t.Connections), "CNN", t.Connections.Count);
                Count(nameof(t.ProductAllocations), "PAN", t.ProductAllocations.Count);
                Count(nameof(t.DataLogTriggers), "DLT", t.DataLogTriggers.Count);
                Count(nameof(t.CommentAllocations), "CAN", t.CommentAllocations.Count);
                Count(nameof(t.TimeLogs), "TLG", t.TimeLogs.Count);
                Count(nameof(t.Grids), "GRD", t.Grids.Count);
                Count(nameof(t.ControlAssignments), "CAT", t.ControlAssignments.Count);
                Count(nameof(t.GuidanceAllocations), "GAN", t.GuidanceAllocations.Count);
                break;

            case IsoDevice d:
                fields.Add(nameof(d.Id), d.Id);
                fields.Add(nameof(d.Designator), d.Designator);
                fields.Add(nameof(d.SoftwareVersion), d.SoftwareVersion);
                fields.Add(nameof(d.ClientName), d.ClientName.ToString());
                fields.Add(nameof(d.SerialNumber), d.SerialNumber);
                fields.Add(nameof(d.StructureLabel), d.StructureLabel.ToString());
                fields.Add(nameof(d.LocalizationLabel), d.LocalizationLabel.ToString());
                Count(nameof(d.Elements), "DET", d.Elements.Count);
                Count(nameof(d.Properties), "DPT", d.Properties.Count);
                Count(nameof(d.ProcessData), "DPD", d.ProcessData.Count);
                Count(nameof(d.ValuePresentations), "DVP", d.ValuePresentations.Count);
                break;

            case IsoProduct p:
                fields.Add(nameof(p.Id), p.Id);
                fields.Add(nameof(p.Designator), p.Designator);
                fields.Add(nameof(p.ProductGroup), p.ProductGroup);
                fields.Add(nameof(p.ValuePresentation), p.ValuePresentation);
                fields.Add(nameof(p.QuantityDdi), p.QuantityDdi?.ToString());
                fields.Add(nameof(p.Type), p.Type is { } type ? EnumText(type) : null);
                fields.Add(nameof(p.MixtureRecipeQuantity), Number(p.MixtureRecipeQuantity));
                fields.Add(nameof(p.DensityMassPerVolume), Number(p.DensityMassPerVolume));
                fields.Add(nameof(p.DensityMassPerCount), Number(p.DensityMassPerCount));
                fields.Add(nameof(p.DensityVolumePerCount), Number(p.DensityVolumePerCount));
                Count(nameof(p.ProductRelations), "PRN", p.ProductRelations.Count);
                break;

            case IsoWorker w:
                fields.Add(nameof(w.Id), w.Id);
                fields.Add(nameof(w.LastName), w.LastName);
                fields.Add(nameof(w.FirstName), w.FirstName);
                fields.Add(nameof(w.Street), w.Street);
                fields.Add(nameof(w.POBox), w.POBox);
                fields.Add(nameof(w.PostalCode), w.PostalCode);
                fields.Add(nameof(w.City), w.City);
                fields.Add(nameof(w.State), w.State);
                fields.Add(nameof(w.Country), w.Country);
                fields.Add(nameof(w.Phone), w.Phone);
                fields.Add(nameof(w.Mobile), w.Mobile);
                fields.Add(nameof(w.LicenseNumber), w.LicenseNumber);
                fields.Add(nameof(w.EMail), w.EMail);
                break;

            // An element of a device, which the details show when it is chosen in the device's tree.
            case IsoDeviceElement e:
                fields.Add(nameof(e.Id), e.Id);
                fields.Add(nameof(e.ObjectId), Number<ushort>(e.ObjectId));
                fields.Add(nameof(e.Type), EnumText(e.Type));
                fields.Add(nameof(e.Designator), e.Designator);
                fields.Add(nameof(e.Number), Number<ushort>(e.Number));
                fields.Add(nameof(e.ParentObjectId), Number<ushort>(e.ParentObjectId));
                Count(nameof(e.ObjectReferences), "DOR", e.ObjectReferences.Count);
                break;

            // The root, whose values the details show while no element is chosen.
            case IsoTaskData r:
                fields.Add(nameof(r.VersionMajor), ((int)r.VersionMajor).ToString(CultureInfo.InvariantCulture));
                fields.Add(nameof(r.VersionMinor), r.VersionMinor.ToString(CultureInfo.InvariantCulture));
                fields.Add(nameof(r.ManagementSoftwareManufacturer), r.ManagementSoftwareManufacturer);
                fields.Add(nameof(r.ManagementSoftwareVersion), r.ManagementSoftwareVersion);
                fields.Add(nameof(r.TaskControllerManufacturer), r.TaskControllerManufacturer);
                fields.Add(nameof(r.TaskControllerVersion), r.TaskControllerVersion);
                fields.Add(nameof(r.DataTransferOrigin), EnumText(r.DataTransferOrigin));
                fields.Add(nameof(r.Language), r.Language);
                Count(nameof(r.AttachedFiles), "AFE", r.AttachedFiles.Count);
                Count(nameof(r.BaseStations), "BSN", r.BaseStations.Count);
                Count(nameof(r.CodedCommentGroups), "CCG", r.CodedCommentGroups.Count);
                Count(nameof(r.CodedComments), "CCT", r.CodedComments.Count);
                Count(nameof(r.ColourLegends), "CLD", r.ColourLegends.Count);
                Count(nameof(r.CulturalPractices), "CPC", r.CulturalPractices.Count);
                Count(nameof(r.CropTypes), "CTP", r.CropTypes.Count);
                Count(nameof(r.Customers), "CTR", r.Customers.Count);
                Count(nameof(r.Devices), "DVC", r.Devices.Count);
                Count(nameof(r.Farms), "FRM", r.Farms.Count);
                Count(nameof(r.OperationTechniques), "OTQ", r.OperationTechniques.Count);
                Count(nameof(r.Products), "PDT", r.Products.Count);
                Count(nameof(r.Partfields), "PFD", r.Partfields.Count);
                Count(nameof(r.ProductGroups), "PGP", r.ProductGroups.Count);
                Count(nameof(r.TaskControllerCapabilities), "TCC", r.TaskControllerCapabilities.Count);
                Count(nameof(r.Tasks), "TSK", r.Tasks.Count);
                Count(nameof(r.ValuePresentations), "VPN", r.ValuePresentations.Count);
                Count(nameof(r.Workers), "WKR", r.Workers.Count);
                break;

            default:
                throw new ArgumentException("The model tree does not show this kind of element.", nameof(element));
        }

        var unknownAttributes = element.GetUnknownAttributes()
            .Select(a => new KeyValuePair<string, string>(a.Key.ToString(), a.Value))
            .ToList();
        var unknownElements = element.GetUnknownElements().Select(e => e.ToString()).ToList();
        return new ModelDetails(
            element.ElementCode,
            Title(element),
            element is IsoTaskData ? null : set.GetExternalFile(element),
            fields.List,
            children,
            unknownAttributes,
            unknownElements,
            element is IsoTaskData or IsoDeviceElement
                ? []
                : [.. Groups(set).SelectMany(g => g.Elements).Where(e => References(e).Any(r => ReferenceEquals(r, element)))]);
    }

    // The elements a main element refers to, including through its allocations and treatment zones.
    private static IEnumerable<IsoElement> References(IsoElement element)
    {
        IEnumerable<IsoElement?> targets = element switch
        {
            IsoFarm f => [f.Customer?.Target],
            IsoPartfield p => [p.Customer?.Target, p.Farm?.Target, p.CropType?.Target, p.CropVariety?.Target, p.Field?.Target],
            IsoTask t =>
            [
                t.Customer?.Target, t.Farm?.Target, t.Partfield?.Target, t.ResponsibleWorker?.Target,
                .. t.WorkerAllocations.Select(a => a.Worker?.Target),
                .. t.DeviceAllocations.Select(a => a.Device?.Target),
                .. t.ProductAllocations.SelectMany(a => new[] { a.Product?.Target, a.ProductSubType?.Target }),
                .. t.Connections.SelectMany(c => new[] { c.FirstDevice?.Target, c.SecondDevice?.Target }),
                .. t.TreatmentZones.SelectMany(z => Flatten(z.ProcessDataVariables)).Select(v => v.Product?.Target),
            ],
            IsoProduct p => [p.ProductGroup?.Target, .. p.ProductRelations.Select(r => r.Product?.Target)],
            _ => [],
        };
        return targets.OfType<IsoElement>();
    }

    // Process data variables may nest, e.g. for the parts of a mixture.
    private static IEnumerable<IsoProcessDataVariable> Flatten(IEnumerable<IsoProcessDataVariable> variables) =>
        variables.SelectMany(v => Flatten(v.ProcessDataVariables).Prepend(v));

    private static string? Name(string? first, string? last) =>
        string.Join(" ", new[] { first, last }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string? Number<T>(T? value)
        where T : struct, IFormattable =>
        value?.ToString(null, CultureInfo.InvariantCulture);

    // A value the standard does not define is kept as a number (reported as ISOX1002).
    internal static string EnumText<T>(T value)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value.ToString() : $"{Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)} (not defined by the standard)";

    private sealed class Fields(IReadOnlyDictionary<string, ModelField> marks)
    {
        public List<ModelField> List { get; } = [];

        public void Add(string name, string? value)
        {
            if (Marked(name))
            {
                return;
            }

            if (value is null)
            {
                return;
            }

            // E.g. a required text without a value, which is read as empty (reported as ISOX1005).
            List.Add(new ModelField(name, value.Length == 0 ? "(empty)" : value));
        }

        public void Add(string name, IsoId? id)
        {
            if (Marked(name))
            {
                return;
            }

            if (id is { } value)
            {
                List.Add(new ModelField(name, value.ToString()));
            }
        }

        public void Add<T>(string name, Ref<T>? reference)
            where T : IsoElement
        {
            if (Marked(name) || reference is null)
            {
                return;
            }

            if (reference.Target is { } target)
            {
                List.Add(new ModelField(name, reference.ToString(), Shows(target) ? target : null));
            }
            else
            {
                List.Add(new ModelField(name, $"{reference} (not found)"));
            }
        }

        // A missing or unreadable value is shown as such instead of the default the model holds.
        private bool Marked(string name)
        {
            if (!marks.TryGetValue(name, out var mark))
            {
                return false;
            }

            List.Add(mark);
            return true;
        }
    }
}
