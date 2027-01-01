// A page of its own for the printer: the header of the message and its cleaned document. Scripts cannot run in it because of the content policy.
// Without lines the page has a header of its own.
export function print(html, title, lines) {
    const frame = document.createElement("iframe");
    // No scripts, whatever the content policy says. Printing counts as a dialog.
    frame.setAttribute("sandbox", "allow-same-origin allow-modals");
    frame.style.cssText = "position:fixed;inline-size:0;block-size:0;border:0";
    frame.addEventListener("load", () => {
        const page = frame.contentDocument;
        const header = page.createElement("div");
        header.style.cssText = "font:11pt/1.5 Arial,sans-serif;color:#000;border-bottom:1px solid #999;margin-bottom:12pt;padding-bottom:8pt";
        const heading = page.createElement("h1");
        heading.style.cssText = "font-size:15pt;margin:0 0 6pt";
        heading.textContent = title;
        header.append(heading);
        for (const [name, value] of lines ?? []) {
            const line = page.createElement("div");
            const label = page.createElement("strong");
            label.textContent = `${name}: `;
            line.append(label, value);
            header.append(line);
        }

        if (lines) page.body.prepend(header);
        page.title = title;
        frame.contentWindow.addEventListener("afterprint", () => setTimeout(() => frame.remove(), 500));
        frame.contentWindow.focus();
        frame.contentWindow.print();
    }, { once: true });
    frame.srcdoc = html;
    document.body.append(frame);
}

/** A window without the bars of the browser, as mail programs open one. If the browser blocks it, a tab does as well. */
export function createWindow(address) {
    return window.open(address, "_blank", `popup,width=${Math.min(980, screen.availWidth)},height=${Math.min(760, screen.availHeight)}`) ?? window.open(address, "_blank");
}

export function openWindow(address) {
    createWindow(address);
}

/** False if the browser does not allow it, for example without TLS. */
export async function copy(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
}
