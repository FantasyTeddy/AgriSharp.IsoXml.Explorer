using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace AgriSharp.IsoXml.Explorer.SmokeTests;

/// <summary>
/// The map and its background. Requests to OpenFreeMap are counted and refused, and any other outside the published
/// site fails the test, so that the tests depend on no other site: the map then falls back to a plain background, as it
/// does without a connection.
/// </summary>
public sealed class MapTests(PublishedSite site) : IClassFixture<PublishedSite>, IAsyncLifetime
{
    private readonly ConcurrentQueue<string> _errors = [];
    private readonly ConcurrentQueue<string> _basemapRequests = [];
    private IBrowserContext _context = null!;
    private IPage _page = null!;

    public async ValueTask InitializeAsync()
    {
        _context = await site.Browser.NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 900 } });
        await _context.RouteAsync(
            url => !url.StartsWith(site.Address, StringComparison.Ordinal),
            route =>
            {
                if (route.Request.Url.StartsWith("https://tiles.openfreemap.org/", StringComparison.Ordinal))
                {
                    _basemapRequests.Enqueue(route.Request.Url);
                }
                else
                {
                    _errors.Enqueue("A request outside the site: " + route.Request.Url);
                }

                return route.AbortAsync();
            });
        _page = await _context.NewPageAsync();
        _page.PageError += (_, message) => _errors.Enqueue(message);
        _page.Console += (_, message) =>
        {
            // A refused request is reported as an error of its own; the page says what it means.
            if (message.Type == "error" && !message.Text.Contains("net::ERR_FAILED", StringComparison.Ordinal))
            {
                _errors.Enqueue(message.Text);
            }
        };
        await _page.GotoAsync(site.Address);
    }

    public async ValueTask DisposeAsync() => await _context.DisposeAsync();

    [Fact]
    public async Task Says_where_the_background_comes_from_and_loads_it_only_for_the_map()
    {
        await Expect(_page.Locator("#home-basemap-note")).ToContainTextAsync("from OpenFreeMap, which receives your IP address and the area in view.");
        await Expect(_page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" })).ToBeCheckedAsync();
        Assert.Empty(_basemapRequests);

        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        // Refused here, as without a connection: the partfields stay on a plain background.
        await Expect(_page.Locator(".map-panel .message-warning")).ToContainTextAsync("could not be loaded from OpenFreeMap");
        Assert.NotEmpty(_basemapRequests);
        await ChooseNorthFieldOnTheMapAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Switching_off_on_the_map_drops_the_background_at_once()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var map = _page.Locator(".map");
        await Expect(_page.Locator(".map-panel .message-warning")).ToContainTextAsync("could not be loaded from OpenFreeMap");

        await _page.Locator(".map-panel").GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();

        await Expect(_page.Locator(".map-panel .message-warning")).ToHaveCountAsync(0);
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        var requests = _basemapRequests.Count;
        await ChooseNorthFieldOnTheMapAsync();
        Assert.Equal(requests, _basemapRequests.Count);
        // Kept for the next visit.
        await _page.ReloadAsync();
        await Expect(_page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" })).Not.ToBeCheckedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Switching_off_in_the_settings_drops_the_background_and_the_map_follows()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".map-panel .message-warning")).ToContainTextAsync("could not be loaded from OpenFreeMap");

        await _page.GetByRole(AriaRole.Button, new() { Name = "Settings" }).ClickAsync();
        var settings = _page.GetByRole(AriaRole.Dialog, new() { Name = "Settings" });
        await Expect(settings).ToContainTextAsync("receives your IP address");
        await settings.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.Keyboard.PressAsync("Escape");

        await Expect(settings).Not.ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Settings" })).ToBeFocusedAsync();
        await Expect(_page.Locator(".map-panel").GetByRole(AriaRole.Switch, new() { Name = "Background maps" })).Not.ToBeCheckedAsync();
        await Expect(_page.Locator(".map-panel .message-warning")).ToHaveCountAsync(0);
        var requests = _basemapRequests.Count;
        await ChooseNorthFieldOnTheMapAsync();
        Assert.Equal(requests, _basemapRequests.Count);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Loads_nothing_from_OpenFreeMap_when_switched_off_on_the_start_page()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();

        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        await Expect(_page.Locator(".map canvas")).ToBeVisibleAsync();
        await Expect(_page.Locator(".map-panel").GetByRole(AriaRole.Switch, new() { Name = "Background maps" })).Not.ToBeCheckedAsync();
        await ChooseNorthFieldOnTheMapAsync();
        Assert.Empty(_basemapRequests);
        await Expect(_page.Locator(".map-panel .message-warning")).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Keeps_the_colours_of_the_map_in_forced_colours()
    {
        // Windows High Contrast replaces the page's colours; the map takes its own from the legend's swatches.
        await _page.EmulateMediaAsync(new() { ForcedColors = ForcedColors.Active });
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-drawn", "true");

        // The partfield colour of the light scheme.
        await Expect(_page.Locator(".map-key[data-key=field]")).ToHaveCSSAsync("background-color", "rgb(46, 139, 87)");
        await ChooseNorthFieldOnTheMapAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_the_partfields_when_the_map_was_made_in_a_hidden_view()
    {
        await _page.GotoAsync(site.Address + "#view=tasks");
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".tasks")).ToBeVisibleAsync();
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-drawn", "true");

        await _page.GetByRole(AriaRole.Tab, new() { Name = "Map" }).ClickAsync();

        await ChooseNorthFieldOnTheMapAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Zooms_fits_and_fills_the_screen_with_the_buttons_over_the_map()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var region = _page.Locator(".map-frame");
        var map = _page.Locator(".map");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(map).ToHaveAttributeAsync("data-zoom", new Regex(@"^\d"));
        var fitted = double.Parse((await map.GetAttributeAsync("data-zoom"))!, System.Globalization.CultureInfo.InvariantCulture);

        // The layers, the buttons and the legend are part of the map.
        await Expect(region.GetByRole(AriaRole.Group, new() { Name = "Map layers" }).GetByRole(AriaRole.Switch, new() { Name = "Background maps" })).ToBeVisibleAsync();
        await Expect(region.GetByRole(AriaRole.List, new() { Name = "Legend" })).ToBeVisibleAsync();

        await region.GetByRole(AriaRole.Button, new() { Name = "Zoom in" }).ClickAsync();
        await Expect(map).Not.ToHaveAttributeAsync("data-zoom", ZoomText(fitted));
        await region.GetByRole(AriaRole.Button, new() { Name = "Show everything" }).ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-zoom", ZoomText(fitted));

        await region.GetByRole(AriaRole.Button, new() { Name = "Full screen" }).ClickAsync();
        await Expect(region.GetByRole(AriaRole.Button, new() { Name = "Exit full screen" })).ToBeVisibleAsync();
        Assert.True(await _page.EvaluateAsync<bool>("() => document.fullscreenElement?.classList.contains('map-frame') === true"));
        await region.GetByRole(AriaRole.Button, new() { Name = "Exit full screen" }).ClickAsync();
        await Expect(region.GetByRole(AriaRole.Button, new() { Name = "Full screen" })).ToBeVisibleAsync();

        // The legend folds.
        await region.GetByText("Legend", new() { Exact = true }).ClickAsync();
        await Expect(region.GetByRole(AriaRole.List, new() { Name = "Legend" })).ToBeHiddenAsync();
        await NoErrorsAsync();

        static string ZoomText(double zoom) => zoom.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Shows_a_clicked_partfield_in_a_popup_that_leads_to_its_details()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var popup = _page.GetByRole(AriaRole.Group, new() { Name = "North field" });

        await ChooseNorthFieldOnTheMapAsync();
        await Expect(popup).ToBeVisibleAsync();
        await Expect(popup.Locator("p")).ToHaveTextAsync(["Stated area 12.5 ha", "Boundary 12.5413 ha, 0.3 % more than stated", "1 task"]);
        // Tab goes on from the map, where the click left the focus, to the popup.
        await _page.Keyboard.PressAsync("Tab");
        await Expect(popup.GetByRole(AriaRole.Button, new() { Name = "Close" })).ToBeFocusedAsync();
        // Beside the point clicked, inside the map.
        var map = (await _page.Locator(".map").BoundingBoxAsync())!;
        var box = (await popup.BoundingBoxAsync())!;
        Assert.InRange(box.X, map.X, map.X + map.Width - box.Width);
        Assert.InRange(box.Y, map.Y, map.Y + map.Height - box.Height);

        // Details: the focus moves to the partfield's details, and the popup goes.
        await popup.GetByRole(AriaRole.Button, new() { Name = "Details" }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "North field", Level = 2 })).ToBeFocusedAsync();
        await Expect(popup).ToBeHiddenAsync();

        // Escape on the map closes it, and leaves the focus there.
        await ChooseNorthFieldOnTheMapAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(popup).ToBeHiddenAsync();
        await Expect(_page.Locator(".map canvas")).ToBeFocusedAsync();

        // So does Escape in the popup, which returns to the map.
        await ChooseNorthFieldOnTheMapAsync();
        await popup.GetByRole(AriaRole.Button, new() { Name = "Close" }).FocusAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(popup).ToBeHiddenAsync();
        await Expect(_page.Locator(".map canvas")).ToBeFocusedAsync();

        // Choosing another element elsewhere also closes it.
        await ChooseNorthFieldOnTheMapAsync();
        await TreeItem("South field").ClickAsync();
        await Expect(popup).ToBeHiddenAsync();
        // Without a popup, the map shows the chosen partfield's areas.
        await Expect(_page.Locator(".map-chosen")).ToBeVisibleAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Marks_a_partfield_chosen_in_the_list_and_shows_both_areas()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".map canvas")).ToBeVisibleAsync();

        await TreeItem("Meadow").ClickAsync();

        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-selected", "PFD3");
        await Expect(_page.Locator(".map-chosen")).ToHaveTextAsync("Meadow: stated area 4 ha; area of the boundary 4.0261 ha, 0.7 % more than stated.");
        await Expect(_page.Locator(".area-bars")).ToContainTextAsync(new System.Text.RegularExpressions.Regex(@"Boundary area\s*4\.0261 ha, 0\.7 % more than stated"));
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_a_chosen_grid_with_its_legend_and_follows_the_chosen_task()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var map = _page.Locator(".map");
        var picker = _page.GetByRole(AriaRole.Combobox, new() { Name = "Grid" });
        await Expect(picker).ToHaveValueAsync("");

        await picker.SelectOptionAsync(new SelectOptionValue { Label = "Grid: Spring fertilizing" });

        await Expect(map).ToHaveAttributeAsync("data-grid", "12x11");
        await Expect(_page.GetByRole(AriaRole.List, new() { Name = "Legend of the grid" }).GetByRole(AriaRole.Listitem))
            .ToHaveTextAsync(["Zone 2 Low rate: 15000", "Zone 1 Standard rate: 20000", "Zone 3 High rate: 25000"]);
        // A click in the north field also shows the cell under it.
        await ChooseNorthFieldOnTheMapAsync();
        await Expect(_page.Locator(".map-cell")).ToHaveTextAsync(new Regex("^Row \\d+, column \\d+ from the south-west corner: Zone \\d"));

        var topDressing = TreeItem("Top dressing");
        await topDressing.ClickAsync();

        await Expect(picker).ToHaveValueAsync("1");
        await Expect(map).ToHaveAttributeAsync("data-grid", "8x12");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");

        // "No grid", then the same task again: its grid comes back.
        await picker.SelectOptionAsync(new SelectOptionValue { Label = "No grid" });
        await Expect(map).ToHaveAttributeAsync("data-grid", "");
        await topDressing.ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-grid", "8x12");

        // Picking a grid chooses its task on the page.
        await picker.SelectOptionAsync(new SelectOptionValue { Label = "Grid: Spring fertilizing" });
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#select=TSK1$"));
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_the_track_of_a_TimeLog_and_follows_the_chosen_task()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var map = _page.Locator(".map");
        var picker = _page.GetByRole(AriaRole.Combobox, new() { Name = "Track" });
        await Expect(picker).ToHaveValueAsync("");

        await picker.SelectOptionAsync(new SelectOptionValue { Label = "Track: Spring fertilizing" });

        await Expect(map).ToHaveAttributeAsync("data-track", "2012");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(_page.Locator(".map-grid-caption").Filter(new() { HasText = "Track of Spring fertilizing" })).ToContainTextAsync("2,012 records");
        await Expect(_page.GetByRole(AriaRole.List, new() { Name = "Legend" }).GetByText("Track of the TimeLog")).ToBeVisibleAsync();
        // Picking a track chooses its task on the page.
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#select=TSK1$"));

        // Its values, charted in the dock below the map.
        var values = _page.GetByRole(AriaRole.Region, new() { Name = "TimeLog values" });
        await Expect(values.Locator(".timelog-of")).ToContainTextAsync(new Regex("^Spring fertilizing · .+ · 2 values$"));
        await Expect(values.GetByRole(AriaRole.Heading, new() { Level = 3 })).ToHaveTextAsync(["Total area", "Rate"]);
        await Expect(values.Locator(".timelog-charts")).ToHaveAttributeAsync("data-drawn", "2");
        await Expect(values.GetByRole(AriaRole.Img, new() { Name = "Chart of Rate, from 150 l/ha to 250 l/ha" })).ToBeVisibleAsync();

        // The map takes the height the dock leaves; the separator changes it, and the bar folds it.
        var frame = _page.Locator(".map-frame");
        var mapHeight = (await frame.BoundingBoxAsync())!.Height;
        var separator = values.GetByRole(AriaRole.Separator, new() { Name = "Height of the TimeLog values" });
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "30");
        await separator.FocusAsync();
        await _page.Keyboard.PressAsync("ArrowDown");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "25");
        await _page.Keyboard.PressAsync("End");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "15");
        for (var tries = 0; tries < 50 && (await frame.BoundingBoxAsync())!.Height <= mapHeight + 50; tries++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.True((await frame.BoundingBoxAsync())!.Height > mapHeight + 50);
        await separator.ClickAsync();
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "25");
        // Dragged up by a tenth of the map view, the dock is higher by as much.
        var view = (await _page.Locator(".view-map").BoundingBoxAsync())!;
        var grip = (await separator.BoundingBoxAsync())!;
        await _page.Mouse.MoveAsync(grip.X + (grip.Width / 2), grip.Y + (grip.Height / 2));
        await _page.Mouse.DownAsync();
        await _page.Mouse.MoveAsync(grip.X + (grip.Width / 2), grip.Y + (grip.Height / 2) - (view.Height / 10), new() { Steps = 5 });
        await _page.Mouse.UpAsync();
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", new Regex("^(3[3-7])$"));
        await separator.FocusAsync();
        await _page.Keyboard.PressAsync("End");
        await separator.ClickAsync();
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "25");
        var fold = values.GetByRole(AriaRole.Button, new() { Name = "TimeLog values" });
        await fold.ClickAsync();
        await Expect(fold).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(values.Locator(".timelog-charts")).ToBeHiddenAsync();
        await Expect(separator).ToHaveCountAsync(0);
        await fold.ClickAsync();
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "25");
        await Expect(values.GetByRole(AriaRole.Img, new() { Name = "Chart of Rate, from 150 l/ha to 250 l/ha" })).ToBeVisibleAsync();

        // "No track", then the task again: its track comes back.
        await picker.SelectOptionAsync(new SelectOptionValue { Label = "No track" });
        await Expect(map).ToHaveAttributeAsync("data-track", "");
        await Expect(values.Locator(".timelog-charts")).ToHaveCountAsync(0);
        await TreeItem("Spring fertilizing").ClickAsync();
        await Expect(picker).ToHaveValueAsync("0");
        await Expect(map).ToHaveAttributeAsync("data-track", "2012");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Forgets_the_chosen_partfield_when_another_file_is_opened()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var zip = await _page.RunAndWaitForDownloadAsync(async () =>
        {
            await _page.GetByRole(AriaRole.Button, new() { Name = "Download", Exact = true }).ClickAsync();
            await _page.GetByRole(AriaRole.Button, new() { Name = "As a zip file" }).ClickAsync();
        });
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}-example.zip");
        await zip.SaveAsAsync(path);
        try
        {
            await TreeItem("Meadow").ClickAsync();
            await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-selected", "PFD3");

            // The same set again, opened as a file: it has a PFD3 too, which is not chosen.
            await _page.Locator("input[type=file]").First.SetInputFilesAsync(path);

            await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-selected", "");
            await Assertions.Expect(_page).Not.ToHaveURLAsync(new Regex("#select="));
            await NoErrorsAsync();
        }
        finally
        {
            File.Delete(path);
        }
    }

    // The map shows all partfields; the middle of its upper half lies in the north field.
    private async Task ChooseNorthFieldOnTheMapAsync()
    {
        var map = _page.Locator(".map");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await map.ScrollIntoViewIfNeededAsync();
        var box = await map.BoundingBoxAsync();
        Assert.NotNull(box);
        await _page.Mouse.ClickAsync(box.X + (box.Width * 0.45f), box.Y + (box.Height * 0.4f));

        await Expect(map).ToHaveAttributeAsync("data-selected", "PFD1");
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("[#&]select=PFD1$"));
        await Expect(_page.Locator(".map-chosen")).ToHaveTextAsync("North field: stated area 12.5 ha; area of the boundary 12.5413 ha, 0.3 % more than stated. Its details are a button away, after the map.");
    }

    // An element's row in the navigator tree.
    private ILocator TreeItem(string name) =>
        _page.GetByRole(AriaRole.Tree, new() { Name = "Elements" }).GetByRole(AriaRole.Treeitem, new() { Name = name, Exact = true });

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    private async Task NoErrorsAsync()
    {
        Assert.Empty(_errors);
        Assert.False(await _page.Locator("#blazor-error-ui").IsVisibleAsync(), "The page shows Blazor's error bar.");
    }
}
