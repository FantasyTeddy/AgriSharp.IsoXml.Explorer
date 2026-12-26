// The workspace's single-key shortcuts. They can be switched off (WCAG 2.1.4); the choice is kept in this browser's
// local storage only, and if storage is switched off it lasts until the page is closed.
const key = 'isoxml-explorer.shortcuts';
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

// The page that handles the keys while a set is open, so while the workspace shows: it receives Shortcut(key) with the
// key pressed.
let page = null;

export function listen(dotnet) {
    page = dotnet;
}

export function stop() {
    page = null;
}

// The keys, lower case: 1 to 5 for the views, m for the map, / for the search, ? for the list of shortcuts.
const keys = new Set(['1', '2', '3', '4', '5', 'm', '/', '?']);

// The keys a tree leaves to the shortcuts while they are on: it moves to a name typed by its letters only.
const treeLeaves = new Set(['1', '2', '3', '4', '5', '/', '?']);

// Typing in a field uses the keys itself, and so does a tree, except those it leaves; a checkbox, radio button or
// button does not.
function typing(target, pressed) {
    if (!(target instanceof Element)) {
        return false;
    }

    if (target.isContentEditable || target.matches('textarea, select')) {
        return true;
    }

    if (target.closest('[role="tree"]')) {
        return !treeLeaves.has(pressed);
    }

    return target.matches('input')
        && !['checkbox', 'radio', 'button', 'submit', 'reset', 'file', 'range', 'color'].includes(target.type);
}

addEventListener('keydown', event => {
    // A key held down shows the view once.
    if (event.defaultPrevented || event.isComposing || event.repeat) {
        return;
    }

    // Escape leaves the map, whose arrow keys move it, for the view tabs. Not a single-key shortcut: always on.
    if (event.key === 'Escape' && event.target instanceof Element && event.target.matches('.maplibregl-canvas')) {
        // Or for the View menu's button, where the window is too narrow for the tabs.
        const tab = [document.querySelector('[role="tab"][aria-selected="true"]'), document.getElementById('view-menu-button')]
            .find(element => element && element.getClientRects().length > 0);
        if (tab) {
            event.preventDefault();
            tab.focus();
        }
        return;
    }

    // Keys by what they type; digits and ? with Shift where a layout needs it. A letter that is not Latin, e.g. on a
    // Cyrillic layout, counts as M on M's key.
    const typed = event.key.length === 1 ? event.key.toLowerCase() : null;
    const pressed = typed !== null && event.code === 'KeyM' && /^\p{L}$/u.test(typed) && !/^[a-z]$/.test(typed)
        ? 'm'
        : typed;
    if (page === null || !document.querySelector('.workspace')
        || event.ctrlKey || event.altKey || event.metaKey || !keys.has(pressed) || !isOn()
        || typing(event.target, pressed) || document.querySelector('dialog[open]')
        || (event.target instanceof Element && event.target.closest('[role="menu"]'))) {
        return;
    }

    event.preventDefault();
    page.invokeMethodAsync('Shortcut', pressed).catch(() => {
        // The page is gone, e.g. while the app reloads: nothing to do.
    });
});
