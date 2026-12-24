using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Model;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>The details of the chosen main element of the open set, or of the set when none is chosen.</summary>
public sealed partial class ModelView : IAsyncDisposable
{
    // The Properties: the root's values while nothing is chosen; open or folded, and their height as a share of the
    // pane, kept while moving between elements.
    private ModelDetails? _rootDetails;
    private SetSummary? _setSummary;
    private object?[] _setSummaryFrom = [];
    private IReadOnlyList<DiagnosticEntry>? _rootFrom;
    private bool _propertiesOpen = true;
    private int _propertiesHeight = 40;
    private const int MinimumHeight = 15;
    private const int MaximumHeight = 85;

    // The sections of the Properties folded, and the kinds of child elements open, each by name: kept while moving
    // between elements, as an IDE's property grid keeps them. A kind lists its first children, more on request.
    private readonly HashSet<string> _foldedSections = new(StringComparer.Ordinal);
    private readonly HashSet<string> _openChildren = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _childLimits = new(StringComparer.Ordinal);
    private const int ChildrenShown = 20;

    // The heights a click on the separator steps through, for those who cannot drag it.
    private static readonly int[] PresetHeights = [25, 50, 75];
    private ElementReference _root;
    private IJSObjectReference? _page;
    private DotNetObjectReference<ModelView>? _self;

    private OpenedTaskData? _shownSet;
    private ElementTarget? _shownTarget;
    private ModelDetails? _details;
    private IReadOnlyList<DiagnosticEntry>? _detailsFrom;
    private ElementReference _detailsHeading;
    private bool _focusDetails;
    // A jump to a problem: waiting for the element chosen with it, then for the render that shows it.
    private bool _showMarked;
    private DiagnosticEntry? _problemToShow;
    private bool _focusProblem;
    private bool _revealMarked;
    private DiagnosticEntry? _shownProblem;

    // Counts the jumps: one to another problem of the element shown must draw again, though nothing else changed.
    private int _jumps;
    private bool _disposed;

    // The chosen element's names that can be changed, and whether they are being changed.
    private IReadOnlyList<NameField> _names = [];
    private bool _renaming;
    private bool _focusRename;
    private TipButton? _renameButton;
    private int _detailsEdits;
    private IDdiDictionary? _detailsNamedBy;

    // What the details say about the element by its kind.
    private TaskCard? _task;
    private FieldRow? _field;
    private FieldSummary? _fieldSummary;
    private DeviceSummary? _deviceSummary;
    private FarmSummary? _farmSummary;
    private CustomerSummary? _customerSummary;
    private ProductSummary? _productSummary;
    private WorkerSummary? _workerSummary;
    private PresentationSummary? _presentationSummary;
    private PracticeSummary? _practiceSummary;
    private AttachedFileSummary? _fileSummary;
    private CropSummary? _cropSummary;
    private ColourLegendSummary? _legendSummary;
    private CommentSummary? _commentSummary;
    private StationSummary? _stationSummary;
    private ControllerSummary? _controllerSummary;
    private CommentGroupSummary? _commentGroupSummary;
    private ProductGroupSummary? _groupSummary;
    private IReadOnlyList<(TaskCard Card, string Note)> _holderTasks = [];
    private IReadOnlyList<TaskCard> _fieldTasks = [];
    private DeviceCard? _device;
    private DeviceElementView? _deviceElement;
    // Whether the details say which element inside the chosen one the choice leads to, e.g. from an address.
    private bool _notesWithin;

    // Where the Properties show each problem: of the chosen element, and of the set's root while nothing is chosen.
    private ProblemPlaces _places = ProblemPlaces.None;
    private ProblemPlaces _rootPlaces = ProblemPlaces.None;
    private ProblemPlaces Places => _details is null ? _rootPlaces : _places;

    // The pictures: the outline of the partfield or the task's partfield, a device's structure, and the colours of the
    // task's zones on its grid, once the grid's cells are read.
    private FieldOutline? _outline;
    private DeviceStructure? _structure;
    private IReadOnlyDictionary<byte, string> _zoneKeys = NoKeys;
    private IsoTask? _colourPending;
    private static readonly IReadOnlyDictionary<byte, string> NoKeys = new Dictionary<byte, string>();

    // The elements that refer to this one and are not listed among its facts already, e.g. a partfield's tasks.
    private IReadOnlyList<IsoElement> _referrers = [];
    private int _referrerLimit = TasksShown;
    private IReadOnlyList<DiagnosticEntry>? _groupedFrom;
    private IReadOnlyDictionary<IsoElement, IReadOnlyList<DiagnosticEntry>> _byElement =
        new Dictionary<IsoElement, IReadOnlyList<DiagnosticEntry>>();
    private readonly Dictionary<ProblemPlace, int> _problemLimits = [];
    private readonly Dictionary<string, bool> _parts = new(StringComparer.Ordinal);

    // The most cells of a grid read to colour the task's zones as the map does.
    private const long MostColouredCells = 1_000_000;

    // The tasks a partfield's details list, and the first referrers or devices' tasks: a large set may have thousands.
    private const int TasksShown = 50;

    [Parameter, EditorRequired]
    public OpenedTaskData Set { get; set; } = null!;

    /// <summary>The chosen element in <see cref="Set"/>, if any.</summary>
    [Parameter]
    public ElementTarget? Target { get; set; }

    /// <summary>Called when the user chooses an element here.</summary>
    [Parameter]
    public EventCallback<ElementTarget> OnSelect { get; set; }

    /// <summary>Called with a view the user wants to see, e.g. the problems from the set's overview.</summary>
    [Parameter]
    public EventCallback<WorkspaceView> OnView { get; set; }

    /// <summary>The data dictionary the user loaded, if any: DDI names, and units where the file states none.</summary>
    [Parameter]
    public IDdiDictionary? Names { get; set; }

    /// <summary>Called when the user wants to load a DDI export from a DDI's popover.</summary>
    [Parameter]
    public EventCallback OnLoadNames { get; set; }

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    /// <summary>
    /// Moves the focus to the chosen element's details once they are shown, e.g. after following a diagnostic. If
    /// values of the element are missing or cannot be read, the Properties open to show the first.
    /// </summary>
    public void FocusDetails()
    {
        // The element chosen with it reaches the component later, with the page's next render: it is checked then.
        _focusDetails = true;
        ShowProblem(null);
    }

    /// <summary>
    /// Opens the Properties at a problem of the chosen element and leaves the focus where it is, e.g. in the list the
    /// problem was chosen in.
    /// </summary>
    public void ShowProblem(DiagnosticEntry? problem)
    {
        _showMarked = true;
        _jumps++;
        _problemToShow = problem;
        StateHasChanged();
    }

    // A count in the line under the heading moves to a problem in the Properties, with the focus.
    private Task JumpToAsync(DiagnosticEntry problem)
    {
        _focusProblem = true;
        ShowProblem(problem);
        OpenAtProblem();
        return Task.CompletedTask;
    }

    // Opens what hides the problem to show: the Properties and its section. A long list shows it after its first ones.
    private void OpenAtProblem()
    {
        var problem = _problemToShow ?? _places.InOrder.FirstOrDefault(p => _places.Of(p) is { Area: ProblemArea.Field } at
            && _details?.Fields.Any(f => f.Name == at.Name && f.Problem != ValueProblem.None) == true);
        if (problem is null || _places.Of(problem) is not { } place)
        {
            return;
        }

        _propertiesOpen = true;
        _foldedSections.Remove(place.Area switch
        {
            ProblemArea.Field when _details!.Fields.First(f => f.Name == place.Name).IsReference => ReferencesSection,
            ProblemArea.Field => ValuesSection,
            ProblemArea.Children => ChildrenSection,
            ProblemArea.UnknownAttribute or ProblemArea.UnknownElement => UnknownSection,
            _ => "",
        });
        _shownProblem = problem;
        _revealMarked = true;
    }

    /// <summary>Sets the height of the Properties, as a share of the pane, once the user dragged their separator.</summary>
    [JSInvokable]
    public void SetPropertiesHeight(int percent)
    {
        _propertiesHeight = Math.Clamp(percent, MinimumHeight, MaximumHeight);
        StateHasChanged();
    }

    // What the Properties show: the kind, e.g. "Task", or "Set" for the root, with the ID beside it.
    private string PropertiesKind() => _details is null ? "Set" : ModelTree.Kind(Shown(Target!));

    private string? PropertiesId(ModelDetails values) => _details is null ? null : ModelTree.Id(Shown(Target!)) ?? values.Code;

    private void Fold(string section)
    {
        if (!_foldedSections.Remove(section))
        {
            _foldedSections.Add(section);
        }
    }

    private void ToggleChildren(string name)
    {
        if (!_openChildren.Remove(name))
        {
            _openChildren.Add(name);
        }
    }

    // The sections of the Properties.
    private const string ValuesSection = "Values";
    private const string ReferencesSection = "References";
    private const string ChildrenSection = "Child elements";
    private const string UnknownSection = "Not defined by the standard";

    private int ProblemLimit(ProblemPlace place) => _problemLimits.GetValueOrDefault(place, ProblemMarks.ShownAtFirst);

    // Where a problem is inside the element shown, e.g. "PDV 1 in TZN 1".
    private string? WithinText(DiagnosticEntry entry) =>
        Target is null || ReferenceEquals(entry.Diagnostic.Element, Shown(Target)) ? null : ElementTarget.Of(entry.Diagnostic)?.WithinText;

    // Whether a problem of the device shown is in one of its elements, which has details of its own.
    private bool IsPart(DiagnosticEntry entry)
    {
        if (_deviceElement is not null
            || ElementTarget.Of(entry.Diagnostic) is not { Element: IsoDevice device, Within: { } within }
            || DeviceOverview.ElementPath(within) is not { } path)
        {
            return false;
        }

        // Asked for each problem in each render, and reads the device's whole tree: once per element.
        if (!_parts.TryGetValue(path, out var isPart))
        {
            isPart = DeviceOverview.Element(device, path, ByElement().GetValueOrDefault(device, [])) is { StandsForDevice: false };
            _parts.Add(path, isPart);
        }

        return isPart;
    }

    private async Task ShowProblemPartAsync(DiagnosticEntry entry)
    {
        await OnSelect.InvokeAsync(ElementTarget.Of(entry.Diagnostic)!);
        _focusProblem = true;
        ShowProblem(entry);
    }

    private int ChildLimit(string name) => _childLimits.GetValueOrDefault(name, ChildrenShown);

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        if (_page is not null)
        {
            try
            {
                await _page.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }

        _self?.Dispose();
    }

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(_shownSet, Set))
        {
            _shownSet = Set;
            _problemLimits.Clear();
            _shownTarget = null;
            _details = null;
            _names = [];
            _renaming = false;
            _rootDetails = null;
        }

        // The root's values, while nothing is chosen; validation may mark some of them.
        if (Target is null && (_rootDetails is null || !ReferenceEquals(_rootFrom, Set.Diagnostics)))
        {
            _rootFrom = Set.Diagnostics;
            _rootDetails = ModelTree.Details(Set.Set, Set.Set.TaskData, Set.Diagnostics.Select(d => d.Diagnostic));
            // Its own problems only: the line under the heading leads to all of them.
            _rootPlaces = ProblemPlaces.Create(Set.Set.TaskData, _rootDetails, Set.Diagnostics.Where(d => ReferenceEquals(d.Diagnostic.Element, Set.Set.TaskData)));
        }

        // The set at a glance, while nothing is chosen: again once edited, validated or its map read.
        object?[] setFrom = [Set.Summary, Set.Diagnostics, Set.EditCount, Set.Fields];
        if (Target is null && !setFrom.SequenceEqual(_setSummaryFrom))
        {
            _setSummaryFrom = setFrom;
            _setSummary = TaskOverview.Summary(Set.Set, Set.Summary, Set.Diagnostics.Select(d => d.Diagnostic), Set.Fields);
        }

        if (Target != _shownTarget || (Target is not null
            && (!ReferenceEquals(_detailsFrom, Set.Diagnostics) || _detailsEdits != Set.EditCount || !ReferenceEquals(_detailsNamedBy, Names))))
        {
            // Another element, or validation changed which of its values are marked as missing or unreadable, or a name
            // was changed, or the data dictionary that names the setpoints.
            Show(Target);
        }

        if (_showMarked)
        {
            OpenAtProblem();
        }

        base.OnParametersSet();
    }

    // The colours of a task's zones on its grid: the cells are read once, as for the map, and kept.
    protected override async Task OnParametersSetAsync()
    {
        if (_colourPending is not { Grids: [var grid, ..] } task)
        {
            return;
        }

        _colourPending = null;
        var read = await Set.ReadGridAsync(grid);
        // Another element may have been chosen meanwhile.
        if (ReferenceEquals(_shownTarget?.Element, task) && read.Map is { } map)
        {
            _zoneKeys = map.ZoneKeys;
        }
    }

    protected override object?[] Shows() => [Set, Set.Diagnostics, Set.EditCount, Set.Fields, Target, Names, _jumps];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            try
            {
                var page = await JS.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
                if (_disposed)
                {
                    // Gone while the script loaded, e.g. another set opened at once.
                    await page.DisposeAsync();
                    return;
                }

                _page = page;
                _self = DotNetObjectReference.Create(this);
                await _page.InvokeVoidAsync(
                    "dragSeparator", _root, ".properties", "--properties-height", _self, nameof(SetPropertiesHeight),
                    MinimumHeight, MaximumHeight, PresetHeights);
            }
            catch (JSException)
            {
                // Without the script the separator moves with the arrow keys only.
            }
        }

        // Taken before the focus moves, which waits: a render meanwhile must not do it again.
        var showMarked = _showMarked;
        _showMarked = false;
        var focus = showMarked && _focusProblem;
        _focusProblem &= !showMarked;
        if (_focusDetails)
        {
            _focusDetails = false;

            // Focusing also scrolls the details to their heading.
            await _detailsHeading.FocusAsync();
        }
        else if (_focusRename)
        {
            _focusRename = false;
            // The reference outlives the pencil: focused only while it is shown.
            if (_renameButton is not null && _names.Count > 0 && !_renaming)
            {
                await _renameButton.FocusAsync();
            }
        }

        if (showMarked && _revealMarked && _page is not null)
        {
            _revealMarked = false;
            try
            {
                await _page.InvokeVoidAsync("reveal", _root, "#properties-body [data-shown]", focus);
            }
            catch (JSException)
            {
                // The problem stays where the Properties are scrolled.
            }
        }
    }

    private void Show(ElementTarget? target)
    {
        if (target?.Element != _shownTarget?.Element || target?.Within != _shownTarget?.Within)
        {
            _renaming = false;
            _problemLimits.Clear();
            _childLimits.Clear();
        }

        _shownTarget = target;
        _parts.Clear();
        (_task, _field, _fieldSummary, _fieldTasks, _device, _deviceSummary, _deviceElement, _places, _referrers) = (null, null, null, [], null, null, null, ProblemPlaces.None, []);
        (_farmSummary, _customerSummary, _productSummary, _workerSummary, _presentationSummary, _practiceSummary, _fileSummary, _cropSummary, _groupSummary, _legendSummary, _commentSummary, _commentGroupSummary, _stationSummary, _controllerSummary, _holderTasks) = (null, null, null, null, null, null, null, null, null, null, null, null, null, null, []);
        (_outline, _structure, _zoneKeys, _colourPending) = (null, null, NoKeys, null);
        if (target is null)
        {
            _details = null;
            _names = [];
            return;
        }

        // An element chosen in a device's tree is shown on its own, with its values and its problems; the element that
        // stands for the device, as the device. A path further in is noted.
        var part = target is { Element: IsoDevice owner, Within: not null }
            ? DeviceOverview.Element(owner, target.Within, Set.Diagnostics, Names)
            : null;
        _deviceElement = part is { StandsForDevice: false } ? part : null;
        _notesWithin = target.Within is not null && (part is null || target.Within.Contains('/', StringComparison.Ordinal));
        var shown = Shown(target);
        _names = _deviceElement is null ? NameEdits.Of(target.Element) : [];
        _details = Details(shown);
        _detailsNamedBy = Names;
        _places = ProblemPlaces.Create(shown, _details, ByElement().GetValueOrDefault(target.Element, [])
            .Where(e => _deviceElement?.Holds(e.Diagnostic) != false));
        // A problem there says where it is itself, in the Properties.
        _notesWithin = _notesWithin && !_places.InOrder.Any(p => ElementTarget.Of(p.Diagnostic)?.Within == target.Within);
        if (_deviceElement is not null)
        {
            _referrers = [];
            return;
        }

        var diagnostics = Set.Diagnostics.Select(d => d.Diagnostic).ToList();
        switch (target.Element)
        {
            case IsoFarm farm:
                _farmSummary = TaskOverview.Summary(Set.Set, farm, diagnostics, Set.Fields, TasksShown);
                _holderTasks = TaskOverview.Noted(Set.Set, TaskOverview.Cards(Set.Set, _farmSummary.Tasks.Take(TasksShown), diagnostics, Names));
                break;
            case IsoCustomer customer:
                _customerSummary = TaskOverview.Summary(Set.Set, customer, diagnostics, Set.Fields, TasksShown);
                _holderTasks = TaskOverview.Noted(Set.Set, TaskOverview.Cards(Set.Set, _customerSummary.Tasks.Take(TasksShown), diagnostics, Names));
                break;
            case IsoProduct product:
                _productSummary = TaskOverview.Summary(Set.Set, product, Names);
                _holderTasks = TaskOverview.Noted(Set.Set, TaskOverview.Cards(Set.Set, _productSummary.Tasks.Take(TasksShown), diagnostics, Names));
                break;
            case IsoWorker worker:
                _workerSummary = TaskOverview.Summary(Set.Set, worker);
                var responsible = _workerSummary.Responsible;
                // Where the worker is the task's responsible one, as the note says after the status.
                _holderTasks = [.. TaskOverview.Noted(Set.Set, TaskOverview.Cards(Set.Set, _workerSummary.Tasks.Take(TasksShown), diagnostics, Names))
                    .Select(t => responsible.Contains(t.Card.Task) ? (t.Card, t.Note + ", responsible") : t)];
                break;
            case IsoValuePresentation presentation:
                _presentationSummary = TaskOverview.Summary(Set.Set, presentation, diagnostics);
                var uses = _presentationSummary.Tasks.ToDictionary(t => (object)t.Task, t => t.Uses, ReferenceEqualityComparer.Instance);
                // What in the task takes it, after the task's status and day.
                _holderTasks = [.. TaskOverview.Noted(Set.Set, TaskOverview.Cards(Set.Set, _presentationSummary.Tasks.Take(TasksShown).Select(t => t.Task), diagnostics, Names))
                    .Select(t => (t.Card, t.Note + ", " + uses[t.Card.Task]))];
                break;
            case IsoTaskControllerCapabilities capabilities:
                _controllerSummary = TaskOverview.Summary(capabilities, diagnostics);
                break;
            case IsoBaseStation station:
                _stationSummary = TaskOverview.Summary(Set.Set, station, diagnostics, Set.Fields);
                break;
            case IsoCodedComment comment:
                ShowComment(TaskOverview.Summary(Set.Set, comment), diagnostics);
                break;
            case IsoCodedCommentGroup commentGroup:
                _commentGroupSummary = TaskOverview.Summary(Set.Set, commentGroup);
                break;
            case IsoColourLegend legend:
                _legendSummary = TaskOverview.Summary(Set.Set, legend);
                break;
            case IsoCropType crop:
                _cropSummary = TaskOverview.Summary(Set.Set, crop);
                break;
            case IsoProductGroup group:
                _groupSummary = TaskOverview.Summary(Set.Set, group);
                break;
            case IsoAttachedFile file:
                _fileSummary = TaskOverview.Summary(Set.Set, file, diagnostics);
                break;
            case IsoCulturalPractice practice:
                ShowPractice(TaskOverview.Summary(Set.Set, practice), diagnostics);
                break;
            case IsoOperationTechnique technique:
                ShowPractice(TaskOverview.Summary(Set.Set, technique), diagnostics);
                break;
            case IsoTask task:
                _task = TaskOverview.Task(Set.Set, task, diagnostics, Names);
                _outline = task.Partfield?.Target is { } taskField ? Set.Fields.OutlineOf(taskField) : null;
                // A type 2 grid holds values, not zones. A large grid is read only for the map: reading takes time, and
                // stepping through many tasks would keep each grid's cells.
                if (task.Grids is [{ Type: IsoGridType.Type1 } grid, ..] && _task.Zones.Count > 0
                    && (long)grid.MaximumRow * grid.MaximumColumn <= MostColouredCells)
                {
                    _colourPending = task;
                }

                break;
            case IsoPartfield partfield:
                _field = TaskOverview.Field(Set.Set, partfield, diagnostics, Set.Fields);
                _fieldTasks = TaskOverview.Cards(Set.Set, _field.Tasks.Take(TasksShown), diagnostics, Names);
                _fieldSummary = TaskOverview.Summary(Set.Set, _field, _fieldTasks, Set.Fields);
                _outline = Set.Fields.OutlineOf(partfield);
                break;
            case IsoDevice device:
                _device = DeviceOverview.Device(Set.Set, device);
                _deviceSummary = DeviceOverview.Summary(Set.Set, _device, TaskOverview.Cards(Set.Set, _device.Tasks.Select(t => t.Target).OfType<IsoTask>().Take(TasksShown), diagnostics, Names));
                _structure = DeviceOverview.Structure(device);
                break;
        }

        // What the summary lists already is not listed again, all of it, not only the part it shows.
        var listed = new HashSet<IsoElement>(
            (_field?.Tasks ?? []).Concat(_device?.Tasks.Select(t => t.Target).OfType<IsoElement>() ?? [])
                .Concat(_farmSummary is { } farmListed ? [.. farmListed.Partfields.All, .. farmListed.Tasks] : [])
                .Concat(_customerSummary is { } customerListed ? [.. customerListed.AllFarms, .. customerListed.Partfields.All, .. customerListed.Tasks] : [])
                .Concat(_productSummary is { } productListed ? [.. productListed.Tasks, .. productListed.PartOf.Select(u => u.Mixture.Target).OfType<IsoElement>()] : [])
                .Concat(_workerSummary?.Tasks ?? [])
                .Concat(_presentationSummary is { } presentationListed ? [.. presentationListed.Tasks.Select(t => t.Task), .. presentationListed.Products.Select(p => p.Target).OfType<IsoElement>()] : [])
                .Concat(_stationSummary is { } stationListed ? [.. stationListed.Partfields.Select(p => p.Target).OfType<IsoElement>()] : [])
                .Concat(_commentSummary is { } commentListed ? [.. commentListed.Tasks.Select(t => t.Task)] : [])
                .Concat(_commentGroupSummary is { } commentGroupListed ? [.. commentGroupListed.Comments.Select(c => c.Target).OfType<IsoElement>()] : [])
                .Concat(_legendSummary is { } legendListed ? [.. legendListed.Presentations.Select(p => p.Target).OfType<IsoElement>()] : [])
                .Concat(_cropSummary is { } cropListed ? [.. cropListed.Partfields.Select(p => p.Target).OfType<IsoElement>()] : [])
                .Concat(_groupSummary is { } groupListed ? [.. groupListed.Products.Select(p => p.Target).OfType<IsoElement>(), .. groupListed.CropTypes.Select(c => c.Target).OfType<IsoElement>()] : [])
                .Concat(_practiceSummary is { } practiceListed ? [.. practiceListed.Tasks.Select(t => t.Task), .. practiceListed.Related.Select(r => r.Target).OfType<IsoElement>()] : []),
            ReferenceEqualityComparer.Instance);
        _referrers = [.. _details.ReferencedBy.Where(r => !listed.Contains(r))];
        _referrerLimit = TasksShown;
    }

    // The problems by the element they lead to, grouped once per list: validation replaces it.
    private IReadOnlyDictionary<IsoElement, IReadOnlyList<DiagnosticEntry>> ByElement()
    {
        if (!ReferenceEquals(_groupedFrom, Set.Diagnostics))
        {
            _groupedFrom = Set.Diagnostics;
            _byElement = DiagnosticList.ByElement(Set.Diagnostics);
        }

        return _byElement;
    }

    // The element the details show: the chosen one, or the device element chosen within it.
    private IsoElement Shown(ElementTarget target) => _deviceElement?.Line.Element ?? target.Element;

    // Another element of the chosen device, or the device itself.
    private async Task ShowPartAsync(IsoDevice device, string? within)
    {
        await OnSelect.InvokeAsync(new ElementTarget(device, within));
        FocusDetails();
    }

    // The icon of a line that counts problems; no check mark for a set that could not be checked.
    internal static string ReportIcon(OpenedTaskData set, IEnumerable<DiagnosticEntry> entries) => DiagnosticList.Count(entries) switch
    {
        { Errors: > 0 } => "error",
        { Warnings: > 0 } => "warning",
        _ => set.ValidationDiagnostics is null ? "warning" : "check",
    };

    private static string? NotRead(TaskCard card) => card.TimesNotRead == 0 ? null :
        string.Create(CultureInfo.InvariantCulture, $"{card.TimesNotRead} (start missing or cannot be read)");

    // A worked period on the strip: where it starts and how long it is, as shares of the strip.
    private static string Piece(WorkedPiece piece) =>
        // At most 2px from the end, so that a period at the very end, as narrow as the 2px it is given, still shows.
        string.Create(CultureInfo.InvariantCulture, $"left: min({piece.From * 100:0.###}%, calc(100% - 2px)); width: {(piece.To - piece.From) * 100:0.###}%");

    // A cultural practice's or an operation technique's summary, its tasks with the other half they name after the
    // task's status and day.
    private void ShowPractice(PracticeSummary summary, IReadOnlyList<Diagnostic> diagnostics)
    {
        _practiceSummary = summary;
        var with = summary.Tasks.ToDictionary(t => (object)t.Task, t => t.With, ReferenceEqualityComparer.Instance);
        _holderTasks = [.. TaskOverview.Noted(Set.Set, TaskOverview.Cards(Set.Set, summary.Tasks.Take(TasksShown).Select(t => t.Task), diagnostics, Names))
            .Select(t => with[t.Card.Task] is { } other ? (t.Card, t.Note + ", " + other) : t)];
    }

    // A coded comment and the tasks that use it, each with its status and day and what was chosen there.
    private void ShowComment(CommentSummary summary, IReadOnlyList<Diagnostic> diagnostics)
    {
        _commentSummary = summary;
        var chosen = summary.Tasks.ToDictionary(t => (object)t.Task, t => t.Chosen, ReferenceEqualityComparer.Instance);
        _holderTasks = [.. TaskOverview.Noted(Set.Set, TaskOverview.Cards(Set.Set, summary.Tasks.Take(TasksShown).Select(t => t.Task), diagnostics, Names))
            .Select(t => chosen[t.Card.Task] is { } what ? (t.Card, t.Note + ", " + what) : t)];
    }

    // A colour legend's range on its bar: where it sits, at most 2px from the end so that a range there still shows, in
    // its colour from the app's own table.
    private static string LegendPiece(LegendPiece piece) =>
        string.Create(CultureInfo.InvariantCulture, $"left: min({piece.From * 100:0.###}%, calc(100% - 2px)); width: {(piece.To - piece.From) * 100:0.###}%{(piece.Colour is null ? "" : "; background: " + piece.Colour)}");

    // A colour legend's range on its upright bar, lowest value at the top: where it sits, at most 2px from the bottom so
    // that a range there still shows, in its colour from the app's own table.
    private static string LegendColumnPiece(LegendPiece piece) =>
        string.Create(CultureInfo.InvariantCulture, $"top: min({piece.From * 100:0.###}%, calc(100% - 2px)); height: {(piece.To - piece.From) * 100:0.###}%{(piece.Colour is null ? "" : "; background: " + piece.Colour)}");

    // A colour's swatch: hatched for a proprietary colour code.
    private static string SwatchClass(ColourLine colour, string size) => colour.Colour is null ? $"{size} legend-proprietary" : size;

    // A colour's swatch: in its colour from the app's own table, if it knows the code.
    private static string? SwatchStyle(ColourLine colour) => colour.Colour is { } css ? "background: " + css : null;

    // A number as a tel: link: the digits and a leading plus, as dialling needs them; null for text without digits,
    // e.g. "n/a", which is shown but not linked.
    private static string? Dial(string number)
    {
        var digits = new string([.. number.Where(char.IsAsciiDigit)]);
        return digits.Length == 0 ? null : "tel:" + (number.TrimStart().StartsWith('+') ? "+" : "") + digits;
    }

    // An e-mail address as a mailto: link; null for text that is not one plain address, e.g. two addresses or one
    // with characters that a mailto: link reads as headers ("?cc="), which is shown but not linked.
    private static string? Write(string mail) =>
        mail.Count(c => c == '@') == 1 && !mail.Any(c => char.IsWhiteSpace(c) || "?#%&;,/:<>\"".Contains(c))
            ? "mailto:" + mail
            : null;

    // A person's initials, e.g. "RT" for "Robin Taylor": the first characters of the first and the last word, as
    // characters are read, so that one made of two code units stays whole.

    private static string Initials(string name)
    {
        var words = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        static string First(string word) => StringInfo.GetNextTextElement(word);
        return words.Length switch
        {
            0 => "",
            1 => First(words[0]).ToUpperInvariant(),
            _ => (First(words[0]) + First(words[^1])).ToUpperInvariant(),
        };
    }

    // A jump from a value, e.g. to the farm of a task, moves the focus to the details of the element it leads to.
    private async Task SelectAsync(IsoElement element)
    {
        await OnSelect.InvokeAsync(new ElementTarget(element, null));
        FocusDetails();
    }

    // The form leaves: continue from the button that opened it.
    private void RenameDone()
    {
        _renaming = false;
        _focusRename = true;
    }

    private ModelDetails Details(IsoElement element)
    {
        _detailsFrom = Set.Diagnostics;
        _detailsEdits = Set.EditCount;
        return ModelTree.Details(Set.Set, element, Set.Diagnostics.Select(d => d.Diagnostic));
    }
}
