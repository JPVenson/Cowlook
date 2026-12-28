export { openWindow } from "./MessageCard.razor.js";

const places = new WeakMap();

export function watchKeys(list, callback) {
    list.addEventListener("keydown", event => {
        if (event.key.toLowerCase() === "a" && (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey) {
            event.preventDefault();
            callback.invokeMethodAsync("SelectAll");
        }
    });
}

export function reveal(list) {
    list.querySelector(".cl-row[aria-current]")?.scrollIntoView({ block: "nearest" });
}

export function focusRow(list, id) {
    (list.querySelector(`[data-cl-row="${id}"]`) ?? list.querySelector("h1")).focus({ preventScroll: true });
}

/** Notes which row is the first in sight, and where exactly. */
export function remember(list) {
    const box = list.querySelector(".cl-rows");
    const top = box.getBoundingClientRect().top;
    const first = box.scrollTop > 4 && [...box.querySelectorAll("[data-cl-row]")].find(row => row.getBoundingClientRect().bottom > top);
    places.set(list, first ? { id: first.dataset.clRow, offset: first.getBoundingClientRect().top - top } : null);
}

/** Scrolls until that row is where it was. The heights of new rows are known only after some frames. */
export function restore(list) {
    const place = places.get(list);
    const box = list.querySelector(".cl-rows");
    if (!place || !box) {
        return;
    }

    let frames = 12;
    const stop = () => frames = 0;
    box.addEventListener("wheel", stop, { once: true, passive: true });
    box.addEventListener("pointerdown", stop, { once: true });
    const adjust = () => {
        const row = box.querySelector(`[data-cl-row="${place.id}"]`);
        const way = row ? row.getBoundingClientRect().top - box.getBoundingClientRect().top - place.offset : 0;
        if (Math.abs(way) >= 1) {
            box.scrollTop += way;
        }

        if (--frames > 0) {
            requestAnimationFrame(adjust);
        }
    };
    adjust();
}
