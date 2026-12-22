using System.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>How a task relates to the scope.</summary>
public enum ScopeLink
{
    /// <summary>
    /// The task is the scope, or names it itself: its partfield, farm, customer, worker, device or product; or its
    /// TimeLogs log the device that is the scope.
    /// </summary>
    Direct,

    /// <summary>The task's partfield names the scope, e.g. the farm or customer of the field the task is on.</summary>
    ThroughPartfield,

    /// <summary>The task's farm, or its partfield's farm, names the scope as its customer.</summary>
    ThroughFarm,

    /// <summary>The task uses a product that is a mix with the scope among its components.</summary>
    ThroughMix,
}

/// <summary>A task that relates to the scope, and how.</summary>
/// <param name="Task">The task.</param>
/// <param name="Link">How it relates.</param>
/// <param name="Through">
/// The element it relates through: the partfield, farm or mix; <see langword="null"/> for <see cref="ScopeLink.Direct"/>.
/// </param>
public sealed record ScopedTask(IsoTask Task, ScopeLink Link, IsoElement? Through);

/// <summary>What the views show while they are narrowed to an element of the set.</summary>
public sealed class ScopeContents
{
    private readonly HashSet<IsoElement> _covered;

    internal ScopeContents(
        IsoElement scope,
        IReadOnlyList<ScopedTask> tasks,
        IReadOnlyList<IsoPartfield> partfields,
        IReadOnlyList<IsoDevice> devices,
        IReadOnlySet<string> files)
    {
        (Scope, Tasks, Partfields, Devices, Files) = (scope, tasks, partfields, devices, files);
        _covered = new HashSet<IsoElement>([scope, .. tasks.Select(t => t.Task), .. partfields, .. devices], ReferenceEqualityComparer.Instance);
    }

    /// <summary>The element the views are narrowed to.</summary>
    public IsoElement Scope { get; }

    /// <summary>The tasks that relate to it, in the order of the set.</summary>
    public IReadOnlyList<ScopedTask> Tasks { get; }

    /// <summary>The partfields that relate to it, in the order of the set.</summary>
    public IReadOnlyList<IsoPartfield> Partfields { get; }

    /// <summary>The devices that relate to it, in the order of the set.</summary>
    public IReadOnlyList<IsoDevice> Devices { get; }

    /// <summary>
    /// The names of the files that hold the scope, the elements related to it, or the grids and TimeLogs of its tasks:
    /// the name the element states with the extension in capitals (e.g. <c>PFD00001.XML</c>, <c>TLG00001.BIN</c>), or
    /// <c>TASKDATA.XML</c>. The set's own file may differ in case; the set compares names ignoring case.
    /// </summary>
    public IReadOnlySet<string> Files { get; }

    /// <summary>Whether a file of the set's summary holds the scope, an element related to it, or data of its tasks.</summary>
    public bool Holds(SetFileInfo file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.NameInSet is { } name && Files.Contains(name);
    }

    /// <summary>
    /// Whether the views show a diagnostic about <paramref name="element"/>: the scope, its tasks, partfields and devices,
    /// as the other views show them, each with everything inside it.
    /// </summary>
    /// <param name="element">
    /// An element of the set's root, as <see cref="ElementTarget.Element"/> gives it; one of the smaller lists, e.g. a crop
    /// type, is not covered.
    /// </param>
    public bool Covers(IsoElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return _covered.Contains(element);
    }
}

/// <summary>
/// The links between the elements of a set that the views follow when they are narrowed to one element, found once per
/// revision of the set.
/// </summary>
/// <remarks>
/// <para>
/// A task relates to what it names itself and, along single references upwards, to what its partfield and farm name:
/// a task on Meadow relates to Meadow's farm and customer even if it names neither. Lists of allocations are followed one
/// step only: a device relates to the tasks that allocate it, connect it or log it in a TimeLog, not to the other devices
/// of those tasks. A product also relates to the tasks that use a mix it is a component of.
/// </para>
/// <para>
/// The partfields, devices and files then follow from the tasks: the partfields they are on and the devices they use.
/// A partfield, farm or customer also takes its own partfields, so a field without tasks still shows on the map.
/// </para>
/// <para>This is how the app reads the links; the standard does not define what relates to what.</para>
/// </remarks>
public sealed class ScopeIndex
{
    private const string MainFile = "TASKDATA.XML";

    private readonly TaskDataSet _set;
    private readonly IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>> _logged;
    private readonly Dictionary<IsoElement, List<ScopedTask>> _tasks = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IsoElement, List<IsoPartfield>> _partfields = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IsoTask, List<IsoDevice>> _devicesOf = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IsoElement, int> _order = new(ReferenceEqualityComparer.Instance);
    private ScopeContents? _last;
    private Dictionary<IsoDevice, List<IsoTask>>? _loggedBy;

    private ScopeIndex(TaskDataSet set, IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>> logged)
    {
        _set = set;
        _logged = logged;
        var root = set.TaskData;

        foreach (var (device, index) in root.Devices.Select((d, i) => (d, i)))
        {
            _order[device] = index;
        }

        foreach (var (partfield, index) in root.Partfields.Select((p, i) => (p, i)))
        {
            _order[partfield] = index;
            Add(_partfields, partfield, partfield);
            Add(_partfields, partfield.Farm?.Target, partfield);
            Add(_partfields, partfield.Customer?.Target, partfield);
            Add(_partfields, partfield.Farm?.Target?.Customer?.Target, partfield);
        }

        // A mix's components: the products it lists in its product relations.
        var componentsOf = new Dictionary<IsoProduct, List<IsoProduct>>(ReferenceEqualityComparer.Instance);
        foreach (var mix in root.Products)
        {
            foreach (var component in mix.ProductRelations.Select(r => r.Product?.Target).OfType<IsoProduct>().Distinct())
            {
                if (!ReferenceEquals(component, mix))
                {
                    Add(componentsOf, mix, component);
                }
            }
        }

        foreach (var (task, index) in root.Tasks.Select((t, i) => (t, i)))
        {
            _order[task] = index;
            Relate(task, task, ScopeLink.Direct, null);

            var partfield = task.Partfield?.Target;
            var farm = task.Farm?.Target;
            Relate(partfield, task, ScopeLink.Direct, null);
            Relate(farm, task, ScopeLink.Direct, null);
            Relate(task.Customer?.Target, task, ScopeLink.Direct, null);

            // Upwards along single references: the partfield's farm and customer, and the farms' customers. A task that
            // names another farm than its partfield's relates to both.
            Relate(partfield?.Farm?.Target, task, ScopeLink.ThroughPartfield, partfield);
            Relate(partfield?.Customer?.Target, task, ScopeLink.ThroughPartfield, partfield);
            Relate(farm?.Customer?.Target, task, ScopeLink.ThroughFarm, farm);
            Relate(partfield?.Farm?.Target?.Customer?.Target, task, ScopeLink.ThroughFarm, partfield?.Farm?.Target);
            if (partfield is not null)
            {
                Add(_partfields, task, partfield);
            }

            // One step along the lists of allocations.
            Relate(task.ResponsibleWorker?.Target, task, ScopeLink.Direct, null);
            foreach (var worker in task.WorkerAllocations.Select(a => a.Worker?.Target))
            {
                Relate(worker, task, ScopeLink.Direct, null);
            }

            var products = task.ProductAllocations.Select(a => a.Product?.Target)
                .Concat(task.TreatmentZones.SelectMany(z => Variables(z.ProcessDataVariables)).Select(v => v.Product?.Target))
                .OfType<IsoProduct>()
                .Distinct()
                .ToList();
            foreach (var product in products)
            {
                Relate(product, task, ScopeLink.Direct, null);
            }

            // One step into the mixes the task uses: their components, which the task does not name itself.
            foreach (var mix in products)
            {
                foreach (var component in componentsOf.GetValueOrDefault(mix) ?? [])
                {
                    Relate(component, task, ScopeLink.ThroughMix, mix);
                }
            }

            var devices = task.DeviceAllocations.Select(a => a.Device?.Target)
                .Concat(task.Connections.SelectMany(c => new[] { c.FirstDevice?.Target, c.SecondDevice?.Target }))
                .Concat(logged.GetValueOrDefault(task) ?? [])
                .OfType<IsoDevice>()
                .Distinct()
                .ToList();
            _devicesOf[task] = devices;
            foreach (var device in devices)
            {
                Relate(device, task, ScopeLink.Direct, null);
            }
        }
    }

    /// <summary>
    /// Finds the links of a set's current revision. Renaming changes no link, so the index serves the set after names
    /// changed; build it again for another revision, e.g. a conversion.
    /// </summary>
    /// <param name="set">The set.</param>
    /// <param name="logged">
    /// The devices each task's TimeLogs log, as <see cref="LoggedDevicesAsync"/> finds them, or <see langword="null"/>
    /// to follow only the devices the tasks allocate or connect.
    /// </param>
    public static ScopeIndex Build(TaskDataSet set, IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>>? logged = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        return new ScopeIndex(set, logged ?? new Dictionary<IsoTask, IReadOnlyList<IsoDevice>>());
    }

    /// <summary>
    /// The devices each task's TimeLogs log values of, read from the TimeLogs' headers. A TimeLog whose header cannot be
    /// read, and a value whose device element is not in the set, add none; a missing binary file does not matter.
    /// </summary>
    /// <remarks>
    /// It reads every TimeLog header of the set in one pass over the source, which takes a while with thousands of
    /// TimeLogs: run it in the background, and build the index again with its result.
    /// </remarks>
    /// <param name="set">The set.</param>
    /// <param name="workSlice">
    /// How long it reads before it pauses briefly, so that a single-threaded host such as the browser can render; it
    /// pauses before it starts too. <see cref="TimeSpan.Zero"/> or less for no pauses.
    /// </param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The tasks with at least one logged device, each with its devices in the order they are first logged.</returns>
    public static async Task<IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>>> LoggedDevicesAsync(
        TaskDataSet set, TimeSpan workSlice = default, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        var worked = Stopwatch.StartNew();
        if (workSlice > TimeSpan.Zero)
        {
            // Task.Yield does not reliably let a browser render; a short delay does.
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
        }

        var result = new Dictionary<IsoTask, IReadOnlyList<IsoDevice>>(ReferenceEqualityComparer.Instance);

        // Each device element's device, found once: a lookup per logged value would search every device each time. The
        // first device with an element of the ID wins, as in the library's own lookup.
        var deviceOf = new Dictionary<IsoId, IsoDevice>();
        foreach (var device in set.TaskData.Devices)
        {
            foreach (var element in device.Elements)
            {
                if (element.Id is { } id)
                {
                    deviceOf.TryAdd(id, device);
                }
            }
        }

        // Each TimeLog's task, so that the headers are read in one pass over the set's source.
        var taskOf = new Dictionary<IsoTimeLog, IsoTask>(ReferenceEqualityComparer.Instance);
        foreach (var task in set.TaskData.Tasks)
        {
            foreach (var timeLog in task.TimeLogs)
            {
                taskOf[timeLog] = task;
            }
        }

        var logged = new Dictionary<IsoTask, List<IsoDevice>>(ReferenceEqualityComparer.Instance);
        await foreach (var read in set.ReadTimeLogHeadersAsync(taskOf.Keys, cancellationToken).ConfigureAwait(false))
        {
            // A header that cannot be read logs nothing here, and the others still count; the TimeLog's own view
            // reports why.
            if (read.Header is { } header)
            {
                var task = taskOf[read.TimeLog];
                foreach (var definition in header.ValueDefinitions)
                {
                    if (definition.DeviceElementId is { } id && deviceOf.TryGetValue(id, out var device))
                    {
                        if (!logged.TryGetValue(task, out var devices))
                        {
                            logged[task] = devices = [];
                        }

                        if (!devices.Contains(device))
                        {
                            devices.Add(device);
                        }
                    }
                }
            }

            if (workSlice > TimeSpan.Zero && worked.Elapsed >= workSlice)
            {
                await Task.Delay(1, cancellationToken).ConfigureAwait(false);
                worked.Restart();
            }
        }

        // In the order of the set's tasks.
        foreach (var task in set.TaskData.Tasks)
        {
            if (logged.TryGetValue(task, out var devices))
            {
                result[task] = devices;
            }
        }

        return result;
    }

    /// <summary>
    /// The tasks whose TimeLogs log <paramref name="device"/>, in the order of the set; none before the TimeLogs are read
    /// (see <see cref="Build"/>). A task may also allocate or connect the device, or not.
    /// </summary>
    public IReadOnlyList<IsoTask> LoggedBy(IsoDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (_loggedBy is null)
        {
            _loggedBy = new Dictionary<IsoDevice, List<IsoTask>>(ReferenceEqualityComparer.Instance);
            foreach (var task in _set.TaskData.Tasks)
            {
                foreach (var logged in _logged.GetValueOrDefault(task) ?? [])
                {
                    if (!_loggedBy.TryGetValue(logged, out var tasks))
                    {
                        _loggedBy[logged] = tasks = [];
                    }

                    tasks.Add(task);
                }
            }
        }

        return _loggedBy.TryGetValue(device, out var found) ? found : [];
    }

    /// <summary>
    /// What the views show while they are narrowed to <paramref name="scope"/>. Asked for the same element as the last
    /// time, it gives the same contents, so that the page renders and the views narrow again only for a new scope or a
    /// new index.
    /// </summary>
    /// <param name="scope">
    /// A main element of the set. Any kind is accepted; one that nothing refers to, e.g. a worker without tasks, gives
    /// empty lists.
    /// </param>
    public ScopeContents Of(IsoElement scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (_last is { } last && ReferenceEquals(last.Scope, scope))
        {
            return last;
        }

        var tasks = _tasks.TryGetValue(scope, out var found) ? found : [];

        var partfields = new HashSet<IsoPartfield>(ReferenceEqualityComparer.Instance);
        partfields.UnionWith(_partfields.GetValueOrDefault(scope) ?? []);
        foreach (var task in tasks)
        {
            partfields.UnionWith(_partfields.GetValueOrDefault(task.Task) ?? []);
        }

        // A device takes only itself, not the other devices its tasks use; any other scope the devices of its tasks.
        var devices = new HashSet<IsoDevice>(ReferenceEqualityComparer.Instance);
        if (scope is IsoDevice itself)
        {
            devices.Add(itself);
        }
        else
        {
            foreach (var task in tasks)
            {
                devices.UnionWith(_devicesOf.GetValueOrDefault(task.Task) ?? []);
            }
        }

        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { FileOf(scope) };
        foreach (var element in partfields.Cast<IsoElement>().Concat(devices))
        {
            files.Add(FileOf(element));
        }

        foreach (var task in tasks.Select(t => t.Task))
        {
            files.Add(FileOf(task));
            foreach (var grid in task.Grids.Where(g => g.FileName.Length > 0))
            {
                files.Add(grid.FileName + ".BIN");
            }

            foreach (var timeLog in task.TimeLogs.Where(t => t.FileName.Length > 0))
            {
                files.Add(timeLog.FileName + ".XML");
                files.Add(timeLog.FileName + ".BIN");
            }
        }

        return _last = new ScopeContents(scope, [.. tasks], InOrder(partfields), InOrder(devices), files);
    }

    private void Relate(IsoElement? scope, IsoTask task, ScopeLink link, IsoElement? through)
    {
        if (scope is null)
        {
            return;
        }

        if (!_tasks.TryGetValue(scope, out var tasks))
        {
            _tasks[scope] = tasks = [];
        }

        // A task is listed once, with the most direct of its links. The tasks are visited one after the other, so the
        // same task can only be the last one listed.
        if (tasks.Count > 0 && ReferenceEquals(tasks[^1].Task, task))
        {
            if (link < tasks[^1].Link)
            {
                tasks[^1] = new ScopedTask(task, link, through);
            }
        }
        else
        {
            tasks.Add(new ScopedTask(task, link, through));
        }
    }

    private static void Add<TKey, TValue>(Dictionary<TKey, List<TValue>> map, TKey? key, TValue value)
        where TKey : class
        where TValue : class
    {
        if (key is null)
        {
            return;
        }

        if (!map.TryGetValue(key, out var list))
        {
            map[key] = list = [];
        }

        // The values are added in order, so a repeated one can only be the last.
        if (list.Count == 0 || !ReferenceEquals(list[^1], value))
        {
            list.Add(value);
        }
    }

    private static IEnumerable<IsoProcessDataVariable> Variables(IEnumerable<IsoProcessDataVariable> variables) =>
        variables.SelectMany(v => Variables(v.ProcessDataVariables).Prepend(v));

    private List<T> InOrder<T>(IEnumerable<T> elements)
        where T : IsoElement => [.. elements.OrderBy(e => _order.GetValueOrDefault(e, int.MaxValue))];

    private string FileOf(IsoElement element) =>
        _set.GetExternalFile(element) is { } external ? external + ".XML" : MainFile;
}
