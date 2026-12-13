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

// Lets the pointer drag the separator above the Properties of the details pane: their height follows it as a share
// of the pane, and the component is told the share when the pointer is released. The keys are the component's own.
// A click without a drag steps through the preset heights, so that a pointer that cannot drag can change it too.
export function dragSeparator(pane, component, least, most, presets) {
    pane.addEventListener('pointerdown', event => {
        const separator = event.target instanceof Element ? event.target.closest('.properties-separator') : null;
        const properties = pane.querySelector('.properties');
        if (!separator || !properties || event.button !== 0) {
            return;
        }

        // No text selection while dragging; the separator still takes the focus, for its keys.
        event.preventDefault();
        separator.focus();
        separator.setPointerCapture(event.pointerId);
        const startY = event.clientY;
        let share = null;
        const move = moved => {
            if (share === null && Math.abs(moved.clientY - startY) < 3) {
                return;
            }

            const box = pane.getBoundingClientRect();
            share = Math.round(Math.min(most, Math.max(least, (box.bottom - moved.clientY) / box.height * 100)));
            properties.style.setProperty('--properties-height', `${share}%`);
            separator.setAttribute('aria-valuenow', share);
            separator.setAttribute('aria-valuetext', `${share} % of the pane`);
        };
        const end = ended => {
            separator.removeEventListener('pointermove', move);
            separator.removeEventListener('pointerup', end);
            separator.removeEventListener('pointercancel', end);
            if (share === null && ended.type === 'pointerup') {
                const now = Number(separator.getAttribute('aria-valuenow'));
                share = presets.find(p => p > now) ?? presets[0];
            }

            if (share !== null) {
                component.invokeMethodAsync('SetPropertiesHeight', share).catch(() => {
                    // The component is gone: nothing to keep.
                });
            }
        };
        separator.addEventListener('pointermove', move);
        separator.addEventListener('pointerup', end);
        separator.addEventListener('pointercancel', end);
    });
}

// Scrolls the first element the selector finds within the container into view, e.g. a marked value.
export function reveal(container, selector) {
    container.querySelector(selector)?.scrollIntoView({ block: 'nearest' });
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
