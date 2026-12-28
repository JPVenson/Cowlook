import { createWindow } from "./MessageCard.razor.js";

let reserved = null;

/** An empty window, or false if the browser does not allow one. */
export function reserve() {
    reserved = createWindow("");
    return reserved !== null;
}

export function lead(address) {
    reserved.location.replace(address);
}

export function abandon() {
    reserved.close();
}
