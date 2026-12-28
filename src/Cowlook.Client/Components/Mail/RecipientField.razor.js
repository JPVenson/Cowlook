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

export async function copy(text) {
    // Without a permission there is nothing to say: the address stands in the title of the chip.
    await navigator.clipboard?.writeText(text).catch(() => {});
}
