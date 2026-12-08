// Moves the focus to an element of the page, e.g. a panel's heading, which also scrolls it into view. Blazor's router
// handles links to a part of the page by scrolling only, which leaves keyboard and screen reader users behind.
export function focus(id) {
    document.getElementById(id)?.focus();
}
