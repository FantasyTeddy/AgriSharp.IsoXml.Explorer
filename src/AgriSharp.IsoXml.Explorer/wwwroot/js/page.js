// Moves the focus to an element of the page, e.g. a panel's heading, which also scrolls it into view. Blazor's router
// handles links to a part of the page by scrolling only, which leaves keyboard and screen reader users behind.
export function focus(id) {
    document.getElementById(id)?.focus();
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
