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
/// <param name="Tasks">The tasks that allocate or connect it.</param>
/// <param name="Elements">How many device elements it has.</param>
public sealed record DeviceCard(
    IsoDevice Device,
    string Title,
    string? Id,
    string? SerialNumber,
    string? SoftwareVersion,
    IReadOnlyList<Named> Tasks,
    int Elements);

/// <summary>A line of a summary, e.g. "6 sections, 1 bin", with more muted below it, e.g. "9 elements in all".</summary>
public sealed record SummaryLine(string Text, string? Note);

/// <summary>A device at a glance, for its details: a line per subject, each only if the file says something.</summary>
/// <param name="Machine">What tells the machine apart: its serial number, its software version below.</param>
/// <param name="Elements">Its working parts by type, e.g. "6 sections, 1 bin"; the other elements and the total below.</param>
/// <param name="Records">Its process data and properties; below, how many it logs by default.</param>
/// <param name="Tasks">The tasks to show that use it, each with its status and the day its work began.</param>
public sealed record DeviceSummary(
    SummaryLine? Machine,
    SummaryLine? Elements,
    SummaryLine? Records,
    IReadOnlyList<(TaskCard Card, string Note)> Tasks);

/// <summary>A device element as one line of its device's tree.</summary>
/// <param name="Element">The element.</param>
/// <param name="Depth">How deep it lies: 0 for a top-level element.</param>
/// <param name="Title">Its name, or a stand-in if it has none.</param>
/// <param name="Parent">Its parent element, or <see langword="null"/> for a top-level element.</param>
/// <param name="ProcessData">Its process data, one row each: name, DDI and the unit the device shows them in.</param>
/// <param name="Properties">Its properties, one row each: name, DDI and value in the device's unit.</param>
/// <param name="Type">Its type as text, e.g. "Section", or what the diagnostics say about it.</param>
/// <param name="Last">Whether it is the last of its parent's children, or the last top-level element.</param>
/// <param name="HasChildren">Whether elements lie below it.</param>
/// <param name="Within">Its path below the device, e.g. <c>DET[2]</c>: what a choice of it leads to.</param>
/// <param name="Number">Its element number, e.g. "3", or what the diagnostics say about it, e.g. "missing".</param>
public sealed record DeviceElementLine(
    IsoDeviceElement Element,
    int Depth,
    string Title,
    DeviceElementLink? Parent,
    IReadOnlyList<DeviceValueLine> ProcessData,
    IReadOnlyList<DeviceValueLine> Properties,
    string Type,
    bool Last,
    bool HasChildren,
    string Within,
    string Number)
{
    /// <summary>Its type and number, e.g. "Section, number 3".</summary>
    public string Kind => $"{Type}, number {Number}";
}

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
/// <param name="Varies">
/// Whether it stands for the values of several elements (see <see cref="DeviceElementGroup"/>) that are not all the same,
/// so that <paramref name="Shown"/> is <see langword="null"/>; their names and problems are the same.
/// </param>
public sealed record DeviceValueLine(string Name, DdiLabel? Ddi, string? DdiProblem, string? Shown, ValueSource Source, string? Problem, bool Varies = false);

/// <summary>
/// A run of elements next to each other in the tree that are alike: of the same type, with the same parent, without
/// children, and with process data and properties of the same names and DDIs, which can be read, and the same problems,
/// e.g. the 48 sections of a boom.
/// </summary>
/// <param name="First">The place in <see cref="DeviceTreeView.Lines"/> of the first element.</param>
/// <param name="Count">How many elements the run holds, at least <see cref="DeviceOverview.FewestGrouped"/>.</param>
/// <param name="Title">
/// The first and the last element's titles, e.g. "Section 1 – Section 48", or the title once if they are the same.
/// </param>
/// <param name="ProcessData">
/// The process data they have in common, one row each, marked as varying where they differ, e.g. in their units.
/// </param>
/// <param name="Properties">Their properties, one row each, marked as varying where their values differ.</param>
public sealed record DeviceElementGroup(
    int First,
    int Count,
    string Title,
    IReadOnlyList<DeviceValueLine> ProcessData,
    IReadOnlyList<DeviceValueLine> Properties);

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
/// <param name="Groups">The runs of alike elements, in the order of their lines, which <see cref="Rows"/> shows as one.</param>
public sealed record DeviceTreeView(
    IReadOnlyList<DeviceElementLine> Lines,
    IReadOnlyList<DiagnosticEntry> BrokenLinks,
    int Unfollowed,
    bool RootIsDevice,
    IReadOnlyList<DeviceElementGroup> Groups)
{
    /// <summary>
    /// The rows the tree is drawn as: each element below the one that stands for the device, if one; a run of alike
    /// elements as one row, followed a level deeper by its elements while it is open.
    /// </summary>
    /// <param name="opened">
    /// Whether the user opened (<see langword="true"/>) or closed (<see langword="false"/>) the run that starts at the
    /// element of this path, or <see langword="null"/> if neither: a run is then open if it holds the chosen element.
    /// </param>
    /// <param name="chosen">The path below the device of the chosen element, or of something in it, if one.</param>
    public IReadOnlyList<DeviceTreeRow> Rows(Func<string, bool?> opened, string? chosen)
    {
        ArgumentNullException.ThrowIfNull(opened);
        var chosenWithin = DeviceOverview.ElementPath(chosen);
        var first = RootIsDevice ? 1 : 0;
        var groups = Groups.ToDictionary(g => g.First);
        var rows = new List<DeviceTreeRow>();
        // Whether a line goes on below each level of a row's ancestors.
        var rails = new List<bool>();
        void Add(DeviceElementLine line, DeviceElementGroup? group, int depth, bool last, bool open, bool chosenHere)
        {
            if (rails.Count > depth)
            {
                rails.RemoveRange(depth, rails.Count - depth);
            }

            rows.Add(new DeviceTreeRow(line, group, depth, last, open, chosenHere, [.. rails]));
            rails.Add(!last);
        }

        for (var place = first; place < Lines.Count; place++)
        {
            var line = Lines[place];
            var depth = line.Depth - first;
            if (!groups.TryGetValue(place, out var group))
            {
                Add(line, null, depth, line.Last, false, line.Within == chosenWithin);
                continue;
            }

            var members = Lines.Skip(place).Take(group.Count).ToList();
            var holdsChosen = chosenWithin is not null && members.Any(l => l.Within == chosenWithin);
            var open = opened(line.Within) ?? holdsChosen;
            Add(line, group, depth, members[^1].Last, open, !open && holdsChosen);
            if (open)
            {
                for (var member = 0; member < members.Count; member++)
                {
                    Add(members[member], null, depth + 1, member == members.Count - 1, false, members[member].Within == chosenWithin);
                }
            }

            place += group.Count - 1;
        }

        return rows;
    }
}

/// <summary>One row of a device's tree as drawn.</summary>
/// <param name="Line">The element, or the first of the run the row stands for.</param>
/// <param name="Group">The run of alike elements the row stands for, if one.</param>
/// <param name="Depth">How deep the row lies: 0 at the top of the drawn tree.</param>
/// <param name="Last">Whether it is the last row of its level below its parent: its branch ends there.</param>
/// <param name="Open">Whether the run it stands for is open, its elements following.</param>
/// <param name="Chosen">Whether it is the chosen element, or a closed run holding it.</param>
/// <param name="Rails">For each level above it, whether a line goes on beside it to a later row of that level.</param>
public sealed record DeviceTreeRow(
    DeviceElementLine Line,
    DeviceElementGroup? Group,
    int Depth,
    bool Last,
    bool Open,
    bool Chosen,
    IReadOnlyList<bool> Rails);

/// <summary>A device element as a box of its device's structure, with the elements below it inside.</summary>
/// <param name="Title">Its name, or a stand-in if it has none.</param>
/// <param name="Type">Its type, e.g. a section.</param>
/// <param name="Kind">Its type as text, e.g. "Section".</param>
/// <param name="Children">The elements below it, in the device's order, as far as the picture shows them.</param>
/// <param name="Hidden">How many elements directly below it the picture leaves out.</param>
public sealed record DeviceBox(string Title, IsoDeviceElementType Type, string Kind, IReadOnlyList<DeviceBox> Children, int Hidden);

/// <summary>One element of a device, chosen in its tree, with what lies around it.</summary>
/// <param name="Line">The element as its line in the tree reads, with its process data and properties.</param>
/// <param name="Parent">
/// The element it lies in, or <see langword="null"/> if it is at the top of the device or lies in the element that stands
/// for the device (see <see cref="DeviceTreeView.RootIsDevice"/>).
/// </param>
/// <param name="Children">The elements that lie in it, in the device's order.</param>
/// <param name="Objects">
/// The process data and properties it refers to: they lie in the device, not in the element, so that problems about them
/// are found by these.
/// </param>
/// <param name="StandsForDevice">
/// Whether it is the element that stands for the device itself (see <see cref="DeviceTreeView.RootIsDevice"/>), which
/// the page shows as the device.
/// </param>
public sealed record DeviceElementView(
    DeviceElementLine Line,
    DeviceElementLink? Parent,
    IReadOnlyList<DeviceElementLink> Children,
    IReadOnlyList<IsoElement> Objects,
    bool StandsForDevice)
{
    /// <summary>
    /// Whether a diagnostic is about the element: about it or something inside it, or about a process data or property it
    /// refers to.
    /// </summary>
    public bool Holds(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        for (var at = diagnostic.Element; at is not null; at = at.Parent)
        {
            if (ReferenceEquals(at, Line.Element))
            {
                return true;
            }
        }

        return diagnostic.Element is { } about && Objects.Contains(about, ReferenceEqualityComparer.Instance);
    }
}

/// <summary>Another element of the same device, to go to.</summary>
/// <param name="Title">Its name, as in the tree.</param>
/// <param name="Type">Its type as text, e.g. "Section".</param>
/// <param name="Within">Its path below the device, e.g. <c>DET[2]</c>.</param>
public sealed record DeviceElementLink(string Title, string Type, string Within);

/// <summary>The element structure of a device as boxes, as far as a small picture shows it.</summary>
/// <param name="Roots">The top-level elements, usually the device element of type device.</param>
/// <param name="Left">How many elements the picture leaves out, being too many or too deep.</param>
public sealed record DeviceStructure(IReadOnlyList<DeviceBox> Roots, int Left);

/// <summary>The devices of a set, described for reading rather than as elements.</summary>
public static class DeviceOverview
{
    /// <summary>The devices, in the order of the set, each with the tasks that use it.</summary>
    /// <param name="set">The set.</param>
    public static IReadOnlyList<DeviceCard> Devices(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);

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

        return [.. set.TaskData.Devices.Select(d => Card(d, tasks.TryGetValue(d, out var list) ? list : []))];
    }

    /// <summary>One device of the set, as <see cref="Devices"/> describes it.</summary>
    /// <param name="set">The set.</param>
    /// <param name="device">The device.</param>
    public static DeviceCard Device(TaskDataSet set, IsoDevice device)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(device);
        var tasks = set.TaskData.Tasks.Where(t => Uses(t).Contains(device));
        return Card(device, [.. tasks]);
    }

    /// <summary>A device at a glance, from its card and the cards of the tasks to show.</summary>
    /// <param name="set">The set.</param>
    /// <param name="card">The device, as <see cref="Device"/> gives it.</param>
    /// <param name="tasks">The cards of the tasks to show, as <see cref="TaskOverview.Cards"/> gives them.</param>
    public static DeviceSummary Summary(TaskDataSet set, DeviceCard card, IEnumerable<TaskCard> tasks)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(tasks);
        var device = card.Device;
        return new DeviceSummary(
            Line(card.SerialNumber is { } serial ? $"Serial number {serial}" : null, card.SoftwareVersion is { } software ? $"software {software}" : null),
            ElementsOf(device),
            RecordsOf(device),
            TaskOverview.Noted(set, tasks));
    }

    // A line from its two parts; with only the second, that one leads.
    private static SummaryLine? Line(string? text, string? more) =>
        text is not null ? new SummaryLine(text, more)
        : more is not null ? new SummaryLine(char.ToUpperInvariant(more[0]) + more[1..], null)
        : null;

    // The parts that work, e.g. sections, first; what holds or links them, e.g. functions or connectors, below with the
    // total. The device element itself, the root, is not counted by type.
    private static SummaryLine? ElementsOf(IsoDevice device)
    {
        if (device.Elements.Count == 0)
        {
            return null;
        }

        var types = device.Elements.Where(e => e.Type != IsoDeviceElementType.Device).GroupBy(e => e.Type)
            .OrderBy(g => Enum.IsDefined(g.Key) ? 0 : 1).ThenBy(g => Order(g.Key)).ToList();
        bool Working(IsoDeviceElementType type) => type is IsoDeviceElementType.Section or IsoDeviceElementType.Bin or IsoDeviceElementType.Unit;
        var working = string.Join(", ", types.Where(g => Working(g.Key)).Select(g => ElementCount(g.Key, g.Count())));
        var others = string.Join(", ", types.Where(g => !Working(g.Key)).Select(g => ElementCount(g.Key, g.Count())));
        var total = Counts.Of(device.Elements.Count, "element in all", "elements in all");
        var more = others.Length > 0 ? $"{others}; {total}" : total;
        return working.Length > 0 ? new SummaryLine(working, more) : new SummaryLine(others.Length > 0 ? others : total, others.Length > 0 ? total : null);
    }

    // Sections first, as they are what a summary of an implement is mostly about.
    private static int Order(IsoDeviceElementType type) => type switch
    {
        IsoDeviceElementType.Section => 0,
        IsoDeviceElementType.Bin => 1,
        IsoDeviceElementType.Unit => 2,
        IsoDeviceElementType.Function => 3,
        IsoDeviceElementType.Connector => 4,
        IsoDeviceElementType.Navigation => 5,
        _ => 6,
    };

    private static string ElementCount(IsoDeviceElementType type, int count) => type switch
    {
        IsoDeviceElementType.Section => Counts.Of(count, "section", "sections"),
        IsoDeviceElementType.Bin => Counts.Of(count, "bin", "bins"),
        IsoDeviceElementType.Unit => Counts.Of(count, "unit", "units"),
        IsoDeviceElementType.Function => Counts.Of(count, "function", "functions"),
        IsoDeviceElementType.Connector => Counts.Of(count, "connector", "connectors"),
        IsoDeviceElementType.Navigation => Counts.Of(count, "navigation element", "navigation elements"),
        _ => Counts.Of(count, $"element of type {(byte)type}", $"elements of type {(byte)type}") + " (not defined by the standard)",
    };

    // How many of its process data are members of the default set (DPD.C).
    private static SummaryLine? RecordsOf(IsoDevice device)
    {
        var parts = new List<string>();
        if (device.ProcessData.Count > 0)
        {
            parts.Add(Counts.Of(device.ProcessData.Count, "process data", "process data"));
        }

        if (device.Properties.Count > 0)
        {
            parts.Add(Counts.Of(device.Properties.Count, "property", "properties"));
        }

        if (parts.Count == 0)
        {
            return null;
        }

        var logged = device.ProcessData.Count(d => d.Properties.HasFlag(IsoProcessDataProperties.DefaultSet));
        return new SummaryLine(string.Join(", ", parts), logged > 0 ? $"{logged.ToString(CultureInfo.InvariantCulture)} logged by default" : null);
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

    private static DeviceCard Card(IsoDevice device, IReadOnlyList<IsoTask> tasks) => new(
        device,
        ModelTree.Name(device),
        device.Id?.ToString(),
        Stated(device.SerialNumber),
        Stated(device.SoftwareVersion),
        [.. tasks.Select(t => new Named(ModelTree.Name(t), t))],
        device.Elements.Count);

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
        var places = Places(device);

        // Depth first without recursion: the parent object IDs of a file may chain thousands of elements.
        var pending = new Stack<(DeviceElementNode Node, int Depth, bool Last)>();
        for (var i = tree.Roots.Count - 1; i >= 0; i--)
        {
            pending.Push((tree.Roots[i], 0, i == tree.Roots.Count - 1));
        }

        while (pending.Count > 0)
        {
            var (node, depth, last) = pending.Pop();
            lines.Add(Line(node, depth, last, marks, places));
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
            StandsForDevice(tree, marks) is not null,
            Groups(lines));
    }

    /// <summary>The fewest alike elements next to each other that form a <see cref="DeviceElementGroup"/>.</summary>
    public const int FewestGrouped = 3;

    // The runs of alike elements. Elements without children that follow each other at the same depth are siblings: the
    // tree goes depth first, so that an element's next line is its first child, its next sibling or further up.
    private static List<DeviceElementGroup> Groups(List<DeviceElementLine> lines)
    {
        var groups = new List<DeviceElementGroup>();
        var start = 0;
        while (start < lines.Count)
        {
            var end = start + 1;
            while (end < lines.Count && Alike(lines[start], lines[end]))
            {
                end++;
            }

            if (end - start >= FewestGrouped)
            {
                var run = lines.GetRange(start, end - start);
                groups.Add(new DeviceElementGroup(
                    start,
                    run.Count,
                    run[0].Title == run[^1].Title ? run[0].Title : $"{run[0].Title} – {run[^1].Title}",
                    Common(run, l => l.ProcessData),
                    Common(run, l => l.Properties)));
            }

            start = end;
        }

        return groups;
    }

    private static bool Alike(DeviceElementLine first, DeviceElementLine other) =>
        !first.HasChildren && !other.HasChildren && first.Depth == other.Depth && first.Type == other.Type
        && SameDdis(first.ProcessData, other.ProcessData) && SameDdis(first.Properties, other.Properties);

    // A DDI that cannot be read keeps the elements apart: what they record is not known to be the same.
    private static bool SameDdis(IReadOnlyList<DeviceValueLine> first, IReadOnlyList<DeviceValueLine> other) =>
        first.Count == other.Count
        && first.Zip(other).All(pair => pair.First.Ddi is { } ddi && pair.Second.Ddi?.Ddi == ddi.Ddi
            && pair.First.Name == pair.Second.Name && pair.First.Problem == pair.Second.Problem);

    // The first element's rows, each marked as varying where another element's value or unit reads otherwise.
    private static List<DeviceValueLine> Common(List<DeviceElementLine> run, Func<DeviceElementLine, IReadOnlyList<DeviceValueLine>> rows)
    {
        var common = new List<DeviceValueLine>(rows(run[0]));
        for (var i = 0; i < common.Count; i++)
        {
            var row = common[i];
            if (run.Skip(1).Any(line => rows(line)[i] is var other
                && (other.Shown != row.Shown || other.Source != row.Source)))
            {
                common[i] = row with { Shown = null, Varies = true };
            }
        }

        return common;
    }

    /// <summary>
    /// The element of a device a path below it leads to, e.g. <c>DET[2]</c> or <c>DET[2]/DOR[0]</c>, with its parent and
    /// children; <see langword="null"/> if the path does not start at one of the device's elements.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="within">The path below the device, counted from 0, as <see cref="ElementTarget.Within"/> gives it.</param>
    /// <param name="diagnostics">The diagnostics shown for the set, as for <see cref="Tree"/>.</param>
    /// <param name="names">The data dictionary the user loaded, if any.</param>
    public static DeviceElementView? Element(
        IsoDevice device, string? within, IReadOnlyList<DiagnosticEntry>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (PlaceOf(within) is not { } place || place >= device.Elements.Count)
        {
            return null;
        }

        var tree = device.GetElementTree();
        if (tree.FindElement(device.Elements[place]) is not { } node)
        {
            return null;
        }

        var places = Places(device);
        var marks = new Context(ValueMarks.From((diagnostics ?? []).Select(d => d.Diagnostic)), names, device);

        var depth = 0;
        for (var up = node.Parent; up is not null && depth <= tree.Elements.Count; up = up.Parent)
        {
            depth++;
        }

        var standsForDevice = StandsForDevice(tree, marks);
        var last = node.Parent is { } parent ? ReferenceEquals(parent.Children[^1], node) : ReferenceEquals(tree.Roots[^1], node);
        return new DeviceElementView(
            Line(node, depth, last, marks, places),
            node.Parent is { } above && !ReferenceEquals(above, standsForDevice) ? LinkOf(above, marks, places) : null,
            [.. node.Children.Select(child => LinkOf(child, marks, places))],
            [.. node.ProcessData.Select(d => (IsoElement)d.ProcessData), .. node.Properties.Select(p => p.Property)],
            ReferenceEquals(node, standsForDevice));
    }

    /// <summary>
    /// The element of a device a path below it starts at, e.g. <c>DET[2]</c> for <c>DET[2]/DOR[0]</c> or <c>DET[02]</c>,
    /// or <see langword="null"/> if it starts elsewhere.
    /// </summary>
    /// <param name="within">The path below the device, counted from 0, as <see cref="ElementTarget.Within"/> gives it.</param>
    public static string? ElementPath(string? within) =>
        PlaceOf(within) is { } place ? string.Create(CultureInfo.InvariantCulture, $"DET[{place}]") : null;

    // The place in the device's list of the element a path starts at, e.g. 2 for DET[2]/DOR[0].
    private static int? PlaceOf(string? within)
    {
        var first = within?.Split('/')[0];
        return first is { Length: > 5 } && first.StartsWith("DET[", StringComparison.Ordinal) && first[^1] == ']'
            && int.TryParse(first.AsSpan(4, first.Length - 5), NumberStyles.None, CultureInfo.InvariantCulture, out var place)
                ? place
                : null;
    }

    // Each element's place in the device's list, which a path below the device counts by.
    private static Dictionary<IsoDeviceElement, int> Places(IsoDevice device)
    {
        var places = new Dictionary<IsoDeviceElement, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < device.Elements.Count; i++)
        {
            places.TryAdd(device.Elements[i], i);
        }

        return places;
    }

    private static string WithinOf(IsoDeviceElement element, Dictionary<IsoDeviceElement, int> places) =>
        string.Create(CultureInfo.InvariantCulture, $"DET[{places[element]}]");

    // The type, e.g. "Section", or what the diagnostics say about it, e.g. "Type missing".
    private static string TypeText(IsoDeviceElement element, Context marks) =>
        marks.Of(element, nameof(element.Type)) is { } mark ? $"Type {ValueMarks.Describe(mark)}" : ModelTree.EnumText(element.Type);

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

    // The one top-level element, if it is of type device: it stands for the device itself.
    private static DeviceElementNode? StandsForDevice(DeviceElementTree tree, Context marks) =>
        tree.Roots is [{ Element.Type: IsoDeviceElementType.Device } root] && marks.Of(root.Element, nameof(root.Element.Type)) is null
            ? root
            : null;

    // What every line of a tree is described with.
    private sealed record Context(ValueMarks Marks, IDdiDictionary? Names, IsoDevice Device)
    {
        public ModelField? Of(IsoElement element, string field) => Marks.Of(element, field);
    }

    private static DeviceElementLine Line(DeviceElementNode node, int depth, bool last, Context marks, Dictionary<IsoDeviceElement, int> places)
    {
        var element = node.Element;
        var type = TypeText(element, marks);
        var number = marks.Of(element, nameof(element.Number)) is { } numberMark
            ? ValueMarks.Describe(numberMark)
            : element.Number.ToString(CultureInfo.InvariantCulture);
        return new DeviceElementLine(
            element,
            depth,
            ElementTitle(element),
            node.Parent is { } parent ? LinkOf(parent, marks, places) : null,
            [.. node.ProcessData.Select(d => ProcessData(d, marks))],
            [.. node.Properties.Select(p => Property(p, marks))],
            type,
            last,
            node.Children.Count > 0,
            WithinOf(element, places),
            number);
    }

    private static DeviceElementLink LinkOf(DeviceElementNode node, Context marks, Dictionary<IsoDeviceElement, int> places) =>
        new(ElementTitle(node.Element), TypeText(node.Element, marks), WithinOf(node.Element, places));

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
