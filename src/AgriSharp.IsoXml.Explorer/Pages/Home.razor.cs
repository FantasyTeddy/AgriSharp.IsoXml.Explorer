using AgriSharp.IsoXml.Explorer.Components;
using AgriSharp.IsoXml.Explorer.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Pages;

public sealed partial class Home : IDisposable
{
    private (OpenedTaskData Set, TaskDataSummary Summary)? _summary;
    private ElementReference _setHeading;
    private ModelView? _model;
    private IJSObjectReference? _page;

    private const string Tasks = "tasks-heading";
    private const string Fields = "fields-heading";
    private const string Diagnostics = "diagnostics-heading";
    private const string Details = "model-heading";
    private const string Conversion = "conversion-heading";

    [Inject]
    private IJSRuntime JS { get; set; } = null!;
    private bool _wasOpen;

    [Inject]
    private TaskDataSession Session { get; set; } = null!;

    public void Dispose() => Session.Changed -= OnChanged;

    protected override void OnInitialized()
    {
        Session.Changed += OnChanged;
        _wasOpen = Session.Current is not null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The first open replaces the start page, and with it the input that had the focus: move the focus to the
        // set's heading, so that keyboard and screen reader users continue from there.
        if (!_wasOpen && Session.Current is not null)
        {
            _wasOpen = true;
            await _setHeading.FocusAsync();
        }
    }

    private static string Report(OpenedTaskData set) =>
        (set.ValidatedAt is null ? "When read: " : "After validation: ") + DiagnosticList.Describe(set.Diagnostics);

    // Summarized once per opened set, not on every render.
    private TaskDataSummary Summary(OpenedTaskData set)
    {
        if (_summary is not { } cached || !ReferenceEquals(cached.Set, set))
        {
            _summary = (set, TaskDataSummary.Create(set.Set, set.Source, set.Conversion is not null, set.LoadDiagnostics));
        }

        return _summary.Value.Summary;
    }

    private void ShowElement(ElementTarget target) => _model?.Show(target);

    // Version 3 converts to 4 and back; the library converts no other version.
    private static IsoVersion? ConvertTo(OpenedTaskData set) => set.Set.TaskData.VersionMajor switch
    {
        IsoVersion.V4 => IsoVersion.V3,
        IsoVersion.V3 => IsoVersion.V4,
        _ => null,
    };

    // Shows what converting would change, in the Conversion panel, and continues there.
    private async Task PreviewAsync(IsoVersion version)
    {
        // Like the other buttons, it waits for what is running.
        if (Session.Busy)
        {
            return;
        }

        await Session.PreviewConversionAsync(version);
        if (Session.ShowsConversion)
        {
            await GoToAsync(Conversion);
        }
    }

    // Reads the opened file or folder again. The button leaves with the conversion: continue from the set's heading.
    private async Task BackAsync()
    {
        // Like the other buttons, it waits for what is running; reading the original then would be refused anyway.
        if (Session.Busy)
        {
            return;
        }

        if (Session.Current is { } current && await Session.OpenAsync(current.Name, () => TaskDataOpener.ReopenAsync(current)))
        {
            await _setHeading.FocusAsync();
        }
    }

    private Task<bool> TryAsync(bool withProblems) =>
        Session.OpenAsync(
            Examples.ExampleFiles.Name(withProblems),
            () => TaskDataOpener.OpenExampleAsync(withProblems));

    // Moves the focus to a panel's heading, as following a link to it would.
    private async Task GoToAsync(string headingId)
    {
        try
        {
            _page ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
            await _page.InvokeVoidAsync("focus", headingId);
        }
        catch (JSException)
        {
            // Without the script the link does nothing; the panels are still there to scroll to.
        }
    }

    private void OnChanged() => _ = InvokeAsync(StateHasChanged);
}
