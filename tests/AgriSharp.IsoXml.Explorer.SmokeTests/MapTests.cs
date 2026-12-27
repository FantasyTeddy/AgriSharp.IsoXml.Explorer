using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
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

        // Refused here, as without a connection: the partfields stay on a plain background, without the maps' credit.
        await Expect(_page.Locator(".map-panel .message-warning")).ToContainTextAsync("could not be loaded from OpenFreeMap");
        await Expect(_page.Locator(".map-credit")).ToBeHiddenAsync();
        Assert.NotEmpty(_basemapRequests);
        await ChooseNorthFieldOnTheMapAsync();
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
        await Expect(_page.Locator(".map-panel .message-warning")).ToHaveCountAsync(0);
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-drawn", "true");
        var requests = _basemapRequests.Count;
        await ChooseNorthFieldOnTheMapAsync();
        Assert.Equal(requests, _basemapRequests.Count);
        // Kept for the next visit.
        await _page.ReloadAsync();
        await Expect(_page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" })).Not.ToBeCheckedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Loads_nothing_from_OpenFreeMap_when_switched_off_on_the_start_page()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();

        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        await Expect(_page.Locator(".map canvas")).ToBeVisibleAsync();
        await ChooseNorthFieldOnTheMapAsync();
        Assert.Empty(_basemapRequests);
        await Expect(_page.Locator(".map-panel .message-warning")).ToHaveCountAsync(0);
        // No credit for maps not shown: the line at the bottom right holds the scale alone.
        await Expect(_page.Locator(".map-credit")).ToBeHiddenAsync();
        await Expect(_page.Locator(".map-strip .maplibregl-ctrl-scale")).ToHaveTextAsync(new Regex(@"^\d+\s(m|km)$"));
        // The credit, when shown, follows the scale on the same line.
        await Expect(_page.Locator(".map-strip > .maplibregl-ctrl-scale + .map-credit")).ToHaveCountAsync(1);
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

        // The buttons and the legend are part of the map; the task and the background maps are chosen elsewhere.
        await Expect(region.GetByRole(AriaRole.Combobox)).ToHaveCountAsync(0);
        await Expect(region.GetByRole(AriaRole.Switch, new() { Name = "Background maps" })).ToHaveCountAsync(0);
        // Folded at first, so that the map has its room.

        await region.GetByRole(AriaRole.Button, new() { Name = "Zoom in" }).ClickAsync();
        await Expect(map).Not.ToHaveAttributeAsync("data-zoom", ZoomText(fitted));
        await region.GetByRole(AriaRole.Button, new() { Name = "Show everything" }).ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-zoom", ZoomText(fitted));
        // The wheel zooms without a key held: nothing around the map scrolls.
        var box = (await map.BoundingBoxAsync())!;
        await _page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await _page.Mouse.WheelAsync(0, -300);
        await Expect(map).Not.ToHaveAttributeAsync("data-zoom", ZoomText(fitted));
        await region.GetByRole(AriaRole.Button, new() { Name = "Show everything" }).ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-zoom", ZoomText(fitted));

        await region.GetByRole(AriaRole.Button, new() { Name = "Full screen" }).ClickAsync();
        await Expect(region.GetByRole(AriaRole.Button, new() { Name = "Exit full screen" })).ToBeVisibleAsync();
        Assert.True(await _page.EvaluateAsync<bool>("() => document.fullscreenElement?.classList.contains('map-frame') === true"));
        await region.GetByRole(AriaRole.Button, new() { Name = "Exit full screen" }).ClickAsync();
        await Expect(region.GetByRole(AriaRole.Button, new() { Name = "Full screen" })).ToBeVisibleAsync();

        // The legend is open and folds; it names only what the map shows, no chosen partfield while none is chosen.
        var legend = region.GetByRole(AriaRole.List, new() { Name = "Legend" });
        await Expect(legend).ToBeVisibleAsync();
        await Expect(legend.GetByText("Chosen partfield")).ToBeHiddenAsync();
        await region.GetByText("Legend", new() { Exact = true }).ClickAsync();
        await Expect(legend).ToBeHiddenAsync();
        await NoErrorsAsync();

        static string ZoomText(double zoom) => zoom.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Chooses_a_clicked_partfield_without_a_popup_beside_the_details()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        await ChooseNorthFieldOnTheMapAsync(popup: false);

        // The details beside the map show it; a popup would repeat them.
        await Expect(_page.GetByRole(AriaRole.Complementary, new() { Name = "Details" })
            .GetByRole(AriaRole.Heading, new() { Name = "North field", Level = 2 })).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Group, new() { Name = "North field" })).ToBeHiddenAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_a_clicked_partfield_in_a_popup_in_narrow_windows()
    {
        await _page.SetViewportSizeAsync(820, 800);
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".workspace")).ToHaveAttributeAsync("data-narrow", "true");
        var popup = _page.GetByRole(AriaRole.Group, new() { Name = "North field" });

        await ChooseNorthFieldOnTheMapAsync(popup: true);
        await Expect(popup).ToBeVisibleAsync();
        await Expect(popup.Locator("p")).ToHaveTextAsync(["Stated area 5.81 ha", "Boundary 5.8296 ha, 0.3 % more than stated", "1 task"]);
        // Tab goes on from the map, where the click left the focus, to the popup.
        await _page.Keyboard.PressAsync("Tab");
        await Expect(popup.GetByRole(AriaRole.Button, new() { Name = "Close" })).ToBeFocusedAsync();
        // Beside the point clicked, inside the map.
        var map = (await _page.Locator(".map").BoundingBoxAsync())!;
        var box = (await popup.BoundingBoxAsync())!;
        Assert.InRange(box.X, map.X, map.X + map.Width - box.Width);
        Assert.InRange(box.Y, map.Y, map.Y + map.Height - box.Height);

        // Escape on the map closes it, and leaves the focus there.
        await _page.Locator(".map canvas").FocusAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(popup).ToBeHiddenAsync();
        await Expect(_page.Locator(".map canvas")).ToBeFocusedAsync();

        // So does Escape in the popup, which returns to the map.
        await ChooseNorthFieldOnTheMapAsync(popup: true);
        await popup.GetByRole(AriaRole.Button, new() { Name = "Close" }).FocusAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(popup).ToBeHiddenAsync();
        await Expect(_page.Locator(".map canvas")).ToBeFocusedAsync();

        // A window grown wide shows the details beside the map: the popup goes, and the partfield's line no longer
        // mentions it.
        await ChooseNorthFieldOnTheMapAsync(popup: true);
        await _page.SetViewportSizeAsync(1280, 900);
        await Expect(popup).ToBeHiddenAsync();
        await Expect(_page.Locator(".map-chosen")).Not.ToContainTextAsync("a button away");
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
        await Expect(_page.Locator(".map-chosen")).ToHaveTextAsync("Meadow: stated area 2.56 ha; area of the boundary 2.5628 ha, 0.1 % more than stated.");
        await Expect(_page.Locator(".summary .summary-figure")).ToHaveTextAsync("2.56 ha");
        await Expect(_page.Locator(".summary .summary-sub").First).ToHaveTextAsync("boundary 2.5628 ha, matches");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Highlights_the_partfields_related_to_the_scope_until_cleared()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var map = _page.Locator(".map");
        await Expect(_page.Locator(".map canvas")).ToBeVisibleAsync();
        await Expect(map).Not.ToHaveAttributeAsync("data-related", new Regex("."));

        // A farm: its partfield stands out, and the map moves to it.
        await _page.GetByRole(AriaRole.Searchbox, new() { Name = "Search elements" }).FillAsync("River");
        await TreeItem("River Farm").ClickAsync();
        var bar = _page.Locator(".map-panel .scope-bar");
        await Expect(bar.Locator(".scope-bar-text")).ToHaveTextAsync(new Regex(@"^\s*Highlighting 1 of 5 partfields related to\s+farm\s+River Farm\s*$"));
        await Expect(map).ToHaveAttributeAsync("data-related", "PFD3");
        await Expect(map).ToHaveAttributeAsync("data-selected", "");

        // Clearing it keeps the farm chosen and moves the focus to the map's heading.
        await bar.GetByRole(AriaRole.Button, new() { Name = "Clear the highlight" }).ClickAsync();
        await Expect(bar).ToHaveCountAsync(0);
        await Expect(map).Not.ToHaveAttributeAsync("data-related", new Regex("."));
        await Expect(_page.Locator("#map-heading")).ToBeFocusedAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("River Farm");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Links_the_navigator_and_the_map_by_pointing()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var map = _page.Locator(".map");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");

        // A partfield or task pointed at or focused in the navigator outlines its field.
        await TreeItem("South field").HoverAsync();
        await Expect(map).ToHaveAttributeAsync("data-linked", "PFD2");
        await TreeItem("Spring fertilizing").HoverAsync();
        await Expect(map).ToHaveAttributeAsync("data-linked", "PFD1");
        await TreeItem("Meadow").FocusAsync();
        await Expect(map).ToHaveAttributeAsync("data-linked", "PFD3");

        // A field pointed at on the map is outlined as from its row, marks that row and is named by the pointer.
        var box = (await map.BoundingBoxAsync())!;
        await _page.Mouse.MoveAsync(box.X + (box.Width * 0.47f), box.Y + (box.Height * 0.22f));
        await Expect(map).ToHaveAttributeAsync("data-linked", "PFD1");
        await Expect(_page.Locator("[data-map-row='PFD1']")).ToHaveClassAsync(new Regex("map-pointed"));
        await Expect(_page.Locator(".map-tip")).ToHaveTextAsync("North field");
        // Escape hides the name while the pointer stays on the field.
        await map.Locator("canvas").FocusAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(_page.Locator(".map-tip")).ToBeHiddenAsync();
        await _page.Mouse.MoveAsync(box.X + (box.Width * 0.47f) + 5, box.Y + (box.Height * 0.22f));
        await Expect(_page.Locator(".map-tip")).ToBeHiddenAsync();
        await _page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y - 40);
        await Expect(_page.Locator(".map-pointed")).ToHaveCountAsync(0);
        await Expect(map).ToHaveAttributeAsync("data-linked", "");
        await Expect(_page.Locator(".map-tip")).ToBeHiddenAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_the_chosen_tasks_grid_which_a_button_hides()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var map = _page.Locator(".map");
        var gridButton = _page.GetByRole(AriaRole.Button, new() { Name = "Grid", Exact = true });
        // Nothing chosen: no grid and no row of layers.
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(gridButton).ToHaveCountAsync(0);
        await Expect(_page.Locator(".map-chip-row")).ToBeHiddenAsync();

        await TreeItem("Spring fertilizing").ClickAsync();

        await Expect(map).ToHaveAttributeAsync("data-grid", "8x11");
        // The task's partfield is marked, and the grid outside it shaded.
        await Expect(map).ToHaveAttributeAsync("data-selected", "PFD1");
        await Expect(map).ToHaveAttributeAsync("data-mask", "PFD1");
        await Expect(gridButton).ToHaveAttributeAsync("aria-pressed", "true");
        // The scale is in view at once, with what else the map draws, but for the partfield it outlines. Folded, it leaves
        // the map its room, and the cells their colours.
        var gridLegend = _page.GetByRole(AriaRole.List, new() { Name = "Legend of the grid" });
        await Expect(gridLegend).ToBeVisibleAsync();
        await Expect(gridLegend.Locator(".visually-hidden")).ToHaveTextAsync(["150 l/ha", "200 l/ha", "250 l/ha"]);
        await Expect(gridLegend.Locator(".map-number")).ToHaveTextAsync(["150", "200", "250"]);
        await Expect(_page.GetByRole(AriaRole.List, new() { Name = "Legend", Exact = true }).GetByRole(AriaRole.Listitem))
            .ToHaveTextAsync(["Guidance line", "Track of the TimeLog"]);
        await _page.Locator(".map-legends > summary").ClickAsync();
        await Expect(gridLegend).ToBeHiddenAsync();

        // Pointing at a cell outlines it and shows what it holds; a click keeps it shown and outlined, and the task
        // chosen.
        var cellText = new Regex("^Row \\d+, column \\d+ from the south-west corner: Zone \\d");
        var tip = _page.Locator(".map-tip");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(map).ToHaveAttributeAsync("data-kept", "true");
        var box = (await map.BoundingBoxAsync())!;
        var (x, y) = (box.X + (box.Width * 0.47f), box.Y + (box.Height * 0.22f));
        await _page.Mouse.MoveAsync(x, y);
        await Expect(tip).ToHaveTextAsync(cellText);
        await Expect(tip).Not.ToHaveClassAsync(new Regex("map-tip-pinned"));
        var cellAttribute = new Regex(@"^\d+,\d+$");
        await Expect(map).ToHaveAttributeAsync("data-pointed-cell", cellAttribute);
        await Expect(map).ToHaveAttributeAsync("data-pinned-cell", "");
        await _page.Mouse.ClickAsync(x, y);
        await Expect(tip).ToHaveClassAsync(new Regex("map-tip-pinned"));
        await Expect(map).ToHaveAttributeAsync("data-pinned-cell", cellAttribute);
        await Expect(_page.Locator(".map-cell")).ToHaveTextAsync(cellText);
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#select=TSK1&scope=TSK1$"));
        // Escape on the map closes it.
        await map.Locator("canvas").FocusAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(tip).ToBeHiddenAsync();
        await Expect(_page.Locator(".map-cell")).ToHaveCountAsync(0);
        await Expect(map).ToHaveAttributeAsync("data-pinned-cell", "");

        // Another task: its grid and its partfield, without the cell read on the last grid.
        await _page.Mouse.ClickAsync(x, y);
        await Expect(tip).ToHaveClassAsync(new Regex("map-tip-pinned"));
        await TreeItem("Top dressing").ClickAsync();
        await Expect(tip).ToBeHiddenAsync();
        await Expect(map).ToHaveAttributeAsync("data-pinned-cell", "");
        await Expect(map).ToHaveAttributeAsync("data-pointed-cell", "");
        await Expect(map).ToHaveAttributeAsync("data-grid", "14x13");
        await Expect(map).ToHaveAttributeAsync("data-selected", "PFD2");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");

        // The button hides the grid, also for the next task chosen, until it is pressed again.
        await gridButton.ClickAsync();
        await Expect(gridButton).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(map).ToHaveAttributeAsync("data-grid", "");
        await Expect(map).ToHaveAttributeAsync("data-mask", "");
        await TreeItem("Spring fertilizing").ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-selected", "PFD1");
        await Expect(map).ToHaveAttributeAsync("data-grid", "");
        await gridButton.ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-grid", "8x11");

        await TreeItem("Top dressing").ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-grid", "14x13");

        // A task without a grid: no grid, but its track. A partfield: neither.
        await TreeItem("Mowing").ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-grid", "");
        await Expect(map).ToHaveAttributeAsync("data-selected", "PFD3");
        await Expect(gridButton).ToHaveCountAsync(0);
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Track", Exact = true })).ToBeVisibleAsync();
        await Expect(map).ToHaveAttributeAsync("data-track", "1455");
        await TreeItem("Meadow").ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-grid", "");
        await Expect(_page.Locator(".map-chip-row")).ToBeHiddenAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_the_track_of_a_TimeLog_and_follows_the_chosen_task()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var map = _page.Locator(".map");
        var trackButton = _page.GetByRole(AriaRole.Button, new() { Name = "Track", Exact = true });
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(map).Not.ToHaveAttributeAsync("data-track", new Regex("."));

        await TreeItem("Spring fertilizing").ClickAsync();

        await Expect(map).ToHaveAttributeAsync("data-track", "973");
        // The dock takes room below the map: the map brings the track back into view in what is left.
        await Expect(_page.Locator(".timelog .timelog-charts")).ToBeVisibleAsync();
        await Expect(map).ToHaveAttributeAsync("data-kept", "true");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(trackButton).ToHaveAttributeAsync("aria-pressed", "true");

        // What it holds is in the dock below the map: its values, charted; the help says how many records it has.
        var values = _page.GetByRole(AriaRole.Region, new() { Name = "TimeLog", Exact = true });
        await Expect(values.Locator(".timelog-bar")).ToContainTextAsync("The TimeLog has 973 records.");
        await Expect(values.Locator(".timelog-body")).Not.ToContainTextAsync("973 records");
        await Expect(values.GetByRole(AriaRole.Combobox, new() { Name = "TimeLog of the task" })).ToHaveCountAsync(0);
        await Expect(values.GetByRole(AriaRole.Button, new() { Name = "found while reading" })).ToHaveCountAsync(0);
        await Expect(values.Locator(".timelog-of")).ToContainTextAsync(new Regex(@"^\s*2027-03-16 .+ UTC\+1\s*$"));
        await Expect(values.GetByRole(AriaRole.Heading, new() { Level = 3 })).ToHaveTextAsync(["Rate", "Total area"]);
        await Expect(values.Locator(".timelog-charts")).ToHaveAttributeAsync("data-drawn", "2");
        await Expect(values.GetByRole(AriaRole.Img, new() { Name = "Chart of Rate, from 150 l/ha to 250 l/ha" })).ToBeVisibleAsync();

        // Pointing at a moment in a chart marks where the machine was then on the track, until the pointer leaves. A
        // little right of the middle lies a pass; in the turns, nothing is recorded.
        var chart = (await values.Locator("[data-chart]").First.BoundingBoxAsync())!;
        await _page.Mouse.MoveAsync(chart.X + (chart.Width * 0.55f), chart.Y + (chart.Height / 2));
        await Expect(map).ToHaveAttributeAsync("data-moment", new Regex(@"^\d+$"));
        // At the curves stands what each value is then: of the area, the least and the most in the time step; and the time
        // below, as each chart has its own.
        var now = values.Locator("[data-now]");
        await Expect(now).ToHaveTextAsync([new Regex(@"^\d+ l/ha$"), new Regex(@"^[\d.]+ to [\d.]+ ha$")]);
        await Expect(now.First).ToBeVisibleAsync();
        var times = values.Locator("[data-time]");
        await Expect(times).ToHaveTextAsync([new Regex(@"^09:1\d:\d\d$"), new Regex(@"^09:1\d:\d\d$")]);
        // In a turn, only the time.
        for (var x = 0.55f; x < 0.7f && await now.First.IsVisibleAsync(); x += 0.005f)
        {
            await _page.Mouse.MoveAsync(chart.X + (chart.Width * x), chart.Y + (chart.Height / 2));
            await _page.WaitForTimeoutAsync(50);
        }

        await Expect(now.First).ToBeHiddenAsync();
        await Expect(now.Nth(1)).ToBeHiddenAsync();
        await Expect(times.First).ToBeVisibleAsync();
        await Expect(times.Nth(1)).ToBeVisibleAsync();
        await _page.Mouse.MoveAsync(5, chart.Y);
        await Expect(map).ToHaveAttributeAsync("data-moment", "");
        await Expect(times.First).ToBeHiddenAsync();
        await Expect(values.Locator(".timelog-range")).ToHaveTextAsync(["min 150 max 250 l/ha", "min 0.01 max 5.84 ha"]);

        // A DDI opens what is known about it, as in the devices.
        await values.GetByRole(AriaRole.Button, new() { Name = "DDI 116", Exact = true }).ClickAsync();
        var ddi = values.Locator(".ddi-popover:popover-open");
        await Expect(ddi).ToContainTextAsync(new Regex(@"In the file\s*0074.*ha, by the ", RegexOptions.Singleline));
        await Expect(ddi).ToContainTextAsync("Load a DDI export");
        await _page.Keyboard.PressAsync("Escape");
        await Expect(ddi).ToHaveCountAsync(0);

        // The map takes the height the dock leaves; the separator changes it, and the bar folds it.
        var frame = _page.Locator(".map-frame");
        var mapHeight = (await frame.BoundingBoxAsync())!.Height;
        var separator = values.GetByRole(AriaRole.Separator, new() { Name = "Height of the TimeLog" });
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
        var fold = values.GetByRole(AriaRole.Button, new() { Name = "TimeLog", Exact = true });
        await fold.ClickAsync();
        await Expect(fold).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(values.Locator(".timelog-charts")).ToBeHiddenAsync();
        await Expect(separator).ToHaveCountAsync(0);
        // Folded, it stays folded for the next task with a TimeLog.
        await TreeItem("Top dressing").ClickAsync();
        await Expect(_page.Locator(".timelog")).ToBeHiddenAsync();
        await TreeItem("Spring fertilizing").ClickAsync();
        await Expect(fold).ToHaveAttributeAsync("aria-expanded", "false");
        await fold.ClickAsync();
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "25");
        await Expect(values.GetByRole(AriaRole.Img, new() { Name = "Chart of Rate, from 150 l/ha to 250 l/ha" })).ToBeVisibleAsync();

        // The button hides the track, also when the task is chosen again, until it is pressed again; the charts stay.
        await trackButton.ClickAsync();
        await Expect(trackButton).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(map).ToHaveAttributeAsync("data-track", "");
        await Expect(values.Locator(".timelog-charts")).ToBeVisibleAsync();
        await TreeItem("Mowing").ClickAsync();
        await Expect(values.Locator(".timelog-of")).ToContainTextAsync(new Regex(@"^\s*2027-06-02 .+ UTC\+2\s*$"));
        await TreeItem("Spring fertilizing").ClickAsync();
        await Expect(values.Locator(".timelog-charts")).ToHaveAttributeAsync("data-drawn", "2");
        await Expect(map).ToHaveAttributeAsync("data-track", "");
        await trackButton.ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-track", "973");

        // Another task without a TimeLog: no track, and no dock with charts of another task.
        await TreeItem("Top dressing").ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-track", "");
        await Expect(_page.Locator(".timelog")).ToBeHiddenAsync();
        await Expect(_page.Locator(".timelog .timelog-charts")).ToHaveCountAsync(0);
        await Expect(trackButton).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Theory]
    [InlineData(375)]
    [InlineData(1024)]
    [InlineData(1440)]
    public async Task Keeps_the_charts_in_place_while_pointing_at_one(int width)
    {
        await _page.SetViewportSizeAsync(width, 812);
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await _page.GotoAsync(new Uri(_page.Url).GetLeftPart(UriPartial.Path) + "#select=TSK1");
        await Expect(_page.Locator(".timelog-charts")).ToHaveAttributeAsync("data-drawn", "2");
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-kept", "true");
        var chart = _page.Locator("[data-chart]").First;
        await chart.ScrollIntoViewIfNeededAsync();
        var before = (await chart.BoundingBoxAsync())!;
        // Also at the end of the last pass, the value stays in the chart.
        var value = _page.Locator("[data-now]").First;
        foreach (var share in new[] { 0.55f, 1 })
        {
            // The first moment from there back that has a record.
            for (var x = before.X + 64 + ((before.Width - 80) * share) - 1; x > before.X + 64; x--)
            {
                await _page.Mouse.MoveAsync(x, before.Y + 30);
                await _page.WaitForTimeoutAsync(30);
                if (await value.IsVisibleAsync())
                {
                    break;
                }
            }

            await Expect(value).ToBeVisibleAsync();
            var label = (await value.BoundingBoxAsync())!;
            Assert.InRange(label.X, before.X, before.X + before.Width - label.Width);
            Assert.InRange(label.Y, before.Y, before.Y + before.Height - label.Height);
        }

        var after = (await chart.BoundingBoxAsync())!;
        Assert.Equal((before.X, before.Y, before.Width, before.Height), (after.X, after.Y, after.Width, after.Height));

        // The bar has room for all in it.
        Assert.True(await _page.Locator(".timelog-bar").EvaluateAsync<bool>("bar => bar.scrollWidth <= bar.clientWidth"));

        // Nor does what stands in the headings run over each other or cut the title or the device
        // element, also when a DDI's name or a note is long, or all of them are.
        foreach (var pinned in new[] { false, true })
        {
            if (pinned)
            {
                await _page.GetByRole(AriaRole.Button, new() { Name = "Pin Rate" }).ClickAsync();
                await Expect(_page.Locator(".timelog-stacked")).ToHaveCountAsync(1);
                // Drawn again, as what is drawn has a width of its own.
                await _page.WaitForFunctionAsync("() => { const chart = document.querySelector('.timelog-stacked .timelog-chart'); return chart.querySelector('canvas')?.offsetWidth === chart.clientWidth; }");
            }

            foreach (var name in new[] { "timelog-dictionary", "timelog-note", "all" })
            {
                var spoilt = await _page.EvaluateAsync<bool>("""
                name => {
                    const heading = document.querySelector('.timelog-charts li');
                    const first = heading.querySelector(name === 'timelog-dictionary' ? '.timelog-title' : '.timelog-origin');
                    const long = heading.querySelector('.timelog-origin').cloneNode();
                    long.className = `timelog-fact ${name === 'all' ? 'timelog-note' : name}`;
                    long.textContent = name !== 'timelog-dictionary' ? 'scaled by the data dictionary'
                        : 'A name that is far too long to fit into the row it stands in, whatever its width in this window';
                    first.after(long);
                    const changed = [];
                    const say = (part, words) => {
                        const texts = document.createTreeWalker(heading.querySelector(part), NodeFilter.SHOW_TEXT);
                        while (texts.nextNode()) {
                            if (texts.currentNode.data.trim()) {
                                changed.push([texts.currentNode, texts.currentNode.data]);
                                texts.currentNode.data = words;
                                return;
                            }
                        }
                    };
                    if (name === 'all') {
                        say('.timelog-title', 'Application rate actual');
                        say('.timelog-device', 'A sprayer with a long name');
                        say('.timelog-origin', 'Section 12 left');
                    }
                    // Any part of a pixel too narrow, it is shortened, or goes to a second line.
                    const text = document.createRange();
                    text.selectNodeContents(first);
                    const cut = text.getBoundingClientRect().width > first.getBoundingClientRect().width + 0.01 || first.getBoundingClientRect().height > 32;
                    const parts = ['.timelog-title', '.timelog-dictionary', '.timelog-detail', '.timelog-range', '.timelog-pin']
                        .map(part => heading.querySelector(part)?.getBoundingClientRect()).filter(box => box);
                    const over = parts.some((a, i) => parts.slice(i + 1)
                        .some(b => a.right > b.left + 1 && a.left < b.right - 1 && a.bottom > b.top + 1 && a.top < b.bottom - 1));
                    long.remove();
                    changed.forEach(([text, was]) => text.data = was);
                    return cut || over;
                }
                """, name);
                Assert.False(spoilt);
            }
        }

        await NoErrorsAsync();
    }

    [Theory]
    [InlineData(375, 812)]
    [InlineData(1440, 700)]
    [InlineData(1440, 450)]
    public async Task Keeps_the_map_above_the_TimeLog_at_its_greatest_height(int width, int height)
    {
        await _page.SetViewportSizeAsync(width, height);
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await _page.GotoAsync(new Uri(_page.Url).GetLeftPart(UriPartial.Path) + "#select=TSK1&scope=TSK1");
        // The bar that says what is highlighted takes height too.
        await Expect(_page.Locator(".map-panel").GetByRole(AriaRole.Button, new() { Name = "Clear" })).ToBeVisibleAsync();
        // On a phone, the legend would cover much of the map: it starts folded.
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(_page.Locator(".map-legends[open]")).ToHaveCountAsync(width < 640 ? 0 : 1);
        await Expect(_page.Locator(".timelog-charts")).ToHaveAttributeAsync("data-drawn", "2");
        var separator = _page.GetByRole(AriaRole.Separator, new() { Name = "Height of the TimeLog" });
        await separator.PressAsync("Home");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "75");

        var frame = (await _page.Locator(".map-frame").BoundingBoxAsync())!;
        var dock = (await _page.Locator(".timelog").BoundingBoxAsync())!;
        Assert.InRange(frame.Y + frame.Height, 0, dock.Y);
        Assert.InRange(frame.Height, 220, height);
        Assert.InRange(dock.Height, 120, height);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Opens_a_recording_without_partfields_at_its_track()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "recording.zip", MimeType = "application/zip", Buffer = Recording() });

        // Its only task is chosen, without a step to go back to, and its track drawn, though its status is "not available".
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Baling");
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(_page.Locator(".timelog-bar")).ToContainTextAsync("The TimeLog has 3 records.");

        // More values than are charted at first, but the one that stayed the same: the button for more, read out in full, does not make the page scroll.
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Show 1 more" })).ToHaveCountAsync(1);
        Assert.True(await _page.EvaluateAsync<bool>("() => document.documentElement.scrollHeight <= innerHeight"));

        // The set itself can still be chosen, and stays chosen.
        await _page.Locator(".nav-set").First.ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("recording.zip");

        // Opened after another set in which an element was chosen, it opens at its task too, and stays there.
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "TASKDATA.XML", MimeType = "text/xml", Buffer = Encoding.UTF8.GetBytes(
                "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\"><TSK A=\"TSK2\" B=\"Sowing\" G=\"1\"/></ISO11783_TaskData>") });
        await TreeItem("Sowing").ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Sowing");
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "recording.zip", MimeType = "application/zip", Buffer = Recording() });
        await Expect(_page.Locator(".timelog-bar")).ToContainTextAsync("The TimeLog has 3 records.");
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Baling");
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#select=TSK1$"));
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Picks_one_of_a_tasks_TimeLogs_and_says_what_reading_it_found()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "recordings.zip", MimeType = "application/zip", Buffer = Recordings() });
        var map = _page.Locator(".map");
        var dock = _page.GetByRole(AriaRole.Region, new() { Name = "TimeLog", Exact = true });
        var picker = dock.GetByRole(AriaRole.Combobox, new() { Name = "TimeLog of the task" });
        var track = _page.GetByRole(AriaRole.Button, new() { Name = "Track", Exact = true });

        // By when they start; the one whose records are missing by its file.
        await Expect(picker.Locator("option")).ToHaveTextAsync(["2023-10-22 10:00:00", "2023-10-22 11:00:00", "2023-10-22 12:00:00", "TLG00004"]);
        await Expect(map).ToHaveAttributeAsync("data-track", "3");
        await Expect(dock.Locator(".timelog-of")).ToHaveTextAsync(new Regex(@"^\s*to 10:00:0\d\s*$"));
        var problems = dock.GetByRole(AriaRole.Button, new() { Name = "found while reading the TimeLog" });
        await Expect(problems).ToHaveCountAsync(0);

        // One cut off: its warning is counted in the bar and listed on request, also while the dock is folded.
        await picker.FocusAsync();
        await picker.SelectOptionAsync("1");
        await Expect(map).ToHaveAttributeAsync("data-track", "2");
        await Expect(picker).ToBeFocusedAsync();
        await dock.GetByRole(AriaRole.Button, new() { Name = "TimeLog", Exact = true }).ClickAsync();
        await Expect(problems).ToHaveAccessibleNameAsync("1 problem found while reading the TimeLog");
        await problems.ClickAsync();
        await Expect(_page.Locator("#timelog-problems li")).ToHaveCountAsync(1);
        await Expect(_page.Locator("#timelog-problems li")).ToBeInViewportAsync();
        await _page.Keyboard.PressAsync("Escape");
        await dock.GetByRole(AriaRole.Button, new() { Name = "TimeLog", Exact = true }).ClickAsync();

        // One without positions: its values are charted, and the map keeps the others' tracks.
        await picker.SelectOptionAsync("2");
        await Expect(dock.Locator(".timelog-body")).ToContainTextAsync("3 records, none with a position, so it has no track on the map.");
        await Expect(dock.Locator(".timelog-charts")).ToHaveAttributeAsync("data-drawn", "6");
        await Expect(map).ToHaveAttributeAsync("data-track", "");
        await Expect(map).ToHaveAttributeAsync("data-others", "0 1");
        await Expect(track).ToBeVisibleAsync();

        // One that cannot be read: why, and the others can still be picked.
        await picker.SelectOptionAsync("3");
        await Expect(dock.Locator(".timelog-body")).ToContainTextAsync("The TimeLog cannot be read.");
        await Expect(dock.GetByRole(AriaRole.Status).First).ToContainTextAsync(new Regex("cannot be read: .+"));
        await Expect(dock.Locator(".timelog-charts")).ToHaveCountAsync(0);
        await picker.SelectOptionAsync("0");
        await Expect(map).ToHaveAttributeAsync("data-track", "3");
        await Expect(track).ToBeVisibleAsync();

        // In a narrow window the bar keeps the picker's texts whole.
        await _page.SetViewportSizeAsync(390, 800);
        Assert.True((await picker.BoundingBoxAsync())!.Width > 140);
        Assert.True(await _page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"));
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Does_not_scroll_the_page_for_a_long_list_of_problems()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "More examples" }).ClickAsync();
        await _page.GetByRole(AriaRole.Menuitem, new() { Name = "Example with problems" }).ClickAsync();
        await _page.GetByRole(AriaRole.Tab, new() { Name = "Problems" }).ClickAsync();
        await Expect(_page.Locator("#view-problems .problem-row")).ToHaveCountAsync(12);

        Assert.True(await _page.EvaluateAsync<bool>("() => document.documentElement.scrollHeight <= innerHeight"));
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Asks_which_set_of_a_zip_to_open_and_leads_to_the_others()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        static byte[] Set(string task) => Encoding.UTF8.GetBytes(
            "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + $"<TSK A=\"TSK1\" B=\"{task}\" G=\"1\"/></ISO11783_TaskData>");
        var usb = new FilePayload { Name = "usb.zip", MimeType = "application/zip", Buffer = Zip(
            ("USB/2023/TASKDATA.XML", Set("Sowing")), ("USB/2024/TASKDATA.XML", Set("Baling")), ("USB/Broken/TASKDATA.XML", [1])) };
        var picker = _page.GetByRole(AriaRole.Dialog, new() { Name = "Choose a set" });
        var title = _page.Locator(".nav-set strong");

        // Asked over the homepage; closed without a choice, the homepage stays, and the same file can be chosen again.
        await _page.Locator("#home-file").SetInputFilesAsync(usb);
        await Expect(picker).ToContainTextAsync("usb.zip holds 3 sets");
        await Expect(picker).ToContainTextAsync("Not readable");
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "2023" })).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(picker).ToBeHiddenAsync();
        await Expect(_page.Locator(".home")).ToBeVisibleAsync();
        await _page.Locator("#home-file").SetInputFilesAsync(usb);
        await picker.GetByRole(AriaRole.Button, new() { Name = "2024" }).ClickAsync();
        await Expect(title).ToHaveTextAsync("usb.zip › 2024");
        await Expect(TreeItem("Baling")).ToBeVisibleAsync();

        // Another one from the list of files.
        await _page.GetByRole(AriaRole.Tab, new() { Name = "Files" }).ClickAsync();
        await Expect(_page.Locator("#view-files tbody tr")).ToHaveCountAsync(1);
        await _page.GetByRole(AriaRole.Button, new() { Name = "Open this set: 2023" }).ClickAsync();
        await Expect(title).ToHaveTextAsync("usb.zip › 2023");
        await Expect(TreeItem("Sowing")).ToBeVisibleAsync();

        // And from the menu; the open one is not offered.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Open another…" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Another set in usb.zip…" }).ClickAsync();
        await Expect(picker).ToContainTextAsync("Open now");
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "2023" })).ToHaveCountAsync(0);
        await picker.GetByRole(AriaRole.Button, new() { Name = "2024" }).ClickAsync();
        await Expect(picker).ToBeHiddenAsync();
        await Expect(title).ToHaveTextAsync("usb.zip › 2024");

        // With a change that no download holds, both places ask first; declining keeps the set.
        await TreeItem("Baling").ClickAsync();
        var details = _page.Locator(".model-details");
        await details.GetByRole(AriaRole.Button, new() { Name = "Rename", Exact = true }).ClickAsync();
        await details.GetByRole(AriaRole.Textbox, new() { Name = "Name (optional)" }).FillAsync("Baling hay");
        await details.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Expect(_page.Locator("#set-changes-button")).ToContainTextAsync("1 change in this tab");
        var asked = new ConcurrentQueue<string>();
        _page.Dialog += (_, dialog) =>
        {
            asked.Enqueue(dialog.Message);
            _ = dialog.DismissAsync();
        };
        await _page.GetByRole(AriaRole.Tab, new() { Name = "Files" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Open this set: 2023" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Open another…" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Another set in usb.zip…" }).ClickAsync();
        await picker.GetByRole(AriaRole.Button, new() { Name = "2023" }).ClickAsync();
        await picker.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(picker).ToBeHiddenAsync();
        const string Question = "Open usb.zip › 2023 and drop the 1 change made in this tab? No download holds it yet.";
        Assert.Equal([Question, Question], asked);
        await Expect(title).ToHaveTextAsync("usb.zip › 2024");
        await Expect(TreeItem("Baling hay")).ToBeVisibleAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Says_when_no_set_of_a_zip_can_be_read()
    {
        await _page.Locator("#home-file").SetInputFilesAsync(
            new FilePayload { Name = "usb.zip", MimeType = "application/zip", Buffer = Zip(("A/TASKDATA.XML", [1]), ("B/TASKDATA.XML", [1])) });

        await Expect(_page.GetByRole(AriaRole.Dialog, new() { Name = "Choose a set" })).ToContainTextAsync("None of them can be read.");
        await NoErrorsAsync();
    }

    private static byte[] Zip(params (string Path, byte[] Content)[] files)
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var entry = archive.CreateEntry(path).Open();
                entry.Write(content);
            }
        }

        return zip.ToArray();
    }

    // A made-up set as a machine may write it: no partfield, one task, and a TimeLog of three positions with the status
    // "not available" (15) and eight values.
    private static byte[] Recording() => Recording(
        "<TLG A=\"TLG00001\" C=\"1\"/>", ("TLG00001.XML", RecordingHeader()), ("TLG00001.BIN", RecordingLog(10)));

    [Fact]
    public async Task Draws_the_tracks_of_a_tasks_other_TimeLogs_and_chooses_one_by_a_click()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "beside.zip", MimeType = "application/zip", Buffer = RecordingsBeside() });
        var map = _page.Locator(".map");
        var picker = _page.GetByRole(AriaRole.Combobox, new() { Name = "TimeLog of the task" });
        await TreeItem("Baling").ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-others", "1 2 3");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await Expect(map).ToHaveAttributeAsync("data-kept", "true");

        // Three lie side by side, the first in the west, and are in view: the last of them is near the eastern edge. It is
        // found by its tip. The fourth, 21 km away, does not zoom the map out.
        var box = (await map.BoundingBoxAsync())!;
        var (x, y) = (0f, box.Y + (box.Height / 2));
        var tip = _page.Locator(".map-tip");
        for (x = box.X + (box.Width / 2) + 20; x < box.X + box.Width; x += 2)
        {
            await _page.Mouse.MoveAsync(x, y);
            if (await tip.IsVisibleAsync() && await tip.TextContentAsync() == "TimeLog 2023-10-22 12:00:00")
            {
                break;
            }
        }

        var zoom = await map.GetAttributeAsync("data-zoom");
        await _page.Mouse.ClickAsync(x, y);
        await Expect(picker).ToHaveValueAsync("2");
        await Expect(map).ToHaveAttributeAsync("data-others", "0 1 3");
        await Expect(map).ToHaveAttributeAsync("data-zoom", zoom!);

        // The switch hides them all.
        var track = _page.GetByRole(AriaRole.Button, new() { Name = "Track", Exact = true });
        await track.ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-others", "");
        await Expect(map).ToHaveAttributeAsync("data-track", "");
        await track.ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-others", "0 1 3");

        // Another task's, or none: gone.
        await TreeItem("Empty").ClickAsync();
        await Expect(map).ToHaveAttributeAsync("data-others", "");
    }

    [Fact]
    public async Task Colours_the_tracks_by_the_value_picked_and_shows_only_its_chart()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await TreeItem("Wheat harvest").ClickAsync();
        var map = _page.Locator(".map");
        var dock = _page.GetByRole(AriaRole.Region, new() { Name = "TimeLog", Exact = true });
        var charts = dock.Locator(".timelog-charts");
        var value = dock.GetByRole(AriaRole.Combobox, new() { Name = "Value", Exact = true });
        await Expect(map).ToHaveAttributeAsync("data-others", new Regex(@"^\d+ \d+$"));
        await Expect(charts).ToHaveAttributeAsync("data-drawn", "5");
        // What never changed has no chart.
        var unchanged = dock.GetByRole(AriaRole.Region, new() { Name = "Unchanged" });
        await Expect(unchanged.GetByRole(AriaRole.Listitem)).ToHaveTextAsync(new Regex(@"^\s*Cutting width[\s\S]+\s[\d.]+ m\s*$"));
        // Of the partfields, the legend has only what the task's has.
        await Expect(_page.GetByRole(AriaRole.List, new() { Name = "Legend", Exact = true }).GetByRole(AriaRole.Listitem))
            .ToHaveTextAsync(["Chosen partfield", "Track of the TimeLog", "Other TimeLogs of the task"]);
        await Expect(value.Locator("option")).ToHaveCountAsync(7);

        await value.SelectOptionAsync("Yield");
        await Expect(charts).ToHaveAttributeAsync("data-drawn", "1");
        await Expect(charts.GetByRole(AriaRole.Heading)).ToHaveTextAsync("Yield");
        var fold = dock.GetByRole(AriaRole.Button, new() { Name = "TimeLog", Exact = true });
        await fold.ClickAsync();
        await Expect(dock.Locator(".timelog-body")).ToBeHiddenAsync();
        await fold.ClickAsync();
        await Expect(charts).ToBeVisibleAsync();
        await Expect(map).ToHaveAttributeAsync("data-value", "true");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        var legend = _page.GetByRole(AriaRole.List, new() { Name = "Legend of the track" });
        await Expect(_page.Locator(".map-legends")).ToContainTextAsync("All TimeLogs: Yield t/ha");
        await Expect(legend.Locator("li")).ToHaveCountAsync(6);
        await Expect(legend).ToBeVisibleAsync();
        // Nothing else to explain in this partfield.
        await Expect(_page.GetByRole(AriaRole.List, new() { Name = "Legend", Exact = true })).ToBeHiddenAsync();

        // Pointed at, the track says what the value is there.
        var box = (await map.BoundingBoxAsync())!;
        var tip = _page.Locator(".map-tip");
        for (var y = box.Y + 20; y < box.Y + box.Height && !(await tip.IsVisibleAsync() && (await tip.TextContentAsync())!.StartsWith("Yield: ", StringComparison.Ordinal)); y += 2)
        {
            await _page.Mouse.MoveAsync(box.X + (box.Width / 2), y);
            await _page.WaitForTimeoutAsync(30);
        }

        await Expect(tip).ToHaveTextAsync(new Regex(@"^Yield: [\d.]+ t/ha$"));

        // Another TimeLog keeps the value; a task that does not log it shows all of its own again.
        await dock.GetByRole(AriaRole.Combobox, new() { Name = "TimeLog of the task" }).SelectOptionAsync("1");
        await Expect(value.Locator("option:checked")).ToHaveTextAsync("Yield");
        await Expect(map).ToHaveAttributeAsync("data-value", "true");
        await TreeItem("Mowing").ClickAsync();
        await Expect(value.Locator("option:checked")).ToHaveTextAsync("All values");
        await Expect(map).ToHaveAttributeAsync("data-value", "");
        await Expect(legend).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Leaves_room_for_the_device_beside_a_long_name_of_an_unchanged_value()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await TreeItem("Wheat harvest").ClickAsync();
        var row = _page.Locator(".timelog-unchanged li");
        // An ordinary name beside a short device stays in one line.
        await _page.SetViewportSizeAsync(1600, 900);
        await row.EvaluateAsync("row => { row.querySelector('.timelog-title').textContent = 'Working pressure'; row.querySelector('.timelog-device').textContent = 'Sprayer'; row.querySelector('.timelog-origin').textContent = 'Boom'; }");
        Assert.InRange((await row.Locator(".timelog-title").BoundingBoxAsync())!.Height, 10, 32);

        await row.EvaluateAsync("""
            row => {
                const say = (part, words) => { row.querySelector(part).textContent = words; };
                say('.timelog-title', 'Setpoint volume per area application rate');
                say('.timelog-device', 'A sprayer with a long name');
                say('.timelog-origin', 'Section 12');
                say('.timelog-range', '1250.00 l/ha');
            }
            """);
        foreach (var width in new[] { 375, 500, 980, 1024, 1130, 1440, 1580, 1920 })
        {
            await _page.SetViewportSizeAsync(width, 900);
            var problem = await row.EvaluateAsync<string?>("""
                row => {
                    const box = part => row.querySelector(part).getBoundingClientRect();
                    const origin = row.querySelector('.timelog-origin');
                    if (origin.scrollWidth > origin.clientWidth && origin.clientWidth > 0 || box('.timelog-origin').width < 40) { return 'The device element is cut.'; }
                    const parts = ['.timelog-name', '.timelog-detail', '.timelog-origin', '.timelog-range', '.timelog-pin'].map(box);
                    const over = parts.some((a, i) => parts.slice(i + 1).some((b, j) => !(i === 1 && j === 0)
                        && a.right > b.left + 1 && a.left < b.right - 1 && a.bottom > b.top + 1 && a.top < b.bottom - 1));
                    return over ? 'Parts overlap.' : null;
                }
                """);
            Assert.True(problem is null, $"{width} px: {problem}");
        }
    }

    [Fact]
    public async Task Draws_the_charts_after_all_once_their_library_can_be_loaded()
    {
        var refused = 0;
        await _page.RouteAsync(new Regex(@"/lib/echarts/"), route => refused++ == 0 ? route.AbortAsync() : route.ContinueAsync());
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await _page.GetByRole(AriaRole.Treeitem, new() { Name = "Spring fertilizing", Exact = true }).ClickAsync();
        var failure = _page.GetByText("The charts could not be shown.");
        await Assertions.Expect(failure).ToBeVisibleAsync();

        await _page.GetByRole(AriaRole.Combobox, new() { Name = "Value", Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = "Rate" });
        await Assertions.Expect(_page.Locator("[data-chart] canvas").First).ToBeVisibleAsync();
        await Assertions.Expect(failure).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Keeps_pinned_charts_on_top_with_the_time_zoomed_into()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await TreeItem("Wheat harvest").ClickAsync();
        var dock = _page.GetByRole(AriaRole.Region, new() { Name = "TimeLog", Exact = true });
        var charts = dock.Locator(".timelog-charts");
        var titles = charts.GetByRole(AriaRole.Heading);
        await Expect(charts).ToHaveAttributeAsync("data-drawn", "5");
        var names = await titles.AllTextContentsAsync();

        // The axis of the harvested mass has three round numbers, others for the time zoomed into.
        Task<double[]> AxisAsync() => _page.EvaluateAsync<double[]>(
            "() => { const { min, max, interval } = echarts.getInstanceByDom(document.querySelectorAll('[data-chart]')[1]).getOption().yAxis[0]; return [min, max, interval]; }");
        double[] whole = [0, 40, 20];
        Assert.Equal(whole, await AxisAsync());

        // Zoomed, then pinned in this order: the charts drawn again keep the time zoomed into.
        await charts.Locator(".timelog-chart").First.HoverAsync();
        await _page.Keyboard.DownAsync("Control");
        for (var turn = 0; turn < 100 && (await AxisAsync()).SequenceEqual(whole); turn++)
        {
            await _page.Mouse.WheelAsync(0, -300);
            await _page.WaitForTimeoutAsync(50);
        }

        await _page.Keyboard.UpAsync("Control");
        await Expect(charts).ToHaveAttributeAsync("data-zoom", new Regex(@"^(?!0 100$)\d+ \d+$"));
        // Once the last turn has arrived.
        await _page.WaitForTimeoutAsync(300);
        var zoom = await charts.GetAttributeAsync("data-zoom");
        var axis = await AxisAsync();
        Assert.NotEqual(whole, axis);
        Assert.Equal(axis[1] - axis[0], 2 * axis[2], 6);
        ILocator Pin(string name) => dock.GetByRole(AriaRole.Button, new() { Name = $"Pin {name}", Exact = true });
        await Pin(names[3]).ClickAsync();
        await Expect(titles).ToHaveTextAsync([names[3], names[0], names[1], names[2], names[4]]);
        await Expect(Pin(names[3])).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Pin(names[3])).ToBeFocusedAsync();
        await Pin(names[1]).ClickAsync();
        await Expect(titles).ToHaveTextAsync([names[3], names[1], names[0], names[2], names[4]]);
        await Expect(charts).ToHaveAttributeAsync("data-drawn", "5");
        await Expect(charts).ToHaveAttributeAsync("data-zoom", zoom!);

        // One that stayed the same goes from its own list to the pinned ones and back.
        var unchanged = dock.GetByRole(AriaRole.Region, new() { Name = "Unchanged" });
        await Pin("Cutting width").ClickAsync();
        await Expect(titles).ToHaveTextAsync([names[3], names[1], "Cutting width", names[0], names[2], names[4]]);
        await Expect(unchanged).ToHaveCountAsync(0);
        // Its value stands where the others have theirs: at the right, before the pin.
        await Expect(charts.Locator(".timelog-constant .timelog-range")).ToHaveTextAsync(new Regex(@"^\s*always [\d.]+ m\s*$"));
        var ends = new List<float>();
        foreach (var range in await charts.Locator(".timelog-stacked .timelog-range").AllAsync())
        {
            var box = (await range.BoundingBoxAsync())!;
            ends.Add(box.X + box.Width);
        }

        Assert.Equal(3, ends.Count);
        Assert.All(ends, end => Assert.Equal(ends[0], end, 1f));
        await Expect(Pin("Cutting width")).ToBeFocusedAsync();
        await Pin("Cutting width").ClickAsync();
        await Expect(unchanged.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(1);
        await Expect(titles).ToHaveCountAsync(5);
        await Expect(Pin("Cutting width")).ToBeFocusedAsync();

        // A value picked comes first, the pinned ones stay below it; unpinned, a chart goes.
        await dock.GetByRole(AriaRole.Combobox, new() { Name = "Value", Exact = true }).SelectOptionAsync(names[0]);
        await Expect(titles).ToHaveTextAsync([names[0], names[3], names[1]]);
        await Expect(charts).ToHaveAttributeAsync("data-drawn", "3");
        await Expect(charts).ToHaveAttributeAsync("data-zoom", zoom!);
        // As high as the dock lets them, also once it is low again.
        var chart = charts.Locator(".timelog-chart").First;
        var separator = dock.GetByRole(AriaRole.Separator);
        var height = (await chart.BoundingBoxAsync())!.Height;
        await separator.PressAsync("ArrowUp");
        await separator.PressAsync("ArrowUp");
        await separator.PressAsync("ArrowUp");
        await Expect(separator).Not.ToHaveAttributeAsync("aria-valuenow", "30");
        await separator.PressAsync("ArrowDown");
        await separator.PressAsync("ArrowDown");
        await separator.PressAsync("ArrowDown");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "30");
        Assert.Equal(height, (await chart.BoundingBoxAsync())!.Height, 1f);
        await Pin(names[3]).ClickAsync();
        await Expect(titles).ToHaveTextAsync([names[0], names[1]]);
        await Expect(dock.Locator(".timelog-body")).ToBeFocusedAsync();

        // A value without a chart leaves the height to those with one.
        await dock.GetByRole(AriaRole.Combobox, new() { Name = "Value", Exact = true }).SelectOptionAsync("Cutting width");
        await Expect(titles).ToHaveTextAsync(["Cutting width", names[1]]);
        Assert.InRange((await charts.Locator(".timelog-constant").BoundingBoxAsync())!.Height, 10, 60);
        await dock.GetByRole(AriaRole.Combobox, new() { Name = "Value", Exact = true }).SelectOptionAsync(names[0]);

        // Another TimeLog, read already, takes over the list with its buttons.
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-others", new Regex(@"^\d+ \d+$"));
        await dock.GetByRole(AriaRole.Combobox, new() { Name = "TimeLog of the task" }).SelectOptionAsync("1");
        await Expect(titles).ToHaveTextAsync([names[0], names[1]]);
        await dock.GetByRole(AriaRole.Combobox, new() { Name = "Value", Exact = true }).SelectOptionAsync("");
        await Pin(names[2]).ClickAsync();
        await Expect(titles.Nth(1)).ToHaveTextAsync(names[2]);
        await Expect(Pin(names[2])).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Writes_the_numbers_of_a_scale_beside_each_other_in_one_row()
    {
        await _page.GetByRole(AriaRole.Switch, new() { Name = "Background maps" }).UncheckAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await TreeItem("Top dressing").ClickAsync();
        var numbers = _page.GetByRole(AriaRole.List, new() { Name = "Legend of the grid" }).Locator(".map-number");
        await Expect(numbers).ToHaveTextAsync(["130", "152", "175", "197", "220", "242"]);
        var boxes = new List<LocatorBoundingBoxResult>();
        foreach (var number in await numbers.AllAsync())
        {
            boxes.Add((await number.BoundingBoxAsync())!);
        }

        Assert.All(boxes.Zip(boxes.Skip(1)), pair =>
        {
            Assert.Equal(pair.First.Y, pair.Second.Y, 1f);
            Assert.True(pair.First.X + pair.First.Width < pair.Second.X, "Two numbers overlap.");
        });
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Fills_the_view_with_a_TimeLog_that_has_no_map_above_it()
    {
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(new FilePayload
        {
            Name = "nowhere.zip",
            MimeType = "application/zip",
            Buffer = Recording("<TLG A=\"TLG00001\" C=\"1\"/>", ("TLG00001.XML", RecordingHeader(positions: false)), ("TLG00001.BIN", RecordingLog(10, positions: false))),
        });
        var dock = _page.GetByRole(AriaRole.Region, new() { Name = "TimeLog", Exact = true });
        await Expect(dock.Locator(".timelog-charts")).ToHaveAttributeAsync("data-drawn", "6");
        await Expect(_page.Locator(".map-frame")).ToHaveCountAsync(0);
        await Expect(_page.Locator(".map-panel")).ToContainTextAsync("and the chosen task has no track.");

        // Over a chart, the wheel scrolls the list, and zooms only with Ctrl.
        var body = dock.Locator(".timelog-body");
        const string Zoomed = "() => { const zoom = echarts.getInstanceByDom(document.querySelector('[data-chart]')).getOption().dataZoom[0]; return zoom.end - zoom.start < 100; }";
        await dock.Locator("[data-chart]").First.HoverAsync();
        await _page.Keyboard.DownAsync("Control");
        await _page.Mouse.WheelAsync(0, -200);
        await _page.WaitForFunctionAsync(Zoomed);
        await _page.Keyboard.UpAsync("Control");
        Assert.Equal(0, await body.EvaluateAsync<double>("e => e.scrollTop"));
        await _page.Mouse.WheelAsync(0, 100);
        await _page.WaitForFunctionAsync("() => document.querySelector('.timelog-body').scrollTop > 50");

        // Nothing shares the height with it, so there is no separator to drag.
        await Expect(dock.GetByRole(AriaRole.Separator)).ToHaveCountAsync(0);
        var view = (await _page.Locator(".view-map").BoundingBoxAsync())!;
        var box = (await dock.BoundingBoxAsync())!;
        Assert.Equal(view.Y + view.Height, box.Y + box.Height, 1f);
    }

    // A task with three TimeLogs side by side and a fourth far away, and one without any.
    private static byte[] RecordingsBeside() => Recording(
        string.Concat(Enumerable.Range(1, 4).Select(i => $"<TLG A=\"TLG0000{i}\" C=\"1\"/>")) + "</TSK><TSK A=\"TSK2\" B=\"Empty\" G=\"1\">",
        [.. Enumerable.Range(1, 4).SelectMany(i => new (string, byte[])[]
        {
            ($"TLG0000{i}.XML", RecordingHeader()),
            ($"TLG0000{i}.BIN", RecordingLog((uint)(9 + i), east: i == 4 ? 3_000_000 : i * 3000)),
        })]);

    // The same task with four TimeLogs: one as above, one cut off in its last record, one without positions, and one whose
    // records are missing.
    private static byte[] Recordings() => Recording(
        string.Concat(Enumerable.Range(1, 4).Select(i => $"<TLG A=\"TLG0000{i}\" C=\"1\"/>")),
        ("TLG00001.XML", RecordingHeader()),
        ("TLG00001.BIN", RecordingLog(10)),
        ("TLG00002.XML", RecordingHeader()),
        ("TLG00002.BIN", RecordingLog(11)[..^50]),
        ("TLG00003.XML", RecordingHeader(positions: false)),
        ("TLG00003.BIN", RecordingLog(12, positions: false)),
        ("TLG00004.XML", RecordingHeader()));

    private static byte[] Recording(string timeLogs, params (string Path, byte[] Content)[] files)
    {
        var taskData = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"2\">"
            + $"<TSK A=\"TSK1\" B=\"Baling\" G=\"4\">{timeLogs}</TSK></ISO11783_TaskData>";
        return Zip([("TASKDATA.XML", Encoding.UTF8.GetBytes(taskData)), .. files]);
    }

    private const int RecordedValues = 8;

    private static byte[] RecordingHeader(bool positions = true) => Encoding.UTF8.GetBytes(
        "<TIM A=\"\" D=\"4\">" + (positions ? "<PTN A=\"\" B=\"\" D=\"\"/>" : null)
        + string.Concat(Enumerable.Range(1, RecordedValues).Select(v => $"<DLV A=\"{v:X4}\" B=\"\" C=\"DET1\"/>")) + "</TIM>");

    private static byte[] RecordingLog(uint hour, bool positions = true, int east = 0)
    {
        using var log = new MemoryStream();
        using (var writer = new BinaryWriter(log, Encoding.UTF8, leaveOpen: true))
        {
            for (var i = 0; i < 3; i++)
            {
                writer.Write((hour * 3_600_000) + (uint)(i * 1000));
                writer.Write((ushort)16_000);
                if (positions)
                {
                    writer.Write(500_000_000 + (i * 1000));
                    writer.Write(100_000_000 + east);
                    writer.Write((byte)15);
                }

                writer.Write((byte)RecordedValues);
                for (byte v = 0; v < RecordedValues; v++)
                {
                    writer.Write(v);
                    writer.Write(i * v);
                }
            }
        }

        return log.ToArray();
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

    // The map shows all partfields; a little left of the middle, near the top, lies the north field, in maps from
    // about as tall as wide to twice as wide. In narrow windows the click shows the popup, which the announcement
    // then mentions.
    private async Task ChooseNorthFieldOnTheMapAsync(bool popup = false)
    {
        var map = _page.Locator(".map");
        await Expect(map).ToHaveAttributeAsync("data-drawn", "true");
        await map.ScrollIntoViewIfNeededAsync();
        await Expect(map).ToHaveAttributeAsync("data-kept", "true");
        var box = await map.BoundingBoxAsync();
        Assert.NotNull(box);
        await _page.Mouse.ClickAsync(box.X + (box.Width * 0.47f), box.Y + (box.Height * 0.22f));

        await Expect(map).ToHaveAttributeAsync("data-selected", "PFD1");
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("[#&]select=PFD1$"));
        var areas = "North field: stated area 5.81 ha; area of the boundary 5.8296 ha, 0.3 % more than stated.";
        await Expect(_page.Locator(".map-chosen")).ToHaveTextAsync(popup ? areas + " Its details are a button away, after the map." : areas);
    }

    // An element's row in the navigator tree.
    private ILocator TreeItem(string name) =>
        _page.GetByRole(AriaRole.Tree, new() { Name = "Elements" })
            .GetByRole(AriaRole.Treeitem, new() { NameRegex = new System.Text.RegularExpressions.Regex($"^{System.Text.RegularExpressions.Regex.Escape(name)}(,|$)") });

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    private async Task NoErrorsAsync()
    {
        Assert.Empty(_errors);
        Assert.False(await _page.Locator("#blazor-error-ui").IsVisibleAsync(), "The page shows Blazor's error bar.");
    }
}
