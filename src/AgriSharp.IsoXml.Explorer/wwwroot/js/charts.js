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

// The time as written, e.g. "14:11:20", with the date where the TimeLog goes over more than a day.
function clock(time, dated) {
    const text = new Date(time).toISOString();
    return `${dated ? `${text.slice(0, 10)} ` : ''}${text.slice(11, 19)}`;
}

// The room around the lines of a chart: below, for the times, if it has them.
const margins = { left: 64, right: 16, top: 10 };
const below = (series) => (series.times ? 28 : 8);

// What marks the moment pointed at in a chart, hidden until there is one.
function markIn(element) {
    const add = (parent, name) => {
        const child = document.createElement('div');
        child.className = name;
        parent.appendChild(child);
        return child;
    };
    const box = add(element, 'timelog-moment');
    box.hidden = true;
    const line = add(box, 'timelog-moment-line');
    const time = add(box, 'timelog-moment-text');
    time.dataset.time = '';
    const value = add(box, 'timelog-moment-text');
    value.dataset.now = '';
    return { box, line, time, value };
}

// A value as .NET writes it in the heading (ValueScale.Number): halves go to the even digit.
function write(value, decimals) {
    if (decimals > 9) {
        return value.toFixed(Math.min(decimals, 15));
    }

    const scaled = value * (10 ** decimals);
    const below = Math.floor(scaled);
    const rounded = scaled - below === 0.5 ? below + (below % 2 === 0 ? 0 : 1) : Math.round(scaled);
    return (rounded / (10 ** decimals)).toFixed(decimals);
}

// Three numbers for the axis of values, at the bottom, in the middle and at the top, as round as the values between
// `least` and `most` allow; and how many decimals they need.
function axisOf(least, most, decimals) {
    if (least === most) {
        const unit = 10 ** -Math.min(decimals, 15);
        return { min: least - unit, max: least + unit, interval: unit, decimals };
    }

    const half = (most - least) / 2;
    for (let power = Math.floor(Math.log10(half)); ; power++) {
        for (const digit of [1, 2, 2.5, 4, 5]) {
            const interval = digit * (10 ** power);
            const min = Math.floor((least / interval) + 1e-9) * interval;
            if (interval >= half * (1 - 1e-9) && min + (2 * interval) >= most - (interval * 1e-9)) {
                return { min, max: min + (2 * interval), interval, decimals: Math.max(0, -power + (digit === 2.5 ? 1 : 0)) };
            }
        }
    }
}

// The axis of values for the part of the time zoomed into; null if it holds none.
function valueAxis({ values, decimals }, buckets, zoom) {
    let least = Infinity;
    let most = -Infinity;
    const last = Math.min(buckets, Math.ceil(zoom.to / 100 * buckets));
    for (let i = 2 * Math.floor(zoom.from / 100 * buckets); i < 2 * last; i++) {
        const value = values[i];
        if (value !== null && value !== undefined) {
            least = Math.min(least, value);
            most = Math.max(most, value);
        }
    }

    if (least > most) {
        return null;
    }

    const axis = axisOf(least, most, decimals);
    return { min: axis.min, max: axis.max, interval: axis.interval, axisLabel: { formatter: (value) => value.toFixed(Math.min(axis.decimals, 15)) } };
}

// The options of one chart. `start` is the first record's time as written, in milliseconds since
// 1970 read as UTC, so that the charts show times as written; `step` is the length of a time step in milliseconds.
function options(series, start, step, buckets, colours, zoom) {
    const data = new Array(series.values.length);
    for (let i = 0; i < series.values.length; i++) {
        // Both values of a step at its middle: a vertical stroke from the least to the most.
        data[i] = [start + (Math.floor(i / 2) * step) + (step / 2), series.values[i]];
    }

    const axis = { lineStyle: { color: colours.border } };
    const values = valueAxis(series, buckets, zoom);
    return {
        animation: false,
        useUTC: true,
        grid: { ...margins, bottom: below(series) },
        // Only the dots on the curves at the moment pointed at: `say` draws the rest, in all charts.
        tooltip: { trigger: 'axis', showContent: false, axisPointer: { type: 'none' } },
        xAxis: {
            type: 'time',
            min: start,
            max: start + (buckets * step),
            axisLine: axis,
            axisLabel: { show: series.times, color: colours.muted, hideOverlap: true },
            splitLine: { show: false },
        },
        yAxis: {
            type: 'value',
            axisLine: axis,
            axisLabel: { color: colours.muted, ...values?.axisLabel },
            min: values?.min,
            max: values?.max,
            interval: values?.interval,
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

// Draws a chart in each `[data-chart]` element of `list`, from `series` in the same order: { values, decimals,
// unit, times }, the last whether it shows the times below; null for a value without a chart.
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
            return { chart, element, data, mark: markIn(element) };
        });
    const draw = () => {
        const colours = palette(list);
        for (const { chart, data } of charts) {
            chart.setOption(options(data, start, step, buckets, colours, zoom), { notMerge: true });
        }
    };
    draw();
    echarts.connect('timelog');

    // For the tests, as the other data attributes.
    const sayZoom = () => { list.dataset.zoom = `${Math.round(zoom.from)} ${Math.round(zoom.to)}`; };
    // The moment pointed at in a chart is marked on the map's track, and the one pointed at on the track is shown here
    // (map.js): an event on the document, `timelog-time`, with the time in milliseconds or null, and who pointed.
    let fromMap = false;
    // Marks a moment in all charts, also where nothing is recorded: a line, the value beside it, or the least and the
    // most in its step, and the time below the charts that have the times; null for none.
    const dated = clock(start, true).slice(0, 10) !== clock(start + (buckets * step), true).slice(0, 10);
    let moment = null;
    const say = (time) => {
        moment = time;
        for (const { chart, mark, data } of charts) {
            const at = time === null ? -1 : Math.floor((time - start) / step);
            const x = at >= 0 && at < buckets ? chart.convertToPixel({ xAxisIndex: 0 }, time) : -1;
            const right = chart.getWidth() - margins.right;
            const bottom = chart.getHeight() - below(data);
            mark.box.hidden = x < margins.left - 1 || x > right + 1;
            if (mark.box.hidden) {
                continue;
            }

            Object.assign(mark.line.style, { left: `${x}px`, top: `${margins.top}px`, height: `${bottom - margins.top}px` });
            mark.time.hidden = !data.times;
            if (data.times) {
                mark.time.textContent = clock(time, dated);
                const half = mark.time.offsetWidth / 2;
                mark.time.style.left = `${Math.min(Math.max(x, half), chart.getWidth() - half) - half}px`;
                mark.time.style.top = `${bottom + 4}px`;
            }

            const [least, most] = [data.values[2 * at], data.values[(2 * at) + 1]];
            mark.value.hidden = least === null || least === undefined;
            if (!mark.value.hidden) {
                const [low, high] = [write(least, data.decimals), write(most, data.decimals)];
                mark.value.textContent = `${low === high ? low : `${low} to ${high}`}${data.unit ? ` ${data.unit}` : ''}`;
                // Right of the line, or left of it where there is no room; above the curve, or below it.
                const [width, height] = [mark.value.offsetWidth, mark.value.offsetHeight];
                const above = chart.convertToPixel({ yAxisIndex: 0 }, most) - height - 6;
                const under = chart.convertToPixel({ yAxisIndex: 0 }, least) + 6;
                mark.value.style.left = `${x + 6 + width <= chart.getWidth() ? x + 6 : Math.max(0, x - 6 - width)}px`;
                mark.value.style.top = `${above >= 0 ? above : Math.min(under, bottom - height)}px`;
            }
        }
    };
    const tell = (time) => document.dispatchEvent(new CustomEvent('timelog-time', { detail: { time, from: 'charts' } }));
    // The chart under the pointer or finger, known before ECharts hears of either.
    let pointed = null;
    const onPointer = (event) => { pointed = event.target.closest?.('[data-chart]') ?? null; };
    list.addEventListener('pointerdown', onPointer, { capture: true });
    list.addEventListener('pointermove', onPointer, { capture: true });
    for (const { chart, element, data } of charts) {
        chart.on('updateAxisPointer', (event) => {
            // The connected charts tell too, and where nothing is recorded they tell of no time.
            if (!fromMap && element === pointed) {
                const time = event.axesInfo?.[0]?.value ?? null;
                say(time);
                tell(time);
            }
        });
        chart.on('globalout', () => {
            say(null);
            tell(null);
        });
        chart.on('datazoom', (event) => {
            const { start: from, end: to } = event.batch?.[0] ?? event;
            Object.assign(zoom, { from, to });
            const axis = valueAxis(data, buckets, zoom);
            if (axis) {
                chart.setOption({ yAxis: axis });
            }

            // The moment is elsewhere now.
            say(moment);
            sayZoom();
        });
    }

    const onMapMoment = (event) => {
        if (event.detail.from !== 'map' || charts.length === 0) {
            return;
        }

        const { time } = event.detail;
        fromMap = true;
        say(time);
        try {
            if (time === null) {
                charts.forEach(({ chart }) => {
                    chart.dispatchAction({ type: 'hideTip' });
                    chart.dispatchAction({ type: 'updateAxisPointer', currTrigger: 'leave' });
                });
                delete list.dataset.moment;
            } else {
                // At the time's place on the first chart, also where its step holds no value; the connected charts
                // follow. Outside the part zoomed into, there is nothing to mark.
                const { chart } = charts[0];
                chart.dispatchAction({ type: 'showTip', x: chart.convertToPixel({ xAxisIndex: 0 }, time), y: chart.getHeight() / 2 });
                list.dataset.moment = String(Math.floor((time - start) / step));
            }
        } finally {
            fromMap = false;
        }
    };
    document.addEventListener('timelog-time', onMapMoment);

    const resize = new ResizeObserver(() => {
        charts.forEach(({ chart }) => chart.resize());
        say(moment);
    });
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
        list.removeEventListener('pointerdown', onPointer, { capture: true });
        list.removeEventListener('pointermove', onPointer, { capture: true });
        say(null);
        tell(null);
        resize.disconnect();
        observer.disconnect();
        media.removeEventListener('change', draw);
        charts.forEach(({ chart }) => chart.dispose());
        delete list.dataset.drawn;
        delete list.dataset.zoom;
        delete list.dataset.moment;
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
