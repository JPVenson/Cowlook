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

let sounds = null;

/** Two short notes, made here, so that no file has to be loaded. Browsers stay silent until somebody has clicked something. */
export async function play() {
    sounds ??= new AudioContext();
    if (sounds.state === "suspended") {
        await Promise.race([sounds.resume(), new Promise(done => setTimeout(done, 300))]);
    }

    if (sounds.state !== "running") {
        return;
    }

    [[660, 0], [880, 0.13]].forEach(([pitch, after]) => {
        const [tone, volume, start] = [sounds.createOscillator(), sounds.createGain(), sounds.currentTime + after];
        tone.frequency.value = pitch;
        volume.gain.setValueAtTime(0, start);
        volume.gain.linearRampToValueAtTime(0.12, start + 0.015);
        volume.gain.exponentialRampToValueAtTime(0.0001, start + 0.35);
        tone.connect(volume).connect(sounds.destination);
        tone.start(start);
        tone.stop(start + 0.4);
    });
}
