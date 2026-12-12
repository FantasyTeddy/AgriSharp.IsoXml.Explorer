using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Model;
using Microsoft.AspNetCore.Components;

namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>The main elements of the open set: a list by kind, and the values of the chosen one.</summary>
public sealed partial class ModelView
{
    private OpenedTaskData? _shownSet;
    private IReadOnlyList<ModelGroup> _groups = [];
    private ElementTarget? _shownTarget;
    private ModelDetails? _details;
    private IReadOnlyList<DiagnosticEntry>? _detailsFrom;
    private ElementReference _detailsHeading;
    private bool _focusDetails;
    private readonly Dictionary<string, int> _limits = [];

    // The chosen element's names that can be changed, and whether they are being changed.
    private IReadOnlyList<NameField> _names = [];
    private bool _renaming;
    private bool _focusRename;
    private ElementReference _renameButton;
    private int _detailsEdits;

    [Parameter, EditorRequired]
    public OpenedTaskData Set { get; set; } = null!;

    /// <summary>The chosen element in <see cref="Set"/>, if any.</summary>
    [Parameter]
    public ElementTarget? Target { get; set; }

    /// <summary>Called when the user chooses an element here.</summary>
    [Parameter]
    public EventCallback<ElementTarget> OnSelect { get; set; }

    /// <summary>Moves the focus to the chosen element's values once they are shown, e.g. after following a diagnostic.</summary>
    public void FocusDetails()
    {
        _focusDetails = true;
        StateHasChanged();
    }

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(_shownSet, Set))
        {
            _shownSet = Set;
            _groups = ModelTree.Groups(Set.Set);
            _shownTarget = null;
            _details = null;
            _names = [];
            _renaming = false;
            _limits.Clear();
        }

        if (Target != _shownTarget || (Target is not null && (!ReferenceEquals(_detailsFrom, Set.Diagnostics) || _detailsEdits != Set.EditCount)))
        {
            // Another element, or validation changed which of its values are marked as missing or unreadable, or a name
            // was changed.
            Show(Target);
        }

        base.OnParametersSet();
    }

    protected override object?[] Shows() => [Set, Set.Diagnostics, Set.EditCount, Target];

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
        else if (_focusRename)
        {
            _focusRename = false;
            await _renameButton.FocusAsync();
        }
    }

    private void Show(ElementTarget? target)
    {
        if (target?.Element != _shownTarget?.Element)
        {
            _renaming = false;
        }

        _shownTarget = target;
        if (target is null)
        {
            _details = null;
            _names = [];
            return;
        }

        _names = NameEdits.Of(target.Element);

        // Show the element in its list too, if it is beyond what the list shows so far.
        if (_groups.FirstOrDefault(g => g.Code == target.Element.ElementCode) is { } group
            && IndexOf(group, target.Element) is var index and >= 0
            && index >= Limit(group))
        {
            _limits[group.Code] = ((index / MoreButton.PageSize) + 1) * MoreButton.PageSize;
        }

        _details = Details(target.Element);
    }

    // From the list the focus stays there, so that keyboard users can go on through it; a jump moves it to the values.
    private async Task SelectAsync(IsoElement element, bool focus)
    {
        await OnSelect.InvokeAsync(new ElementTarget(element, null));
        if (focus)
        {
            FocusDetails();
        }
    }

    // The form leaves: continue from the button that opened it.
    private void RenameDone()
    {
        _renaming = false;
        _focusRename = true;
    }

    // What validation reports about a name the user can change, e.g. that it is too long.
    private List<string>? NameProblems(string property) =>
        _names.FirstOrDefault(n => n.Property == property) is { } name
            ? [.. Set.Diagnostics.Where(d => name.IsAbout(d.Diagnostic)).Select(d => d.Diagnostic.Message)]
            : null;

    private ModelDetails Details(IsoElement element)
    {
        _detailsFrom = Set.Diagnostics;
        _detailsEdits = Set.EditCount;
        return ModelTree.Details(Set.Set, element, Set.Diagnostics.Select(d => d.Diagnostic));
    }
}
