/** Counts while there is something to read and somebody can read it. The time stands still for the pointer and the focus. */
export function countSeconds(area, callback) {
    const timer = setInterval(() => {
        if (!area.isConnected) {
            clearInterval(timer);
        } else if (area.childElementCount > 0 && document.visibilityState === "visible" && !area.matches(":hover, :focus-within")) {
            callback.invokeMethodAsync("Tick");
        }
    }, 1000);
}

export function isListAtStart() {
    const rows = document.querySelector(".cl-rows");
    return document.visibilityState === "visible" && !!rows && rows.getClientRects().length > 0 && rows.scrollTop < 40;
}
