// Ctrl+S saves the event. The browser would save the page.
export function watch(host) {
    host.addEventListener("keydown", event => {
        if ((event.ctrlKey || event.metaKey) && event.key === "s") {
            event.preventDefault();
        }
    });
}
