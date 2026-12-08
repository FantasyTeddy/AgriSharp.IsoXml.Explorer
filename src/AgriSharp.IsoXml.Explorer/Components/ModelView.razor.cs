using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Model;
using Microsoft.AspNetCore.Components;

namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>The main elements of the open set: a list by kind, and the values of the chosen one.</summary>
public sealed partial class ModelView
{
    private OpenedTaskData? _shownSet;
    private IReadOnlyList<ModelGroup> _groups = [];
    private ElementTarget? _target;
    private ModelDetails? _details;
    private IReadOnlyList<DiagnosticEntry>? _detailsFrom;
    private ElementReference _detailsHeading;
    private bool _focusDetails;
    private readonly Dictionary<string, int> _limits = [];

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
            _limits.Clear();
        }
        else if (_target is { } target && !ReferenceEquals(_detailsFrom, Set.Diagnostics))
        {
            // Validation changes the diagnostics, and with them which values are marked as missing or unreadable.
            _details = Details(target.Element);
        }

        base.OnParametersSet();
    }

    protected override object?[] Shows() => [Set, Set.Diagnostics];

    private static int IndexOf(ModelGroup group, object element)
    {
        for (var i = 0; i < group.Elements.Count; i++)
        {
            if (ReferenceEquals(group.Elements[i], element))
            {
                return i;
            }
        }

        return -1;
    }

    private int Limit(ModelGroup group) => _limits.GetValueOrDefault(group.Code, MoreButton.PageSize);

    private void More(ModelGroup group) => _limits[group.Code] = Limit(group) + MoreButton.PageSize;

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
        // Show the element in its list too, if it is beyond what the list shows so far.
        if (_groups.FirstOrDefault(g => g.Code == ModelTree.Code(target.Element)) is { } group
            && IndexOf(group, target.Element) is var index and >= 0
            && index >= Limit(group))
        {
            _limits[group.Code] = ((index / MoreButton.PageSize) + 1) * MoreButton.PageSize;
        }

        _target = target;
        _details = Details(target.Element);
        _focusDetails = focus;
    }

    private ModelDetails Details(IsoElement element)
    {
        _detailsFrom = Set.Diagnostics;
        return ModelTree.Details(Set.Set, element, Set.Diagnostics.Select(d => d.Diagnostic));
    }
}
