using AgriSharp.IsoXml.Explorer.Core;
using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Services;

/// <summary>Keeps the DDI export in this browser's IndexedDB (js/ddi-store.js).</summary>
public sealed class BrowserExportStore(IJSRuntime js) : IExportStore
{
    private IJSObjectReference? _module;

    public async Task<StoredExport?> ReadAsync()
    {
        var module = await ModuleAsync();
        try
        {
            return await module.InvokeAsync<string?>("readName") is { } name
                && await module.InvokeAsync<byte[]?>("readContent") is { } content
                    ? new StoredExport(name, content)
                    : null;
        }
        catch (JSException ex)
        {
            throw new ExportStoreException(FirstLine(ex), ex);
        }
    }

    public async Task WriteAsync(StoredExport stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var module = await ModuleAsync();
        try
        {
            await module.InvokeVoidAsync("write", stored.FileName, stored.Content);
        }
        catch (JSException ex)
        {
            throw new ExportStoreException(FirstLine(ex), ex);
        }
    }

    public async Task DeleteAsync()
    {
        var module = await ModuleAsync();
        try
        {
            await module.InvokeVoidAsync("remove");
        }
        catch (JSException ex)
        {
            throw new ExportStoreException(FirstLine(ex), ex);
        }
    }

    private async Task<IJSObjectReference> ModuleAsync()
    {
        try
        {
            return _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/ddi-store.js");
        }
        catch (JSException ex)
        {
            throw new ExportStoreException(FirstLine(ex), ex);
        }
    }

    // A script's message carries its stack after the first line.
    private static string FirstLine(JSException ex) => ex.Message.Split('\n')[0];
}
