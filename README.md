# ISOXML Explorer – a browser-based ISOXML viewer

Open ISOXML task data (ISO 11783-10) in your browser and look inside it. Your files never leave your computer: they
are read inside the browser tab and never uploaded.

**Open it:** <https://fantasyteddy.github.io/AgriSharp.IsoXml.Explorer/>

It is built on [AgriSharp.IsoXml](https://github.com/FantasyTeddy/AgriSharp.IsoXml), a .NET library for ISOXML,
and runs as a Blazor WebAssembly app.

This is an early version. It opens a TASKDATA zip file, a TASKDATA.XML file or an export folder, or one of two made-up
examples, and shows:

- a summary: the ISOXML version, the data transfer origin, how many elements of each kind the data holds, and its
  files;
- a map of the partfields' boundaries, lines and points, on which a click chooses a partfield, of one task's grid at a
  time as coloured cells with a legend, and of the track a TimeLog recorded;
- charts of the values a TimeLog recorded over time, in the device's units where the device states them;
- the tasks, each with its partfield, farm, customer, times, setpoints, products, workers and devices, and the
  partfields with their stated areas, the areas of their boundaries and their tasks;
- the devices, each with the tasks that use it and its element tree: the process data each element can record and its
  properties, in the device's units;
- the problems found when the files were read and validated, grouped by kind, each kind linked to its explanation and
  each problem, where the viewer can find it, to the element it is about;
- the details of each customer, farm, partfield, task, device, product and worker, including content the standard
  does not define, kept as read.

The map's background comes from [OpenFreeMap](https://openfreemap.org/privacy). Like any web server it receives the
browser's IP address, and it receives the part of the map in view, which shows roughly where the fields lie; nothing
else of the task data is sent. It can be switched off on the start page and on the map; the choice is kept in the
browser.

DDIs, the numbers that say what a value is, are shown by number. To see their names and units, load the export of the
ISO 11783-11 data dictionary from [isobus.net](https://www.isobus.net/isobus/) on the start page or in the DDI names
panel. The app ships no dictionary data: the export is read in the browser and kept in its storage (IndexedDB) for the
next visit until it is forgotten there; it is sent nowhere.

It also converts the data from ISOXML version 4 to 3 or back, in the browser tab, and lists what the conversion
changed, or why it was refused. The opened file or folder is not changed, and the original is one click away. The data,
converted or not, can be downloaded as a zip file or as a single TASKDATA.XML; the list of files says which of the
opened files a zip download writes.

## Build and run

You need the .NET 11 SDK.

```shell
dotnet run --project src/AgriSharp.IsoXml.Explorer
```

The app's logic lives in `src/AgriSharp.IsoXml.Explorer.Core`, without any user interface, and is tested by:

```shell
dotnet test --project tests/AgriSharp.IsoXml.Explorer.Core.Tests
```

A smoke test opens the published app in a headless Chromium. Publish first, install the browser once (with PowerShell
7, `pwsh`; on Linux add `--with-deps` for the system libraries it needs), then run it:

```shell
dotnet publish src/AgriSharp.IsoXml.Explorer --configuration Release --output publish
dotnet build tests/AgriSharp.IsoXml.Explorer.SmokeTests --configuration Release
pwsh tests/AgriSharp.IsoXml.Explorer.SmokeTests/bin/Release/net11.0/playwright.ps1 install chromium
dotnet test --project tests/AgriSharp.IsoXml.Explorer.SmokeTests --configuration Release
```

## Example data

The viewer's start page offers the examples to try; they are built in the browser by
`src/AgriSharp.IsoXml.Explorer.Examples`. To have them as files, e.g. for other tools, run this in the repository's
root folder:

```shell
dotnet run --project tools/AgriSharp.IsoXml.Explorer.ExampleData
```

It writes to `artifacts/example-data` (or to a folder given after `--`):

- `example.zip` and the folder `example`: customers, farms, partfields with boundaries, a hole, a line and points,
  a guidance pattern, products including a tank mix, workers, a device, tasks with a grid of zones and a grid of
  rates, a completed fertilizing task whose TimeLog records its track, the area worked and the target rate, and a
  link list, as ISOXML version 4.3, without any problems. The partfields are in an external file, as
  many exports keep them.
- `example-v3.zip`: the same data converted to version 3 by the library, which removes what only version 4 defines.
- `example-problems.zip`: the same data with deliberate problems and with content the standard does not define, as
  proprietary extensions add it. Each one is reported when the file is loaded, except one partfield's stated area,
  which is a fifth larger than its boundary: validating reports that. One task is a template, which version 3 does
  not define, so converting this set to version 3 is refused.
- With `-- --large`, also `example-large.zip`: thousands of partfields and tasks and 15,000 problems, for checking
  how the viewer copes with large data.

The tool checks that the library reports exactly what each file is meant to show, when loaded and when validated,
what converting the example to version 3 reports, and that converting the variant with problems is refused, and fails
otherwise.

All names, places and values are made up. The fields lie on open farmland in Germany, placed by eye along two farm
tracks on the map; they are not real fields.

## Licence

Apache License 2.0, see [LICENSE](LICENSE). The software the viewer includes from others is listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
