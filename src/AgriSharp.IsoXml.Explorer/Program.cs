using AgriSharp.IsoXml.Explorer;
using AgriSharp.IsoXml.Explorer.Components;
using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Explorer.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
// The app's parts of the static homepage in index.html.
builder.RootComponents.Add<StartBridge>("#start-app");
builder.RootComponents.Add<LibraryCredit>("#library-credit");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The task data the user has open, shared by all pages for as long as the tab is open.
builder.Services.AddSingleton<TaskDataSession>();

// The element the user has chosen, shared by the lists, the details and the map.
builder.Services.AddSingleton<ElementSelection>();

// The DDI names from the isobus.net export the user loaded, kept in this browser only.
builder.Services.AddSingleton<IExportStore, BrowserExportStore>();
builder.Services.AddSingleton<DdiNames>();

// Asks before changes that no download holds are lost; it follows the session from the start.
builder.Services.AddSingleton<UnsavedChanges>();

// Whether the map loads its background from OpenFreeMap, shared by the map and every switch for it.
builder.Services.AddSingleton<BasemapChoice>();

// Whether the single-key shortcuts work, shared by the page that listens for them and every switch for them.
builder.Services.AddSingleton<ShortcutChoice>();

var host = builder.Build();
host.Services.GetRequiredService<UnsavedChanges>();
await host.RunAsync();
