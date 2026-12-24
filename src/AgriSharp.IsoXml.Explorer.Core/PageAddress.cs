using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>The views of an opened set, in the order of their tabs.</summary>
public enum WorkspaceView
{
    Map,
    Tasks,
    Devices,
    Problems,
    Files,
}

/// <summary>
/// What the fragment of a page address (the part after <c>#</c>) names: the view chosen, the element chosen and the
/// element the views are narrowed to, e.g. <c>#view=tasks&amp;select=TSK2&amp;scope=PFD3</c>. The fragment is never sent
/// to the server.
/// </summary>
/// <param name="View">The view the user chose, or <see langword="null"/> for the one the set opens on.</param>
/// <param name="Select">The element chosen, or <see langword="null"/> for none.</param>
/// <param name="Scope">
/// The main element the views are narrowed to, or <see langword="null"/> for none; read without a path below it.
/// </param>
public sealed record PageAddress(WorkspaceView? View, ElementAddress? Select, ElementAddress? Scope = null)
{
    private const string ViewKey = "view=";
    private const string SelectKey = "select=";
    private const string ScopeKey = "scope=";

    /// <summary>A view's name in a page address, e.g. <c>tasks</c>.</summary>
    public static string Name(WorkspaceView view) => view.ToString().ToLowerInvariant();

    /// <summary>
    /// The view a set opens on: the map if it has something to show, else the tasks, else the devices, else the files.
    /// </summary>
    public static WorkspaceView OpensOn(OpenedTaskData set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var taskData = set.Set.TaskData;
        if (set.Fields.Bounds is not null || set.Grids.Any(g => g.Extent is not null) || set.Tracks.Count > 0)
        {
            return WorkspaceView.Map;
        }

        return taskData.Tasks.Count > 0 ? WorkspaceView.Tasks
            : taskData.Devices.Count > 0 ? WorkspaceView.Devices
            : WorkspaceView.Files;
    }

    /// <summary>
    /// The task a set opens at, or <see langword="null"/> for the set itself: its only task, if the map would be empty
    /// until that task's track is shown.
    /// </summary>
    public static IsoTask? OpensAt(OpenedTaskData set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return set.Fields.Bounds is null && set.Grids.All(g => g.Extent is null) && set.Tracks.Count > 0
            && set.Set.TaskData.Tasks is [var task] ? task : null;
    }

    /// <summary>
    /// What a page address names in its fragment. Parts it does not know, e.g. a view of another version, are ignored.
    /// </summary>
    public static PageAddress FromUri(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var hash = uri.IndexOf('#', StringComparison.Ordinal);
        WorkspaceView? view = null;
        ElementAddress? select = null;
        ElementAddress? scope = null;
        if (hash >= 0)
        {
            foreach (var part in uri[(hash + 1)..].Split('&'))
            {
                if (part.StartsWith(ViewKey, StringComparison.Ordinal))
                {
                    var name = Uri.UnescapeDataString(part[ViewKey.Length..]);
                    view = Enum.GetValues<WorkspaceView>().Where(v => Name(v) == name).Cast<WorkspaceView?>().FirstOrDefault();
                }
                else if (part.StartsWith(SelectKey, StringComparison.Ordinal))
                {
                    select = ElementAddress.Parse(Uri.UnescapeDataString(part[SelectKey.Length..]));
                }
                else if (part.StartsWith(ScopeKey, StringComparison.Ordinal))
                {
                    scope = ElementAddress.Parse(Uri.UnescapeDataString(part[ScopeKey.Length..])) is { } found
                        ? found with { Within = null }
                        : null;
                }
            }
        }

        return new PageAddress(view, select, scope);
    }

    /// <summary>A page address with this fragment, or without a fragment if it names nothing.</summary>
    public string ApplyTo(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var hash = uri.IndexOf('#', StringComparison.Ordinal);
        var bare = hash < 0 ? uri : uri[..hash];
        var parts = new List<string>(3);
        if (View is { } view)
        {
            parts.Add(ViewKey + Name(view));
        }

        if (Select is { } select)
        {
            parts.Add(SelectKey + select);
        }

        if (Scope is { } scope)
        {
            parts.Add(ScopeKey + scope);
        }

        return parts.Count == 0 ? bare : $"{bare}#{string.Join('&', parts)}";
    }
}
