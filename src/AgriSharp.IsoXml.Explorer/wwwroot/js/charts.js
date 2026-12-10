// The charts of a TimeLog's values, drawn with Apache ECharts from the series .NET reduced (TimeLogSeries): two values
// per time step, the least and the most. ECharts is loaded from this site the first time charts are shown, as a classic
// script (its common build sets window.echarts). The charts of a list zoom and move together.

let library = null;

function load() {
    library ??= new Promise((resolve, reject) => {
        const script = document.createElement('script');
        script.src = new URL('../lib/echarts/echarts.common.min.js', import.meta.url).href;
        script.onload = () => resolve(window.echarts);
        script.onerror = () => reject(new Error('The chart library could not be loaded.'));
        document.head.appendChild(script);
    });
    // A failed load, e.g. without a connection, is tried again for the next charts.
    library.catch(() => { library = null; });
    return library;
}

// The colours of the page, which follow its colour scheme: resolved by the browser, as the style sheet writes some with
// light-dark(), which a canvas does not read.
function palette(list) {
    const probe = document.createElement('span');
    probe.hidden = true;
    list.appendChild(probe);
    const resolve = (name) => {
        probe.style.color = `var(${name})`;
        return getComputedStyle(probe).color;
    };
    const colours = { muted: resolve('--text-muted'), border: resolve('--border'), line: resolve('--map-track') };
    probe.remove();
    return colours;
}

function format(value, decimals, unit) {
    if (value === null || value === undefined) {
        return '–';
    }

    return value.toFixed(Math.min(decimals, 15)) + (unit ? ` ${unit}` : '');
}

// The options of one chart. `start` is the first record's time as written, in milliseconds since 1970 read as UTC, so
// that the charts show times as written; `step` is the length of a time step in milliseconds.
function options(series, start, step, buckets, colours) {
    const data = new Array(series.values.length);
    for (let i = 0; i < series.values.length; i++) {
        // Both values of a step at its middle: a vertical stroke from the least to the most.
        data[i] = [start + (Math.floor(i / 2) * step) + (step / 2), series.values[i]];
    }

    const axis = { lineStyle: { color: colours.border } };
    return {
        animation: false,
        useUTC: true,
        grid: { left: 64, right: 16, top: 12, bottom: 28 },
        tooltip: {
            trigger: 'axis',
            valueFormatter: (value) => format(value, series.decimals, series.unit),
        },
        xAxis: {
            type: 'time',
            min: start,
            max: start + (buckets * step),
            axisLine: axis,
            axisLabel: { color: colours.muted, hideOverlap: true },
            splitLine: { show: false },
        },
        yAxis: {
            type: 'value',
            scale: true,
            axisLine: axis,
            axisLabel: { color: colours.muted, formatter: (value) => format(value, series.decimals, null) },
            splitLine: { lineStyle: { color: colours.border } },
        },
        // On a long page, the mouse wheel scrolls; Ctrl and the wheel zoom.
        dataZoom: [{ type: 'inside', zoomOnMouseWheel: 'ctrl', moveOnMouseWheel: false, moveOnMouseMove: true }],
        series: [{
            type: 'line',
            data,
            showSymbol: false,
            connectNulls: false,
            lineStyle: { width: 1.5, color: colours.line },
            itemStyle: { color: colours.line },
        }],
    };
}

const shown = new Map();
// Counts the calls of render, so that one overtaken while ECharts loads draws nothing.
let renders = 0;

// Draws a chart in each `[data-chart]` element of `list`, from `series` in the same order: { values, unit, decimals }.
export async function render(list, start, step, buckets, series) {
    const call = ++renders;
    const echarts = await load();
    if (call !== renders || !list.isConnected) {
        return;
    }

    disposeAll();
    // Each chart with the series its element names.
    const charts = [...list.querySelectorAll('[data-chart]')]
        .map((element) => ({ element, data: series[Number(element.dataset.chart)] }))
        .filter(({ data }) => data)
        .map(({ element, data }) => {
            const chart = echarts.init(element, null, { renderer: 'canvas' });
            chart.group = 'timelog';
            return { chart, data };
        });
    const draw = () => {
        const colours = palette(list);
        for (const { chart, data } of charts) {
            chart.setOption(options(data, start, step, buckets, colours), { notMerge: true });
        }
    };
    draw();
    echarts.connect('timelog');

    const resize = new ResizeObserver(() => charts.forEach(({ chart }) => chart.resize()));
    resize.observe(list);
    // The colour scheme can change while the charts are shown.
    const observer = new MutationObserver(draw);
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    const media = matchMedia('(prefers-color-scheme: dark)');
    media.addEventListener('change', draw);
    list.dataset.drawn = String(charts.length);
    shown.set(list, () => {
        resize.disconnect();
        observer.disconnect();
        media.removeEventListener('change', draw);
        charts.forEach(({ chart }) => chart.dispose());
        delete list.dataset.drawn;
    });
}

// Removes all charts drawn, and stops a render still waiting for ECharts.
export function disposeAll() {
    renders++;
    for (const dispose of shown.values()) {
        dispose();
    }

    shown.clear();
}
