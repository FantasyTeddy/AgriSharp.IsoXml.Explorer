<div align="center">

# ISOXML Explorer

Look inside ISOXML task data (ISO 11783-10) in your browser: see it on a map, find what is wrong with a file, and
convert it between versions 3 and 4. Your files are read in the browser tab and never uploaded.

<a href="https://fantasyteddy.github.io/AgriSharp.IsoXml.Explorer/"><img src=".github/open-explorer.svg" width="260" height="48" alt="Open ISOXML Explorer"></a>

There is nothing to install, and there are two examples to try it with.

<a href="https://fantasyteddy.github.io/AgriSharp.IsoXml.Explorer/">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="src/AgriSharp.IsoXml.Explorer/wwwroot/img/workspace-dark.webp">
  <img src="src/AgriSharp.IsoXml.Explorer/wwwroot/img/workspace-light.webp" width="1280" alt="The example open in ISOXML Explorer: the list of partfields and tasks, the map with a task's grid and its track coloured by the rate, the rate's chart below it, and the task's details.">
</picture>
</a>

</div>

## What it does

It opens a TASKDATA zip file, a single TASKDATA.XML or an export folder. If one holds several sets, e.g. a USB stick with
an export per folder, it asks which to open.

- **Map:** partfields with their boundaries, guidance lines and points, a task's grid as coloured cells, and the track
  a TimeLog recorded.
- **Tasks and devices:** when, where and with what each task is done, and each device's elements with their values in the
  device's own units.
- **TimeLogs:** charts of the recorded values over time, linked to the track on the map. Choose a value to colour the
  tracks by it, and pin charts to compare them.
- **Problems:** what is wrong with the data, grouped by kind, with links to the elements and to an explanation of each
  kind.
- **Details:** a summary of every partfield, task, farm, product and so on, and all its properties, including content
  the standard does not define.
- **Narrowing:** choose a partfield, for example, in the list of elements, and the views show or highlight what relates
  to it.
- **Changes:** rename partfields, tasks, customers and others, or convert the data between versions 3 and 4 and see what
  that changes, or why it is not possible. Download the result as a zip file or a single TASKDATA.XML; the file you
  opened stays as it is.

## Your data stays with you

The app is a static web page. No server receives your files, what is in them or their names.

- **Background maps** are the one exception. They come from [OpenFreeMap](https://openfreemap.org/privacy), which
  receives your IP address and the part of the map in view, so roughly where your fields lie. You can switch them off on
  the start page before you open a file, or later in the settings.
- **Names of DDIs**, the numbers that say what a value is, are not included. To see them, download the data dictionary's
  export from [isobus.net](https://www.isobus.net/isobus/) and load it in the settings, once a file or an example is
  open. It is kept in your browser until you remove it there.
- **Your settings** are kept in your browser too; your files are not.

## Build and test

ISOXML Explorer is a Blazor WebAssembly app built on [AgriSharp.IsoXml](https://github.com/FantasyTeddy/AgriSharp.IsoXml),
a .NET library for ISOXML. The logic is in `src/AgriSharp.IsoXml.Explorer.Core`, without any user interface; the app
itself is in `src/AgriSharp.IsoXml.Explorer`. You need the .NET 11 SDK.

```shell
dotnet run --project src/AgriSharp.IsoXml.Explorer
dotnet test --project tests/AgriSharp.IsoXml.Explorer.Core.Tests
```

The browser tests run the published app in a headless Chromium, which the third command installs (it needs PowerShell 7;
on Linux, add `--with-deps`):

```shell
dotnet publish src/AgriSharp.IsoXml.Explorer --configuration Release --output publish
dotnet build tests/AgriSharp.IsoXml.Explorer.SmokeTests --configuration Release
pwsh tests/AgriSharp.IsoXml.Explorer.SmokeTests/bin/Release/net11.0/playwright.ps1 install chromium
dotnet test --project tests/AgriSharp.IsoXml.Explorer.SmokeTests --configuration Release
```

To have the examples as files, e.g. for other tools, see
[the example data tool](tools/AgriSharp.IsoXml.Explorer.ExampleData/README.md).

## Licence

Apache License 2.0, see [LICENSE](LICENSE). The software the app includes from others is listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
