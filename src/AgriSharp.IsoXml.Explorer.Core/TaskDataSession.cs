namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The task data the user has open, shared by the app's pages. Opening a new file or folder replaces it; while one is
/// being read, other requests to open are ignored.
/// </summary>
public sealed class TaskDataSession
{
    /// <summary>Raised whenever the state changes.</summary>
    public event Action? Changed;

    /// <summary>The open set, if any.</summary>
    public OpenedTaskData? Current { get; private set; }

    /// <summary>The name of the file or folder being read, or <see langword="null"/> if nothing is being read.</summary>
    public string? Reading { get; private set; }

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
}
