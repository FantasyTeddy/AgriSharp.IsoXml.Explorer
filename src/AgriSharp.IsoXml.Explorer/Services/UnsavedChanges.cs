using AgriSharp.IsoXml.Explorer.Core;
using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Services;

/// <summary>
/// Keeps changes that no download holds yet from being lost unnoticed: while there are any, the browser asks before the
/// tab is closed or reloaded, and opening another set or closing the open one asks first (js/page.js).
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

    /// <summary>Whether the open set may be closed, as for <see cref="MayOpenAsync"/>.</summary>
    public Task<bool> MayCloseAsync() => MayDropAsync($"Close {_session.Current?.Name}");

    // Asks whether to do what drops the changes, e.g. "Open other.zip".
    private async Task<bool> MayDropAsync(string action)
    {
        if (_session.Current is not { HasChangesNotDownloaded: true } current)
        {
            return true;
        }

        try
        {
            _page ??= await _js.InvokeAsync<IJSObjectReference>("import", "./js/page.js");
            return await _page.InvokeAsync<bool>(
                "ask",
                $"{action} and drop the {Counts.Changes(current.Changes.Count)} made in this tab? No download holds {(current.Changes.Count == 1 ? "it" : "them")} yet.");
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
