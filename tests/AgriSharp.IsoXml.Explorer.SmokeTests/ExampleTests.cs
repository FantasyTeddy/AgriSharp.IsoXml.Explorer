using System.Collections.Concurrent;
using System.Text;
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

        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 1 })).ToBeVisibleAsync();
        await Expect(Report()).ToHaveTextAsync("When read: No problems found. (go to the diagnostics)");
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Summary", Exact = true })).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Spring fertilizing", Exact = true })).ToBeVisibleAsync();

        // A task's details, and the page's own script that moves the focus to a panel.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Details of Spring fertilizing", Exact = true }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "TSK1 · Spring fertilizing", Exact = true })).ToBeVisibleAsync();
        await _page.GetByRole(AriaRole.Navigation, new() { Name = "On this page" }).GetByRole(AriaRole.Link, new() { Name = "Diagnostics", Exact = true }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Diagnostics", Exact = true })).ToBeFocusedAsync();
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_a_device_with_its_elements_and_chooses_it()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var devices = _page.Locator(".devices");

        var toggle = devices.GetByRole(AriaRole.Button, new() { Name = "5 elements of Sprayer", Exact = true });
        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(devices.GetByRole(AriaRole.List, new() { Name = "Elements of Sprayer" }).GetByText("Rate: DDI 1 (hex 0001), in l/ha", new() { Exact = true })).ToBeVisibleAsync();

        await devices.GetByRole(AriaRole.Button, new() { Name = "Details of Sprayer", Exact = true }).ClickAsync();
        await Expect(_page.Locator(".model-details h3")).ToHaveTextAsync("DVC1 · Sprayer");
        await Expect(devices.Locator(".device-card[aria-current='true'] h3")).ToHaveTextAsync("Sprayer");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Names_DDIs_from_a_loaded_export_kept_until_it_is_forgotten()
    {
        var export = new FilePayload { Name = "export.txt", MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes(MadeUpExport.Text) };
        // The page has rendered the notice.
        await Expect(_page.Locator(".ddi-notice .ddi-status")).ToContainTextAsync("No DDI export loaded");
        await _page.Locator(".ddi-notice input[type=file]").SetInputFilesAsync(export);
        await Expect(_page.Locator(".ddi-notice .ddi-status")).ToContainTextAsync("Names from export.txt: 4 DDIs, version 2099010101, kept in this browser.");

        // Kept in the browser: read again on the next visit.
        await _page.ReloadAsync();
        await Expect(_page.Locator(".ddi-notice .ddi-status")).ToContainTextAsync("Names from export.txt");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var devices = _page.Locator(".devices");
        await devices.GetByRole(AriaRole.Button, new() { Name = "5 elements of Sprayer", Exact = true }).ClickAsync();
        var elements = devices.GetByRole(AriaRole.List, new() { Name = "Elements of Sprayer" });
        await Expect(elements.GetByText("Rate: Made-up Rate (DDI 1, hex 0001), in l/ha", new() { Exact = true })).ToBeVisibleAsync();

        await _page.Locator(".ddi-names").GetByRole(AriaRole.Button, new() { Name = "Forget the DDI export" }).ClickAsync();
        await Expect(elements.GetByText("Rate: DDI 1 (hex 0001), in l/ha", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(_page.Locator(".ddi-names .ddi-status")).ToContainTextAsync("No DDI export loaded");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Names_the_chosen_element_in_the_address_and_keeps_it_through_a_conversion()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        var details = _page.Locator(".model-details h3");

        await _page.Locator(".model-list").GetByRole(AriaRole.Button, new() { Name = "PFD2 · South field" }).ClickAsync();
        await Expect(details).ToHaveTextAsync("PFD2 · South field");
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#select=PFD2$"));
        await Expect(_page.Locator(".fields tr[aria-current='true'] th")).ToHaveTextAsync("South field");

        await _page.GetByRole(AriaRole.Button, new() { Name = "Details of Spring fertilizing", Exact = true }).ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#select=TSK1$"));

        // Going back chooses the partfield again.
        await _page.GoBackAsync();
        await Expect(details).ToHaveTextAsync("PFD2 · South field");

        // A conversion keeps the element; so does reading the original again.
        await _page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 3" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 4" })).ToBeVisibleAsync();
        await Expect(details).ToHaveTextAsync("PFD2 · South field");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Back to the original" }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 3" })).ToBeVisibleAsync();
        await Expect(details).ToHaveTextAsync("PFD2 · South field");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Chooses_the_element_an_address_names_once_the_set_is_open()
    {
        await _page.GotoAsync(site.Address + "#select=PFD3");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        await Expect(_page.Locator(".model-details h3")).ToHaveTextAsync("PFD3 · Meadow");

        // Choosing another element and then the first again names each in the address.
        var list = _page.Locator(".model-list");
        await list.GetByRole(AriaRole.Button, new() { Name = "PFD2 · South field" }).ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#select=PFD2$"));
        await list.GetByRole(AriaRole.Button, new() { Name = "PFD3 · Meadow" }).ClickAsync();
        await Assertions.Expect(_page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("#select=PFD3$"));

        // An element the set does not have is not chosen, and the address no longer names it. (A new page: changing
        // only the fragment would keep the open set.)
        await _page.GotoAsync("about:blank");
        await _page.GotoAsync(site.Address + "#select=PFD99");
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await Expect(_page.Locator(".model-details")).ToContainTextAsync("Choose an element to see its values.");
        await Assertions.Expect(_page).ToHaveURLAsync(site.Address);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Opens_the_example_with_problems_and_validates_it()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "try one with problems" }).ClickAsync();

        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example-problems.zip", Level = 1 })).ToBeVisibleAsync();
        await Expect(Report()).ToHaveTextAsync("When read: 7 errors, 2 warnings and 2 notes. (go to the diagnostics)");

        await _page.GetByRole(AriaRole.Button, new() { Name = "Validate", Exact = true }).ClickAsync();

        await Expect(Report()).ToHaveTextAsync("After validation: 7 errors, 3 warnings and 2 notes. (go to the diagnostics)");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Converts_the_example_to_version_3_and_back()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();

        await _page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 3" }).ClickAsync();

        // First what it would change, with the choice to convert.
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Conversion", Exact = true })).ToBeFocusedAsync();
        await Expect(_page.Locator(".conversion .diagnostic-list li")).ToHaveCountAsync(8);
        await Expect(_page.Locator(".set-header a[href='#conversion-heading']")).ToHaveCountAsync(0);
        await _page.GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true }).ClickAsync();

        await Expect(_page.Locator(".set-header a[href='#conversion-heading']")).ToHaveTextAsync("Converted from version 4.3 to 3.3: 8 warnings. (go to the conversion)");
        await Expect(Report()).ToHaveTextAsync("After validation: No problems found. (go to the diagnostics)");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 4" })).ToBeVisibleAsync();

        await _page.GetByRole(AriaRole.Button, new() { Name = "Back to the original" }).ClickAsync();

        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 1 })).ToBeFocusedAsync();
        await Expect(Report()).ToHaveTextAsync("When read: No problems found. (go to the diagnostics)");
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 3" })).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "Conversion", Exact = true })).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Shows_why_converting_the_example_with_problems_is_refused()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "try one with problems" }).ClickAsync();

        await _page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 3" }).ClickAsync();

        await Expect(_page.GetByText("The set cannot be converted to version 3.3.")).ToBeVisibleAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true })).ToHaveCountAsync(0);
        await Expect(_page.Locator(".conversion .diagnostic-list li.severity-error")).ToHaveCountAsync(1);
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Back to the original" })).ToHaveCountAsync(0);
        await Expect(Report()).ToHaveTextAsync("When read: 7 errors, 2 warnings and 2 notes. (go to the diagnostics)");
        await NoErrorsAsync();
    }

    [Fact]
    public async Task Downloads_the_converted_example_and_its_xml()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 3" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Convert", Exact = true }).ClickAsync();
        await Expect(_page.GetByRole(AriaRole.Button, new() { Name = "Convert to version 4" })).ToBeVisibleAsync();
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
        await _page.GetByRole(AriaRole.Button, new() { Name = "Back to the original" }).ClickAsync();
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

    private static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    [Fact]
    public async Task Renames_a_task_lists_the_change_and_undoes_it()
    {
        await _page.GetByRole(AriaRole.Button, new() { Name = "Try an example" }).ClickAsync();
        await _page.GetByRole(AriaRole.Button, new() { Name = "Details of Spring fertilizing", Exact = true }).ClickAsync();
        var details = _page.Locator(".model-details");

        await details.GetByRole(AriaRole.Button, new() { Name = "Rename", Exact = true }).ClickAsync();
        var name = details.GetByRole(AriaRole.Textbox, new() { Name = "Name (optional)" });
        await Expect(name).ToBeFocusedAsync();
        await name.FillAsync("Spring spraying");
        await details.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

        await Expect(_page.Locator(".tasks").GetByRole(AriaRole.Heading, new() { Name = "Spring spraying", Exact = true })).ToBeVisibleAsync();
        await Expect(_page.Locator(".set-header a[href='#changes-heading']")).ToHaveTextAsync("1 change in this tab (go to the changes)");
        var changes = _page.Locator(".changes");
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
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 1 })).ToBeVisibleAsync();
        await Expect(_page.Locator(".set-header a[href='#changes-heading']")).ToHaveTextAsync("1 change in this tab (go to the changes)");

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
        await Expect(details.Locator(".field-problems")).ToContainTextAsync("has 40 characters");

        await changes.GetByRole(AriaRole.Button, new() { Name = "Undo the change of the name of " + new string('x', 40), Exact = true }).ClickAsync();
        await Expect(_page.Locator(".tasks").GetByRole(AriaRole.Heading, new() { Name = "Spring fertilizing", Exact = true })).ToBeVisibleAsync();
        await Expect(changes).ToHaveCountAsync(0);
        await Expect(_page.GetByRole(AriaRole.Heading, new() { Name = "example.zip", Level = 1 })).ToBeFocusedAsync();
        await Expect(details.Locator(".field-problems")).ToHaveCountAsync(0);
        await NoErrorsAsync();
    }

    // The set's report under its name, which links to the diagnostics.
    private ILocator Report() => _page.Locator(".set-header a[href='#diagnostics-heading']");

    // Blazor shows its error bar on an unhandled exception; the browser reports script errors.
    private async Task NoErrorsAsync()
    {
        Assert.Empty(_errors);
        Assert.False(await _page.Locator("#blazor-error-ui").IsVisibleAsync(), "The page shows Blazor's error bar.");
    }
}
