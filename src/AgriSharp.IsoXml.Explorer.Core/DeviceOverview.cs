using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A device as a reader would describe it, with the tasks that use it.</summary>
/// <param name="Device">The device.</param>
/// <param name="Title">Its name, or its ID if it has none.</param>
/// <param name="Id">Its ID, if it has one.</param>
/// <param name="SerialNumber">Its serial number, if stated.</param>
/// <param name="SoftwareVersion">Its software version, if stated.</param>
/// <param name="ClientName">
/// Its client NAME as the file writes it, sixteen hexadecimal digits, or what the diagnostics say about it, e.g. "missing".
/// </param>
/// <param name="Tasks">The tasks that allocate or connect it.</param>
/// <param name="Elements">How many device elements it has.</param>
/// <param name="ClientNameFields">
/// What its client NAME says, e.g. "manufacturer code 113, device class 0, function 132, identity number 695058";
/// <see langword="null"/> if it is missing or cannot be read.
/// </param>
public sealed record DeviceCard(
    IsoDevice Device,
    string Title,
    string? Id,
    string? SerialNumber,
    string? SoftwareVersion,
    string ClientName,
    IReadOnlyList<Named> Tasks,
    int Elements,
    string? ClientNameFields = null);

/// <summary>A device element as one line of its device's tree.</summary>
/// <param name="Element">The element.</param>
/// <param name="Depth">How deep it lies: 0 for a top-level element.</param>
/// <param name="Title">Its name, or a stand-in if it has none.</param>
/// <param name="Kind">Its type and number, e.g. "Section, number 3".</param>
/// <param name="Parent">The title of its parent element, or <see langword="null"/> for a top-level element.</param>
/// <param name="ProcessData">Its process data, one row each: name, DDI and the unit the device shows them in.</param>
/// <param name="Properties">Its properties, one row each: name, DDI and value in the device's unit.</param>
/// <param name="Type">Its type as text, e.g. "Section", or what the diagnostics say about it.</param>
/// <param name="Last">Whether it is the last of its parent's children, or the last top-level element.</param>
/// <param name="HasChildren">Whether elements lie below it.</param>
public sealed record DeviceElementLine(
    IsoDeviceElement Element,
    int Depth,
    string Title,
    string Kind,
    string? Parent,
    IReadOnlyList<DeviceValueLine> ProcessData,
    IReadOnlyList<DeviceValueLine> Properties,
    string Type,
    bool Last,
    bool HasChildren);

/// <summary>A process data or property of a device element as one row of its tree.</summary>
/// <param name="Name">Its designator, or a stand-in if it has none.</param>
/// <param name="Ddi">Its DDI, or <see langword="null"/> if it is missing or cannot be read.</param>
/// <param name="DdiProblem">What the diagnostics say about a DDI that is missing or cannot be read, e.g. "missing".</param>
/// <param name="Shown">
/// For a process data the unit the device shows its values in; for a property its value with that unit;
/// <see langword="null"/> if there is none to show.
/// </param>
/// <param name="Source">
/// Where <paramref name="Shown"/>'s unit and scale come from: the device's value presentation, the data dictionary, or
/// neither, so that values are raw.
/// </param>
/// <param name="Problem">What stands in the way, e.g. "its value presentation cannot be found" or "value missing".</param>
public sealed record DeviceValueLine(string Name, DdiLabel? Ddi, string? DdiProblem, string? Shown, ValueSource Source, string? Problem);

/// <summary>The element tree of a device as lines to read, with the links the tree could not follow.</summary>
/// <param name="Lines">The elements depth first: each followed by its children, in the device's order.</param>
/// <param name="BrokenLinks">The diagnostics shown for the links within the device that cannot be followed.</param>
/// <param name="Unfollowed">
/// How many links within the device the tree cannot follow, listed or not: a converted revision lists them only once it
/// is validated.
/// </param>
/// <param name="RootIsDevice">
/// Whether the tree has one top-level element and it is of type device: the element that stands for the device itself,
/// which the page can show as the device rather than as a line of its own.
/// </param>
public sealed record DeviceTreeView(IReadOnlyList<DeviceElementLine> Lines, IReadOnlyList<DiagnosticEntry> BrokenLinks, int Unfollowed, bool RootIsDevice = false);

/// <summary>A device element as a box of its device's structure, with the elements below it inside.</summary>
/// <param name="Title">Its name, or a stand-in if it has none.</param>
/// <param name="Type">Its type, e.g. a section.</param>
/// <param name="Kind">Its type as text, e.g. "Section".</param>
/// <param name="Children">The elements below it, in the device's order, as far as the picture shows them.</param>
/// <param name="Hidden">How many elements directly below it the picture leaves out.</param>
public sealed record DeviceBox(string Title, IsoDeviceElementType Type, string Kind, IReadOnlyList<DeviceBox> Children, int Hidden);

/// <summary>The element structure of a device as boxes, as far as a small picture shows it.</summary>
/// <param name="Roots">The top-level elements, usually the device element of type device.</param>
/// <param name="Left">How many elements the picture leaves out, being too many or too deep.</param>
public sealed record DeviceStructure(IReadOnlyList<DeviceBox> Roots, int Left);

/// <summary>The devices of a set, described for reading rather than as elements.</summary>
public static class DeviceOverview
{
    /// <summary>The devices, in the order of the set, each with the tasks that use it.</summary>
    /// <param name="set">The set.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set: values they report as missing or unreadable are described as such, not as the
    /// default the model holds.
    /// </param>
    public static IReadOnlyList<DeviceCard> Devices(TaskDataSet set, IEnumerable<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        var marks = ValueMarks.From(diagnostics);

        // Once for all devices: a large set may have thousands of tasks.
        var tasks = new Dictionary<IsoDevice, List<IsoTask>>(ReferenceEqualityComparer.Instance);
        foreach (var task in set.TaskData.Tasks)
        {
            foreach (var device in Uses(task))
            {
                if (!tasks.TryGetValue(device, out var list))
                {
                    tasks[device] = list = [];
                }

                list.Add(task);
            }
        }

        return [.. set.TaskData.Devices.Select(d => Card(d, tasks.TryGetValue(d, out var list) ? list : [], marks))];
    }

    /// <summary>One device of the set, as <see cref="Devices"/> describes it.</summary>
    /// <param name="set">The set.</param>
    /// <param name="device">The device.</param>
    /// <param name="diagnostics">The diagnostics shown for the set (see <see cref="Devices"/>).</param>
    public static DeviceCard Device(TaskDataSet set, IsoDevice device, IEnumerable<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(device);
        var tasks = set.TaskData.Tasks.Where(t => Uses(t).Contains(device));
        return Card(device, [.. tasks], ValueMarks.From(diagnostics));
    }

    // The devices a task allocates or connects, each once.
    private static HashSet<IsoDevice> Uses(IsoTask task)
    {
        var used = new HashSet<IsoDevice>(ReferenceEqualityComparer.Instance);
        used.UnionWith(task.DeviceAllocations.Select(a => a.Device?.Target)
            .Concat(task.Connections.SelectMany(c => new[] { c.FirstDevice?.Target, c.SecondDevice?.Target }))
            .OfType<IsoDevice>());
        return used;
    }

    private static DeviceCard Card(IsoDevice device, IReadOnlyList<IsoTask> tasks, ValueMarks marks) => new(
        device,
        ModelTree.Name(device),
        device.Id?.ToString(),
        Stated(device.SerialNumber),
        Stated(device.SoftwareVersion),
        marks.Of(device, nameof(device.ClientName)) is { } mark ? ValueMarks.Describe(mark) : device.ClientName.ToString(),
        [.. tasks.Select(t => new Named(ModelTree.Name(t), t))],
        device.Elements.Count,
        marks.Of(device, nameof(device.ClientName)) is null ? Fields(device.ClientName) : null);

    // The fields of a NAME as the library decodes them; their positions come from implementations (see IsoName).
    private static string Fields(IsoName name) => string.Create(
        CultureInfo.InvariantCulture,
        $"manufacturer code {name.ManufacturerCode}, device class {name.DeviceClass}, function {name.Function}, identity number {name.IdentityNumber}");

    /// <summary>
    /// The element tree of a device, built by the library: each element with its process data and properties. Build it
    /// when it is shown; a device may have hundreds of elements.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set: values they report as missing or unreadable are described as such, not as the
    /// default the model holds, and the links within the device they report as broken are listed with the tree. Without
    /// them, no link is listed.
    /// </param>
    /// <param name="names">The data dictionary the user loaded, if any: DDI names, and units where the device states none.</param>
    public static DeviceTreeView Tree(IsoDevice device, IReadOnlyList<DiagnosticEntry>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        diagnostics ??= [];
        var marks = new Context(ValueMarks.From(diagnostics.Select(d => d.Diagnostic)), names, device);
        var tree = device.GetElementTree();
        var lines = new List<DeviceElementLine>(tree.Elements.Count);

        // Depth first without recursion: the parent object IDs of a file may chain thousands of elements.
        var pending = new Stack<(DeviceElementNode Node, int Depth, bool Last)>();
        for (var i = tree.Roots.Count - 1; i >= 0; i--)
        {
            pending.Push((tree.Roots[i], 0, i == tree.Roots.Count - 1));
        }

        while (pending.Count > 0)
        {
            var (node, depth, last) = pending.Pop();
            lines.Add(Line(node, depth, last, marks));
            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                pending.Push((node.Children[i], depth + 1, i == node.Children.Count - 1));
            }
        }

        // Loading and validation report the links the tree cannot follow with the descriptor and element the tree
        // gives, located in the device's file.
        var broken = tree.Diagnostics.Select(d => (d.Descriptor, d.Element)).ToHashSet();
        return new DeviceTreeView(
            lines,
            [.. diagnostics.Where(d => broken.Contains((d.Diagnostic.Descriptor, d.Diagnostic.Element)))],
            tree.Diagnostics.Count,
            tree.Roots is [{ Element.Type: IsoDeviceElementType.Device } root] && marks.Of(root.Element, nameof(root.Element.Type)) is null);
    }

    /// <summary>
    /// The element structure of a device, built by the library, as nested boxes: at most <paramref name="most"/>
    /// elements, <paramref name="deepest"/> levels deep.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="most">The most elements the boxes show.</param>
    /// <param name="deepest">The most levels the boxes show.</param>
    public static DeviceStructure Structure(IsoDevice device, int most = 120, int deepest = 6)
    {
        ArgumentNullException.ThrowIfNull(device);
        var tree = device.GetElementTree();
        var shown = 0;
        var roots = Boxes(tree.Roots, 0);
        return new DeviceStructure(roots, tree.Elements.Count - shown);

        // The cap on depth also bounds the recursion: a file's parent IDs may chain thousands of elements.
        List<DeviceBox> Boxes(IReadOnlyList<DeviceElementNode> nodes, int depth)
        {
            var boxes = new List<DeviceBox>();
            foreach (var node in nodes)
            {
                if (shown == most || depth == deepest)
                {
                    break;
                }

                shown++;
                var children = Boxes(node.Children, depth + 1);
                boxes.Add(new DeviceBox(
                    ElementTitle(node.Element), node.Element.Type, ModelTree.EnumText(node.Element.Type), children, node.Children.Count - children.Count));
            }

            return boxes;
        }
    }

    // What every line of a tree is described with.
    private sealed record Context(ValueMarks Marks, IDdiDictionary? Names, IsoDevice Device)
    {
        public ModelField? Of(IsoElement element, string field) => Marks.Of(element, field);
    }

    private static DeviceElementLine Line(DeviceElementNode node, int depth, bool last, Context marks)
    {
        var element = node.Element;
        var type = marks.Of(element, nameof(element.Type)) is { } typeMark
            ? $"Type {ValueMarks.Describe(typeMark)}"
            : ModelTree.EnumText(element.Type);
        var number = marks.Of(element, nameof(element.Number)) is { } numberMark
            ? $"number {ValueMarks.Describe(numberMark)}"
            : string.Create(CultureInfo.InvariantCulture, $"number {element.Number}");
        return new DeviceElementLine(
            element,
            depth,
            ElementTitle(element),
            $"{type}, {number}",
            node.Parent is { } parent ? ElementTitle(parent.Element) : null,
            [.. node.ProcessData.Select(d => ProcessData(d, marks))],
            [.. node.Properties.Select(p => Property(p, marks))],
            type,
            last,
            node.Children.Count > 0);
    }

    private static string ElementTitle(IsoDeviceElement element) =>
        Stated(element.Designator) ?? element.Id?.ToString() ?? ModelTree.Unnamed("Device element");

    // A process data has no value of its own; a TimeLog records its values. Its unit is the one the device shows them in,
    // or, where the device gives no value presentation, the data dictionary's, if the DDI can be read.
    private static DeviceValueLine ProcessData(DeviceProcessDataNode node, Context marks)
    {
        var data = node.ProcessData;
        var (label, problem) = Ddi(data, data.Ddi, marks);
        var presentation = node.ValuePresentation;
        // As values are shown elsewhere: by a usable presentation, else by the dictionary, else raw.
        var scale = ValueScale.Of(presentation, label?.Ddi, marks.Names, marks.Device);
        // A value presentation the device names but that cannot be found is listed with the broken links.
        var missing = data.ValuePresentationObjectId is not null && presentation is null ? "its value presentation cannot be found" : null;
        return new DeviceValueLine(Stated(data.Designator) ?? ModelTree.Unnamed("Process data"), label, problem, scale.Unit, scale.Source, missing);
    }

    private static DeviceValueLine Property(DevicePropertyNode node, Context marks)
    {
        var property = node.Property;
        var (label, problem) = Ddi(property, property.Ddi, marks);
        var name = Stated(property.Designator) ?? ModelTree.Unnamed("Property");
        // A DDI that cannot be read is not looked up in the dictionary.
        var scale = ValueScale.Of(node.ValuePresentation, label?.Ddi, marks.Names, marks.Device);
        if (marks.Of(property, nameof(property.Value)) is { } mark)
        {
            return new DeviceValueLine(name, label, problem, null, scale.Source, $"value {ValueMarks.Describe(mark)}");
        }

        return new DeviceValueLine(name, label, problem, scale.Text(property.Value), scale.Source, null);
    }

    // A DDI that is missing or cannot be read holds 0, which is a DDI of its own.
    private static (DdiLabel? Label, string? Problem) Ddi(IsoElement owner, IsoDdi ddi, Context marks) =>
        marks.Of(owner, "Ddi") is { } mark ? (null, ValueMarks.Describe(mark)) : (ValueText.Label(ddi, marks.Names, marks.Device), null);

    private static string? Stated(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
