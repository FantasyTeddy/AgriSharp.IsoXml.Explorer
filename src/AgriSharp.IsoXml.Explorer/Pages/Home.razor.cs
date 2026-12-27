using AgriSharp.IsoXml.Explorer.Components;
using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Explorer.Services;
using AgriSharp.IsoXml.Model;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Pages;

public sealed partial class Home : IAsyncDisposable
{
    private static readonly WorkspaceView[] Views = Enum.GetValues<WorkspaceView>();

    private Navigator? _navigator;
    private ConvertDialog? _convert;
    private ChangesDialog? _changes;
    private ModelView? _model;
    private MapView? _mapView;
    private SettingsDialog? _settings;
    private HelpDialog? _help;
    private ShortcutsDialog? _shortcuts;
    private IJSObjectReference? _page;

    // The script that listens for the single-key shortcuts while a set is open, and this page, which it tells.
    private IJSObjectReference? _keys;
    private DotNetObjectReference<Home>? _self;
    private Task? _listening;

    // The view the user chose, or none for the one the set opens on.
    private WorkspaceView? _view;

    // What to focus once the view chosen is shown: a tab, after the arrow keys, or a heading in the view.
    private string? _focusTab;
    private string? _focusHeading;
    private bool _focusMap;

    // What the address bar names. Blazor does not report a change of only the fragment back to NavigationManager.Uri,
    // so the page keeps track of what it wrote itself.
    private PageAddress _inAddressBar = new(null, null);
    private bool _replaceAddress;

    // The files of the set shown: the same for its revisions, new for each file or folder opened.
    private SourceListing? _shownSource;

    // Whether the last set was closed, and none opened since: the browser's history still names what was chosen in it.
    private bool _closed;

    private const string Diagnostics = "diagnostics-heading";

    // Below 1000 px the navigator and the details are drawers, and which of them is open; the button to return the focus
    // to once one closes.
    private bool _narrow;
    private Drawer _drawer;
    private ElementReference _navigatorToggle;
    private ElementReference _detailsToggle;
    private ElementReference? _focusToggle;
    private bool _focusSearch;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;
    private bool _wasOpen;

    [Inject]
    private TaskDataSession Session { get; set; } = null!;

    [Inject]
    private ElementSelection Selection { get; set; } = null!;

    [Inject]
    private UnsavedChanges Unsaved { get; set; } = null!;

    // The element the views are narrowed to: chosen in the tree, together with the selection. Choosing elsewhere, e.g. in
    // a list or on the map, changes only the selection. Kept by address like the selection, so that it stays after a
    // conversion or "Back to the original" if the new revision has the element.
    private readonly ElementSelection _scope = new();

    // What relates to the scope, per revision of the set.
    private readonly ScopeSource _related = new();

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private DdiNames DdiNames { get; set; } = null!;

    public async ValueTask DisposeAsync()
    {
        Session.Changed -= OnChanged;
        Selection.Changed -= OnSelectionChanged;
        DdiNames.Changed -= OnNamesChanged;
        Navigation.LocationChanged -= OnLocationChanged;
        _related.Changed -= OnRelatedChanged;
        _related.Dispose();
        if (_keys is not null)
        {
            try
            {
                await _keys.InvokeVoidAsync("stop");
                await _keys.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }

        if (_width is not null)
        {
            try
            {
                await _width.InvokeVoidAsync("stop");
                await _width.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }

        _self?.Dispose();
    }

    protected override void OnInitialized()
    {
        Session.Changed += OnChanged;
        Selection.Changed += OnSelectionChanged;
        DdiNames.Changed += OnNamesChanged;
        Navigation.LocationChanged += OnLocationChanged;
        _related.Changed += OnRelatedChanged;
        _wasOpen = Session.Current is not null;
        _shownSource = Session.Current?.Source;

        // An address with an element, e.g. a link someone shared: it is chosen once a set with that element is open.
        FollowAddress(Navigation.Uri);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The export kept from an earlier visit, read after the page is shown: the names follow once it is read.
        if (firstRender)
        {
            await DdiNames.RestoreAsync();
        }

        // The shortcuts work once a set is open, from the moment its row in the navigator has the focus. Renders overlap here, e.g.
        // while the first still reads the kept DDI export: each waits until the page listens.
        if (Session.Current is not null)
        {
            await (_listening ??= ListenForShortcutsAsync());
        }

        // The first open replaces the start page, and with it the input that had the focus: move the focus to the
        // set's row in the navigator, so that keyboard and screen reader users continue from there.
        if (!_wasOpen && Session.Current is not null)
        {
            _wasOpen = true;
            FocusSet();
        }
        else if (_wasOpen && Session.Current is null)
        {
            // Closed: the workspace has left the page, and the homepage shows again.
            _wasOpen = false;
            await ReturnToHomepageAsync();
        }

        if (_focusToggle is { } toggle)
        {
            _focusToggle = null;
            await toggle.FocusAsync();
        }
        else if (_focusSearch)
        {
            _focusSearch = false;
            await FocusAsync("nav-search");
        }
        else if (_focusTab is { } tab)
        {
            _focusTab = null;
            await FocusShownAsync(tab, "view-menu-button");
        }
        else if (_focusHeading is { } heading)
        {
            _focusHeading = null;
            await FocusAsync(heading);
        }
        else if (_focusMap)
        {
            _focusMap = false;
            if (_mapView is not null)
            {
                await _mapView.FocusAsync();
            }
        }
    }

    private async Task ListenForShortcutsAsync()
    {
        _self = DotNetObjectReference.Create(this);
        try
        {
            _keys = await JS.InvokeAsync<IJSObjectReference>("import", "./js/shortcuts.js");
            await _keys.InvokeVoidAsync("listen", _self);
        }
        catch (JSException)
        {
            // Without the script there are no shortcuts; the tabs and links do the same.
        }

        try
        {
            _page ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
            _width = await _page.InvokeAsync<IJSObjectReference>("watchNarrow", _self);
            // Known before the first focus moves: in a narrow window the navigator's tree is hidden.
            if (await _page.InvokeAsync<bool>("isNarrow"))
            {
                _narrow = true;
                StateHasChanged();
            }
        }
        catch (JSException)
        {
            // Without the script the drawers' buttons do nothing in narrow windows; the views still work.
        }
    }

    // What stops watching the window's width.
    private IJSObjectReference? _width;

    /// <summary>The window became narrower than 1000 px, or wider: the navigator and details become drawers, or panes.</summary>
    [JSInvokable]
    public void NarrowChanged(bool narrow)
    {
        if (_narrow == narrow)
        {
            return;
        }

        _narrow = narrow;
        _drawer = Drawer.None;
        StateHasChanged();
    }

    private void OpenDrawer(Drawer drawer)
    {
        _drawer = drawer;
        if (drawer == Drawer.Navigator)
        {
            FocusSet();
        }
        else
        {
            _model?.FocusDetails();
        }
    }

    // Closed with its button, Escape or a click beside it: the focus goes back to the button that opens it.
    private void CloseDrawer()
    {
        if (_drawer == Drawer.None)
        {
            return;
        }

        _focusToggle = _drawer == Drawer.Navigator ? _navigatorToggle : _detailsToggle;
        _drawer = Drawer.None;
    }

    /// <summary>Escape in an open drawer that nothing in it used: page.js watchNarrow sends it.</summary>
    [JSInvokable]
    public void EscapeInDrawer()
    {
        CloseDrawer();
        StateHasChanged();
    }

    /// <summary>
    /// A single-key shortcut pressed in the workspace, lower case: 1 to 5 show a view and move the focus to its tab,
    /// m moves the focus to the map, / to the search, ? lists the shortcuts. js/shortcuts.js sends only these, and only while they are
    /// switched on, the focus is not in a text field and no dialog is open; a drawer is not one of those dialogs: a
    /// view's key closes it, / opens the navigator's at the search.
    /// </summary>
    [JSInvokable("Shortcut")]
    public async Task ShortcutAsync(string key)
    {
        if (Session.Current is null)
        {
            return;
        }

        if (key == "?")
        {
            if (_shortcuts is not null)
            {
                await _shortcuts.OpenAsync();
            }

            return;
        }

        if (key == "/")
        {
            if (_narrow)
            {
                _drawer = Drawer.Navigator;
                _focusSearch = true;
                StateHasChanged();
            }
            else
            {
                await FocusAsync("nav-search");
            }

            return;
        }

        if (key == "m")
        {
            ChooseView(WorkspaceView.Map);
            _focusMap = true;
        }
        else if (key.Length == 1 && key[0] - '1' is var index && index >= 0 && index < Views.Length)
        {
            ChooseView(Views[index]);
            _focusTab = TabId(Views[index]);
        }
        else
        {
            return;
        }

        StateHasChanged();
    }

    private WorkspaceView ShownView(OpenedTaskData set) => _view ?? PageAddress.OpensOn(set);

    private static string Label(WorkspaceView view) => view.ToString();

    private void ChooseView(WorkspaceView view)
    {
        _drawer = Drawer.None;
        _view = view;
        WriteAddress(replace: true);
    }

    // Left and right move to the previous and next tab, Home and End to the first and last, and show its view.
    private void OnTabKey(KeyboardEventArgs e)
    {
        if (Session.Current is not { } current)
        {
            return;
        }

        var index = (int)ShownView(current);
        int? next = e.Key switch
        {
            "ArrowRight" => (index + 1) % Views.Length,
            "ArrowLeft" => (index + Views.Length - 1) % Views.Length,
            "Home" => 0,
            "End" => Views.Length - 1,
            _ => null,
        };
        if (next is { } chosen)
        {
            ChooseView(Views[chosen]);
            _focusTab = TabId(Views[chosen]);
        }
    }

    // The address bar names the view and the element chosen. A new element adds a step to go back to; another view
    // replaces the step, so that going through the tabs with the arrow keys does not fill the history.
    private void WriteAddress(bool replace)
    {
        var address = new PageAddress(_view, Selection.Address, _scope.Address);
        if (address != _inAddressBar)
        {
            _inAddressBar = address;
            Navigation.NavigateTo(address.ApplyTo(Navigation.Uri), new NavigationOptions { ReplaceHistoryEntry = replace });
        }
    }

    private static string Report(OpenedTaskData set) => set.Describe(set.Diagnostics);

    // A view the details lead to, e.g. the problems from the set's overview: shown, and continued at its heading.
    private void ShowView(WorkspaceView view)
    {
        if (ViewHeading(view) is { } heading)
        {
            GoTo(view, heading);
        }
        else
        {
            ChooseView(view);
        }
    }

    // The Devices view is shown at the chosen device's card, if it is shown, else at the view's heading.
    private string? ViewHeading(WorkspaceView view) => view switch
    {
        WorkspaceView.Problems => Diagnostics,
        WorkspaceView.Devices => Session.Current is { } current && Selection.In(current)?.Element is IsoDevice device
            ? DevicesView.HeadingId(current.Set.TaskData.Devices.IndexOf(device))
            : DevicesHeading,
        WorkspaceView.Files => "files-heading",
        _ => null,
    };

    private const string DevicesHeading = "devices-heading";

    // A jump, e.g. from a diagnostic or a list: choose the element and continue at its values, in narrow windows in the
    // details' drawer.
    private void ShowElement(ElementTarget target)
    {
        SelectElement(target);
        ShowDetails();
    }

    // The details of what is chosen, e.g. with the map popup's Details: in narrow windows they open as a drawer.
    private void ShowDetails()
    {
        if (_narrow)
        {
            _drawer = Drawer.Details;
        }

        _model?.FocusDetails();
    }

    // Chosen in the navigator or a view's list: in narrow windows the details open, where the wide layout shows them
    // beside the list.
    private void ChooseFromList(ElementTarget target)
    {
        SelectElement(target);
        if (_narrow)
        {
            ShowDetails();
        }
    }

    // Chosen in the problems' list, like in the other lists, and the details show it at the value it is about.
    private void ChooseProblem((ElementTarget Target, DiagnosticEntry Problem) choice)
    {
        ChooseFromList(choice.Target);
        _model?.ShowProblem(choice.Problem);
    }

    // Chosen in the tree: the element also narrows the views. A new scope adds a step to go back to, also if the element
    // was chosen already.
    private void ChooseFromTree(ElementTarget target)
    {
        if (Session.Current is { } current)
        {
            _scope.Select(current, new ElementTarget(target.Element, null));
        }

        ChooseFromList(target);
        WriteAddress(replace: false);
    }

    // What the page last said about the scope, and for which set and element: said when the element changes in a set, not
    // when another file opens.
    private SourceListing? _statusSource;
    private ElementAddress? _statusScope;
    private string? _statusText;

    private string? ScopeStatus(OpenedTaskData set)
    {
        // By its address: a conversion's revision has other element objects for the same scope.
        var scope = _scope.In(set)?.Element;
        var address = scope is null ? null : _scope.Address;
        if (!ReferenceEquals(set.Source, _statusSource))
        {
            _statusText = null;
        }
        else if (address != _statusScope)
        {
            _statusText = scope is null
                ? "The views show everything again."
                : $"The views are narrowed to what relates to {ModelTree.Kind(scope).ToLowerInvariant()} {ModelTree.Name(scope)}.";
        }

        (_statusSource, _statusScope) = (set.Source, address);
        return _statusText;
    }

    // What the views are narrowed to in a set, e.g. the revision shown now; null for nothing.
    private ScopeContents? ScopeIn(OpenedTaskData set) =>
        _scope.In(set)?.Element is { } scope ? _related.Of(set).Of(scope) : null;

    // The devices the TimeLogs log have been read: the views narrowed to a scope relate them now too.
    private void OnRelatedChanged() => _ = InvokeAsync(StateHasChanged);

    // "Show all" in a view's bar: nothing narrowed, the chosen element stays. The bar and its button go, so the focus
    // moves to the view's heading.
    private void ShowAll(string headingId)
    {
        _scope.Select(null);
        WriteAddress(replace: false);
        _focusHeading = headingId;
    }

    // The set's row in the tree: nothing chosen, nothing narrowed.
    private void ChooseSetFromList()
    {
        _scope.Select(null);
        ChooseSet();
        WriteAddress(replace: false);
        if (_narrow)
        {
            ShowDetails();
        }
    }

    private void SelectElement(ElementTarget target)
    {
        if (Session.Current is { } current)
        {
            _mapView?.Follow(target.Element);
            Selection.Select(current, target);
        }
    }

    // The set itself chosen, e.g. its row in the navigator: no element.
    private void ChooseSet()
    {
        _mapView?.Follow(null);
        Selection.Select(null);
    }

    // Back and forward step through the choices. A choice made by going back or forward is already in the address.
    private void OnSelectionChanged()
    {
        WriteAddress(_replaceAddress);
        _ = InvokeAsync(StateHasChanged);
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => FollowAddress(e.Location);

    // Shows what the address names, e.g. after going back. An address written differently, e.g. with %2F for /, is
    // written again as the page writes it, in place of the step rather than as a new one.
    private void FollowAddress(string uri)
    {
        _inAddressBar = PageAddress.FromUri(uri);
        if (_closed)
        {
            // Going back to a step in the closed set: nothing of it is kept for the next one.
            WriteAddress(replace: true);
            return;
        }

        if (_inAddressBar != new PageAddress(null, null) && _inAddressBar.ApplyTo(uri) is var written && written != uri)
        {
            Navigation.NavigateTo(written, new NavigationOptions { ReplaceHistoryEntry = true });
        }

        _view = _inAddressBar.View;
        // The scope first: choosing the element writes the address, which must already name the scope, or it would be
        // written as a new step. (Likewise in ChooseFromTree and ChooseSetFromList.)
        _scope.Select(_inAddressBar.Scope);
        Selection.Select(_inAddressBar.Select);
        ForgetMissing();
        _ = InvokeAsync(StateHasChanged);
    }

    // A set without the chosen element or the scope, e.g. after a conversion removed it: choose none, or narrow to
    // nothing, replacing the address rather than adding a step to go back to.
    private void ForgetMissing()
    {
        if (Session.Current is not { } current)
        {
            return;
        }

        // The views narrow to a main element only, not e.g. to a crop type an address may name.
        var scopeMissing = _scope.Address is not null && !(_scope.In(current) is { } scope && ModelTree.IsMain(scope.Element));
        if (scopeMissing)
        {
            _scope.Select(null);
        }

        if (Selection.Address is not null && Selection.In(current) is null)
        {
            Forget();
        }
        else if (scopeMissing)
        {
            WriteAddress(replace: true);
        }
    }

    private void Forget() => ReplaceSelection(null);

    // Chooses an element, or none, without a step to go back to.
    private void ReplaceSelection(ElementAddress? address)
    {
        _replaceAddress = true;
        try
        {
            Selection.Select(address);
        }
        finally
        {
            _replaceAddress = false;
        }
    }

    // Version 3 converts to 4 and back; the library converts no other version.
    private static IsoVersion? ConvertTo(OpenedTaskData set) => set.Set.TaskData.VersionMajor switch
    {
        IsoVersion.V4 => IsoVersion.V3,
        IsoVersion.V3 => IsoVersion.V4,
        _ => null,
    };

    // What the line under the navigator's search says about the conversion and the changes.
    private static string ChangeText(OpenedTaskData set)
    {
        var parts = new List<string>(2);
        if (set.Conversion is { } conversion)
        {
            parts.Add(ConvertDialog.Outcome(conversion));
        }

        if (set.Changes.Count > 0)
        {
            parts.Add($"{Counts.Changes(set.Changes.Count)} in this tab{(set.HasChangesNotDownloaded ? ", not downloaded" : "")}");
        }

        // The conversion's outcome ends with a full stop.
        return string.Join(" ", parts);
    }

    // What the navigator's actions and notes show besides the set: they change with the session, which the navigator
    // does not watch.
    private (SessionActivity, bool, object?, string?, string?, bool) SlotState(OpenedTaskData set) =>
        (Session.Activity, Session.Busy, Session.LastSave, Session.SaveFailure, Session.ValidationFailure, set.HasChangesNotDownloaded);

    // Moves the focus into the navigator: to the chosen element's row, or else the set's, where the set's name is. In a
    // narrow window with the navigator closed, to the button that opens it.
    private void FocusSet()
    {
        if (_narrow && _drawer != Drawer.Navigator)
        {
            _focusToggle = _navigatorToggle;
        }
        else
        {
            _navigator?.FocusTree();
        }
    }

    // Reads the opened file or folder again. The button leaves with the conversion or the changes: continue from the
    // set's row in the navigator. It does not ask first, unlike opening another set: dropping them is what it is for, and its hint
    // says so.
    private async Task BackAsync()
    {
        // Like the other buttons, it waits for what is running; reading the original then would be refused anyway.
        if (Session.Busy)
        {
            return;
        }

        if (Session.Current is { } current && await Session.OpenAsync(current.Name, () => TaskDataOpener.ReopenAsync(current)))
        {
            FocusSet();
        }
    }

    // The logo's link was clicked: closes the set, which shows the homepage again, if the user says so. With a key held,
    // the browser opens the homepage elsewhere, e.g. in a new tab, and the set stays open.
    private async Task LeaveAsync(MouseEventArgs click)
    {
        if (click.CtrlKey || click.ShiftKey || click.MetaKey || click.AltKey)
        {
            return;
        }

        // Like the other buttons, it waits for what is running.
        if (!Session.Busy && await Unsaved.MayCloseAsync())
        {
            Session.Close();
        }
    }

    // The homepage is outside the app: its script brings it up to date and moves the focus there.
    private async Task ReturnToHomepageAsync()
    {
        try
        {
            await using var home = await JS.InvokeAsync<IJSObjectReference>("import", "./js/home.js");
            await home.InvokeVoidAsync("shown");
        }
        catch (JSException)
        {
            // Without the script the homepage shows all the same.
        }
    }

    // Opens another set of the same zip file or folder, from the list of files, which it replaces: continue from the
    // new set's row in the navigator.
    private async Task OpenSetAsync(SourceSet set)
    {
        // While busy the session says why it does not open it, as for another file.
        if (Session.Current?.Sets is not { } sets || (!Session.Busy && !await Unsaved.MayOpenAsync(sets.NameOf(set))))
        {
            return;
        }

        if (await Session.OpenAsync(sets.NameOf(set), () => sets.OpenAsync(set)))
        {
            FocusSet();
        }
    }

    // Shows a view and moves the focus to a heading in it, once it is shown.
    private void GoTo(WorkspaceView view, string headingId)
    {
        ChooseView(view);
        _focusHeading = headingId;
        StateHasChanged();
    }

    private static string TabId(WorkspaceView view) => $"tab-{PageAddress.Name(view)}";

    // The first of the elements that is shown, e.g. a view's tab, or the View menu's button where the tabs are hidden.
    private async Task FocusShownAsync(params string[] ids)
    {
        try
        {
            _page ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
            await _page.InvokeVoidAsync("focusShown", (object)ids);
        }
        catch (JSException)
        {
            // Without the script the focus stays where it is; the view is shown all the same.
        }
    }

    private async Task FocusAsync(string id)
    {
        try
        {
            _page ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
            // A device's card may be past those shown: then the view's heading.
            await _page.InvokeVoidAsync("focus", id, id.StartsWith("device-", StringComparison.Ordinal) ? DevicesHeading : null);
        }
        catch (JSException)
        {
            // Without the script the focus stays where it is; the view is shown all the same.
        }
    }

    // The names and units of DDIs, in every panel that shows DDIs.
    private void OnNamesChanged() => StateHasChanged();

    private void OnChanged()
    {
        // Another file opened: what was chosen in the previous one is not chosen in it, even if it has an element of the
        // same name. An address followed before the first open, e.g. a shared link, is kept for it.
        if (Session.Current is { } current)
        {
            if (!ReferenceEquals(_shownSource, current.Source))
            {
                // The choice changes once: an address written in between would be followed, and undo the later one.
                var opensAt = PageAddress.OpensAt(current) is { } task ? ElementAddress.Of(current.Set, new ElementTarget(task, null)) : null;
                if (_shownSource is not null)
                {
                    // E.g. opened from the navigator's drawer: the new set is shown with the drawers closed.
                    _drawer = Drawer.None;
                    // It opens on the view that suits it best.
                    _view = null;
                    _scope.Select(null);
                    ReplaceSelection(opensAt);
                    WriteAddress(replace: true);
                }
                else if (opensAt is not null && Selection.In(current) is null)
                {
                    ReplaceSelection(opensAt);
                }
            }

            _shownSource = current.Source;
            _closed = false;
        }
        else if (_shownSource is not null)
        {
            // Closed: nothing chosen in the set is kept for the next one, nor in the address.
            _shownSource = null;
            _closed = true;
            _drawer = Drawer.None;
            _view = null;
            _scope.Select(null);
            ReplaceSelection(null);
            WriteAddress(replace: true);
        }

        _related.Keep(Session.Current);
        ForgetMissing();
        _ = InvokeAsync(StateHasChanged);
    }
}

/// <summary>Which pane is open as a drawer in narrow windows.</summary>
internal enum Drawer
{
    None,
    Navigator,
    Details,
}
