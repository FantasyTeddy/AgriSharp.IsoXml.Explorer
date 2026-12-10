using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Which operation reported a diagnostic.</summary>
public enum DiagnosticOrigin
{
    /// <summary>Loading the set.</summary>
    Loading,

    /// <summary>Validating the set.</summary>
    Validation,

    /// <summary>Converting the set to another version.</summary>
    Conversion,

    /// <summary>Saving the set for a download.</summary>
    Saving,

    /// <summary>Building a device's element tree, which follows the object IDs within the device.</summary>
    DeviceTree,
}

/// <summary>A diagnostic as the app lists it.</summary>
/// <param name="Diagnostic">The library's diagnostic.</param>
/// <param name="Origin">Which operation reported it.</param>
/// <param name="ReadAt">
/// For a validation diagnostic that loading reported too: where loading found it. Validation gives no line, so the
/// line is shown from here.
/// </param>
public sealed record DiagnosticEntry(Diagnostic Diagnostic, DiagnosticOrigin Origin, DiagnosticLocation? ReadAt = null)
{
    private const string RootPath = "ISO11783_TaskData";

    /// <summary>
    /// The documentation of the diagnostic's code, at the library version the app runs on, or <see langword="null"/>
    /// if its descriptor has none.
    /// </summary>
    public Uri? HelpUrl => Diagnostic.Descriptor.HelpLink;

    /// <summary>
    /// Where the problem is, for the user: the file with its line, the element below the root (e.g. <c>TSK[1]</c>) and
    /// the element's ID, each if known.
    /// </summary>
    public string LocationText
    {
        get
        {
            var location = Diagnostic.Location;
            var parts = new List<string>(3);
            if (location.FilePath is { Length: > 0 } file)
            {
                parts.Add((ReadAt?.Line ?? location.Line) is { } line ? $"{file}, line {line}" : file);
            }

            // Building a device's tree has no set to ask where the device lies, so its path may not count as the set's
            // file does (a device from an external file); the ID names the element.
            if (Origin != DiagnosticOrigin.DeviceTree && location.ElementPath is { Length: > 0 } path)
            {
                parts.Add(path == RootPath ? "root element" : path.StartsWith(RootPath + "/", StringComparison.Ordinal) ? path[(RootPath.Length + 1)..] : path);
            }

            if (location.ElementId is { } id)
            {
                parts.Add(id.ToString());
            }

            return string.Join(" · ", parts);
        }
    }
}
