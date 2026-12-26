using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The page's <see cref="ScopeIndex"/>: built once per revision of the open set, not again after a rename, which changes
/// no link; and again once the devices its TimeLogs log are read, which happens in the background the first time a
/// set's index is asked for.
/// </summary>
public sealed class ScopeSource : IDisposable
{
    // How long the reading of TimeLog headers runs before it lets the browser render.
    private static readonly TimeSpan WorkSlice = TimeSpan.FromMilliseconds(50);

    private readonly Func<TaskDataSet, CancellationToken, Task<IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>>>> _readLogged;
    private OpenedTaskData? _set;
    private ScopeIndex? _index;
    private IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>>? _logged;
    private CancellationTokenSource? _reading;

    public ScopeSource()
        : this((set, cancellationToken) => ScopeIndex.LoggedDevicesAsync(set, WorkSlice, cancellationToken))
    {
    }

    /// <summary>With another way to read the devices the TimeLogs log, e.g. for a test to say when they are read.</summary>
    internal ScopeSource(Func<TaskDataSet, CancellationToken, Task<IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>>>> readLogged) =>
        _readLogged = readLogged;

    /// <summary>Raised when the devices the TimeLogs log have been read, so that the index relates them too.</summary>
    public event Action? Changed;

    /// <summary>The index of a set, e.g. the revision shown now.</summary>
    public ScopeIndex Of(OpenedTaskData set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (!ReferenceEquals(_set, set))
        {
            StopReading();
            _reading = new CancellationTokenSource();
            (_set, _index, _logged) = (set, null, null);
            _ = ReadLoggedAsync(set, _reading.Token);
        }

        return _index ??= ScopeIndex.Build(set.Set, _logged);
    }

    /// <summary>
    /// Forgets a set other than <paramref name="current"/>, e.g. after another file was opened, and stops reading its
    /// TimeLogs.
    /// </summary>
    public void Keep(OpenedTaskData? current)
    {
        if (_set is not null && !ReferenceEquals(_set, current))
        {
            StopReading();
            (_set, _index, _logged) = (null, null, null);
        }
    }

    public void Dispose() => StopReading();

    private void StopReading()
    {
        _reading?.Cancel();
        _reading?.Dispose();
        _reading = null;
    }

    private async Task ReadLoggedAsync(OpenedTaskData set, CancellationToken cancellationToken)
    {
        try
        {
            var logged = await _readLogged(set.Set, cancellationToken).ConfigureAwait(false);
            if (ReferenceEquals(_set, set))
            {
                (_logged, _index) = (logged, null);
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Another set was asked for meanwhile, or this one was forgotten.
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Not expected, as a header that cannot be read is reported for its TimeLog alone: the index keeps to what
            // the set names.
        }
    }
}
