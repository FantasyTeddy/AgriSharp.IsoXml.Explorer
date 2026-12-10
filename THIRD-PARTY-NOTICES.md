# Third-party notices

The viewer serves the following software from its own site, as plain files in `src/AgriSharp.IsoXml.Explorer/wwwroot/lib`.
It is updated by hand, with a script in `tools` that copies a release.

## MapLibre GL JS

- Version 6.21.0, from the npm package `maplibre-gl` (https://github.com/maplibre/maplibre-gl-js).
- Files: `lib/maplibre-gl/maplibre-gl.mjs`, `maplibre-gl-worker.mjs` and `maplibre-gl.css`, unchanged.
- Licence: BSD 3-Clause, see `lib/maplibre-gl/LICENSE.txt`. The packages it bundles and their licences are listed in
  `lib/maplibre-gl/THIRD-PARTY-LICENSES.txt`.
- Update: `tools/update-maplibre.sh <version>`, then change the version here.

## Apache ECharts

- Version 6.1.0, from the npm package `echarts` (https://echarts.apache.org).
- Files: `lib/echarts/echarts.common.min.js` (the package's common build), unchanged.
- Licence: Apache License 2.0, see `lib/echarts/LICENSE` and `lib/echarts/NOTICE`; code of d3 that it embeds is under
  `lib/echarts/licenses`. The packages it bundles and their licences are listed in `lib/echarts/THIRD-PARTY-LICENSES.txt`.
- Update: `tools/update-echarts.sh <version>`, then change the version here.

## Map data

The background map is loaded from OpenFreeMap (https://openfreemap.org) while it is switched on: © OpenMapTiles, data
from OpenStreetMap. The map shows this attribution.
