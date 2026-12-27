#:sdk Microsoft.NET.Sdk.Web
#:package Microsoft.Playwright
// Playwright reads its messages with reflection-based JSON, which file-based apps switch off unless this is set.
#:property PublishAot=false

// Takes the homepage's screenshots of the workspace: the example open on the map, in the light and the dark scheme. Not
// part of the build: re-run it by hand when the workspace looks different, then look at the images. It serves the
// published app from this machine and needs the browser the smoke tests use.
//
// Usage, from the repository's folder:
//   dotnet publish src/AgriSharp.IsoXml.Explorer --configuration Release --output publish
//   dotnet run tools/take-screenshots.cs
// The images go to src/AgriSharp.IsoXml.Explorer/wwwroot/img.
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Playwright;

// dotnet run starts the script in its own folder: the repository is the folder above that holds the solution.
var repository = new DirectoryInfo(Environment.CurrentDirectory);
while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "AgriSharp.IsoXml.Explorer.slnx")))
{
    repository = repository.Parent;
}

if (repository is null)
{
    Console.Error.WriteLine("Run this from the repository's folder.");
    return 1;
}

var site = Path.Combine(repository.FullName, "publish", "wwwroot");
var output = Path.Combine(repository.FullName, "src", "AgriSharp.IsoXml.Explorer", "wwwroot", "img");
if (!File.Exists(Path.Combine(site, "index.html")))
{
    Console.Error.WriteLine($"No published app in '{site}'. Run: dotnet publish src/AgriSharp.IsoXml.Explorer --configuration Release --output publish");
    return 1;
}

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
await using var host = builder.Build();
host.Urls.Add("http://127.0.0.1:0");
var files = new PhysicalFileProvider(site);
var types = new FileExtensionContentTypeProvider();
types.Mappings[".dat"] = "application/octet-stream";
host.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
host.UseStaticFiles(new StaticFileOptions { FileProvider = files, ContentTypeProvider = types });
await host.StartAsync();
var address = host.Urls.First() + "/";

using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
Directory.CreateDirectory(output);
foreach (var scheme in new[] { ColorScheme.Light, ColorScheme.Dark })
{
    // The size the homepage shows it at, about 600 pixels wide, twice over for sharp screens.
    await using var context = await browser.NewContextAsync(new()
    {
        ViewportSize = new() { Width = 1280, Height = 800 },
        ColorScheme = scheme,
        ReducedMotion = ReducedMotion.Reduce,
    });
    var page = await context.NewPageAsync();
    page.SetDefaultTimeout(60_000);
    await page.GotoAsync(address);

    // Without the background map: it needs the network, and its tiles change.
    await page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
    await page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
    await page.GetByRole(AriaRole.Tab, new() { Name = "Map" }).ClickAsync();
    await page.GetByRole(AriaRole.Tree, new() { Name = "Elements" })
        .GetByRole(AriaRole.Treeitem, new() { Name = "Spring fertilizing", Exact = true }).ClickAsync();
    // The task's grid and its track, coloured by the rate, are on the map, and it has drawn them.
    await page.Locator(".map:not([data-grid=''], [data-track=''])[data-grid][data-track]").WaitForAsync();
    await page.GetByRole(AriaRole.Combobox, new() { Name = "Value", Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = "Rate" });
    await page.GetByRole(AriaRole.List, new() { Name = "Legend of the track" }).WaitForAsync();
    await page.Locator(".map[data-value=true][data-drawn=true]").WaitForAsync();
    // The map draws in the next frames; the focus ring and the button's tooltip are not part of the picture.
    await page.EvaluateAsync("() => document.activeElement?.blur()");
    await page.Mouse.MoveAsync(1, 1);
    await page.WaitForTimeoutAsync(1_000);

    // Playwright writes PNG or JPEG; the browser itself encodes WebP, at about 60 % of the PNG's size.
    var png = Convert.ToBase64String(await page.ScreenshotAsync());
    var webp = await page.EvaluateAsync<string>(
        """
        async png => {
            const image = new Image();
            image.src = 'data:image/png;base64,' + png;
            await image.decode();
            const canvas = document.createElement('canvas');
            canvas.width = image.width;
            canvas.height = image.height;
            canvas.getContext('2d').drawImage(image, 0, 0);
            // A browser that cannot write WebP gives PNG instead.
            const url = canvas.toDataURL('image/webp', 0.9);
            if (!url.startsWith('data:image/webp')) {
                throw new Error('This browser does not write WebP.');
            }

            return url.split(',')[1];
        }
        """,
        png);
    var path = Path.Combine(output, $"workspace-{(scheme == ColorScheme.Dark ? "dark" : "light")}.webp");
    await File.WriteAllBytesAsync(path, Convert.FromBase64String(webp));
    Console.WriteLine($"{Path.GetFileName(path)}: {new FileInfo(path).Length / 1024} KiB");
}

return 0;
