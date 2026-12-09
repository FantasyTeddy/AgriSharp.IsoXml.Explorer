namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// The element the user has chosen, shared by the page's lists, details and map. It is kept as an
/// <see cref="ElementAddress"/>, so that it stays chosen when a conversion or "Back to the original" replaces the set,
/// as long as the new revision has the element.
/// </summary>
public sealed class ElementSelection
{
    private (OpenedTaskData Set, ElementAddress Address, ElementTarget? Target)? _found;

    /// <summary>Raised when another element is chosen.</summary>
    public event Action? Changed;

    /// <summary>The chosen element, or <see langword="null"/> if none is.</summary>
    public ElementAddress? Address { get; private set; }

    /// <summary>Chooses an element, or none.</summary>
    /// <returns>Whether the choice changed.</returns>
    public bool Select(ElementAddress? address)
    {
        if (address == Address)
        {
            return false;
        }

        Address = address;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Chooses an element of a set, or none if the page does not list it.</summary>
    /// <returns>Whether the choice changed.</returns>
    public bool Select(OpenedTaskData set, ElementTarget target)
    {
        ArgumentNullException.ThrowIfNull(set);
        return Select(ElementAddress.Of(set.Set, target));
    }

    /// <summary>
    /// The chosen element in a set, e.g. the revision shown now, or <see langword="null"/> if none is chosen or the set
    /// does not have it. Found once per set and choice.
    /// </summary>
    public ElementTarget? In(OpenedTaskData set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (Address is not { } address)
        {
            return null;
        }

        if (_found is not { } found || !ReferenceEquals(found.Set, set) || found.Address != address)
        {
            _found = found = (set, address, address.Find(set.Set));
        }

        return found.Target;
    }
}
