// Whether the map loads its background from OpenFreeMap: on unless the user switched it off. Kept in this browser's
// local storage only; if storage is switched off, the choice lasts until the page is closed.
const key = 'isoxml-explorer.basemap';
let chosen = null;

export function isOn() {
    try {
        return localStorage.getItem(key) !== 'off';
    } catch {
        return chosen ?? true;
    }
}

export function set(on) {
    chosen = on;
    try {
        if (on) {
            localStorage.removeItem(key);
        } else {
            localStorage.setItem(key, 'off');
        }
    } catch {
        // Kept in `chosen` instead.
    }
}
