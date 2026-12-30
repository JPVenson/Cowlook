const speech = globalThis.speechSynthesis;
let turn = 0;

/** A voice of the device for the language. Voices that send the text to a server are never used. */
async function findVoice(language) {
    if (speech.getVoices().length === 0) {
        // The list comes a moment after the first question for it.
        await new Promise(done => {
            speech.addEventListener("voiceschanged", done, {once: true});
            setTimeout(done, 1500);
        });
    }

    const fitting = speech.getVoices().filter(voice => voice.localService && voice.lang.toLowerCase().startsWith(language));
    return fitting.find(voice => voice.default) ?? fitting[0];
}

/** Whether there is a voice. Reads one part after the other and says when it has come to the end. */
export async function start(parts, language, callback) {
    const mine = ++turn;
    const voice = speech && await findVoice(language);
    if (!voice || mine !== turn) {
        return false;
    }

    speech.cancel();
    const say = index => {
        if (mine !== turn) {
            return;
        }

        if (index === parts.length) {
            callback.invokeMethodAsync("EndAsync");
            return;
        }

        const part = Object.assign(new SpeechSynthesisUtterance(parts[index]), {voice, lang: voice.lang});
        part.addEventListener("end", () => say(index + 1));
        part.addEventListener("error", () => say(parts.length));
        speech.speak(part);
    };
    say(0);
    return true;
}

export const pause = () => speech.pause();
export const resume = () => speech.resume();

export function stop() {
    turn++;
    speech?.cancel();
}
