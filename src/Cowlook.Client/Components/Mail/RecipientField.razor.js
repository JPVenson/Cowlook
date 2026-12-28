export function watch(host, callback) {
    host.addEventListener("paste", event => {
        const text = event.clipboardData.getData("text/plain");
        if (/[\r\n\t]/.test(text.trim())) {
            event.preventDefault();
            callback.invokeMethodAsync("PasteAsync", text);
        }
    });
    host.addEventListener("keydown", event => {
        // Tab takes the suggestion and stays in the field, as in every other mail program.
        if (event.key === "Tab" && !event.shiftKey && host.querySelector(".cl-highlighted")) {
            event.preventDefault();
        }
    });
}
