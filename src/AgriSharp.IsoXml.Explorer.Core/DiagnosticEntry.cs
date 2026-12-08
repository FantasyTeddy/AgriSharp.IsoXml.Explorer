using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Which operation reported a diagnostic.</summary>
public enum DiagnosticOrigin
{
    /// <summary>Loading the set.</summary>
    Loading,

    /// <summary>Validating the set.</summary>
    Validation,
}

/// <summary>A diagnostic as the app lists it.</summary>
/// <param name="Diagnostic">The library's diagnostic.</param>
/// <param name="Origin">Which operation reported it.</param>
public sealed record DiagnosticEntry(Diagnostic Diagnostic, DiagnosticOrigin Origin)
{
    private const string RootPath = "ISO11783_TaskData";

    /// <summary>The documentation of the diagnostic's code, at the library version the app runs on.</summary>
    public Uri HelpUrl => LibraryInfo.DiagnosticHelpUrl(Diagnostic.Code);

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
                parts.Add(location.Line is { } line ? $"{file}, line {line}" : file);
            }

            if (location.ElementPath is { Length: > 0 } path)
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
