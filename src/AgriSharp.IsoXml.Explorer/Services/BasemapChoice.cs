using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Services;

/// <summary>
/// Whether the map loads its background from OpenFreeMap. Kept by js/basemap.js, which the map also reads.
/// </summary>
public sealed class BasemapChoice(IJSRuntime js) : StoredSwitch(js, "./js/basemap.js");
