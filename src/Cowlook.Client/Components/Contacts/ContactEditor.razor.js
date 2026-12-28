const Side = 256;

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
