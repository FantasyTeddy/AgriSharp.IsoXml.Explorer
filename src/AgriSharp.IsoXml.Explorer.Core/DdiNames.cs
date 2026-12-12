using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>An isobus.net export as the browser keeps it.</summary>
/// <param name="FileName">The name of the file it was loaded from.</param>
/// <param name="Content">The file as it was read.</param>
public sealed record StoredExport(string FileName, byte[] Content);

/// <summary>Where the browser keeps the export the user loaded, so that it is read again on the next visit.</summary>
public interface IExportStore
{
    /// <summary>The kept export, or <see langword="null"/> if none is kept.</summary>
    /// <exception cref="ExportStoreException">The browser's storage cannot be read.</exception>
    Task<StoredExport?> ReadAsync();

    /// <summary>Keeps an export in place of the one kept before.</summary>
    /// <exception cref="ExportStoreException">The browser's storage cannot be written, e.g. it is switched off.</exception>
    Task WriteAsync(StoredExport stored);

    /// <summary>Removes the kept export.</summary>
    /// <exception cref="ExportStoreException">The browser's storage cannot be written.</exception>
    Task DeleteAsync();
}

/// <summary>The browser's storage could not be used.</summary>
public sealed class ExportStoreException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// The DDI data dictionary the user loaded from the isobus.net export, for the names and units of DDIs. The app ships
/// no dictionary data: the user loads the export, which stays in this browser, and can forget it.
/// </summary>
public sealed class DdiNames(IExportStore store)
{
    /// <summary>
    /// The longest file read as an export. The complete export is under 1 MB (2026); a file far larger is not one.
    /// </summary>
    public const long LargestExport = 16 * 1_048_576;

    private bool _restored;
    private Task _restoring = Task.CompletedTask;

    /// <summary>Raised when the dictionary, its state or a failure changes.</summary>
    public event Action? Changed;

    /// <summary>The loaded dictionary, or <see langword="null"/> if none is loaded.</summary>
    public DdiDictionary? Dictionary { get; private set; }

    /// <summary>The name of the file the dictionary was loaded from.</summary>
    public string? FileName { get; private set; }

    /// <summary>What reading the export reported, e.g. a field that could not be read.</summary>
    public IReadOnlyList<Diagnostic> Warnings { get; private set; } = [];

    /// <summary>
    /// Whether an export is kept in this browser for the next visit, which <see cref="ForgetAsync"/> removes: the loaded
    /// one, or a kept one that could not be read. False if the storage failed.
    /// </summary>
    public bool Kept { get; private set; }

    /// <summary>Whether an export is being read, or the kept one looked up.</summary>
    public bool Busy { get; private set; }

    /// <summary>Why the last load or forget failed, or <see langword="null"/>.</summary>
    public string? Failure { get; private set; }

    /// <summary>Reads the export kept in this browser, if any; only once.</summary>
    public Task RestoreAsync()
    {
        if (!_restored)
        {
            _restored = true;
            _restoring = RestoreKeptAsync();
        }

        return _restoring;
    }

    private async Task RestoreKeptAsync()
    {
        Set(busy: true);
        try
        {
            if (await store.ReadAsync().ConfigureAwait(true) is { } stored && Dictionary is null)
            {
                var (dictionary, warnings) = await ParseAsync(stored.Content).ConfigureAwait(true);
                (Dictionary, FileName, Warnings, Kept) = (dictionary, stored.FileName, warnings, true);
            }
        }
        catch (ExportStoreException ex)
        {
            Failure = $"The DDI export kept in this browser could not be read. {ex.Message}";
        }
        catch (IsoXmlFormatException ex)
        {
            // Kept, but not readable any more: it can be forgotten, or replaced by loading another.
            Kept = true;
            Failure = $"The DDI export kept in this browser could not be read. {ex.Message}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // E.g. running out of memory while reading it. A load waits for the lookup: it must not fail with it.
            Failure = $"The DDI export kept in this browser could not be read. {ErrorText.For(ex)}";
        }
        finally
        {
            Set(busy: false);
        }
    }

    /// <summary>Reads an export the user chose and keeps it in this browser, in place of the one before.</summary>
    /// <param name="fileName">The name of the chosen file.</param>
    /// <param name="length">The file's length, if known: a file longer than <see cref="LargestExport"/> is refused.</param>
    /// <param name="open">Opens the file for reading.</param>
    public async Task LoadAsync(string fileName, long? length, Func<Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);

        // A file chosen while the kept export is looked up, e.g. at once after the page opened, follows it. The lookup
        // was started by this object on the same (the page's) context.
#pragma warning disable VSTHRD003
        await _restoring.ConfigureAwait(true);
#pragma warning restore VSTHRD003
        if (Busy)
        {
            return;
        }

        Failure = null;
        Set(busy: true);
        try
        {
            if (length > LargestExport)
            {
                Failure = $"{fileName} is larger than {LargestExport / 1_048_576} MiB; the complete isobus.net export is far smaller.";
                return;
            }

            byte[] content;
            try
            {
                var stream = open();
                await using (stream.ConfigureAwait(true))
                {
                    using var copy = new MemoryStream();
                    await stream.CopyToAsync(copy).ConfigureAwait(true);
                    content = copy.ToArray();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // E.g. the file was moved after it was chosen; the browser reports that in its own way.
                Failure = $"{fileName} could not be read. {ErrorText.For(ex)}";
                return;
            }

            DdiDictionary dictionary;
            IReadOnlyList<Diagnostic> warnings;
            try
            {
                (dictionary, warnings) = await ParseAsync(content).ConfigureAwait(true);
            }
            catch (IsoXmlFormatException ex)
            {
                Failure = $"{fileName} is not an isobus.net export of the data dictionary. {ex.Message}";
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // E.g. running out of memory while reading it.
                Failure = $"{fileName} could not be read. {ErrorText.For(ex)}";
                return;
            }

            (Dictionary, FileName, Warnings) = (dictionary, fileName, warnings);
            try
            {
                await store.WriteAsync(new StoredExport(fileName, content)).ConfigureAwait(true);
                Kept = true;
            }
            catch (ExportStoreException ex)
            {
                // An export kept before must not come back on the next visit in place of this one.
                Kept = false;
                Failure = $"The export could not be kept in this browser; its names are shown until the page is closed. {ex.Message}";
                try
                {
                    await store.DeleteAsync().ConfigureAwait(true);
                }
                catch (ExportStoreException)
                {
                    Kept = true;
                    Failure += " An export kept before may come back on the next visit; forget it to remove it.";
                }
            }
        }
        finally
        {
            Set(busy: false);
        }
    }

    /// <summary>Removes the export from this browser; DDIs are shown by number again.</summary>
    public async Task ForgetAsync()
    {
        if (Busy)
        {
            return;
        }

        Failure = null;
        Set(busy: true);
        try
        {
            await store.DeleteAsync().ConfigureAwait(true);
            (Dictionary, FileName, Warnings, Kept) = (null, null, [], false);
        }
        catch (ExportStoreException ex)
        {
            Failure = $"The export could not be removed from this browser. {ex.Message}";
        }
        finally
        {
            Set(busy: false);
        }
    }

    private static async Task<(DdiDictionary Dictionary, IReadOnlyList<Diagnostic> Warnings)> ParseAsync(byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        var loaded = await DdiDictionary.LoadIsobusNetExportAsync(stream).ConfigureAwait(true);
        return (loaded.Dictionary, loaded.Diagnostics);
    }

    private void Set(bool busy)
    {
        Busy = busy;
        Changed?.Invoke();
    }
}
