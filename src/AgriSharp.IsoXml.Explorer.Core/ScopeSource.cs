using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The page's <see cref="ScopeIndex"/>: built once per revision of the open set, and again once the devices its TimeLogs
/// log are read, which happens in the background the first time a set's index is asked for.
/// </summary>
public sealed class ScopeSource : IDisposable
{
    // How long the reading of TimeLog headers runs before it lets the browser render.
    private static readonly TimeSpan WorkSlice = TimeSpan.FromMilliseconds(50);

    private OpenedTaskData? _set;
    private int _edits;
    private ScopeIndex? _index;
    private IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>>? _logged;
    private CancellationTokenSource? _reading;

    /// <summary>Raised when the devices the TimeLogs log have been read, so that the index relates them too.</summary>
    public event Action? Changed;

    /// <summary>The index of a set, e.g. the revision shown now.</summary>
    public ScopeIndex Of(OpenedTaskData set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (!ReferenceEquals(_set, set))
        {
            _reading?.Cancel();
            _reading?.Dispose();
            _reading = new CancellationTokenSource();
            (_set, _index, _logged) = (set, null, null);
            _ = ReadLoggedAsync(set, _reading.Token);
        }

        if (_index is null || _edits != set.EditCount)
        {
            (_index, _edits) = (ScopeIndex.Build(set.Set, _logged), set.EditCount);
        }

        return _index;
    }

    /// <summary>
    /// Forgets a set other than <paramref name="current"/>, e.g. after another file was opened, and stops reading its
    /// TimeLogs.
    /// </summary>
    public void Keep(OpenedTaskData? current)
    {
        if (_set is not null && !ReferenceEquals(_set, current))
        {
            Dispose();
            (_set, _index, _logged) = (null, null, null);
        }
    }

    public void Dispose()
    {
        _reading?.Cancel();
        _reading?.Dispose();
        _reading = null;
    }

    private async Task ReadLoggedAsync(OpenedTaskData set, CancellationToken cancellationToken)
    {
        try
        {
            var logged = await ScopeIndex.LoggedDevicesAsync(set.Set, WorkSlice, cancellationToken).ConfigureAwait(false);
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
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // E.g. the set changed while it was read: the index keeps to what the set names, and the TimeLogs' own views
            // report what cannot be read.
        }
    }
}
