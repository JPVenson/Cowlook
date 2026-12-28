const margin = 8;
const panels = new Map();

export function open(host, anchor, callback, isBelow) {
    const place = () => {
        const target = document.querySelector(anchor)?.getBoundingClientRect();
        if (!target || matchMedia("(max-width: 639px)").matches) {
            // The style sheet puts it to the bottom of the screen.
            host.style.removeProperty("inset");
            return;
        }
        const {offsetWidth: width, offsetHeight: height} = host;
        const right = innerWidth - target.right, left = target.left;
        const fitsBeside = !isBelow && Math.max(right, left) >= width + 2 * margin;
        const x = !fitsBeside ? target.left : right >= width + 2 * margin ? target.right + margin : target.left - width - margin;
        const below = target.bottom + margin + height <= innerHeight;
        const y = fitsBeside ? target.top : below ? target.bottom + margin : target.top - height - margin;
        const clamp = (value, size, room) => Math.max(margin, Math.min(value, room - size - margin));
        host.style.inset = `${clamp(y, height, innerHeight)}px auto auto ${clamp(x, width, innerWidth)}px`;
    };
    const leave = event => {
        // The button that has opened the panel closes it itself.
        const isOpener = document.querySelector(anchor)?.contains(event.target) && event.target.closest?.('[aria-haspopup="dialog"]');
        if (!host.contains(event.target) && !isOpener && !event.target.closest?.(".cl-overlay")) {
            state.isLeft = true;
            callback.invokeMethodAsync("LeaveAsync");
        }
    };
    const stay = event => {
        if ((event.ctrlKey || event.metaKey) && event.key === "s") {
            event.preventDefault();
        }
        if (event.defaultPrevented) {
            // A menu inside the panel has used the key.
            return;
        }
        if (event.key === "ArrowDown" || event.key === "ArrowUp") {
            const items = [...host.querySelectorAll("[role^=menuitem]:not(:disabled)")];
            const index = items.indexOf(document.activeElement);
            if (index >= 0) {
                event.preventDefault();
                items.at((index + (event.key === "ArrowDown" ? 1 : -1)) % items.length).focus();
            }
        }
        if (event.key !== "Tab") {
            return;
        }
        // Tab goes round, because what lies behind is somewhere else entirely.
        const stops = [...host.querySelectorAll("button, a[href], input, select, textarea, [tabindex='0']")].filter(element => !element.disabled && element.offsetParent);
        const edge = event.shiftKey ? stops[0] : stops.at(-1);
        if (stops.length === 0 || document.activeElement === edge || document.activeElement === host) {
            event.preventDefault();
            (event.shiftKey ? stops.at(-1) : stops[0])?.focus();
        }
    };
    const observer = new ResizeObserver(place);
    const state = {
        isLeft: false,
        stop() {
            observer.disconnect();
            document.removeEventListener("pointerdown", leave, true);
            document.removeEventListener("scroll", place, true);
            removeEventListener("resize", place);
        }
    };
    panels.set(anchor, state);
    observer.observe(host);
    host.addEventListener("keydown", stay);
    document.addEventListener("pointerdown", leave, true);
    document.addEventListener("scroll", place, {capture: true, passive: true});
    addEventListener("resize", place);
    place();
    (host.querySelector("[data-cl-autofocus]") ?? host).focus({preventScroll: true});
}

export function close(anchor) {
    const state = panels.get(anchor);
    state?.stop();
    panels.delete(anchor);
    const hasLostFocus = !document.activeElement || document.activeElement === document.body;
    if (state && !state.isLeft && hasLostFocus) {
        document.querySelector(anchor)?.focus?.({preventScroll: true});
    }
}
