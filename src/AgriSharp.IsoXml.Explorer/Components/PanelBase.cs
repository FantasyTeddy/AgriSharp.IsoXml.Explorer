using Microsoft.AspNetCore.Components;

namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>
/// A panel that renders again only when what it shows has changed, or after its own events. The page renders all
/// panels whenever one of them leads to an element or the session changes; with large sets each render of a long list
/// takes noticeable time.
/// </summary>
public abstract class PanelBase : ComponentBase
{
    private object?[]? _shown;
    private bool _unchanged;

    /// <summary>The data the panel shows; compared with <see cref="object.Equals(object, object)"/> item by item.</summary>
    protected abstract object?[] Shows();

    /// <summary>Call at the end of an override.</summary>
    protected override void OnParametersSet()
    {
        var shows = Shows();
        _unchanged = _shown is not null && shows.SequenceEqual(_shown);
        _shown = shows;
    }

    protected override bool ShouldRender()
    {
        var render = !_unchanged;
        _unchanged = false;
        return render;
    }

    // A render the component queued itself may have come first: the next one of its own must not be skipped.
    protected override void OnAfterRender(bool firstRender) => _unchanged = false;
}
