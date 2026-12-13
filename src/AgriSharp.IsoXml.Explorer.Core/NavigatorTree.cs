using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What a row of the navigator tree is.</summary>
public enum NavigatorItemKind
{
    /// <summary>The set, the tree's root.</summary>
    Set,

    /// <summary>A kind of element, e.g. the tasks.</summary>
    Group,

    /// <summary>A main element.</summary>
    Element,

    /// <summary>The last row of a long group, which shows more of it.</summary>
    More,
}

/// <summary>A row of the navigator tree as shown.</summary>
/// <param name="Kind">What the row is.</param>
/// <param name="Key">Names the row among the rows, e.g. <c>g:TSK</c> or <c>e:TSK:3</c>; the same while it is shown.</param>
/// <param name="Level">Its level in the tree, from 1 for the set.</param>
/// <param name="Label">The text typing finds it by: the set's, group's or element's name.</param>
/// <param name="Group">The group of a group, element or "more" row.</param>
/// <param name="Element">The element of an element row.</param>
/// <param name="Expanded">For a group with elements to show, whether they are shown; otherwise <see langword="null"/>.</param>
/// <param name="Count">For a group, how many of its elements match; for a "more" row, how many are not shown yet.</param>
public sealed record NavigatorItem(
    NavigatorItemKind Kind,
    string Key,
    int Level,
    string Label,
    ModelGroup? Group,
    IsoElement? Element,
    bool? Expanded,
    int Count);

/// <summary>
/// The navigator tree of a set: the set as its root, the groups of main elements below it, and the elements of the
/// expanded groups, <see cref="PageSize"/> at a time. A search shows only the matching elements, with their groups
/// expanded.
/// </summary>
public sealed class NavigatorTree
{
    /// <summary>How many elements of a group are shown at first, and how many more each time.</summary>
    public const int PageSize = 50;

    // Shown at first: what is worked on.
    private static readonly string[] OpenAtFirst = ["PFD", "TSK"];

    private readonly HashSet<string> _expanded = [.. OpenAtFirst];
    private readonly Dictionary<string, int> _limits = [];
    private string _query = "";
    private Dictionary<string, List<int>>? _matches;

    /// <summary>
    /// Starts a tree with the partfields and tasks expanded, or as <paramref name="previous"/> was, e.g. for another
    /// revision of the same set: the same groups expanded, the same search and as many elements shown.
    /// </summary>
    /// <param name="name">The set's name, the root's label.</param>
    /// <param name="groups">The groups, as <see cref="ModelTree.Groups"/> gives them.</param>
    /// <param name="previous">The tree shown so far, if any.</param>
    public NavigatorTree(string name, IReadOnlyList<ModelGroup> groups, NavigatorTree? previous = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(groups);
        Name = name;
        Groups = groups;
        if (previous is not null)
        {
            _expanded = [.. previous._expanded];
            _limits = new(previous._limits);
            _query = previous._query;
        }
    }

    /// <summary>The set's name.</summary>
    public string Name { get; }

    /// <summary>The groups, including empty ones.</summary>
    public IReadOnlyList<ModelGroup> Groups { get; }

    /// <summary>
    /// The text searched for in the elements' names and IDs, ignoring case; empty for none. A new search shows the first
    /// page of each group.
    /// </summary>
    public string Query
    {
        get => _query;
        set
        {
            var query = value?.Trim() ?? "";
            if (query != _query)
            {
                _query = query;
                _matches = null;
                _limits.Clear();
            }
        }
    }

    /// <summary>How many elements match the search; all of them without one.</summary>
    public int MatchCount => Groups.Sum(g => Matching(g).Count);

    /// <summary>Whether a search narrows the tree down; its groups are expanded then.</summary>
    public bool Searching => _query.Length > 0;

    /// <summary>Expands or collapses a group; while searching, groups stay expanded and this does nothing.</summary>
    public void Toggle(string code)
    {
        if (Searching)
        {
            return;
        }

        if (!_expanded.Remove(code))
        {
            _expanded.Add(code);
        }
    }

    /// <summary>Expands or collapses a group.</summary>
    public void SetExpanded(string code, bool expanded)
    {
        if (expanded)
        {
            _expanded.Add(code);
        }
        else
        {
            _expanded.Remove(code);
        }
    }

    /// <summary>Shows <see cref="PageSize"/> more elements of a group.</summary>
    public void ShowMore(string code) => _limits[code] = Limit(code) + PageSize;

    /// <summary>
    /// Shows an element, e.g. one chosen on the map: expands its group and shows the page it is on.
    /// </summary>
    /// <returns>The key of its row, or <see langword="null"/> if the tree does not have it or the search hides it.</returns>
    public string? Reveal(IsoElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        foreach (var group in Groups)
        {
            var index = IndexOf(group.Elements, element);
            if (index < 0)
            {
                continue;
            }

            var position = Matching(group).IndexOf(index);
            if (position < 0)
            {
                return null;
            }

            _expanded.Add(group.Code);
            if (position >= Limit(group.Code))
            {
                _limits[group.Code] = ((position / PageSize) + 1) * PageSize;
            }

            return ElementKey(group, index);
        }

        return null;
    }

    /// <summary>The rows as shown, from the top.</summary>
    public IReadOnlyList<NavigatorItem> Items()
    {
        var searching = _query.Length > 0;
        var items = new List<NavigatorItem> { new(NavigatorItemKind.Set, SetKey, 1, Name, null, null, true, 0) };
        foreach (var group in Groups)
        {
            var matching = Matching(group);
            if (searching && matching.Count == 0)
            {
                continue;
            }

            bool? expanded = matching.Count == 0 ? null : searching || _expanded.Contains(group.Code);
            items.Add(new(NavigatorItemKind.Group, "g:" + group.Code, 2, group.Name, group, null, expanded, matching.Count));
            if (expanded != true)
            {
                continue;
            }

            var limit = Limit(group.Code);
            foreach (var index in matching.Take(limit))
            {
                var element = group.Elements[index];
                items.Add(new(NavigatorItemKind.Element, ElementKey(group, index), 3, ModelTree.Name(element), group, element, null, 0));
            }

            if (matching.Count > limit)
            {
                items.Add(new(NavigatorItemKind.More, "m:" + group.Code, 3, "Show more", group, null, null, matching.Count - limit));
            }
        }

        return items;
    }

    /// <summary>The key of the root row.</summary>
    public const string SetKey = "set";

    /// <summary>The row the parent of the row at <paramref name="index"/> is, or -1 for the root.</summary>
    public static int Parent(IReadOnlyList<NavigatorItem> items, int index)
    {
        ArgumentNullException.ThrowIfNull(items);
        var level = items[index].Level;
        for (var i = index - 1; i >= 0; i--)
        {
            if (items[i].Level < level)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The next row after <paramref name="from"/> whose label starts with <paramref name="typed"/>, ignoring case, going
    /// round to the top; -1 if none does. With the same letter typed again and again, the next row starting with it.
    /// </summary>
    public static int Find(IReadOnlyList<NavigatorItem> items, int from, string typed)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(typed);
        if (typed.Length == 0)
        {
            return -1;
        }

        // "aaa" cycles through the rows starting with "a"; a longer prefix stays on the current row if it still fits.
        var sameLetter = typed.Length > 1 && typed.All(c => char.ToLowerInvariant(c) == char.ToLowerInvariant(typed[0]));
        var prefix = sameLetter ? typed[..1] : typed;
        var start = typed.Length > 1 && !sameLetter ? from : from + 1;
        for (var step = 0; step < items.Count; step++)
        {
            var i = (start + step) % items.Count;
            if (items[i].Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private int Limit(string code) => _limits.GetValueOrDefault(code, PageSize);

    // The positions of the group's elements that match the search, in order.
    private List<int> Matching(ModelGroup group)
    {
        _matches ??= [];
        if (!_matches.TryGetValue(group.Code, out var matching))
        {
            matching = [];
            for (var i = 0; i < group.Elements.Count; i++)
            {
                if (_query.Length == 0 || ModelTree.Title(group.Elements[i]).Contains(_query, StringComparison.OrdinalIgnoreCase))
                {
                    matching.Add(i);
                }
            }

            _matches[group.Code] = matching;
        }

        return matching;
    }

    private static string ElementKey(ModelGroup group, int index) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"e:{group.Code}:{index}");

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
}
