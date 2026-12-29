const surfaces = new WeakMap();
const dayLength = 86400000;
const minute = 60000;
const dayOf = text => Date.parse(`${text}T00:00:00Z`);
const print = time => new Date(time).toISOString().slice(0, 19);

// A calendar day is never longer or shorter here: all numbers are wall-clock time written as if it were UTC.
export function start(host, callback) {
    const cleanup = new AbortController();
    const options = {signal: cleanup.signal};
    const state = {cleanup, holdsArrows: false, gesture: null};
    surfaces.set(host, state);

    let timer, size = "";
    const observer = new ResizeObserver(() => {
        clearTimeout(timer);
        timer = setTimeout(() => {
            const now = `${host.clientWidth}x${host.clientHeight}`;
            if (now !== size && host.clientWidth > 0) {
                size = now;
                callback.invokeMethodAsync("ResizeAsync", host.clientWidth, host.clientHeight);
            }
        }, size ? 120 : 0);
    });
    observer.observe(host);
    cleanup.signal.addEventListener("abort", () => observer.disconnect());

    host.addEventListener("pointerdown", event => {
        if (event.button !== 0 || state.gesture) {
            return;
        }
        const block = event.target.closest(".cl-event");
        const cell = cellAt(host, event, null);
        if (event.target.closest("button") || !cell) {
            return;
        }
        const isTouch = event.pointerType === "touch";
        if (block) {
            // A finger scrolls. It opens the event, and the form moves it.
            if (!block.dataset.clMovable || isTouch || host.dataset.clView === "Agenda") {
                return;
            }
            const isEnd = event.target.classList.contains("cl-event-end");
            state.gesture = move(host, block, cell, event, isEnd, callback);
            return;
        }
        const last = state.lastDown;
        const isDouble = !!last && event.timeStamp - last.timeStamp < 450 && Math.hypot(event.clientX - last.clientX, event.clientY - last.clientY) < 6;
        state.lastDown = event;
        if (isDouble || !document.querySelector(".cl-popover")) {
            // The first click beside an open panel only closes it.
            state.gesture = select(host, cell, event, isTouch, isDouble, callback);
        }
    }, options);

    const finish = isDone => {
        const gesture = state.gesture;
        state.gesture = null;
        gesture?.end(isDone);
    };
    addEventListener("pointermove", event => state.gesture?.follow(event), options);
    addEventListener("pointerup", () => finish(true), options);
    addEventListener("pointercancel", () => finish(false), options);
    addEventListener("keydown", event => {
        if (event.key === "Escape" && state.gesture) {
            event.stopPropagation();
            finish(false);
        }
    }, {signal: cleanup.signal, capture: true});

    host.addEventListener("keydown", event => {
        const isArrow = event.key.startsWith("Arrow");
        if (event.target.closest(".cl-event") && (event.key === " " || event.key === "Enter" || (isArrow && state.holdsArrows))) {
            event.preventDefault();
        } else if (event.target.closest(".cl-agenda") && (event.key === "ArrowDown" || event.key === "ArrowUp")) {
            const rows = [...host.querySelectorAll(".cl-event")];
            const next = rows[rows.indexOf(event.target) + (event.key === "ArrowDown" ? 1 : -1)];
            if (next) {
                event.preventDefault();
                next.focus();
            }
        }
    }, options);

    host.addEventListener("scroll", event => {
        const list = event.target;
        if (list.hasAttribute?.("data-cl-agenda") && list.scrollTop + 2 * list.clientHeight > list.scrollHeight && state.lengthAsked !== list.scrollHeight) {
            state.lengthAsked = list.scrollHeight;
            callback.invokeMethodAsync("MoreAsync");
        }
    }, {signal: cleanup.signal, capture: true, passive: true});
}

export function stop(host) {
    surfaces.get(host)?.cleanup.abort();
    surfaces.delete(host);
}

export function scrollTo(host, hour) {
    const area = host.querySelector("[data-cl-scroller]"), grid = host.querySelector(".cl-grid");
    if (area && grid) {
        area.scrollTop = hour * parseFloat(getComputedStyle(grid).getPropertyValue("--cl-hour"));
    }
}

export function focusEvent(host, key) {
    host.querySelector(`[data-cl-event="${CSS.escape(key)}"]`)?.focus();
}

export function holdArrows(host, isHeld) {
    const state = surfaces.get(host);
    if (state) {
        state.holdsArrows = isHeld;
    }
}

/** The hours of one calendar if each has its own, otherwise everything. */
const areaOf = (host, element) => element.closest("[data-cl-hours-of]") ?? host;
const calendarOf = element => element.closest("[data-cl-hours-of]")?.dataset.clHoursOf ?? null;

/** The day under the pointer, and the minute where the day has hours. */
function cellAt(host, event, isWhole) {
    for (const element of host.querySelectorAll("[data-cl-day]")) {
        const box = element.getBoundingClientRect();
        if (isWhole !== null && element.hasAttribute("data-cl-whole") !== isWhole) {
            continue;
        }
        if (event.clientX >= box.left && event.clientX < box.right && event.clientY >= box.top && event.clientY < box.bottom) {
            // The head lies above the hours that are scrolled away.
            const top = host.querySelector(".cl-grid-top")?.getBoundingClientRect();
            if (top && !element.hasAttribute("data-cl-whole") && event.clientY < top.bottom && isWhole === null) {
                continue;
            }
            return {
                element, day: dayOf(element.dataset.clDay), isWhole: element.hasAttribute("data-cl-whole"),
                minutes: (event.clientY - box.top) / box.height * 1440, step: 60 / (element.dataset.clSlots || 1)
            };
        }
    }
    return null;
}

/** Scrolls while something is dragged to the edge. */
function scroller(host) {
    const area = host.querySelector("[data-cl-scroller]");
    let speed = 0, frame = 0, last = null;
    const run = onScroll => {
        if (speed) {
            area.scrollTop += speed;
            onScroll(last);
            frame = requestAnimationFrame(() => run(onScroll));
        } else {
            frame = 0;
        }
    };
    return {
        follow(event, onScroll) {
            last = event;
            const box = area.getBoundingClientRect();
            const top = host.querySelector(".cl-grid-top")?.getBoundingClientRect().bottom ?? box.top;
            speed = event.clientY < top + 24 ? -8 : event.clientY > box.bottom - 24 ? 8 : 0;
            frame ||= requestAnimationFrame(() => run(onScroll));
        },
        stop() {
            speed = 0;
            cancelAnimationFrame(frame);
        }
    };
}

function mark(host, from, to, area = host) {
    for (const element of host.querySelectorAll("[data-cl-whole]")) {
        const day = dayOf(element.dataset.clDay);
        element.classList.toggle("cl-drop", from !== null && day >= from && day <= to && area.contains(element));
    }
}

function select(host, from, event, isTouch, isDouble, callback) {
    const edges = scroller(host);
    let ghost = null, range = null, hasMoved = false;
    const floor = value => Math.max(0, Math.floor(value / from.step) * from.step);
    const show = to => {
        if (from.isWhole) {
            range = [Math.min(from.day, to.day), Math.max(from.day, to.day) + dayLength];
            mark(host, range[0], range[1] - dayLength, areaOf(host, from.element));
            return;
        }
        const [first, last] = hasMoved
            ? [floor(Math.min(from.minutes, to.minutes)), Math.min(1440, floor(Math.max(from.minutes, to.minutes)) + from.step)]
            : [floor(from.minutes), Math.min(1440, floor(from.minutes) + Math.max(from.step, 30))];
        range = [from.day + first * minute, from.day + last * minute];
        ghost ??= from.element.appendChild(Object.assign(document.createElement("div"), {className: "cl-selection"}));
        place(ghost, first, last);
        ghost.textContent = hours(host, range[0], range[1]);
    };
    const update = current => {
        // Outside its own day a selection of hours keeps to that day.
        const to = cellAt(host, current, from.isWhole) ?? null;
        const box = from.element.getBoundingClientRect();
        show(from.isWhole ? to ?? from : {minutes: Math.max(0, Math.min(1439, (current.clientY - box.top) / box.height * 1440))});
    };
    return {
        follow(current) {
            if (isTouch || (!hasMoved && Math.hypot(current.clientX - event.clientX, current.clientY - event.clientY) < 5)) {
                return;
            }
            hasMoved = true;
            update(current);
            edges.follow(current, update);
        },
        end(isDone) {
            edges.stop();
            if (isDone && !hasMoved) {
                show(from);
            }
            ghost?.remove();
            mark(host, null);
            if (isDone && range) {
                callback.invokeMethodAsync("SelectAsync", print(range[0]), print(range[1]), from.isWhole, isDouble && !hasMoved, calendarOf(from.element));
            }
        }
    };
}

function move(host, block, from, event, isEnd, callback) {
    const edges = scroller(host);
    const data = block.dataset;
    const [first, last, begin, length] = [dayOf(data.clFirst), dayOf(data.clLast), +data.clStart, +data.clMinutes];
    let ghost = null, by = null, hasMoved = false, isCopy = false, target = null;
    const update = current => {
        const to = cellAt(host, current, from.isWhole);
        // The end of an event stays in its own calendar, wherever the pointer is.
        target = to && !isEnd ? calendarOf(to.element) : calendarOf(from.element);
        // With the control key (on a Mac the command key) the event stays where it is and gets a copy.
        isCopy = !isEnd && (current.ctrlKey || current.metaKey);
        block.classList.toggle("cl-dragged", !isCopy);
        host.classList.toggle("cl-copying", isCopy);
        if (!to) {
            // Between hours and whole days there is no way, and none out of the calendar.
            by = null;
            ghost?.remove();
            mark(host, null);
            return;
        }
        if (from.isWhole) {
            by = {days: Math.round((to.day - from.day) / dayLength), minutes: 0};
            mark(host, first + by.days * dayLength, last + by.days * dayLength, areaOf(host, to.element));
            return;
        }
        const snap = value => Math.round(value / from.step) * from.step;
        const offset = to.minutes - from.minutes;
        const start = first + begin * minute;
        if (isEnd) {
            const end = snap(begin + length + offset + (to.day - from.day) / minute);
            by = {days: 0, minutes: Math.max(end, begin + from.step) - begin - length};
        } else {
            by = {days: Math.round((to.day - from.day) / dayLength), minutes: snap(begin + offset) - begin};
        }
        ghost ??= Object.assign(block.cloneNode(true), {className: `${block.className} cl-ghost`});
        ghost.removeAttribute("data-cl-event");
        ghost.removeAttribute("data-cl-anchor");
        const total = (isEnd ? 0 : by.days * 1440 + by.minutes);
        const [newStart, newEnd] = [start + total * minute, start + (length + by.days * 1440 + by.minutes) * minute];
        const column = areaOf(host, isEnd ? from.element : to.element).querySelector(`[data-cl-day="${print(isEnd ? to.day : newStart).slice(0, 10)}"]:not([data-cl-whole])`) ?? to.element;
        const day = dayOf(column.dataset.clDay);
        ghost.style.insetInlineStart = "0";
        ghost.style.inlineSize = "100%";
        place(ghost, Math.max(0, (newStart - day) / minute), Math.min(1440, (newEnd - day) / minute));
        ghost.querySelector(".cl-event-text").textContent = hours(host, newStart, newEnd);
        column.append(ghost);
    };
    return {
        follow(current) {
            if (!hasMoved && Math.hypot(current.clientX - event.clientX, current.clientY - event.clientY) < 5) {
                return;
            }
            if (!hasMoved) {
                hasMoved = true;
                host.classList.add("cl-dragging");
            }
            update(current);
            edges.follow(current, update);
        },
        end(isDone) {
            edges.stop();
            ghost?.remove();
            mark(host, null);
            block.classList.remove("cl-dragged");
            host.classList.remove("cl-dragging", "cl-copying");
            if (!hasMoved) {
                return;
            }
            // The browser reports a click as well, which would open the event.
            const swallow = click => click.stopPropagation();
            host.addEventListener("click", swallow, {capture: true, once: true});
            setTimeout(() => host.removeEventListener("click", swallow, {capture: true}), 50);
            if (isDone && by && (by.days || by.minutes || target !== calendarOf(from.element))) {
                callback.invokeMethodAsync("MoveAsync", data.clEvent, by.days, by.minutes, isEnd, isCopy, target);
            }
        }
    };
}

function place(element, from, to) {
    element.style.insetBlockStart = `calc(var(--cl-hour) * ${from / 60})`;
    element.style.blockSize = `calc(var(--cl-hour) * ${Math.max(to - from, 5) / 60} - 1px)`;
}

function hours(host, from, to) {
    const format = new Intl.DateTimeFormat(host.dataset.clCulture, {hour: "2-digit", minute: "2-digit", timeZone: "UTC"});
    return `${format.format(from)} – ${format.format(to)}`;
}
