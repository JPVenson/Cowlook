// Shows notices while no tab of cowlook is open. It keeps nothing and answers no requests, so the pages always come from the server.
const Most = 4;
const isSafari = /^((?!chrome|android).)*safari/i.test(navigator.userAgent);

addEventListener("install", () => skipWaiting());
addEventListener("activate", event => event.waitUntil(clients.claim()));

addEventListener("push", event => event.waitUntil(show(event.data?.json())));

addEventListener("notificationclick", event => {
    event.notification.close();
    event.waitUntil(open(event.notification.data?.url ?? "/mail"));
});

async function show(notice) {
    if (!notice) {
        return;
    }

    if (notice.unread !== undefined) {
        await navigator.setAppBadge?.(notice.unread).catch(() => {});
    }

    // Whoever looks at cowlook sees it there. Safari takes the permission away from a page that shows nothing.
    const tabs = await clients.matchAll({ type: "window", includeUncontrolled: true });
    if (notice.kind !== "test" && !isSafari && tabs.some(tab => tab.focused)) {
        return;
    }

    // Somebody who was away for long does not want to close twenty of them.
    const earlier = (await registration.getNotifications()).filter(shown => shown.data?.kind === "mail");
    if (notice.kind === "mail" && earlier.length >= Most) {
        earlier[0].close();
    }

    await registration.showNotification(notice.title, {
        body: notice.body, tag: notice.id, icon: "/icon-192.png", badge: "/badge.png",
        requireInteraction: notice.kind === "reminder", data: { kind: notice.kind, url: notice.url }
    });
}

/** In a tab that is there, or in a new one. */
async function open(url) {
    const tabs = await clients.matchAll({ type: "window", includeUncontrolled: true });
    const tab = tabs.find(candidate => !new URL(candidate.url).pathname.startsWith("/mail/compose"));
    if (!tab) {
        await clients.openWindow(url);
        return;
    }

    await tab.focus();
    tab.postMessage({ url });
}
