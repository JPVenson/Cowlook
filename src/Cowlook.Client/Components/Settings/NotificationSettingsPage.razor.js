// Whose wish it was, so that nobody else who signs in at this browser gets notices without having asked.
const Store = "cl-notices";

/** "ready", "refused", "homeScreen" for an iPhone that wants the page to be installed first, or "unsupported". */
export function describe() {
    if (!("serviceWorker" in navigator && "PushManager" in window && "Notification" in window)) {
        return navigator.standalone === false ? "homeScreen" : "unsupported";
    }

    return Notification.permission === "denied" ? "refused" : "ready";
}

/** After a click: asks the person, and gives the address, the key and the secret of this browser. */
export async function agree(key, person, details) {
    if (await Notification.requestPermission() !== "granted") {
        return null;
    }

    const found = await subscribe(key);
    localStorage.setItem(Store, JSON.stringify({ person, details }));
    return found;
}

/** What somebody has chosen in this browser before: null, or whether they want details. */
export function recall(person) {
    const stored = JSON.parse(localStorage.getItem(Store) ?? "null");
    return stored?.person === person && Notification.permission === "granted" ? stored.details : null;
}

export async function subscribe(key) {
    await navigator.serviceWorker.register("/notices.js");
    const worker = await navigator.serviceWorker.ready;
    let agreed = await worker.pushManager.getSubscription();
    if (agreed && encode(agreed.options.applicationServerKey) !== key) {
        // The server has another key by now, and would not be heard with it.
        await agreed.unsubscribe();
        agreed = null;
    }

    agreed ??= await worker.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
    return [agreed.endpoint, encode(agreed.getKey("p256dh")), encode(agreed.getKey("auth"))];
}

export async function stop() {
    localStorage.removeItem(Store);
    const worker = await navigator.serviceWorker.getRegistration();
    await (await worker?.pushManager.getSubscription())?.unsubscribe();
    await worker?.unregister();
}

const encode = data => data ? btoa(String.fromCharCode(...new Uint8Array(data))).replaceAll("+", "-").replaceAll("/", "_").replaceAll("=", "") : "";
