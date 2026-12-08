// The colour scheme the user chose: 'light', 'dark', or 'system' to follow the system setting. It is kept in this
// browser's local storage only. index.html applies it again on the next visit, before the app starts.
const key = 'isoxml-explorer.theme';

export function get() {
    try {
        const theme = localStorage.getItem(key);
        return theme === 'light' || theme === 'dark' ? theme : 'system';
    } catch {
        return 'system';
    }
}

export function set(theme) {
    if (theme === 'light' || theme === 'dark') {
        document.documentElement.dataset.theme = theme;
    } else {
        delete document.documentElement.dataset.theme;
    }

    try {
        if (theme === 'light' || theme === 'dark') {
            localStorage.setItem(key, theme);
        } else {
            localStorage.removeItem(key);
        }
    } catch {
        // Storage can be switched off; the choice then lasts until the page is closed.
    }
}
