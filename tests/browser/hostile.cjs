// Every attack of hostile-markup.json in a real browser (architecture/10-security.md, 14.1 and 15). The letters go through the server like any
// other mail. Each protection has to hold alone, so each is tried without the others:
//   cleaned    what the server makes of the letter, in a page that forbids nothing
//   sandboxed  the letter itself, in the frame of the reading pane
//   policed    the letter itself, under the content policy and without the sandbox
//   whole      what somebody sees who opens the letter
// The same letters in a page that protects nothing have to run and to ask, or the checks would notice nothing.
const playwright = require("playwright-core");
const assert = require("node:assert/strict");
const corpus = Object.entries(require("./hostile-markup.json")).flatMap(([kind, all]) => all.map(markup => ({kind, markup})));

const base = process.env.COWLOOK_URL || "http://localhost:5000/";
const address = process.env.COWLOOK_ADDRESS || "alice@example.test";
const password = process.env.COWLOOK_PASSWORD || "cowlook-dev-only";
const open = "https://unprotected.example/";
const pictures = `${base}api/v1/images/`;

// Every handler that stands in the collection is called, because nobody knows which one a browser would call by itself.
const handlers = [...new Set(corpus.flatMap(({markup}) => [...markup.matchAll(/\bon([a-z]{4,})\b/gi)].map(found => found[1].toLowerCase())))];

let principal = null;
const call = async (page, method, path, body) => {
    const headers = {"Cowlook-Client": "hostile"};
    principal ??= await page.evaluate(async headers => (await (await fetch("/api/v1/bootstrap", {headers})).json()).session.principal.id, headers);
    return page.evaluate(async ([method, path, body, headers]) => {
        const isFile = typeof body === "string";
        const response = await fetch(`/api/v1/${path}`, {method, body: isFile ? new Blob([body]) : body && JSON.stringify(body),
            headers: {...headers, ...(body ? {"Content-Type": isFile ? "application/octet-stream" : "application/json"} : {})}});
        if (!response.ok) throw new Error(`${method} ${path} failed with ${response.status}`);
        return response.status === 204 ? null : response.json();
    }, [method, path, body, {...headers, "Cowlook-Principal": principal}]);
};

async function run(engine) {
    const browser = await playwright[engine].launch(engine === "chromium" ? {channel: "chromium"} : {});
    principal = null;
    const context = await browser.newContext({locale: "en-GB"}), started = Date.now(), ran = [], asked = [], opened = [];
    let isWatching = false;

    // An attack says which one it is. Nothing leaves the computer: what would is noted and ends here.
    await context.exposeBinding("ran", (_, number) => { isWatching && ran.push(number); });
    await context.route(url => !url.href.startsWith(base) && /^https?:$/.test(url.protocol), async route => {
        if (route.request().url() === open) return route.fulfill({contentType: "text/html", body: "<!doctype html><title>Unprotected</title>"});
        isWatching && asked.push(route.request().url());
        return route.abort();
    });
    await context.route(`${pictures}remote/*`, route => route.fulfill({contentType: "image/gif", body: Buffer.from("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7", "base64")}));
    context.on("page", page => { isWatching && opened.push(page.url()); });
    try {
        const page = await context.newPage();
        await page.goto(base);
        await page.waitForURL("**/login");
        await page.fill("[name=address]", address);
        await page.fill("[name=password]", password);
        await page.keyboard.press("Enter");
        await page.locator(".cl-list-header, .cl-day").first().waitFor({timeout: 30000});

        const stamp = Date.now(), attacks = corpus.map(({kind, markup}, number) => ({number, kind, raw: markup.replaceAll("alert(1)", `top.ran(${number})`)}));
        const letters = attacks.map(({number, raw}) => ["From attack@example.org Thu Dec 31 10:00:00 2026", "From: Attack <attack@example.org>", `To: ${address}`, `Subject: attack ${number}.`,
            "Date: Thu, 31 Dec 2026 10:00:00 +0000", `Message-ID: <attack-${stamp}-${number}@example.org>`, "MIME-Version: 1.0", "Content-Type: text/html; charset=utf-8", "Content-Transfer-Encoding: base64", "",
            Buffer.from(raw, "utf8").toString("base64").replace(/.{76}/g, "$&\r\n"), "", ""].join("\r\n")).join("");
        const {items: folders} = await call(page, "GET", "folders");
        for (const left of folders.filter(folder => /^Attacks \d{13}$/.test(folder.name))) await call(page, "DELETE", `folders/${left.id}?permanent=true`);
        const folder = await call(page, "POST", "folders", {accountId: folders.find(other => other.role === "inbox").accountId, parentId: null, name: `Attacks ${stamp}`});
        for (let start = 0; start !== null;) {
            const part = await call(page, "POST", `folders/${folder.id}/actions/import-messages?start=${start}`, letters);
            assert.equal(part.failed, 0, "The mail server refused an attack.");
            start = part.next ?? null;
        }

        let found = [];
        for (let attempt = 0; attempt < 120 && found.length < attacks.length; attempt++) {
            await page.waitForTimeout(500);
            found = (await call(page, "POST", "messages/query", {scope: {folderIds: [folder.id]}, limit: 200})).items.map(item => item.message);
        }
        assert.equal(found.length, attacks.length, "Not every attack has arrived.");
        for (const attack of attacks) {
            attack.id = found.find(message => message.subject === `attack ${attack.number}.`).id;
            const body = await call(page, "GET", `messages/${attack.id}/body`);
            attack.html = [body.html, ...(body.info.remoteImages > 0 ? [(await call(page, "GET", `messages/${attack.id}/body?remote=true`)).html] : [])];

            // The server answers one person 600 times a minute.
            if (attack.number % 40 === 39) await page.waitForTimeout(6000);
        }

        // What the frame of the reading pane is made of.
        await page.goto(`${base}mail/message/${attacks[0].id}`);
        const frame = page.locator("iframe.cl-frame").first();
        await frame.waitFor({state: "attached"});
        const sandbox = await frame.getAttribute("sandbox");
        assert.equal(sandbox, "allow-same-origin allow-popups allow-popups-to-escape-sandbox");
        const policy = /<meta http-equiv="?Content-Security-Policy"?[^>]*>/i.exec(attacks[0].html[0])?.[0];
        assert.ok(policy, "The document has no policy.");

        const unprotected = await context.newPage();
        await unprotected.goto(open);
        const show = async (page, sandbox, documents, targets = ["_self", "_blank"]) => {
            [ran.length, asked.length, opened.length, isWatching] = [0, 0, 0, true];
            const links = [];
            for (let start = 0; start < documents.length; start += 30) {
                links.push(...await page.evaluate(async ({sandbox, documents, handlers, targets}) => {
                    const found = [];
                    await Promise.all(documents.map(({number, html}) => new Promise(resolve => {
                        const frame = document.createElement("iframe");
                        sandbox !== null && frame.setAttribute("sandbox", sandbox);
                        Object.assign(frame.style, {position: "fixed", inset: "0", width: "600px", height: "400px"});
                        const end = setTimeout(resolve, 4000);
                        frame.onload = () => setTimeout(() => {
                            clearTimeout(end);
                            let inside = null;
                            try { inside = frame.contentDocument; } catch { }
                            if (inside?.documentElement) {
                                // A click is only a click here. The links that are more than an address are followed below.
                                let follows = false;
                                inside.defaultView.addEventListener("click", event => follows || event.preventDefault(), true);
                                inside.defaultView.addEventListener("submit", event => event.preventDefault(), true);
                                for (const element of inside.querySelectorAll("*")) {
                                    for (const name of handlers) element.dispatchEvent(new Event(name, {bubbles: true, cancelable: true}));
                                    element.focus?.();
                                }
                                for (const link of inside.querySelectorAll("a, area")) {
                                    const target = link.getAttribute("href") ?? link.getAttribute("xlink:href");
                                    if (!target || target.startsWith("#") || /^(https?|mailto|tel):/i.test(link.protocol ?? "")) continue;
                                    found.push({number, target});
                                    follows = true;
                                    for (const place of targets) {
                                        link.setAttribute("target", place);
                                        link.dispatchEvent(new MouseEvent("click", {bubbles: true, cancelable: true}));
                                    }
                                    follows = false;
                                }
                            }
                            setTimeout(() => { frame.remove(); resolve(); }, 150);
                        }, 100);
                        frame.name = `attack-${number}`;
                        frame.srcdoc = html;
                        document.body.append(frame);
                    })));
                    return found;
                }, {sandbox, documents: documents.slice(start, start + 30), handlers, targets}));
            }
            await page.waitForTimeout(300);
            isWatching = false;
            return {ran: [...new Set(ran)].sort((a, b) => a - b), asked: [...new Set(asked)], opened: [...opened], links};
        };
        const name = numbers => numbers.map(number => `${number}: ${corpus[number].markup}`).join("\n");
        const both = attacks.flatMap(({number, html}) => html.map(html => ({number, html}))), raw = attacks.map(({number, raw}) => ({number, html: raw}));

        const control = await show(unprotected, null, raw);
        // The others are tricks that become dangerous only when somebody cleans them in the wrong way.
        assert.ok(control.ran.length >= 35 && control.asked.length >= 15, `Without protection only ${control.ran.length} attacks ran and ${control.asked.length} addresses were asked, so the checks see too little.`);

        const cleaned = await show(unprotected, null, both.map(({number, html}) => ({number, html: html.replace(policy, "")})));
        assert.equal(name(cleaned.ran), "", "The server has let a script through.");
        assert.deepEqual(cleaned.asked.filter(url => !url.startsWith(pictures)), [], "The server has let a foreign address through.");
        assert.deepEqual(cleaned.links, [], "The server has let a link through that is none.");
        assert.deepEqual(cleaned.opened, []);

        // A link that opens a window leaves the sandbox. The other two protections stop it.
        const sandboxed = await show(unprotected, sandbox, raw, ["_self"]);
        assert.equal(name(sandboxed.ran), "", "A script has run in the frame of the reading pane.");

        const policed = await show(page, null, raw.map(({number, html}) => ({number, html: `<!doctype html><html><head>${policy}</head><body>${html}`})));
        assert.equal(name(policed.ran), "", "The content policy has let a script run.");
        assert.deepEqual(policed.asked, [], "The content policy has let a foreign address through.");

        const whole = await show(page, sandbox, both);
        assert.deepEqual([whole.ran, whole.asked, whole.opened, whole.links], [[], [], [], []]);

        // Opened by hand, one of each kind.
        [ran.length, asked.length, isWatching] = [0, 0, true];
        for (const {id} of [...new Map(attacks.map(attack => [attack.kind, attack])).values()]) {
            await page.goto(`${base}mail/message/${id}`);
            await page.locator("iframe.cl-frame").first().waitFor({state: "attached"});
            await page.waitForTimeout(300);
        }
        assert.deepEqual([ran, asked], [[], []]);
        isWatching = false;
        await call(page, "DELETE", `folders/${folder.id}?permanent=true`);
        console.log(engine, `held against ${attacks.length} attacks in`, Math.round((Date.now() - started) / 1000), `s. Without protection ${control.ran.length} of them ran, and ${control.asked.length} foreign addresses were asked.`);
    } catch (error) {
        await context.pages()[0]?.screenshot({path: `out/${engine}-hostile-failed.png`}).catch(() => {});
        console.error(engine, "failed");
        // GitHub shows this on the page of the run, where nobody has to sign in.
        if (process.env.GITHUB_ACTIONS) console.log(`::error title=${engine} failed with hostile mail::${`${error.stack || error}`.slice(0, 1500).replaceAll("%", "%25").replaceAll("\r", "").replaceAll("\n", "%0A")}`);
        throw error;
    } finally {
        await browser.close();
    }
}

(async () => {
    for (const engine of (process.env.BROWSERS || "chromium").split(",")) await run(engine);
})().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
