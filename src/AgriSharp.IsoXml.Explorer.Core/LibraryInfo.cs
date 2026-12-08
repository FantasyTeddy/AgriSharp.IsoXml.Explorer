using System.Reflection;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>The version of AgriSharp.IsoXml the app runs on, and its repository.</summary>
public static class LibraryInfo
{
    private static readonly Assembly Library = typeof(TaskDataSet).Assembly;

    /// <summary>The package version, e.g. <c>0.3.0</c>.</summary>
    public static string Version { get; } = PackageVersion(
        Library.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>The library's repository, as its package states it.</summary>
    public static Uri RepositoryUrl { get; } = new(
        Library.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value
        ?? "https://github.com/FantasyTeddy/AgriSharp.IsoXml");

    /// <summary>The version without the commit that the build appends, e.g. <c>0.3.0</c> from <c>0.3.0+4ea2f93</c>.</summary>
    internal static string PackageVersion(string? informationalVersion) =>
        informationalVersion?.Split('+')[0] is { Length: > 0 } version ? version : "unknown";
}
