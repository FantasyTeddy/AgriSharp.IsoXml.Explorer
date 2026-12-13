using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Services;

/// <summary>
/// A choice the user switches on or off, on unless switched off, and kept in the browser by a script that exports
/// <c>isOn()</c> and <c>set(on)</c>. Shared by every switch on the page, so that they agree.
/// </summary>
public abstract class StoredSwitch(IJSRuntime js, string modulePath)
{
    private IJSObjectReference? _module;
    private Task? _restoring;
    private bool _chosen;

    /// <summary>Raised when the choice changed, by the user or once the stored one is read.</summary>
    public event Action? Changed;

    /// <summary>Whether it is on. Until the stored choice is read, on.</summary>
    public bool On { get; private set; } = true;

    /// <summary>Reads the choice kept from an earlier visit, once; a choice made meanwhile wins.</summary>
    public Task RestoreAsync() => _restoring ??= ReadAsync();

    /// <summary>Switches it on or off, and keeps the choice.</summary>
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
                // Those who follow the choice are told through Changed all the same.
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
            // The switches then show the default, on.
        }
    }

    private async Task<IJSObjectReference?> ModuleAsync()
    {
        try
        {
            return _module ??= await js.InvokeAsync<IJSObjectReference>("import", modulePath);
        }
        catch (JSException)
        {
            return null;
        }
    }
}
