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
public sealed record ModelField(string Name, string Value, IsoElement? Target = null, ValueProblem Problem = ValueProblem.None)
{
    /// <summary>Whether the value refers to another element, stated or not.</summary>
    public bool IsReference { get; init; }

    /// <summary>For a stated reference: the ID it states, e.g. <c>CTP1</c>, whether or not the element is found.</summary>
    public string? ReferenceId { get; init; }

    /// <summary>
    /// For a reference to an element that is found: that element, of any kind; <see cref="Target"/> only if the tree
    /// shows it.
    /// </summary>
    public IsoElement? Referenced { get; init; }

    /// <summary>
    /// Whether the file states the value. One it leaves out is listed too, with an empty <see cref="Value"/>, so that a
    /// reader sees what the element could hold.
    /// </summary>
    public bool IsStated { get; init; } = true;

    /// <summary>What the value says, read for a person, e.g. the fields of a client NAME; shown below it.</summary>
    public string? Note { get; init; }
}

/// <summary>A list of child elements of one kind, possibly empty.</summary>
/// <param name="Name">The library's property name, e.g. <c>TreatmentZones</c>.</param>
/// <param name="Code">The element code of the children, e.g. <c>TZN</c>.</param>
/// <param name="Elements">The children, in the order of the file.</param>
public sealed record ModelChildren(string Name, string Code, IReadOnlyList<IsoElement> Elements)
{
    /// <summary>How many there are.</summary>
    public int Count => Elements.Count;
}

/// <summary>One child element as a list shows it.</summary>
/// <param name="Label">What identifies it, e.g. "1 · Default zone", or its code and position, e.g. "TZN #2".</param>
/// <param name="Target">The element the tree shows that it is or names, e.g. the worker of an allocation, if any.</param>
public sealed record ModelChild(string Label, IsoElement? Target);

/// <summary>What the model tree shows of one element.</summary>
/// <param name="Code">The element code.</param>
/// <param name="Title">The ID and name, as in the list of elements.</param>
/// <param name="File">The external file the element is saved in, e.g. <c>PFD00001</c>, or <see langword="null"/>.</param>
/// <param name="Fields">
/// The values the element's kind has, in the order of the standard's attributes: those the file states, those the
/// diagnostics report as missing or unreadable, and those the file leaves out (not <see cref="ModelField.IsStated"/>).
/// </param>
/// <param name="Children">The child lists the element's kind has, the empty ones too.</param>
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

    /// <summary>The element's name, or <see langword="null"/> if it has none, e.g. a value presentation.</summary>
    public static string? NameOf(IsoElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var name = NameOrNull(element);
        return string.IsNullOrWhiteSpace(name) ? null : name;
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
        // Each kind of child element the element's kind has, the empty ones too.
        void List(string name, string code, IReadOnlyList<IsoElement> list) => children.Add(new(name, code, list));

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
                List(nameof(p.Polygons), "PLN", p.Polygons);
                List(nameof(p.LineStrings), "LSG", p.LineStrings);
                List(nameof(p.Points), "PNT", p.Points);
                List(nameof(p.GuidanceGroups), "GGP", p.GuidanceGroups);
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
                List(nameof(t.TreatmentZones), "TZN", t.TreatmentZones);
                List(nameof(t.Times), "TIM", t.Times);
                List(nameof(t.OperationTechniquePractices), "OTP", t.OperationTechniquePractices);
                List(nameof(t.WorkerAllocations), "WAN", t.WorkerAllocations);
                List(nameof(t.DeviceAllocations), "DAN", t.DeviceAllocations);
                List(nameof(t.Connections), "CNN", t.Connections);
                List(nameof(t.ProductAllocations), "PAN", t.ProductAllocations);
                List(nameof(t.DataLogTriggers), "DLT", t.DataLogTriggers);
                List(nameof(t.CommentAllocations), "CAN", t.CommentAllocations);
                List(nameof(t.TimeLogs), "TLG", t.TimeLogs);
                List(nameof(t.Grids), "GRD", t.Grids);
                List(nameof(t.ControlAssignments), "CAT", t.ControlAssignments);
                List(nameof(t.GuidanceAllocations), "GAN", t.GuidanceAllocations);
                break;

            case IsoDevice d:
                fields.Add(nameof(d.Id), d.Id);
                fields.Add(nameof(d.Designator), d.Designator);
                fields.Add(nameof(d.SoftwareVersion), d.SoftwareVersion);
                fields.Add(nameof(d.ClientName), d.ClientName.ToString());
                fields.Note(nameof(d.ClientName), NameFields(d.ClientName));
                fields.Add(nameof(d.SerialNumber), d.SerialNumber);
                fields.Add(nameof(d.StructureLabel), d.StructureLabel.ToString());
                fields.Add(nameof(d.LocalizationLabel), d.LocalizationLabel.ToString());
                List(nameof(d.Elements), "DET", d.Elements);
                List(nameof(d.Properties), "DPT", d.Properties);
                List(nameof(d.ProcessData), "DPD", d.ProcessData);
                List(nameof(d.ValuePresentations), "DVP", d.ValuePresentations);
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
                List(nameof(p.ProductRelations), "PRN", p.ProductRelations);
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
                List(nameof(e.ObjectReferences), "DOR", e.ObjectReferences);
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
                List(nameof(r.AttachedFiles), "AFE", r.AttachedFiles);
                List(nameof(r.BaseStations), "BSN", r.BaseStations);
                List(nameof(r.CodedCommentGroups), "CCG", r.CodedCommentGroups);
                List(nameof(r.CodedComments), "CCT", r.CodedComments);
                List(nameof(r.ColourLegends), "CLD", r.ColourLegends);
                List(nameof(r.CulturalPractices), "CPC", r.CulturalPractices);
                List(nameof(r.CropTypes), "CTP", r.CropTypes);
                List(nameof(r.Customers), "CTR", r.Customers);
                List(nameof(r.Devices), "DVC", r.Devices);
                List(nameof(r.Farms), "FRM", r.Farms);
                List(nameof(r.OperationTechniques), "OTQ", r.OperationTechniques);
                List(nameof(r.Products), "PDT", r.Products);
                List(nameof(r.Partfields), "PFD", r.Partfields);
                List(nameof(r.ProductGroups), "PGP", r.ProductGroups);
                List(nameof(r.TaskControllerCapabilities), "TCC", r.TaskControllerCapabilities);
                List(nameof(r.Tasks), "TSK", r.Tasks);
                List(nameof(r.ValuePresentations), "VPN", r.ValuePresentations);
                List(nameof(r.Workers), "WKR", r.Workers);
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

    /// <summary>
    /// What a list of child elements shows of one: its ID and name if it has them, else what identifies it within its
    /// kind (a zone's code, a time's start, an allocation's element, a file's name), else its code and position.
    /// </summary>
    /// <param name="child">A child element.</param>
    /// <param name="index">Its position in its list, counted from 0.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set. A value they report as missing or unreadable is not used, as the model holds
    /// a default in its place, e.g. a time's start of 0001-01-01.
    /// </param>
    public static ModelChild Child(IsoElement child, int index, IEnumerable<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (Shows(child))
        {
            return new(Title(child), child);
        }

        var marks = ValueMarks.From(diagnostics?.Where(d => ReferenceEquals(d.Element, child))).Of(child);
        bool Read(string property) => !marks.ContainsKey(property);
        var (label, target) = child switch
        {
            IsoTreatmentZone z when Read(nameof(z.Code)) => (Joined(Number<byte>(z.Code), z.Designator), null),
            IsoTime t when Read(nameof(t.Start)) => (t.Stop is { } stop ? $"{TaskOverview.Format(t.Start)} – {TaskOverview.Format(stop)}" : TaskOverview.Format(t.Start), null),
            IsoWorkerAllocation w => Named(w.Worker),
            IsoDeviceAllocation d => Named(d.Device),
            IsoProductAllocation p => Named(p.Product),
            IsoProductRelation r => Named(r.Product),
            IsoGuidanceAllocation g => Named(g.GuidanceGroup),
            IsoCommentAllocation c => c.CodedComment is { } comment ? Named(comment) : (c.FreeText, null),
            IsoOperationTechniquePractice o => o.CulturalPractice is { } practice ? Named(practice) : Named(o.OperationTechnique),
            IsoConnection c when c.FirstDevice is { } first && c.SecondDevice is { } second =>
                ($"{Named(first).Label} – {Named(second).Label}", null),
            IsoTimeLog l => (l.FileName, null),
            IsoGrid g => (g.FileName, null),
            IsoAttachedFile a => (a.FileNameWithExtension, null),
            IsoDeviceProcessData d when Read(nameof(d.ObjectId)) && Read(nameof(d.Ddi)) => (Joined(Number<ushort>(d.ObjectId), d.Designator ?? Ddi(d.Ddi)), null),
            IsoDeviceProperty d when Read(nameof(d.ObjectId)) && Read(nameof(d.Ddi)) => (Joined(Number<ushort>(d.ObjectId), d.Designator ?? Ddi(d.Ddi)), null),
            IsoDeviceValuePresentation v when Read(nameof(v.ObjectId)) => (Joined(Number<ushort>(v.ObjectId), v.UnitDesignator), null),
            IsoDataLogTrigger t when Read(nameof(t.Ddi)) => (Ddi(t.Ddi), null),
            IsoControlAssignment a when Read(nameof(a.Ddi)) => (Ddi(a.Ddi), null),
            _ => (TitleOrNull(child), (IsoElement?)null),
        };
        return new(string.IsNullOrWhiteSpace(label) ? $"{child.ElementCode} #{index + 1}" : label, target);
    }

    // The element a reference names: its ID and name, and itself if the tree shows it.
    private static (string? Label, IsoElement? Target) Named<T>(Ref<T>? reference)
        where T : IsoElement =>
        reference switch
        {
            null => (null, null),
            { Target: { } target } => (TitleOrNull(target) ?? reference.ToString(), Shows(target) ? target : null),
            _ => ($"{reference} (not found)", null),
        };

    // The ID and name, either of them alone if the other is not stated (a list of children has no "(no ID)").
    private static string? TitleOrNull(IsoElement element) =>
        Joined(Id(element), string.IsNullOrWhiteSpace(NameOrNull(element)) ? null : NameOrNull(element));

    // As prose names a DDI, in decimal like the dictionary.
    private static string Ddi(IsoDdi ddi) => $"DDI {ddi.Value.ToString(CultureInfo.InvariantCulture)}";

    private static string? Joined(string? first, string? second) =>
        string.IsNullOrWhiteSpace(second) ? first : first is null ? second : $"{first} · {second}";

    private static string? Name(string? first, string? last) =>
        string.Join(" ", new[] { first, last }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string? Number<T>(T? value)
        where T : struct, IFormattable =>
        value?.ToString(null, CultureInfo.InvariantCulture);

    // A value the standard does not define is kept as a number (reported as ISOX1002).
    internal static string EnumText<T>(T value)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value.ToString() : $"{Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)} (not defined by the standard)";

    // The fields of a NAME as the library decodes them; their positions come from implementations (see IsoName).
    private static string NameFields(IsoName name) => string.Create(
        CultureInfo.InvariantCulture,
        $"manufacturer code {name.ManufacturerCode}, device class {name.DeviceClass}, function {name.Function}, identity number {name.IdentityNumber}");

    private sealed class Fields(IReadOnlyDictionary<string, ModelField> marks)
    {
        public List<ModelField> List { get; } = [];

        // A note for the value just added, unless the diagnostics marked it: a missing or unreadable value says nothing.
        public void Note(string name, string note)
        {
            if (List is [.., { Problem: ValueProblem.None, IsStated: true } last] && last.Name == name)
            {
                List[^1] = last with { Note = note };
            }
        }

        public void Add(string name, string? value)
        {
            if (Marked(name))
            {
                return;
            }

            if (value is null)
            {
                List.Add(new ModelField(name, "") { IsStated = false });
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

            List.Add(id is { } value ? new ModelField(name, value.ToString()) : new ModelField(name, "") { IsStated = false });
        }

        public void Add<T>(string name, Ref<T>? reference)
            where T : IsoElement
        {
            if (Marked(name))
            {
                List[^1] = List[^1] with { IsReference = true };
                return;
            }

            var field = reference switch
            {
                null => new ModelField(name, "") { IsStated = false },
                { Target: { } target } => new ModelField(name, reference.ToString(), Shows(target) ? target : null) { Referenced = target },
                _ => new ModelField(name, $"{reference} (not found)"),
            };
            List.Add(field with { IsReference = true, ReferenceId = reference?.ToString() });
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
