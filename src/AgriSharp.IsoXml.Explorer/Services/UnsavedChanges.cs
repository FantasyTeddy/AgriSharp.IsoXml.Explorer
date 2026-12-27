using AgriSharp.IsoXml.Explorer.Core;
using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Services;

/// <summary>
/// Keeps changes that no download holds yet from being lost unnoticed: while there are any, the browser asks before the
/// tab is closed or reloaded, and opening another set asks first (js/page.js). Closing the open one always asks.
/// </summary>
public sealed class UnsavedChanges
{
    private readonly TaskDataSession _session;
    private readonly IJSRuntime _js;
    private IJSObjectReference? _page;
    private bool _told;

    public UnsavedChanges(TaskDataSession session, IJSRuntime js)
    {
        _session = session;
        _js = js;
        _session.Changed += () => _ = TellAsync();
    }

    /// <summary>
    /// Whether another set, <paramref name="name"/>, may replace the open one: yes if the open one has no changes that
    /// no download holds, or if the user says so; also yes if the browser cannot ask.
    /// </summary>
    public Task<bool> MayOpenAsync(string name) => MayDropAsync($"Open {name}");

    /// <summary>
    /// Whether the open set may be closed: if the user says so, asked also without changes, as the file would have to be
    /// opened again after a click by mistake; also yes if the browser cannot ask.
    /// </summary>
    public Task<bool> MayCloseAsync() => _session.Current switch
    {
        null => Task.FromResult(true),
        { HasChangesNotDownloaded: true } current => MayDropAsync($"Close {current.Name}"),
        var current => AskAsync($"Close {current.Name} and go to the start page?"),
    };

    // Asks whether to do what drops the changes, e.g. "Open other.zip".
    private Task<bool> MayDropAsync(string action) =>
        _session.Current is { HasChangesNotDownloaded: true } current
            ? AskAsync($"{action} and drop the {Counts.Changes(current.Changes.Count)} made in this tab? No download holds {(current.Changes.Count == 1 ? "it" : "them")} yet.")
            : Task.FromResult(true);

    private async Task<bool> AskAsync(string question)
    {
        try
        {
            _page ??= await _js.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
            return await _page.InvokeAsync<bool>("ask", question);
        }
        catch (JSException)
        {
            return true;
        }
    }

    // Tells the page whether to ask before the tab is left, when that changes.
    private async Task TellAsync()
    {
        var unsaved = _session.Current is { HasChangesNotDownloaded: true };
        if (unsaved == _told)
        {
            return;
        }

        _told = unsaved;
        try
        {
            _page ??= await _js.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
            await _page.InvokeVoidAsync("keepOnLeaving", unsaved);
        }
        catch (JSException)
        {
            // Without the script the tab closes without asking, as before any change; the next change tries again.
            _told = !unsaved;
        }
    }
}
