const surfaces = new WeakMap();
const dayLength = 86400000;
const minute = 60000;
/** How long a finger rests before it lifts something, in milliseconds. Browsers open their menu after 500. */
const restTime = 400;
const dayOf = text => Date.parse(`${text}T00:00:00Z`);
const print = time => new Date(time).toISOString().slice(0, 19);

// A calendar day is never longer or shorter here: all numbers are wall-clock time written as if it were UTC.
export function start(host, callback) {
    const cleanup = new AbortController();
    const options = {signal: cleanup.signal};
    const state = {cleanup, holdsArrows: false, gesture: null, held: null, isLifted: false};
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

    const finish = isDone => {
        const gesture = state.gesture;
        state.gesture = null;
        gesture?.end(isDone);
    };
    host.addEventListener("pointerdown", event => {
        const isTouch = event.pointerType === "touch";
        if (state.gesture || (isTouch && !event.isPrimary)) {
            return;
        }
        clearTimeout(state.forgetting);
        state.isLifted = false;
        if (event.button !== 0) {
            return;
        }
        if (!isTouch) {
            state.held?.release();
        }
        const block = event.target.closest(".cl-event");
        const cell = cellAt(host, event, null);
        if (event.target.closest("button") || !cell) {
            return;
        }
        if (block) {
            if (!block.dataset.clMovable || host.dataset.clView === "Agenda") {
                return;
            }
            const handle = event.target.closest(".cl-handle");
            const edge = handle?.dataset.clEdge ?? (!isTouch && event.target.classList.contains("cl-event-end") ? "end" : null);
            const gesture = move(host, block, cell, event, edge, state, callback);
            state.isLifted = !!handle;
            state.gesture = isTouch && !handle ? press(event, gesture, state, () => state.held?.release()) : gesture;
            return;
        }
        const last = state.lastDown;
        const isDouble = !!last && event.timeStamp - last.timeStamp < 450 && Math.hypot(event.clientX - last.clientX, event.clientY - last.clientY) < 6;
        state.lastDown = event;
        // The first click beside an open panel only closes it. The same goes for a tap beside a lifted event.
        const isMeant = isDouble || !(document.querySelector(".cl-popover") || state.held);
        const gesture = select(host, cell, event, isDouble, state, callback);
        if (isTouch) {
            state.gesture = press(event, gesture, state, () => {
                state.held?.release();
                if (isMeant) {
                    gesture.end(true);
                }
            });
        } else if (isMeant) {
            state.gesture = gesture;
        }
    }, options);

    // Whether a finger scrolls is decided with its first movement, and only by a listener that was there before it came.
    const keep = event => {
        if (state.isLifted && event.cancelable) {
            event.preventDefault();
        }
    };
    host.addEventListener("touchmove", keep, {signal: cleanup.signal, passive: false});
    host.addEventListener("touchend", event => {
        // No click follows, and a menu of the browser that comes late is not meant. The next one is.
        keep(event);
        state.forgetting = setTimeout(() => state.isLifted = false, restTime / 2);
    }, {signal: cleanup.signal, passive: false});
    host.addEventListener("contextmenu", event => {
        // Some browsers open it while the finger rests, others when it is gone, and others never. So it is asked for in the end.
        if (event.isTrusted && (state.gesture?.isPress || state.isLifted)) {
            event.preventDefault();
            event.stopPropagation();
        }
    }, {signal: cleanup.signal, capture: true});
    // A second finger, wherever it is, wants something else, so the first one lets go.
    addEventListener("pointerdown", event => event.pointerType === "touch" && !event.isPrimary && finish(false), {signal: cleanup.signal, capture: true});
    addEventListener("pointermove", event => state.gesture?.follow(event), options);
    addEventListener("pointerup", () => finish(true), options);
    addEventListener("pointercancel", () => finish(false), options);
    addEventListener("keydown", event => {
        if (event.key === "Escape") {
            if (state.gesture) {
                event.stopPropagation();
                finish(false);
            }
            state.held?.release();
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

/** A finger scrolls and taps. If it rests first, it takes what is under it, and from then on does what a mouse does. */
function press(event, gesture, state, tap) {
    let isLifted = false, hasMoved = false;
    const timer = setTimeout(() => {
        isLifted = state.isLifted = true;
        navigator.vibrate?.(15);
        gesture.lift();
    }, restTime);
    return {
        isPress: true,
        follow(current) {
            if (isLifted) {
                gesture.follow(current);
            } else if (Math.hypot(current.clientX - event.clientX, current.clientY - event.clientY) > 10) {
                hasMoved = true;
                clearTimeout(timer);
            }
        },
        end(isDone) {
            clearTimeout(timer);
            if (isLifted) {
                gesture.end(isDone);
            } else if (isDone && !hasMoved) {
                tap();
            }
        }
    };
}

/** Shows that an event is lifted, with a handle at each end that is in this day. Bars only move by days and have none. */
function hold(state, block) {
    state.held?.release();
    const {clFirst, clLast} = block.dataset, day = block.closest("[data-cl-day]")?.dataset.clDay;
    const handles = [["start", clFirst], ["end", clLast]].filter(([, at]) => at === day).map(([edge]) => {
        const handle = Object.assign(document.createElement("span"), {className: `cl-handle cl-handle-${edge}`});
        handle.dataset.clEdge = edge;
        return block.appendChild(handle);
    });
    block.dataset.clHeld = "true";
    state.held = {
        hasHandles: handles.length > 0,
        release() {
            state.held = null;
            delete block.dataset.clHeld;
            handles.forEach(handle => handle.remove());
        }
    };
}

/** Scrolls while something is dragged to the edge. */
function scroller(host, begin) {
    const area = host.querySelector("[data-cl-scroller]"), isTouch = begin.pointerType === "touch";
    let speed = 0, frame = 0, last = null;
    // A finger hides more than a pointer does, so it need not get to the very edge. If it began there, it has to go further.
    const speedAt = (space, atFirst) => {
        const into = (isTouch ? Math.min(48, Math.max(12, atFirst - 12)) : 24) - space;
        return into <= 0 ? 0 : isTouch ? Math.min(8, 1 + into / 4) : 8;
    };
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
            speed = speedAt(box.bottom - event.clientY, box.bottom - begin.clientY) || -speedAt(event.clientY - top, begin.clientY - top);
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

function select(host, from, event, isDouble, state, callback) {
    const edges = scroller(host, event);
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
        lift() {
            state.held?.release();
            show(from);
        },
        follow(current) {
            if (!hasMoved && Math.hypot(current.clientX - event.clientX, current.clientY - event.clientY) < 5) {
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

/** Moves an event, or only its start or its end if that is the edge. */
function move(host, block, from, event, edge, state, callback) {
    const edges = scroller(host, event);
    const data = block.dataset;
    const [first, last, begin, length] = [dayOf(data.clFirst), dayOf(data.clLast), +data.clStart, +data.clMinutes];
    let ghost = null, by = null, hasMoved = false, isCopy = false, target = null;
    const update = current => {
        const to = cellAt(host, current, from.isWhole);
        // An end of an event stays in its own calendar, wherever the pointer is.
        target = to && !edge ? calendarOf(to.element) : calendarOf(from.element);
        // With the control key (on a Mac the command key) the event stays where it is and gets a copy.
        isCopy = !edge && (current.ctrlKey || current.metaKey);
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
        const across = (to.day - from.day) / minute;
        if (edge === "end") {
            by = {days: 0, minutes: Math.max(snap(begin + length + offset + across), begin + from.step) - begin - length};
        } else if (edge === "start") {
            by = {days: 0, minutes: Math.min(snap(begin + offset + across), begin + length - from.step) - begin};
        } else {
            by = {days: Math.round((to.day - from.day) / dayLength), minutes: snap(begin + offset) - begin};
        }
        ghost ??= Object.assign(block.cloneNode(true), {className: `${block.className} cl-ghost`});
        ghost.removeAttribute("data-cl-event");
        ghost.removeAttribute("data-cl-anchor");
        const total = by.days * 1440 + by.minutes;
        const [newStart, newEnd] = [start + (edge === "end" ? 0 : total) * minute, start + (length + (edge === "start" ? 0 : total)) * minute];
        const column = areaOf(host, edge ? from.element : to.element).querySelector(`[data-cl-day="${print(edge === "end" ? to.day : newStart).slice(0, 10)}"]:not([data-cl-whole])`) ?? to.element;
        const day = dayOf(column.dataset.clDay);
        ghost.style.insetInlineStart = "0";
        ghost.style.inlineSize = "100%";
        place(ghost, Math.max(0, (newStart - day) / minute), Math.min(1440, (newEnd - day) / minute));
        ghost.querySelector(".cl-event-text").textContent = hours(host, newStart, newEnd);
        column.append(ghost);
    };
    return {
        lift: () => hold(state, block),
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
            if (hasMoved || !isDone || !state.held?.hasHandles) {
                state.held?.release();
            }
            if (!hasMoved) {
                if (isDone && !edge && state.isLifted) {
                    const {clientX, clientY} = event;
                    block.dispatchEvent(new MouseEvent("contextmenu", {bubbles: true, cancelable: true, button: 2, clientX, clientY}));
                }
                return;
            }
            // The browser reports a click as well, which would open the event.
            const swallow = click => click.stopPropagation();
            host.addEventListener("click", swallow, {capture: true, once: true});
            setTimeout(() => host.removeEventListener("click", swallow, {capture: true}), 50);
            if (isDone && by && (by.days || by.minutes || target !== calendarOf(from.element))) {
                callback.invokeMethodAsync("MoveAsync", data.clEvent, by.days, by.minutes, edge, isCopy, target);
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
