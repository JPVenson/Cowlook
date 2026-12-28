// Every menu lies above everything else and inside the window, wherever its button is. It is used with the keys people know from menus.
const edge = 8, gap = 4;
const before = new WeakMap();

/** Beside its button. */
export function openAtButton(list, button, prefersAbove) {
    show(list, button, () => button.getBoundingClientRect(), prefersAbove);
}

/** At the pointer. */
export function openAtPoint(list, x, y) {
    show(list, document.activeElement, () => new DOMRect(x, y, 0, 0), false);
}

/** A link that nobody sees. The page stays, and nobody is asked about what is not stored. */
export function download(address) {
    const link = document.createElement("a");
    link.href = address;
    link.download = "";
    document.body.append(link);
    link.click();
    link.remove();
}

/** Gives the focus back. A command that opens something takes it from there. */
export function close(list) {
    const element = before.get(list);
    if (element?.isConnected && (document.activeElement === document.body || list.contains(document.activeElement))) {
        element.focus({preventScroll: true});
    }
}

function show(list, owner, spot, prefersAbove) {
    before.set(list, owner);
    list.popover = "manual";
    list.showPopover();
    const place = () => {
        const target = spot();
        list.style.maxBlockSize = "none";
        const {offsetWidth: width, offsetHeight: height} = list;
        const below = innerHeight - target.bottom - gap - edge, above = target.top - gap - edge;
        const isAbove = prefersAbove ? above >= height || above > below : below < height && above > below;
        const room = Math.min(height, Math.max(isAbove ? above : below, 120), 560);
        const y = isAbove ? target.top - gap - room : Math.min(target.bottom + gap, innerHeight - room - edge);
        const x = target.left + width + edge <= innerWidth ? target.left : target.right - width;
        list.style.inset = `${Math.max(edge, y)}px auto auto ${Math.max(edge, Math.min(x, innerWidth - width - edge))}px`;
        list.style.maxBlockSize = `${room}px`;
    };
    const items = () => [...list.querySelectorAll("[role^=menuitem]:not(:disabled)")];
    list.addEventListener("keydown", event => {
        const all = items(), index = all.indexOf(document.activeElement);
        const isLetter = event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey && !event.altKey;
        const next = event.key === "ArrowDown" ? all[(index + 1) % all.length]
            : event.key === "ArrowUp" ? all.at(index < 0 ? -1 : (index - 1) % all.length)
            : event.key === "Home" ? all[0]
            : event.key === "End" ? all.at(-1)
            : isLetter ? [...all.slice(index + 1), ...all.slice(0, index + 1)].find(item => item.innerText.trim().toLowerCase().startsWith(event.key.toLowerCase()))
            : null;
        if (next || event.key === "Tab") {
            event.preventDefault();
            next?.focus();
        }
    });
    place();
    // In a list of choices the current one, in a list of commands the first.
    const first = items()[0];
    ((first?.role === "menuitemradio" && list.querySelector("[aria-checked=true]")) || first || list).focus();
}
