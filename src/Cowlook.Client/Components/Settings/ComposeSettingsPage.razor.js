/** Safari has no such thing, and others only on a page that came encrypted. */
export function canTakeLinks() {
    return "registerProtocolHandler" in navigator && isSecureContext;
}

/** The browser asks the person itself. */
export function takeLinks(address) {
    navigator.registerProtocolHandler("mailto", address);
}
