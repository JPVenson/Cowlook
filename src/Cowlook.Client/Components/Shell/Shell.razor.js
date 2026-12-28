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
}

export function isAway() {
    return document.visibilityState !== "visible" || !document.hasFocus();
}

/** "granted", "denied", "default" or "unsupported". Browsers ask only after a click. */
export async function askPermission() {
    return "Notification" in window ? await Notification.requestPermission() : "unsupported";
}

export function notify(title, body, id, callback) {
    if (!("Notification" in window) || Notification.permission !== "granted") {
        return;
    }

    const notification = new Notification(title, { body, tag: id, icon: plainIcon });
    notification.addEventListener("click", () => {
        window.focus();
        notification.close();
        callback.invokeMethodAsync("OpenNotifiedAsync", id);
    });
}
