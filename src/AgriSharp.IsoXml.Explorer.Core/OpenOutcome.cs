namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>The result of opening a file or folder: the opened set, or why it could not be read.</summary>
/// <param name="Name">The name of the file or folder.</param>
/// <param name="Opened">The opened set, or <see langword="null"/> if it could not be read.</param>
/// <param name="Error">Why the file or folder could not be read, as a sentence for the user.</param>
public sealed record OpenOutcome(string Name, OpenedTaskData? Opened, string? Error)
{
    internal static OpenOutcome Success(OpenedTaskData opened) => new(opened.Name, opened, null);

    internal static OpenOutcome Failure(string name, string error) => new(name, null, error);
}
