using System.Globalization;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The task data the user has open, shared by the app's pages. Opening a new file or folder replaces it, and so does
/// converting the set (see <see cref="OpenedTaskData"/>). While one is being read or the set is validated or converted,
/// other requests are ignored.
/// </summary>
public sealed class TaskDataSession
{
    /// <summary>Raised whenever the state changes.</summary>
    public event Action? Changed;

    /// <summary>The open set, if any.</summary>
    public OpenedTaskData? Current { get; private set; }

    /// <summary>The name of the file or folder being read, or <see langword="null"/> if nothing is being read.</summary>
    public string? Reading { get; private set; }

    /// <summary>Whether the open set is being validated.</summary>
    public bool Validating { get; private set; }

    /// <summary>Why the last validation stopped, as a sentence for the user, until the next validation or set.</summary>
    public string? ValidationFailure { get; private set; }

    /// <summary>Whether the open set is being converted.</summary>
    public bool Converting { get; private set; }

    /// <summary>
    /// The last conversion of the open set that was refused, with why, until the next conversion or set. A refused
    /// conversion changes nothing, so the set stays as it is.
    /// </summary>
    public ConversionReport? Refusal { get; private set; }

    /// <summary>Why the last conversion could not be done, as a sentence for the user, until the next conversion or set.</summary>
    public string? ConversionFailure { get; private set; }

    /// <summary>The outcome of the last attempt to open something that failed, until the next attempt.</summary>
    public OpenOutcome? Failure { get; private set; }

    /// <summary>Opens a file or folder, unless one is being read already.</summary>
    /// <param name="name">The name of the file or folder, shown while it is read.</param>
    /// <param name="open">Reads it, e.g. with <see cref="TaskDataOpener"/>.</param>
    /// <returns>Whether it was opened.</returns>
    public async Task<bool> OpenAsync(string name, Func<Task<OpenOutcome>> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (Reading is not null)
        {
            return false;
        }

        if (Validating || Converting)
        {
            // The busy state is shown in a panel, possibly out of view: say why the choice is ignored.
            Failure = OpenOutcome.Failure(name, Validating
                ? "The open set is being validated. Choose it again when validation has finished."
                : "The open set is being converted. Choose it again when the conversion has finished.");
            Changed?.Invoke();
            return false;
        }

        Reading = name;
        Failure = null;
        Changed?.Invoke();
        try
        {
            var outcome = await open().ConfigureAwait(false);
            if (outcome.Opened is { } opened)
            {
                // A failed attempt keeps the set that was open, so that nothing is lost by choosing a wrong file.
                Current = opened;
                ValidationFailure = null;
                Refusal = null;
                ConversionFailure = null;
            }
            else
            {
                Failure = outcome;
            }

            return outcome.Opened is not null;
        }
        finally
        {
            Reading = null;
            Changed?.Invoke();
        }
    }

    /// <summary>Validates the open set and adds the result to its diagnostics. Does nothing while busy.</summary>
    /// <param name="timeProvider">The clock for the time of validation; the system clock if not given.</param>
    public async Task ValidateAsync(TimeProvider? timeProvider = null)
    {
        if (Current is not { } current || Reading is not null || Validating || Converting)
        {
            return;
        }

        Validating = true;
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
            Validating = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Converts the open set to another version, in place, and validates the result. If the conversion is done, the
    /// set is replaced by its revision (<see cref="OpenedTaskData.Conversion"/>); if it is refused, the set stays as it
    /// is and <see cref="Refusal"/> says why. Does nothing while busy.
    /// </summary>
    /// <param name="version">The version to convert to: 3 or 4.</param>
    /// <param name="timeProvider">The clock for the time of validation; the system clock if not given.</param>
    public async Task ConvertAsync(IsoVersion version, TimeProvider? timeProvider = null)
    {
        if (Current is not { } current || Reading is not null || Validating || Converting)
        {
            return;
        }

        Converting = true;
        Refusal = null;
        ConversionFailure = null;
        Changed?.Invoke();
        try
        {
            // Conversion and validation run without a break on a single-threaded host such as the browser: let the
            // page show that the conversion started first.
            await Task.Delay(1).ConfigureAwait(false);
            var root = current.Set.TaskData;
            var from = string.Create(CultureInfo.InvariantCulture, $"{(int)root.VersionMajor}.{root.VersionMinor}");
            ConversionResult result;
            try
            {
                result = await current.Set.ConvertAsync(version).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // E.g. a point file that cannot be read. Nothing changed.
                ConversionFailure = ErrorText.For(ex);
                return;
            }

            var report = ConversionReport.Create(from, version, result.Diagnostics);
            if (report.Refused)
            {
                Refusal = report;
                return;
            }

            // The set has changed: from here on, only its revision describes it.
            var revision = current.Converted(report);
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
            Converting = false;
            Changed?.Invoke();
        }
    }
}
