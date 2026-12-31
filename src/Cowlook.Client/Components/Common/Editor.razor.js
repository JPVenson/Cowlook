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
img[data-cl-src][src^="data:"]{min-inline-size:48px;min-block-size:32px;outline:1px dashed #8a94a3;outline-offset:-1px}
html[data-plain] body{font:11pt/1.5 ui-monospace,"Cascadia Mono",Consolas,"Courier New",monospace}
</style></head><body contenteditable="true" spellcheck="true"></body></html>`;

const Toggles = ["bold", "italic", "underline", "strikeThrough", "insertUnorderedList", "insertOrderedList", "justifyCenter", "justifyRight"];
const Kept = new Set(["A", "ABBR", "B", "BLOCKQUOTE", "BR", "CAPTION", "CODE", "COL", "COLGROUP", "DD", "DEL", "DIV", "DL", "DT", "EM", "FONT", "H1", "H2", "H3", "H4", "H5", "H6", "HR", "I", "INS",
    "LI", "OL", "P", "PRE", "Q", "S", "SMALL", "SPAN", "STRIKE", "STRONG", "SUB", "SUP", "TABLE", "TBODY", "TD", "TFOOT", "TH", "THEAD", "TR", "U", "UL"]);
const Dropped = new Set(["STYLE", "SCRIPT", "META", "LINK", "TITLE", "NOSCRIPT", "TEMPLATE", "OBJECT", "EMBED", "IFRAME", "SVG", "MATH", "FORM", "INPUT", "BUTTON", "SELECT", "TEXTAREA", "VIDEO", "AUDIO"]);
const Styles = ["color", "background-color", "font-weight", "font-style", "font-size", "font-family", "text-decoration", "text-align", "vertical-align", "border", "border-collapse", "padding", "width",
    "list-style-type", "white-space"];

// Each on a line of its own in the HTML. White space beside them is never seen.
const Blocks = new Set(["ADDRESS", "ARTICLE", "ASIDE", "BLOCKQUOTE", "CAPTION", "CENTER", "COL", "COLGROUP", "DD", "DIV", "DL", "DT", "FIGCAPTION", "FIGURE", "FOOTER", "H1", "H2", "H3", "H4", "H5", "H6",
    "HEADER", "HR", "LI", "MAIN", "NAV", "OL", "P", "PRE", "SECTION", "STYLE", "TABLE", "TBODY", "TD", "TFOOT", "TH", "THEAD", "TR", "UL"]);

/** Nothing. Stands for a picture from the Internet, for which this page must not ask itself. */
const Blank = "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7";

/** Wider pictures are narrowed when they are inserted, because the window of a recipient would be too small for them. */
const WidestPicture = 640;

/** Stands for a signature somebody has changed or deleted. No signature looks like it. */
const Changed = "\0";

export function open(frame, html, isPlain, callback) {
    const editor = { frame, callback, timer: 0, signature: null, source: null, range: null, state: "", stop: new AbortController() };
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
        frame.contentWindow.addEventListener("scroll", () => framePicture(editor), { passive: true });
        addEventListener("resize", () => framePicture(editor), { signal: editor.stop.signal });
        page.addEventListener("dragover", event => allowDrop(editor, event));
        page.addEventListener("dragleave", () => showDrop(editor, false));
        page.addEventListener("drop", event => drop(editor, event, true));
        page.body.addEventListener("click", event => {
            if (event.target.tagName === "IMG") {
                choosePicture(editor, event.target);
            }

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
        if (!editor.source) {
            put(editor, html, isPlain);
        }

        follow(editor);
        editor.enterLater?.();
    }, { once: true });
    frame.srcdoc = Page;
}

export function load(frame, html, isPlain) {
    const editor = editors.get(frame);
    if (editor && frame.contentDocument?.body) {
        hideSource(editor);
        put(editor, html, isPlain);
    }
}

export function close(frame) {
    const editor = editors.get(frame);
    if (editor) {
        passOn(editor);
        editor.source?.stop.abort();
        editor.layer?.remove();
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
    if (editor?.source) {
        if (!isBeginning || !editor.host?.contains(document.activeElement)) {
            enter(frame);
        }

        return;
    }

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
    if (!editor.source && !frame.contentDocument?.body?.isContentEditable) {
        // Not there yet, so nobody has written anything. The caller keeps what it has.
        throw new Error("The page of the editor is not ready.");
    }

    stopWaiting(editor);
    return editor.isTouched ? write(editor) : null;
}

export function readOwnHtml(frame) {
    const copy = copyText(editors.get(frame));
    copy.querySelectorAll(".cowlook-signature, .cowlook-quote").forEach(element => element.remove());
    return textIn(copy);
}

/**
 * Shows the text as HTML in a field of its own.
 * @param raw What somebody has written there before, or null to begin with what the editor shows.
 */
export function openSource(frame, area, raw) {
    const editor = editors.get(frame);
    if (editor.source) {
        return;
    }

    const stop = new AbortController(), signal = stop.signal;
    if (raw === null) {
        endMention(editor);
        tidy(editor);
        area.value = format(textIn(frame.contentDocument.body));
    } else {
        area.value = raw;
    }

    const signature = findSignature(parse(area.value));
    editor.source = {
        area, stop,
        shown: raw === null ? area.value : null,
        signature: raw === null ? carry(findSignature(frame.contentDocument.body), editor.signature, signature) : signature
    };
    area.addEventListener("input", () => noteChange(editor), { signal });
    area.addEventListener("blur", () => passOn(editor), { signal });
    area.addEventListener("keydown", event => handleSourceKey(editor, event), { signal });
    area.addEventListener("dragover", event => allowDrop(editor, event), { signal });
    area.addEventListener("dragleave", () => showDrop(editor, false), { signal });
    area.addEventListener("drop", event => drop(editor, event, true), { signal });
    area.addEventListener("paste", event => {
        const pasted = [...event.clipboardData.files];
        if (pasted.length && !event.clipboardData.getData("text/plain")) {
            event.preventDefault();
            pasted.forEach(file => add(editor, [file], file.type.startsWith("image/")));
        }
    }, { signal });
    [frame.hidden, area.hidden] = [true, false];
    framePicture(editor);
    area.setSelectionRange(0, 0);
    area.scrollTop = 0;
    if (raw === null) {
        area.focus();
    }
}

/** What somebody has written as HTML, or nothing if it is still what the editor has made of its text. */
export function readSource(frame) {
    const editor = editors.get(frame);
    stopWaiting(editor);
    return isRewritten(editor) ? [editor.source.area.value] : [];
}

/** @param html What the server has made of the HTML, or null if nobody has changed it. */
export function closeSource(frame, html) {
    const editor = editors.get(frame), source = editor.source;
    hideSource(editor);
    if (html !== null) {
        const written = findSignature(parse(source.area.value));
        put(editor, html, false);
        editor.isTouched = true;
        editor.signature = carry(written, source.signature, editor.signature);
    }

    focus(frame, false);
}

export function insert(frame, html) {
    const editor = editors.get(frame);
    if (editor.source) {
        insertSource(editor, format(html));
        return;
    }

    enter(frame);
    if (editor.isPlain) {
        frame.contentDocument.execCommand("insertText", false, textOf(html));
        noteChange(editor);
        return;
    }

    frame.contentDocument.execCommand("insertHTML", false, hidePictures(html));
    showPictures(editor);
    noteChange(editor);
}

export function readOwnText(frame) {
    const copy = copyText(editors.get(frame));
    copy.querySelectorAll(".cowlook-signature, .cowlook-quote, blockquote, style, script, title").forEach(element => element.remove());
    if (editors.get(frame).isPlain) {
        [...copy.children].filter(line => line.textContent.startsWith(">")).forEach(line => line.remove());
    }

    return copy.textContent;
}

export function execute(frame, command, value) {
    const page = frame.contentDocument;
    const editor = editors.get(frame);
    enter(frame);
    if (editor.range && (command === "link" || command === "changePicture" || !frame.contentWindow.getSelection().rangeCount)) {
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
    } else if (command === "changePicture") {
        changePicture(editor, value);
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

/** What the chosen picture shows, in words. The place is kept until the new words come. */
export function beginPictureText(frame) {
    const editor = editors.get(frame), image = findPicture(frame.contentDocument);
    if (!image) {
        return null;
    }

    editor.range = frame.contentWindow.getSelection().getRangeAt(0).cloneRange();
    return image.alt;
}

export async function insertPicture(frame, address, name) {
    const image = new Image();
    image.src = address;
    image.alt = name;
    await image.decode().catch(() => { });
    if (image.naturalWidth > WidestPicture) {
        image.setAttribute("width", WidestPicture);
    }

    if (editors.get(frame).source) {
        insertSource(editors.get(frame), image.outerHTML);
        return;
    }

    enter(frame);
    frame.contentDocument.execCommand("insertHTML", false, image.outerHTML);
    noteChange(editors.get(frame));
}

/** @returns Whether another one would come now, but somebody has changed the one that is there. */
export function setSignature(frame, html, isForced) {
    const editor = editors.get(frame);
    if (editor.isPlain) {
        html && insert(frame, html);
        return false;
    }

    if (editor.source && isRewritten(editor)) {
        const page = parse(editor.source.area.value);
        if (!replaceSignature(page, editor.source, html, isForced)) {
            return isAnother(page, editor.source, html);
        }

        editor.source.area.value = page.innerHTML;
        noteChange(editor);
        return false;
    }

    const body = frame.contentDocument?.body;
    if (!body) {
        return false;
    }

    if (!replaceSignature(body, editor, html, isForced)) {
        return isAnother(body, editor, html);
    }

    showPictures(editor);

    if (editor.source) {
        const area = editor.source.area;
        area.value = format(textIn(body));
        editor.source.shown = area.value;
        editor.source.signature = carry(findSignature(body), editor.signature, findSignature(parse(area.value)));
    }

    noteChange(editor);
    return false;
}

/** The white space between blocks is another one in the HTML. */
function isAnother(body, known, html) {
    const bare = text => (text ?? "").replace(/\s+/g, "");
    return findSignature(body) !== null && bare(parse(html).innerHTML) !== bare(known.signature);
}

/**
 * @param known Holds what the signature was when cowlook wrote it.
 * @returns Whether there is another one now.
 */
function replaceSignature(body, known, html, isForced) {
    const old = body.querySelector(".cowlook-signature");
    if (old && !isForced && known.signature !== null && textIn(old) !== known.signature) {
        return false;
    }

    if (!old && !isForced && known.signature) {
        // It was deleted on purpose.
        return false;
    }

    if (!html) {
        old?.remove();
        known.signature = "";
    } else {
        const block = old ?? body.ownerDocument.createElement("div");
        block.className = "cowlook-signature";
        block.innerHTML = body.isContentEditable ? hidePictures(html) : html;
        if (!old) {
            const quote = body.querySelector(".cowlook-quote");
            const line = body.ownerDocument.createElement("div");
            line.append(body.ownerDocument.createElement("br"));
            quote ? quote.before(line, block) : body.append(line, block);
        }

        known.signature = textIn(block);
    }

    return true;
}

function findSignature(body) {
    const block = body.querySelector(".cowlook-signature");
    return block && textIn(block);
}

/** What to know about the signature after the whole text was written anew. Whoever has changed it keeps it when the sender changes. */
const carry = (before, known, after) => before === known ? after : before === null || known === null ? known : Changed;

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
    const area = editors.get(frame)?.source?.area;
    if (area) {
        area.focus();
        return;
    }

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
    body.innerHTML = hidePictures(html);
    showPictures(editor);
    editor.signature = findSignature(body);
    editor.wasFocused = false;
    editor.paint?.();
    framePicture(editor);
}

/** The text as it is now, for .NET. */
function write(editor) {
    if (isRewritten(editor)) {
        return editor.source.area.value;
    }

    tidy(editor);
    return textIn(editor.frame.contentDocument.body);
}

/** Puts nothing in the place of pictures from the Internet, before the page of the editor gets the text. */
function hidePictures(html) {
    if (!/<img/i.test(html) || !html.includes("//")) {
        return html;
    }

    const page = parse(html);
    page.querySelectorAll("img[src]").forEach(image => {
        const address = image.getAttribute("src");
        if (/^(https?:)?\/\//i.test(address)) {
            image.setAttribute("data-cl-src", address);
            image.setAttribute("src", Blank);
        }
    });
    return page.innerHTML;
}

/** What is in an element, with the pictures as they leave. */
function textIn(element) {
    const html = element.innerHTML;
    if (!html.includes("data-cl-src=")) {
        return html;
    }

    const page = parse(html);
    page.querySelectorAll("img[data-cl-src]").forEach(image => {
        image.setAttribute("src", image.getAttribute("data-cl-src"));
        image.removeAttribute("data-cl-src");
    });
    return page.innerHTML;
}

/** Whoever puts a picture into a text wants to see it. It comes through cowlook. Those of a quote are somebody else's, and their server would hear of it. */
async function showPictures(editor) {
    const images = [...editor.frame.contentDocument.querySelectorAll("img[data-cl-src]")].filter(image => image.getAttribute("src") === Blank && !image.closest(".cowlook-quote"));
    const addresses = [...new Set(images.map(image => image.getAttribute("data-cl-src")))];
    if (addresses.length === 0) {
        return;
    }

    const urls = await editor.callback.invokeMethodAsync("ShowPicturesAsync", addresses).catch(() => []);
    images.forEach(image => {
        const url = urls[addresses.indexOf(image.getAttribute("data-cl-src"))];
        if (url) {
            image.addEventListener("error", () => image.setAttribute("src", Blank), { once: true });
            image.setAttribute("src", url);
        }
    });
}

/** Nothing in it loads or runs. */
function parse(html) {
    const page = document.implementation.createHTMLDocument("");
    page.body.innerHTML = html;
    return page.body;
}

const isRewritten = editor => editor.source !== null && editor.source.area.value !== editor.source.shown;

const copyText = editor => isRewritten(editor) ? parse(editor.source.area.value) : editor.frame.contentDocument.body.cloneNode(true);

function hideSource(editor) {
    const source = editor.source;
    if (source) {
        source.stop.abort();
        editor.source = null;
        [editor.frame.hidden, source.area.hidden] = [false, true];
    }
}

/** As one step that can be undone. */
function insertSource(editor, text) {
    const area = editor.source.area;
    area.focus();
    if (!document.execCommand("insertText", false, text)) {
        area.setRangeText(text, area.selectionStart, area.selectionEnd, "end");
    }

    noteChange(editor);
}

function handleSourceKey(editor, event) {
    handleCommand(editor, event);
    if (event.altKey && event.key === "F10") {
        event.preventDefault();
        tell(editor, "CommandAsync", "tools");
    }
}

/** Blocks on lines of their own, indented. Only white space that nobody sees is added or taken away, so doing it again changes nothing. */
function format(html) {
    const lines = [];
    const isBlock = node => Blocks.has(node.tagName) && !/inline/.test(node.style.display);
    const print = node => {
        const holder = node.ownerDocument.createElement("div");
        holder.append(node.cloneNode(true));
        return holder.innerHTML;
    };
    const list = (nodes, indent) => {
        let line = "";
        const end = () => {
            line = line.replace(/^[ \t\r\n\f]+|[ \t\r\n\f]+$/g, "");
            line && lines.push(indent + line);
            line = "";
        };
        for (const node of nodes) {
            if (!isBlock(node)) {
                line += print(node);
                continue;
            }

            end();
            const shell = node.cloneNode(false).outerHTML, tail = `</${node.localName}>`;
            if (node.tagName === "PRE" || /pre|break-spaces/.test(node.style.whiteSpace) || ![...node.childNodes].some(isBlock)) {
                lines.push(indent + node.outerHTML);
            } else {
                lines.push(indent + shell.slice(0, -tail.length));
                list(node.childNodes, `${indent}  `);
                lines.push(indent + tail);
            }
        }

        end();
    };
    list(parse(html).childNodes, "");
    return lines.join("\n");
}

function noteChange(editor) {
    clearTimeout(editor.timer);
    editor.isTouched = true;
    framePicture(editor);
    editor.timer = setTimeout(() => passOn(editor), 400);
}

/** Tells .NET at once what waits for a pause. Whoever leaves the text with a click may leave the whole message with it. */
function passOn(editor) {
    if (editor.timer) {
        stopWaiting(editor);
        tell(editor, "ChangeAsync", write(editor));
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

    const picture = findPicture(page);
    if (picture) {
        state.push(`picture:${picture.src === Blank ? 0 : picture.naturalWidth}`);
    }

    framePicture(editor, picture);

    if (state.join() !== editor.state) {
        editor.state = state.join();
        tell(editor, "ShowState", state);
    }
}

/** The only thing that is selected. A picture that is selected with the keys counts as well. */
function findPicture(page) {
    const selection = page.getSelection();
    // Firefox counts the words of a picture among those of a selection, but not among those of a range.
    if (selection.isCollapsed || selection.getRangeAt(0).toString().trim()) {
        return null;
    }

    const chosen = [...page.body.querySelectorAll("img")].filter(image => selection.containsNode(image));
    return chosen.length === 1 ? chosen[0] : null;
}

function choosePicture(editor, image) {
    const range = image.ownerDocument.createRange();
    range.selectNode(image);
    select(editor.frame, range);
    showState(editor);
}

/** In the place of the old one as one step, so that it can be undone like everything else. */
function changePicture(editor, change) {
    const page = editor.frame.contentDocument, old = findPicture(page);
    if (!old) {
        return;
    }

    choosePicture(editor, old);
    if (change === "remove") {
        page.execCommand("delete");
        old.isConnected && old.remove();
        return;
    }

    const image = old.cloneNode(false), [name, value] = [change.slice(0, change.indexOf(":")), change.slice(change.indexOf(":") + 1)];
    if (name === "width") {
        // The height follows, in every program.
        ["width", "height"].forEach(side => {
            image.removeAttribute(side);
            image.style.removeProperty(side);
        });
        image.getAttribute("style") || image.removeAttribute("style");
        value && image.setAttribute("width", value);
    } else {
        image.alt = value;
    }

    image.setAttribute("data-new", "");
    page.execCommand("insertHTML", false, image.outerHTML);
    old.isConnected && old.replaceWith(image);
    const now = page.querySelector("img[data-new]");
    if (now) {
        now.removeAttribute("data-new");
        now.addEventListener("load", () => framePicture(editor), { once: true });
        choosePicture(editor, now);
    }
}

/** A line around the chosen picture with a corner to drag. Everything it does is in the menu as well, so nobody needs it. */
function framePicture(editor, image = editor.source ? null : findPicture(editor.frame.contentDocument)) {
    if (!image) {
        editor.layer?.remove();
        editor.layer = null;
        return;
    }

    if (!editor.layer) {
        editor.layer = document.createElement("div");
        editor.layer.className = "cl-picture-layer";
        editor.layer.setAttribute("aria-hidden", "true");
        editor.layer.innerHTML = "<div><span></span></div>";
        editor.layer.querySelector("span").addEventListener("pointerdown", event => dragPicture(editor, event));
        editor.frame.after(editor.layer);
    }

    const { frame, layer } = editor, box = image.getBoundingClientRect();
    Object.assign(layer.style, { left: `${frame.offsetLeft}px`, top: `${frame.offsetTop}px`, width: `${frame.clientWidth}px`, height: `${frame.clientHeight}px` });
    Object.assign(layer.firstElementChild.style, { left: `${box.left}px`, top: `${box.top}px`, width: `${box.width}px`, height: `${box.height}px` });
}

function dragPicture(editor, event) {
    const image = findPicture(editor.frame.contentDocument), handle = event.currentTarget;
    if (!image) {
        return;
    }

    event.preventDefault();
    handle.setPointerCapture(event.pointerId);
    const start = image.getBoundingClientRect(), before = image.getAttribute("style"), widest = image.ownerDocument.body.clientWidth - 32;
    const direction = getComputedStyle(image.parentElement).direction === "rtl" ? -1 : 1;
    let width = Math.round(start.width);
    const move = moved => {
        width = Math.round(Math.min(Math.max(start.width + (moved.clientX - event.clientX) * direction, 16), widest));
        Object.assign(image.style, { width: `${width}px`, height: "auto" });
        framePicture(editor, image);
    };
    const end = ended => {
        handle.removeEventListener("pointermove", move);
        before === null ? image.removeAttribute("style") : image.setAttribute("style", before);
        if (ended.type === "pointerup" && width !== Math.round(start.width)) {
            changePicture(editor, `width:${width}`);
            noteChange(editor);
        }

        framePicture(editor);
        enter(editor.frame);
    };
    handle.addEventListener("pointermove", move);
    handle.addEventListener("pointerup", end, { once: true });
    handle.addEventListener("pointercancel", end, { once: true });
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
    editor.paint = paint;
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
    if ((editor.isPlain || editor.source) && hasControl && ["b", "i", "u", "k"].includes(event.key.toLowerCase())) {
        event.preventDefault();
        return;
    }

    const command = hasControl && event.key === "Enter" ? "send" : hasControl && event.key.toLowerCase() === "s" ? "save" : hasControl && event.key.toLowerCase() === "k" ? "link"
        : event.key === "Escape" && !event.defaultPrevented && (event.view === editor.frame.contentWindow || event.target === editor.source?.area) ? "close" : null;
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
