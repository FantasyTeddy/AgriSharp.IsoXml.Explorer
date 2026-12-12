using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Model;
using Microsoft.AspNetCore.Components;

namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>The values of the chosen main element of the open set.</summary>
public sealed partial class ModelView
{
    private OpenedTaskData? _shownSet;
    private ElementTarget? _shownTarget;
    private ModelDetails? _details;
    private IReadOnlyList<DiagnosticEntry>? _detailsFrom;
    private ElementReference _detailsHeading;
    private bool _focusDetails;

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
            _shownTarget = null;
            _details = null;
            _names = [];
            _renaming = false;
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

        _details = Details(target.Element);
    }

    // A jump from a value, e.g. to the farm of a task, moves the focus to the values of the element it leads to.
    private async Task SelectAsync(IsoElement element)
    {
        await OnSelect.InvokeAsync(new ElementTarget(element, null));
        FocusDetails();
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
