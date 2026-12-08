# ISOXML Explorer – a browser-based ISOXML viewer

Open ISOXML task data (ISO 11783-10) in your browser and look inside it. Your files never leave your computer: they
are read inside the browser tab and never uploaded.

**Open it:** <https://fantasyteddy.github.io/AgriSharp.IsoXml.Explorer/>

It is built on [AgriSharp.IsoXml](https://github.com/FantasyTeddy/AgriSharp.IsoXml), a .NET library for ISOXML,
and runs as a Blazor WebAssembly app.

This is an early version. It opens a TASKDATA zip file, a TASKDATA.XML file or an export folder, and shows:

- a summary: the ISOXML version, the data transfer origin, how many elements of each kind the data holds, and its
  files;
- the tasks, each with its partfield, farm, customer, times, setpoints, products, workers and devices, and the
  partfields with their stated areas and tasks;
- the problems found when the files were read, and on request by validation, each linked to its explanation and, where
  the viewer can find it, to the element it is about;
- the details of each customer, farm, partfield, task, device, product and worker, including content the standard
  does not define, kept as read.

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

- `example.zip` and the folder `example`: customers, farms, partfields, products, workers, a device and tasks, without
  any problems. The partfields are in an external file, as many exports keep them.
- `example-problems.zip`: the same data with deliberate problems and with content the standard does not define, as
  proprietary extensions add it. Each one is reported when the file is loaded.
- With `-- --large`, also `example-large.zip`: thousands of partfields and tasks and 15,000 problems, for checking
  how the viewer copes with large data.

The tool checks that the library reports exactly what each file is meant to show, and fails otherwise.

All names, places and values are made up.

## Licence

Apache License 2.0, see [LICENSE](LICENSE).
