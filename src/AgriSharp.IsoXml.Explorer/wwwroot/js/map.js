// The map of the open set's partfields, drawn with MapLibre GL JS from GeoJSON that .NET builds (FieldMap), of one
// grid, as an image of one pixel per cell coloured as .NET says (GridMap), and of the tracks of a task's TimeLogs, one
// of them chosen, from the positions .NET kept (TimeLogTrack). MapLibre is loaded from this site the first time a map
// is shown. The background comes from OpenFreeMap while the user leaves it
// on (basemap.js); otherwise, and if it cannot be loaded, the map has a plain background and requests nothing.
import * as basemap from './basemap.js';

const styleUrls = {
    light: 'https://tiles.openfreemap.org/styles/positron',
    dark: 'https://tiles.openfreemap.org/styles/dark',
};

// The partfields' names are drawn in the page's font, from its own file: MapLibre draws the glyphs itself, so neither
// a glyph server nor, with background maps on, OpenFreeMap's glyphs are asked for them.
const fontFaces = { Inter: [{ url: new URL('../lib/inter/inter-latin-wght-normal.woff2', import.meta.url).href }] };

let library = null;

// Loads MapLibre and its style sheet once.
function load() {
    library ??= (async () => {
        const css = document.createElement('link');
        css.rel = 'stylesheet';
        css.href = new URL('../lib/maplibre-gl/maplibre-gl.css', import.meta.url).href;
        const loaded = new Promise((resolve, reject) => {
            css.onload = resolve;
            css.onerror = () => reject(new Error('The map\'s style sheet could not be loaded.'));
        });
        document.head.appendChild(css);
        const [module] = await Promise.all([import('../lib/maplibre-gl/maplibre-gl.mjs'), loaded]);
        return module;
    })();
    // A failed load, e.g. without a connection, is tried again for the next map.
    library.catch(() => { library = null; });
    return library;
}

function isDark() {
    const theme = document.documentElement.dataset.theme;
    return theme === 'dark' || (theme !== 'light' && matchMedia('(prefers-color-scheme: dark)').matches);
}

function reducedMotion() {
    return matchMedia('(prefers-reduced-motion: reduce)').matches;
}

// The colours of the legend's swatches and of the map's own background, which follow the page's colour scheme.
function colours(container, legend) {
    // Those of a value along the tracks, by the codes .NET gives them (TrackColours); the legend shows them only then.
    const probe = document.createElement('span');
    probe.hidden = true;
    probe.style.forcedColorAdjust = 'none';
    legend.appendChild(probe);
    const values = ['1', '2', '3', '4', '5', 'zero'].map((name) => {
        probe.style.color = `var(--map-value-${name})`;
        return getComputedStyle(probe).color;
    });
    probe.remove();
    const of = (kind) => getComputedStyle(legend.querySelector(`[data-key="${kind}"]`)).backgroundColor;
    return {
        field: of('field'),
        // The chosen partfield's swatch is the partfield's colour inside the outline that marks it.
        selected: getComputedStyle(legend.querySelector('[data-key="selected"]')).borderTopColor,
        line: of('line'),
        guidance: of('guidance'),
        area: of('area'),
        point: of('point'),
        track: of('track'),
        values,
        background: getComputedStyle(container).backgroundColor,
        outline: getComputedStyle(legend).color,
    };
}

// The colours of the grid's legend, in order.
function gridColours(legend) {
    return [...legend.querySelectorAll('[data-grid-index]')]
        .sort((a, b) => Number(a.dataset.gridIndex) - Number(b.dataset.gridIndex))
        .map((key) => getComputedStyle(key).backgroundColor);
}

// The largest grid drawn, as .NET checks it too: most devices support WebGL textures of 4096 pixels a side.
const largestSide = 4096;

// An image of the grid's cells, one pixel per cell, north at the top: a data: URL.
function gridImage(grid, colours) {
    const canvas = document.createElement('canvas');
    canvas.width = grid.columns;
    canvas.height = grid.rows;
    // Read back once per colour, below.
    const context = canvas.getContext('2d', { willReadFrequently: true });
    // Each colour as RGBA, read back from the canvas, which parses any CSS colour.
    const rgba = colours.map((colour) => {
        context.clearRect(0, 0, 1, 1);
        context.fillStyle = colour;
        context.fillRect(0, 0, 1, 1);
        return context.getImageData(0, 0, 1, 1).data;
    });
    const image = context.createImageData(grid.columns, grid.rows);
    const transparent = [0, 0, 0, 0];
    for (let row = 0; row < grid.rows; row++) {
        const top = (grid.rows - 1 - row) * grid.columns;
        for (let column = 0; column < grid.columns; column++) {
            // A legend that is being replaced may lack a colour; the next grid's image follows.
            const colour = rgba[grid.colours[(row * grid.columns) + column]] ?? transparent;
            image.data.set(colour, (top + column) * 4);
        }
    }

    context.putImageData(image, 0, 0);
    return canvas.toDataURL('image/png');
}

// How many ids of features each track takes: one for each code of its colours, at most.
const idsPerTrack = 8;

// The track as GeoJSON features: `values` holds longitude and latitude in turn; `parts` the index of each part's first
// position. With `codes`, the colour of the way to each position from the one before, one feature for each code, which
// is its property `code`; otherwise one for the whole track. Their ids follow from that of the track.
function trackFeatures(track, properties, values, parts, codes) {
    if (codes && codes.length === values.length / 2) {
        const byCode = new Map();
        const at = (i) => [values[2 * i], values[(2 * i) + 1]];
        parts.forEach((start, part) => {
            const end = part + 1 < parts.length ? parts[part + 1] : codes.length;
            let line = null;
            for (let i = start + 1; i < end; i++) {
                if (!line || codes[i] !== codes[i - 1]) {
                    line = [at(i - 1)];
                    if (!byCode.has(codes[i])) {
                        byCode.set(codes[i], []);
                    }

                    byCode.get(codes[i]).push(line);
                }

                line.push(at(i));
            }
        });
        return [...byCode].map(([code, coordinates]) => ({
            type: 'Feature', id: (track * idsPerTrack) + code, properties: { ...properties, code }, geometry: { type: 'MultiLineString', coordinates },
        }));
    }

    const count = values.length / 2;
    const lines = parts.map((start, part) => {
        const end = part + 1 < parts.length ? parts[part + 1] : count;
        const line = new Array(end - start);
        for (let i = start; i < end; i++) {
            line[i - start] = [values[2 * i], values[(2 * i) + 1]];
        }

        return line;
    });
    return lines.length > 0 ? [{ type: 'Feature', id: track * idsPerTrack, properties, geometry: { type: 'MultiLineString', coordinates: lines } }] : [];
}

function bboxOf(geometry) {
    const box = [Infinity, Infinity, -Infinity, -Infinity];
    const walk = (c) => {
        if (typeof c[0] === 'number') {
            box[0] = Math.min(box[0], c[0]);
            box[1] = Math.min(box[1], c[1]);
            box[2] = Math.max(box[2], c[0]);
            box[3] = Math.max(box[3], c[1]);
        } else {
            c.forEach(walk);
        }
    };
    walk(geometry.coordinates);
    return box;
}

const kinds = ['field', 'area', 'line', 'guidance', 'point'];

// Moves the focus to the map in `container`, whose keys then move and zoom it; false if there is no map yet.
export function focus(container) {
    const canvas = container.querySelector('.maplibregl-canvas');
    canvas?.focus();
    return canvas !== null && document.activeElement === canvas;
}

// How pale the tracks of a task's other TimeLogs are, as in the legend (MapView.razor.css).
const otherOpacity = 0.6;

// Creates the map in `container`, showing `bounds` ([west, south, east, north]). `dotnet` receives Choose(address) when
// a partfield is clicked; Inspect(latitude, longitude) when the map is clicked while a grid is shown, which returns what
// the cell there holds, '' for a click that reads nothing and chooses nothing, or null for one that is not on the grid;
// DescribeCell(row, column) for the cell under the pointer; DescribePosition(index) for
// the position of the chosen track under it while a value colours it; CellClosed() when the tip of a clicked cell is closed;
// BasemapFailed() when the background cannot be loaded; FullscreenChanged(full) when the map's frame fills the screen or
// leaves it; ChooseTimeLog(id) when the track of another TimeLog is clicked; and Dismiss() when a click finds nothing. `popup`, which the page shows for a clicked partfield, is kept
// beside the point clicked; `tip` shows what a grid cell holds, by the pointer or where a cell was clicked, and off
// the grid names the partfield pointed at.
// `container.dataset.drawn` is 'true' once the partfields are drawn on the current background,
// and `container.dataset.selected` names the marked partfield, `container.dataset.mask` the partfield outside which the
// grid is shaded ('' for none), `container.dataset.linked` the partfield outlined for a row or link pointed at
// elsewhere on the page or for its field pointed at here ('' for none), `container.dataset.grid` the rows and columns
// of the grid shown ('' for none), `container.dataset.pointedCell` and `container.dataset.pinnedCell` the cells
// outlined as pointed at and clicked, as 'row,column' ('' for none),
// `container.dataset.related` the partfields related to the scope, separated by spaces (absent without a scope),
// `container.dataset.others` the ids of the other TimeLogs' tracks shown, separated by spaces,
// `container.dataset.value` whether a value colours the tracks ('' if not),
// `container.dataset.track` the number of positions of the track shown ('' for none), `container.dataset.moment` the
// position of the track marked for a moment pointed at ('' for none), `container.dataset.kept` whether what the map
// keeps in view while its size changes is in view, `container.dataset.zoom` the zoom level.
export async function create(container, legend, popup, tip, geoJson, bounds, dotnet) {
    const maplibregl = await load();
    let data = JSON.parse(geoJson);
    let selected = null;
    let withBasemap = basemap.isOn();
    let styleLoaded = false;
    // On a phone it would cover much of the map; the user opens it.
    if (matchMedia('(width < 40rem)').matches) {
        legend.open = false;
    }

    let palette = colours(container, legend);
    let disposed = false;
    // The grid shown, if any: { colours (one byte per cell, row by row from the south), rows, columns, bounds, url }.
    let grid = null;
    // A grid to bring into view once the style has loaded.
    let revealGrid = false;
    // The track shown, if any: { coordinates, parts, codes, bounds, … }; and whether to bring it into view once the style has loaded.
    let track = null;
    let revealTrack = false;
    const collection = (features) => ({ type: 'FeatureCollection', features });
    const chosenData = () => collection(trackFeatures(0, {}, track.coordinates, track.parts, track.codes));
    // Whether a value colours the tracks (TrackColours): the chosen one is then twice as wide as the others, which keep
    // their full colours, as a paler one would stand for another value.
    let coloured = false;
    // The tracks of the task's other TimeLogs, by id: { title, coordinates, parts, codes, bounds }, drawn below the
    // chosen one's.
    const others = new Map();
    const addedOthers = new Set();
    // The one pointed at, drawn as strongly as the chosen one's; null for none. A feature state, as the lines need not
    // be laid out anew for it.
    let pointedOther = null;
    // Whether the user moved the map since a track was last brought into view: the others then leave the view alone.
    let moved = false;
    const otherFeatures = (id) => {
        const { title, coordinates, parts, codes } = others.get(id);
        return trackFeatures(id, { id, title }, coordinates, parts, codes);
    };
    const otherData = () => collection([...others.keys()].flatMap(otherFeatures));
    const featureIds = (id) => Array.from({ length: idsPerTrack }, (_, code) => (id * idsPerTrack) + code);
    // How the tracks are drawn, by layer. A track without the value is drawn as a plain one.
    const trackStyle = () => {
        const pointed = (yes, no) => ['case', ['boolean', ['feature-state', 'pointed'], false], yes, no];
        const colour = ['match', ['get', 'code'], ...palette.values.flatMap((value, i) => [i + 1, value]), palette.track];
        return coloured
            ? { 'track-casing': { 'line-width': 7 }, track: { 'line-color': colour, 'line-width': 5 }, 'track-other-casing': { 'line-width': pointed(6, 4.5) }, 'track-other': { 'line-color': colour, 'line-width': pointed(4, 2.5), 'line-opacity': 1 } }
            : { 'track-casing': { 'line-width': 4.5 }, track: { 'line-color': palette.track, 'line-width': 2.5 }, 'track-other-casing': { 'line-width': 4 }, 'track-other': { 'line-color': palette.track, 'line-width': 2, 'line-opacity': pointed(1, otherOpacity) } };
    };
    // Flat ends between the colours of a track, so that none reaches over the next.
    const trackLayout = () => ({ 'line-join': 'round', 'line-cap': coloured ? 'butt' : 'round' });
    // Another TimeLog's track at a point of the map, unless the chosen one's or a line or point of a partfield lies there.
    // On a grid, whose cells are clicked too, only right on the line.
    const otherAt = (point) => {
        const reach = grid ? 1 : 4;
        const hit = others.size > 0 && point ? at([[point.x - reach, point.y - reach], [point.x + reach, point.y + reach]], ['point', 'guidance', 'line', 'area', 'track', 'track-other'])[0] : null;
        return hit?.layer.id === 'track-other' ? hit.properties : null;
    };
    const pointOther = (id) => {
        if (id !== pointedOther) {
            if (map.getSource('track-other')) {
                map.removeFeatureState({ source: 'track-other' });
                if (id !== null) {
                    for (const feature of featureIds(id)) {
                        map.setFeatureState({ source: 'track-other', id: feature }, { pointed: true });
                    }
                }
            }

            pointedOther = id;
        }
    };
    // Widens the view to the other tracks near the chosen one's, unless the user has moved the map. One that would make
    // the view span more than `farthest` metres is left out, e.g. the drive to the next field: the field would be tiny.
    // [assumption: a span chosen for the map, larger than most fields]
    const farthest = 5000;
    const showAllTracks = (duration) => {
        const metresPerDegree = 111_195;
        let box = track?.bounds;
        for (const { bounds: other } of others.values()) {
            const wider = box ? [Math.min(box[0], other[0]), Math.min(box[1], other[1]), Math.max(box[2], other[2]), Math.max(box[3], other[3])] : other;
            const width = (wider[2] - wider[0]) * Math.cos(wider[1] * Math.PI / 180);
            if (!box || Math.max(width, wider[3] - wider[1]) * metresPerDegree <= farthest) {
                box = wider;
            }
        }

        // Without a track of the chosen TimeLog, nothing was brought into view yet.
        if (box && (!moved || !track)) {
            showBounds(box, duration);
        }
    };
    let revealOthers = false;
    // The page may have moved on, e.g. to another set; nothing is left to tell.
    const tell = (method, ...args) => dotnet.invokeMethodAsync(method, ...args).catch(() => { });

    // While a grid is shown, the partfields are outlines only, so that the cells show their legend's colours.
    const fillOpacity = (opacity) => (grid ? 0 : opacity);
    // While a partfield is marked, the others are dimmed, so that the map is about what is chosen.
    const otherFill = () => fillOpacity(selected ? 0.12 : 0.35);
    const otherOutline = () => (selected ? 0.45 : 1);
    const nameOrder = () => ['case', ['==', ['get', 'address'], selected ?? ''], 0, 1];
    // The addresses of the partfields related to the element the page is narrowed to, or null without one: what any
    // partfield has, its boundary, lines and points, is dimmed further outside them.
    let related = null;
    // A match looks the address up, where a search of the list would take long with thousands of partfields; it needs
    // at least one label.
    const scoped = (inside, outside) => {
        if (!related) {
            return inside;
        }

        return related.length > 0 ? ['match', ['coalesce', ['get', 'address'], ''], related, inside, outside] : outside;
    };
    const fieldFill = () => scoped(otherFill(), fillOpacity(0.05));
    const fieldOutline = () => scoped(otherOutline(), 0.2);
    const featureOpacity = () => scoped(1, 0.3);
    // The partfield of a row or link pointed at or focused elsewhere on the page, outlined here; null for none.
    let linked = null;
    const linkedFilter = () => ['all', ['==', ['get', 'kind'], 'field'], ['==', ['get', 'address'], linked ?? '']];
    const gridSource = () => {
        const [west, south, east, north] = grid.bounds;
        grid.url ??= gridImage(grid, gridColours(legend));
        return { type: 'image', url: grid.url, coordinates: [[west, north], [east, north], [east, south], [west, south]] };
    };
    // Slightly see-through, so that the background map shows where the cells lie.
    const gridLayer = { id: 'grid', type: 'raster', source: 'grid', paint: { 'raster-resampling': 'nearest', 'raster-fade-duration': 0, 'raster-opacity': 0.85 } };
    // The marked partfield, as drawn.
    const markedField = () => (selected && data.features.find((f) => f.properties.kind === 'field' && f.properties.address === selected)) || null;
    // Outside the marked partfield, and in its holes, the grid is shaded: those cells are not the field's. The shade is
    // the rectangle of the grid, and of the field where it reaches beyond, with the field's rings cut out and its holes
    // laid back in.
    const maskData = () => {
        const field = grid && markedField();
        if (!field) {
            return null;
        }

        const [fieldWest, fieldSouth, fieldEast, fieldNorth] = bboxOf(field.geometry);
        const [gridWest, gridSouth, gridEast, gridNorth] = grid.bounds;
        const west = Math.min(fieldWest, gridWest);
        const south = Math.min(fieldSouth, gridSouth);
        const east = Math.max(fieldEast, gridEast);
        const north = Math.max(fieldNorth, gridNorth);
        const outer = [[west, south], [east, south], [east, north], [west, north], [west, south]];
        const polygons = field.geometry.type === 'Polygon' ? [field.geometry.coordinates] : field.geometry.coordinates;
        const holes = polygons.flatMap((polygon) => polygon.slice(1)).map((ring) => [ring]);
        return { type: 'Feature', properties: {}, geometry: { type: 'MultiPolygon', coordinates: [[outer, ...polygons.map((polygon) => polygon[0])], ...holes] } };
    };
    // Above the grid, below the marked partfield's outline.
    const updateMask = () => {
        const mask = maskData();
        container.dataset.mask = mask ? selected : '';
        if (!styleLoaded) {
            return;
        }

        if (map.getLayer('grid-mask')) {
            map.removeLayer('grid-mask');
        }

        if (map.getSource('grid-mask')) {
            map.removeSource('grid-mask');
        }

        if (mask) {
            map.addSource('grid-mask', { type: 'geojson', data: mask });
            map.addLayer({ id: 'grid-mask', type: 'fill', source: 'grid-mask', paint: { 'fill-color': palette.background, 'fill-opacity': 0.7 } }, 'field-selected');
        }
    };
    // Above the partfields and the grid, below their lines and points; a border in the background's colour keeps it
    // readable on cells of a similar colour.
    const addTrack = () => {
        const drawn = trackStyle();
        map.addSource('track', { type: 'geojson', data: chosenData() });
        map.addLayer({ id: 'track-casing', type: 'line', source: 'track', layout: { 'line-join': 'round', 'line-cap': 'round' }, paint: { 'line-color': palette.background, ...drawn['track-casing'] } }, 'line-casing');
        map.addLayer({ id: 'track', type: 'line', source: 'track', layout: trackLayout(), paint: drawn.track }, 'line-casing');
        // The moment pointed at in the charts or on the track, above everything else.
        map.addSource('track-moment', { type: 'geojson', data: momentData() });
        map.addLayer({ id: 'track-moment', type: 'circle', source: 'track-moment', paint: { 'circle-color': palette.track, 'circle-radius': 6, 'circle-stroke-color': palette.background, 'circle-stroke-width': 2 } });
    };
    // The track and the TimeLog's charts point at the same moment: pointing at one marks it on the other. The charts
    // and the map tell each other through an event on the document, `timelog-time`, with the time in the charts' terms
    // (milliseconds since 1970, the TimeLog's time read as UTC) or null, and who pointed.
    let moment = -1;
    const momentData = () => ({
        type: 'FeatureCollection',
        features: track && moment >= 0
            ? [{ type: 'Feature', properties: {}, geometry: { type: 'Point', coordinates: [track.coordinates[2 * moment], track.coordinates[(2 * moment) + 1]] } }]
            : [],
    });
    const showMoment = (index) => {
        if (index === moment) {
            return;
        }

        moment = index;
        container.dataset.moment = index >= 0 ? String(index) : '';
        map.getSource('track-moment')?.setData(momentData());
    };
    // The track's times, and its positions in the order they were recorded: a TimeLog's clock may step back, so the
    // order of the records need not be the order in time.
    const withTimes = (shown, times) => {
        const order = Uint32Array.from(times.keys()).sort((a, b) => times[a] - times[b]);
        const starts = new Set(shown.parts);
        return { ...shown, times, order, starts };
    };
    // Where the machine was at a time: the last kept position recorded at or before it, as the positions in between lie
    // closer to it than the track's spacing, e.g. through a stop. Past the end of a part, or before the first position,
    // only within half a minute, as the position was lost or the machine not yet started [assumption: a span chosen for
    // the map, longer than a few missed records].
    const positionAt = (time) => {
        const { times, order, starts } = track;
        let low = 0;
        let high = order.length;
        while (low < high) {
            const middle = (low + high) >> 1;
            if (times[order[middle]] <= time) {
                low = middle + 1;
            } else {
                high = middle;
            }
        }

        if (low === 0) {
            return order.length > 0 && times[order[0]] - time <= 30_000 ? order[0] : -1;
        }

        const index = order[low - 1];
        // The next position in time follows in the same part: the machine was on its way between the two.
        const within = low < order.length && order[low] === index + 1 && !starts.has(index + 1);
        return within || time - times[index] <= 30_000 ? index : -1;
    };
    // The kept position nearest to a point on the map, as the map's projection measures it.
    const positionNear = (lngLat) => {
        const scale = Math.cos(lngLat.lat * Math.PI / 180);
        const values = track.coordinates;
        let best = -1;
        let bestDistance = Infinity;
        for (let i = 0; i < values.length / 2; i++) {
            const east = (values[2 * i] - lngLat.lng) * scale;
            const north = values[(2 * i) + 1] - lngLat.lat;
            const distance = (east * east) + (north * north);
            if (distance < bestDistance) {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    };
    const tellMoment = (time) => document.dispatchEvent(new CustomEvent('timelog-time', { detail: { time, from: 'map' } }));
    const onChartsMoment = (event) => {
        if (event.detail.from !== 'map' && track) {
            showMoment(event.detail.time === null ? -1 : positionAt(event.detail.time));
        }
    };
    document.addEventListener('timelog-time', onChartsMoment);
    let onTrack = false;
    const pointTrack = (point, lngLat) => {
        const hit = Boolean(track && lngLat) && at([[point.x - 4, point.y - 4], [point.x + 4, point.y + 4]], ['track']).length > 0;
        if (hit) {
            const index = positionNear(lngLat);
            showMoment(index);
            tellMoment(track.times[index]);
        } else if (onTrack) {
            showMoment(-1);
            tellMoment(null);
        }

        onTrack = hit;
        return hit ? moment : -1;
    };
    const removeTrack = () => {
        for (const id of ['track-moment', 'track', 'track-casing']) {
            if (map.getLayer(id)) {
                map.removeLayer(id);
            }
        }

        for (const id of ['track-moment', 'track']) {
            if (map.getSource(id)) {
                map.removeSource(id);
            }
        }
    };
    const overlay = () => ({
        sources: { fields: { type: 'geojson', data }, 'track-other': { type: 'geojson', data: otherData() } },
        layers: [
            { id: 'field-fill', type: 'fill', source: 'fields', filter: ['==', ['get', 'kind'], 'field'], paint: { 'fill-color': palette.field, 'fill-opacity': fieldFill() } },
            { id: 'field-selected', type: 'fill', source: 'fields', filter: ['all', ['==', ['get', 'kind'], 'field'], ['==', ['get', 'address'], selected ?? '']], paint: { 'fill-color': palette.field, 'fill-opacity': fillOpacity(0.55) } },
            { id: 'field-outline', type: 'line', source: 'fields', filter: ['==', ['get', 'kind'], 'field'], paint: { 'line-color': palette.field, 'line-width': 1.5, 'line-opacity': fieldOutline() } },
            { id: 'field-linked', type: 'line', source: 'fields', filter: linkedFilter(), paint: { 'line-color': palette.outline, 'line-width': 3, 'line-dasharray': [2, 1] } },
            // The marked partfield's outline, with a border in the background's colour that keeps it apart from the
            // cells and fields of any colour below it.
            { id: 'field-selected-casing', type: 'line', source: 'fields', filter: ['all', ['==', ['get', 'kind'], 'field'], ['==', ['get', 'address'], selected ?? '']], paint: { 'line-color': palette.background, 'line-width': 7 } },
            { id: 'field-selected-outline', type: 'line', source: 'fields', filter: ['all', ['==', ['get', 'kind'], 'field'], ['==', ['get', 'address'], selected ?? '']], paint: { 'line-color': palette.selected, 'line-width': 3 } },
            { id: 'area', type: 'line', source: 'fields', filter: ['==', ['get', 'kind'], 'area'], paint: { 'line-color': palette.area, 'line-width': 1.5, 'line-dasharray': [2, 1.5], 'line-opacity': featureOpacity() } },
            // Above the partfields and the grid; the chosen TimeLog's track is added above them.
            { id: 'track-other-casing', type: 'line', source: 'track-other', layout: { 'line-join': 'round', 'line-cap': 'round' }, paint: { 'line-color': palette.background, ...trackStyle()['track-other-casing'] } },
            { id: 'track-other', type: 'line', source: 'track-other', layout: trackLayout(), paint: trackStyle()['track-other'] },
            // A border in the background's colour keeps lines readable on cells of a similar colour.
            { id: 'line-casing', type: 'line', source: 'fields', filter: ['in', ['get', 'kind'], ['literal', ['line', 'guidance']]], paint: { 'line-color': palette.background, 'line-width': 4 } },
            { id: 'line', type: 'line', source: 'fields', filter: ['==', ['get', 'kind'], 'line'], paint: { 'line-color': palette.line, 'line-width': 2, 'line-opacity': featureOpacity() } },
            { id: 'guidance', type: 'line', source: 'fields', filter: ['==', ['get', 'kind'], 'guidance'], paint: { 'line-color': palette.guidance, 'line-width': 2, 'line-dasharray': [4, 2], 'line-opacity': featureOpacity() } },
            { id: 'point', type: 'circle', source: 'fields', filter: ['==', ['get', 'kind'], 'point'], paint: { 'circle-color': palette.point, 'circle-radius': 4, 'circle-stroke-color': palette.outline, 'circle-stroke-width': 1, 'circle-opacity': featureOpacity(), 'circle-stroke-opacity': featureOpacity() } },
            // Where names would overlap, MapLibre leaves some out: the marked partfield's goes first, at least within
            // its tile of the map.
            { id: 'field-name', type: 'symbol', source: 'fields', filter: ['==', ['get', 'kind'], 'field'], layout: { 'text-field': ['get', 'title'], 'text-font': ['Inter'], 'text-size': 12, 'text-max-width': 8, 'symbol-sort-key': nameOrder() }, paint: { 'text-color': palette.outline, 'text-halo-color': palette.background, 'text-halo-width': 1.5, 'text-opacity': featureOpacity() } },
        ],
    });

    // The background. The partfields are added above it once it has loaded: a style that failed to load cannot be
    // carried over to the next (MapLibre's transformStyle reads it).
    const style = () => {
        credit.hidden = !withBasemap;
        return withBasemap
            ? styleUrls[isDark() ? 'dark' : 'light']
            : { version: 8, sources: {}, layers: [{ id: 'background', type: 'background', paint: { 'background-color': palette.background } }] };
    };
    // The credit the background maps ask for, short and in the page's style (OpenMapTiles and OpenStreetMap ask for a
    // visible credit with a link in a corner of the map): shown while they are on, as MapLibre's own would be.
    const credit = document.createElement('span');
    credit.className = 'map-credit';
    credit.innerHTML = '© <a href="https://www.openmaptiles.org/" target="_blank" rel="noopener">OpenMapTiles</a> '
        + '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a>';
    const applyStyle = () => {
        if (disposed) {
            return;
        }

        styleLoaded = false;
        container.dataset.drawn = 'false';
        palette = colours(container, legend);
        map.setStyle(style(), { diff: false });
    };

    container.dataset.drawn = 'false';
    const map = new maplibregl.Map({
        container,
        style: style(),
        bounds: [[bounds[0], bounds[1]], [bounds[2], bounds[3]]],
        fitBoundsOptions: { padding: 32, maxZoom: 18 },
        attributionControl: false,
        // The canvas is a region; the section around it is already called "Map".
        locale: { 'Map.Title': 'Interactive map' },
        dragRotate: false,
        pitchWithRotate: false,
        touchPitch: false,
    });
    map.touchZoomRotate.disableRotation();
    map.keyboard.disableRotation();
    // The page draws its own buttons to zoom, fit and fill the screen over the map, and the legend at the bottom left.
    // The scale and the credit as one line at the bottom right, on one backing: MapLibre's scale, which keeps its bar's
    // length up to date, placed in the line by its own control methods.
    const scale = new maplibregl.ScaleControl({ unit: 'metric' });
    const strip = document.createElement('div');
    strip.className = 'maplibregl-ctrl map-strip';
    map.addControl({
        onAdd: (added) => {
            strip.append(scale.onAdd(added), credit);
            return strip;
        },
        onRemove: () => {
            scale.onRemove();
            strip.remove();
        },
    }, 'bottom-right');

    // The frame around the map, with the page's buttons and legend, fills the screen as one.
    const frame = container.closest('.map-frame') ?? container;
    const onFullscreen = () => tell('FullscreenChanged', document.fullscreenElement === frame);
    document.addEventListener('fullscreenchange', onFullscreen);
    map.on('style.load', () => {
        styleLoaded = true;
        // Added to each style as it loads, also to OpenFreeMap's, which are given by address; its own fonts stay.
        map.setFontFaces({ ...map.getStyle()['font-faces'], ...fontFaces });
        const own = overlay();
        for (const [id, source] of Object.entries(own.sources)) {
            map.addSource(id, source);
        }

        for (const layer of own.layers) {
            map.addLayer(layer);
        }

        if (grid) {
            grid.url = null;
            map.addSource('grid', gridSource());
            map.addLayer(gridLayer, 'field-selected');
            addCells();
            if (revealGrid) {
                revealGrid = false;
                showGrid(0);
            }
        }

        updateMask();

        if (track) {
            addTrack();
            if (revealTrack) {
                revealTrack = false;
                showBounds(track.bounds, 0);
            }
        }

        if (revealOthers) {
            revealOthers = false;
            showAllTracks(0);
        }

        map.once('idle', () => { container.dataset.drawn = 'true'; });
    });
    // The background could not be loaded, e.g. without a connection: show the partfields on a plain one.
    // The switch waits until MapLibre has finished with the style that failed.
    map.on('error', (event) => {
        if (withBasemap && !styleLoaded) {
            withBasemap = false;
            setTimeout(applyStyle);
            tell('BasemapFailed', String(event.error?.message ?? event.error ?? ''));
        }
    });

    // The features under a position, of the given layers; while the style changes, some may be missing.
    const at = (where, layers) => {
        const present = layers.filter((id) => map.getLayer(id));
        return present.length > 0 ? map.queryRenderedFeatures(where, { layers: present }) : [];
    };

    // A click on the track of another TimeLog chooses that TimeLog. A click on a cell of the grid shows what the cell holds, and the chosen task stays chosen. Elsewhere, a click
    // chooses the partfield under it: a point or line near the click first, then the area it lies in.
    map.on('click', async (event) => {
        const other = otherAt(event.point);
        if (other) {
            closeTip(true);
            tell('ChooseTimeLog', other.id);
            return;
        }

        // The page asks the library which cell the position lies in, so that a click on a cell edge picks the cell the
        // library would.
        if (grid) {
            const clicked = grid;
            const cell = await dotnet.invokeMethodAsync('Inspect', event.lngLat.lat, event.lngLat.lng).catch(() => null);
            // Another grid, or none, may be shown meanwhile: the answer was about the last one.
            if (disposed || grid !== clicked) {
                return;
            }

            if (cell !== null) {
                if (cell) {
                    pinned = event.lngLat;
                    showTip(cell, pinned);
                    updateCells();
                }

                return;
            }
        }

        closeTip(true);

        const near = [[event.point.x - 4, event.point.y - 4], [event.point.x + 4, event.point.y + 4]];
        const hit = at(near, ['point', 'guidance', 'line', 'area'])[0] ?? at(event.point, ['field-fill'])[0];
        const address = hit?.properties?.address;
        if (address) {
            anchor = event.lngLat;
            placePopup();
            tell('Choose', address);
        } else {
            anchor = null;
            tell('Dismiss');
        }
    });
    // The zoom level, for tests: the canvas does not say how near it shows the partfields.
    const showZoom = () => { container.dataset.zoom = map.getZoom().toFixed(2); };
    map.on('load', showZoom);
    map.on('moveend', showZoom);
    // The tip of a cell: by the pointer while it points at the grid, or pinned where a cell was clicked, until Escape or
    // another click. Its text comes from the page, which describes cells as the library reads them; the pointer's cell
    // is only worked out here to ask once per cell.
    let pinned = null;
    let hovered = null;
    let tipAt = null;
    const placeTip = () => {
        if (!tipAt || tip.hidden) {
            return;
        }

        const point = map.project(tipAt);
        const width = container.clientWidth;
        const height = container.clientHeight;
        const gap = 12;
        const left = Math.max(4, Math.min(point.x + gap, width - tip.offsetWidth - 4));
        const below = point.y + gap;
        const top = below + tip.offsetHeight <= height - 4 ? below : point.y - tip.offsetHeight - gap;
        tip.style.left = `${left}px`;
        tip.style.top = `${Math.max(4, top)}px`;
        tip.style.visibility = point.x >= 0 && point.y >= 0 && point.x <= width && point.y <= height ? '' : 'hidden';
    };
    const showTip = (text, at) => {
        if (tip.textContent !== text) {
            tip.textContent = text;
        }

        tip.hidden = false;
        tip.classList.toggle('map-tip-pinned', Boolean(pinned));
        tipAt = at;
        placeTip();
    };
    const hideTip = () => {
        tip.hidden = true;
        tipAt = null;
    };
    // `forget`: whether the page, which still reads the cell clicked, is to forget it; a new grid forgets it anyway.
    const closeTip = (forget) => {
        const was = pinned;
        pinned = null;
        hovered = null;
        hideTip();
        updateCells();
        if (was && forget) {
            dotnet.invokeMethodAsync('CellClosed').catch(() => { });
        }
    };
    const cellAt = (lngLat) => {
        const [west, south, east, north] = grid.bounds;
        const row = Math.floor(((lngLat.lat - south) / (north - south)) * grid.rows);
        const column = Math.floor(((lngLat.lng - west) / (east - west)) * grid.columns);
        return row >= 0 && column >= 0 && row < grid.rows && column < grid.columns ? `${row},${column}` : null;
    };
    // Two cells are outlined: thinly the one pointed at, strongly the one clicked while its tip is pinned. The grid is
    // one image, one pixel per cell, which cannot mark a cell itself. A border in the background's colour keeps each readable on cells
    // of any colour. Above the grid and its shade, below the partfields' outlines.
    let pointedCell = null;
    const pinnedCell = () => (grid && pinned ? cellAt(pinned) : null);
    const cellRing = (cell) => {
        const [row, column] = cell.split(',').map(Number);
        const [west, south, east, north] = grid.bounds;
        const height = (north - south) / grid.rows;
        const width = (east - west) / grid.columns;
        const cellSouth = south + (row * height);
        const cellWest = west + (column * width);
        const cellNorth = cellSouth + height;
        const cellEast = cellWest + width;
        return { type: 'Polygon', coordinates: [[[cellWest, cellSouth], [cellEast, cellSouth], [cellEast, cellNorth], [cellWest, cellNorth], [cellWest, cellSouth]]] };
    };
    const cellData = () => ({
        type: 'FeatureCollection',
        features: [[pointedCell, false], [pinnedCell(), true]]
            .filter(([cell]) => grid && cell)
            .map(([cell, clicked]) => ({ type: 'Feature', properties: { clicked }, geometry: cellRing(cell) })),
    });
    const updateCells = () => {
        container.dataset.pointedCell = pointedCell ?? '';
        container.dataset.pinnedCell = pinnedCell() ?? '';
        map.getSource('grid-cells')?.setData(cellData());
    };
    const addCells = () => {
        for (const id of ['grid-cell', 'grid-cell-casing']) {
            if (map.getLayer(id)) {
                map.removeLayer(id);
            }
        }

        if (map.getSource('grid-cells')) {
            map.removeSource('grid-cells');
        }

        if (grid) {
            const width = ['case', ['get', 'clicked'], 2.5, 1.25];
            map.addSource('grid-cells', { type: 'geojson', data: cellData() });
            map.addLayer({ id: 'grid-cell-casing', type: 'line', source: 'grid-cells', paint: { 'line-color': palette.background, 'line-width': ['+', width, 2] } }, 'field-outline');
            map.addLayer({ id: 'grid-cell', type: 'line', source: 'grid-cells', paint: { 'line-color': palette.outline, 'line-width': width } }, 'field-outline');
        }
    };
    const pointCell = (lngLat) => {
        const cell = grid && lngLat ? cellAt(lngLat) : null;
        if (cell !== pointedCell) {
            pointedCell = cell;
            updateCells();
        }
    };
    // On the track of another TimeLog (`other`, its feature's properties), the tip names that one, by its start.
    // Off the grid's rectangle, the tip names the partfield pointed at (`field`, its feature's properties), which its
    // label may not show where names would overlap; a name dismissed with Escape stays hidden while the pointer stays
    // on that partfield.
    let namedField = null;
    let dismissedName = null;
    // On the chosen track while a value colours it, the tip says what the value is at `position`.
    const hover = async (lngLat, field, other, position) => {
        if (pinned) {
            return;
        }

        const cell = coloured && position >= 0 ? `track ${position}` : grid && lngLat && !other ? cellAt(lngLat) : null;
        if (!cell) {
            const named = other ?? field;
            hovered = null;
            namedField = other ? `track ${other.id}` : field?.address ?? null;
            if (namedField !== dismissedName) {
                dismissedName = null;
            }

            if (named && lngLat && namedField !== dismissedName) {
                showTip(named.title, lngLat);
            } else {
                hideTip();
            }

            return;
        }

        if (cell === hovered) {
            tipAt = lngLat;
            placeTip();
            return;
        }

        // Not the last cell's text by this one, until this one's arrives.
        hovered = cell;
        hideTip();
        const text = await (coloured && position >= 0
            ? dotnet.invokeMethodAsync('DescribePosition', position)
            : dotnet.invokeMethodAsync('DescribeCell', ...cell.split(',').map(Number))).catch(() => null);
        // The pointer may have moved on meanwhile, or a cell been clicked.
        if (!disposed && !pinned && hovered === cell && text) {
            showTip(text, lngLat);
        }
    };
    map.on('move', placeTip);

    // The popup stays beside the point clicked as the map moves, inside the frame; it is hidden while the point is out
    // of view. The page shows and hides it: a popup just shown is placed when its size changes from nothing, before it
    // is painted (the ResizeObserver); one shown already moves at once to the next partfield clicked.
    let anchor = null;
    const placePopup = () => {
        if (!anchor || !popup || popup.hidden) {
            return;
        }

        const point = map.project(anchor);
        const width = container.clientWidth;
        const height = container.clientHeight;
        const gap = 8;
        const inView = point.x >= 0 && point.y >= 0 && point.x <= width && point.y <= height;
        const left = Math.max(gap, Math.min(point.x + gap, width - popup.offsetWidth - gap));
        const above = point.y - popup.offsetHeight - gap;
        const top = above >= gap ? above : Math.min(point.y + gap, height - popup.offsetHeight - gap);
        popup.style.left = `${left}px`;
        popup.style.top = `${Math.max(gap, top)}px`;
        popup.style.visibility = inView ? '' : 'hidden';
    };
    map.on('move', placePopup);
    // Escape on the map closes the popup first; without one, it leaves the map for the view tabs (shortcuts.js).
    map.getCanvas().addEventListener('keydown', (event) => {
        if (event.key === 'Escape' && pinned) {
            event.preventDefault();
            closeTip(true);
        } else if (event.key === 'Escape' && popup && !popup.hidden) {
            event.preventDefault();
            anchor = null;
            tell('Dismiss');
        } else if (event.key === 'Escape' && !tip.hidden) {
            // The tip by the pointer goes until the pointer reaches another cell or partfield.
            event.preventDefault();
            dismissedName = namedField;
            hideTip();
        }
    });
    const popupSize = popup ? new ResizeObserver(placePopup) : null;
    popupSize?.observe(popup);

    // A tap also sends a mouse move, and nothing when the finger lifts: only a mouse or pen outlines what it points at.
    let touching = false;
    const onPointer = (event) => { touching = event.pointerType === 'touch'; };
    map.getCanvas().addEventListener('pointerdown', onPointer);
    map.getCanvas().addEventListener('pointermove', onPointer);
    map.on('mousemove', (event) => {
        const field = at(event.point, ['field-fill'])[0]?.properties;
        const other = otherAt(event.point);
        map.getCanvas().style.cursor = field || other ? 'pointer' : '';
        pointOther(touching ? null : other?.id ?? null);
        markRow(field?.address ?? null);
        // Outlined as when its row is pointed at, so that pointing at either marks both.
        link(touching ? null : field?.address ?? null);
        const position = pointTrack(event.point, event.lngLat);
        hover(event.lngLat, field ?? null, other, position);
        pointCell(touching || other || (coloured && position >= 0) ? null : event.lngLat);
    });
    map.on('mouseout', () => {
        markRow(null);
        link(null);
        hover(null, null, null, -1);
        pointOther(null);
        pointCell(null);
        pointTrack(null, null);
    });

    // Pointing at, or focusing, a partfield or task elsewhere on the page (data-map-field) outlines its field here;
    // pointing at a field here outlines it the same way and marks its row in the navigator (data-map-row).
    // A tap fires pointerover too, and nothing when the finger lifts: only a mouse or pen points.
    const link = (address) => {
        if (address !== linked) {
            linked = address;
            container.dataset.linked = linked ?? '';
            if (map.getLayer('field-linked')) {
                map.setFilter('field-linked', linkedFilter());
            }
        }
    };
    const fromPage = (event) => {
        if (event.pointerType === 'touch') {
            return;
        }

        link(event.target.closest?.('[data-map-field]')?.dataset.mapField ?? null);
    };
    document.addEventListener('pointerover', fromPage);
    document.addEventListener('focusin', fromPage);
    // Marked anew on each move: the navigator may have drawn its rows again meanwhile, e.g. after a click chose one.
    const markRow = (address) => {
        for (const row of document.querySelectorAll('.map-pointed')) {
            row.classList.remove('map-pointed');
        }

        if (address) {
            for (const row of document.querySelectorAll(`[data-map-row="${CSS.escape(address)}"]`)) {
                row.classList.add('map-pointed');
            }
        }
    };

    // The colour scheme can change while the map is shown.
    // The system's scheme matters only while the page follows it.
    const media = matchMedia('(prefers-color-scheme: dark)');
    const onSystemScheme = () => {
        if (!document.documentElement.dataset.theme) {
            applyStyle();
        }
    };
    media.addEventListener('change', onSystemScheme);
    const observer = new MutationObserver(() => applyStyle());
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });

    // The area kept in view while the map's size changes, e.g. when the TimeLog's dock appears below it: what the map
    // was last moved to, by the user or to bring something into view, as { bounds: [west, south, east, north], padding }.
    // The map moves again only if that area no longer fits, so that a smaller map shows the same area, zoomed out.
    let target = { bounds, padding: 32 };
    const viewTarget = () => {
        const view = map.getBounds();
        return { bounds: [view.getWest(), view.getSouth(), view.getEast(), view.getNorth()], padding: 0 };
    };
    const inView = ([west, south, east, north], padding) => {
        const northWest = map.project([west, north]);
        const southEast = map.project([east, south]);
        return northWest.x >= padding && northWest.y >= padding
            && southEast.x <= container.clientWidth - padding && southEast.y <= container.clientHeight - padding;
    };
    // Within a pixel, as a fit lands on the padding.
    const kept = () => inView(target.bounds, target.padding - 1);
    let refit = 0;
    let size = null;
    // Whether the map had no size, e.g. in a hidden view: the view MapLibre chose then fits nothing, so the area is fitted
    // anew, even where it is in view.
    let hidden = false;
    const keep = () => {
        // Hidden again meanwhile: the observer calls again once the map has a size.
        if (disposed || container.clientWidth === 0 || container.clientHeight === 0) {
            return;
        }

        // A move under way was planned for the size before: decide once it has ended.
        if (map.isMoving()) {
            map.once('moveend', keep);
        } else if (hidden || !kept()) {
            hidden = false;
            const [west, south, east, north] = target.bounds;
            map.fitBounds([[west, south], [east, north]], { padding: target.padding, maxZoom: 18, duration: reducedMotion() ? 0 : 300 }, { refitting: true });
        }
    };
    const resized = new ResizeObserver(() => {
        const now = `${container.clientWidth}x${container.clientHeight}`;
        if (container.clientWidth === 0 || container.clientHeight === 0) {
            // Nothing to fit until the map has a size again.
            hidden = true;
            clearTimeout(refit);
            container.dataset.kept = '';
        } else if (size !== null && now !== size) {
            container.dataset.kept = '';
            // Once the size settles, e.g. after the dock or the separator has moved, and after MapLibre has resized.
            clearTimeout(refit);
            refit = setTimeout(keep, 150);
        }

        size = now;
    });
    resized.observe(container);
    // Any other move sets the area to keep. The refit does not, so that the area stays the same while the dock opens and
    // closes; nor does MapLibre's own resize, which ends as a move carrying the observer's entries.
    map.on('moveend', (event) => {
        if (!event.refitting && !event.revealing && !(event[0] instanceof ResizeObserverEntry)) {
            target = viewTarget();
            moved = true;
        }
    });
    // Whether the area kept is in view, once the map is still, for tests; '' from a change of size until then, and
    // while the map has had no size since it was last fitted.
    map.on('idle', () => {
        container.dataset.kept = hidden ? '' : String(kept());
    });

    // Moves the map to bounds ([west, south, east, north]) when they are not fully in view.
    const showBounds = ([west, south, east, north], duration, padding = 32) => {
        const view = map.getBounds();
        if (!view.contains([west, south]) || !view.contains([east, north])) {
            // What is being brought into view is kept, also while the map moves there.
            target = { bounds: [west, south, east, north], padding };
            map.fitBounds([[west, south], [east, north]], { padding, maxZoom: 18, duration }, { revealing: true });
        }
    };
    // A grid is brought into view by the partfield it belongs to, which may be much smaller than its rectangle.
    const showGrid = (duration) => {
        const field = markedField();
        showBounds(field ? bboxOf(field.geometry) : grid.bounds, duration);
    };

    const highlight = () => {
        container.dataset.selected = selected ?? '';
        if (map.getLayer('field-fill')) {
            map.setPaintProperty('field-fill', 'fill-opacity', fieldFill());
            map.setPaintProperty('field-outline', 'line-opacity', fieldOutline());
            map.setLayoutProperty('field-name', 'symbol-sort-key', nameOrder());
            for (const id of ['area', 'line', 'guidance']) {
                map.setPaintProperty(id, 'line-opacity', featureOpacity());
            }

            map.setPaintProperty('point', 'circle-opacity', featureOpacity());
            map.setPaintProperty('point', 'circle-stroke-opacity', featureOpacity());
            map.setPaintProperty('field-name', 'text-opacity', featureOpacity());
        }

        for (const id of ['field-selected', 'field-selected-casing', 'field-selected-outline']) {
            if (map.getLayer(id)) {
                map.setFilter(id, ['all', ['==', ['get', 'kind'], 'field'], ['==', ['get', 'address'], selected ?? '']]);
            }
        }

        updateMask();
    };

    return {
        // The partfields: of a new revision, shown in full (`newBounds`); of the same set read again, e.g. after a
        // rename, with the view kept (`newBounds` null).
        setData(json, newBounds) {
            data = JSON.parse(json);
            map.getSource('fields')?.setData(data);
            // Another set or revision: the addresses outlined and marked were of the last one.
            if (newBounds) {
                linked = null;
                container.dataset.linked = '';
                if (map.getLayer('field-linked')) {
                    map.setFilter('field-linked', linkedFilter());
                }

                markRow(null);
            }

            updateMask();
            if (newBounds) {
                target = { bounds: newBounds, padding: 32 };
                map.fitBounds([[newBounds[0], newBounds[1]], [newBounds[2], newBounds[3]]], { padding: 32, maxZoom: 18, duration: 0 }, { revealing: true });
            }
        },
        // Marks the chosen partfield, or none. If `reveal`, also moves the map to it when it is not fully in view.
        select(address, reveal) {
            selected = address || null;
            highlight();
            const feature = markedField();
            if (reveal && feature) {
                showBounds(bboxOf(feature.geometry), reducedMotion() ? 0 : 400, 48);
            }
        },
        // Dims what lies outside the partfields at `addresses`, those related to the element the page is narrowed to, or
        // nothing for null. If `fit`, also shows all of them, if they have anything to show.
        scope(addresses, fit) {
            related = addresses;
            if (related) {
                container.dataset.related = related.join(' ');
            } else {
                delete container.dataset.related;
            }

            highlight();
            if (fit && related) {
                const inside = new Set(related);
                const boxes = data.features.filter((f) => inside.has(f.properties.address)).map((f) => bboxOf(f.geometry));
                if (boxes.length > 0) {
                    const box = [Math.min(...boxes.map((b) => b[0])), Math.min(...boxes.map((b) => b[1])), Math.max(...boxes.map((b) => b[2])), Math.max(...boxes.map((b) => b[3]))];
                    target = { bounds: box, padding: 32 };
                    map.fitBounds([[box[0], box[1]], [box[2], box[3]]], { padding: 32, maxZoom: 18, duration: reducedMotion() ? 0 : 400 }, { revealing: true });
                }
            }
        },
        // Shows a grid, or none for null: `colours` has one byte per cell, row by row from the south, the index of the
        // cell's colour in the legend's grid keys; `bounds` is [west, south, east, north]. If `reveal`, also moves the
        // map to the grid when it is not fully in view.
        setGrid(colours, rows, columns, gridBounds, reveal) {
            if (colours && (rows > largestSide || columns > largestSide)) {
                throw new Error(`The grid has more than ${largestSide} rows or columns, more than the map can draw.`);
            }

            grid = colours ? { colours, rows, columns, bounds: gridBounds, url: null } : null;
            container.dataset.grid = grid ? `${rows}x${columns}` : '';
            // Another grid, or none: a cell read or pointed at on the last one is gone, also while a style loads.
            pointedCell = null;
            closeTip(false);
            if (!styleLoaded) {
                // Added with the rest once the style has loaded.
                revealGrid = Boolean(grid && reveal);
                return;
            }

            if (map.getLayer('grid')) {
                map.removeLayer('grid');
            }

            if (map.getSource('grid')) {
                map.removeSource('grid');
            }

            if (grid) {
                map.addSource('grid', gridSource());
                map.addLayer(gridLayer, 'field-selected');
            }

            addCells();
            updateMask();
            container.dataset.drawn = 'false';
            map.once('idle', () => { container.dataset.drawn = 'true'; });
            map.setPaintProperty('field-fill', 'fill-opacity', fieldFill());
            map.setPaintProperty('field-selected', 'fill-opacity', fillOpacity(0.55));
            if (grid && reveal) {
                showGrid(reducedMotion() ? 0 : 400);
            }
        },
        // Shows a track, or none for null: `bytes` holds the `values` of trackFeatures as little-endian 64-bit floating-point
        // numbers, for `parts` see there; `trackBounds` is [west, south, east, north]. If `reveal`, also moves the map to the
        // track when it is not fully in view.
        // `times` holds when each position was recorded, as such numbers too.
        setTrack(bytes, parts, times, trackBounds, reveal) {
            // Copied, as a Float64Array needs an offset that is a multiple of 8.
            const coordinates = bytes ? new Float64Array(bytes.slice().buffer) : null;
            track = bytes ? withTimes({ bounds: trackBounds, coordinates, parts, codes: null }, new Float64Array(times.slice().buffer)) : null;
            moved &&= !(track && reveal);
            moment = -1;
            container.dataset.moment = '';
            // A moment pointed at on the last track is gone from the charts too.
            if (onTrack) {
                onTrack = false;
                tellMoment(null);
            }
            container.dataset.track = track ? String(bytes.length / 16) : '';
            if (!styleLoaded) {
                revealTrack = Boolean(track && reveal);
                return;
            }

            removeTrack();
            if (track) {
                addTrack();
                container.dataset.drawn = 'false';
                map.once('idle', () => { container.dataset.drawn = 'true'; });
                if (reveal) {
                    showBounds(track.bounds, reducedMotion() ? 0 : 400);
                }
            }
        },
        // Adds the track of another of the task's TimeLogs, drawn once `showOthers` is called: see setTrack; `title` names
        // it in the tip.
        addOther(id, title, bytes, parts, trackBounds) {
            others.set(id, { title, coordinates: new Float64Array(bytes.slice().buffer), parts, codes: null, bounds: trackBounds });
            addedOthers.add(id);
        },
        // Shows the added tracks with these ids and removes the others. If `reveal`, also widens the view to
        // those near the chosen one's, unless the user has moved the map since that was brought into view.
        showOthers(ids, reveal) {
            const removed = [...others.keys()].filter((known) => !ids.includes(known));
            for (const id of removed) {
                others.delete(id);
            }

            const added = [...addedOthers].filter((id) => others.has(id));
            addedOthers.clear();

            container.dataset.others = ids.join(' ');
            if (!styleLoaded) {
                revealOthers = reveal;
                return;
            }

            // Only what changed, so that the others are not sent to MapLibre's worker again.
            map.getSource('track-other')?.updateData({ remove: [...removed, ...added].flatMap(featureIds), add: added.flatMap(otherFeatures) });
            container.dataset.drawn = 'false';
            map.once('idle', () => { container.dataset.drawn = 'true'; });
            if (reveal) {
                showAllTracks(reducedMotion() ? 0 : 400);
            }
        },
        // Colours the tracks shown by a value, or, if not `on`, draws them plain: `codes` has one byte for each position of
        // the chosen one (see trackFeatures), `otherCodes` the same for each of those with `ids`.
        colour(on, codes, ids, otherCodes) {
            coloured = on;
            container.dataset.value = on ? 'true' : '';
            if (track) {
                track.codes = codes?.slice() ?? null;
            }

            for (const [id, other] of others) {
                other.codes = otherCodes?.[ids.indexOf(id)]?.slice() ?? null;
            }

            // The tip of the last value is gone.
            if (!pinned) {
                hovered = null;
                hideTip();
            }

            if (!styleLoaded) {
                return;
            }

            if (track) {
                map.getSource('track')?.setData(chosenData());
            }

            map.getSource('track-other')?.setData(otherData());
            for (const [layer, paint] of Object.entries(trackStyle())) {
                if (map.getLayer(layer)) {
                    Object.entries(paint).forEach(([name, value]) => map.setPaintProperty(layer, name, value));
                    if (!layer.endsWith('casing')) {
                        map.setLayoutProperty(layer, 'line-cap', trackLayout()['line-cap']);
                    }
                }
            }

            container.dataset.drawn = 'false';
            map.once('idle', () => { container.dataset.drawn = 'true'; });
        },
        setBasemap(on) {
            withBasemap = on;
            applyStyle();
        },
        zoomIn() {
            map.zoomIn({ duration: reducedMotion() ? 0 : 250 });
        },
        zoomOut() {
            map.zoomOut({ duration: reducedMotion() ? 0 : 250 });
        },
        // Shows all of `bounds`, [west, south, east, north].
        fit([west, south, east, north]) {
            map.fitBounds([[west, south], [east, north]], { padding: 32, maxZoom: 18, duration: reducedMotion() ? 0 : 400 });
        },
        // Whether the browser lets the page fill the screen with an element; e.g. Safari on the iPhone does not.
        canFillScreen() {
            return Boolean(document.fullscreenEnabled && frame.requestFullscreen);
        },
        async fillScreen() {
            if (document.fullscreenElement === frame) {
                await document.exitFullscreen();
            } else {
                await frame.requestFullscreen();
            }
        },
        dispose() {
            disposed = true;
            document.removeEventListener('fullscreenchange', onFullscreen);
            document.removeEventListener('pointerover', fromPage);
            document.removeEventListener('timelog-time', onChartsMoment);
            if (onTrack) {
                tellMoment(null);
            }
            document.removeEventListener('focusin', fromPage);
            markRow(null);
            popupSize?.disconnect();
            resized.disconnect();
            clearTimeout(refit);
            media.removeEventListener('change', onSystemScheme);
            observer.disconnect();
            map.remove();
        },
    };
}
