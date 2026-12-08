namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class LibraryInfoTests
{
    [Fact]
    public void Reads_the_version_the_package_states()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+", LibraryInfo.Version);
        Assert.DoesNotContain('+', LibraryInfo.Version);
    }

    [Fact]
    public void Links_a_diagnostic_to_the_catalog_at_the_package_s_version_tag()
    {
        Assert.Equal(
            $"https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/v{LibraryInfo.Version}/docs/diagnostics.md#isox1001",
            LibraryInfo.DiagnosticHelpUrl("ISOX1001").AbsoluteUri);
    }

    [Fact]
    public void Reads_the_repository_from_the_package()
    {
        // The link must not depend on the fallback the app has for a package without this metadata.
        var metadata = typeof(TaskDataSet).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>();

        Assert.Contains(metadata, a => a.Key == "RepositoryUrl" && a.Value == LibraryInfo.RepositoryUrl.OriginalString);
    }

    [Theory]
    [InlineData("0.2.0+2cce4b899dd455f8d1ca2a6535ca99631e3325f4", "0.2.0")]
    [InlineData("0.3.0-beta.1", "0.3.0-beta.1")]
    [InlineData(null, "unknown")]
    public void Drops_the_commit_from_the_version(string? informationalVersion, string expected)
    {
        Assert.Equal(expected, LibraryInfo.PackageVersion(informationalVersion));
    }
}
