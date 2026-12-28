// The journey of one person through mail, in every browser engine. It needs the development server and a mailbox filled by
// scripts/dev-services.sh seed, and leaves both as they were: what it sends it deletes, what it changes it takes back.
const playwright = require("playwright-core");
const assert = require("node:assert/strict");

const base = process.env.COWLOOK_URL || "http://localhost:5000/";
const address = process.env.COWLOOK_ADDRESS || "alice@example.test";
const command = (page, name) => page.locator(`[data-cl-command="${name}"]:visible`).first();
const row = (page, text) => page.locator(".cl-row:not(.cl-placeholder)", {hasText: text}).first();

const openSettings = async (page, category, name) => {
    await command(page, "settings.open").click();
    await page.locator(`[data-cl-category="${category}"]`).click();
    await page.locator(`[data-cl-page="${name}"]`).click();
};
const card = (page, name, value) => page.locator(`label.cl-settings-card:has(input[name="${name}"][value="${value}"])`).click();

// Calls the API as the page does, for setting up and cleaning up.
const call = (page, method, path, body) => page.evaluate(async ([method, path, body]) => {
    const headers = {"Cowlook-Client": "smoke"};
    const {session} = await (await fetch("/api/v1/bootstrap", {headers})).json();
    const response = await fetch(`/api/v1/${path}`, {method, body: body && JSON.stringify(body),
        headers: {...headers, "Cowlook-Principal": session.principal.id, ...(body ? {"Content-Type": "application/json"} : {})}});
    if (!response.ok) throw new Error(`${method} ${path} failed with ${response.status}`);
    return response.status === 204 ? null : response.json();
}, [method, path, body]);

// Every setting of the message list and the reading pane has to change what is on the screen.
async function checkViewSettings(page, screenshot) {
    const row = page.locator(".cl-row:not(.cl-placeholder)").first();
    const avatar = row.locator(".cl-avatar"), box = row.locator(".cl-row-select"), preview = row.locator(".cl-preview-line");
    const opacity = () => box.evaluate(element => getComputedStyle(element).opacity);
    const height = async () => Math.round((await row.boundingBox()).height);
    const list = page.locator(".cl-list"), detail = page.locator(".cl-detail"), rows = page.locator(".cl-rows");
    const apply = async (category, name, setting, value, shown) => {
        await openSettings(page, category, name);
        await card(page, setting, value);
        await shown.waitFor({state: "attached"});
        await page.keyboard.press("Escape");
        await page.locator(".cl-settings-screen").waitFor({state: "detached"});
        await page.mouse.move(0, 0);
    };
    const inList = (setting, value, attribute) =>
        apply("mail", "list", setting, value, page.locator(`.cl-rows[${attribute}="${value}"]`));
    const inPane = value => apply("mail", "reading", "readingPosition", value, page.locator(`[data-cl-reading-pane="${value}"]`));

    // Sender image: the avatar turns into the check box under the pointer.
    await page.mouse.move(0, 0);
    assert.ok(await avatar.isVisible());
    assert.equal(await opacity(), "0");
    await row.hover();
    assert.ok(!await avatar.isVisible());
    assert.equal(await opacity(), "1");
    await inList("leadingElement", "none", "data-cl-leading");
    assert.ok(!await avatar.isVisible());
    assert.equal(await opacity(), "0");
    await row.click({modifiers: ["ControlOrMeta"]});
    await page.locator('.cl-rows[data-cl-selecting]').waitFor();
    assert.ok(await box.isChecked());
    assert.equal(await opacity(), "1");
    await command(page, "mail.clearSelection").click();
    await inList("leadingElement", "checkbox", "data-cl-leading");
    assert.ok(!await avatar.isVisible());
    assert.equal(await opacity(), "1");

    const oneLine = await height();
    await inList("previewLines", "0", "data-cl-preview");
    assert.ok(!await preview.isVisible());
    const noPreview = await height();
    await inList("previewLines", "2", "data-cl-preview");
    const twoLines = await height();
    await inList("previewLines", "-1", "data-cl-preview");
    assert.ok(await preview.isVisible());
    assert.equal(await height(), noPreview);
    assert.ok(noPreview < oneLine && oneLine < twoLines, `${noPreview} < ${oneLine} < ${twoLines}`);

    assert.match(await row.locator(".cl-first-line").getAttribute("class"), /cl-sender/);
    await openSettings(page, "mail", "list");
    await page.locator('input[name="senderFirst"]').nth(1).click();
    await page.locator(".cl-first-line.cl-subject").first().waitFor({state: "attached"});
    await page.keyboard.press("Escape");

    await inPane("bottom");
    const [top, below] = [await list.boundingBox(), await detail.boundingBox()];
    assert.ok(below.y >= top.y + top.height - 1 && Math.abs(below.x - top.x) < 2, "the pane is below the list");
    await screenshot("pane-bottom");
    await inPane("hidden");
    assert.ok(!await detail.isVisible());
    assert.equal(await page.locator(".cl-row[aria-current]").count(), 0);
    await row.click();
    await detail.waitFor();
    assert.ok(!await list.isVisible());
    await screenshot("pane-hidden");
    await page.keyboard.press("Escape");
    await list.waitFor();
    assert.ok(!await detail.isVisible());
    await row.click();
    await command(page, "mail.back").click();
    await rows.waitFor();
}

// Ticking, a command for many, undo, the menu of the right button, favourites.
async function checkOrganising(page) {
    const rows = page.locator(".cl-row:not(.cl-placeholder)");
    await rows.nth(0).locator("input[type=checkbox]").check();
    await rows.nth(1).locator("input[type=checkbox]").check();
    assert.equal(await page.locator(".cl-selection-count").innerText(), "2 selected");
    const names = await rows.locator(".cl-subject").allInnerTexts();
    await command(page, "mail.archive").click();
    await page.waitForFunction(name => document.querySelector(".cl-row .cl-subject")?.innerText !== name, names[0]);
    await command(page, "mail.undo").click();
    await page.waitForFunction(name => document.querySelector(".cl-row .cl-subject")?.innerText === name, names[0]);

    await row(page, "This week on the coast").click({button: "right"});
    await page.locator('.cl-context-menu [data-cl-command="mail.flag"]').click();
    await row(page, "This week on the coast").locator(".cl-mark").first().waitFor();
    await command(page, "mail.undo").click();
    await row(page, "This week on the coast").locator(".cl-mark").first().waitFor({state: "detached"});
}

// Reading: a conversation, pictures from the Internet stay away, a forged link is pointed out, nothing foreign runs.
async function checkReading(page, screenshot) {
    await row(page, "Harbour project").click();
    const card = page.locator(".cl-card").first();
    await card.frameLocator(".cl-frame").locator("body").getByText("updated figures").waitFor();
    assert.ok(await page.locator(".cl-card").count() >= 3, "the answer in Sent belongs to the conversation");
    assert.ok(await card.locator(".cl-attachments li").count() >= 2);
    await screenshot("conversation");
    await row(page, "This week on the coast").click();
    await command(page, "mail.showImages").waitFor();
    await row(page, "Your account needs attention").click();
    await page.locator(".cl-notice.cl-warning").first().waitFor();
}

// First what cowlook knows, then what the mail server finds in the texts. A broken answer can be repeated.
async function checkSearch(page) {
    const search = page.locator("input[type=search]").first();
    await page.route("**/api/v1/messages/query", route => route.fulfill({contentType: "application/json", body: "{"}), {times: 1});
    await search.fill("coast");
    await command(page, "mail.retry").click();
    await row(page, "This week on the coast").waitFor();
    await search.fill("finished subject:minutes");
    await row(page, "Minutes of the December meeting").locator(".cl-place").waitFor();
    await search.fill("");
    await row(page, "Harbour project").waitFor();
    await page.locator(".cl-filters button").nth(1).click();
    await page.waitForFunction(() => [...document.querySelectorAll(".cl-row:not(.cl-placeholder)")].every(row => row.classList.contains("cl-unread")));
    await page.locator(".cl-filters button").nth(0).click();
    await row(page, "Harbour project").waitFor();
}

// Writing: a reply is opened and dropped, a message with a file is sent, undone, sent again and arrives.
async function checkWriting(page, engine, screenshot) {
    const subject = `Smoke ${engine} ${Date.now()}`;
    const text = page.frameLocator(".cl-editor-frame").locator("body");
    await row(page, "Lunch on Friday?").click();
    await command(page, "mail.reply").click();
    await page.locator(".cl-compose.cl-inline .cl-chip").first().waitFor();
    assert.match(await page.inputValue("#cl-subject"), /^RE: Lunch on Friday/);
    await text.getByText("harbour cafe").waitFor();
    await screenshot("reply");
    await command(page, "compose.close").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});

    await command(page, "mail.new").click();
    await page.fill("#cl-to", address);
    await page.keyboard.press("Tab");
    await page.locator(".cl-chip").waitFor();
    await page.fill("#cl-subject", subject);
    await text.click();
    await page.keyboard.type("Written in ");
    await command(page, "compose.format.bold").click();
    await page.keyboard.type(engine);
    const [chooser] = await Promise.all([page.waitForEvent("filechooser"), command(page, "compose.attachFile").click()]);
    await chooser.setFiles([{name: "Größe.txt", mimeType: "text/plain", buffer: Buffer.from("hello")}]);
    await page.locator(".cl-file progress").waitFor({state: "detached"});
    await page.locator('[data-cl-save-state="Saved"]').waitFor();
    await screenshot("compose");
    await page.keyboard.press("ControlOrMeta+Enter");
    await command(page, "compose.undoSend").click();
    assert.equal(await page.inputValue("#cl-subject"), subject);
    assert.match(await text.innerHTML(), new RegExp(`(<b>|bold)[^]*${engine}`));
    await command(page, "compose.send").click();
    await page.locator('[data-cl-send-state="done"]').waitFor({timeout: 25000});
    await row(page, subject).waitFor({timeout: 25000});
    await row(page, subject).click();
    await page.locator(".cl-attachments", {hasText: "Größe.txt"}).waitFor();

    // Nothing may be open that is deleted behind the back of the page. It would ask for it once more and be told 404.
    await page.reload();
    await row(page, subject).waitFor();
    const folders = (await call(page, "GET", "folders")).items;
    for (const role of ["inbox", "sent"]) {
        const {id} = folders.find(folder => folder.role === role);
        const found = await call(page, "POST", "messages/query", {scope: {folderIds: [id]}, filter: {subject}});
        await call(page, "POST", "messages/batch", {target: {messageIds: found.items.map(item => item.message.id), sourceFolderId: id}, action: {type: "delete", isPermanent: true}});
    }
    await row(page, subject).waitFor({state: "detached"});
}

// Dark, German, compact, and on a phone. No page is wider than the screen.
async function checkAppearance(page, screenshot) {
    await call(page, "PATCH", "settings", {appearance: {theme: "dark"}, general: {language: "de"}, mail: {list: {density: "compact"}}});
    await page.reload();
    await page.locator('.cl-workspace[lang="de"][data-cl-theme="dark"][data-cl-density="compact"] .cl-row').first().waitFor();
    await screenshot("dark");
    await page.setViewportSize({width: 360, height: 780});
    const width = () => page.evaluate(() => document.documentElement.scrollWidth);
    assert.equal(await width(), 360);
    await screenshot("phone");
    await row(page, "Harbour project").click();
    await command(page, "mail.back").waitFor();
    assert.equal(await width(), 360);
    await screenshot("phone-read");
    await command(page, "mail.back").click();
    await command(page, "view.toggleFolderPane").click();
    await page.locator('.cl-drawer [data-cl-role="archive"]').click();
    await row(page, "Minutes of the December meeting").waitFor();
    await command(page, "mail.new").click();
    await page.locator(".cl-compose").waitFor();
    assert.equal(await width(), 360);
    await screenshot("phone-write");
    await command(page, "compose.close").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
}

async function run(engine) {
    const browser = await playwright[engine].launch();
    const page = await browser.newPage({viewport: {width: 1440, height: 920}, locale: "en-GB"});
    page.setDefaultTimeout(12000);
    const errors = [];
    await page.addInitScript(() => document.addEventListener("securitypolicyviolation", event =>
        console.error(JSON.stringify({page: location.pathname, directive: event.effectiveDirective, blocked: event.blockedURI, source: event.sourceFile, line: event.lineNumber}))));
    page.on("pageerror", error => errors.push(error.message));
    page.on("console", message => message.type() === "error" && errors.push(message.text()));
    page.on("response", response => response.status() >= 400 && errors.push(`${response.status()} ${response.url()}`));
    const screenshot = name => page.screenshot({path: `out/${engine}-${name}.png`, caret: "initial"});
    let step = "sign in";
    try {
        await page.goto(base);
        await page.waitForURL("**/login");
        await page.fill("[name=address]", address);
        await page.fill("[name=password]", process.env.COWLOOK_PASSWORD || "cowlook-dev-only");
        const started = Date.now();
        await page.keyboard.press("Enter");
        await row(page, "Harbour project").waitFor({timeout: 30000});
        console.log(engine, "mail loaded in", Date.now() - started, "ms");
        const reset = async () => {
            await call(page, "PATCH", "settings", {appearance: null, general: null, mail: null});
            await page.reload();
            await row(page, "Harbour project").waitFor();
        };
        await reset();
        await screenshot("desktop");
        const steps = {
            organising: () => checkOrganising(page), reading: () => checkReading(page, screenshot), search: () => checkSearch(page),
            writing: () => checkWriting(page, engine, screenshot), "view settings": () => checkViewSettings(page, screenshot), appearance: () => checkAppearance(page, screenshot)
        };
        for (const [name, check] of Object.entries(steps)) {
            step = name;
            await check();
            await page.setViewportSize({width: 1440, height: 920});
            await reset();
        }

        step = "sign out";
        await command(page, "profile.open").click();
        await command(page, "session.signOut").click();
        await page.waitForURL("**/signed-out*");
        await page.goto(`${base}mail`);
        await page.waitForURL("**/login?returnPath=*");
        assert.deepEqual(errors, []);
        console.log(engine, "passed in", Math.round((Date.now() - started) / 1000), "s");
    } catch (error) {
        await screenshot("failed").catch(() => {});
        console.error(engine, "failed at", step, errors.slice(0, 10));
        throw error;
    } finally {
        await browser.close();
    }
}

(async () => {
    // One after the other, because they share the mailbox.
    for (const engine of (process.env.BROWSERS || "chromium").split(",")) await run(engine);
})().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
