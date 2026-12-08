using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Explorer.Core;
using Microsoft.AspNetCore.Components;

namespace AgriSharp.IsoXml.Explorer.Pages;

public sealed partial class Home : IDisposable
{
    private (OpenedTaskData Set, TaskDataSummary Summary)? _summary;
    private ElementReference _setHeading;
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

    private static string Plural(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    private static string LoadReport(OpenedTaskData set)
    {
        var errors = set.LoadDiagnostics.Count(d => d.Severity == DiagnosticSeverity.Error);
        var warnings = set.LoadDiagnostics.Count(d => d.Severity == DiagnosticSeverity.Warning);
        return (errors, warnings) switch
        {
            (0, 0) => "Loading reported no problems.",
            (_, 0) => $"Loading reported {Plural(errors, "error", "errors")}.",
            (0, _) => $"Loading reported {Plural(warnings, "warning", "warnings")}.",
            _ => $"Loading reported {Plural(errors, "error", "errors")} and {Plural(warnings, "warning", "warnings")}.",
        };
    }

    // Summarized once per opened set, not on every render.
    private TaskDataSummary Summary(OpenedTaskData set)
    {
        if (_summary is not { } cached || !ReferenceEquals(cached.Set, set))
        {
            _summary = (set, TaskDataSummary.Create(set.Set));
        }

        return _summary.Value.Summary;
    }

    private void OnChanged() => _ = InvokeAsync(StateHasChanged);
}
