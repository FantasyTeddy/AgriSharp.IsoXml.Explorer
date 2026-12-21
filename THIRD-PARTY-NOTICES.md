# Third-party notices

The viewer serves the following software from its own site: as plain files in `src/AgriSharp.IsoXml.Explorer/wwwroot/lib`, or, for icons, copied into its own code.
Each part is updated by hand; where a script in `tools` copies a release, its section names it.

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

## Inter

- Version 5.3.2 of the npm package `@fontsource-variable/inter` (https://fontsource.org/fonts/inter), the Inter font
  by The Inter Project Authors (https://github.com/rsms/inter).
- Files: `lib/inter/inter-latin-wght-normal.woff2` (the variable font, Latin letters), unchanged.
- Licence: SIL Open Font License 1.1, see `lib/inter/LICENSE`.
- Update: `tools/update-inter.sh <version>`, then change the version here.

## Lucide

- Version 1.91.0 of the npm package `lucide-static` (https://lucide.dev); the handshake, phone, smartphone, mail, tag, blocks, gauge, boxes, map-pin and shapes icons from version 1.94.0.
- Files: the paths of the icons the app uses, copied into `Components/Icon.razor` and, for the homepage, into
  `index.html`; the app's mark (`icon.svg`,
  `icon-192.png` and the mark in `Icon.razor`) uses the path of the sprout icon.
- Licence: ISC, with some icons under the MIT licence of Feather; see `lib/lucide/LICENSE`, which is served with the
  app.
- Update: by hand, icon by icon, from https://lucide.dev or the package's `icons` folder.

## Octicons

- Version 19.43.0 of the npm package `@primer/octicons` (https://primer.style/octicons), by GitHub.
- Files: the path of the `mark-github` icon, copied into `index.html` for the homepage's link to the source code.
- Licence: MIT, see `lib/octicons/LICENSE`, which is served with the app.
- Update: by hand, from the package's `build/svg` folder.

## Map data

The background map is loaded from OpenFreeMap (https://openfreemap.org) while it is switched on: © OpenMapTiles, data
from OpenStreetMap. The map shows this attribution.
