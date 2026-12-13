// Moves the focus to an element of the page, e.g. a panel's heading, which also scrolls it into view. Blazor's router
// handles links to a part of the page by scrolling only, which leaves keyboard and screen reader users behind.
// Moves the focus to the element with the ID, or to the one with the second ID if the first is not on the page.
export function focus(id, fallback) {
    (document.getElementById(id) ?? (fallback ? document.getElementById(fallback) : null))?.focus();
}

// Keeps the browser from acting on keys an element handles itself, e.g. the arrow keys of a tree, which would also
// scroll the page. Blazor can only prevent the default of every key or of none.
export function keepKeys(element, keys) {
    element.addEventListener('keydown', event => {
        if (keys.includes(event.key) && !event.ctrlKey && !event.altKey && !event.metaKey) {
            event.preventDefault();
        }
    });
}

// Tells the component when the focus moves out of the element, or the pointer goes down outside it; a focus that
// leaves for no element, e.g. for the browser's file picker, does not count. Returns what stops it.
export function watchLeave(element, component) {
    const leave = () => component.invokeMethodAsync('Leave').catch(() => {
        // The component is gone: nothing to do.
    });
    const focusOut = event => {
        if (event.relatedTarget instanceof Node && !element.contains(event.relatedTarget)) {
            leave();
        }
    };
    const pointerDown = event => {
        if (event.target instanceof Node && !element.contains(event.target)) {
            leave();
        }
    };
    element.addEventListener('focusout', focusOut);
    document.addEventListener('pointerdown', pointerDown);
    return {
        stop() {
            element.removeEventListener('focusout', focusOut);
            document.removeEventListener('pointerdown', pointerDown);
        },
    };
}

// Opens a <dialog> as a modal dialog; Blazor has no way to call showModal() itself.
export function showModal(dialog) {
    if (!dialog.open) {
        if (!dialog.dataset.cancelWatched) {
            dialog.dataset.cancelWatched = 'true';
            // Escape does not close a locked dialog.
            dialog.addEventListener('cancel', event => {
                if (dialog.dataset.locked === 'true') {
                    event.preventDefault();
                }
            });
        }
        dialog.showModal();
    }
}

export function closeModal(dialog) {
    if (dialog.open) {
        dialog.close();
    }
}

// Hands a file made in .NET to the browser as a download.
export async function download(fileName, content) {
    const blob = new Blob([await content.arrayBuffer()]);
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    // Some browsers start the download after click() returns: release the file a moment later.
    setTimeout(() => URL.revokeObjectURL(url), 10000);
}

// Whether the browser asks before the tab is closed or reloaded: while there are changes that no download holds yet.
let keep = false;
addEventListener("beforeunload", event => {
    if (keep) {
        event.preventDefault();
        // Older browsers ask only with a return value; none shows the text.
        event.returnValue = "";
    }
});

export function keepOnLeaving(value) {
    keep = value;
}

// Asks the user to confirm with the browser's own dialog, which every browser makes accessible.
export function ask(question) {
    return confirm(question);
}
