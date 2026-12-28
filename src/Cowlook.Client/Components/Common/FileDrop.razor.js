// Browsers repeat "dragover" as long as something is held over the page, at least every 550 ms. Leaving it is not always told.
const Silence = 700;
const Over = "data-cl-over", Field = "input[type=file][data-cl-takes-files]:not(:disabled)";

let page = null, waiting = null, isOwn = false, isGuarded = false, shown = null, timer = 0, holding = 0;

/** Without this a file that misses its goal would take the place of the application. */
export function guard() {
    if (isGuarded) {
        return;
    }

    isGuarded = true;
    // Browsers offer a picture of the page itself as a file.
    addEventListener("dragstart", () => isOwn = true, true);
    addEventListener("dragend", () => isOwn = false, true);
    addEventListener("dragover", event => {
        if (bringsFiles(event)) {
            const goal = findGoal(event.target);
            event.preventDefault();
            event.dataTransfer.dropEffect = goal ? "copy" : "none";
            show(goal?.element ?? null);
            hold();
        }
    });
    addEventListener("drop", event => {
        show(null);
        if (!bringsFiles(event)) {
            return;
        }

        const goal = findGoal(event.target), files = [...event.dataTransfer.files];
        event.preventDefault();
        if (goal && files.length) {
            if (goal.field) {
                give(goal.field, files);
            } else {
                waiting = files;
                page.callback.invokeMethodAsync("DropAsync", goal.into);
            }
        }
    });
}

export function enter(zone, callback) {
    page = { zone, callback };
}

export function leave(zone) {
    if (page?.zone === zone) {
        show(null);
        page = waiting = null;
    }
}

/** Puts what was dropped into the field that is there for it now. */
export function take(field) {
    const files = waiting;
    waiting = null;
    files && give(field, files);
}

// A message and a field for files take them by themselves.
const bringsFiles = event => !isOwn && !event.defaultPrevented && !!event.dataTransfer?.types.includes("Files") && !event.target.matches?.("input[type=file]:not(:disabled)");

function findGoal(target) {
    const dialog = [...document.querySelectorAll("[aria-modal=true]")].at(-1);
    if (dialog) {
        const field = dialog.querySelector(Field);
        return field && { element: dialog, field };
    }

    const into = page && target.closest?.("[data-cl-files-into]");
    return page && { element: into ?? page.zone, into: into?.dataset.clFilesInto ?? null };
}

function give(field, files) {
    const data = new DataTransfer();
    files.forEach(file => data.items.add(file));
    field.files = data.files;
    field.dispatchEvent(new Event("change", { bubbles: true }));
}

/** An opened message is a page of its own, and would show the file in its place. So it lets everything through meanwhile. */
function hold() {
    const root = document.documentElement;
    clearTimeout(holding);
    root.toggleAttribute("data-cl-files", true);
    holding = setTimeout(() => root.toggleAttribute("data-cl-files", false), Silence);
}

function show(element) {
    clearTimeout(timer);
    if (shown !== element) {
        shown?.removeAttribute(Over);
        element?.setAttribute(Over, "");
        shown = element;
    }

    if (element) {
        timer = setTimeout(() => show(null), Silence);
    }
}
