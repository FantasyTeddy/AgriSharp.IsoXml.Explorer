// The homepage's own script: it works before the app has loaded. What the user chooses meanwhile, a file, a folder or
// an example, waits until the app is ready (ready(), called by its StartBridge component), which then reads it as if
// chosen in the app: files are handed to the app's own file inputs.
import * as theme from './theme.js';
import * as basemap from './basemap.js';
// The menus' keys and placement, shared with the workspace.
import './page.js';

let app = null;
let waiting = null;

const note = document.getElementById('home-note');

// The app is ready: what was chosen meanwhile is read now.
export function ready(component) {
    app = component;
    note.textContent = '';
    if (waiting) {
        const chosen = waiting;
        waiting = null;
        start(chosen);
    }
}

// The homepage shows again, as the open set was closed: from its top, with the choices made in the workspace's settings.
// The focus was on a button that has left: it goes to the heading.
export function shown() {
    showTheme();
    showBasemap();
    scrollTo(0, 0);
    document.getElementById('home-title')?.focus();
}

// Something to read: { files, folder } or { example }. The last choice made while the app loads is the one read.
function choose(chosen) {
    note.textContent = '';
    if (app) {
        start(chosen);
        return;
    }

    waiting = chosen;
    note.textContent = typeof WebAssembly === 'undefined'
        ? 'This browser runs no WebAssembly, which the app needs to read files; it may be switched off.'
        : chosen.example
            ? 'Starting … the example opens in a moment.'
            : `Starting … then ${chosen.folder ? 'the folder' : chosen.files[0].name} is read.`;
    // A minute is far longer than the app takes to load, even on a slow connection.
    clearTimeout(slow);
    slow = setTimeout(() => {
        if (!app && waiting) {
            note.textContent = 'The app has not started. Reload the page to try again.';
        }
    }, 60_000);
}

let slow = 0;

function start(chosen) {
    if (chosen.example) {
        app.invokeMethodAsync('TryExample', chosen.example === 'problems').catch(() => {
            // The app is gone; nothing to read.
        });
        return;
    }

    // The app reads the files from its own input, as if they were chosen there.
    const input = document.getElementById(chosen.folder ? 'start-folder' : 'start-file');
    if (!input) {
        return;
    }

    const transfer = new DataTransfer();
    for (const file of chosen.files) {
        transfer.items.add(file);
    }

    input.files = transfer.files;
    input.dispatchEvent(new Event('change', { bubbles: true }));
}

// The file and folder buttons. The input is cleared, so that choosing the same file again reads it again.
for (const [id, folder] of [['home-file', false], ['home-folder', true]]) {
    const input = document.getElementById(id);
    input?.addEventListener('change', () => {
        const files = Array.from(input.files ?? []);
        input.value = '';
        if (files.length > 0) {
            choose({ files, folder });
        }
    });
}

// A file dropped on the drop zone; a dropped folder is not read, as browsers give its files only through the button.
const drop = document.getElementById('drop');
if (drop) {
    drop.addEventListener('dragover', event => {
        event.preventDefault();
        drop.classList.add('drop-over');
    });
    drop.addEventListener('dragleave', event => {
        if (!(event.relatedTarget instanceof Node && drop.contains(event.relatedTarget))) {
            drop.classList.remove('drop-over');
        }
    });
    drop.addEventListener('drop', event => {
        event.preventDefault();
        drop.classList.remove('drop-over');
        const item = event.dataTransfer?.items?.[0];
        if (item?.webkitGetAsEntry?.()?.isDirectory) {
            note.textContent = 'A folder cannot be dropped here: choose it with "Choose a folder".';
            return;
        }

        const files = event.dataTransfer?.files ?? [];
        if (files.length > 1) {
            note.textContent = 'Drop one file at a time; for an export folder, use "Choose a folder".';
        } else if (files.length === 1) {
            choose({ files: [files[0]], folder: false });
        }
    });
}

// Elsewhere on the page a dropped file is not opened by the browser in place of the page.
addEventListener('dragover', event => event.preventDefault());
addEventListener('drop', event => event.preventDefault());

// The examples.
for (const button of document.querySelectorAll('[data-example]')) {
    button.addEventListener('click', () => choose({ example: button.dataset.example }));
}

// The colour scheme menu: the button shows the scheme chosen, the menu checks it.
const themeButton = document.getElementById('theme-button');
function showTheme() {
    const chosen = theme.get();
    for (const item of document.querySelectorAll('[data-theme-choice]')) {
        item.setAttribute('aria-checked', item.dataset.themeChoice === chosen ? 'true' : 'false');
    }

    themeButton?.querySelector('use')?.setAttribute('href', `#i-${chosen === 'light' ? 'sun' : chosen === 'dark' ? 'moon' : 'monitor'}`);
}

for (const item of document.querySelectorAll('[data-theme-choice]')) {
    item.addEventListener('click', () => {
        theme.set(item.dataset.themeChoice);
        showTheme();
    });
}

showTheme();

// The background maps switch, kept as the app keeps it; once the app runs, it is told too.
const basemapSwitch = document.getElementById('home-basemap');
function showBasemap() {
    if (basemapSwitch) {
        basemapSwitch.checked = basemap.isOn();
    }
}

showBasemap();
if (basemapSwitch) {
    basemapSwitch.addEventListener('change', () => {
        basemap.set(basemapSwitch.checked);
        app?.invokeMethodAsync('SetBasemap', basemapSwitch.checked).catch(() => {
            // The app reads the stored choice when it starts.
        });
    });
}

// The homepage works from here on, e.g. for tests that wait for it.
document.documentElement.dataset.home = 'ready';
