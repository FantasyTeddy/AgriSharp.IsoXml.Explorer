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

// Lets the pointer drag a separator within the element, e.g. the one above the Properties of the details pane: the
// height of the panel the selector finds (the element itself, or one in it) follows it as a share of the panel's
// parent, set as the CSS property, and the component's method is told the share when the pointer is released. The keys
// are the Separator component's own. A click without a drag steps through the preset heights, so that a pointer that
// cannot drag can change it too.
export function dragSeparator(element, panelSelector, property, component, method, least, most, presets) {
    element.addEventListener('pointerdown', event => {
        const separator = event.target instanceof Element ? event.target.closest('.separator') : null;
        const panel = element.matches(panelSelector) ? element : element.querySelector(panelSelector);
        if (!separator || !panel?.parentElement || event.button !== 0) {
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

            const box = panel.parentElement.getBoundingClientRect();
            share = Math.round(Math.min(most, Math.max(least, (box.bottom - moved.clientY) / box.height * 100)));
            panel.style.setProperty(property, `${share}%`);
            separator.setAttribute('aria-valuenow', share);
            // E.g. "40 % of the pane": the same words with the new share.
            separator.setAttribute('aria-valuetext', separator.getAttribute('aria-valuetext').replace(/^\d+/, share));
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
                component.invokeMethodAsync(method, share).catch(() => {
                    // The component is gone: nothing to keep.
                });
            }
        };
        separator.addEventListener('pointermove', move);
        separator.addEventListener('pointerup', end);
        separator.addEventListener('pointercancel', end);
    });
}

const narrowQuery = '(max-width: 62.5rem)';

// Whether the window is narrower than 1000 px, where the navigator and the details are drawers.
export function isNarrow() {
    return matchMedia(narrowQuery).matches;
}

// Tells the page when the window becomes narrower than 1000 px or wider (NarrowChanged), and about an Escape in an
// open drawer that nothing in it uses (EscapeInDrawer); with the focus on nothing, e.g. after a click on text, it
// closes the drawer too. Escape is left to what has the focus when it uses it: a form, which it cancels; an open menu
// or help popover, which it closes. A search field with text is cleared, as browsers do, but in every browser. It is
// looked at before the page's own handlers change any of them.
export function watchNarrow(component) {
    const narrow = matchMedia(narrowQuery);
    const tell = () => component.invokeMethodAsync('NarrowChanged', narrow.matches).catch(() => {
        // The page is gone.
    });
    const escape = event => {
        const drawer = document.querySelector('.workspace[data-drawer] [aria-modal="true"]');
        const target = event.target;
        if (event.key !== 'Escape' || event.defaultPrevented || !drawer
            || !(target instanceof Element) || !(target === document.body || drawer.contains(target))) {
            return;
        }

        if (target.matches('input[type="search"]') && target.value !== '') {
            event.preventDefault();
            target.value = '';
            target.dispatchEvent(new Event('input', { bubbles: true }));
            return;
        }

        const used = target.closest('form') || drawer.querySelector(':popover-open, .icon-menu [aria-expanded="true"]');
        if (!used) {
            component.invokeMethodAsync('EscapeInDrawer').catch(() => {
                // The page is gone.
            });
        }
    };
    narrow.addEventListener('change', tell);
    addEventListener('keydown', escape, true);
    return {
        stop() {
            narrow.removeEventListener('change', tell);
            removeEventListener('keydown', escape, true);
        },
    };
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

// Help popovers (HelpButton) open under their button, moved left near the window's edge, or above it where there is
// no room below; one higher than the window is scrolled within itself. They sit in the top layer, so they do not scroll
// with the pane: scrolling elsewhere, resizing the window or moving the focus elsewhere closes them. They stay invisible
// until placed; without this script the browser shows them in the middle of the window.
document.addEventListener("beforetoggle", event => {
    if (event.target instanceof HTMLElement && event.target.classList.contains("help-popover") && event.newState === "open") {
        event.target.style.visibility = "hidden";
    }
}, true);

document.addEventListener("toggle", event => {
    const popover = event.target;
    if (!(popover instanceof HTMLElement) || !popover.classList.contains("help-popover") || event.newState !== "open") {
        return;
    }

    const button = popover.previousElementSibling;
    if (!button) {
        return;
    }

    const edge = 8;
    const gap = 4;
    const around = button.getBoundingClientRect();
    const width = popover.offsetWidth;
    const height = popover.offsetHeight;
    const left = Math.max(edge, Math.min(around.left, innerWidth - width - edge));
    const below = around.bottom + gap;
    const top = below + height > innerHeight - edge && around.top - gap - height >= edge ? around.top - gap - height : below;
    popover.style.inset = "auto";
    popover.style.left = `${left}px`;
    popover.style.top = `${Math.max(edge, Math.min(top, innerHeight - height - edge))}px`;
    popover.style.visibility = "visible";
}, true);

// Closes the open help popovers, except one the event happens in or, when the focus moves, at its own button.
function closeHelp(event) {
    for (const popover of document.querySelectorAll(".help-popover:popover-open")) {
        const target = event.target instanceof Node ? event.target : null;
        const own = target && (popover.contains(target) || (event.type === "focusin" && target === popover.previousElementSibling));
        if (!own) {
            popover.hidePopover();
        }
    }
}

document.addEventListener("scroll", closeHelp, true);
document.addEventListener("focusin", closeHelp);
addEventListener("resize", closeHelp);
