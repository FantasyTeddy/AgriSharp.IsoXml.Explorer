// Blazor gives the files of a chosen folder without their folders; the browser keeps them in webkitRelativePath.
// Returns the relative path of each chosen file, in the order Blazor lists them.
export function relativePaths(input) {
    return Array.from(input.files, file => file.webkitRelativePath || file.name);
}

// Forgets the choice, so that choosing the same file again is reported as a change. The input keeps the keyboard
// focus, and Blazor keeps the chosen files for reading.
export function clear(input) {
    input.value = '';
}
