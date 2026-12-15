using System.Collections.Concurrent;
using System.Text;
using Microsoft.Playwright;

namespace AgriSharp.IsoXml.Explorer.SmokeTests;

/// <summary>
/// The static homepage: shown before the app has loaded, and what is chosen on it meanwhile is read once it has.
/// </summary>
public sealed class HomepageTests(PublishedSite site) : IClassFixture<PublishedSite>, IAsyncLifetime
{
    private readonly ConcurrentQueue<string> _errors = [];
    private readonly TaskCompletionSource _appMayLoad = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IBrowserContext _context = null!;
    private IPage _page = null!;

    public async ValueTask InitializeAsync()
    {
        _context = await site.Browser.NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 900 } });
        await _context.RouteAsync(url => !url.StartsWith(site.Address, StringComparison.Ordinal), route => route.AbortAsync());
        // The app's script waits until a test lets it load.
        await _context.RouteAsync(
            url => url.Contains("/_framework/blazor.webassembly", StringComparison.Ordinal),
            async route =>
            {
                await _appMayLoad.Task;
                await route.ContinueAsync();
            });
        _page = await _context.NewPageAsync();
        _page.PageError += (_, message) => _errors.Enqueue(message);
        await _page.GotoAsync(site.Address, new() { WaitUntil = WaitUntilState.Commit });
        // The homepage's script works.
        await Expect(_page.Locator("html")).ToHaveAttributeAsync("data-home", "ready");
    }

    public async ValueTask DisposeAsync()
    {
        _appMayLoad.TrySetResult();
        await _context.DisposeAsync();
    }

    [Fact]
    public async Task Opens_an_example_chosen_before_the_app_has_loaded()
    {
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Look inside ISOXML task data, in your browser", Level = 1 })).ToBeVisibleAsync();

        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator("#home-note")).ToHaveTextAsync("Starting … the example opens in a moment.");

        _appMayLoad.SetResult();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 1 })).ToHaveCountAsync(1);
        await Expect(_page.Locator(".home")).ToBeHiddenAsync();
        await Expect(_page.Locator(".workspace")).ToBeVisibleAsync();
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task Reads_a_file_chosen_before_the_app_has_loaded_and_says_why_it_could_not()
    {
        await _page.Locator("#home-file").SetInputFilesAsync(
            new FilePayload { Name = "other.xml", MimeType = "text/xml", Buffer = Encoding.UTF8.GetBytes("<other/>") });
        await Expect(_page.Locator("#home-note")).ToHaveTextAsync("Starting … then other.xml is read.");

        _appMayLoad.SetResult();
        // The app's part of the homepage is there: its credit names the library's version.
        await Expect(_page.Locator("#library-credit")).ToContainTextAsync(new System.Text.RegularExpressions.Regex(@"Built on AgriSharp\.IsoXml \d+\.\d+"));
        await Expect(_page.Locator("#home-note")).ToBeEmptyAsync();
        await Expect(_page.Locator("#start-app .message-error")).ToContainTextAsync("other.xml could not be read.");
        await Expect(_page.Locator(".home")).ToBeVisibleAsync();
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task Keeps_the_colour_scheme_chosen_in_its_menu()
    {
        var button = _page.GetByRole(AriaRole.Button, new() { Name = "Colour scheme" });
        var menu = _page.GetByRole(AriaRole.Menu, new() { Name = "Colour scheme" });
        await button.ClickAsync();
        await Expect(menu.GetByRole(AriaRole.Menuitemradio, new() { Name = "System" })).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("End");
        await _page.Keyboard.PressAsync("Enter");

        await Expect(menu).ToBeHiddenAsync();
        await Expect(button).ToBeFocusedAsync();
        await Expect(_page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");
        // Closed, the menu is out of the accessibility tree; its item is checked all the same.
        await Expect(_page.Locator("[data-theme-choice=dark]")).ToHaveAttributeAsync("aria-checked", "true");
        // The screenshot of the workspace follows: the dark one shows, the light one is hidden.
        var screenshot = _page.GetByRole(AriaRole.Img, new() { Name = "The workspace with the example open" });
        await Expect(screenshot).ToHaveCountAsync(1);
        await Expect(screenshot).ToHaveAttributeAsync("src", "img/workspace-dark.webp");

        _appMayLoad.SetResult();
        await _page.ReloadAsync();
        await Expect(_page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");
        Assert.Empty(_errors);
    }

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);
}
