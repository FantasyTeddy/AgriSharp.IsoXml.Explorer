namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A file of a folder the user chose.</summary>
/// <param name="RelativePath">The path below the parent of the chosen folder, starting with the folder's name, with
/// forward slashes, e.g. <c>TASKDATA/TASKDATA.XML</c>.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="OpenRead">Opens the file for reading.</param>
public sealed record FolderFile(string RelativePath, long Size, Func<Stream> OpenRead);
