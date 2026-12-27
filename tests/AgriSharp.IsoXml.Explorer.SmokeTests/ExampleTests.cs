using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Explorer.TestData;
using Microsoft.Playwright;

namespace AgriSharp.IsoXml.Explorer.SmokeTests;

/// <summary>Opens the examples in the published app and checks what the page shows.</summary>
public sealed class ExampleTests(PublishedSite site) : IClassFixture<PublishedSite>, IAsyncLifetime
{
    // Playwright reports errors on its own thread.
    private readonly ConcurrentQueue<string> _errors = [];
    private IBrowserContext _context = null!;
    private IPage _page = null!;

    public async ValueTask InitializeAsync()
    {
        _context = await site.Browser.NewContextAsync();
        // No background maps (about:blank has no storage), and no request outside the published site (see MapTests).
        await _context.AddInitScriptAsync("try { localStorage.setItem('isoxml-explorer.basemap', 'off'); } catch { }");
        await _context.RouteAsync(
            url => !url.StartsWith(site.Address, StringComparison.Ordinal),
            route =>
            {
                _errors.Enqueue("A request outside the site: " + route.Request.Url);
                return route.AbortAsync();
            });
        _page = await _context.NewPageAsync();
        _page.PageError += (_, message) => _errors.Enqueue(message);
        _page.Console += (_, message) =>
        {
            if (message.Type == "error")
            {
                _errors.Enqueue(message.Text);
            }
        };
        await _page.GotoAsync(site.Address);
    }

    public async ValueTask DisposeAsync() => await _context.DisposeAsync();

    [Fact]
    public async Task Opens_the_example()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 1 })).ToHaveCountAsync(1);
        await Expect(Report()).ToHaveTextAsync("No problems found. (show the problems)");

        // It opens on the map; the other views are tabs, which the arrow keys go through.
        await Expect(Tab("Map")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(_page.Locator(".map-panel")).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Files", Exact = true })).Not.ToBeVisibleAsync();
        await Tab("Map").FocusAsync();
        await _page.Keyboard.PressAsync("ArrowRight");
        await Expect(Tab("Tasks")).ToBeFocusedAsync();
        await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(_page.Locator(".task-table").GetByRole(AriaRole.Button, new() { Name = "Spring fertilizing", Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=tasks$"));
        await _page.Keyboard.PressAsync("End");
        await Expect(Tab("Files")).ToBeFocusedAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Files", Exact = true })).ToBeVisibleAsync();

        // The tasks as a table, in the order of the file until a column is chosen; again for the other way.
        await Tab("Tasks").ClickAsync();
        var table = _page.Locator(".task-table");
        var names = table.Locator("tbody th");
        await Expect(names).ToHaveTextAsync(["Spring fertilizing", "Mowing", "Spraying", "Top dressing", "Wheat harvest"]);
        var byName = table.GetByRole(AriaRole.Columnheader, new() { Name = "Name" });
        await byName.GetByRole(AriaRole.Button).ClickAsync();
        await Expect(byName).ToHaveAttributeAsync("aria-sort", "ascending");
        await Expect(names).ToHaveTextAsync(["Mowing", "Spraying", "Spring fertilizing", "Top dressing", "Wheat harvest"]);
        await byName.GetByRole(AriaRole.Button).ClickAsync();
        await Expect(byName).ToHaveAttributeAsync("aria-sort", "descending");
        await Expect(names.First).ToHaveTextAsync("Wheat harvest");

        // Beside the view, the set's overview until a task is chosen, then the task's facts.
        var pane = _page.GetByRole(AriaRole.Complementary, new() { Name = "Details" });
        await Expect(pane.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 2 })).ToBeVisibleAsync();
        await Expect(pane.Locator(".details-kind")).ToHaveTextAsync("Set ISOXML 4.3");
        await Expect(pane.Locator(".summary .summary-line")).ToHaveTextAsync(
            ["ISOXML Explorer Example data 1", "2 tasks planned, 3 completed", "33.14 ha", "3 devices, 4 products, 2 workers", "15 files"]);
        await ChooseTaskAsync("Spring fertilizing");
        await Expect(pane.GetByRole(AriaRole.Heading, new() { Name = "Spring fertilizing", Level = 2 })).ToBeVisibleAsync();
        await Expect(pane.GetByRole(AriaRole.List, new() { Name = "Status" }).Locator("[aria-current=step]")).ToContainTextAsync("Completed");
        // The task at a glance: what each row says, its hidden labels included.
        var summary = pane.Locator(".summary .summary-row");
        await Expect(summary).ToHaveTextAsync(
            [
                new Regex(@"^\s*Partfield\s+North\s+field\s+5\.81\s+ha\s*$"),
                new Regex(@"^\s*Farm\s+Hillside\s+Farm\s+12345\s+Greenfield\s*$"),
                new Regex(@"^\s*Customer\s+Sam\s+Miller\s+Call\s+\+00\s+000\s+000\s+001\s+Call\s+the\s+mobile\s+\+00\s+000\s+000\s+002\s+Write\s+to\s+sam\.miller@example\.com\s+12345\s+Greenfield\s*$"),
                new Regex(@"^\s*Worked\s+21\s+min\s+worked\s+16\s+Mar\s+2027,\s+09:00–09:21\s+UTC\+1\s*$"),
                // The DDI's popover follows, in the page though closed.
                new Regex(@"^\s*Products\s+1200\s+L\s+Nitrogen\s+fertilizer\s*·\s*,\s*filling,\s+DDI\s+80\s*DDI\s+80"),
                new Regex(@"^\s*Workers\s+RT\s*Robin\s+Taylor\s+responsible\s*$"),
                new Regex(@"^\s*Devices\s+Tractor\s+connected\s+to\s+Sprayer\s*$"),
                new Regex(@"^\s*Data\s+1\s+grid\s+planned\s+values\s+1\s+TimeLog\s+recorded\s+values\s*$"),
            ]);

        // The DDI of a product's amount opens what is known about it, as in the device values. A click while the pane
        // is still settling after the choice is sometimes lost in a full run; a second one opens it.
        var ddi = summary.GetByRole(AriaRole.Button, new() { Name = "DDI 80", Exact = true });
        var open = summary.Locator(".ddi-popover:popover-open");
        await ddi.ClickAsync();
        try
        {
            await Expect(open).ToBeVisibleAsync(new() { Timeout = 1000 });
        }
        catch (PlaywrightAssertionException)
        {
            await ddi.ClickAsync();
        }

        await Expect(open).ToContainTextAsync("Load a DDI export");
        await _page.Keyboard.PressAsync("Escape");

        // The customer's contact as links that call and write.
        await Expect(summary.GetByRole(AriaRole.Link, new() { Name = "Call +00 000 000 001" })).ToHaveAttributeAsync("href", "tel:+00000000001");
        await Expect(summary.GetByRole(AriaRole.Link, new() { Name = "Write to sam.miller@example.com" })).ToHaveAttributeAsync("href", "mailto:sam.miller@example.com");

        // Its partfield, one jump away, with the focus on its name.
        await pane.Locator(".summary").GetByRole(AriaRole.Button, new() { Name = "North field", Exact = true }).ClickAsync();
        await Expect(pane.GetByRole(AriaRole.Heading, new() { Name = "North field", Level = 2 })).ToBeFocusedAsync();
        await Expect(pane.Locator(".summary")).ToContainTextAsync(new Regex(@"Spring\s+fertilizing\s+completed,\s+16\s+Mar\s+2027"));
        await ChooseTaskAsync("Spring fertilizing");

        // The report leads to the problems, and the page's own script moves the focus there.
        await Report().ClickAsync();
        await Expect(Tab("Problems")).ToHaveAttributeAsync("aria-selected", "true");
        // The view's heading; the details have one of the same name over an element's problems.
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Problems", Exact = true, Level = 2 })).ToBeFocusedAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#view=problems&select=TSK1$"));

        // About the app, in a dialog that gives the focus back when it closes.
        await _page.GetByRole(AriaRole.Button, new() { Name = "About ISOXML Explorer" }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Dialog, new() { Name = "About ISOXML Explorer" })).ToContainTextAsync("They are never uploaded.");
        await _page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "About ISOXML Explorer" })).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Explains_a_view_in_a_popover_that_leaves_the_focus_on_its_button()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Tab("Tasks").ClickAsync();
        var help = _page.GetByRole(AriaRole.Button, new() { Name = "About the tasks" });
        var popover = _page.Locator("#tasks-help");
        await Expect(popover).ToBeHiddenAsync();
        // The explanation is read with the button.
        await Expect(help).ToHaveAccessibleDescriptionAsync(new System.Text.RegularExpressions.Regex("^What each task is for"));

        await help.FocusAsync();
        await _page.Keyboard.PressAsync("Enter");
        await Expect(popover).ToBeVisibleAsync();
        await Expect(popover).ToContainTextAsync("Areas are read as square metres");
        await Expect(help).ToBeFocusedAsync();
        // Under its button.
        var button = (await help.BoundingBoxAsync())!;
        var box = (await popover.BoundingBoxAsync())!;
        Assert.InRange(box.Y - (button.Y + button.Height), 0, 10);

        await _page.Keyboard.PressAsync("Escape");
        await Expect(popover).ToBeHiddenAsync();
        await Expect(help).ToBeFocusedAsync();

        // A click elsewhere closes it too.
        await help.ClickAsync();
        await Expect(popover).ToBeVisibleAsync();
        await _page.GetByRole(AriaRole.Heading, new() { Name = "Tasks", Level = 2 }).ClickAsync();
        await Expect(popover).ToBeHiddenAsync();

        // So does moving the focus on with the keyboard.
        await help.ClickAsync();
        await Expect(popover).ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("Tab");
        await Expect(popover).ToBeHiddenAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Pictures_a_task_partfield_and_device_above_their_facts()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var pane = _page.GetByRole(AriaRole.Complementary, new() { Name = "Details" });

        // The status line marks the step the task is at; the zones' bars take the colours of its grid once it is read.
        await TreeItem("Spring fertilizing").ClickAsync();
        var steps = pane.GetByRole(AriaRole.List, new() { Name = "Status" }).GetByRole(AriaRole.Listitem);
        await Expect(steps).ToHaveCountAsync(3);
        await Expect(steps.Nth(0)).ToContainTextAsync("Planned, done");
        await Expect(steps.Nth(2)).ToHaveAttributeAsync("aria-current", "step");
        await Expect(steps.Nth(2)).ToContainTextAsync("2027-03-16 09:21");
        var zones = pane.GetByRole(AriaRole.Region, new() { Name = "Setpoints" }).GetByRole(AriaRole.Listitem);
        await Expect(zones).ToHaveCountAsync(3);
        await Expect(zones.Nth(1)).ToHaveAttributeAsync("data-grid", "ramp-1");
        await Expect(zones.Nth(1)).ToContainTextAsync("Zone 2 Low rate");

        // The partfield's outline as the picture of its area.
        await TreeItem("North field").ClickAsync();
        await Expect(pane.Locator(".summary .field-outline path")).ToHaveCountAsync(1);
        await Expect(pane.Locator(".summary")).ToContainTextAsync("5.81 ha");

        // The device's elements as nested lists: the boom holds its sections.
        await _page.GetByRole(AriaRole.Treeitem, new() { Name = "Devices" }).ClickAsync();
        await _page.Keyboard.PressAsync("ArrowRight");
        await TreeItem("Sprayer").ClickAsync();
        // The device at a glance first, the client NAME only in the Properties.
        await Expect(pane.Locator(".summary .summary-line")).ToHaveTextAsync(["Serial number EX-123", "2 sections, 1 bin", "3 process data", "Spring fertilizing"]);
        await Expect(pane.Locator(".summary")).Not.ToContainTextAsync("manufacturer code");
        var structure = pane.GetByRole(AriaRole.List, new() { Name = "Structure" });
        await Expect(structure.Locator(".device-boxes-row > li")).ToHaveTextAsync(["Section 1 Section", "Section 2 Section"]);
        await Expect(structure.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(6);

        // A customer at a glance: the numbers in one row, the fax said after its number, the partfields' area.
        await _page.GetByRole(AriaRole.Treeitem, new() { Name = "Customers" }).ClickAsync();
        await _page.Keyboard.PressAsync("ArrowRight");
        await TreeItem("Sam Miller").ClickAsync();
        await Expect(pane.Locator(".summary .summary-line").First).ToHaveTextAsync("1 Orchard Lane, PO Box 12");
        await Expect(pane.Locator(".summary")).ToContainTextAsync("+00 000 000 003 fax");
        await Expect(pane.Locator(".summary .summary-figure")).ToHaveTextAsync("30.58 ha");
        // Two or more things as a bulleted list, each partfield's area at its right; the one farm as a plain line, so
        // only the partfields and the tasks are lists.
        var lists = pane.Locator(".summary .summary-list");
        await Expect(lists).ToHaveCountAsync(2);
        await Expect(lists.First.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(4);
        await Expect(lists.First.Locator(".summary-number").First).ToContainTextAsync("ha");
        await Expect(lists.Last.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(3);

        // A mixture at a glance: its parts as a list, each with its quantity as stated.
        await _page.GetByRole(AriaRole.Treeitem, new() { Name = "Products" }).ClickAsync();
        await _page.Keyboard.PressAsync("ArrowRight");
        await TreeItem("Nitrogen solution").ClickAsync();
        await Expect(pane.Locator(".summary .summary-table").First).ToHaveTextAsync("Mixture of 2 products 1000");
        await Expect(pane.Locator(".summary-list").GetByRole(AriaRole.Listitem)).ToHaveTextAsync(["Nitrogen fertilizer 300", "Water 700"]);

        // A worker at a glance: the licence, and the tasks they are responsible for.
        await _page.GetByRole(AriaRole.Treeitem, new() { Name = "Workers" }).ClickAsync();
        await _page.Keyboard.PressAsync("ArrowRight");
        await TreeItem("Robin Taylor").ClickAsync();
        await Expect(pane.Locator(".summary")).ToContainTextAsync("Licence EX-0001");
        await Expect(pane.Locator(".summary")).ToContainTextAsync("completed, 16 Mar 2027, responsible");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Docks_the_properties_under_the_details_and_keeps_their_height()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var pane = _page.GetByRole(AriaRole.Complementary, new() { Name = "Details" });
        var toggle = pane.GetByRole(AriaRole.Button, new() { Name = "Properties" });
        var separator = pane.GetByRole(AriaRole.Separator, new() { Name = "Height of the properties" });
        var body = pane.Locator("#properties-body");

        // While nothing is chosen, the root's values.
        await Expect(toggle).ToContainTextAsync("Set");
        await Expect(body).ToContainTextAsync("ManagementSoftwareManufacturer");

        // The arrow keys change the height; it stays when another element is chosen.
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "40");
        await separator.FocusAsync();
        await _page.Keyboard.PressAsync("ArrowUp");
        await _page.Keyboard.PressAsync("ArrowUp");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "50");
        await _page.Keyboard.PressAsync("Home");
        await _page.Keyboard.PressAsync("ArrowUp");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "85");
        await _page.Keyboard.PressAsync("End");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "15");

        // A click steps through set heights; a drag follows the pointer.
        await separator.ClickAsync();
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "25");
        var box = (await separator.BoundingBoxAsync())!;
        var paneBox = (await pane.BoundingBoxAsync())!;
        await _page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await _page.Mouse.DownAsync();
        await _page.Mouse.MoveAsync(box.X + (box.Width / 2), paneBox.Y + (paneBox.Height / 2), new() { Steps = 5 });
        await _page.Mouse.UpAsync();
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", new System.Text.RegularExpressions.Regex("^(4[6-9]|5[0-4])$"));
        await _page.Keyboard.PressAsync("End");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "15");
        await TreeItem("Spring fertilizing").ClickAsync();
        await Expect(toggle).ToContainTextAsync("Task TSK1");
        await Expect(separator).ToHaveAttributeAsync("aria-valuenow", "15");

        // Sections that fold, a value the file leaves out in its place, and a kind of child element that lists its
        // children.
        var references = body.GetByRole(AriaRole.Button, new() { Name = "References" });
        await references.ClickAsync();
        await Expect(references).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(body).Not.ToContainTextAsync("Sam Miller");
        await references.ClickAsync();
        await Expect(body.Locator(".prop-unset dt").First).ToHaveTextAsync("PositionLostTreatmentZoneCode");
        var zones = body.GetByRole(AriaRole.Button, new() { Name = "TreatmentZones" });
        await zones.ClickAsync();
        await Expect(body.GetByRole(AriaRole.List, new() { Name = "TreatmentZones" }).GetByRole(AriaRole.Listitem))
            .ToHaveTextAsync(["1 · Standard rate", "2 · Low rate", "3 · High rate"]);
        // Nothing in the Properties, e.g. a text only screen readers read, makes the page itself scroll.
        Assert.True(await _page.EvaluateAsync<bool>("() => document.documentElement.scrollHeight <= innerHeight"));

        // Folded, without a separator, and still folded for the next element.
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(body).ToBeHiddenAsync();
        await Expect(separator).ToHaveCountAsync(0);
        await TreeItem("North field").ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Opens_the_folded_properties_at_a_value_a_problem_marks()
    {
        await TryTheExampleWithProblemsAsync();
        var toggle = _page.GetByRole(AriaRole.Complementary, new() { Name = "Details" }).GetByRole(AriaRole.Button, new() { Name = "Properties" });
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");

        // A problem about a partfield's area: its details, and the value marked in the Properties.
        await Tab("Problems").ClickAsync();
        await _page.Locator(".diagnostics").GetByRole(AriaRole.Button, new() { Name = "South field", Exact = true }).First.ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("South field");
        // Saved in an external file, which the line below the name names.
        await Expect(_page.Locator(".model-details .details-kind")).ToHaveTextAsync(new Regex(@"^\s*Partfield\s+PFD2\s+in the external file\s+PFD00001\s*$"));
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(_page.Locator("#properties-body .problem-mark")).ToBeInViewportAsync();
        // The focus stays in the list, so that the keyboard goes on to the next problem.
        await Expect(_page.Locator("#view-problems .problem-row[aria-current=true] .link-button").First).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_a_device_with_its_elements_and_chooses_it()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Tab("Devices").ClickAsync();
        var devices = _page.Locator(".devices");

        var toggle = devices.GetByRole(AriaRole.Button, new() { Name = "Elements 6 of Sprayer", Exact = true });
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        var elements = devices.GetByRole(AriaRole.List, new() { Name = "Elements of Sprayer" });
        await Expect(elements.Locator(".device-value").Filter(new() { HasText = "Rate" })).ToHaveTextAsync(new Regex(@"^\s*Rate\s*DDI 1\s*l/ha\s*$"), new() { UseInnerText = true });

        // The DDI's chip opens what is known about it.
        await elements.GetByRole(AriaRole.Button, new() { Name = "DDI 1", Exact = true }).ClickAsync();
        await Expect(elements.Locator(".ddi-popover:popover-open")).ToContainTextAsync("Load a DDI export");
        await _page.Keyboard.PressAsync("Escape");

        // An element is chosen by its path below the device.
        await elements.GetByRole(AriaRole.Button, new() { Name = "Boom", Exact = true }).ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex(@"select=DVC1/DET\[1\]"));
        await Expect(elements.Locator(".device-element-title[aria-current='true'] .device-element-name")).ToHaveTextAsync("Boom");
        // The details show the element, with its values, and lead to the elements in it.
        var details = _page.Locator(".model-details");
        await Expect(details.Locator("h2")).ToHaveTextAsync("Boom");
        await Expect(details.Locator(".details-kind")).ToContainTextAsync("Device element");
        await Expect(details.Locator(".device-value")).ToHaveTextAsync(new Regex(@"^\s*Rate\s*DDI 1\s*l/ha\s*$"), new() { UseInnerText = true });
        await Expect(_page.Locator(".properties-of")).ToContainTextAsync("DET2");
        await details.GetByRole(AriaRole.Button, new() { Name = "Section 2", Exact = true }).ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex(@"select=DVC1/DET\[3\]"));
        await Expect(details.Locator("h2")).ToHaveTextAsync("Section 2");
        await Expect(elements.Locator(".device-element-title[aria-current='true'] .device-element-name")).ToHaveTextAsync("Section 2");

        await devices.GetByRole(AriaRole.Button, new() { Name = "Details of Sprayer", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Sprayer");
        await Expect(devices.Locator(".device-card[aria-current='true'] h3")).ToHaveTextAsync("Sprayer");

        // From the device's details back to its card.
        await Tab("Map").ClickAsync();
        await _page.Locator(".model-details").GetByRole(AriaRole.Button, new() { Name = "Show in Devices" }).ClickAsync();
        await Expect(devices.Locator(".device-card[aria-current='true'] h3")).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Names_DDIs_from_a_loaded_export_kept_until_it_is_forgotten()
    {
        var export = new FilePayload { Name = "export.txt", MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes(MadeUpExport.Text) };
        var settings = _page.GetByRole(AriaRole.Dialog, new() { Name = "Settings" });
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Settings" }).ClickAsync();
        await Expect(settings.Locator(".ddi-status")).ToContainTextAsync("No DDI export loaded");
        await settings.Locator("input[type=file]").SetInputFilesAsync(export);
        await Expect(settings.Locator(".ddi-status")).ToContainTextAsync("Names from export.txt: 4 DDIs, version 2099010101, kept in this browser.");
        await settings.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();

        // Kept in the browser: read again on the next visit.
        await _page.ReloadAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        // A TimeLog's value opens what is known about its DDI from its name.
        await Tab("Map").ClickAsync();
        await TreeItem("Spring fertilizing").ClickAsync();
        var logged = _page.Locator(".timelog-charts li").First;
        await logged.GetByRole(AriaRole.Button, new() { Name = "Rate", Exact = true }).ClickAsync();
        await Expect(logged.Locator(".ddi-popover:popover-open")).ToContainTextAsync("Made-up Rate");
        await _page.Keyboard.PressAsync("Escape");
        await Expect(logged.Locator(".timelog-name")).ToHaveTextAsync(new Regex(@"^\s*Rate\s*Made-up Rate\s*$"), new() { UseInnerText = true });
        await Expect(logged.Locator(".timelog-detail")).ToHaveTextAsync(new Regex(@"Sprayer\s*›[\s,]*Boom\s*$"));
        await Tab("Devices").ClickAsync();
        var devices = _page.Locator(".devices");
        await devices.GetByRole(AriaRole.Button, new() { Name = "Elements 6 of Sprayer", Exact = true }).ClickAsync();
        var elements = devices.GetByRole(AriaRole.List, new() { Name = "Elements of Sprayer" });
        var rate = elements.Locator(".device-value").Filter(new() { HasText = "Rate" });
        // The name replaces the number; the dictionary's name follows the device's.
        await Expect(rate).ToHaveTextAsync(new Regex(@"^\s*Rate\s*Made-up Rate\s*l/ha\s*$"), new() { UseInnerText = true });

        // In the workspace, the export is in the settings; the status bar says where the names come from.
        await Expect(_page.Locator(".statusbar")).ToContainTextAsync("DDI names from export.txt");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Settings" }).ClickAsync();
        await settings.GetByRole(AriaRole.Button, new() { Name = "Forget the DDI export" }).ClickAsync();
        await Expect(settings.Locator(".ddi-status")).ToContainTextAsync("No DDI export loaded");
        await settings.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await Expect(rate).ToHaveTextAsync(new Regex(@"^\s*Rate\s*DDI 1\s*l/ha\s*$"), new() { UseInnerText = true });
        await Expect(_page.Locator(".statusbar")).ToContainTextAsync("DDIs by number");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Names_the_chosen_element_and_the_scope_in_the_address_and_keeps_them_through_a_conversion()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var details = _page.Locator(".model-details h2");
        var scope = _page.Locator(".nav-scope");

        // Chosen in the tree, the element is also the scope.
        await TreeItem("South field").ClickAsync();
        await Expect(details).ToHaveTextAsync("South field");
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#select=PFD2&scope=PFD2$"));
        await Expect(TreeItem("South field")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(scope).ToHaveTextAsync("South field");

        // Another view takes the place of the step in the history; another element adds one. Chosen in a list, it leaves
        // the scope as it is.
        await Tab("Tasks").ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=tasks&select=PFD2&scope=PFD2$"));
        await ChooseTaskAsync("Top dressing");
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=tasks&select=TSK4&scope=PFD2$"));
        await Expect(scope).ToHaveTextAsync("South field");
        await Expect(TreeItem("South field")).ToHaveAttributeAsync("aria-label", "South field, views narrowed to it");

        // Going back chooses the partfield again, in the same view.
        await _page.GoBackAsync();
        await Expect(details).ToHaveTextAsync("South field");
        await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");

        // A conversion keeps the element and the scope; so does reading the original again.
        await ConvertButton(3).ClickAsync();
        await ConvertDialog(3).GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true }).ClickAsync();
        await ConvertDialog(3).Locator(".convert-buttons").GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Converted to version 3" })).ToBeVisibleAsync();
        await Expect(details).ToHaveTextAsync("South field");
        await Expect(scope).ToHaveTextAsync("South field");
        await _page.Locator(".set-changes").GetByRole(AriaRole.Button, new() { Name = "Back to the original" }).ClickAsync();
        await Expect(ConvertButton(3)).ToBeVisibleAsync();
        await Expect(details).ToHaveTextAsync("South field");
        await Expect(scope).ToHaveTextAsync("South field");

        // Another element in the tree is one step: going back restores both the element and the scope.
        await TreeItem("Meadow").ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("&select=PFD3&scope=PFD3$"));
        await _page.GoBackAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("&select=PFD2&scope=PFD2$"));
        await Expect(scope).ToHaveTextAsync("South field");

        // The set's row chooses nothing and narrows to nothing.
        await _page.Locator(".nav-set").ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=tasks$"));
        await Expect(scope).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Narrows_the_tasks_to_the_scope_until_all_are_asked_for()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Tab("Tasks").ClickAsync();
        var rows = _page.Locator(".task-table tbody tr");
        var bar = _page.Locator("#view-tasks .scope-bar");
        await Expect(rows).ToHaveCountAsync(5);
        await Expect(bar).ToHaveCountAsync(0);

        // A partfield: the task on it, with the farm it names and when it was worked.
        await TreeItem("Meadow").ClickAsync();
        await Expect(bar.Locator(".scope-bar-text")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^\s*Showing 1 of 5 tasks related to\s+partfield\s+Meadow\s*$"));
        await Expect(rows).ToHaveCountAsync(1);
        await Expect(rows.First).ToContainTextAsync("Mowing");
        await Expect(rows.First.Locator("td").Nth(2)).ToHaveTextAsync("River Farm");
        await Expect(rows.First.Locator("td").Nth(3)).ToHaveTextAsync("Worked 2027-06-02 10:00 UTC+02:00");
        var said = _page.GetByRole(AriaRole.Status).Filter(new() { HasText = "The views" });
        await Expect(said).ToHaveTextAsync("The views are narrowed to what relates to partfield Meadow.");
        await Expect(bar.GetByRole(AriaRole.Button, new() { Name = "About narrowing" })).ToBeVisibleAsync();

        // A partfield without tasks says so.
        await TreeItem("West field").ClickAsync();
        await Expect(said).ToHaveTextAsync("The views are narrowed to what relates to partfield West field.");
        await Expect(rows).ToHaveCountAsync(0);
        await Expect(_page.GetByText("No task relates to West field.")).ToBeVisibleAsync();

        // Show all leaves the element chosen and moves the focus to the view's heading.
        await bar.GetByRole(AriaRole.Button, new() { Name = "Show all tasks" }).ClickAsync();
        await Expect(rows).ToHaveCountAsync(5);
        await Expect(bar).ToHaveCountAsync(0);
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("West field");
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=tasks&select=PFD4$"));
        await Expect(_page.Locator("#tasks-heading")).ToBeFocusedAsync();
        await Expect(said).ToHaveTextAsync("The views show everything again.");

        // Going back narrows again.
        await _page.GoBackAsync();
        await Expect(rows).ToHaveCountAsync(0);
        await Expect(bar).ToBeVisibleAsync();
        await Expect(said).ToHaveTextAsync("The views are narrowed to what relates to partfield West field.");

        // The files are all listed, those of the scope highlighted: a partfield in an external file, with tasks' TimeLogs.
        await TreeItem("Meadow").ClickAsync();
        await Tab("Files").ClickAsync();
        var filesBar = _page.Locator("#view-files .scope-bar");
        await Expect(filesBar.Locator(".scope-bar-text")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^\s*Highlighting 4 of 15 files related to\s+partfield\s+Meadow\s*$"));
        await Expect(_page.Locator("#view-files tbody tr")).ToHaveCountAsync(15);
        await Expect(_page.Locator("#view-files tbody td:nth-child(2)")).ToHaveTextAsync(
            ["Main file", "Partfields", "Grid", "Grid", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records", "TimeLog header", "TimeLog records", "Link list"]);
        await Expect(_page.Locator("#view-files tr.scope-in code")).ToHaveTextAsync(["TASKDATA.XML", "PFD00001.XML", "TLG00002.XML", "TLG00002.BIN"]);
        await filesBar.GetByRole(AriaRole.Button, new() { Name = "Clear the highlight" }).ClickAsync();
        await Expect(_page.Locator("#view-files tr.scope-in")).ToHaveCountAsync(0);
        await Expect(_page.Locator("#files-heading")).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Chooses_the_element_an_address_names_once_the_set_is_open()
    {
        await _page.GotoAsync(site.Address + "#view=devices&select=PFD3");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Meadow");
        await Expect(Tab("Devices")).ToHaveAttributeAsync("aria-selected", "true");

        // Choosing another element and then the first again names each in the address.
        await TreeItem("South field").ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=devices&select=PFD2&scope=PFD2$"));
        await TreeItem("Meadow").ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=devices&select=PFD3&scope=PFD3$"));

        // A scope the address names is marked in the tree.
        await _page.GotoAsync("about:blank");
        await _page.GotoAsync(site.Address + "#view=tasks&select=TSK2&scope=FRM2");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Mowing");
        await Expect(_page.Locator(".nav-scope")).ToHaveTextAsync("River Farm");
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=tasks&select=TSK2&scope=FRM2$"));

        // A scope the set does not have is dropped; the element stays chosen.
        await _page.GotoAsync("about:blank");
        await _page.GotoAsync(site.Address + "#select=TSK2&scope=PFD99");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Mowing");
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#select=TSK2$"));
        await Expect(_page.Locator(".nav-scope")).ToHaveCountAsync(0);

        // An element the set does not have is not chosen, nor narrowed to, and the address no longer names it. (A new
        // page: changing only the fragment would keep the open set.)
        await _page.GotoAsync("about:blank");
        await _page.GotoAsync(site.Address + "#select=PFD99&scope=PFD99");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("example.zip");
        await Assertions.Expect(_page).ToHaveURLAsync(site.Address);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_an_element_of_the_smaller_lists_from_a_reference_and_from_an_address()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await TreeItem("North field").ClickAsync();

        // The partfield's crop type leads to its own details, though the navigator has no row for it.
        await _page.Locator(".model-details .summary").GetByRole(AriaRole.Button, new() { Name = "Winter wheat" }).ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Winter wheat");
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#select=CTP1&scope=PFD1$"));
        await Expect(_page.GetByRole(AriaRole.Tree, new() { Name = "Elements" }).Locator("[aria-selected=true]")).ToHaveCountAsync(0);

        // The partfield growing it, in its summary with the variety, leads back.
        await Expect(_page.Locator(".model-details .summary")).ToContainTextAsync("variety Example variety");
        await _page.Locator(".model-details .summary").GetByRole(AriaRole.Button, new() { Name = "North field" }).ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("North field");

        // An address may name one; the views are not narrowed to it.
        await _page.GotoAsync("about:blank");
        await _page.GotoAsync(site.Address + "#select=VPN1&scope=CTP1");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        // A value presentation is headed by its unit and sums up what a stored step is worth.
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("L/ha");
        await Expect(_page.Locator(".model-details .summary")).ToContainTextAsync("Steps of 0.0001 L/ha");
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#select=VPN1$"));
        await Expect(_page.Locator(".nav-scope")).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Narrows_the_devices_and_problems_to_the_scope()
    {
        await TryTheExampleWithProblemsAsync();

        // The fertilizing task: its three problems, its rate's among them; its two devices.
        await TreeItem("Spring fertilizing").ClickAsync();
        await Tab("Problems").ClickAsync();
        var problemsBar = _page.Locator("#view-problems .scope-bar");
        await Expect(problemsBar.Locator(".scope-bar-text")).ToHaveTextAsync(new Regex(@"^\s*Showing 4 of 12 problems: 3 on\s+task\s+Spring fertilizing, 1 on related elements\s*$"));
        // Its own apart from its partfield's.
        var sections = _page.Locator("#view-problems .problem-section");
        await Expect(sections.Locator("h3")).ToHaveTextAsync(["On Spring fertilizing", "On related elements"]);
        await Expect(sections.First.Locator(".problem-row")).ToHaveCountAsync(3);
        await Expect(sections.Last.Locator(".problem-row")).ToHaveTextAsync(new Regex("North field"));
        var errors = _page.Locator("#view-problems .chip").Filter(new() { HasText = "Errors" });
        await errors.ClickAsync();
        await Expect(sections.Last).ToContainTextAsync("No errors.");
        await _page.Locator("#view-problems .chip").First.ClickAsync();
        await Expect(_page.Locator("#view-problems .problem-row")).ToHaveCountAsync(4);
        await Expect(_page.Locator("#view-problems .chip").First).ToHaveTextAsync(new Regex(@"^\s*All\s+4\s*$"));
        await Tab("Devices").ClickAsync();
        await Expect(_page.Locator("#view-devices .device-card h3")).ToHaveTextAsync(["Sprayer", "Tractor"]);
        // Each card lists the tasks whose TimeLogs log the device, once they are read.
        await Expect(_page.Locator("#view-devices .device-card").Filter(new() { HasText = "Tractor" }).Locator(".field-task").Filter(new() { Has = _page.Locator(".device-logged") }))
            .ToHaveTextAsync(new Regex(@"^\s*Mowing\s*logged\s*$"));

        // A partfield whose task uses no device.
        await TreeItem("South field").ClickAsync();
        await Expect(_page.Locator("#view-devices .device-card")).ToHaveCountAsync(0);
        await Expect(_page.GetByText("No device relates to South field.")).ToBeVisibleAsync();

        // Show all keeps the partfield chosen and moves the focus to the view's heading.
        await _page.Locator("#view-devices .scope-bar").GetByRole(AriaRole.Button, new() { Name = "Show all devices" }).ClickAsync();
        await Expect(_page.Locator("#view-devices .device-card")).ToHaveCountAsync(3);
        await Expect(_page.Locator("#devices-heading")).ToBeFocusedAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("South field");
        await Tab("Problems").ClickAsync();
        await Expect(_page.Locator("#view-problems .problem-row")).ToHaveCountAsync(12);

        // A device without problems of its own says so above those of its tasks.
        await _page.GetByRole(AriaRole.Treeitem, new() { Name = "Devices" }).ClickAsync();
        await _page.Keyboard.PressAsync("ArrowRight");
        await TreeItem("Sprayer").ClickAsync();
        await Expect(sections.First).ToHaveTextAsync(new Regex(@"^\s*On Sprayer\s*No problems\.\s*$"));
        await Expect(sections.Last.Locator(".problem-row")).ToHaveCountAsync(4);

        // A partfield without problems says so; Show all moves the focus to the heading.
        await TreeItem("West field").ClickAsync();
        await Expect(_page.Locator("#view-problems .problem-row")).ToHaveCountAsync(0);
        await Expect(_page.GetByText("No problem relates to West field.")).ToBeVisibleAsync();
        await problemsBar.GetByRole(AriaRole.Button, new() { Name = "Show all problems" }).ClickAsync();
        await Expect(_page.Locator("#view-problems .problem-row")).ToHaveCountAsync(12);
        await Expect(_page.Locator("#diagnostics-heading")).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Opens_the_example_with_problems_validated()
    {
        await TryTheExampleWithProblemsAsync();

        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example-problems.zip", Level = 1 })).ToHaveCountAsync(1);
        await Expect(Report()).ToHaveTextAsync("7 errors, 3 warnings and 2 notes. (show the problems)");

        // The tab, the navigator and the tasks count errors and warnings each on their own, and no notes.
        await Expect(Tab("Problems").Locator(".badge")).ToHaveTextAsync(["7", "3"]);
        await Expect(_page.GetByRole(AriaRole.Tab, new() { Name = "Problems 7 errors and 3 warnings" })).ToHaveCountAsync(1);
        await Expect(_page.Locator("#tab-problems .problem-counts")).ToHaveAttributeAsync("title", "7 errors and 3 warnings");
        var tasks = _page.GetByRole(AriaRole.Treeitem, new() { Name = "Tasks, 5 elements, 2 errors and 2 warnings", Exact = true });
        await Expect(tasks.Locator(".nav-group .badge")).ToHaveTextAsync(["2", "2"]);
        await Tab("Tasks").ClickAsync();
        var row = _page.Locator(".task-table tbody tr").Filter(new() { HasText = "Spring fertilizing" });
        await Expect(row.Locator(".badge")).ToHaveTextAsync(["1", "1"]);

        // While nothing is chosen, the set's counts lead to the Problems view.
        await Expect(_page.Locator(".details-report .report-count")).ToHaveTextAsync(["7 errors", "3 warnings", "2 notes"]);
        await _page.Locator(".details-report").GetByRole(AriaRole.Button, new() { Name = "3 warnings" }).ClickAsync();
        await Expect(_page.Locator("#view-problems")).ToBeVisibleAsync();

        // A line under an element's heading counts its problems; the Properties show each once, at its value. A count
        // leads there, also when what holds the value is folded.
        var details = _page.Locator(".model-details");
        await TreeItem("South field, 1 error.").ClickAsync();
        await Expect(details.Locator(".details-report")).ToHaveTextAsync(new Regex(@"^\s*1 error\s*$"));
        await details.GetByRole(AriaRole.Button, new() { Name = "Values", Exact = true }).ClickAsync();
        await Expect(details.Locator(".problem-mark")).ToHaveCountAsync(0);
        var properties = details.GetByRole(AriaRole.Button, new() { Name = "Properties" });
        await properties.ClickAsync();
        await details.GetByRole(AriaRole.Button, new() { Name = "1 error", Exact = true }).ClickAsync();
        await Expect(properties).ToHaveAttributeAsync("aria-expanded", "true");
        var mark = details.Locator(".problem-mark");
        await Expect(mark).ToHaveCountAsync(1);
        await Expect(mark).ToBeFocusedAsync();
        await Expect(mark).ToBeInViewportAsync();
        await Expect(mark).ToContainTextAsync("'10.02 ha'");
        await Expect(details.Locator(".prop-row").Filter(new() { Has = _page.Locator(".problem-mark") }).Locator("dt")).ToHaveTextAsync("Area");

        // A problem inside the element is at its kind of child element, and says where.
        await TreeItem("Spring fertilizing").First.ClickAsync();
        await Expect(details.Locator(".prop-row").Filter(new() { HasText = "TreatmentZones" }).Locator(".problem-mark").First).ToContainTextAsync("PDV 1 in TZN 1: ");

        // An element without problems has no line about them.
        await TreeItem("West field").ClickAsync();
        await Expect(details.Locator("h2")).ToHaveTextAsync("West field");
        await Expect(details.Locator(".details-report")).ToHaveCountAsync(0);

        await NoErrorsAsync();
    }

    [Fact]
    public async Task Says_that_a_version_before_3_is_not_supported()
    {
        // With many partfields the navigator scrolls to the set's row; the notice stays in view.
        var xml = "<ISO11783_TaskData VersionMajor=\"1\" VersionMinor=\"0\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + string.Concat(Enumerable.Range(1, 60).Select(i => $"<PFD A=\"PFD{i}\" C=\"Field {i}\" D=\"0\"/>")) + "</ISO11783_TaskData>";
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "TASKDATA.XML", MimeType = "text/xml", Buffer = Encoding.UTF8.GetBytes(xml) });

        var notice = _page.GetByText("This is ISOXML version 1.0. Only versions 3 and 4 are supported");
        await Expect(notice).ToBeInViewportAsync();
        await Expect(_page.GetByText("Opened TASKDATA.XML. It is ISOXML version 1.0, which is not supported.")).ToHaveCountAsync(1);

        // In a narrow window the navigator is a closed drawer; the notice shows without opening it.
        await _page.SetViewportSizeAsync(390, 800);
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Navigator", Exact = true })).ToBeVisibleAsync();
        await Expect(notice).ToBeInViewportAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Counts_no_notes_outside_the_problems_and_the_details()
    {
        // A task whose only finding is an attribute the standard does not define.
        const string Xml = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<TSK A=\"TSK1\" B=\"Sowing\" G=\"1\" PNote=\"x\"/></ISO11783_TaskData>";
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "TASKDATA.XML", MimeType = "text/xml", Buffer = Encoding.UTF8.GetBytes(Xml) });

        await Expect(_page.Locator(".details-report .report-count")).ToHaveTextAsync(["1 note"]);
        await Tab("Tasks").ClickAsync();
        await Expect(_page.Locator(".task-table tbody td.number")).ToHaveTextAsync("0");
        await Expect(_page.Locator(".problem-counts")).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Jumps_between_the_problems_of_one_element()
    {
        await TryTheExampleWithProblemsAsync();
        await Tab("Problems").ClickAsync();
        ILocator Row(string kind) => _page.Locator("#view-problems .problem-kind").Filter(new() { HasText = kind })
            .Locator(".problem-row").Filter(new() { HasText = "Spring fertilizing" }).Locator(".problem-subject .link-button");
        var shown = _page.Locator(".problem-mark[data-shown]");

        await Row("ISOX2006").ClickAsync();
        await Expect(shown).ToContainTextAsync("only by its number");
        await Expect(shown).ToBeInViewportAsync();

        // One inside the task: its message says where, so the details do not say it again.
        await Row("ISOX1005").ClickAsync();
        await Expect(shown).ToContainTextAsync("PDV 1 in TZN 1: ");
        await Expect(_page.Locator(".model-details .message-info")).ToHaveCountAsync(0);

        // Another problem of the task that is shown already.
        await Row("ISOX1003").ClickAsync();
        await Expect(shown).ToContainTextAsync("'PExample'");
        await Expect(shown).ToBeInViewportAsync();

        // The same one again, once the Properties are folded.
        var properties = _page.Locator(".model-details").GetByRole(AriaRole.Button, new() { Name = "Properties" });
        await properties.ClickAsync();
        await Expect(properties).ToHaveAttributeAsync("aria-expanded", "false");
        await Row("ISOX1003").ClickAsync();
        await Expect(properties).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(shown).ToBeInViewportAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Leads_from_a_devices_problems_to_the_element_that_has_them()
    {
        // A boom that refers to seven objects the device does not have.
        var boom = string.Concat(Enumerable.Range(101, 7).Select(id => $"<DOR A=\"{id}\"/>"));
        var xml = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">"
            + "<DVC A=\"DVC1\" B=\"Sprayer\" D=\"A000000000000000\" F=\"30303030303030\" G=\"FF000000406564\">"
            + "<DET A=\"DET1\" B=\"1\" C=\"1\" D=\"Sprayer\" E=\"0\" F=\"0\"/>"
            + $"<DET A=\"DET2\" B=\"2\" C=\"2\" D=\"Boom\" E=\"1\" F=\"1\">{boom}</DET></DVC></ISO11783_TaskData>";
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "TASKDATA.XML", MimeType = "text/xml", Buffer = Encoding.UTF8.GetBytes(xml) });
        await Tab("Problems").ClickAsync();
        var details = _page.Locator(".model-details");
        var marks = details.Locator(".problem-mark");

        // The device shows the first five; choosing the last in the list shows it too, in the boom's own details.
        await _page.Locator("#view-problems .problem-row .link-button").First.ClickAsync();
        await Expect(details.Locator("h2")).ToHaveTextAsync("Sprayer");
        await Expect(marks).ToHaveCountAsync(5);
        await _page.Locator("#view-problems .more .button").First.ClickAsync();
        await Expect(_page.Locator("#view-problems .problem-within")).ToHaveCountAsync(7);
        await _page.Locator("#view-problems .problem-within").Last.ClickAsync();
        await Expect(details.Locator("h2")).ToHaveTextAsync("Boom");
        await Expect(details.Locator(".details-report")).ToContainTextAsync("7 errors");
        await Expect(marks).ToHaveCountAsync(6);

        // From the device, a problem's place leads to the boom, with the focus on the problem.
        await _page.Locator("#view-problems .problem-subject .link-button").First.ClickAsync();
        await Expect(details.Locator("h2")).ToHaveTextAsync("Sprayer");
        await marks.GetByRole(AriaRole.Button, new() { Name = "DOR 2 in DET 2" }).ClickAsync();
        await Expect(details.Locator("h2")).ToHaveTextAsync("Boom");
        await Expect(marks.Nth(1)).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Lists_the_problems_by_kind_and_chooses_what_has_them()
    {
        await TryTheExampleWithProblemsAsync();
        await Tab("Problems").ClickAsync();
        var view = _page.Locator("#view-problems");

        await Expect(view.Locator(".problem-kind")).ToHaveCountAsync(10);
        var tooLong = _page.GetByRole(AriaRole.Button, new() { Name = "Error: Text too long 2 problems" });
        var kind = view.Locator(".problem-kind").Filter(new() { Has = tooLong });
        await Expect(kind.Locator(".problem-row")).ToHaveCountAsync(2);

        // A kind folds.
        await tooLong.ClickAsync();
        await Expect(tooLong).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(kind.Locator(".problem-row")).ToHaveCountAsync(0);
        await tooLong.ClickAsync();
        await Expect(kind.Locator(".problem-row")).ToHaveCountAsync(2);

        // A click anywhere in a row chooses the element, which is then marked in every kind; a problem inside it leads
        // there.
        await view.GetByText("Value (PDV.B) is required but missing").ClickAsync();
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("Spring fertilizing");
        await _page.WaitForURLAsync(new Regex("select=TSK1/TZN"));
        await Expect(view.Locator(".problem-row[aria-current=true]")).ToHaveCountAsync(3);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Opens_and_closes_the_menus_of_the_set()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var open = _page.GetByRole(AriaRole.Button, new() { Name = "Open another…", Exact = true });
        var download = _page.GetByRole(AriaRole.Button, new() { Name = "Download", Exact = true });
        var asZip = _page.GetByRole(AriaRole.Button, new() { Name = "As a zip file" });

        // Escape hides the choices and returns to the button.
        await open.ClickAsync();
        await Expect(open).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(_page.GetByText("An export folder")).ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(open).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(_page.GetByText("An export folder")).ToBeHiddenAsync();
        await Expect(open).ToBeFocusedAsync();

        // One menu at a time, and a click elsewhere hides it.
        await open.ClickAsync();
        await download.ClickAsync();
        await Expect(open).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(asZip).ToBeVisibleAsync();
        await TreeItem("example.zip, version 4.3").ClickAsync();
        await Expect(download).ToHaveAttributeAsync("aria-expanded", "false");

        // A choice hides the menu and returns to the button.
        await download.ClickAsync();
        await _page.RunAndWaitForDownloadAsync(() => asZip.ClickAsync());
        await Expect(asZip).ToBeHiddenAsync();
        await Expect(download).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Converts_the_example_to_version_3_and_back()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var dialog = ConvertDialog(3);

        // First what it would change, in a dialog; cancelling leaves the set as it is and the focus on the icon.
        await ConvertButton(3).ClickAsync();
        await Expect(dialog).ToBeVisibleAsync();
        await Expect(dialog.Locator(".diagnostic-list li")).ToHaveCountAsync(8);
        await Expect(_page.Locator(".set-changes")).ToHaveCountAsync(0);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(ConvertButton(3)).ToBeFocusedAsync();

        // Escape closes it too, and the preview goes with it.
        await ConvertButton(3).ClickAsync();
        await Expect(dialog.Locator(".diagnostic-list li")).ToHaveCountAsync(8);
        await _page.Keyboard.PressAsync("Escape");
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(dialog.Locator(".diagnostic-list")).ToHaveCountAsync(0);
        await Expect(ConvertButton(3)).ToBeFocusedAsync();

        await ConvertButton(3).ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true }).ClickAsync();

        // Converted, the dialog shows what changed, in the same view, until it is closed; the focus then goes to the
        // line under the search, which leads to the changes again.
        await Expect(dialog.Locator("#convert-message")).ToContainTextAsync("Converted from version 4.3 to 3.3: 8 warnings.");
        await Expect(dialog.Locator(".diagnostic-list li")).ToHaveCountAsync(8);
        await Expect(Tab("Map")).ToHaveAttributeAsync("aria-selected", "true");
        await dialog.Locator(".convert-buttons").GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        var changeLine = _page.Locator("#set-changes-button");
        await Expect(changeLine).ToBeFocusedAsync();
        await Expect(changeLine).ToHaveTextAsync("Converted from version 4.3 to 3.3: 8 warnings. (show the changes)");
        await Expect(Report()).ToHaveTextAsync("No problems found. (show the problems)");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Converted to version 3" })).ToHaveAttributeAsync("aria-disabled", "true");

        // The changes are a dialog too, with the way back to the original.
        await changeLine.ClickAsync();
        var changes = ChangesDialog();
        await Expect(changes).ToBeVisibleAsync();
        await Expect(changes.Locator(".conversion .diagnostic-list li")).ToHaveCountAsync(8);
        await changes.GetByRole(AriaRole.Button, new() { Name = "Back to the original" }).ClickAsync();

        await Expect(changes).ToBeHiddenAsync();
        await Expect(TreeItem("example.zip, version 4.3")).ToBeFocusedAsync();
        await Expect(Report()).ToHaveTextAsync("No problems found. (show the problems)");
        await Expect(ConvertButton(3)).ToBeVisibleAsync();
        await Expect(changes.Locator(".conversion")).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_why_converting_the_example_with_problems_is_refused()
    {
        await TryTheExampleWithProblemsAsync();
        var dialog = ConvertDialog(3);

        await ConvertButton(3).ClickAsync();

        await Expect(dialog.GetByText("The set cannot be converted to version 3.3.")).ToBeVisibleAsync();
        await Expect(dialog.GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true })).ToHaveCountAsync(0);
        await Expect(dialog.Locator(".diagnostic-list li.severity-error")).ToHaveCountAsync(1);
        await dialog.Locator(".convert-buttons").GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(_page.Locator(".set-changes")).ToHaveCountAsync(0);
        await Expect(Report()).ToHaveTextAsync("7 errors, 3 warnings and 2 notes. (show the problems)");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Downloads_the_converted_example_and_its_xml()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await ConvertButton(3).ClickAsync();
        await ConvertDialog(3).GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true }).ClickAsync();
        await ConvertDialog(3).Locator(".convert-buttons").GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Converted to version 3" })).ToBeVisibleAsync();
        await Tab("Files").ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Row, new() { Name = "LINKLIST.XML" })).ToContainTextAsync("No: removed by the conversion");

        var zip = await _page.RunAndWaitForDownloadAsync(async () =>
        {
            await _page.GetByRole(AriaRole.Button, new() { Name = "Download", Exact = true }).ClickAsync();
            await _page.GetByRole(AriaRole.Button, new() { Name = "As a zip file" }).ClickAsync();
        });

        Assert.Equal("example-v3.zip", zip.SuggestedFilename);
        await using (var content = await zip.CreateReadStreamAsync())
        {
            using var archive = new System.IO.Compression.ZipArchive(await CopyAsync(content));
            using var reader = new StreamReader(await archive.GetEntry("TASKDATA.XML")!.OpenAsync(TestContext.Current.CancellationToken));
            Assert.Contains("VersionMajor=\"3\"", await reader.ReadToEndAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        await Expect(_page.Locator(".save-status")).ToHaveTextAsync("Downloading example-v3.zip.");

        // Back to version 4, whose link list a download of only the XML leaves out.
        await _page.Locator(".set-changes").GetByRole(AriaRole.Button, new() { Name = "Back to the original" }).ClickAsync();
        var xml = await _page.RunAndWaitForDownloadAsync(async () =>
        {
            await _page.GetByRole(AriaRole.Button, new() { Name = "Download", Exact = true }).ClickAsync();
            await _page.GetByRole(AriaRole.Button, new() { Name = "Only TASKDATA.XML" }).ClickAsync();
        });

        Assert.Equal("TASKDATA.XML", xml.SuggestedFilename);
        await Expect(_page.Locator(".save-status")).ToContainTextAsync("Downloading TASKDATA.XML. Saving reported 1 error.");
        await NoErrorsAsync();
    }

    private static async Task<MemoryStream> CopyAsync(Stream content)
    {
        var copy = new MemoryStream();
        await content.CopyToAsync(copy, TestContext.Current.CancellationToken);
        copy.Position = 0;
        return copy;
    }

    // The homepage's second example, from the menu beside "Try an example".
    private async Task TryTheExampleWithProblemsAsync()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "More examples" }).ClickAsync();
        await _page.GetByRole(AriaRole.Menuitem, new() { Name = "Example with problems" }).ClickAsync();
    }

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    [Fact]
    public async Task Renames_a_task_lists_the_change_and_undoes_it()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Tab("Tasks").ClickAsync();
        await ChooseTaskAsync("Spring fertilizing");
        var details = _page.Locator(".model-details");

        await details.GetByRole(AriaRole.Button, new() { Name = "Rename", Exact = true }).ClickAsync();
        var name = details.GetByRole(AriaRole.Textbox, new() { Name = "Name (optional)" });
        await Expect(name).ToBeFocusedAsync();
        await Expect(details.Locator(".rename .hint")).ToHaveTextAsync("Changes the set in this tab only; a download contains the new name.");
        await name.FillAsync("Spring spraying");
        await details.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

        await Expect(_page.Locator(".task-table").GetByRole(AriaRole.Button, new() { Name = "Spring spraying", Exact = true })).ToBeVisibleAsync();
        await Expect(_page.Locator("#set-changes-button")).ToHaveTextAsync("1 change in this tab, not downloaded (show the changes)");
        var changes = ChangesDialog();
        await Expect(changes.Locator(".change p")).ToHaveTextAsync("Task Spring spraying: name “Spring fertilizing” → to “Spring spraying”");
        await Expect(details.GetByRole(AriaRole.Button, new() { Name = "Rename", Exact = true })).ToBeFocusedAsync();

        // While no download holds the change, opening another file asks first; declining keeps the set.
        var asked = new TaskCompletionSource<string>();
        void Decline(object? sender, IDialog dialog)
        {
            asked.TrySetResult(dialog.Message);
            _ = dialog.DismissAsync();
        }

        _page.Dialog += Decline;
        await _page.Locator("input[type=file]").First.SetInputFilesAsync(
            new FilePayload { Name = "other.xml", MimeType = "text/xml", Buffer = Encoding.UTF8.GetBytes("<other/>") });
        Assert.Equal("Open other.xml and drop the 1 change made in this tab? No download holds it yet.", await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        _page.Dialog -= Decline;
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 1 })).ToHaveCountAsync(1);
        await Expect(_page.Locator("#set-changes-button")).ToHaveTextAsync("1 change in this tab, not downloaded (show the changes)");

        // A download with changes is named apart from the file opened.
        var download = await _page.RunAndWaitForDownloadAsync(async () =>
        {
            await _page.GetByRole(AriaRole.Button, new() { Name = "Download", Exact = true }).ClickAsync();
            await _page.GetByRole(AriaRole.Button, new() { Name = "As a zip file" }).ClickAsync();
        });
        Assert.Equal("example-edited.zip", download.SuggestedFilename);

        // A name longer than the schema allows is taken, and validation says so next to it.
        await details.GetByRole(AriaRole.Button, new() { Name = "Rename", Exact = true }).ClickAsync();
        await name.FillAsync(new string('x', 40));
        await details.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Expect(details.Locator(".problem-mark")).ToContainTextAsync("has 40 characters");

        // The Download menu leads to the changes too.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Download", Exact = true }).ClickAsync();
        await _page.Locator("#download-choices").GetByRole(AriaRole.Button, new() { Name = "Show the changes" }).ClickAsync();
        await Expect(changes).ToBeVisibleAsync();
        await changes.GetByRole(AriaRole.Button, new() { Name = "Undo the change of the name of " + new string('x', 40), Exact = true }).ClickAsync();

        // The dialog leaves with the last change: the focus goes to the chosen task in the navigator.
        await Expect(TreeItem("Spring fertilizing")).ToBeFocusedAsync();
        await Expect(changes).ToBeHiddenAsync();
        await Expect(changes.Locator(".change")).ToHaveCountAsync(0);
        await Tab("Tasks").ClickAsync();
        await Expect(_page.Locator(".task-table").GetByRole(AriaRole.Button, new() { Name = "Spring fertilizing", Exact = true })).ToBeVisibleAsync();
        await Expect(details.Locator(".problem-mark")).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Closes_the_set_with_the_logo_and_shows_the_homepage()
    {
        var title = _page.GetByRole(AriaRole.Heading, new() { Name = "Look inside ISOXML task data, in your browser", Level = 1 });
        var logo = _page.GetByRole(AriaRole.Link, new() { Name = "ISOXML Explorer, start page" });
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Tab("Tasks").ClickAsync();
        await ChooseTaskAsync("Spring fertilizing");
        await Assertions.Expect(_page).ToHaveURLAsync(new Regex("#view=tasks&select=TSK"));

        // Chosen in the workspace; the homepage's menu follows.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Settings" }).ClickAsync();
        var settings = _page.GetByRole(AriaRole.Dialog, new() { Name = "Settings" });
        await settings.GetByText("Dark", new() { Exact = true }).ClickAsync();
        await _page.Keyboard.PressAsync("Escape");

        // With a change that no download holds, it asks first; declining keeps the set.
        var details = _page.Locator(".model-details");
        await details.GetByRole(AriaRole.Button, new() { Name = "Rename", Exact = true }).ClickAsync();
        await details.GetByRole(AriaRole.Textbox, new() { Name = "Name (optional)" }).FillAsync("Spring spraying");
        await details.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Expect(_page.Locator("#set-changes-button")).ToBeVisibleAsync();
        await Expect(logo).ToHaveAttributeAsync("aria-disabled", "false");
        var asked = new List<string>();
        var accept = false;
        _page.Dialog += (_, dialog) =>
        {
            asked.Add(dialog.Message);
            _ = accept ? dialog.AcceptAsync() : dialog.DismissAsync();
        };
        await logo.ClickAsync();
        Assert.Equal(["Close example.zip and drop the 1 change made in this tab? No download holds it yet."], asked);
        await Expect(logo).ToBeVisibleAsync();

        accept = true;
        await logo.ClickAsync();
        await Expect(title).ToBeFocusedAsync();
        await Expect(_page.Locator(".workspace")).ToHaveCountAsync(0);
        await Assertions.Expect(_page).ToHaveURLAsync(site.Address);
        await Assertions.Expect(_page).ToHaveTitleAsync("ISOXML Explorer – view ISOXML task data in your browser");
        await Expect(_page.Locator("[data-theme-choice=dark]")).ToHaveAttributeAsync("aria-checked", "true");

        // Going back to a step in the closed set brings nothing of it back.
        await _page.GoBackAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(site.Address);

        // The next set opens as the first one did, without what was chosen or changed before; the keys work again.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(TreeItem("example.zip, version 4.3")).ToBeFocusedAsync();
        await Expect(Tab("Map")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(_page.Locator("#set-changes-button")).ToHaveCountAsync(0);
        await Expect(_page.Locator(".maplibregl-canvas")).ToHaveCountAsync(1);
        await _page.Keyboard.PressAsync("2");
        await Expect(Tab("Tasks")).ToBeFocusedAsync();

        // It asks without changes too, as a click by mistake would lose the file; declined, all stays as it is.
        accept = false;
        await logo.ClickAsync();
        Assert.Equal("Close example.zip and go to the start page?", asked[^1]);
        await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");

        // With Ctrl or the middle button the start page opens in a new tab, without a question, and the file stays open.
        foreach (var click in new LocatorClickOptions[] { new() { Modifiers = [KeyboardModifier.ControlOrMeta] }, new() { Button = MouseButton.Middle } })
        {
            var tab = await _context.RunAndWaitForPageAsync(() => logo.ClickAsync(click));
            await Assertions.Expect(tab).ToHaveURLAsync(site.Address);
            await Expect(tab.GetByRole(AriaRole.Heading, new() { Name = "Look inside ISOXML task data, in your browser", Level = 1 })).ToBeVisibleAsync();
            await tab.CloseAsync();
            await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");
        }

        Assert.Equal(3, asked.Count);
        accept = true;
        await logo.PressAsync("Enter");
        await Expect(title).ToBeFocusedAsync();
        Assert.Equal(4, asked.Count);

        await NoErrorsAsync();
    }

    [Fact]
    public async Task Closes_the_set_while_the_map_is_loading()
    {
        var mayLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _page.RouteAsync(new Regex(@"/js/map[^/]*\.js"), async route =>
        {
            asked.TrySetResult();
            await mayLoad.Task;
            await route.ContinueAsync();
        });
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        _page.Dialog += (_, dialog) => _ = dialog.AcceptAsync();
        await _page.GetByRole(AriaRole.Link, new() { Name = "ISOXML Explorer, start page" }).ClickAsync();
        await Expect(_page.Locator(".workspace")).ToHaveCountAsync(0);
        mayLoad.SetResult();

        // The map of the next set is made all the same.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".map")).ToHaveAttributeAsync("data-drawn", "true");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_views_with_single_keys_that_can_be_switched_off()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(TreeItem("example.zip, version 4.3")).ToBeFocusedAsync();

        // A digit shows a view and moves the focus to its tab.
        await _page.Keyboard.PressAsync("2");
        await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Tab("Tasks")).ToBeFocusedAsync();

        // m moves to the map, once it is made, whose keys move it; Escape leaves it for the tabs.
        await Expect(_page.Locator(".maplibregl-canvas")).ToHaveCountAsync(1);
        await _page.Keyboard.PressAsync("m");
        await Expect(Tab("Map")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(_page.Locator(".maplibregl-canvas")).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(Tab("Map")).ToBeFocusedAsync();

        // ? lists them; while a dialog is open, the keys are the dialog's.
        await _page.Keyboard.PressAsync("?");
        var list = _page.GetByRole(AriaRole.Dialog, new() { Name = "Keyboard shortcuts" });
        await Expect(list).ToContainTextAsync("Shows the Devices view");
        await _page.Keyboard.PressAsync("3");
        await Expect(Tab("Map")).ToHaveAttributeAsync("aria-selected", "true");
        await _page.Keyboard.PressAsync("Escape");
        await Expect(list).Not.ToBeVisibleAsync();

        // Typing in a field types.
        await _page.Keyboard.PressAsync("2");
        await ChooseTaskAsync("Spring fertilizing");
        var details = _page.Locator(".model-details");
        await details.GetByRole(AriaRole.Button, new() { Name = "Rename", Exact = true }).ClickAsync();
        var name = details.GetByRole(AriaRole.Textbox, new() { Name = "Name (optional)" });
        await name.PressSequentiallyAsync(" 4");
        await Expect(name).ToHaveValueAsync("Spring fertilizing 4");
        await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");
        await details.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();

        // Switched off in the settings, they do nothing.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Settings" }).ClickAsync();
        var settings = _page.GetByRole(AriaRole.Dialog, new() { Name = "Settings" });
        await settings.GetByRole(AriaRole.Switch, new() { Name = "Keyboard shortcuts" }).UncheckAsync();
        await settings.GetByRole(AriaRole.Button, new() { Name = "the list of shortcuts" }).ClickAsync();
        await Expect(list.GetByRole(AriaRole.Switch, new() { Name = "Keyboard shortcuts" })).Not.ToBeCheckedAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(settings).ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("Escape");
        await Expect(settings).Not.ToBeVisibleAsync();
        await _page.Keyboard.PressAsync("4");
        await _page.Keyboard.PressAsync("?");
        // Something that is not there can only be checked after a while: long enough for the keys to have been handled.
        await _page.WaitForTimeoutAsync(1000);
        await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(list).Not.ToBeVisibleAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Goes_through_the_navigator_tree_with_the_keyboard_and_searches_it()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var root = _page.GetByRole(AriaRole.Treeitem, new() { Name = "example.zip, version 4.3" });
        var partfields = _page.GetByRole(AriaRole.Treeitem, new() { Name = "Partfields, 5 elements" });

        // One tab stop, after the set's actions: the set, chosen while no element is.
        await _page.GetByRole(AriaRole.Searchbox, new() { Name = "Search elements" }).FocusAsync();
        await _page.Keyboard.PressAsync("Tab");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Download", Exact = true })).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Tab");
        await Expect(ConvertButton(3)).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Tab");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Open another…", Exact = true })).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Tab");
        await Expect(root).ToBeFocusedAsync();
        await Expect(root).ToHaveAttributeAsync("aria-selected", "true");

        // Down into the partfields, Enter chooses one.
        await _page.Keyboard.PressAsync("ArrowDown");
        await Expect(partfields).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("ArrowDown");
        await Expect(TreeItem("North field")).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Enter");
        await Expect(TreeItem("North field")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(_page.Locator(".model-details h2")).ToHaveTextAsync("North field");

        // Left goes up to the group, again collapses it; letters move to a name, keys are not shortcuts here.
        await _page.Keyboard.PressAsync("ArrowLeft");
        await Expect(partfields).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("ArrowLeft");
        await Expect(partfields).ToHaveAttributeAsync("aria-expanded", "false");
        await _page.Keyboard.PressAsync("t");
        await Expect(_page.GetByRole(AriaRole.Treeitem, new() { Name = "Tasks, 5 elements" })).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("ArrowRight");
        await Expect(TreeItem("Spring fertilizing")).ToBeFocusedAsync();
        // Digits stay shortcuts in the tree: 2 shows the tasks.
        await _page.Keyboard.PressAsync("2");
        await Expect(Tab("Tasks")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Tab("Tasks")).ToBeFocusedAsync();

        // Back in the tree, Home and Enter choose the set again.
        await TreeItem("Spring fertilizing").FocusAsync();
        await _page.Keyboard.PressAsync("Home");
        await Expect(root).ToBeFocusedAsync();
        await _page.Keyboard.PressAsync("Enter");
        await Expect(root).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#view=tasks$"));

        // / moves from the tree to the search, which narrows the tree down.
        await _page.Keyboard.PressAsync("/");
        var search = _page.GetByRole(AriaRole.Searchbox, new() { Name = "Search elements" });
        await Expect(search).ToBeFocusedAsync();
        await _page.Keyboard.TypeAsync("mead");
        await Expect(_page.Locator(".nav-matches")).ToHaveTextAsync("1 element matches.");
        await Expect(TreeItem("Meadow")).ToBeVisibleAsync();
        await Expect(TreeItem("North field")).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    // The set's report in the status bar, which leads to the problems.
    private ILocator Report() => _page.Locator(".statusbar .status-problems");

    // A task chosen in the table of tasks, whose card then shows below it.
    private Task ChooseTaskAsync(string name) =>
        _page.Locator(".task-table").GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();

    // An element's row in the navigator tree.
    // A row by its name: what its label adds after a comma, e.g. that the views are narrowed to it, does not count.
    private ILocator TreeItem(string name) =>
        _page.GetByRole(AriaRole.Tree, new() { Name = "Elements" })
            .GetByRole(AriaRole.Treeitem, new() { NameRegex = new System.Text.RegularExpressions.Regex($"^{System.Text.RegularExpressions.Regex.Escape(name)}(,|$)") });

    // The icon button that opens the dialog, and the dialog.
    private ILocator ConvertButton(int version) => _page.GetByRole(AriaRole.Button, new() { Name = $"Convert to version {version}…", Exact = true });

    private ILocator ChangesDialog() => _page.GetByRole(AriaRole.Dialog, new() { Name = "Changes", Exact = true, IncludeHidden = true });

    private ILocator ConvertDialog(int version) => _page.GetByRole(AriaRole.Dialog, new() { Name = $"Convert to version {version}" });

    private ILocator Tab(string name) => _page.GetByRole(AriaRole.Tablist, new() { Name = "Views" }).GetByRole(AriaRole.Tab, new() { Name = name });

    // Blazor shows its error bar on an unhandled exception; the browser reports script errors.
    private async Task NoErrorsAsync()
    {
        Assert.Empty(_errors);
        Assert.False(await _page.Locator("#blazor-error-ui").IsVisibleAsync(), "The page shows Blazor's error bar.");
    }
}
