// The lines between the panes: dragged with the pointer, moved with the arrow keys, reset with a double click.
const Limits = { folderWidth: [160, 480], listWidth: [260, 900], listHeight: [140, 1400] };
const Properties = { folderWidth: "--cl-folder-width", listWidth: "--cl-list-width", listHeight: "--cl-list-height" };

export function watch(host, callback) {
    host.querySelectorAll(".cl-splitter").forEach(line => attach(host, line, callback));

    // The folder pane can be hidden and shown again, and then has another line.
    new MutationObserver(changes => changes.forEach(change => change.addedNodes.forEach(node =>
        node.nodeType === Node.ELEMENT_NODE && node.matches(".cl-splitter") && attach(host, node, callback)))).observe(host, { childList: true });
}

function attach(host, line, callback) {
    const nameOf = () => line.dataset.clSize === "folderWidth" ? "folderWidth" : host.dataset.clReadingPane === "bottom" ? "listHeight" : "listWidth";
    const pane = () => line.previousElementSibling;
    const isRight = () => getComputedStyle(host).direction !== "rtl";
    const sizeOf = name => { const box = pane().getBoundingClientRect(); return name === "listHeight" ? box.height : box.width; };
    const set = (name, size) => {
        const [least, most] = Limits[name];
        const value = Math.round(Math.min(Math.max(size, least), most, (name === "listHeight" ? host.clientHeight : host.clientWidth) * 0.75));
        host.style.setProperty(Properties[name], `${value}px`);
        return value;
    };

    // For people who cannot see how wide a pane is.
    const describe = () => {
        const name = nameOf(), [least, most] = Limits[name];
        line.setAttribute("aria-orientation", name === "listHeight" ? "horizontal" : "vertical");
        line.setAttribute("aria-valuemin", least);
        line.setAttribute("aria-valuemax", most);
        line.setAttribute("aria-valuenow", Math.round(Math.min(Math.max(sizeOf(name), least), most)));
    };
    new ResizeObserver(describe).observe(pane());
    describe();
    const store = (name, size) => callback.invokeMethodAsync("ResizeAsync", name, size);
    line.addEventListener("pointerdown", event => {
        const name = nameOf();
        const start = sizeOf(name);
        const from = name === "listHeight" ? event.clientY : event.clientX;
        let size = start;
        event.preventDefault();
        line.setPointerCapture(event.pointerId);
        const move = other => {
            const way = (name === "listHeight" ? other.clientY : other.clientX) - from;
            size = set(name, start + (name === "listHeight" || isRight() ? way : -way));
        };
        line.addEventListener("pointermove", move);
        line.addEventListener("lostpointercapture", () => {
            line.removeEventListener("pointermove", move);
            if (size !== start) {
                store(name, size);
            }
        }, { once: true });
    });
    line.addEventListener("keydown", event => {
        const way = { ArrowLeft: -20, ArrowUp: -20, ArrowRight: 20, ArrowDown: 20 }[event.key];
        if (way) {
            const name = nameOf();
            event.preventDefault();
            event.stopPropagation();
            store(name, set(name, sizeOf(name) + way));
        }
    });
    line.addEventListener("dblclick", () => {
        const name = nameOf();
        host.style.removeProperty(Properties[name]);
        store(name, 0);
    });
}
