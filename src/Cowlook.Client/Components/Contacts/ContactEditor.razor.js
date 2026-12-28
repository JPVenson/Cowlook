const Side = 256;

// Browsers repeat "dragover" as long as something is held over the page, at least every 550 ms.
const Silence = 700;

/** Asks for a picture and returns it as a small square in base64, null if nobody chose one, or "" if the browser cannot read it. */
export function choose() {
    return new Promise(resolve => {
        const input = document.createElement("input");
        input.type = "file";
        input.accept = "image/*";
        input.addEventListener("change", async () => resolve(await shrink(input.files[0])));
        input.addEventListener("cancel", () => resolve(null));
        input.click();
    });
}

/** A picture that is dropped on the form becomes the one of the person. Anything else is left to the page. */
export function watch(form, callback) {
    let timer = 0;
    const mark = isOver => {
        clearTimeout(timer);
        form.querySelector(".cl-form-photo")?.toggleAttribute("data-cl-over", isOver);
        if (isOver) {
            timer = setTimeout(() => mark(false), Silence);
        }
    };
    form.addEventListener("dragover", event => {
        const [item, more] = event.dataTransfer?.items ?? [];
        if (item?.kind === "file" && item.type.startsWith("image/") && !more) {
            event.preventDefault();
            mark(true);
        }
    });
    form.addEventListener("drop", async event => {
        const [file, more] = event.dataTransfer?.files ?? [];
        mark(false);
        if (file?.type.startsWith("image/") && !more) {
            event.preventDefault();
            callback.invokeMethodAsync("TakePhoto", await shrink(file));
        }
    });
}

async function shrink(file) {
    try {
        const picture = await createImageBitmap(file);
        const size = Math.min(picture.width, picture.height);
        const canvas = document.createElement("canvas");
        canvas.width = canvas.height = Side;
        const context = canvas.getContext("2d");
        context.fillStyle = "#fff";
        context.fillRect(0, 0, Side, Side);
        context.imageSmoothingQuality = "high";
        // In a portrait the face is above the middle.
        context.drawImage(picture, (picture.width - size) / 2, (picture.height - size) * 0.3, size, size, 0, 0, Side, Side);
        picture.close();
        return canvas.toDataURL("image/jpeg", 0.86).split(",")[1];
    } catch {
        return "";
    }
}
