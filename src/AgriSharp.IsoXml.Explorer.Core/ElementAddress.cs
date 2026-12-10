using System.Globalization;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// Where an element is in a set, as text that can be found again in another revision of it: a conversion keeps the
/// elements, but reading the original again makes new ones.
/// </summary>
/// <param name="Main">
/// The main element: its ID if no other element has it, e.g. <c>PFD3</c>; otherwise its code and its position among the
/// main elements of that kind, counted from 0, e.g. <c>WKR[1]</c> for the second worker.
/// </param>
/// <param name="Within">
/// The path below the main element of the element meant, in the form diagnostics use, e.g. <c>PLN[0]</c> or
/// <c>TZN[0]/PDV[0]</c>, the index counting the children with the same code; or <see langword="null"/> for the main
/// element itself.
/// </param>
public sealed partial record ElementAddress(string Main, string? Within)
{
    /// <summary>The address as text, e.g. <c>PFD3/PLN[0]</c>.</summary>
    public override string ToString() => Within is null ? Main : $"{Main}/{Within}";

    /// <summary>Reads an address written by <see cref="ToString"/>, or returns <see langword="null"/> if the text is not one.</summary>
    public static ElementAddress? Parse(string? text)
    {
        if (text is null || AddressPattern().Match(text) is not { Success: true } match)
        {
            return null;
        }

        return new ElementAddress(match.Groups["main"].Value, match.Groups["within"].Success ? match.Groups["within"].Value : null);
    }

    /// <summary>The part of a page address after <c>#</c> that names this element, e.g. <c>select=PFD3</c>.</summary>
    public string ToFragment() => "select=" + ToString();

    /// <summary>
    /// The element a page address names in its fragment (<c>#select=PFD3</c>), or <see langword="null"/> if it names
    /// none. The fragment is never sent to the server.
    /// </summary>
    public static ElementAddress? FromUri(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var hash = uri.IndexOf('#', StringComparison.Ordinal);
        const string Prefix = "select=";
        return hash >= 0 && uri.AsSpan(hash + 1).StartsWith(Prefix, StringComparison.Ordinal)
            ? Parse(Uri.UnescapeDataString(uri[(hash + 1 + Prefix.Length)..]))
            : null;
    }

    /// <summary>A page address with the element named in its fragment, or without a fragment for none.</summary>
    public static string WithFragment(string uri, ElementAddress? address)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var hash = uri.IndexOf('#', StringComparison.Ordinal);
        var bare = hash < 0 ? uri : uri[..hash];
        return address is null ? bare : $"{bare}#{address.ToFragment()}";
    }

    /// <summary>
    /// The address of an element the page shows, or <see langword="null"/> if it is not one of the main elements the
    /// page lists (see <see cref="ModelTree.Shows"/>).
    /// </summary>
    /// <param name="set">The set the element belongs to.</param>
    /// <param name="target">The main element, and the path of an element below it, if one is meant.</param>
    public static ElementAddress? Of(TaskDataSet set, ElementTarget target)
    {
        ArgumentNullException.ThrowIfNull(set);
        return Of(set, target, FirstById(set));
    }

    /// <summary>
    /// The address of an element the page shows, with the IDs of the set looked up beforehand, e.g. once for all the
    /// partfields of a map.
    /// </summary>
    /// <param name="set">The set the element belongs to.</param>
    /// <param name="target">The main element, and the path of an element below it, if one is meant.</param>
    /// <param name="firstById">The main elements by ID, as <see cref="FirstById"/> gives them for the set as it is now.</param>
    internal static ElementAddress? Of(TaskDataSet set, ElementTarget target, IReadOnlyDictionary<IsoId, IsoElement> firstById)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(firstById);
        var element = target.Element;
        if (element.Parent is not IsoTaskData || !ModelTree.Shows(element))
        {
            return null;
        }

        // The ID, if it leads back to this element: of two with the same ID, the first is found.
        if (element is IIsoIdentifiable { Id: { } id } && firstById.TryGetValue(id, out var first) && ReferenceEquals(first, element))
        {
            return new ElementAddress(id.ToString(), target.Within);
        }

        var code = element.ElementCode;
        var index = IndexOf(MainElements(set, code), element);
        return index < 0 ? null : new ElementAddress(string.Create(CultureInfo.InvariantCulture, $"{code}[{index}]"), target.Within);
    }

    /// <summary>
    /// Finds the element in a set, e.g. in the revision shown now, or returns <see langword="null"/> if the set has no
    /// such main element. <see cref="Within"/> is kept as it is.
    /// </summary>
    public ElementTarget? Find(TaskDataSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        IsoElement? element;
        if (PositionPattern().Match(Main) is { Success: true } position)
        {
            var elements = MainElements(set, position.Groups["code"].Value);
            element = int.TryParse(position.Groups["index"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < elements.Count
                ? elements[index]
                : null;
        }
        else
        {
            element = IsoId.TryParse(Main, out var id) ? FirstById(set).GetValueOrDefault(id) : null;
        }

        return element is { Parent: IsoTaskData } && ModelTree.Shows(element) ? new ElementTarget(element, Within) : null;
    }

    /// <summary>
    /// The main elements the page lists, by ID; of several with one ID the first. This gives the element Find gives,
    /// as an ID carries its element's code and each kind sits in its own list, but without a walk of the whole set per
    /// ID. Build it again after the set changes.
    /// </summary>
    internal static Dictionary<IsoId, IsoElement> FirstById(TaskDataSet set)
    {
        var root = set.TaskData;
        var ids = new Dictionary<IsoId, IsoElement>();
        foreach (var elements in (IReadOnlyList<IsoElement>[])[root.Customers, root.Farms, root.Partfields, root.Tasks, root.Devices, root.Products, root.Workers])
        {
            foreach (var element in elements)
            {
                if (element is IIsoIdentifiable { Id: { } id })
                {
                    ids.TryAdd(id, element);
                }
            }
        }

        return ids;
    }

    // The main elements of one kind the page lists (see ModelTree.Groups), without copying them.
    private static IReadOnlyList<IsoElement> MainElements(TaskDataSet set, string code)
    {
        var root = set.TaskData;
        return code switch
        {
            "CTR" => root.Customers,
            "FRM" => root.Farms,
            "PFD" => root.Partfields,
            "TSK" => root.Tasks,
            "DVC" => root.Devices,
            "PDT" => root.Products,
            "WKR" => root.Workers,
            _ => [],
        };
    }

    private static int IndexOf(IReadOnlyList<IsoElement> elements, IsoElement element)
    {
        for (var i = 0; i < elements.Count; i++)
        {
            if (ReferenceEquals(elements[i], element))
            {
                return i;
            }
        }

        return -1;
    }

    // An ID such as PFD3 or PFD-3 (written by a task controller), or a code with a position; then child segments.
    [GeneratedRegex(@"^(?<main>[A-Z]{3}(-?[0-9]{1,10}|\[[0-9]{1,9}\]))(/(?<within>[A-Z]{3}\[[0-9]{1,9}\](/[A-Z]{3}\[[0-9]{1,9}\])*))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AddressPattern();

    [GeneratedRegex(@"^(?<code>[A-Z]{3})\[(?<index>[0-9]{1,9})\]\z", RegexOptions.CultureInvariant)]
    private static partial Regex PositionPattern();
}
