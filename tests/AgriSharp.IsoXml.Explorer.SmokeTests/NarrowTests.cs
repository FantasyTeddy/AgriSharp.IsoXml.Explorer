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
    public async Task Counts_the_problems_in_the_menu_of_views()
    {
        await _page.SetViewportSizeAsync(390, 800);
        await _page.GotoAsync("about:blank");
        await _page.GotoAsync(site.Address);
        await _page.GetByRole(AriaRole.Button, new() { Name = "More examples" }).ClickAsync();
        await _page.GetByRole(AriaRole.Menuitem, new() { Name = "Example with problems" }).ClickAsync();

        await _page.Locator("#view-menu-button").ClickAsync();
        await _page.GetByRole(AriaRole.Menuitemradio, new() { Name = "Problems 7 errors and 3 warnings" }).ClickAsync();
        // The button has the view's whole name: the counts are in the view itself.
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "View: Problems", Exact = true })).ToBeVisibleAsync();
        Assert.Empty(_errors);
    }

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
        await Expect(_page.Locator(".workspace main")).ToHaveAttributeAsync("inert", "");
        await _page.Keyboard.PressAsync("Escape");
        await Expect(navigator).ToBeHiddenAsync();
        await Expect(navigatorButton).ToBeFocusedAsync();
        await Expect(_page.Locator(".workspace main")).Not.ToHaveAttributeAsync("inert", "");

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
        await _page.Mouse.ClickAsync(map.X + (map.Width * 0.47f), map.Y + (map.Height * 0.22f));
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
        await Expect(_page.Locator(".workspace main")).Not.ToHaveAttributeAsync("inert", "");
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task Fits_every_view_in_a_phone_wide_window_with_a_menu_of_the_views()
    {
        await _page.SetViewportSizeAsync(390, 800);
        var menuButton = _page.GetByRole(AriaRole.Button, new() { Name = "View: Map" });
        var menu = _page.GetByRole(AriaRole.Menu, new() { Name = "Views" });
        await Expect(_page.GetByRole(AriaRole.Tablist)).ToBeHiddenAsync();
        // Of the status bar, only the problems.
        await Expect(_page.Locator(".statusbar").GetByRole(AriaRole.Button)).ToBeVisibleAsync();
        await Expect(_page.Locator(".statusbar").GetByText("Your data stays in this browser")).ToBeHiddenAsync();

        // Opened, the menu is at the view shown; the arrow keys move in it, Enter shows a view and closes it.
        await menuButton.ClickAsync();
        await Expect(menu.GetByRole(AriaRole.Menuitemradio, new() { Name = "Map" })).ToBeFocusedAsync();
        await Expect(menu.GetByRole(AriaRole.Menuitemradio, new() { Name = "Map" })).ToHaveAttributeAsync("aria-checked", "true");
        await _page.Keyboard.PressAsync("ArrowDown");
        await Expect(menu.GetByRole(AriaRole.Menuitemradio, new() { Name = "Tasks" })).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Enter");
        await Expect(menu).ToBeHiddenAsync();
        await Expect(_page.GetByRole(AriaRole.Tabpanel, new() { Name = "Tasks" })).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "View: Tasks" })).ToBeFocusedAsync();

        // Escape closes it where it was; a view's key moves the focus to its button.
        await _page.GetByRole(AriaRole.Button, new() { Name = "View: Tasks" }).ClickAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(menu).ToBeHiddenAsync();
        await Expect(_page.GetByRole(AriaRole.Tabpanel, new() { Name = "Tasks" })).ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("3");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "View: Devices" })).ToBeFocusedAsync();

        // Narrowed to a partfield chosen in the navigator's drawer, the views say so in their bars.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Navigator", Exact = true }).ClickAsync();
        await _page.GetByRole(AriaRole.Dialog, new() { Name = "Navigator" }).GetByRole(AriaRole.Treeitem, new() { Name = "North field", Exact = true }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Close the details" }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Status).Filter(new() { HasText = "The views" })).ToHaveTextAsync("The views are narrowed to what relates to partfield North field.");

        // No view makes the page scroll sideways; a wide table scrolls in its own box.
        foreach (var view in new[] { "Map", "Tasks", "Devices", "Problems", "Files" })
        {
            await _page.Locator("#view-menu-button").ClickAsync();
            await menu.GetByRole(AriaRole.Menuitemradio, new() { Name = view }).ClickAsync();
            await Expect(_page.GetByRole(AriaRole.Tabpanel, new() { Name = view })).ToBeVisibleAsync();
            // The example has no problems, so their view has no bar.
            await Expect(_page.GetByRole(AriaRole.Tabpanel, new() { Name = view }).Locator(".scope-bar")).ToHaveCountAsync(view == "Problems" ? 0 : 1);
            await Assertions.Expect(_page.Locator("html")).ToHaveJSPropertyAsync("scrollWidth", 390);
        }

        // Even at 320 px, where the menu's name is shortened.
        await _page.SetViewportSizeAsync(320, 800);
        await Assertions.Expect(_page.Locator("html")).ToHaveJSPropertyAsync("scrollWidth", 320);

        // The logo is the way back to the homepage there too.
        _page.Dialog += (_, dialog) => _ = dialog.AcceptAsync();
        await _page.GetByRole(AriaRole.Link, new() { Name = "ISOXML Explorer, start page" }).ClickAsync();
        await Expect(_page.Locator(".home")).ToBeVisibleAsync();

        Assert.Empty(_errors);
    }

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);
}
