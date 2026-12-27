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

const escape = (text) => String(text).replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);

// The tip of a time step: its time, with the offset of the TimeLog's clock if known, e.g. "UTC+2", and the least and
// the most value recorded in it, one value if they are the same.
function tip(points, { decimals, unit, offset }) {
    const values = points.map((point) => point.value[1]).filter((value) => value !== null && value !== undefined);
    const time = `<div>${escape(points[0]?.axisValueLabel ?? '')}${offset ? ` ${escape(offset)}` : ''}</div>`;
    if (values.length === 0) {
        return `${time}<div>Nothing recorded</div>`;
    }

    const least = Math.min(...values);
    const most = Math.max(...values);
    const text = (value) => `<strong>${escape(format(value, decimals, unit))}</strong>`;
    return format(least, decimals, unit) === format(most, decimals, unit)
        ? `${time}<div>${text(least)}</div>`
        : `${time}<div>Least ${text(least)}</div><div>Most ${text(most)}</div>`;
}

// Where the tip of a chart goes: beside the pointer, inside the part of the chart in view, as the element that scrolls
// the charts cuts off the rest. Where that part is lower than the tip, some of the tip stays hidden.
function beside([x, y], [width, height], element) {
    const gap = 16;
    const chart = element.getBoundingClientRect();
    const view = element.closest('.timelog-body').getBoundingClientRect();
    const top = Math.max(0, view.top - chart.top);
    const bottom = Math.min(chart.height, view.bottom - chart.top);
    const left = x + gap + width <= chart.width ? x + gap : x - gap - width;
    return [Math.max(0, left), Math.max(top, Math.min(y + gap, bottom - height))];
}

// The options of one chart, drawn in `element`. `start` is the first record's time as written, in milliseconds since
// 1970 read as UTC, so that the charts show times as written; `step` is the length of a time step in milliseconds.
function options(element, series, start, step, buckets, colours, zoom) {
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
            confine: true,
            position: (point, _params, _tip, _rect, size) => beside(point, size.contentSize, element),
            formatter: (points) => tip(points, series),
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
        dataZoom: [{ type: 'inside', zoomOnMouseWheel: 'ctrl', moveOnMouseWheel: false, moveOnMouseMove: true, start: zoom.from, end: zoom.to }],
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

// ECharts stops every turn of the wheel over a chart, also one that does not zoom, so that the list would not scroll:
// it gets only those with Ctrl.
function scrollWithoutCtrl(event) {
    if (!event.ctrlKey) {
        event.stopPropagation();
    }
}

const shown = new Map();
// Counts the calls of render, so that one overtaken while ECharts loads draws nothing.
let renders = 0;
// The part of the time zoomed into, in percent: kept while the charts of the same TimeLog change, e.g. one is pinned.
let zoomed = null;

// Draws a chart in each `[data-chart]` element of `list`, from `series` in the same order: { values, unit, decimals,
// offset }.
export async function render(list, start, step, buckets, series) {
    const call = ++renders;
    const echarts = await load();
    if (call !== renders || !list.isConnected) {
        return;
    }

    disposeAll();
    if (zoomed?.start !== start || zoomed.step !== step || zoomed.buckets !== buckets) {
        zoomed = { start, step, buckets, from: 0, to: 100 };
    }

    const zoom = zoomed;
    // Each chart with the series its element names.
    const charts = [...list.querySelectorAll('[data-chart]')]
        .map((element) => ({ element, data: series[Number(element.dataset.chart)] }))
        .filter(({ data }) => data)
        .map(({ element, data }) => {
            const chart = echarts.init(element, null, { renderer: 'canvas' });
            chart.group = 'timelog';
            // The same function each time: drawn again, the element does not get it twice.
            element.addEventListener('wheel', scrollWithoutCtrl, { capture: true, passive: true });
            return { chart, element, data };
        });
    const draw = () => {
        const colours = palette(list);
        for (const { chart, element, data } of charts) {
            chart.setOption(options(element, data, start, step, buckets, colours, zoom), { notMerge: true });
        }
    };
    draw();
    echarts.connect('timelog');

    // For the tests, as the other data attributes.
    const sayZoom = () => { list.dataset.zoom = `${Math.round(zoom.from)} ${Math.round(zoom.to)}`; };
    // The moment pointed at in a chart is marked on the map's track, and the one pointed at on the track is shown here
    // (map.js): an event on the document, `timelog-time`, with the time in milliseconds or null, and who pointed.
    let fromMap = false;
    const tell = (time) => document.dispatchEvent(new CustomEvent('timelog-time', { detail: { time, from: 'charts' } }));
    for (const { chart } of charts) {
        chart.on('updateAxisPointer', (event) => {
            if (!fromMap) {
                tell(event.axesInfo?.[0]?.value ?? null);
            }
        });
        chart.on('globalout', () => tell(null));
        chart.on('datazoom', (event) => {
            const { start: from, end: to } = event.batch?.[0] ?? event;
            Object.assign(zoom, { from, to });
            sayZoom();
        });
    }

    const onMapMoment = (event) => {
        if (event.detail.from !== 'map' || charts.length === 0) {
            return;
        }

        const { time } = event.detail;
        fromMap = true;
        try {
            if (time === null) {
                // The tip, and the line across the charts at its time.
                charts.forEach(({ chart }) => {
                    chart.dispatchAction({ type: 'hideTip' });
                    chart.dispatchAction({ type: 'updateAxisPointer', currTrigger: 'leave' });
                });
                delete list.dataset.moment;
            } else {
                // At the time's place on the first chart, also where its step holds no value; the connected charts
                // follow. Outside the part zoomed into, there is no tip.
                const { chart } = charts[0];
                chart.dispatchAction({ type: 'showTip', x: chart.convertToPixel({ xAxisIndex: 0 }, time), y: chart.getHeight() / 2 });
                list.dataset.moment = String(Math.floor((time - start) / step));
            }
        } finally {
            fromMap = false;
        }
    };
    document.addEventListener('timelog-time', onMapMoment);

    const resize = new ResizeObserver(() => charts.forEach(({ chart }) => chart.resize()));
    resize.observe(list);
    // The colour scheme can change while the charts are shown.
    const observer = new MutationObserver(draw);
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    const media = matchMedia('(prefers-color-scheme: dark)');
    media.addEventListener('change', draw);
    sayZoom();
    list.dataset.drawn = String(charts.length);
    shown.set(list, () => {
        document.removeEventListener('timelog-time', onMapMoment);
        tell(null);
        resize.disconnect();
        observer.disconnect();
        media.removeEventListener('change', draw);
        charts.forEach(({ chart }) => chart.dispose());
        delete list.dataset.drawn;
        delete list.dataset.zoom;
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
