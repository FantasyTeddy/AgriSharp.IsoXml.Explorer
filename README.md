# ISOXML Explorer – a browser-based ISOXML viewer

Open ISOXML task data (ISO 11783-10) in your browser and look inside it. Your files never leave your computer: they
are read inside the browser tab and never uploaded.

**Open it:** <https://fantasyteddy.github.io/AgriSharp.IsoXml.Explorer/>

It is built on [AgriSharp.IsoXml](https://github.com/FantasyTeddy/AgriSharp.IsoXml), a .NET library for ISOXML,
and runs as a Blazor WebAssembly app.

This is an early version: it opens a TASKDATA zip file or a TASKDATA.XML file and shows how many tasks it contains.

## Build and run

You need the .NET 11 SDK.

```shell
dotnet run --project src/AgriSharp.IsoXml.Explorer
```

## Example data

To try the viewer without files of your own, create example task data. Run this in the repository's root folder:

```shell
dotnet run --project tools/AgriSharp.IsoXml.Explorer.ExampleData
```

It writes to `artifacts/example-data` (or to a folder given after `--`):

- `example.zip` and the folder `example`: customers, farms, fields, products, workers, a device and tasks, without
  any problems.
- `example-problems.zip`: the same data with deliberate problems and with content the standard does not define, as
  proprietary extensions add it. Each one is reported when the file is loaded.

The tool checks that the library reports exactly what each file is meant to show, and fails otherwise.

All names, places and values are made up.

## Licence

Apache License 2.0, see [LICENSE](LICENSE).
