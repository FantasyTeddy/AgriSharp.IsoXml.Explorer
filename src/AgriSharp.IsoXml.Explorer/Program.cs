using AgriSharp.IsoXml.Explorer;
using AgriSharp.IsoXml.Explorer.Core;
using AgriSharp.IsoXml.Explorer.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The task data the user has open, shared by all pages for as long as the tab is open.
builder.Services.AddSingleton<TaskDataSession>();

// The element the user has chosen, shared by the lists, the details and the map.
builder.Services.AddSingleton<ElementSelection>();

// The DDI names from the isobus.net export the user loaded, kept in this browser only.
builder.Services.AddSingleton<IExportStore, BrowserExportStore>();
builder.Services.AddSingleton<DdiNames>();

await builder.Build().RunAsync();
