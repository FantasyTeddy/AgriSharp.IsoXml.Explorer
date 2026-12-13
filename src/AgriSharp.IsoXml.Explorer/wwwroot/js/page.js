// Moves the focus to an element of the page, e.g. a panel's heading, which also scrolls it into view. Blazor's router
// handles links to a part of the page by scrolling only, which leaves keyboard and screen reader users behind.
export function focus(id) {
    document.getElementById(id)?.focus();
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

// Opens a <dialog> as a modal dialog; Blazor has no way to call showModal() itself.
export function showModal(dialog) {
    if (!dialog.open) {
        dialog.showModal();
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
