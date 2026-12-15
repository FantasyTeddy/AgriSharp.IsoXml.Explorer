using System.Collections.Concurrent;
using Microsoft.Playwright;

namespace AgriSharp.IsoXml.Explorer.SmokeTests;

/// <summary>
/// A window narrower than 1000 px: the navigator and the details are drawers, modal over the view.
/// </summary>
public sealed class NarrowTests(PublishedSite site) : IClassFixture<PublishedSite>, IAsyncLifetime
{
    private readonly ConcurrentQueue<string> _errors = [];
    private IBrowserContext _context = null!;
    private IPage _page = null!;

    public async ValueTask InitializeAsync()
    {
        _context = await site.Browser.NewContextAsync(new() { ViewportSize = new() { Width = 820, Height = 800 } });
        // No background map: the tests depend on no other site.
        await _context.RouteAsync(url => !url.StartsWith(site.Address, StringComparison.Ordinal), route => route.AbortAsync());
        _page = await _context.NewPageAsync();
        _page.PageError += (_, message) => _errors.Enqueue(message);
        await _page.GotoAsync(site.Address);
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-drawn", "true");
        // The page knows the window is narrow.
        await Expect(_page.Locator(".workspace")).ToHaveAttributeAsync("data-narrow", "true");
    }

    public async ValueTask DisposeAsync() => await _context.DisposeAsync();

    [Fact]
    public async Task Opens_the_navigator_and_the_details_as_drawers()
    {
        var navigatorButton = _page.GetByRole(AriaRole.Button, new() { Name = "Navigator", Exact = true });
        var detailsButton = _page.GetByRole(AriaRole.Button, new() { Name = "Details", Exact = true });
        var navigator = _page.GetByRole(AriaRole.Dialog, new() { Name = "Navigator" });
        var details = _page.GetByRole(AriaRole.Dialog, new() { Name = "Details" });
        // The set opens with the focus on the button that opens the navigator, whose tree is hidden.
        await Expect(_page.GetByRole(AriaRole.Tree, new() { Name = "Elements" })).ToBeHiddenAsync();
        await Expect(navigatorButton).ToBeFocusedAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("example.zip");

        // Opened, the drawer has the focus and the rest is out of reach; Escape gives the focus back to its button.
        await navigatorButton.ClickAsync();
        await Expect(navigator).ToBeVisibleAsync();
        await Expect(navigator.GetByRole(AriaRole.Treeitem).First).ToBeFocusedAsync();
        await Expect(_page.Locator("main")).ToHaveAttributeAsync("inert", "");
        await _page.Keyboard.PressAsync("Escape");
        await Expect(navigator).ToBeHiddenAsync();
        await Expect(navigatorButton).ToBeFocusedAsync();
        await Expect(_page.Locator("main")).Not.ToHaveAttributeAsync("inert", "");

        // Choosing an element closes the navigator and opens its details.
        await navigatorButton.ClickAsync();
        await navigator.GetByRole(AriaRole.Treeitem, new() { Name = "North field", Exact = true }).ClickAsync();
        await Expect(navigator).ToBeHiddenAsync();
        await Expect(details.GetByRole(AriaRole.Heading, new() { Name = "North field", Level = 2 })).ToBeFocusedAsync();

        // A click beside the drawer closes it.
        await _page.Mouse.ClickAsync(20, 400);
        await Expect(details).ToBeHiddenAsync();
        await Expect(detailsButton).ToBeFocusedAsync();

        // A click on the map shows the popup, whose Details opens the drawer.
        var map = (await _page.Locator(".map").BoundingBoxAsync())!;
        await _page.Mouse.ClickAsync(map.X + (map.Width * 0.45f), map.Y + (map.Height * 0.35f));
        var popup = _page.GetByRole(AriaRole.Group, new() { Name = "North field" });
        await Expect(popup).ToBeVisibleAsync();
        await Expect(details).ToBeHiddenAsync();
        await popup.GetByRole(AriaRole.Button, new() { Name = "Details" }).ClickAsync();
        await Expect(details.GetByRole(AriaRole.Heading, new() { Name = "North field", Level = 2 })).ToBeFocusedAsync();
        await details.GetByRole(AriaRole.Button, new() { Name = "Close the details" }).ClickAsync();
        await Expect(details).ToBeHiddenAsync();

        // A view's key closes a drawer and shows the view.
        await navigatorButton.ClickAsync();
        await _page.Keyboard.PressAsync("2");
        await Expect(navigator).ToBeHiddenAsync();
        await Expect(_page.GetByRole(AriaRole.Tab, new() { Name = "Tasks" })).ToBeFocusedAsync();
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task Searches_in_the_navigator_drawer_and_leaves_it_with_a_wider_window()
    {
        var navigator = _page.GetByRole(AriaRole.Dialog, new() { Name = "Navigator" });
        var search = _page.GetByRole(AriaRole.Searchbox, new() { Name = "Search elements" });

        // The search shortcut opens the drawer at the search; Escape clears the text first, then closes the drawer.
        await _page.Keyboard.PressAsync("/");
        await Expect(search).ToBeFocusedAsync();
        await search.FillAsync("south");
        await _page.Keyboard.PressAsync("Escape");
        await Expect(search).ToHaveValueAsync("");
        await Expect(navigator).ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(navigator).ToBeHiddenAsync();

        // Wider, the drawers are panes again, open beside the view, and their buttons go.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Navigator", Exact = true }).ClickAsync();
        await _page.SetViewportSizeAsync(1280, 800);
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Navigator", Exact = true })).ToBeHiddenAsync();
        await Expect(_page.GetByRole(AriaRole.Tree, new() { Name = "Elements" })).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        await Expect(_page.Locator("main")).Not.ToHaveAttributeAsync("inert", "");
        Assert.Empty(_errors);
    }

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);
}
