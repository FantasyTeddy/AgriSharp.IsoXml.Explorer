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

## Licence

Apache License 2.0, see [LICENSE](LICENSE).
