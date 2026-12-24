using System.Globalization;
using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Explorer.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Components;

public sealed partial class FileOpener : IAsyncDisposable
{
    // More files than any export folder holds; Blazor refuses a choice of more files than the limit given.
    private const int MaxFolderFiles = 100_000;

    private InputFile? _fileInput;
    private InputFile? _folderInput;
    private IconMenu? _menu;
    private IJSObjectReference? _files;

    [Inject]
    private TaskDataSession Session { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private UnsavedChanges Unsaved { get; set; } = null!;

    /// <summary>
    /// Whether to render only the hidden inputs the static homepage hands a chosen file or folder to, rather than an
    /// icon with the two choices in a menu, as beside an open set.
    /// </summary>
    [Parameter]
    public bool Handover { get; set; }

    public async ValueTask DisposeAsync()
    {
        if (_files is not null)
        {
            try
            {
                await _files.DisposeAsync();
            }
            catch (JSException)
            {
                // Nothing to release if the browser already dropped it.
            }
        }
    }

    private async Task OpenFileAsync(InputFileChangeEventArgs e)
    {
        // A cancelled dialog reports a change without files.
        if (e.FileCount == 0)
        {
            return;
        }

        var file = e.File;
        await ClearAsync(_fileInput);
        await CloseMenuAsync();
        if (!Session.Busy && !await Unsaved.MayOpenAsync(file.Name))
        {
            return;
        }

        await Session.OpenAsync(file.Name, async () =>
        {
            // The library enforces its own size limits, so the browser stream may be as long as the file.
            await using var stream = file.OpenReadStream(maxAllowedSize: file.Size);
            return await TaskDataOpener.OpenFileAsync(file.Name, file.Size, stream);
        });
    }

    // A choice made in the menu: it closes, and the focus goes back to its icon.
    private Task CloseMenuAsync() => _menu?.CloseAsync() ?? Task.CompletedTask;

    // The picker gives the focus back to the menu's button, which has it when the picker opens.
    private async Task ChooseAnotherSetAsync()
    {
        if (!Session.Busy)
        {
            await CloseMenuAsync();
            Session.ChooseAnotherSet();
        }
    }

    private async Task OpenFolderAsync(InputFileChangeEventArgs e)
    {
        if (e.FileCount == 0)
        {
            return;
        }

        if (e.FileCount > MaxFolderFiles)
        {
            await ClearAsync(_folderInput);
            await Session.OpenAsync("The folder", () => Task.FromResult(new OpenOutcome("The folder", null,
                string.Create(CultureInfo.InvariantCulture, $"It holds more than {MaxFolderFiles:N0} files, too many for an export folder."))));
            return;
        }

        // Read the paths before the choice is cleared.
        var files = e.GetMultipleFiles(MaxFolderFiles);
        var paths = await RelativePathsAsync(files);
        await ClearAsync(_folderInput);
        await CloseMenuAsync();
        var folderFiles = files
            .Select((file, i) => new FolderFile(paths[i], file.Size, () => file.OpenReadStream(maxAllowedSize: file.Size)))
            .ToList();
        var name = TaskDataOpener.FolderName(folderFiles);
        if (!Session.Busy && !await Unsaved.MayOpenAsync(name))
        {
            return;
        }

        await Session.OpenAsync(name, () => TaskDataOpener.OpenFolderAsync(folderFiles));
    }

    // The app's small script for file inputs, or null if the browser could not load it.
    private async Task<IJSObjectReference?> FilesModuleAsync()
    {
        try
        {
            return _files ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/files.js");
        }
        catch (JSException)
        {
            return null;
        }
    }

    // Clears the input's choice, so that choosing the same file again opens it again. If that fails, only choosing the
    // same file again does nothing.
    private async Task ClearAsync(InputFile? input)
    {
        if (input?.Element is { } element && await FilesModuleAsync() is { } files)
        {
            try
            {
                await files.InvokeVoidAsync("clear", element);
            }
            catch (JSException)
            {
            }
        }
    }

    // The paths below the chosen folder. Without them (an old browser, or the list changed meanwhile) the plain names
    // are used: the library still finds TASKDATA.XML among them, but cannot tell which folder each file was in.
    private async Task<IReadOnlyList<string>> RelativePathsAsync(IReadOnlyList<IBrowserFile> files)
    {
        if (await FilesModuleAsync() is { } module)
        {
            try
            {
                var paths = await module.InvokeAsync<string[]>("relativePaths", _folderInput!.Element);
                if (paths.Length == files.Count)
                {
                    return paths;
                }
            }
            catch (JSException)
            {
            }
        }

        return [.. files.Select(f => f.Name)];
    }
}
