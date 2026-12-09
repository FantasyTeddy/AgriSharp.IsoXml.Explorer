using System.Globalization;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The task data the user has open, shared by the app's pages. Opening a new file or folder replaces it, and so does
/// converting the set (see <see cref="OpenedTaskData"/>). One thing is done at a time (<see cref="Activity"/>); other
/// requests meanwhile are ignored.
/// </summary>
public sealed class TaskDataSession
{
    /// <summary>Raised whenever the state changes.</summary>
    public event Action? Changed;

    /// <summary>The open set, if any.</summary>
    public OpenedTaskData? Current { get; private set; }

    /// <summary>What the session is doing.</summary>
    public SessionActivity Activity { get; private set; }

    /// <summary>The name of the file or folder being read, or <see langword="null"/> if nothing is being read.</summary>
    public string? Reading { get; private set; }

    /// <summary>Why the last validation stopped, as a sentence for the user, until the next validation or set.</summary>
    public string? ValidationFailure { get; private set; }

    /// <summary>
    /// What converting the open set would change, from <see cref="PreviewConversionAsync"/>, until the user converts or
    /// cancels, or another set is opened. With errors (<see cref="ConversionReport.Refused"/>), why it cannot be converted.
    /// </summary>
    public ConversionReport? Preview { get; private set; }

    /// <summary>Why the last preview or conversion could not be done, as sentences for the user, until the next one or set.</summary>
    public string? ConversionFailure { get; private set; }

    /// <summary>
    /// Whether there is anything about converting the open set to show: a preview, a conversion under way or failed, or
    /// the conversion that made it.
    /// </summary>
    public bool ShowsConversion =>
        Current is { } current
        && (current.Conversion is not null || Preview is not null || ConversionFailure is not null
            || Activity is SessionActivity.Previewing or SessionActivity.Converting);

    /// <summary>The name of the last file saved for a download and what saving reported, until the next save, conversion or set.</summary>
    public (string FileName, IReadOnlyList<DiagnosticEntry> Report)? LastSave { get; private set; }

    /// <summary>Why the last download failed, as a sentence for the user, until the next save, conversion or set.</summary>
    public string? SaveFailure { get; private set; }

    /// <summary>Whether the session is doing something, and so ignores other requests.</summary>
    public bool Busy => Activity != SessionActivity.None;

    /// <summary>The outcome of the last attempt to open something that failed, until the next attempt.</summary>
    public OpenOutcome? Failure { get; private set; }

    /// <summary>Opens a file or folder, unless one is being read already.</summary>
    /// <param name="name">The name of the file or folder, shown while it is read.</param>
    /// <param name="open">Reads it, e.g. with <see cref="TaskDataOpener"/>.</param>
    /// <returns>Whether it was opened.</returns>
    public async Task<bool> OpenAsync(string name, Func<Task<OpenOutcome>> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (Activity == SessionActivity.Reading)
        {
            return false;
        }

        if (Busy)
        {
            // The busy state is shown in a panel, possibly out of view: say why the choice is ignored.
            Failure = OpenOutcome.Failure(name, Activity switch
            {
                SessionActivity.Validating => "The open set is being validated. Choose it again when validation has finished.",
                SessionActivity.Saving => "The open set is being saved for a download. Choose it again when the download has started.",
                SessionActivity.Previewing => "What converting the open set would change is being worked out. Choose it again when that has finished.",
                _ => "The open set is being converted. Choose it again when the conversion has finished.",
            });
            Changed?.Invoke();
            return false;
        }

        Activity = SessionActivity.Reading;
        Reading = name;
        Failure = null;
        Changed?.Invoke();
        try
        {
            var outcome = await open().ConfigureAwait(false);
            if (outcome.Opened is { } opened)
            {
                await opened.ReadFieldsAsync().ConfigureAwait(false);

                // A failed attempt keeps the set that was open, so that nothing is lost by choosing a wrong file.
                Current = opened;
                ValidationFailure = null;
                Preview = null;
                ConversionFailure = null;
                LastSave = null;
                SaveFailure = null;
            }
            else
            {
                Failure = outcome;
            }

            return outcome.Opened is not null;
        }
        finally
        {
            Activity = SessionActivity.None;
            Reading = null;
            Changed?.Invoke();
        }
    }

    /// <summary>Validates the open set and adds the result to its diagnostics. Does nothing while busy.</summary>
    /// <param name="timeProvider">The clock for the time of validation; the system clock if not given.</param>
    public async Task ValidateAsync(TimeProvider? timeProvider = null)
    {
        if (Current is not { } current || Busy)
        {
            return;
        }

        Activity = SessionActivity.Validating;
        ValidationFailure = null;
        Changed?.Invoke();
        try
        {
            // Validation runs without a break on a single-threaded host such as the browser: let the page show that
            // it started first.
            await Task.Delay(1).ConfigureAwait(false);
            var result = await current.Set.ValidateAsync().ConfigureAwait(false);
            current.SetValidation(result.Diagnostics, (timeProvider ?? TimeProvider.System).GetLocalNow());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // E.g. a point file of the set that cannot be read.
            ValidationFailure = ErrorText.For(ex);
        }
        finally
        {
            Activity = SessionActivity.None;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Works out what converting the open set to another version would change, without changing it, and shows it as
    /// <see cref="Preview"/>. Does nothing while busy.
    /// </summary>
    /// <param name="version">The version to convert to: 3 or 4.</param>
    public async Task PreviewConversionAsync(IsoVersion version)
    {
        if (Current is not { } current || Busy)
        {
            return;
        }

        Activity = SessionActivity.Previewing;
        Preview = null;
        ConversionFailure = null;
        Changed?.Invoke();
        try
        {
            // The preview runs without a break on a single-threaded host such as the browser: let the page show that it
            // started first.
            await Task.Delay(1).ConfigureAwait(false);
            var from = VersionText(current.Set);
            var result = await current.Set.PreviewConversionAsync(version).ConfigureAwait(false);
            Preview = ConversionReport.Create(from, version, result.Diagnostics);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // E.g. a point file that cannot be read.
            ConversionFailure = "What converting would change could not be worked out; nothing changed. " + ErrorText.For(ex);
        }
        finally
        {
            Activity = SessionActivity.None;
            Changed?.Invoke();
        }
    }

    /// <summary>Closes the preview without converting.</summary>
    public void CancelPreview()
    {
        if (Preview is null && ConversionFailure is null)
        {
            return;
        }

        Preview = null;
        ConversionFailure = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Converts the open set to another version, in place, and validates the result. If the conversion is done, the
    /// set is replaced by its revision (<see cref="OpenedTaskData.Conversion"/>); if it is refused, the set stays as it
    /// is and <see cref="Preview"/> says why. Does nothing while busy.
    /// </summary>
    /// <param name="version">The version to convert to: 3 or 4.</param>
    /// <param name="timeProvider">The clock for the time of validation; the system clock if not given.</param>
    public async Task ConvertAsync(IsoVersion version, TimeProvider? timeProvider = null)
    {
        if (Current is not { } current || Busy)
        {
            return;
        }

        Activity = SessionActivity.Converting;
        Preview = null;
        ConversionFailure = null;
        LastSave = null;
        SaveFailure = null;
        Changed?.Invoke();
        Action? release = null;
        try
        {
            // Conversion and validation run without a break on a single-threaded host such as the browser: let the
            // page show that the conversion started first.
            await Task.Delay(1).ConfigureAwait(false);
            // A grid the map reads must not change under it.
            release = await current.HoldForChangeAsync().ConfigureAwait(false);
            var from = VersionText(current.Set);
            ConversionResult result;
            try
            {
                result = await current.Set.ConvertAsync(version).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // E.g. a point file that cannot be read. Nothing changed.
                ConversionFailure = "The conversion could not be done; nothing changed. " + ErrorText.For(ex);
                return;
            }

            var report = ConversionReport.Create(from, version, result.Diagnostics);
            if (report.Refused)
            {
                Preview = report;
                return;
            }

            // The set has changed: from here on, only its revision describes it.
            var revision = current.Converted(report);
            await revision.ReadFieldsAsync().ConfigureAwait(false);
            Current = revision;
            ValidationFailure = null;
            try
            {
                var validation = await revision.Set.ValidateAsync().ConfigureAwait(false);
                revision.SetValidation(validation.Diagnostics, (timeProvider ?? TimeProvider.System).GetLocalNow());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ValidationFailure = ErrorText.For(ex);
            }
        }
        finally
        {
            release?.Invoke();
            Activity = SessionActivity.None;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Saves the open set for a download, as it is, problems included. Does nothing while busy.
    /// </summary>
    /// <returns>The saved file, or <see langword="null"/> if nothing was saved (see <see cref="SaveFailure"/>).</returns>
    public async Task<SavedFile?> SaveAsync(DownloadFormat format)
    {
        if (Current is not { } current || Busy)
        {
            return null;
        }

        Activity = SessionActivity.Saving;
        LastSave = null;
        SaveFailure = null;
        Changed?.Invoke();
        try
        {
            // Preparing the XML files runs without a break on a single-threaded host: let the page show it first.
            await Task.Delay(1).ConfigureAwait(false);
            var saved = await TaskDataDownload.SaveAsync(current, format).ConfigureAwait(false);
            LastSave = (saved.FileName, saved.Report);
            return saved;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // E.g. a file of the set that cannot be read.
            SaveFailure = "The download could not be prepared. " + ErrorText.For(ex);
            return null;
        }
        finally
        {
            Activity = SessionActivity.None;
            Changed?.Invoke();
        }
    }

    private static string VersionText(TaskDataSet set) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)set.TaskData.VersionMajor}.{set.TaskData.VersionMinor}");

    /// <summary>Records that the browser did not take a saved file, so that the page does not say it is downloading.</summary>
    /// <param name="reason">Why, as the browser reported it.</param>
    public void DownloadFailed(string reason)
    {
        LastSave = null;
        SaveFailure = "The browser did not take the download. " + reason;
        Changed?.Invoke();
    }
}

/// <summary>What a <see cref="TaskDataSession"/> is doing.</summary>
public enum SessionActivity
{
    /// <summary>Nothing: it takes requests.</summary>
    None,

    /// <summary>Reading a file or folder.</summary>
    Reading,

    /// <summary>Validating the open set.</summary>
    Validating,

    /// <summary>Working out what converting the open set would change.</summary>
    Previewing,

    /// <summary>Converting the open set, and validating the result.</summary>
    Converting,

    /// <summary>Saving the open set for a download.</summary>
    Saving,
}
