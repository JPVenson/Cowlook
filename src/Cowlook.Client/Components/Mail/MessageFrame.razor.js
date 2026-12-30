// The document is assigned unchanged. This module only sizes the frame and tells it whether the page around it is dark.
const MaxHeight = 100000;

export function show(frame, html, hasOwnColours, zoom = 100) {
    frame.onload = () => {
        const page = frame.contentDocument;
        if (!page?.documentElement) {
            return;
        }

        const workspace = frame.closest(".cl-workspace");
        const isDark = () => !hasOwnColours && getComputedStyle(workspace ?? document.body).colorScheme !== "light"
            && (workspace?.dataset.clTheme === "dark" || (workspace?.dataset.clTheme !== "light" && matchMedia("(prefers-color-scheme: dark)").matches));
        const paint = () => {
            page.documentElement.toggleAttribute("data-cl-dark", isDark());
            if (isDark()) {
                page.documentElement.dataset.clTheme = "dark";
            } else {
                delete page.documentElement.dataset.clTheme;
            }

            frame.style.colorScheme = isDark() ? "dark" : "light";
            frame.classList.toggle("cl-light-card", hasOwnColours);
        };
        const fit = () => {
            // Measured from nothing, so that the frame can also become smaller.
            const height = Math.ceil(Math.max(page.body?.scrollHeight ?? 0, page.body?.getBoundingClientRect().bottom ?? 0));
            frame.style.blockSize = `${Math.min(MaxHeight, height + 2)}px`;
        };
        page.documentElement.style.zoom = zoom === 100 ? "" : `${zoom}%`;
        paint();
        fit();
        new ResizeObserver(fit).observe(page.body);
        if (workspace) {
            new MutationObserver(paint).observe(workspace, { attributes: true, attributeFilter: ["data-cl-theme"] });
        }
    };
    frame.srcdoc = html;
}
