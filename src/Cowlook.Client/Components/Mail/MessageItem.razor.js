/** A shorter way is a tap, or nobody can say yet where the finger goes. */
const slop = 10;

/** So near to the side of the screen the same movement is the one with which a phone goes back a page. */
const edge = 24;

/** In milliseconds. Whoever holds still for that long before the first movement wants to drag the row to a folder. */
const holding = 400;

/** How long the row takes to its place, as in the style sheet. */
const settling = 160;

const pause = time => new Promise(resolve => setTimeout(resolve, matchMedia("(prefers-reduced-motion: reduce)").matches ? 0 : time));

/**
 * Lets a finger or a pen push the rows of the list to the side. What that does stands at the row, and .NET hears of it only when it
 * is let go. The list listens and not the rows, because they come and go.
 */
export function watchSwipes(list, callback) {
    let swipe = null;
    const giveUp = () => {
        if (swipe?.sign) {
            settle(swipe);
        }

        swipe = null;
    };

    list.addEventListener("pointerdown", event => {
        const isOther = swipe && event.pointerId !== swipe.id;
        giveUp();
        const row = event.target.closest("[data-cl-row]");
        if (!isOther && row && !row.dataset.clSwiping && event.pointerType !== "mouse" && event.isPrimary && event.button === 0
            && event.clientX >= edge && event.clientX <= innerWidth - edge) {
            swipe = { id: event.pointerId, row, x: event.clientX, y: event.clientY, since: event.timeStamp, way: 0, sign: null };
        }
    });
    list.addEventListener("pointermove", event => {
        if (swipe?.id !== event.pointerId) {
            return;
        }

        const [x, y] = [event.clientX - swipe.x, event.clientY - swipe.y];
        if (!swipe.sign) {
            if (Math.hypot(x, y) < slop) {
                return;
            }

            if (Math.abs(x) < 1.5 * Math.abs(y) || !nameOf(swipe.row, x)) {
                swipe = null;
                return;
            }

            if (Math.abs(x) <= slop) {
                return;
            }

            list.setPointerCapture(event.pointerId);
        }

        if (swipe.row.isConnected) {
            push(list, swipe, Math.sign(x) * Math.max(0, Math.abs(x) - slop));
        } else {
            // The list has been read again below the finger.
            swipe = null;
        }
    });
    list.addEventListener("pointerup", event => {
        if (swipe?.id === event.pointerId && swipe.sign) {
            const done = swipe;
            swipe = null;
            ignoreClick(list);
            finish(done, callback);
        } else {
            giveUp();
        }
    });
    list.addEventListener("pointercancel", giveUp);

    // A long press opens the menu, and holding first and moving then drags the row to a folder.
    list.addEventListener("contextmenu", giveUp, { capture: true });
    list.addEventListener("dragstart", event => {
        if (swipe && (swipe.sign || event.timeStamp - swipe.since < holding)) {
            event.preventDefault();
            event.stopPropagation();
        } else {
            giveUp();
        }
    }, { capture: true });
}

const nameOf = (row, way) => row.dataset[way < 0 ? "clSwipeLeft" : "clSwipeRight"];

function push(list, swipe, way) {
    const { row } = swipe;
    const name = nameOf(row, way);
    const side = way < 0 ? "left" : "right";
    if (name && way && (swipe.sign?.dataset.clSwipe !== name || swipe.sign.dataset.clSide !== side)) {
        swipe.sign?.remove();
        swipe.sign = list.querySelector(`.cl-swipe-signs > [data-cl-swipe="${name}"]`).cloneNode(true);
        swipe.sign.dataset.clSide = side;
        row.append(swipe.sign);
        row.dataset.clSwiping = "held";
    }

    swipe.way = name ? way : 0;
    place(swipe, swipe.way);
    swipe.sign?.toggleAttribute("data-cl-ready", Math.abs(swipe.way) >= Math.min(140, row.offsetWidth * .35));
}

function place({ row, sign }, way) {
    row.style.transform = way ? `translateX(${way}px)` : "";
    if (sign) {
        sign.style.inlineSize = `${Math.abs(way)}px`;
    }
}

async function finish(swipe, callback) {
    const { row, sign, way } = swipe;
    if (!sign.hasAttribute("data-cl-ready")) {
        settle(swipe);
        return;
    }

    const name = sign.dataset.clSwipe;
    const done = () => callback.invokeMethodAsync("SwipeAsync", row.dataset.clRow, name);
    if (name !== "archive" && name !== "trash") {
        settle(swipe);
        await done();
        return;
    }

    // It leaves the list. If it does not, because somebody was asked and said no, or because the server refused, it comes back.
    row.dataset.clSwiping = "away";
    place(swipe, Math.sign(way) * row.offsetWidth);
    try {
        await pause(settling);
        await done();
    } finally {
        settle(swipe);
    }
}

async function settle(swipe) {
    const { row, sign } = swipe;
    row.dataset.clSwiping = "back";
    row.style.transform = "";
    await pause(settling);
    sign.remove();
    delete row.dataset.clSwiping;
}

/** A pen clicks wherever it is let go. */
function ignoreClick(list) {
    const ignore = event => {
        event.preventDefault();
        event.stopPropagation();
    };
    list.addEventListener("click", ignore, { capture: true });
    setTimeout(() => list.removeEventListener("click", ignore, { capture: true }), 50);
}
