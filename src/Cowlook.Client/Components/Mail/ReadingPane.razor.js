/** Brings one message of a conversation into sight, below the subject. */
export function reveal(pane, id) {
    pane.querySelector(`[data-cl-message="${id}"]`)?.scrollIntoView({ block: "start" });
}
