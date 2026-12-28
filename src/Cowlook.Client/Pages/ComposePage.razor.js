export function name(title) {
    document.title = title;
}

/** Returns whether the browser closes the window. */
export function close() {
    window.close();
    return window.closed;
}
