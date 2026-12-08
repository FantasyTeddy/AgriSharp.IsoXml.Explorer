using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace AgriSharp.IsoXml.Explorer.SmokeTests;

/// <summary>
/// The published app, served from this machine, and a headless browser to open it. The site is the folder named by
/// EXPLORER_SITE (relative to the repository), or publish/wwwroot below the repository.
/// </summary>
public sealed class PublishedSite : IAsyncLifetime
{
    private WebApplication? _host;
    private IPlaywright? _playwright;

    /// <summary>The address the site is served at, ending with a slash.</summary>
    public string Address { get; private set; } = "";

    /// <summary>The browser, started once for all tests.</summary>
    public IBrowser Browser { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var site = Path.GetFullPath(
            Environment.GetEnvironmentVariable("EXPLORER_SITE") is { Length: > 0 } configured ? configured : Path.Combine("publish", "wwwroot"),
            RepositoryRoot());
        if (!File.Exists(Path.Combine(site, "index.html")))
        {
            throw new InvalidOperationException(
                $"No published app in '{site}'. Run: dotnet publish src/AgriSharp.IsoXml.Explorer --configuration Release --output publish");
        }

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        _host = builder.Build();
        // A free port, so that runs never collide.
        _host.Urls.Add("http://127.0.0.1:0");
        var files = new PhysicalFileProvider(site);
        var types = new FileExtensionContentTypeProvider();
        types.Mappings[".dat"] = "application/octet-stream";
        _host.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        _host.UseStaticFiles(new StaticFileOptions { FileProvider = files, ContentTypeProvider = types });
        await _host.StartAsync();
        Address = _host.Urls.First() + "/";

        // The interpreted app builds, opens and validates in the browser; a shared CI machine can be several times
        // slower than a desk.
        Assertions.SetDefaultExpectTimeout(30_000);
        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "AgriSharp.IsoXml.Explorer.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository was not found above " + AppContext.BaseDirectory);
    }
}
