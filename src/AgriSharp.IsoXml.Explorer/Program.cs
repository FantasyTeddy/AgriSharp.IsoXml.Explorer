using AgriSharp.IsoXml.Explorer;
using AgriSharp.IsoXml.Explorer.Core;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The task data the user has open, shared by all pages for as long as the tab is open.
builder.Services.AddSingleton<TaskDataSession>();

await builder.Build().RunAsync();
