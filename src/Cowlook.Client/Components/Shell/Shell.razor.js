const icon = document.querySelector('link[rel="icon"]');
const plainIcon = icon?.href;

/** In the title of the tab, and as a dot on its icon. */
export function showUnread(count, product) {
    document.title = count > 0 ? `(${count > 999 ? "999+" : count}) ${product}` : product;
    if (icon) {
        icon.href = count > 0
            ? "data:image/svg+xml," + encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32"><rect width="32" height="32" rx="7" fill="#1262b0"/><path d="M6 11h20v13H6zl10 8 10-8" fill="none" stroke="#fff" stroke-width="2"/><circle cx="25" cy="8" r="7" fill="#e2364c"/></svg>`)
            : plainIcon;
    }

    // On the icon of the installed application. Browsers that have none of that say so with an error.
    (count > 0 ? navigator.setAppBadge?.(count) : navigator.clearAppBadge?.())?.catch(() => {});
}

/** Somebody has clicked a notice that came without a tab, and this one is there after all. */
export function followNotices(callback) {
    navigator.serviceWorker?.addEventListener("message", event => event.data?.url && callback.invokeMethodAsync("OpenNoticeAsync", event.data.url));
}

/** Whether the agenda has a place of its own. The style sheet has the same number. */
export function isRoomy() {
    return matchMedia("(min-width: 1366px)").matches;
}

export function isAway() {
    return document.visibilityState !== "visible" || !document.hasFocus();
}

/** "granted", "denied", "default" or "unsupported". Browsers ask only after a click. */
export async function askPermission() {
    return "Notification" in window ? await Notification.requestPermission() : "unsupported";
}

export async function notify(title, body, id, callback) {
    if (!("Notification" in window) || Notification.permission !== "granted") {
        return;
    }

    // Where notices come without a tab as well, the same one must not be shown twice. Android knows no other kind.
    const worker = await navigator.serviceWorker?.getRegistration();
    if (worker?.active) {
        await worker.showNotification(title, { body, tag: id, icon: "/icon-192.png", badge: "/badge.png", data: { kind: "mail", url: `/mail?open=${id}` } });
        return;
    }

    const notification = new Notification(title, { body, tag: id, icon: plainIcon });
    notification.addEventListener("click", () => {
        window.focus();
        notification.close();
        callback.invokeMethodAsync("OpenNotifiedAsync", id);
    });
}

const Regions = ".cl-topbar, .cl-module-bar, .cl-command-bar, [role=region]:not([role=region] [role=region]), .cl-list";
const Stops = "button, a[href], input, select, textarea, [tabindex='0']";

const isTyping = target => !!target.closest?.("input:not([type=checkbox]), textarea, select, [contenteditable]");

/** Keys that mean something else to the browser, so they have to be stopped before it takes them. */
export function watchKeys(workspace, callback) {
    const last = new WeakMap();
    const isUsable = element => !element.disabled && !element.closest("[inert]") && element.getClientRects().length > 0;
    const findStop = region => [...region.querySelectorAll(Stops)].find(isUsable);
    workspace.addEventListener("focusin", event => {
        const region = event.target.closest(Regions);
        region && last.set(region, event.target);
    });
    document.addEventListener("keydown", event => {
        const hasControl = event.ctrlKey || event.metaKey;
        if (event.key === "F6" && !event.altKey) {
            const regions = [...workspace.querySelectorAll(Regions)].filter(findStop);
            const index = regions.findIndex(region => region.contains(document.activeElement)), step = event.shiftKey ? -1 : 1;
            const next = regions.at(index < 0 ? Math.min(step, 0) : (index + step) % regions.length);
            const known = next && last.get(next);
            // Every region gives the focus back to where it was the last time.
            const target = known?.isConnected && isUsable(known) ? known : next && findStop(next);
            event.preventDefault();
            target?.focus();
        } else if (event.key === "F9" && !hasControl && !event.altKey && !event.shiftKey) {
            event.preventDefault();
            callback.invokeMethodAsync("SynchroniseAsync");
        } else if (event.key.toLowerCase() === "z" && hasControl && !event.shiftKey && !event.altKey && !isTyping(event.target)) {
            event.preventDefault();
            callback.invokeMethodAsync("UndoAsync");
        } else if (event.key === "/" && !hasControl && !event.altKey && !isTyping(event.target)) {
            // It leads into the search field and must not stand there. Firefox would open a search of its own.
            event.preventDefault();
        }
    });
}
