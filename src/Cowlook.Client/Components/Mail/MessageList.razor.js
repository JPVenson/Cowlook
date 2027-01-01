export { openWindow } from "./MessageCard.razor.js";
export { watchSwipes } from "./MessageItem.razor.js";

const places = new WeakMap();

/** Lists that are being read again. Their scrolling is not that of a person. */
const settling = new WeakSet();
const callbacks = new WeakMap();

export function watchKeys(list, callback) {
    list.addEventListener("keydown", event => {
        if (event.key.toLowerCase() === "a" && (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey) {
            event.preventDefault();
            callback.invokeMethodAsync("SelectAll");
        }
    });

    // Events of scrolling do not rise, and the box inside is another one for every folder.
    list.addEventListener("scroll", event => {
        if (event.target.classList.contains("cl-rows") && !settling.has(list)) {
            noteTop(list, callback);
        }
    }, { capture: true, passive: true });
    callbacks.set(list, callback);
}

export function reveal(list) {
    list.querySelector(".cl-row[aria-current]")?.scrollIntoView({ block: "nearest" });
}

export function focusRow(list, id) {
    (list.querySelector(`[data-cl-row="${id}"]`) ?? list.querySelector("h1")).focus({ preventScroll: true });
}

function noteTop(list, callback) {
    if (list.querySelector(".cl-rows")?.scrollTop <= 4 && list.querySelector(".cl-new-mail")) {
        callback.invokeMethodAsync("ReachTop");
    }
}

export function showTop(list) {
    places.delete(list);
    list.querySelector(".cl-rows").scrollTop = 0;
    requestAnimationFrame(() => list.querySelector("[data-cl-row]")?.focus({ preventScroll: true }));
}

/** Notes which row is the first in sight, and where exactly. Says whether the list is scrolled at all. */
export function remember(list) {
    const box = list.querySelector(".cl-rows");
    const top = box.getBoundingClientRect().top;
    const first = box.scrollTop > 4 && [...box.querySelectorAll("[data-cl-row]")].find(row => row.getBoundingClientRect().bottom > top);
    settling.add(list);
    places.set(list, first ? { id: first.dataset.clRow, offset: first.getBoundingClientRect().top - top } : null);
    return !!first;
}

/** Scrolls until that row is where it was. The heights of new rows are known only after some frames. */
export function restore(list) {
    const place = places.get(list);
    const box = list.querySelector(".cl-rows");
    if (!place || !box) {
        settling.delete(list);
        return;
    }

    let frames = 12;
    const stop = () => frames = 0;
    box.addEventListener("wheel", stop, { once: true, passive: true });
    box.addEventListener("pointerdown", stop, { once: true });
    box.addEventListener("keydown", stop, { once: true });
    const adjust = () => {
        if (frames-- <= 0) {
            // Also when somebody has begun to scroll: from then on the list is where they put it.
            settling.delete(list);
            noteTop(list, callbacks.get(list));
            return;
        }

        const row = box.querySelector(`[data-cl-row="${place.id}"]`);
        const way = row ? row.getBoundingClientRect().top - box.getBoundingClientRect().top - place.offset : 0;
        if (Math.abs(way) >= 1) {
            box.scrollTop += way;
        }

        requestAnimationFrame(adjust);
    };
    adjust();
}
