// The editing functions of the browser, in a document of its own. .NET gets the text a moment after somebody stops typing.
// Files stay here until they are uploaded, so that .NET never holds one.
const editors = new WeakMap();
const files = new Map();
let nextFile = 1;
let isGuarded = false;

const Page = `<!doctype html><html><head><meta charset="utf-8"><style>
html{color-scheme:light;block-size:100%}
html[data-dark]{color-scheme:dark}
body{box-sizing:border-box;min-block-size:100%;margin:0;padding:14px 16px 40px;font:12pt/1.45 Arial,Helvetica,sans-serif;background:Canvas;color:CanvasText;overflow-wrap:anywhere;outline:0}
html[data-dark] body{background:#242629;color:#f7f9ff}
img{max-inline-size:100%;block-size:auto}
blockquote{margin:0 0 0 .8ex;border-inline-start:2px solid #b8c0cc;padding-inline-start:1ex}
table{max-inline-size:100%}
html[data-plain] body{font:11pt/1.5 ui-monospace,"Cascadia Mono",Consolas,"Courier New",monospace}
</style></head><body contenteditable="true" spellcheck="true"></body></html>`;

const Toggles = ["bold", "italic", "underline", "strikeThrough", "insertUnorderedList", "insertOrderedList", "justifyCenter", "justifyRight"];
const Kept = new Set(["A", "ABBR", "B", "BLOCKQUOTE", "BR", "CAPTION", "CODE", "COL", "COLGROUP", "DD", "DEL", "DIV", "DL", "DT", "EM", "FONT", "H1", "H2", "H3", "H4", "H5", "H6", "HR", "I", "INS",
    "LI", "OL", "P", "PRE", "Q", "S", "SMALL", "SPAN", "STRIKE", "STRONG", "SUB", "SUP", "TABLE", "TBODY", "TD", "TFOOT", "TH", "THEAD", "TR", "U", "UL"]);
const Dropped = new Set(["STYLE", "SCRIPT", "META", "LINK", "TITLE", "NOSCRIPT", "TEMPLATE", "OBJECT", "EMBED", "IFRAME", "SVG", "MATH", "FORM", "INPUT", "BUTTON", "SELECT", "TEXTAREA", "VIDEO", "AUDIO"]);
const Styles = ["color", "background-color", "font-weight", "font-style", "font-size", "font-family", "text-decoration", "text-align", "vertical-align", "border", "border-collapse", "padding", "width",
    "list-style-type", "white-space"];

export function open(frame, html, isPlain, callback) {
    const editor = { frame, callback, timer: 0, signature: null, range: null, state: "", stop: new AbortController() };
    editors.set(frame, editor);
    frame.addEventListener("load", () => {
        const page = frame.contentDocument;
        page.execCommand("defaultParagraphSeparator", false, "div");
        page.execCommand("styleWithCSS", false, true);
        page.body.addEventListener("input", () => {
            noteChange(editor);
            findMention(editor);
        });
        page.body.addEventListener("blur", () => {
            endMention(editor);
            passOn(editor);
        });
        page.body.addEventListener("keydown", event => handleKey(editor, event));
        page.body.addEventListener("paste", event => paste(editor, event));
        page.addEventListener("selectionchange", () => showState(editor));
        page.addEventListener("dragover", event => allowDrop(editor, event));
        page.addEventListener("dragleave", () => showDrop(editor, false));
        page.addEventListener("drop", event => drop(editor, event, true));
        page.body.addEventListener("click", event => {
            const link = event.target.closest?.("a[href]");
            if (link && (event.ctrlKey || event.metaKey)) {
                window.open(link.href, "_blank", "noopener,noreferrer");
            }
        });
        page.body.setAttribute("aria-label", frame.title);
        // A click into the toolbar takes the focus from this page. It has to be back before the next key.
        frame.parentElement.querySelector(".cl-editor-tools")?.addEventListener("click", event => {
            if (event.target.closest("button:not([aria-haspopup])")) {
                enter(frame);
            }
        }, { signal: editor.stop.signal });
        put(editor, html, isPlain);
        follow(editor);
        editor.enterLater?.();
    }, { once: true });
    frame.srcdoc = Page;
}

export function load(frame, html, isPlain) {
    const editor = editors.get(frame);
    if (editor && frame.contentDocument?.body) {
        put(editor, html, isPlain);
    }
}

export function close(frame) {
    const editor = editors.get(frame);
    if (editor) {
        passOn(editor);
        editor.stop.abort();
        editor.observer?.disconnect();
        editors.delete(frame);
    }

    guard(false);
}

/** @param isBeginning The form has just opened. Whoever already writes in another field of it stays there. */
export function focus(frame, isBeginning) {
    const editor = editors.get(frame);
    const body = frame.contentDocument?.body;
    if (!body?.isContentEditable) {
        editor && (editor.enterLater = () => focus(frame, isBeginning));
        return;
    }

    if (isBeginning && editor?.host?.contains(document.activeElement)) {
        return;
    }

    enter(frame);
    if (editor?.range === null && !editor.wasFocused) {
        editor.wasFocused = true;
        const range = frame.contentDocument.createRange();
        range.setStart(body.firstElementChild ?? body, 0);
        range.collapse(true);
        select(frame, range);
    }
}

/** What stands there, or null while nobody has written anything. The browser writes the same content in its own way, which is no change. */
export function read(frame) {
    const editor = editors.get(frame);
    if (!frame.contentDocument?.body?.isContentEditable) {
        // Not there yet, so nobody has written anything. The caller keeps what it has.
        throw new Error("The page of the editor is not ready.");
    }

    stopWaiting(editor);
    if (!editor.isTouched) {
        return null;
    }

    tidy(editor);
    return frame.contentDocument.body.innerHTML;
}

export function readOwnHtml(frame) {
    const copy = frame.contentDocument.body.cloneNode(true);
    copy.querySelectorAll(".cowlook-signature, .cowlook-quote").forEach(element => element.remove());
    return copy.innerHTML;
}

export function insert(frame, html) {
    enter(frame);
    if (editors.get(frame).isPlain) {
        frame.contentDocument.execCommand("insertText", false, textOf(html));
        noteChange(editors.get(frame));
        return;
    }

    frame.contentDocument.execCommand("insertHTML", false, html);
    noteChange(editors.get(frame));
}

export function readOwnText(frame) {
    const copy = frame.contentDocument.body.cloneNode(true);
    copy.querySelectorAll(".cowlook-signature, .cowlook-quote, blockquote").forEach(element => element.remove());
    if (editors.get(frame).isPlain) {
        [...copy.children].filter(line => line.textContent.startsWith(">")).forEach(line => line.remove());
    }

    return copy.textContent;
}

export function execute(frame, command, value) {
    const page = frame.contentDocument;
    const editor = editors.get(frame);
    enter(frame);
    if (editor.range && (command === "link" || !frame.contentWindow.getSelection().rangeCount)) {
        select(frame, editor.range);
        editor.range = null;
    }

    if (command === "size") {
        setSize(page, value);
    } else if (command === "link") {
        insertLink(page, value);
    } else if (command === "table") {
        insertTable(page, ...value.split("x").map(Number));
    } else if (command === "changeTable") {
        changeTable(page, value);
    } else if (command === "formatBlock" && page.getSelection().anchorNode && closest(page.getSelection().anchorNode, "blockquote")) {
        page.execCommand("outdent");
    } else {
        page.execCommand(command, false, value ?? null);
    }

    noteChange(editor);
    showState(editor);
}

/** While people are suggested, the arrows and Enter choose one of them. */
export function holdKeys(frame, isHeld) {
    const editor = editors.get(frame);
    if (editor) {
        editor.holdsKeys = isHeld;
    }
}

/** Puts somebody in the place of what was typed after the @. Without an address it is only a name. */
export function mention(frame, name, address) {
    const editor = editors.get(frame), place = editor.mention, page = frame.contentDocument;
    editor.mention = null;
    editor.holdsKeys = false;
    if (!place?.node.isConnected) {
        return;
    }

    enter(frame);
    const range = page.createRange();
    range.setStart(place.node, place.start);
    range.setEnd(place.node, Math.min(place.end, place.node.length));
    select(frame, range);
    if (editor.isPlain || !address) {
        page.execCommand("insertText", false, `@${name} `);
    } else {
        const link = page.createElement("a");
        link.href = `mailto:${address}`;
        link.textContent = `@${name}`;
        page.execCommand("insertHTML", false, `${link.outerHTML}&nbsp;`);
    }

    noteChange(editor);
}

function findMention(editor) {
    const selection = editor.frame.contentWindow.getSelection(), node = selection.anchorNode;
    const found = selection.isCollapsed && node?.nodeType === Node.TEXT_NODE && !closest(node, "a[href]")
        ? /(?:^|[\s\u00a0(])@([^\s@\u00a0][^@\n]{0,40})$/.exec(node.data.slice(0, selection.anchorOffset)) : null;
    if (!found || found[1].split(/[\s\u00a0]/).length > 3) {
        endMention(editor);
        return;
    }

    const start = selection.anchorOffset - found[1].length - 1;
    editor.mention = { node, start, end: selection.anchorOffset };
    const range = editor.frame.contentDocument.createRange();
    range.setStart(node, start);
    range.setEnd(node, start + 1);
    const spot = range.getBoundingClientRect();
    tell(editor, "MentionAsync", found[1].replaceAll("\u00a0", " "), editor.frame.offsetLeft + spot.left, editor.frame.offsetTop + spot.bottom);
}

function endMention(editor) {
    if (editor.mention) {
        editor.mention = null;
        editor.holdsKeys = false;
        tell(editor, "MentionAsync", null, 0, 0);
    }
}

export function beginLink(frame) {
    const selection = frame.contentWindow.getSelection();
    const editor = editors.get(frame);
    editor.range = selection.rangeCount ? selection.getRangeAt(0).cloneRange() : null;
    const existing = selection.anchorNode && closest(selection.anchorNode, "a[href]");
    const text = selection.toString().trim();
    return existing ? existing.getAttribute("href") : /^(https?:\/\/|www\.)\S+$/i.test(text) ? text : "https://";
}

export function insertPicture(frame, address, name) {
    const image = frame.contentDocument.createElement("img");
    image.src = address;
    image.alt = name;
    enter(frame);
    frame.contentDocument.execCommand("insertHTML", false, image.outerHTML);
    noteChange(editors.get(frame));
}

export function setSignature(frame, html, isForced) {
    const editor = editors.get(frame);
    if (editor.isPlain) {
        html && insert(frame, html);
        return;
    }

    const body = frame.contentDocument?.body;
    if (!body) {
        return;
    }

    const old = body.querySelector(".cowlook-signature");
    if (old && !isForced && editor.signature !== null && old.innerHTML !== editor.signature) {
        return;
    }

    if (!old && !isForced && editor.signature) {
        // It was deleted on purpose.
        return;
    }

    if (!html) {
        old?.remove();
        editor.signature = "";
    } else {
        const block = old ?? frame.contentDocument.createElement("div");
        block.className = "cowlook-signature";
        block.innerHTML = html;
        if (!old) {
            const quote = body.querySelector(".cowlook-quote");
            const line = frame.contentDocument.createElement("div");
            line.append(frame.contentDocument.createElement("br"));
            quote ? quote.before(line, block) : body.append(line, block);
        }

        editor.signature = block.innerHTML;
    }

    noteChange(editor);
}

export function pick(frame, isInline) {
    const input = document.createElement("input");
    input.type = "file";
    input.multiple = true;
    if (isInline) {
        input.accept = "image/png,image/jpeg,image/gif,image/webp";
    }

    input.addEventListener("change", () => add(editors.get(frame), [...input.files], isInline));
    input.click();
}

export function watch(frame, host) {
    const editor = editors.get(frame);
    const signal = editor.stop.signal;
    editor.host = host;
    host.addEventListener("dragover", event => allowDrop(editor, event), { signal });
    host.addEventListener("dragleave", event => !host.contains(event.relatedTarget) && showDrop(editor, false), { signal });
    host.addEventListener("drop", event => drop(editor, event, false), { signal });
    host.addEventListener("keydown", event => handleCommand(editor, event), { signal });
}

export function upload(frame, key, address, headers) {
    const editor = editors.get(frame);
    const entry = files.get(key);
    if (!entry) {
        editor.callback.invokeMethodAsync("EndUpload", key, 0, "");
        return;
    }

    const request = entry.request = new XMLHttpRequest();
    let shown = 0;
    request.open("POST", address);
    Object.entries(headers).forEach(([name, value]) => request.setRequestHeader(name, value));
    request.setRequestHeader("Content-Type", entry.file.type || "application/octet-stream");
    request.upload.addEventListener("progress", event => {
        const percent = event.total ? Math.floor(event.loaded * 100 / event.total) : 0;
        if (percent !== shown) {
            shown = percent;
            tell(editor, "NoteProgress", key, percent);
        }
    });
    request.addEventListener("load", () => {
        if (request.status >= 200 && request.status < 300) {
            files.delete(key);
        }

        tell(editor, "EndUpload", key, request.status, request.responseText);
    });
    request.addEventListener("error", () => tell(editor, "EndUpload", key, 0, ""));
    request.send(entry.file);
}

export function forget(key) {
    files.get(key)?.request?.abort();
    files.delete(key);
}

export function guard(isNeeded) {
    if (isNeeded !== isGuarded) {
        isGuarded = isNeeded;
        (isNeeded ? addEventListener : removeEventListener)("beforeunload", ask);
    }
}

/** Into the text, where the caret was. The frame alone would take the keys and do nothing with them. */
function enter(frame) {
    frame.focus();
    frame.contentDocument.body.focus({ preventScroll: true });
}

function ask(event) {
    event.preventDefault();
}

function tell(editor, method, ...values) {
    // The component may be gone while a request still runs.
    if (editors.has(editor.frame)) {
        editor.callback.invokeMethodAsync(method, ...values);
    }
}

function put(editor, html, isPlain) {
    stopWaiting(editor);
    editor.isTouched = false;
    const body = editor.frame.contentDocument.body;
    editor.isPlain = isPlain;
    editor.frame.contentDocument.documentElement.toggleAttribute("data-plain", isPlain);
    body.innerHTML = html;
    editor.signature = body.querySelector(".cowlook-signature")?.innerHTML ?? null;
    editor.wasFocused = false;
}

function noteChange(editor) {
    clearTimeout(editor.timer);
    editor.isTouched = true;
    editor.timer = setTimeout(() => passOn(editor), 400);
}

/** Tells .NET at once what waits for a pause. Whoever leaves the text with a click may leave the whole message with it. */
function passOn(editor) {
    if (editor.timer) {
        stopWaiting(editor);
        tidy(editor);
        tell(editor, "ChangeAsync", editor.frame.contentDocument.body.innerHTML);
    }
}

function stopWaiting(editor) {
    clearTimeout(editor.timer);
    editor.timer = 0;
}

/** The browser copies the look of this page into what it inserts. In the dark theme that would send white text on white. */
function tidy(editor) {
    const body = editor.frame.contentDocument.body;
    const own = editor.frame.contentWindow.getComputedStyle(body);
    body.querySelectorAll("[style]").forEach(element => {
        const style = element.style;
        if (style.color === own.color || style.color === "canvastext") {
            style.removeProperty("color");
        }

        if (style.backgroundColor === own.backgroundColor || style.backgroundColor === "canvas") {
            style.removeProperty("background-color");
        }

        if (style.fontSize === "12pt" && element.tagName === "IMG") {
            style.removeProperty("font-size");
        }

        if (!element.getAttribute("style")) {
            element.removeAttribute("style");
        }
    });
}

function showState(editor) {
    const page = editor.frame.contentDocument;
    const state = Toggles.filter(command => page.queryCommandState(command));
    if (findCell(page)) {
        state.push("table");
    }

    if (state.join() !== editor.state) {
        editor.state = state.join();
        tell(editor, "ShowState", state);
    }
}

const CellStyle = "border: 1px solid #a5afbd; padding: 4px 8px; min-width: 50px; vertical-align: top";

function insertTable(page, columns, rows) {
    const line = `<tr>${`<td style="${CellStyle}"><br></td>`.repeat(columns)}</tr>`;
    page.execCommand("insertHTML", false, `<table data-new="" style="border-collapse: collapse"><tbody>${line.repeat(rows)}</tbody></table><div><br></div>`);
    const table = page.querySelector("table[data-new]");
    table?.removeAttribute("data-new");
    if (table) {
        page.getSelection().collapse(table.querySelector("td"), 0);
    }
}

/** The cell with the caret. The tables of a quoted message hold its layout and are left alone. */
function findCell(page) {
    const place = page.getSelection().anchorNode;
    return place && !closest(place, ".cowlook-quote") ? closest(place, "td, th") : null;
}

/** Which cell lies on each place of a table, whatever it spans. */
function readGrid(table) {
    const grid = [...table.rows].map(() => []);
    [...table.rows].forEach((row, y) => [...row.cells].forEach(cell => {
        let x = 0;
        while (grid[y][x]) x++;
        for (let down = 0; down < (cell.rowSpan || 1) && y + down < grid.length; down++) {
            for (let right = 0; right < cell.colSpan; right++) grid[y + down][x + right] = cell;
        }
    }));
    return grid;
}

/**
 * One row or column more or less where the caret is. The table is changed in a copy that takes its place as one step, so that it can be
 * undone like everything else.
 */
function changeTable(page, change) {
    const current = findCell(page);
    if (!current) {
        return;
    }

    const original = current.closest("table");
    const table = original.cloneNode(true);
    const cell = table.querySelectorAll("td, th")[[...original.querySelectorAll("td, th")].indexOf(current)];
    const grid = readGrid(table);
    const y = grid.findIndex(row => row.includes(cell)), x = grid[y].indexOf(cell);
    const empty = model => {
        const copy = model.cloneNode(false);
        copy.removeAttribute("rowspan");
        copy.innerHTML = "<br>";
        return copy;
    };
    const nextOwn = (row, from) => grid[row].slice(from).find(other => other.parentElement === table.rows[row]) ?? null;
    let caret = cell;
    if (change === "deleteTable") {
        caret = null;
    } else if (change === "rowAbove" || change === "rowBelow") {
        const at = change === "rowAbove" ? y : y + (cell.rowSpan || 1);
        const row = table.rows[y].cloneNode(false);
        for (let place = 0; place < grid[y].length;) {
            const model = grid[y][place], above = grid[at - 1]?.[place];
            if (above && above === grid[at]?.[place]) {
                above.rowSpan++;
                place += above.colSpan;
            } else {
                row.append(empty(model));
                place += model.colSpan;
            }
        }

        at < grid.length ? table.rows[at].before(row) : table.rows[at - 1].after(row);
        caret = row.cells[0] ?? cell;
    } else if (change === "columnBefore" || change === "columnAfter") {
        const at = change === "columnBefore" ? x : x + cell.colSpan;
        const wider = new Set();
        grid.forEach((places, row) => {
            const before = places[at - 1], after = places[at];
            if (before && before === after) {
                before.colSpan += wider.has(before) ? 0 : 1;
                wider.add(before);
            } else if (before ?? after) {
                const added = empty(places[at === 0 ? at : at - 1] ?? after);
                added.removeAttribute("colspan");
                const next = nextOwn(row, at);
                next ? next.before(added) : table.rows[row].append(added);
                caret = row === y ? added : caret;
            }
        });
    } else if (change === "deleteRow") {
        new Set(grid[y]).forEach(other => {
            if (other.rowSpan > 1) {
                other.rowSpan--;
                if (other.parentElement === table.rows[y]) {
                    const next = nextOwn(y + 1, grid[y].lastIndexOf(other) + 1);
                    next ? next.before(other) : table.rows[y + 1].append(other);
                }
            }
        });
        table.rows[y].remove();
        caret = grid[y + 1]?.[x] ?? grid[y - 1]?.[x];
    } else {
        new Set(grid.map(places => places[x])).forEach(other => other && (other.colSpan > 1 ? other.colSpan-- : other.remove()));
        caret = grid[y][x + 1] ?? grid[y][x - 1];
    }

    const range = page.createRange();
    range.selectNode(original);
    const selection = page.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
    if (!caret || !table.contains(caret)) {
        page.execCommand("delete");
        original.isConnected && original.remove();
        return;
    }

    caret.setAttribute("data-new", "");
    page.execCommand("insertHTML", false, table.outerHTML);
    original.isConnected && original.replaceWith(table);
    const target = page.querySelector("td[data-new], th[data-new]");
    page.querySelectorAll("[data-new]").forEach(element => element.removeAttribute("data-new"));
    target && selection.collapse(target, 0);
}

/** To the next or the previous cell. Behind the last one there is a new row. */
function leaveCell(page, cell, isBackwards) {
    const table = cell.closest("table");
    const cells = [...table.querySelectorAll("td, th")].filter(other => other.closest("table") === table);
    let target = cells[cells.indexOf(cell) + (isBackwards ? -1 : 1)];
    if (!target && !isBackwards) {
        const row = cell.parentElement.cloneNode(true);
        [...row.children].forEach(copy => copy.innerHTML = "<br>");
        cell.parentElement.after(row);
        target = row.firstElementChild;
    }
    if (target) {
        const selection = page.getSelection();
        selection.selectAllChildren(target);
        if (!target.textContent) {
            selection.collapseToStart();
        }
    }
}

/** The page is dark only if nobody has chosen colours for a white one. */
function follow(editor) {
    const workspace = editor.frame.closest(".cl-workspace");
    const body = editor.frame.contentDocument.body;
    const hasColours = () => /(color|background|bgcolor)\s*[:=]/i.test(body.innerHTML);
    const paint = () => {
        const isDark = getComputedStyle(workspace).colorScheme === "dark" || (getComputedStyle(workspace).colorScheme !== "light" && matchMedia("(prefers-color-scheme: dark)").matches);
        editor.frame.contentDocument.documentElement.toggleAttribute("data-dark", isDark && !hasColours());
    };
    paint();
    editor.observer = new MutationObserver(paint);
    editor.observer.observe(workspace, { attributes: true, attributeFilter: ["data-cl-theme"] });
}

function handleKey(editor, event) {
    if (editor.holdsKeys && ["ArrowDown", "ArrowUp", "Enter", "Tab", "Escape"].includes(event.key) && !event.ctrlKey && !event.metaKey) {
        event.preventDefault();
        event.stopPropagation();
        tell(editor, "MentionKeyAsync", event.key);
        return;
    }

    handleCommand(editor, event);
    if (event.key === "Tab" && !event.ctrlKey && !event.altKey && !event.metaKey) {
        const page = editor.frame.contentDocument;
        const place = page.getSelection().anchorNode;
        const isInList = place && closest(place, "li");
        const cell = findCell(page);
        if (cell) {
            event.preventDefault();
            leaveCell(page, cell, event.shiftKey);
            noteChange(editor);
        } else if (isInList) {
            event.preventDefault();
            page.execCommand(event.shiftKey ? "outdent" : "indent");
        } else if (!event.shiftKey) {
            event.preventDefault();
            page.execCommand("insertText", false, "\u2003");
        }
    } else if (event.altKey && event.key === "F10") {
        event.preventDefault();
        tell(editor, "CommandAsync", "tools");
    }
}

function handleCommand(editor, event) {
    const hasControl = event.ctrlKey || event.metaKey;
    if (editor.isPlain && hasControl && ["b", "i", "u", "k"].includes(event.key.toLowerCase())) {
        event.preventDefault();
        return;
    }

    const command = hasControl && event.key === "Enter" ? "send" : hasControl && event.key.toLowerCase() === "s" ? "save" : hasControl && event.key.toLowerCase() === "k" ? "link"
        : event.key === "Escape" && !event.defaultPrevented && event.view === editor.frame.contentWindow ? "close" : null;
    if (command) {
        event.preventDefault();
        event.stopPropagation();
        tell(editor, "CommandAsync", command);
    }
}

function setSize(page, size) {
    // The browser knows only seven sizes. The largest marks the place, and the wanted one replaces it.
    page.execCommand("styleWithCSS", false, false);
    page.execCommand("fontSize", false, "7");
    page.execCommand("styleWithCSS", false, true);
    page.querySelectorAll('font[size="7"]').forEach(mark => {
        const span = page.createElement("span");
        span.style.fontSize = size;
        [...mark.attributes].filter(attribute => attribute.name !== "size").forEach(attribute => span.setAttribute(attribute.name, attribute.value));
        span.append(...mark.childNodes);
        span.querySelectorAll("[style]").forEach(inner => inner.style.removeProperty("font-size"));
        mark.replaceWith(span);
        const range = page.createRange();
        range.selectNodeContents(span);
        page.getSelection().removeAllRanges();
        page.getSelection().addRange(range);
    });
}

function insertLink(page, address) {
    address = address.trim();
    if (!address || address === "https://") {
        page.execCommand("unlink");
        return;
    }

    const target = /^(https?:|mailto:|tel:)/i.test(address) ? address : /^[^\s@/]+@[^\s@/]+$/.test(address) ? `mailto:${address}` : `https://${address}`;
    if (page.getSelection().isCollapsed && !closest(page.getSelection().anchorNode, "a[href]")) {
        const link = page.createElement("a");
        link.href = target;
        link.textContent = address;
        page.execCommand("insertHTML", false, link.outerHTML);
    } else {
        page.execCommand("createLink", false, target);
    }
}

function paste(editor, event) {
    const data = event.clipboardData;
    const page = editor.frame.contentDocument;
    const html = data.getData("text/html");
    const pasted = [...data.files];
    if (pasted.length && !html) {
        event.preventDefault();
        pasted.forEach(file => add(editor, [file], !editor.isPlain && file.type.startsWith("image/")));
        return;
    }

    if (editor.isPlain) {
        event.preventDefault();
        page.execCommand("insertText", false, data.getData("text/plain"));
        return;
    }

    if (html) {
        event.preventDefault();
        page.execCommand("insertHTML", false, clean(html));
    } else if (/^https?:\/\/\S+$/.test(data.getData("text/plain").trim())) {
        // A pasted address becomes a link, as everywhere else.
        event.preventDefault();
        if (page.getSelection().isCollapsed) {
            insertLink(page, data.getData("text/plain"));
        } else {
            page.execCommand("createLink", false, data.getData("text/plain").trim());
        }
    }
}

/** The text of a stored template or signature, line by line. */
function textOf(html) {
    const page = new DOMParser().parseFromString(html, "text/html");
    page.querySelectorAll("br").forEach(line => line.replaceWith("\n"));
    page.querySelectorAll("div, p, li, tr").forEach(block => block.append("\n"));
    return page.body.textContent.replace(/\n{2,}$/, "\n").trimEnd();
}

/** Reduces foreign markup to what a mail may contain. The document is never shown, so nothing in it loads or runs. */
function clean(html) {
    const source = new DOMParser().parseFromString(html, "text/html");
    const copy = node => {
        if (node.nodeType === Node.TEXT_NODE) {
            return document.createTextNode(node.data);
        }

        if (node.nodeType !== Node.ELEMENT_NODE || Dropped.has(node.tagName.toUpperCase())) {
            return null;
        }

        if (node.tagName === "IMG") {
            return node.alt ? document.createTextNode(node.alt) : null;
        }

        const target = Kept.has(node.tagName) ? document.createElement(node.tagName) : document.createDocumentFragment();
        if (target.nodeType === Node.ELEMENT_NODE) {
            for (const name of Styles) {
                const value = node.style.getPropertyValue(name);
                if (value && !/url\(|expression|var\(|windowtext/i.test(value)) {
                    target.style.setProperty(name, value);
                }
            }

            for (const name of ["colspan", "rowspan", "align", "valign", "start", "type"]) {
                if (node.hasAttribute(name)) {
                    target.setAttribute(name, node.getAttribute(name));
                }
            }

            const address = node.getAttribute("href");
            if (node.tagName === "A" && address && /^(https?:|mailto:|tel:)/i.test(address)) {
                target.setAttribute("href", address);
            }
        }

        for (const child of node.childNodes) {
            const kept = copy(child);
            kept && target.append(kept);
        }

        return target;
    };
    const result = document.createElement("div");
    result.append(copy(source.body));
    return (result.firstElementChild?.tagName === "BODY" ? result.firstElementChild : result).innerHTML;
}

function add(editor, chosen, isInline) {
    const added = chosen.map(file => {
        const key = nextFile++;
        files.set(key, { file });
        return { key, name: file.name || "file", size: file.size, isInline: isInline && /^image\/(png|jpeg|gif|webp)$/.test(file.type) };
    });
    if (added.length) {
        tell(editor, "AddFilesAsync", added);
    }
}

function allowDrop(editor, event) {
    if (event.dataTransfer.types.includes("Files")) {
        event.preventDefault();
        showDrop(editor, true);
    }
}

function showDrop(editor, isOver) {
    if (editor.isOver !== isOver) {
        editor.isOver = isOver;
        tell(editor, "ShowDrop", isOver);
    }
}

function drop(editor, event, isInText) {
    showDrop(editor, false);
    const dropped = [...event.dataTransfer.files];
    if (dropped.length) {
        event.preventDefault();
        event.stopPropagation();
        dropped.forEach(file => add(editor, [file], isInText && !editor.isPlain));
    }
}

function closest(node, selector) {
    return (node.nodeType === Node.ELEMENT_NODE ? node : node.parentElement)?.closest(selector) ?? null;
}

function select(frame, range) {
    const selection = frame.contentWindow.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
}
