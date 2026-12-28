export function reveal(list) {
    list.querySelector(".cl-row[aria-current]")?.scrollIntoView({ block: "nearest" });
}
