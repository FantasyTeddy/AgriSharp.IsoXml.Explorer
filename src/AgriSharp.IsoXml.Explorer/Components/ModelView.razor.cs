using AgriSharp.IsoXml.Explorer.Core;
using Microsoft.AspNetCore.Components;

namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>The main elements of the open set: a list by kind, and the values of the chosen one.</summary>
public sealed partial class ModelView
{
    private OpenedTaskData? _shownSet;
    private IReadOnlyList<ModelGroup> _groups = [];
    private ElementTarget? _target;
    private ModelDetails? _details;
    private ElementReference _detailsHeading;
    private bool _focusDetails;

    [Parameter, EditorRequired]
    public OpenedTaskData Set { get; set; } = null!;

    /// <summary>Shows an element, e.g. the one a diagnostic is about, and moves the focus to it.</summary>
    public void Show(ElementTarget target)
    {
        Select(target, focus: true);
        StateHasChanged();
    }

    protected override void OnParametersSet()
    {
        // Another set starts with nothing chosen.
        if (!ReferenceEquals(_shownSet, Set))
        {
            _shownSet = Set;
            _groups = ModelTree.Groups(Set.Set);
            _target = null;
            _details = null;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusDetails)
        {
            _focusDetails = false;

            // Focusing also scrolls the values into view.
            await _detailsHeading.FocusAsync();
        }
    }

    // From the list the focus stays there, so that keyboard users can go on through it; a jump moves it to the values.
    private void Select(ElementTarget target, bool focus)
    {
        _target = target;
        _details = ModelTree.Details(Set.Set, target.Element);
        _focusDetails = focus;
    }
}
