namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The task data the user has open, shared by the app's pages. Opening a new file or folder replaces it; while one is
/// being read or the set is validated, other requests to open are ignored.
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

        if (Validating)
        {
            // The busy state is shown in the diagnostics, possibly out of view: say why the choice is ignored.
            Failure = OpenOutcome.Failure(name, "The open set is being validated. Choose it again when validation has finished.");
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
        if (Current is not { } current || Reading is not null || Validating)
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
}
