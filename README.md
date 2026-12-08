# ISOXML Explorer – a browser-based ISOXML viewer

Open ISOXML task data (ISO 11783-10) in your browser and look inside it. Your files never leave your computer: they
are read inside the browser tab and never uploaded.

**Open it:** <https://fantasyteddy.github.io/AgriSharp.IsoXml.Explorer/>

It is built on [AgriSharp.IsoXml](https://github.com/FantasyTeddy/AgriSharp.IsoXml), a .NET library for ISOXML,
and runs as a Blazor WebAssembly app.

This is an early version. It opens a TASKDATA zip file, a TASKDATA.XML file or an export folder, and shows a
summary: the ISOXML version, who created the data, how many elements of each kind it holds, and its files.

## Build and run

You need the .NET 11 SDK.

```shell
dotnet run --project src/AgriSharp.IsoXml.Explorer
```

The app's logic lives in `src/AgriSharp.IsoXml.Explorer.Core`, without any user interface, and is tested by:

```shell
dotnet test --project tests/AgriSharp.IsoXml.Explorer.Core.Tests
```

## Example data

To try the viewer without files of your own, create example task data. Run this in the repository's root folder:

```shell
dotnet run --project tools/AgriSharp.IsoXml.Explorer.ExampleData
```

It writes to `artifacts/example-data` (or to a folder given after `--`):

- `example.zip` and the folder `example`: customers, farms, fields, products, workers, a device and tasks, without
  any problems. The fields are in an external file, as many exports keep them.
- `example-problems.zip`: the same data with deliberate problems and with content the standard does not define, as
  proprietary extensions add it. Each one is reported when the file is loaded.

The tool checks that the library reports exactly what each file is meant to show, and fails otherwise.

All names, places and values are made up.

## Licence

Apache License 2.0, see [LICENSE](LICENSE).
