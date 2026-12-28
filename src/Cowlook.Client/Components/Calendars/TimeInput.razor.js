/** While the list is open its keys belong to it: they neither move the caret nor send the form. */
export function watch(host) {
    host.addEventListener("keydown", event => {
        if (["ArrowDown", "ArrowUp", "Enter"].includes(event.key) && host.querySelector("[role=listbox]")) {
            event.preventDefault();
        }
    });
}

export function reveal(host) {
    host.querySelector(".cl-highlighted")?.scrollIntoView({ block: "nearest" });
}
