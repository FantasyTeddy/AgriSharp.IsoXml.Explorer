using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Services;

/// <summary>
/// Whether the map loads its background from OpenFreeMap: on unless the user switched it off. Shared by every switch
/// on the page and the map, so that they agree; kept in the browser by js/basemap.js, which the map also reads.
/// </summary>
public sealed class BasemapChoice(IJSRuntime js)
{
    private IJSObjectReference? _module;
    private Task? _restoring;
    private bool _chosen;

    /// <summary>Raised when the choice changed, by the user or once the stored one is read.</summary>
    public event Action? Changed;

    /// <summary>Whether background maps are on. Until the stored choice is read, on, as the map assumes too.</summary>
    public bool On { get; private set; } = true;

    /// <summary>Reads the choice kept from an earlier visit, once; a choice made meanwhile wins.</summary>
    public Task RestoreAsync() => _restoring ??= ReadAsync();

    /// <summary>Switches background maps on or off, and keeps the choice.</summary>
    public async Task SetAsync(bool on)
    {
        _chosen = true;
        if (on == On)
        {
            return;
        }

        On = on;
        Changed?.Invoke();
        if (await ModuleAsync() is { } module)
        {
            try
            {
                await module.InvokeVoidAsync("set", on);
            }
            catch (JSException)
            {
                // The map is told through Changed all the same.
            }
        }
    }

    private async Task ReadAsync()
    {
        if (await ModuleAsync() is not { } module)
        {
            return;
        }

        try
        {
            var stored = await module.InvokeAsync<bool>("isOn");
            if (!_chosen && stored != On)
            {
                On = stored;
                Changed?.Invoke();
            }
        }
        catch (JSException)
        {
            // The switches then show the default, background maps on, as the map does.
        }
    }

    private async Task<IJSObjectReference?> ModuleAsync()
    {
        try
        {
            return _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/basemap.js");
        }
        catch (JSException)
        {
            return null;
        }
    }
}
