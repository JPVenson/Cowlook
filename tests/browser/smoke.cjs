// The journey of one person through mail, in every browser engine. It needs the development server and a mailbox filled by
// scripts/dev-services.sh seed, and leaves both as they were: what it sends it deletes, what it changes it takes back.
const playwright = require("playwright-core");
const assert = require("node:assert/strict");
const axe = require("node:fs").readFileSync(require.resolve("axe-core/axe.min.js"), "utf8");

const base = process.env.COWLOOK_URL || "http://localhost:5000/";
const address = process.env.COWLOOK_ADDRESS || "alice@example.test";
// Of the calendar server, which here also plays the part of a server that has nothing to do with cowlook.
const calendarServer = process.env.COWLOOK_CALENDAR_SERVER || "http://localhost:5232/";
const password = process.env.COWLOOK_PASSWORD || "cowlook-dev-only";
const command = (page, name) => page.locator(`[data-cl-command="${name}"]:visible`).first();
const row = (page, text) => page.locator(".cl-row:not(.cl-placeholder)", {hasText: text}).first();

// Holds files over something, and lets them go if they are given. Says what the page made of it.
const dragFiles = (page, selector, type, files) => page.locator(selector).first().evaluate((element, {type, files}) => {
    const data = new DataTransfer();
    for (const {name, type, text, size, base64} of files) data.items.add(new File([text ?? (base64 ? Uint8Array.from(atob(base64), sign => sign.charCodeAt()) : new Uint8Array(size))], name, {type}));
    const send = type => element.dispatchEvent(new DragEvent(type, {dataTransfer: data, bubbles: true, cancelable: true}));
    const isTaken = !send("dragover"), isWelcome = !!document.querySelector("[data-cl-over]");
    if (type === "drop") send("drop");
    return {isTaken, isWelcome};
}, {type, files});
// Bytes instead of a text.
const dropBytes = (page, selector, name, bytes) => page.evaluate(({selector, name, base64}) => {
    const data = new DataTransfer(), target = document.querySelector(selector);
    data.items.add(new File([Uint8Array.from(atob(base64), sign => sign.charCodeAt(0))], name));
    for (const type of ["dragover", "drop"]) target.dispatchEvent(new DragEvent(type, {dataTransfer: data, bubbles: true, cancelable: true}));
}, {selector, name, base64: bytes.toString("base64")});
const dropFiles = (page, selector, files) => dragFiles(page, selector, "drop", files);
const holdFiles = (page, selector) => dragFiles(page, selector, "dragover", [{name: "events.ics", type: "text/calendar", text: ""}]);

const openSettings = async (page, category, name) => {
    await command(page, "settings.open").click();
    await page.locator(`[data-cl-category="${category}"]`).click();
    await page.locator(`[data-cl-page="${name}"]`).click();
};
// Speaks ManageSieve with the mail server of the development services, as SOGo does when somebody saves filters there.
const filterServer = process.env.COWLOOK_FILTER_SERVER || "localhost:14190";
async function withScripts(work) {
    const [host, port] = filterServer.split(":"), socket = require("node:net").connect(Number(port), host);
    let text = Buffer.alloc(0), wake = () => {};
    socket.on("data", data => { text = Buffer.concat([text, data]); wake(); });
    const answer = async () => {
        for (;;) {
            const found = /(?:^|\r\n)(OK|NO|BYE)\b[^\r\n]*\r\n$/.exec(text.toString("latin1"));
            if (found) {
                const whole = text.toString("utf8");
                text = Buffer.alloc(0);
                if (found[1] !== "OK") throw new Error(`the filter server says ${whole}`);
                return whole;
            }
            await new Promise((resolve, reject) => { wake = resolve; socket.once("error", reject); });
        }
    };
    const ask = line => { socket.write(`${line}\r\n`); return answer(); };
    try {
        await answer();
        await ask(`AUTHENTICATE "PLAIN" "${Buffer.from(`\0${address}\0${password}`).toString("base64")}"`);
        return await work(ask);
    } finally {
        socket.destroy();
    }
}

const card = (page, name, value) => page.locator(`label.cl-settings-card:has(input[name="${name}"][value="${value}"])`).click();

// Calls the API as the page does, for setting up and cleaning up.
const call = (page, method, path, body, more = {}) => page.evaluate(async ([method, path, body, more]) => {
    const headers = {"Cowlook-Client": "smoke"};
    const {session} = await (await fetch("/api/v1/bootstrap", {headers})).json();
    const response = await fetch(`/api/v1/${path}`, {method, body: body && JSON.stringify(body),
        headers: {...headers, ...more, "Cowlook-Principal": session.principal.id, ...(body ? {"Content-Type": "application/json"} : {})}});
    if (!response.ok) throw new Error(`${method} ${path} failed with ${response.status}`);
    return response.status === 204 ? null : response.json();
}, [method, path, body, more]);

// Puts a message into a folder, as if it had come from elsewhere.
const bringLetter = (page, folderId, letter) => page.evaluate(async ([id, letter]) => {
    const headers = {"Cowlook-Client": "smoke"}, {session} = await (await fetch("/api/v1/bootstrap", {headers})).json();
    const response = await fetch(`/api/v1/folders/${id}/actions/import-messages?start=0`, {method: "POST", body: new Blob([letter]), headers: {...headers, "Cowlook-Principal": session.principal.id, "Content-Type": "application/octet-stream"}});
    if (!response.ok) throw new Error(`import failed with ${response.status}`);
}, [folderId, letter]);

// Sends a message to the person themselves, past the form. Its subject finds it again.
async function sendToMyself(page, subject, html, sendAt) {
    const {id, from} = await call(page, "POST", "drafts", {mode: "new"});
    const {etag} = await call(page, "PUT", `drafts/${id}`, {from, to: [{name: null, address}], cc: [], bcc: [], subject, html});
    await call(page, "POST", `drafts/${id}/actions/send`, {etag, undoSeconds: 0, sendAt});
}

async function deleteForGood(page, subject) {
    const folders = (await call(page, "GET", "folders")).items;
    for (const {id} of folders.filter(folder => ["inbox", "sent", "trash"].includes(folder.role))) {
        const found = await call(page, "POST", "messages/query", {scope: {folderIds: [id]}, filter: {subject}});
        if (found.items.length > 0) {
            await call(page, "POST", "messages/batch", {target: {messageIds: found.items.map(item => item.message.id), sourceFolderId: id}, action: {type: "delete", isPermanent: true}});
        }
    }
}

// Whatever is worth a picture is also looked at with the rules of WCAG 2.2 AA that a program can check.
async function checkAccessibility(page, name) {
    await page.evaluate(axe);
    const {violations} = await page.evaluate(() => window.axe.run(document, {iframes: false,
        runOnly: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa", "best-practice"],
        // The list has the heading of the page. It is not there while a message fills everything.
        rules: {"page-has-heading-one": {enabled: false}}}));
    assert.deepEqual(violations.flatMap(rule => rule.nodes.map(node => `${name}: ${rule.id}: ${node.html.slice(0, 200)}`)), []);
}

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
    await eventually(async () => assert.ok(await avatar.isVisible()));
    await eventually(async () => assert.equal(await opacity(), "0"));
    await row.hover();
    await eventually(async () => assert.ok(!await avatar.isVisible()));
    await eventually(async () => assert.equal(await opacity(), "1"));
    await inList("leadingElement", "none", "data-cl-leading");
    await eventually(async () => assert.ok(!await avatar.isVisible()));
    await eventually(async () => assert.equal(await opacity(), "0"));
    await row.click({modifiers: ["ControlOrMeta"]});
    await page.locator('.cl-rows[data-cl-selecting]').waitFor();
    await eventually(async () => assert.ok(await box.isChecked()));
    await eventually(async () => assert.equal(await opacity(), "1"));
    await command(page, "mail.clearSelection").click();
    await inList("leadingElement", "checkbox", "data-cl-leading");
    await eventually(async () => assert.ok(!await avatar.isVisible()));
    await eventually(async () => assert.equal(await opacity(), "1"));

    const oneLine = await height();
    await inList("previewLines", "0", "data-cl-preview");
    await eventually(async () => assert.ok(!await preview.isVisible()));
    const noPreview = await height();
    await inList("previewLines", "2", "data-cl-preview");
    const twoLines = await height();
    await inList("previewLines", "-1", "data-cl-preview");
    await eventually(async () => assert.ok(await preview.isVisible()));
    await eventually(async () => assert.equal(await height(), noPreview));
    assert.ok(noPreview < oneLine && oneLine < twoLines, `${noPreview} < ${oneLine} < ${twoLines}`);

    await eventually(async () => assert.match(await row.locator(".cl-first-line").getAttribute("class"), /cl-sender/));
    await openSettings(page, "mail", "list");
    await page.locator('input[name="senderFirst"]').nth(1).click();
    await page.locator(".cl-first-line.cl-subject").first().waitFor({state: "attached"});
    await page.keyboard.press("Escape");

    // Compact: one line for each message, and the sender is first whatever is chosen.
    await inList("previewLines", "1", "data-cl-preview");
    await apply("mail", "list", "density", "compact", page.locator('.cl-workspace[data-cl-density="compact"]'));
    await eventually(async () => assert.ok(await height() < 36, `${await height()} px for one line`));
    await eventually(async () => assert.match(await row.locator(".cl-first-line").getAttribute("class"), /cl-sender/));
    const middle = async part => { const box = await row.locator(part).boundingBox(); return box.y + box.height / 2; };
    await eventually(async () => assert.ok(Math.abs(await middle(".cl-first-line") - await middle(".cl-subject")) < 4, "sender and subject are on one line"));
    await screenshot("compact");
    await apply("mail", "list", "density", "cozy", page.locator('.cl-workspace[data-cl-density="cozy"]'));

    // Nothing is open, so the list has the whole width. A message takes its room, and gives it back when it is closed.
    await eventually(async () => assert.ok(!await detail.isVisible()));
    const wide = (await list.boundingBox()).width;
    await row.click();
    await detail.waitFor();
    await eventually(async () => assert.ok((await list.boundingBox()).width < wide / 2));
    await page.keyboard.press("Escape");
    await detail.waitFor({state: "hidden"});
    await eventually(async () => assert.equal(await page.evaluate(() => document.activeElement.className.split(" ")[0]), "cl-row"));
    await row.click();
    await command(page, "mail.close").click();
    await detail.waitFor({state: "hidden"});
    await eventually(async () => assert.equal((await list.boundingBox()).width, wide));

    await inPane("bottom");
    await row.click();
    await detail.waitFor();
    const [top, below] = [await list.boundingBox(), await detail.boundingBox()];
    assert.ok(below.y >= top.y + top.height - 1 && Math.abs(below.x - top.x) < 2, "the pane is below the list");
    await screenshot("pane-bottom");
    await command(page, "mail.close").click();
    await detail.waitFor({state: "hidden"});
    await inPane("hidden");
    await eventually(async () => assert.ok(!await detail.isVisible()));
    await eventually(async () => assert.equal(await page.locator(".cl-row[aria-current]").count(), 0));
    await row.click();
    await detail.waitFor();
    await eventually(async () => assert.ok(!await list.isVisible()));
    await screenshot("pane-hidden");
    await page.keyboard.press("Escape");
    await list.waitFor();
    await eventually(async () => assert.ok(!await detail.isVisible()));
    await row.click();
    await command(page, "mail.back").click();
    await rows.waitFor();
}

// Ticking, a command for many, undo, the menu of the right button, favourites.
async function checkOrganising(page, screenshot) {
    const rows = page.locator(".cl-row:not(.cl-placeholder)");
    await rows.nth(0).locator("input[type=checkbox]").check();
    await rows.nth(1).locator("input[type=checkbox]").check();
    await eventually(async () => assert.equal(await page.locator(".cl-selection-count").innerText().then(text => text.trim()), "2 selected"));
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

    // Moved into a folder that does not exist yet, and back.
    const folder = text => page.locator(".cl-folder", {has: page.locator(".cl-folder-open", {hasText: text})}).first();
    const shelf = `Shelf ${Date.now()}`;
    await row(page, "This week on the coast").locator("input[type=checkbox]").check();
    await command(page, "mail.move").click();
    await screenshot("move-menu");
    await command(page, "mail.move.new").click();
    await page.locator(".cl-text-dialog input").fill(shelf);
    await command(page, "dialog.confirm").click();
    await row(page, "This week on the coast").waitFor({state: "detached"});
    await folder(shelf).waitFor();
    await command(page, "mail.undo").click();
    await row(page, "This week on the coast").waitFor();
    await call(page, "DELETE", `folders/${(await call(page, "GET", "folders")).items.find(item => item.name === shelf).id}?permanent=true`);
    await folder(shelf).waitFor({state: "detached"});

    // The own order of folders: by the menu, by dragging one between two others, and back to A to Z. Another browser of the same person sees it too.
    const stamp = Date.now(), parent = (await call(page, "POST", "folders", {accountId: (await call(page, "GET", "folders")).items[0].accountId, parentId: null, name: `Shelf ${stamp}`}));
    const wanted = ["Ants", "Bees", "Cats"].map(name => `${name} ${stamp}`);
    for (const name of wanted) await call(page, "POST", "folders", {accountId: parent.accountId, parentId: parent.id, name});
    const inOrder = async (...letters) => {
        const names = letters.map(letter => wanted.find(name => name.startsWith(letter)));
        await page.waitForFunction(({names, stamp}) => {
            const shown = [...document.querySelectorAll(".cl-folder-open .cl-truncate")].map(entry => entry.innerText).filter(text => text.endsWith(stamp) && !text.startsWith("Shelf"));
            return shown.join() === names.join();
        }, {names, stamp: `${stamp}`});
        // The page shows the order at once, the server has it a moment later.
        for (let tries = 0, stored; stored !== names.join(); tries++) {
            assert.ok(tries < 50, `the server has ${stored} instead of ${names}`);
            await page.waitForTimeout(100);
            stored = (await call(page, "GET", "folders")).items.filter(item => item.parentId === parent.id).map(item => item.name).join();
        }
    };
    const fromMenu = async (letter, item) => {
        await folder(wanted.find(name => name.startsWith(letter))).locator('[data-cl-command="folder.menu"]').click();
        await command(page, item).click();
    };
    await folder(wanted[2]).waitFor();
    await inOrder("A", "B", "C");
    await folder(wanted[0]).locator('[data-cl-command="folder.menu"]').click();
    await eventually(async () => assert.ok(await command(page, "folder.orderUp").isDisabled() && await command(page, "folder.orderByName").isDisabled(), "the first folder of a level without an order of its own"));
    await page.keyboard.press("Escape");
    await fromMenu("A", "folder.orderDown");
    await inOrder("B", "A", "C");
    await fromMenu("C", "folder.orderUp");
    await inOrder("B", "C", "A");

    // With the mouse: the line between two folders appears as soon as the folder moves.
    const between = async (letter, place) => {
        const source = await folder(wanted.find(name => name.startsWith(letter))).locator(".cl-truncate").boundingBox();
        await page.mouse.move(source.x + 20, source.y + source.height / 2);
        await page.mouse.down();
        await page.mouse.move(source.x + 24, source.y + source.height / 2 + 12, {steps: 4});
        const gap = page.locator(`.cl-folder-gap[data-cl-place="${place}"]`);
        await gap.waitFor({state: "attached"});
        const box = await gap.boundingBox();
        await page.mouse.move(box.x + 60, box.y + box.height / 2, {steps: 6});
        await page.locator(`.cl-folder-gap.cl-drop[data-cl-place="${place}"]`).waitFor({state: "attached"});
        if (letter === "A") await screenshot("folder-gap");
        await page.mouse.up();
        await gap.waitFor({state: "detached"});
    };
    await between("A", 0);
    await inOrder("A", "B", "C");
    await between("B", 3);
    await inOrder("A", "C", "B");
    await page.reload();
    await folder(wanted[2]).waitFor();
    await inOrder("A", "C", "B");
    await fromMenu("B", "folder.orderByName");
    await inOrder("A", "B", "C");
    await call(page, "DELETE", `folders/${parent.id}?permanent=true`);
    await folder(`Shelf ${stamp}`).waitFor({state: "detached"});

    // A folder of one's own: made, renamed by its key, and deleted.
    const name = `Smoke ${Date.now()}`;
    await command(page, "folder.new").first().click();
    await page.locator(".cl-text-dialog input").fill(name);
    await command(page, "dialog.confirm").click();
    await folder(name).waitFor();
    await folder(name).locator(".cl-folder-open").focus();
    await page.keyboard.press("F2");
    await page.locator(".cl-text-dialog input").fill(`Pier ${name}`);
    await command(page, "dialog.confirm").click();
    await folder(`Pier ${name}`).waitFor();
    await folder(`Pier ${name}`).locator('[data-cl-command="folder.menu"]').click();
    await command(page, "folder.delete").click();
    await command(page, "dialog.confirm").click();

    // It lies in the trash now, and from there it goes for good.
    await page.locator('.cl-folder:has([data-cl-role="trash"]) .cl-folder-toggle').waitFor();
    await screenshot("subfolder");
    const {items} = await call(page, "GET", "folders");
    const {id, parentId} = items.find(item => item.name === `Pier ${name}`);
    await call(page, "DELETE", `folders/${id}?parentId=${parentId}&permanent=true`);
    await folder(`Pier ${name}`).waitFor({state: "detached"});

    // A conversation opens in the list, by keys too, and one of its messages is read.
    await row(page, "Harbour project").focus();
    await page.keyboard.press("ArrowRight");
    const answer = page.locator(".cl-row-child", {hasText: "Thursday works"});
    await answer.click();
    await page.locator('.cl-card:not(.cl-collapsed) iframe[style*="block-size"]').first().waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-card:not(.cl-collapsed)").count(), 1));
    await screenshot("conversation");
    await answer.focus();
    await page.keyboard.press("ArrowLeft");
    await answer.waitFor({state: "detached"});

    // A group keeps its heading, and everything means what is in it as well.
    const count = await rows.count();
    const heading = page.locator('[data-cl-command="mail.group"]').first();
    await heading.click();
    await page.waitForFunction(count => document.querySelectorAll(".cl-row:not(.cl-placeholder)").length < count, count);
    await row(page, "").focus();
    await page.keyboard.press("Control+a");
    await eventually(async () => assert.equal(await page.locator(".cl-selection-count").innerText().then(text => text.trim()), `${count} selected`));
    await command(page, "mail.clearSelection").click();
    await heading.click();
    await page.waitForFunction(count => document.querySelectorAll(".cl-row:not(.cl-placeholder)").length === count, count);
}

// Reading: a conversation, pictures from the Internet stay away, a forged link is pointed out, nothing foreign runs.
async function checkReading(page, screenshot) {
    // A message that takes its time says so, and can be answered before it is there. The buttons stand above the text.
    let letGo;
    await page.route("**/api/v1/messages/*/body*", async route => { await new Promise(resolve => letGo = resolve); await route.continue(); }, {times: 1});
    await row(page, "The new logo").click();
    const loading = page.locator(".cl-card").first();
    await loading.locator(".cl-progress.cl-running").waitFor();
    await loading.locator(".cl-loading-note").getByText("Loading message…").waitFor();
    await page.waitForTimeout(700);
    await screenshot("message-loading");
    const buttons = await loading.locator('[data-cl-command="mail.reply"]').boundingBox();
    letGo();
    const text = await loading.locator("iframe").boundingBox();
    assert.ok(buttons.y + buttons.height <= text.y, "the buttons stand below the text");
    await loading.locator(".cl-progress.cl-running").waitFor({state: "detached"});
    await command(page, "mail.close").click();

    // Nobody in this mailbox asks for a receipt, so the answer of the server gets such a request.
    await page.evaluate(() => {
        const original = window.fetch;
        window.receiptAnswers = [];
        window.endReceipts = () => window.fetch = original;
        window.fetch = async (address, options) => {
            const path = new URL(address.url ?? address, location.href).pathname;
            if (path.endsWith("/actions/answer-receipt")) {
                window.receiptAnswers.push(JSON.parse(new TextDecoder().decode(await new Response(options.body).arrayBuffer())).send);
                return new Response(null, {status: 204});
            }

            const response = await original(address, options);
            if (!path.endsWith("/body")) return response;
            const body = await response.json();
            body.info.receipt = {asker: {name: "Dana Okafor", address: "dana@example.org"}, isFromSender: true};
            return new Response(JSON.stringify(body), {status: 200, headers: {"Content-Type": "application/json"}});
        };
    });
    await row(page, "Lunch on Friday?").click();
    await command(page, "mail.receipt.send").waitFor();
    await screenshot("receipt");
    await command(page, "mail.receipt.send").click();
    await command(page, "mail.receipt.send").waitFor({state: "detached"});
    await eventually(async () => assert.deepEqual(await page.evaluate(() => window.receiptAnswers), [true]));
    await page.evaluate(() => window.endReceipts());

    await row(page, "Harbour project").click();
    const card = page.locator(".cl-card").first();
    await card.frameLocator(".cl-frame").locator("body").getByText("updated figures").waitFor();
    await eventually(async () => assert.ok(await page.locator(".cl-card").count() >= 3, "the answer in Sent belongs to the conversation"));
    await eventually(async () => assert.ok(await card.locator(".cl-attachments li").count() >= 2));
    await screenshot("conversation");
    await row(page, "This week on the coast").click();
    await command(page, "mail.showImages").waitFor();
    await row(page, "Your account needs attention").click();
    await page.locator(".cl-notice.cl-warning").first().waitFor();
    await page.locator(".cl-external").first().waitFor();
    await command(page, "mail.message.more").click();
    await command(page, "mail.message.details").click();
    await page.locator(".cl-message-details pre", {hasText: "Subject: "}).waitFor();
    await screenshot("details");
    await page.keyboard.press("Escape");
    await page.locator(".cl-message-details").waitFor({state: "detached"});

    // Whose pictures are shown without a question can be typed in, and taken back at once.
    await openSettings(page, "mail", "reading");
    for (const sender of ["harbour@example.org", "news@example.org"]) {
        await page.locator('[data-cl-field="trusted"]').fill(sender);
        await command(page, "settings.trusted.add").click();
        await page.locator(".cl-settings-entry", {hasText: sender}).waitFor();
    }
    await command(page, "settings.trusted.removeAll").click();
    await command(page, "dialog.confirm").click();
    await eventually(async () => assert.equal(await command(page, "settings.trusted.remove").count(), 0));
    await command(page, "settings.close").click();
}

// A rule is made and then run on the mail that is already there. It is deleted again, and so are its flags. An empty filter stays.
async function checkRules(page, screenshot) {
    const inbox = (await call(page, "GET", "folders")).items.find(folder => folder.role === "inbox" && !folder.isShared);
    const flagged = async () => (await call(page, "POST", "messages/query", {scope: {folderIds: [inbox.id]}, filter: {isFlagged: true}, limit: 100})).items.map(item => item.message.id);
    const before = await flagged();
    const line = page.locator('[data-cl-rule="Harbour"]');
    await openSettings(page, "mail", "rules");
    await command(page, "rules.add").click();
    await page.fill("#cl-rule-name", "Harbour");
    if (!await page.locator('[data-cl-command="rules.condition.type"]').count()) await command(page, "rules.condition.add").click();
    await page.locator('[data-cl-command="rules.condition.type"]').selectOption("subject");
    await page.locator(".cl-rule-editor .cl-tokens input").first().fill("harbour project");
    await page.keyboard.press("Enter");

    // An address is suggested like in a message. Esc closes the suggestions and not the settings.
    await command(page, "rules.condition.add").click();
    await page.locator('[data-cl-command="rules.condition.type"]').nth(1).selectOption("from");
    const address = page.locator('.cl-rule-editor .cl-tokens input[role="combobox"]');
    await address.pressSequentially("dana");
    await command(page, "compose.takeSuggestion").first().waitFor();
    await screenshot("rule-suggestion");
    await page.keyboard.press("Escape");
    await command(page, "compose.takeSuggestion").first().waitFor({state: "detached"});
    await address.fill("");
    await address.pressSequentially("dana ok");
    await command(page, "compose.takeSuggestion").first().waitFor();
    await page.keyboard.press("Enter");
    await page.locator(".cl-rule-editor .cl-token", {hasText: "dana@example.org"}).waitFor();
    await page.locator('[data-cl-command="rules.condition.remove"]').nth(1).click();
    if (!await page.locator('[data-cl-command="rules.action.type"]').count()) await command(page, "rules.action.add").click();
    await page.locator('[data-cl-command="rules.action.type"]').selectOption("flag");
    await command(page, "rules.save").click();
    await line.locator('[data-cl-command="rules.item.more"]').click();
    await command(page, "rules.run").click();
    const panel = line.locator(".cl-rule-run");
    await panel.locator('[data-cl-command="rules.run.start"]:enabled').waitFor();
    await eventually(async () => assert.match(await panel.locator("[role=status]").innerText(), /^The rule applies to [1-9]\d* of \d+ messages\.$/));
    await eventually(async () => assert.deepEqual(await flagged(), before));
    await screenshot("rule-run");
    await panel.locator('[data-cl-command="rules.run.start"]').click();
    await panel.locator("progress").waitFor({state: "detached"});
    await panel.locator('[data-cl-command="rules.run.close"]:focus').waitFor();
    await eventually(async () => assert.match(await panel.locator("[role=status]").innerText(), /^Done: [1-9]\d* messages\.$/));
    const added = (await flagged()).filter(id => !before.includes(id));
    assert.ok(added.length > 0);
    await panel.locator('[data-cl-command="rules.run.close"]').click();
    await panel.waitFor({state: "detached"});
    await line.locator('[data-cl-command="rules.item.more"]').click();
    await command(page, "rules.delete").click();
    await command(page, "rules.confirm").click();
    await line.waitFor({state: "detached"});
    await call(page, "POST", "messages/batch", {target: {messageIds: added, sourceFolderId: inbox.id}, action: {type: "setFlagged", value: false}});

    // Whoever is away or has mail sent on is told above the inbox, also when that was set somewhere else.
    await page.keyboard.press("Escape");
    const settings = `accounts/${inbox.accountId}/`, change = {"If-Match": "*"};
    await call(page, "PUT", `${settings}auto-reply`, {mode: "scheduled", start: "2026-01-01T08:00:00Z", end: "2099-01-01T08:00:00Z", text: "Away"}, change);
    await call(page, "PUT", `${settings}forwarding`, {enabled: true, addresses: ["other@example.org"], keepCopy: true}, change);
    const away = page.locator('[data-cl-banner="reply"]'), sentOn = page.locator('[data-cl-banner="forwarding"]');
    await away.getByText(/^Automatic replies are on until .*2099/).waitFor();
    await sentOn.getByText("Your mail is forwarded to other@example.org.").waitFor();
    await screenshot("banners");
    await command(page, "mail.banner.stopReply").click();
    await away.waitFor({state: "detached"});
    await command(page, "mail.banner.closeForwarding").click();
    await sentOn.waitFor({state: "detached"});
    await call(page, "PUT", `${settings}forwarding`, {enabled: false, addresses: [], keepCopy: true}, change);
}

// What SOGo filters becomes rules, after somebody has seen what becomes of it. Afterwards the scripts are those of before.
async function checkSogo(page, screenshot) {
    const inbox = (await call(page, "GET", "folders")).items.find(folder => folder.role === "inbox" && !folder.isShared);
    const script = 'require ["fileinto","mailbox","regex"];\r\nif allof (header :contains "subject" "invoice") {\r\n    fileinto :create "Smoke invoices";\r\n}\r\n'
        + 'if allof (header :regex "subject" "^T-[0-9]+") {\r\n    discard;\r\n}\r\n'
        + 'if allof (address :is "from" "nas@example.test") {\r\n    fileinto "Shared/nobody@example.test/INBOX";\r\n}\r\n';
    const own = await withScripts(async ask => {
        const list = await ask("LISTSCRIPTS"), literal = list.includes('"cowlook"') ? await ask('GETSCRIPT "cowlook"') : null;
        await ask(`PUTSCRIPT "sogo" {${Buffer.byteLength(script)}+}\r\n${script}`);
        await ask('SETACTIVE "sogo"');
        return {text: literal && Buffer.from(literal).subarray(literal.indexOf("\n") + 1).subarray(0, Number(/\{(\d+)\}/.exec(literal)[1])).toString(), isActive: /"cowlook" ACTIVE/.test(list)};
    });
    try {
        await call(page, "GET", `accounts/${inbox.accountId}/rules?refresh=true`);
        await openSettings(page, "mail", "rules");
        await command(page, "rules.sogo").click();
        const dialog = page.locator(".cl-sogo-dialog");
        await dialog.locator('[data-cl-sogo-filter="taken"]', {hasText: "A folder is created for it."}).waitFor();
        await dialog.locator('[data-cl-sogo-filter="pattern"]', {hasText: "^T-[0-9]+"}).waitFor();
        await dialog.locator('[data-cl-sogo-filter="foreign-folder"]', {hasText: "Shared/nobody@example.test/INBOX"}).waitFor();
        await dialog.locator('[data-cl-sogo="lost"]').waitFor();
        await screenshot("sogo");
        await dialog.locator('[data-cl-command="dialog.confirm"]').click();
        await dialog.locator('[data-cl-sogo="done"]', {hasText: "One rule was added."}).waitFor();
        await page.keyboard.press("Escape");
        await dialog.waitFor({state: "detached"});
        await page.locator('[data-cl-rule="invoice → Smoke invoices"]').waitFor();
        await page.keyboard.press("Escape");
        await page.locator(".cl-folder", {hasText: "Smoke invoices"}).first().waitFor();
    } finally {
        await withScripts(async ask => {
            await ask('SETACTIVE ""');
            await ask('DELETESCRIPT "sogo"');
            if (own.text === null) await ask('DELETESCRIPT "cowlook"').catch(() => {});
            else await ask(`PUTSCRIPT "cowlook" {${Buffer.byteLength(own.text)}+}\r\n${own.text}`);
            if (own.isActive) await ask('SETACTIVE "cowlook"');
        });
        for (const folder of (await call(page, "GET", "folders")).items.filter(folder => folder.name === "Smoke invoices")) {
            await call(page, "DELETE", `folders/${folder.id}?permanent=true`);
        }
    }

    const {backend} = await call(page, "GET", `accounts/${inbox.accountId}/rules?refresh=true`);
    assert.equal(backend.state, own.isActive ? "managed" : own.text === null ? "empty" : "managedInactive");
}

// How strict the spam filter is, whom it lets through and refuses, and the way there from a message.
async function checkProtection(page, screenshot) {
    const inbox = (await call(page, "GET", "folders")).items.find(folder => folder.role === "inbox"), route = `accounts/${inbox.accountId}/protection`;
    for (const {pattern} of (await call(page, "GET", route)).senders.filter(sender => !sender.isForDomain)) await call(page, "PATCH", route, {sender: {pattern, isTrusted: null}});
    await openSettings(page, "mail", "protection");
    const scores = page.locator('[data-cl-note="scores"]'), listed = pattern => page.locator(`[data-cl-listed="${pattern}"]`);
    await scores.getByText(/^From 8 points .* from 15 /).waitFor();
    await page.locator('input[name="strictness"][value="strict"]').check();
    await scores.getByText(/^From 4\.8 points/).waitFor();
    await page.locator('[data-cl-field="sender"]').fill("shop.example");
    await command(page, "settings.protection.add").click();
    await listed("*@shop.example").getByText("Everybody at shop.example").waitFor();
    await page.locator('[data-cl-field="sender"]').fill("spam@evil.example");
    await page.locator('[data-cl-field="listing"]').selectOption("refuse");
    await command(page, "settings.protection.add").click();
    await listed("spam@evil.example").getByText("Always refuse").waitFor();
    await eventually(async () => assert.equal(await listed("*@partner.example").locator("button").count(), 0));
    await page.locator('[data-cl-setting="heldBackMail"]').selectOption("weekly");
    await page.locator('[data-cl-setting="encryptedSending"]').check();
    await page.locator('[data-cl-setting="encryptedSending"]:enabled').waitFor();
    await screenshot("protection");
    await listed("*@shop.example").locator("button").click();
    await listed("*@shop.example").waitFor({state: "detached"});
    await page.locator('input[name="strictness"][value="usual"]').check();
    await scores.getByText(/^From 8 points/).waitFor();
    const now = await call(page, "GET", route);
    assert.deepEqual([now.heldBackMail, now.encryptedSending, now.encryptedArrival], ["weekly", true, false]);
    await command(page, "settings.close").click();

    await row(page, "Harbour project").click();
    await page.locator('[data-cl-command="mail.message.more"]').last().click();
    await command(page, "mail.message.trust").click();
    await page.locator(".cl-question .cl-primary").click();
    await page.locator('[data-cl-note="trust"]:not(.cl-warning)').waitFor();
    await screenshot("protection-trust");
    const added = (await call(page, "GET", route)).senders.filter(sender => sender.isTrusted && !sender.isForDomain);
    assert.equal(added.length, 1);
    for (const pattern of [added[0].pattern, "spam@evil.example"]) await call(page, "PATCH", route, {sender: {pattern, isTrusted: null}});
    await call(page, "PATCH", route, {heldBackMail: "hourly", encryptedSending: false});
    await page.locator('[data-cl-folder-role="junk"], .cl-folder', {hasText: "Junk"}).first().click();
    await command(page, "mail.junk.filter").click();
    await scores.waitFor();
    await command(page, "settings.close").click();
}

// Mail of an old mailbox: fetched, refused for a wrong password, corrected, paused, and left alone.
async function checkMailFetch(page, screenshot) {
    const account = (await call(page, "GET", "folders")).items.find(folder => folder.role === "inbox").accountId, route = `accounts/${account}/mail-fetches`;
    for (const {id} of (await call(page, "GET", route)).items) await call(page, "DELETE", `${route}/${id}`);
    await openSettings(page, "account", "mailFetch");
    const old = page.locator('[data-cl-fetch="old@example.org"]');
    await page.locator('[data-cl-note="empty"]').waitFor();
    await page.locator('[data-cl-field="user"]').fill("old@example.org");
    await page.locator('[data-cl-field="password"]').fill("wrong");
    await page.locator('[data-cl-field="where"]').selectOption("own");
    await page.locator('[data-cl-field="age"]').selectOption("365");
    await command(page, "settings.fetch.add").click();
    await page.locator('[data-cl-fetch][data-cl-state="waiting"]').getByText("into “Old provider”").waitFor();
    await command(page, "settings.fetch.look").click();
    await page.locator('[data-cl-fetch][data-cl-state="credentials"]').waitFor();
    await screenshot("mail-fetch");
    await old.locator('[data-cl-command="settings.fetch.password"]').click();
    await page.locator('[data-cl-field="newPassword"]').fill("right");
    await page.keyboard.press("Enter");
    await page.locator('[data-cl-fetch][data-cl-state="waiting"]').waitFor();
    await command(page, "settings.fetch.look").click();
    await page.locator('[data-cl-fetch][data-cl-state="done"]').waitFor();
    await old.locator('[data-cl-command="settings.fetch.pause"]').click();
    await page.locator('[data-cl-fetch][data-cl-state="paused"]').waitFor();
    await old.locator('[data-cl-command="settings.fetch.delete"]').click();
    await page.locator(".cl-question .cl-primary").click();
    await old.waitFor({state: "detached"});
    await command(page, "settings.close").click();
}

// An address for a shop: made up, given another end, and deleted.
async function checkTemporaryAddresses(page, screenshot) {
    await openSettings(page, "account", "temporaryAddresses");
    await page.locator('[data-cl-field="purpose"]').waitFor();
    for (const left of await page.locator("[data-cl-temporary]").all()) assert.fail(`left over: ${await left.innerText()}`);
    await page.locator('[data-cl-note="empty"]').waitFor();
    await page.locator('[data-cl-field="purpose"]').fill("Shop with the green door");
    await page.locator('[data-cl-field="term"]').selectOption("7");
    await command(page, "settings.temporary.add").click();
    const entry = page.locator("[data-cl-temporary]", {hasText: "Shop with the green door"});
    await entry.locator("em", {hasText: /^until /}).waitFor();
    await screenshot("temporary-addresses");
    await entry.locator('[data-cl-command="settings.temporary.extend"]').click();
    await command(page, "settings.temporary.extend.0").click();
    await entry.locator("em", {hasText: "does not end by itself"}).waitFor();
    await entry.locator('[data-cl-command="settings.temporary.delete"]').click();
    await command(page, "dialog.confirm").click();
    await entry.waitFor({state: "detached"});
    await command(page, "settings.close").click();
}

// Mail that arrives above what somebody is reading does not move it, and a button leads there.
async function checkQuarantine(page, screenshot) {
    await page.locator('.cl-folder [data-cl-role="junk"]').first().click();
    await command(page, "mail.junk.quarantine").click();
    const item = page.locator(".cl-quarantine > li[data-cl-reason=rejected]");
    await item.locator('[data-cl-command="settings.quarantine.show"]').click();
    const text = item.frameLocator(".cl-frame").locator("body");
    await text.getByText("please confirm your data").waitFor();
    await eventually(async () => assert.equal(await text.locator("a[href], img").count(), 0));
    await item.getByText("invoice.zip").waitFor();
    await eventually(async () => assert.equal(await page.locator('.cl-quarantine > li[data-cl-reason=virus] [data-cl-command="settings.quarantine.release"]').isEnabled(), false));
    await screenshot("quarantine");
    await item.locator('[data-cl-command="settings.quarantine.release"]').click();
    await command(page, "dialog.confirm").click();
    await page.locator("[data-cl-note=released]").waitFor();
    await eventually(async () => assert.equal(await item.count(), 0));
    await command(page, "settings.quarantine.deleteAll").click();
    await command(page, "dialog.confirm").click();
    await page.locator("[data-cl-note=empty]").waitFor();
    await page.setViewportSize({width: 390, height: 844});
    await command(page, "settings.close").click();
}

// Texts to insert while writing have a page of their own.
async function checkTemplates(page, screenshot) {
    const name = `Thanks ${Date.now()}`, entry = page.locator(`[data-cl-text="${name}"]`), text = page.locator(".cl-settings-form iframe").contentFrame().locator("body");
    await openSettings(page, "mail", "templates");
    await command(page, "settings.template.new").click();
    await page.locator('[data-cl-field="name"]:focus').waitFor();
    await page.keyboard.type(name);
    await text.click();
    await page.keyboard.type("Thank you for your message.");
    await screenshot("settings-template");

    // Nobody loses what is not saved by going to another page.
    await page.locator('[data-cl-page="compose"]').click();
    await command(page, "settings.stay").click();
    await command(page, "settings.template.save").click();
    await entry.waitFor();
    await screenshot("settings-templates");
    await page.locator('[data-cl-page="compose"]').click();
    await command(page, "settings.signature.new").waitFor();
    await eventually(async () => assert.equal(await entry.count(), 0));
    await command(page, "settings.close").click();

    await command(page, "mail.new").click();
    await page.locator(".cl-compose iframe").contentFrame().locator("body[contenteditable]").click();
    await command(page, "compose.templates").click();
    await page.locator('.cl-menu-list [data-cl-command="compose.template.use"]', {hasText: name}).click();
    await page.locator(".cl-compose iframe").contentFrame().getByText("Thank you for your message.").waitFor();
    await command(page, "compose.templates").click();
    await command(page, "compose.template.manage").click();
    await entry.locator('[data-cl-command="settings.template.delete"]').click();
    await screenshot("settings-template-delete");
    await command(page, "dialog.confirm").click();
    await entry.waitFor({state: "detached"});
    await command(page, "settings.close").click();
    await command(page, "compose.discard").click();
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
}

// Which commands stand on a row, in the bar and below a message.
async function checkActions(page, screenshot) {
    const line = row(page, "Lunch on Friday?"), bar = page.locator(".cl-command-bar");
    const names = selector => page.locator(selector).evaluateAll(buttons => buttons.map(button => button.dataset.clCommand));
    const choose = async (place, name) => page.locator(`[data-cl-place="${place}"] input[value="${name}"]`).click();

    // A menu that follows another one comes by itself, while nothing else happens in the mailbox.
    await page.waitForTimeout(3000);
    await line.click({button: "right"});
    await page.locator('.cl-context-menu [data-cl-command="mail.categorize"]').click();
    await page.locator('.cl-context-menu [data-cl-command="mail.categorize.one"]').first().waitFor({timeout: 3000});
    await escapeFrom(page, ".cl-context-menu");
    await page.locator(".cl-context-menu").waitFor({state: "detached"});
    await line.hover();
    await eventually(async () => assert.deepEqual(await line.locator(".cl-row-actions button").evaluateAll(buttons => buttons.map(button => button.dataset.clCommand)), ["mail.row.read", "mail.row.flag", "mail.row.archive", "mail.row.trash"]));
    await openSettings(page, "mail", "actions");
    for (const name of ["read", "archive", "move", "pin"]) await choose("row", name);
    for (const name of ["junk", "pin", "categorize", "snooze"]) await choose("bar", name);
    for (const name of ["print", "task"]) await choose("message", name);
    await screenshot("settings-actions");
    await command(page, "settings.close").click();
    await page.reload();
    await line.hover();
    await eventually(async () => assert.deepEqual(await names(".cl-row:hover .cl-row-actions button"), ["mail.row.flag", "mail.row.pin", "mail.row.move", "mail.row.trash"]));
    await screenshot("row-actions");
    await line.locator('[data-cl-command="mail.row.move"]').click();
    await command(page, "dialog.cancel").click();
    await line.click();
    await page.locator(".cl-card iframe").waitFor();
    await eventually(async () => assert.deepEqual(await names(".cl-card .cl-message-actions > button.cl-icon-button"), ["mail.message.task.direct", "mail.message.print.direct"]));
    for (const name of ["mail.trash", "mail.move", "mail.flag", "mail.sweep"]) await bar.locator(`[data-cl-command="${name}"]`).waitFor();
    for (const name of ["mail.junk", "mail.pin", "mail.categorize", "mail.snooze"]) assert.equal(await bar.locator(`[data-cl-command="${name}"]`).count(), 0);

    // What is not in the bar is behind the last button, and a menu among it opens at once.
    await command(page, "mail.moreActions").click();
    await eventually(async () => assert.deepEqual(await names('.cl-menu-list [role="menuitem"]'), ["mail.junk", "mail.pin", "mail.categorize", "mail.snooze"]));
    await screenshot("more-actions");
    await page.locator('.cl-menu-list [data-cl-command="mail.categorize"]').click();
    await page.locator('.cl-menu-list [data-cl-command="mail.categorize.one"]:focus').waitFor();
    await screenshot("more-actions-menu");
    await page.keyboard.press("Escape");
    await row(page, "This week on the coast").click();
    await bar.locator('[data-cl-command="mail.categorize"]').waitFor({state: "detached"});
    await page.locator(".cl-card iframe").waitFor();

    // "Undo" does not push the bar into a second line.
    await openSettings(page, "mail", "actions");
    await command(page, "settings.actions.reset").click();
    await page.locator('[data-cl-command="settings.actions.reset"]:disabled').waitFor();
    await command(page, "settings.close").click();
    const height = async () => (await bar.boundingBox()).height;
    const before = await height();
    await bar.locator('[data-cl-command="mail.pin"]').click();
    await command(page, "mail.undo").waitFor();
    await page.waitForTimeout(300);
    await screenshot("undo-in-bar");
    await eventually(async () => assert.equal(await height(), before));
    await command(page, "mail.undo").click();
    await command(page, "mail.undo").waitFor({state: "detached"});
}

async function checkFiling(page, screenshot) {
    const {id: account} = (await call(page, "GET", "accounts")).items[0];
    const folders = (await call(page, "GET", "folders")).items.filter(folder => !folder.isShared);
    const [inbox, trash, sent] = ["inbox", "trash", "sent"].map(role => folders.find(folder => folder.role === role));
    const find = async (folder, subject) => (await call(page, "POST", "messages/query", {scope: {folderIds: [folder.id]}, filter: {subject}})).items.map(item => item.message);
    const until = async (check, what) => { for (let left = 60; !await check(); left--) { assert.ok(left > 0, what); await page.waitForTimeout(500); } };
    const rules = async () => (await call(page, "GET", `accounts/${account}/rules`)).items;
    const names = async () => (await rules()).map(rule => rule.name);
    const before = await names(), quiet = `Quiet ${Date.now()}`, bills = `Bills ${Date.now()}`;

    // The number beside a search folder follows the mail, although nobody opens it.
    const searches = [{id: crypto.randomUUID(), name: "Quiet ones", search: `subject:"${quiet}"`, folderId: null}];
    await call(page, "PATCH", "settings", {mail: {folders: {searches}}});
    await page.reload();
    const folder = page.locator('.cl-folder:has([data-cl-command="mail.savedSearch.open"])', {hasText: "Quiet ones"});
    await folder.waitFor();
    await eventually(async () => assert.equal(await folder.locator(".cl-count").count(), 0));
    await sendToMyself(page, quiet, "<p>Who is in?</p>");
    await row(page, quiet).waitFor({timeout: 30000});
    await folder.locator(".cl-count", {hasText: /^1/}).waitFor();

    // An ignored conversation goes to the trash, and the mail server sends every answer after it.
    await row(page, quiet).click({button: "right"});
    await screenshot("filing-menu");
    await command(page, "mail.message.ignore").click();
    await screenshot("ignore-conversation");
    await command(page, "dialog.confirm").click();
    await row(page, quiet).waitFor({state: "detached"});
    await folder.locator(".cl-count").waitFor({state: "detached"});
    await eventually(async () => assert.deepEqual(await names(), ["Ignored conversations", ...before]));
    const answer = async () => {
        const [message] = await find(sent, quiet);
        const {id, from, subject} = await call(page, "POST", "drafts", {mode: "reply", messageId: message.id});
        const {etag} = await call(page, "PUT", `drafts/${id}`, {from, to: [{name: null, address}], cc: [], bcc: [], subject, html: "<p>Me</p>"});
        await call(page, "POST", `drafts/${id}/actions/send`, {etag, undoSeconds: 0, sendAt: null});
    };
    await answer();
    await until(async () => (await find(trash, quiet)).length === 2, "The answer is not in the trash.");
    await eventually(async () => assert.equal((await find(inbox, quiet)).length, 0));

    // The message says so itself, and there it is taken back.
    await page.locator('.cl-folder [data-cl-role="trash"]').first().click();
    await row(page, quiet).click();
    await command(page, "mail.message.more").first().click();
    const entry = command(page, "mail.message.ignore");
    await eventually(async () => assert.equal(await entry.getAttribute("aria-checked"), "true"));
    await entry.click();
    await until(async () => (await find(inbox, quiet)).length === 2, "The conversation is not back.");
    await eventually(async () => assert.deepEqual(await names(), before));
    await page.locator('.cl-folder [data-cl-role="inbox"]').first().click();

    // Mail of a sender always goes to the same folder.
    const written = async folder => (await call(page, "POST", "messages/query", {scope: {folderIds: [folder.id]}, filter: {from: address}, limit: 200})).items.map(item => item.message.id);
    const own = await written(inbox);
    await sendToMyself(page, bills, "<p>One</p>");
    await row(page, bills).click({timeout: 30000});
    await command(page, "mail.move").click();
    await command(page, "mail.move.always").click();
    await page.locator('[data-cl-command="folder.choose"]', {hasText: /^Archive$/}).click();
    await screenshot("always-move");
    await command(page, "dialog.confirm").click();
    await row(page, bills).waitFor({state: "detached"});
    await page.locator(".cl-card").first().waitFor({state: "detached"});
    await eventually(async () => assert.deepEqual(await names(), ["To Archive", ...before]));
    await sendToMyself(page, bills, "<p>Two</p>");
    const archive = folders.find(candidate => candidate.role === "archive");
    await until(async () => (await find(archive, bills)).length === 2, "The second message is not in the archive.");

    // What else had come from there goes back to its place.
    const moved = (await written(archive)).filter(id => own.includes(id));
    if (moved.length) await call(page, "POST", "messages/batch", {target: {messageIds: moved, sourceFolderId: archive.id}, action: {type: "move", folderId: inbox.id}});
    const {items, etag} = await call(page, "GET", `accounts/${account}/rules`);
    await call(page, "PUT", `accounts/${account}/rules`, {items: items.filter(rule => rule.name !== "To Archive")}, {"If-Match": etag});
    const found = await find(archive, bills);
    await call(page, "POST", "messages/batch", {target: {messageIds: found.map(message => message.id), sourceFolderId: archive.id}, action: {type: "delete", isPermanent: true}});
    for (const subject of [quiet, bills]) await deleteForGood(page, subject);
    await page.reload();
    await row(page, "Harbour project").waitFor();
}

async function checkArriving(page, screenshot) {
    const button = command(page, "mail.showNew"), list = page.locator(".cl-rows");
    const first = () => list.evaluate(box => [...box.querySelectorAll("[data-cl-row]")].find(row => row.getBoundingClientRect().bottom > box.getBoundingClientRect().top).dataset.clRow);
    await page.setViewportSize({width: 1440, height: 420});
    await list.evaluate(box => box.scrollTop = 220);
    await page.waitForTimeout(300);
    const before = await first();
    await sendToMyself(page, "Above the others", "<p>New</p>");
    await button.waitFor({timeout: 30000});
    await eventually(async () => assert.match(await button.innerText(), /^1 new message$/));
    await eventually(async () => assert.equal(await first(), before));
    await screenshot("new-mail-above");
    await button.click();
    await button.waitFor({state: "detached"});
    await page.locator("[data-cl-row]:focus", {hasText: "Above the others"}).waitFor();
    await eventually(async () => assert.ok(await list.evaluate(box => box.scrollTop) < 5));

    // Whoever scrolls up needs no button.
    await list.evaluate(box => box.scrollTop = 220);
    await page.waitForTimeout(300);
    await sendToMyself(page, "Above once more", "<p>New</p>");
    await button.waitFor({timeout: 30000});
    await list.hover();
    await page.mouse.wheel(0, -900);
    await button.waitFor({state: "detached"});
    await page.setViewportSize({width: 1440, height: 920});
    for (const subject of ["Above the others", "Above once more"]) await deleteForGood(page, subject);
}

// A calendar gets a colour that is not in the menu.
async function checkColour(page, screenshot) {
    await command(page, "module.calendar").click();
    const entry = page.locator(".cl-calendar-entry").first();
    await entry.waitFor();
    const {id, color} = (await call(page, "GET", "calendars")).items[0];
    await entry.locator('[data-cl-command="calendar.calendar.more"]').click();
    await command(page, "calendar.calendar.color.other").click();
    await page.locator('[data-cl-field="colour"]').fill("#12ab9f");
    await screenshot("calendar-colour");
    const saved = page.waitForResponse(response => response.request().method() === "PATCH" && response.url().endsWith(id));
    await command(page, "dialog.confirm").click();
    assert.equal((await saved).status(), 200);
    await page.locator('.cl-calendar-entry[style*="--cl-swatch-accent:light-dark(#12ab9f"]').waitFor();
    assert.equal((await call(page, "GET", "calendars")).items.find(calendar => calendar.id === id).color.toLowerCase(), "#12ab9f");
    await call(page, "PATCH", `calendars/${id}`, {color});
    await command(page, "module.mail").click();
}

// First what cowlook knows, then what the mail server finds in the texts. A broken answer can be repeated.
// A search in a folder and what is below it, with its words marked, and a folder as one file.
/** Installed like an application, and told about news while no tab is open. Only Chromium lets a test play the push service. */
async function checkNotices(page, engine, screenshot) {
    const manifest = await page.evaluate(async () => (await fetch(document.querySelector("link[rel=manifest]").href)).json());
    assert.equal(manifest.display, "standalone");
    for (const icon of [...manifest.icons.map(icon => icon.src), "/apple-touch-icon.png", "/badge.png"]) assert.equal((await page.request.get(new URL(icon, base).href)).status(), 200, icon);

    // What another application on the phone shares arrives as a message that is begun.
    await page.goto(new URL("mail/compose/new?title=Ferry%20times&text=From%20Monday&url=https%3A%2F%2Fexample.org%2Fferry", base).href);
    await page.waitForURL(/\/mail\/compose\/[0-9a-f-]{36}$/);
    await eventually(async () => assert.equal(await page.inputValue("#cl-subject"), "Ferry times"));
    await page.frameLocator(".cl-editor-frame").locator("body").getByText("https://example.org/ferry").waitFor();
    await command(page, "compose.discard").click();
    await page.waitForURL(url => !url.pathname.startsWith("/mail/compose/"));
    await row(page, "Harbour project").waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-compose").count(), 0, "one link has begun two messages"));
    if (engine !== "chromium") {
        await openSettings(page, "general", "notifications");
        await page.getByText("While cowlook is closed").waitFor();
        await screenshot("notices");
        await page.keyboard.press("Escape");
        return;
    }

    await page.context().grantPermissions(["notifications"]);
    let kept = null;
    const answer = state => ({contentType: "application/json", body: JSON.stringify({state, key: "BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8", showsDetails: kept?.showsDetails ?? true})});
    await page.route("**/api/v1/session/notices", route => {
        const method = route.request().method();
        kept = method === "PUT" ? route.request().postDataJSON() : method === "DELETE" ? null : kept;
        return method === "DELETE" ? route.fulfill({status: 204}) : route.fulfill(answer(kept ? "on" : "off"));
    });
    await page.route("**/api/v1/session/notices/actions/test", route => route.fulfill({contentType: "application/json", body: '{"isTaken":true}'}));
    const play = () => {
        let agreed = null;
        const bytes = length => new Uint8Array(length).fill(7).buffer;
        PushManager.prototype.getSubscription = async () => agreed;
        PushManager.prototype.subscribe = async options => agreed = {endpoint: "https://fcm.googleapis.com/fcm/send/journey", options: {applicationServerKey: Uint8Array.from(atob(options.applicationServerKey.replaceAll("-", "+").replaceAll("_", "/")), sign => sign.charCodeAt(0)).buffer},
            getKey: name => bytes(name === "auth" ? 16 : 65), unsubscribe: async () => !!(agreed = null) || true};
    };
    await page.addInitScript(play);
    await page.evaluate(play);
    await openSettings(page, "general", "notifications");
    await command(page, "settings.notices").check();
    await command(page, "settings.noticeTest").waitFor();
    assert.deepEqual([kept.endpoint, kept.secret.length, kept.language, kept.showsDetails], ["https://fcm.googleapis.com/fcm/send/journey", 22, "en", true]);
    await command(page, "settings.noticeDetails").uncheck();
    for (let attempt = 0; attempt < 40 && kept.showsDetails; attempt++) await page.waitForTimeout(100);
    assert.equal(kept.showsDetails, false);
    await command(page, "settings.noticeTest").click();
    await page.getByText("The example is on its way.").waitFor();
    await screenshot("notices");
    await page.keyboard.press("Escape");

    // The script itself, as the browser wakes it.
    const session = await page.context().newCDPSession(page);
    let registrationId = null;
    session.on("ServiceWorker.workerRegistrationUpdated", event => registrationId = event.registrations.at(-1)?.registrationId ?? registrationId);
    await session.send("ServiceWorker.enable");
    for (let attempt = 0; attempt < 40 && !registrationId; attempt++) await page.waitForTimeout(100);
    const push = notice => session.send("ServiceWorker.deliverPushMessage", {origin: new URL(base).origin, registrationId, data: JSON.stringify(notice)});
    const shown = () => page.evaluate(async () => (await (await navigator.serviceWorker.getRegistration()).getNotifications()).map(notice => [notice.tag, notice.title, notice.body, notice.data.url]));
    await push({kind: "test", id: "test", title: "It works", body: "Like this", url: "/mail"});
    for (let attempt = 0; attempt < 40 && (await shown()).length === 0; attempt++) await page.waitForTimeout(100);
    await eventually(async () => assert.deepEqual(await shown(), [["test", "It works", "Like this", "/mail"]]));
    await session.detach();

    // A click on a notice opens the message, in this tab or in a new one.
    const inbox = (await call(page, "GET", "folders")).items.find(folder => folder.role === "inbox");
    const [{message}] = (await call(page, "POST", "messages/query", {scope: {folderIds: [inbox.id]}, filter: {subject: "coast"}})).items;
    await page.goto(new URL(`mail?open=${message.id}`, base).href);
    await page.locator('h2[tabindex="-1"]', {hasText: "This week on the coast"}).waitFor();
    assert.equal(new URL(page.url()).search, "");
    await openSettings(page, "general", "notifications");
    await command(page, "settings.notices").uncheck();
    await command(page, "settings.noticeTest").waitFor({state: "detached"});
    assert.equal(kept, null);
    await page.keyboard.press("Escape");
    await page.unroute("**/api/v1/session/notices");
    await page.unroute("**/api/v1/session/notices/actions/test");
}

async function checkSearchPlaces(page, screenshot) {
    const folders = (await call(page, "GET", "folders")).items, inbox = folders.find(folder => folder.role === "inbox" && !folder.isShared), stamp = Date.now();
    const parent = await call(page, "POST", "folders", {accountId: inbox.accountId, parentId: null, name: `Cabinet ${stamp}`});
    const child = await call(page, "POST", "folders", {accountId: inbox.accountId, parentId: parent.id, name: "Drawer"});
    const [message] = (await call(page, "POST", "messages/query", {scope: {folderIds: [inbox.id]}, filter: {subject: "harbour project"}})).items.map(item => item.message);
    await call(page, "POST", "messages/batch", {target: {messageIds: [message.id], sourceFolderId: inbox.id}, action: {type: "copy", folderId: child.id}});
    await page.reload();
    const place = name => page.locator(".cl-folder", {hasText: name}).first();
    await place(`Cabinet ${stamp}`).locator(".cl-folder-open").click();
    await page.locator(".cl-list h1", {hasText: `Cabinet ${stamp}`}).waitFor();
    const search = page.locator("input[type=search]").first();
    await search.fill("harb subject:project");
    await page.locator('[data-cl-scope="subfolders"]').click();
    const hit = row(page, "Harbour project");
    await hit.locator(".cl-place", {hasText: "Drawer"}).waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-row:not(.cl-placeholder)").count(), 1));
    await eventually(async () => assert.deepEqual(await hit.locator(".cl-subject mark, .cl-other-lines .cl-truncate mark").allInnerTexts(), ["Harb", "project"]));
    await screenshot("search-subfolders");
    await search.fill("");
    await search.press("Escape");

    const drawer = place("Drawer");
    await drawer.hover();
    await drawer.locator('[data-cl-command="folder.menu"]').click();
    const [archive] = await Promise.all([page.waitForEvent("download"), command(page, "folder.export").click()]);
    assert.equal(archive.suggestedFilename(), "Drawer.zip");
    const file = require("node:fs").readFileSync(await archive.path());
    assert.deepEqual([file.subarray(0, 2).toString(), file.includes("Harbour project"), file.length > 300], ["PK", true, true]);

    // The same file goes into the folder above, dropped on the page, and only once.
    await place(`Cabinet ${stamp}`).locator(".cl-folder-open").click();
    await page.locator(".cl-list h1", {hasText: `Cabinet ${stamp}`}).waitFor();
    await page.locator(".cl-list .cl-empty, .cl-list").first().waitFor();
    for (const expected of ["One message was added.", "One was there already."]) {
        await dropBytes(page, ".cl-list-header", "Drawer.zip", file);
        await page.locator(".cl-import-dialog").waitFor();
        await page.locator('.cl-import-dialog [data-cl-command="dialog.confirm"]:enabled').click();
        await page.locator(".cl-import-result", {hasText: expected}).waitFor();
        await screenshot("import-messages");
        await command(page, "dialog.cancel").click();
    }
    await row(page, "Harbour project").waitFor();
    await call(page, "DELETE", `folders/${parent.id}?permanent=true`);
    await page.reload();
    await row(page, "Harbour project").waitFor();
}

// A message once more, and how full the mailbox is.
async function checkAsNew(page, screenshot) {
    await page.route("**/api/v1/accounts/*/storage", async route => route.fulfill({json: {...await (await route.fetch()).json(), usedBytes: 8.6e9, limitBytes: 1e10}}));
    await page.reload();
    await command(page, "folder.quota").waitFor();
    await eventually(async () => assert.match(await command(page, "folder.quota").innerText(), /^8\.0 GB of 9\.3 GB are used\.$/));
    await row(page, "Access to the site").click();
    await page.locator(".cl-card iframe").waitFor();
    await screenshot("quota-line");
    await command(page, "mail.message.more").first().click();
    await command(page, "mail.message.asNew").click();
    await page.locator(".cl-compose").waitFor();
    await eventually(async () => assert.equal(await page.inputValue("#cl-subject"), "Access to the site"));
    await page.locator(".cl-compose .cl-chip", {hasText: /alice/i}).first().waitFor();
    await screenshot("edit-as-new");
    await command(page, "compose.discard").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
    await page.unroute("**/api/v1/accounts/*/storage");
}

async function checkSearch(page, screenshot) {
    const search = page.locator("input[type=search]").first();
    await page.route("**/api/v1/messages/query", route => route.fulfill({contentType: "application/json", body: "{"}), {times: 1});
    await search.focus();
    await page.evaluate(() => document.activeElement.toggleAttribute("data-journey", true));
    await search.fill("coast");
    await command(page, "mail.retry").click();
    await row(page, "This week on the coast").waitFor();
    await eventually(async () => assert.equal(await page.locator("input[type=search][data-journey]").count(), 1, "the search field was made anew while somebody used it"));

    // Nobody waits for the results while typing: the server hears of a word and not of its letters, and Enter does not wait.
    const questions = [], note = request => request.url().endsWith("/messages/query") && request.postData().includes('"text"') && questions.push(JSON.parse(request.postData()).filter.text);
    page.on("request", note);
    await search.fill("");
    await search.pressSequentially("coast", {delay: 200});
    assert.deepEqual(questions, []);
    await page.keyboard.press("Enter");
    await eventually(async () => assert.equal(questions[0], "coast"));
    await search.pressSequentially("al", {delay: 40});
    assert.equal(await search.inputValue(), "coastal");
    await eventually(async () => assert.equal(questions.at(-1), "coastal"));
    assert.ok(!questions.includes("coasta"), questions.join());
    page.off("request", note);
    await search.fill("finished subject:minutes");
    await row(page, "Minutes of the December meeting").locator(".cl-place").waitFor();
    await search.fill("");
    await row(page, "Harbour project").waitFor();
    await search.press("Escape");

    // The form writes what somebody could have typed, and understands it again.
    await command(page, "mail.search.conditions").click();
    await page.locator('[data-cl-field="from"]').fill("Ben Carter");
    await page.locator('[data-cl-field="after"]').fill("2020-01-31");
    await screenshot("search-form");
    await page.keyboard.press("Enter");
    await page.waitForFunction(() => document.querySelector("input[type=search]").value === 'from:"Ben Carter" after:2020-01-31');
    await row(page, "Access to the site").waitFor();
    await command(page, "mail.search.conditions").click();
    await eventually(async () => assert.equal(await page.locator('[data-cl-field="after"]').inputValue(), "2020-01-31"));
    await page.keyboard.press("Escape");

    // A search that stands among the folders. The button is gone as long as it is the one that is open.
    await Promise.all([page.waitForResponse("**/api/v1/messages/query"), search.fill("site from:ben")]);
    await command(page, "mail.search.save").click();
    await eventually(async () => assert.equal(await page.locator(".cl-text-dialog input").inputValue(), "site from:ben"));
    await page.locator(".cl-text-dialog input").fill("From Ben");
    await page.keyboard.press("Enter");
    const saved = page.locator('.cl-folder:has([data-cl-command="mail.savedSearch.open"])', {hasText: "From Ben"});
    await saved.locator("[aria-current=page]").waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-list h1").innerText(), "From Ben"));
    await eventually(async () => assert.equal(await page.locator('[data-cl-command="mail.search.save"]').count(), 0));
    await screenshot("saved-search");
    await page.locator('.cl-folder [data-cl-role="inbox"]').first().click();
    await row(page, "Harbour project").waitFor();
    await saved.locator('[data-cl-command="mail.savedSearch.open"]').click();
    await row(page, "Access to the site").waitFor();
    await eventually(async () => assert.equal(await search.inputValue(), "site from:ben"));
    await page.reload();
    await row(page, "Harbour project").waitFor();
    await saved.hover();
    await saved.locator('[data-cl-command="savedSearch.menu"]').click();
    await command(page, "savedSearch.delete").click();
    await saved.waitFor({state: "detached"});
    await search.fill("");
    await row(page, "This week on the coast").waitFor();

    // The suggestions lie above the list as long as the field is in use.
    await page.locator(".cl-list h1").focus();
    await page.locator(".cl-suggestions").waitFor({state: "detached"});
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
    await eventually(async () => assert.match(await page.inputValue("#cl-subject"), /^RE: Lunch on Friday/));
    await text.getByText("harbour cafe").waitFor();
    await screenshot("reply");
    await command(page, "compose.close").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});

    await command(page, "mail.new").click();
    // Pasted in one go. One of them goes to another field with its menu, and is taken away there.
    await page.fill("#cl-to", `${address}, second@example.org, `);
    await page.locator(".cl-chip", {hasText: "second@"}).click({button: "right"});
    await screenshot("recipient-menu");
    await command(page, "compose.recipient.cc").click();
    await page.locator(".cl-people:has(#cl-cc) .cl-chip", {hasText: "second@"}).focus();
    await page.keyboard.press("Delete");
    await page.waitForFunction(() => document.querySelectorAll(".cl-chip").length === 1);
    await eventually(async () => assert.equal(await page.inputValue("#cl-to"), ""));
    await page.fill("#cl-subject", subject);
    await text.click();
    await page.keyboard.type("Written in ");
    await command(page, "compose.format.bold").click();
    await page.keyboard.type(engine);
    const [chooser] = await Promise.all([page.waitForEvent("filechooser"), command(page, "compose.attachFile").click()]);
    await chooser.setFiles([{name: "Größe.txt", mimeType: "text/plain", buffer: Buffer.from("hello")}]);
    await page.locator(".cl-file progress").waitFor({state: "detached"});

    // The mail server of the development stack takes ten megabytes. What cannot fit is refused before it is uploaded.
    const [another] = await Promise.all([page.waitForEvent("filechooser"), command(page, "compose.attachFile").click()]);
    await another.setFiles([{name: "film.bin", mimeType: "application/octet-stream", buffer: Buffer.alloc(9e6)}]);
    await page.locator(".cl-compose .cl-notice", {hasText: "film.bin"}).waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-file").count(), 1));
    await command(page, "compose.more").click();
    await command(page, "compose.receipt").click();
    await page.locator(".cl-compose .cl-receipt").waitFor();
    await page.locator('[data-cl-save-state="Saved"]').waitFor();
    await screenshot("compose");
    await text.click();
    await page.keyboard.press("ControlOrMeta+Enter");
    await command(page, "compose.undoSend").click();
    await eventually(async () => assert.equal(await page.inputValue("#cl-subject"), subject));
    await page.locator(".cl-compose .cl-receipt").waitFor();
    await eventually(async () => assert.match(await text.innerHTML(), new RegExp(`(<b>|bold)[^]*${engine}`)));

    // It goes on in a window of its own, which closes when the message is sent. This one tells the rest.
    const [own] = await Promise.all([page.waitForEvent("popup"), command(page, "compose.window").click()]);
    await own.frameLocator(".cl-editor-frame").locator("body").getByText(engine).waitFor();
    await page.locator(".cl-compose").waitFor({state: "detached"});
    await eventually(async () => assert.equal(await own.inputValue("#cl-subject"), subject));
    await eventually(async () => assert.ok((await own.title()).startsWith(subject)));
    await eventually(async () => assert.equal(await own.locator(".cl-topbar").count(), 0));
    await checkAccessibility(own, "compose-window");
    await Promise.all([own.waitForEvent("close"), command(own, "compose.send").click()]);
    await page.locator('[data-cl-send-state="done"]').waitFor({timeout: 25000});
    await row(page, subject).waitFor({timeout: 25000});
    await row(page, subject).click();
    await page.locator(".cl-attachments", {hasText: "Größe.txt"}).waitFor();

    // Nothing may be open that is deleted behind the back of the page. It would ask for it once more and be told 404.
    await page.reload();
    await row(page, subject).waitFor();
    await deleteForGood(page, subject);
    await row(page, subject).waitFor({state: "detached"});

    // Put off for two days, and then sent at once after all.
    await sendToMyself(page, subject, "<p>Later</p>", new Date(Date.now() + 2 * 864e5).toISOString());
    await page.locator(".cl-folders button", {hasText: "Outbox"}).click();
    await command(page, "outbox.changeTime").click();
    await command(page, "dialog.confirm").click();
    await command(page, "outbox.sendNow").waitFor();
    await screenshot("outbox");
    await command(page, "outbox.sendNow").click();
    await page.locator('[data-cl-send-state="done"]').waitFor({timeout: 25000});
    await command(page, "outbox.close").click();
    await row(page, subject).waitFor({timeout: 25000});
    await deleteForGood(page, subject);
    await row(page, subject).waitFor({state: "detached"});

    // Without formatting: asked first, then the buttons are gone, and the original below has its marks.
    await row(page, "Lunch on Friday?").click();
    await command(page, "mail.reply").click();
    await text.getByText("harbour cafe").waitFor();
    await text.click({position: {x: 20, y: 8}});
    await page.keyboard.type("Yes, gladly");
    await command(page, "compose.more").click();
    await command(page, "compose.plainText").click();
    await command(page, "dialog.confirm").click();
    await command(page, "compose.format.bold").waitFor({state: "detached"});
    await text.getByText(/^> .*harbour cafe/).waitFor();
    await eventually(async () => assert.match(await text.innerText(), /^Yes, gladly/));
    await screenshot("plain-text");
    await command(page, "compose.discard").click();
    if (await command(page, "dialog.confirm").isVisible()) await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
}

// What is around the pages: the quick switches, the keys for everything, the notice of new mail, and how time is written.
async function checkFrame(page, engine, screenshot) {
    await command(page, "view.menu").click();
    await screenshot("view-menu");
    await command(page, "view.pane.bottom").click();
    await page.locator('[data-cl-reading-pane="bottom"]').waitFor();
    await command(page, "view.menu").click();
    await command(page, "view.pane.right").click();
    await page.locator('[data-cl-reading-pane="right"]').waitFor();

    // Once around with F6, and the focus is where it was.
    await row(page, "Lunch on Friday?").click();
    await page.locator(".cl-card iframe").waitFor();
    const region = () => page.evaluate(() => document.activeElement.closest(".cl-topbar, .cl-module-bar, .cl-command-bar, [role=region], .cl-list")?.className.split(" ")[0] ?? "");
    await page.locator(".cl-detail h2").first().focus();
    const visited = [];
    for (let count = 0; count < 6; count++) {
        await page.keyboard.press("F6");
        visited.push(await region());
    }
    assert.deepEqual(visited, ["cl-topbar", "cl-module-bar", "cl-command-bar", "cl-wide", "cl-list", "cl-detail"]);
    await page.keyboard.press("Shift+F6");
    await eventually(async () => assert.equal(await region(), "cl-list"));
    const answer = page.waitForResponse(response => response.url().endsWith("/actions/sync"));
    await page.keyboard.press("F9");
    assert.equal((await answer).status(), 204);

    // Whoever is somewhere else hears of new mail, and can take back what they did with the keys.
    const subject = `Notice ${engine} ${Date.now()}`;
    await command(page, "module.calendar").click();
    await page.locator(".cl-calendar-surface").waitFor();
    await sendToMyself(page, subject, "<p>The first line of it.</p>");
    await page.locator('[data-cl-notice="message"]', {hasText: subject}).waitFor({timeout: 25000});
    await screenshot("notice");
    await command(page, "notice.open").click();
    await page.locator(".cl-detail", {hasText: subject}).waitFor();
    await page.locator(".cl-card iframe").waitFor();
    await row(page, subject).waitFor();
    await page.locator(".cl-detail h2").first().focus();
    await page.keyboard.press("Delete");
    await row(page, subject).waitFor({state: "detached"});
    await command(page, "mail.undo").waitFor();
    await page.keyboard.press("Control+z");
    await row(page, subject).waitFor();
    await page.reload();
    await row(page, subject).waitFor();
    await deleteForGood(page, subject);
    await row(page, subject).waitFor({state: "detached"});

    // Letters are commands until somebody switches that off.
    await openSettings(page, "general", "keyboard");
    await screenshot("keyboard");
    await command(page, "settings.shortcuts").uncheck();
    await page.locator('[data-cl-page="language"]').click();
    await page.selectOption("select[name=dateFormat]", "iso");
    const time = () => row(page, "Lunch on Friday?").locator("time").innerText();
    const before = await time();
    await Promise.all([page.waitForEvent("load"), page.selectOption("select[name=timeZone]", "Asia/Kathmandu")]);
    await row(page, "Lunch on Friday?").waitFor();
    await eventually(async () => assert.notEqual(await time(), before));
    await row(page, "Lunch on Friday?").click();
    await page.locator(".cl-card time", {hasText: /^\d{4}-\d\d-\d\d /}).first().waitFor();
    await page.locator(".cl-detail h2").first().focus();
    await page.keyboard.press("n");
    await page.keyboard.press("?");
    await page.waitForTimeout(400);
    await eventually(async () => assert.equal(await page.locator(".cl-compose, .cl-shortcuts").count(), 0));
}

// The calendar: a click on an empty hour, a drag, keys, the form, a question before it is gone. Then an invitation from the mail.
async function checkCalendar(page, engine, screenshot) {
    const title = `Smoke ${engine} ${Date.now()}`;
    const event = page.locator(".cl-surface .cl-event", {hasText: title});
    const spot = async (day, hour) => {
        const box = await page.locator(`.cl-day[data-cl-day="${day}"]`).boundingBox();
        return [box.x + box.width / 2, box.y + box.height * hour / 24];
    };
    const settled = (day, start) => page.waitForFunction(([title, day, start]) => {
        const card = [...document.querySelectorAll(".cl-surface .cl-event:not(.cl-event-pending)")].find(card => card.innerText.includes(title));
        return card?.closest("[data-cl-day]").dataset.clDay === day && card.dataset.clStart === String(start);
    }, [title, day, start], {timeout: 25000});

    await page.locator('.cl-module-bar a[href="calendar"]').click();
    await page.locator(".cl-calendar-entry").first().waitFor({timeout: 30000});
    await page.goto(`${base}calendar/week/2027-06-14`);
    await page.locator(".cl-day").nth(6).waitFor();
    await page.locator(".cl-calendar-entry").first().waitFor();
    await page.mouse.click(...await spot("2027-06-15", 9.2));
    await page.locator(".cl-quick-title").fill(title);
    await page.keyboard.press("Enter");
    await settled("2027-06-15", 540);

    const box = await event.boundingBox();
    await page.mouse.move(box.x + 30, box.y + 8);
    await page.mouse.down();
    await page.mouse.move(...await spot("2027-06-17", 11.2), {steps: 8});
    await page.mouse.up();
    await settled("2027-06-17", 660);
    await event.focus();
    for (const key of ["m", "ArrowLeft", "ArrowDown", "Enter"]) await page.keyboard.press(key);
    await settled("2027-06-16", 690);
    await screenshot("calendar");

    // Its menu changes one thing without the form, and F2 its title.
    await event.click({button: "right"});
    await command(page, "calendar.event.showAs").click();
    await page.locator('.cl-surface .cl-event[data-cl-show="free"]:not(.cl-event-pending)', {hasText: title}).waitFor();
    await event.click({button: "right"});
    await command(page, "calendar.event.private").click();
    await event.locator('.cl-event-icons svg').first().waitFor();
    await settled("2027-06-16", 690);
    await event.focus();
    await page.keyboard.press("F2");
    await page.locator(".cl-text-dialog input").fill(`${title} renamed`);
    await page.keyboard.press("Enter");
    await page.locator(".cl-surface .cl-event:not(.cl-event-pending)", {hasText: `${title} renamed`}).waitFor();
    await event.focus();
    await page.keyboard.press("F2");
    await page.locator(".cl-text-dialog input").fill(title);
    await page.keyboard.press("Enter");
    await page.waitForFunction(title => document.querySelector(".cl-surface .cl-event:not(.cl-event-pending) strong")?.innerText === title, title);
    await settled("2027-06-16", 690);

    // On paper there is a list of days. The dialog of the browser is kept away.
    await page.evaluate(() => new MutationObserver((changes, observer) => {
        const frame = changes.flatMap(change => [...change.addedNodes]).find(node => node.tagName === "IFRAME");
        if (frame) {
            window.printed = frame.srcdoc;
            frame.remove();
            observer.disconnect();
        }
    }).observe(document.body, {childList: true}));
    await command(page, "calendar.options").click();
    await command(page, "calendar.print").click();
    await page.locator('.cl-print-dialog [data-cl-field="view"]').selectOption("Agenda");
    await page.locator(".cl-print-dialog iframe").waitFor();
    await page.locator('.cl-print-dialog [data-cl-command="dialog.confirm"]:enabled').click();
    await page.waitForFunction(() => window.printed);
    const paper = await page.evaluate(() => new DOMParser().parseFromString(window.printed, "text/html").body.innerText);
    assert.ok(paper.includes("Wednesday, 16 June 2027") && paper.includes("11:30 – 12:00") && paper.includes(title), paper);

    // A filter hides it and says so. It is free, so "Only busy" leaves it out.
    await command(page, "calendar.filter").click();
    await screenshot("calendar-filter");
    await command(page, "calendar.filter.ShowAs.busy").click();
    await event.waitFor({state: "detached"});
    await page.locator('[data-cl-notice="filter"]', {hasText: "hides"}).waitFor();
    await command(page, "calendar.filter.clear").click();
    await settled("2027-06-16", 690);
    await page.locator('[data-cl-notice="filter"]').waitFor({state: "detached"});

    // With the control key it stays and gets a copy, which can be the pattern of another one.
    const stays = await event.boundingBox();
    const copy = page.locator('[data-cl-day="2027-06-18"] .cl-event:not(.cl-event-pending)', {hasText: title});
    await page.mouse.move(stays.x + 30, stays.y + 8);
    await page.mouse.down();
    await page.keyboard.down("Control");
    await page.mouse.move(...await spot("2027-06-18", 11.7), {steps: 8});
    await page.locator(".cl-surface.cl-copying").waitFor();
    await page.mouse.up();
    await page.keyboard.up("Control");
    await copy.waitFor();
    await eventually(async () => assert.equal(await event.count(), 2));
    await copy.click({button: "right"});
    await command(page, "calendar.event.duplicate").click();
    await page.waitForFunction(title => document.querySelector(".cl-event-form input")?.value === title, title);
    await page.keyboard.press("Escape");
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-event-form").waitFor({state: "detached"});
    await copy.focus();
    await page.keyboard.press("Delete");
    await command(page, "dialog.confirm").click();
    await copy.waitFor({state: "detached"});
    await settled("2027-06-16", 690);

    await event.dblclick();
    // A time as somebody types it. The end follows, and Escape takes the list away but not the form.
    const [start, end] = ["startTime", "endTime"].map(field => page.locator(`.cl-event-form [data-cl-field="${field}"]`));
    await start.click();
    await start.fill("1345");
    await page.keyboard.press("Enter");
    await page.waitForFunction(() => document.querySelector('.cl-event-form [data-cl-field="startTime"]').value === "13:45");
    await eventually(async () => assert.equal(await end.inputValue(), "14:15"));
    await end.click();
    await page.keyboard.press("ArrowDown");
    await screenshot("calendar-times");
    await page.keyboard.press("Escape");
    await page.locator(".cl-time-list").waitFor({state: "detached"});
    await eventually(async () => assert.equal(await end.inputValue(), "14:15"));
    await page.locator('.cl-event-form [data-cl-field="repeat"]').selectOption("daily");
    await page.locator('.cl-event-form [data-cl-field="repeatEnd"]').selectOption("count");
    await page.locator('.cl-event-form [data-cl-field="count"]').fill("3");
    await page.keyboard.press("Tab");
    await page.getByText("Every day, 3 times").waitFor();
    await screenshot("calendar-form");
    await command(page, "calendar.event.save").click();
    await page.waitForFunction(title => [...document.querySelectorAll(".cl-surface .cl-event:not(.cl-event-pending)")].filter(card => card.innerText.includes(title)).length === 3, title, {timeout: 25000});

    // Found from anywhere by what somebody remembers. The series is one hit, and Escape leads back to the week.
    await event.first().focus();
    await page.keyboard.press("/");
    await page.waitForFunction(() => document.activeElement.type === "search");
    await page.keyboard.type(title.split(" ").at(-1), {delay: 20});
    const found = page.locator(".cl-event-results .cl-event", {hasText: title});
    await found.waitFor();
    await eventually(async () => assert.equal(await found.count(), 1));
    await found.click();
    await page.locator(".cl-peek", {hasText: title}).waitFor();
    await escapeFrom(page, ".cl-peek");
    await page.locator(".cl-peek").waitFor({state: "detached"});
    await screenshot("calendar-search");
    await page.locator(".cl-search input").press("Escape");
    await page.locator(".cl-event-results").waitFor({state: "detached"});

    await event.first().focus();
    await page.keyboard.press("Delete");
    await page.locator('.cl-choices input[value="all"]').check();
    await screenshot("calendar-question");
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-choices").waitFor({state: "detached"});
    await command(page, "dialog.confirm").click();
    await event.first().waitFor({state: "detached"});

    await page.goto(`${base}mail`);
    await row(page, "Lunch on Friday?").click();

    // Another time is suggested in a message to the organiser, which can be written like any other.
    await command(page, "calendar.invitation.propose").click();
    await page.locator('.cl-change-time [data-cl-field="startTime"]').fill("17:45");
    await page.keyboard.press("Tab");
    await screenshot("invitation-time");
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose .cl-chip", {hasText: "Dana Okafor"}).waitFor();
    await page.frameLocator(".cl-editor-frame").locator("body").getByText(/My suggestion: .*17:45/).waitFor();
    await screenshot("invitation-letter");
    await command(page, "compose.discard").click();
    if (await command(page, "dialog.confirm").isVisible()) await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
    await row(page, "Lunch on Friday?").click();
    await command(page, "calendar.invitation.accepted").click();
    await page.locator('[data-cl-command="calendar.invitation.accepted"][aria-pressed="true"]').waitFor({timeout: 25000});
    await screenshot("invitation");
    await command(page, "calendar.invitation.show").click();
    await page.locator(".cl-peek").getByText("Harbour cafe").waitFor({timeout: 25000});
    await command(page, "calendar.event.delete").click();
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-surface .cl-event", {hasText: "Lunch"}).waitFor({state: "detached", timeout: 25000});
    await page.goto(`${base}mail`);
    await row(page, "Harbour project").waitFor();
}

// Calendars of another server are added, shown beside the own ones, and taken away again.
async function checkQuickSteps(page, screenshot) {
    const subject = `Smoke step ${Date.now()}`;
    await deleteForGood(page, "Smoke step");
    await openSettings(page, "mail", "quickSteps");
    await command(page, "settings.quickStep.new").click();
    await page.locator('[data-cl-field="name"]').fill("Done with it");
    const kinds = page.locator('.cl-step-action [data-cl-field="kind"]');
    await command(page, "settings.quickStep.addAction").click();
    await eventually(async () => assert.equal(await command(page, "settings.quickStep.save").isEnabled(), false));
    await kinds.nth(1).selectOption("archive");
    await command(page, "settings.quickStep.addAction").click();
    await kinds.nth(2).selectOption("flag");
    await screenshot("quick-step");
    await command(page, "settings.quickStep.save").click();

    // What takes the message away has gone to the end.
    await page.locator('[data-cl-step="Done with it"]', {hasText: "Mark as read · Flag · Archive"}).waitFor();
    await screenshot("quick-steps");
    await command(page, "settings.close").click();
    await sendToMyself(page, subject, "<p>Text</p>");
    await row(page, subject).waitFor({timeout: 30000});
    await row(page, subject).click();
    await page.keyboard.press("Control+Shift+Digit1");
    await row(page, subject).waitFor({state: "detached"});
    const folders = (await call(page, "GET", "folders")).items;
    const find = async role => (await call(page, "POST", "messages/query", {scope: {folderIds: [folders.find(folder => folder.role === role).id]}, filter: {subject}})).items[0]?.message;
    const filed = await find("archive");
    assert.deepEqual([filed.isUnread, filed.isFlagged], [false, true]);

    // One "Undo" takes everything back that the step has changed.
    await command(page, "mail.undo").click();
    await row(page, subject).waitFor();
    await eventually(async () => assert.equal((await find("inbox")).isFlagged, false));
    await row(page, subject).click({button: "right"});
    await page.locator('.cl-context-menu [data-cl-command="mail.quickStep"]').click();
    await page.locator('.cl-context-menu [data-cl-command="mail.quickStep.run"]', {hasText: "Done with it"}).click();
    await row(page, subject).waitFor({state: "detached"});
    const {id, folderId} = await find("archive");
    await call(page, "POST", "messages/batch", {target: {messageIds: [id], sourceFolderId: folderId}, action: {type: "delete", isPermanent: true}});
    await deleteForGood(page, "Smoke step");
}

async function checkHighlights(page, screenshot) {
    const add = async (fields, colour) => {
        await command(page, "settings.highlight.new").click();
        for (const [field, value] of Object.entries(fields)) await page.locator(`.cl-step-form [data-cl-field="${field}"]`).fill(value);
        await page.locator(`.cl-highlight-colours input[value="${colour}"]`).check();
        await command(page, "settings.highlight.save").click();
        await page.locator(`[data-cl-highlight="${colour}"]`).waitFor();
    };
    await openSettings(page, "mail", "highlights");
    await add({from: "Studio"}, "purple");
    await add({subject: "harbour"}, "green");
    await screenshot("highlights");
    await command(page, "settings.close").click();
    await page.locator('.cl-row[data-cl-swatch="purple"]', {hasText: "Studio team"}).waitFor();
    await page.locator('.cl-row[data-cl-swatch="green"]', {hasText: "Harbour project"}).waitFor();
    await eventually(async () => assert.equal(await row(page, "Lunch on Friday").getAttribute("data-cl-swatch"), null));

    // Every picture is checked for its contrast, so the colours have to be readable in both themes.
    await screenshot("highlighted");
    await call(page, "PATCH", "settings", {appearance: {theme: "dark"}});
    await page.reload();
    await page.locator('.cl-row[data-cl-swatch="green"]', {hasText: "Harbour project"}).waitFor();
    await screenshot("highlighted-dark");
}

// Hours of their own for each work day, the clock of another place beside the hours, and finer lines.
async function checkCalendarHours(page, screenshot) {
    await page.goto(`${base}calendar/week/2027-06-14`);
    await page.locator(".cl-day .cl-work").nth(4).waitFor();
    const works = () => page.locator(".cl-day .cl-work").evaluateAll(all => all.map(work => Math.round(work.getBoundingClientRect().height / work.closest(".cl-day").getBoundingClientRect().height * 24 * 10) / 10));
    await eventually(async () => assert.deepEqual(await works(), [9, 9, 9, 9, 9]));
    await openSettings(page, "calendar", "calendar");
    await page.locator('[data-cl-setting="hoursByDay"]').check();
    await page.locator('[data-cl-day-end="friday"]').fill("13:00");
    await page.locator('[data-cl-day-end="friday"]').blur();
    await page.locator('[data-cl-setting="secondTimeZone"]').selectOption("America/New_York");
    await page.locator('[data-cl-setting="timeScale"]').selectOption("10");
    await screenshot("calendar-hours-settings");
    await command(page, "settings.close").click();
    await page.locator(".cl-two-zones .cl-other-hour").nth(22).waitFor();
    await eventually(async () => assert.deepEqual(await works(), [9, 9, 9, 9, 5]));
    await eventually(async () => assert.equal(await page.locator(".cl-day").first().evaluate(day => Math.round(day.getBoundingClientRect().height)), 24 * 168));
    await page.waitForFunction(() => Math.abs(document.querySelector("[data-cl-scroller]").scrollTop - 7 * 168) < 3);
    await eventually(async () => assert.match(await page.locator("[data-cl-zones]").innerText(), /New York/));
    const [own, other] = [await page.locator(".cl-hours span:not(.cl-other-hour)").nth(11).innerText(), await page.locator(".cl-other-hour").nth(11).innerText()];
    assert.notEqual(own, other);
    await screenshot("calendar-hours");
    await call(page, "PATCH", "settings", {calendar: null});
    await page.reload();
    await page.locator(".cl-day").nth(6).waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-two-zones").count(), 0));
    await command(page, "module.mail").click();
    await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
}

// The guide opens where somebody is, finds words, speaks both languages and leads to the settings it names.
async function checkHelp(page, screenshot) {
    const guide = page.locator(".cl-help"), title = guide.locator(".cl-help-text h1");
    await command(page, "guide.open").click();
    await guide.locator('[data-cl-field="helpSearch"]:focus').waitFor();
    await eventually(async () => assert.deepEqual(await title.allInnerTexts(), ["Mail"]));
    await screenshot("help");
    await eventually(async () => assert.match(await guide.locator("[data-cl-version]").innerText(), /^cowlook \d+\.\d+/));
    await guide.locator('[data-cl-field="helpSearch"]').fill("holiday state");
    await title.getByText("Calendar and to-do", {exact: true}).waitFor();
    await eventually(async () => assert.equal(await guide.locator(".cl-help-text li").count(), 1));
    await guide.locator('[data-cl-field="helpSearch"]').fill("zebra");
    await guide.locator(".cl-help-text [role=status]").waitFor();
    await guide.locator('[data-cl-chapter="calendar"]').click();
    await title.getByText("Calendar and to-do", {exact: true}).waitFor();
    await eventually(async () => assert.equal(await guide.locator('[data-cl-field="helpSearch"]').inputValue(), ""));
    await guide.locator('[data-cl-settings-page="calendar"]').first().click();
    await guide.waitFor({state: "detached"});
    await page.locator('.cl-settings-screen [data-cl-setting="workingHoursStart"], .cl-settings-screen [data-cl-setting="timeScale"]').first().waitFor();
    await command(page, "settings.close").click();

    await call(page, "PATCH", "settings", {general: {language: "de"}});
    await page.reload();
    await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
    await command(page, "module.people").click();
    await command(page, "people.new").waitFor();
    await command(page, "guide.open").click();
    await title.getByText("Personen", {exact: true}).waitFor();
    await guide.locator('[data-cl-chapter="settings"]').click();
    await guide.locator('[data-cl-settings-page="notifications"]').waitFor();
    await screenshot("help-german");
    await page.keyboard.press("Escape");
    await guide.waitFor({state: "detached"});
    await page.locator('[data-cl-command="guide.open"]:focus').waitFor();

    await page.setViewportSize({width: 390, height: 844});
    await command(page, "profile.open").click();
    await command(page, "profile.help").click();
    await guide.locator('[data-cl-chapter="trouble"]').click();
    await title.getByText("Etwas stimmt nicht", {exact: true}).waitFor();
    await screenshot("help-phone");
    await command(page, "guide.keys").click();
    await page.locator(".cl-shortcuts").waitFor();
    await command(page, "help.close").click();
    await page.locator('.cl-module-bar a[href="mail"]').click();
    await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
}

// A message is found by the name of its file, which stands in the list then, and always if there is room.
async function checkFileNames(page, screenshot) {
    const field = page.locator('[data-cl-search] input[type="search"], [data-cl-search] input').first(), quay = row(page, "Harbour project"), chip = quay.locator(".cl-file-chip", {hasText: "quay.png"});
    await quay.waitFor();
    await eventually(async () => assert.equal(await chip.count(), 0));
    await eventually(async () => assert.match(await quay.locator(".cl-files-mark").getAttribute("title"), /quay\.png/));
    await field.fill("file:quay.png");
    await page.keyboard.press("Enter");
    await page.waitForFunction(() => document.querySelectorAll(".cl-row:not(.cl-placeholder)").length === 1);
    await field.fill("quay.png");
    await page.keyboard.press("Enter");
    await chip.waitFor();
    await screenshot("file-names");
    await page.keyboard.press("Escape");
    await call(page, "PATCH", "settings", {mail: {list: {density: "roomy"}}});
    await page.reload();
    await chip.waitFor();
    await screenshot("file-names-roomy");
}

// The keys of Gmail: down and up the list, a star, a new message, and back to those of Outlook.
async function checkGmailKeys(page, screenshot) {
    await openSettings(page, "general", "keyboard");
    await page.locator('input[name="keyScheme"][value="gmail"]').check();
    await page.locator(".cl-settings-content dt", {hasText: "#"}).waitFor();
    await screenshot("gmail-keys");
    await command(page, "settings.close").click();
    const subject = () => page.locator("h2[tabindex=\"-1\"]").first().innerText();
    await page.locator(".cl-row:not(.cl-placeholder)").first().click();
    await page.locator('[data-cl-command="mail.reply"]').first().waitFor();
    const first = await subject();
    await page.keyboard.press("j");
    await page.waitForFunction(before => { const title = document.querySelector("h2[tabindex=\"-1\"]"); return title && title.innerText !== before; }, first);
    await page.keyboard.press("k");
    await page.waitForFunction(before => { const title = document.querySelector("h2[tabindex=\"-1\"]"); return title && title.innerText === before; }, first);
    await page.keyboard.press("n");
    await page.waitForTimeout(300);
    await eventually(async () => assert.equal(await page.locator(".cl-compose").count(), 0));
    await page.keyboard.press("c");
    await command(page, "compose.discard").click();
}

// Which answer is the usual one, what opens first, and a message that is read aloud. The browsers here have no voices, so one is lent to them.
async function checkUsualWays(page, screenshot) {
    await openSettings(page, "mail", "compose");
    await page.locator('input[name="defaultReply"][value="replyAll"]').check();
    await page.locator('[data-cl-category="general"]').click();
    await page.locator('[data-cl-page="appearance"]').click();
    await page.locator('[data-cl-setting="startPage"]').selectOption("calendar");
    await page.locator('[data-cl-category="calendar"]').click();
    await page.locator('[data-cl-setting="deletesInvitations"]').check();
    await command(page, "settings.close").click();
    const isStored = async () => { const {values} = await call(page, "GET", "settings"); return values.calendar.deletesInvitations && values.general.startPage === "calendar" && values.mail.compose.defaultReply === "replyAll"; };
    for (let tries = 0; !await isStored(); tries++) { assert.ok(tries < 20, "the settings were not stored"); await page.waitForTimeout(200); }

    await row(page, "Harbour project").click();
    const card = page.locator(".cl-message-card, article").filter({has: page.locator('[data-cl-command="mail.reply"]')}).last();
    await eventually(async () => assert.deepEqual(await card.locator(".cl-message-actions > button").evaluateAll(all => all.slice(0, 3).map(button => button.dataset.clCommand)), ["mail.replyAll", "mail.reply", "mail.forward"]));

    await page.evaluate(() => {
        window.said = [];
        const voices = [{localService: false, lang: "en-US", name: "Of a server"}, {localService: true, lang: "en-GB", name: "Of the device"}, {localService: true, lang: "de-DE", name: "Vom Gerät"}];
        const lent = {getVoices: () => voices, cancel() {}, pause: () => window.said.push("pause"), resume: () => window.said.push("resume"), addEventListener() {},
            speak: part => { window.said.push(`${part.voice.name}: ${part.text}`); part.dispatchEvent && window.said.length < 3 && setTimeout(() => part.dispatchEvent(new Event("end")), 50); }};
        Object.defineProperty(window, "speechSynthesis", {value: lent, configurable: true});
        window.SpeechSynthesisUtterance = class extends EventTarget { constructor(text) { super(); this.text = text; } };
    });
    await card.locator('[data-cl-command="mail.message.more"]').click();
    await command(page, "mail.message.aloud").click();
    await page.locator('[data-cl-aloud="reading"]').waitFor();
    await screenshot("read-aloud");
    await command(page, "mail.aloud.pause").click();
    await page.locator('[data-cl-aloud="paused"]').waitFor();
    await command(page, "mail.aloud.stop").click();
    await page.locator("[data-cl-aloud]").waitFor({state: "detached"});
    const said = await page.evaluate(() => window.said);
    assert.ok(said.length >= 3 && said.filter(part => part !== "pause").every(part => /^(Of the device|Vom Gerät): ./.test(part)), JSON.stringify(said));
    assert.ok(said.includes("pause"));

    await page.goto(base);
    await page.waitForURL("**/calendar");
    await page.locator(".cl-day").nth(4).waitFor();
    await page.goto(`${base}mail`);
    await row(page, "Harbour project").waitFor();
}

// How long a new event is, the break after it, the events of one category, and an automatic reply that also takes its time in the calendar.
async function checkCalendarHabits(page, screenshot) {
    const range = {start: "2027-08-09T00:00:00Z", end: "2027-08-21T00:00:00Z", zone: "UTC"}, day = "2027-08-10", mine = /^(Smoke |Out of office$)/;
    const events = async () => (await call(page, "POST", "events/query", range)).items.filter(item => mine.test(item.title));
    const removeAll = async () => { for (const {eventId} of await events()) await call(page, "DELETE", `events/${eventId}`); };
    await removeAll();
    const own = (await call(page, "GET", "calendars")).items.find(calendar => calendar.isDefault);
    for (const [hour, title, categories] of [["09", "Smoke red", ["Smoke habit"]], ["11", "Smoke plain", []]]) {
        const id = await page.evaluate(() => crypto.randomUUID().replace(/^(.{14})./, "$17"));
        await call(page, "POST", "events", {id, calendarId: own.id, zone: "UTC", event: {title, categories, start: {kind: "zoned", local: `${day}T${hour}:00:00`, zone: "UTC"}, end: {kind: "zoned", local: `${day}T${hour}:30:00`, zone: "UTC"}}});
    }

    await page.goto(`${base}calendar/week/2027-08-09`);
    const red = page.locator(".cl-event", {hasText: "Smoke red"}), plain = page.locator(".cl-event", {hasText: "Smoke plain"});
    await red.first().waitFor();
    await plain.first().waitFor();
    await openSettings(page, "calendar", "calendar");
    await page.locator('[data-cl-setting="defaultDuration"]').selectOption("60");
    await page.locator('[data-cl-setting="shorten"]').selectOption("endEarly");
    await page.locator('[data-cl-setting="shortenLong"]').selectOption("20");
    await screenshot("calendar-habits-settings");
    await command(page, "settings.close").click();

    const box = await page.locator('.cl-day[data-cl-day="2027-08-12"]').boundingBox(), scroller = await page.locator("[data-cl-scroller]").boundingBox();
    await page.mouse.click(box.x + box.width / 2, scroller.y + scroller.height / 2);
    const form = page.locator(".cl-popover");
    await form.locator(".cl-length").waitFor();
    await screenshot("calendar-habits-new");
    await eventually(async () => assert.match(await form.locator(".cl-length").innerText(), /^40 min/));
    const [slot, first] = [await page.locator("[data-cl-selection]").first().boundingBox(), await red.first().boundingBox()];
    assert.ok(Math.abs(slot.height / first.height - 40 / 30) < 0.1, `${slot.height} is not 40 minutes beside ${first.height}`);
    await page.keyboard.press("Escape");
    await form.waitFor({state: "detached"});

    await command(page, "calendar.filter").click();
    await page.locator('[data-cl-command="calendar.filter.Category.Smoke habit"]').click();
    await plain.first().waitFor({state: "detached"});
    await red.first().waitFor();
    await screenshot("calendar-habits-filter");
    await command(page, "calendar.filter").click();
    await page.locator('[data-cl-command="calendar.filter.Category.all"]').click();
    await plain.first().waitFor();

    await openSettings(page, "account", "replies");
    await page.locator('[data-cl-command="replies.on"]').check();
    await page.locator('[data-cl-command="replies.period"]').check();
    await page.locator('[data-cl-field="start"]').fill("2027-08-16T08:00");
    await page.locator('[data-cl-field="end"]').fill("2027-08-20T17:00");
    await page.locator('[data-cl-command="replies.block"]').check();
    await screenshot("calendar-habits-reply");
    await command(page, "replies.save").click();
    await page.locator('[data-cl-note="blocked"].cl-hint').waitFor();
    const [away] = (await events()).filter(item => item.title === "Out of office");
    assert.deepEqual([away.showAs, away.displayStart.slice(0, 10), away.displayEnd.slice(0, 10)], ["outOfOffice", "2027-08-16", "2027-08-20"]);
    await page.locator('[data-cl-command="replies.on"]').uncheck();
    await command(page, "replies.save").click();
    await page.locator('[data-cl-status="off"]').waitFor();

    await command(page, "settings.close").click();
    await removeAll();
    await call(page, "PATCH", "settings", {calendar: null});
    await page.reload();
    await page.locator(".cl-day").nth(6).waitFor();
    await command(page, "module.mail").click();
    await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
}

async function checkSplitView(page, screenshot) {
    const name = `Beside ${Date.now()}`, title = `Smoke ${name}`, day = "2027-06-15";
    const isMine = calendar => calendar.name.startsWith("Beside ");
    const removeAll = async () => {
        for (const {id} of (await call(page, "GET", "calendars")).items.filter(isMine)) await call(page, "DELETE", `calendars/${id}`);
        const {items} = await call(page, "POST", "events/query", {start: "2027-06-14T00:00:00Z", end: "2027-06-20T00:00:00Z", zone: "UTC"});
        for (const {eventId} of items.filter(item => item.title.startsWith("Smoke "))) await call(page, "DELETE", `events/${eventId}`);
    };
    const newId = () => page.evaluate(() => crypto.randomUUID().replace(/^(.{14})./, "$17"));
    const read = async () => (await call(page, "POST", "events/query", {start: "2027-06-14T00:00:00Z", end: "2027-06-20T00:00:00Z", zone: "UTC"})).items.filter(item => item.title === title);
    await removeAll();
    const own = (await call(page, "GET", "calendars")).items.find(calendar => calendar.isDefault), second = await newId();
    await call(page, "POST", "calendars", {id: second, accountId: own.accountId, name, color: "#107c10"});

    // With more than two the calendars are wider than the screen, and nobody can drag from one to the other.
    const others = (await call(page, "GET", "calendars")).items.filter(calendar => calendar.isVisible && ![own.id, second].includes(calendar.id));
    const showOthers = async isVisible => { for (const {id} of others) await call(page, "PATCH", `calendars/${id}`, {isVisible}); };
    await showOthers(false);
    await call(page, "POST", "events", {id: await newId(), calendarId: own.id, zone: "UTC", event: {title, start: {kind: "zoned", local: `${day}T09:00:00`, zone: "UTC"}, end: {kind: "zoned", local: `${day}T10:00:00`, zone: "UTC"}}});
    await page.goto(`${base}calendar/week/2027-06-14`);
    const side = id => page.locator(`.cl-side-by-side > .cl-grid[data-cl-hours-of="${id}"]`);
    const spot = async (id, hour) => {
        const box = await side(id).locator(`.cl-day[data-cl-day="${day}"]`).boundingBox();
        return [box.x + box.width / 2, box.y + box.height * hour / 24];
    };
    await page.locator(".cl-surface .cl-event", {hasText: title}).waitFor();
    await command(page, "calendar.view.split").click();
    await side(own.id).locator(".cl-event", {hasText: title}).waitFor();
    await eventually(async () => assert.equal(await side(second).locator(".cl-event").count(), 0));

    // The hours of both begin at the same height, also if only one of them has whole days.
    const tops = await page.locator(".cl-side-by-side .cl-grid-body").evaluateAll(all => all.map(body => Math.round(body.getBoundingClientRect().top)));
    assert.equal(new Set(tops).size, 1);
    await page.waitForFunction(() => document.querySelector(".cl-side-by-side").scrollTop > 0);
    await screenshot("calendar-split");

    // Dropped into the other calendar an event belongs there, at the time it was dropped at.
    await side(second).locator(`.cl-day[data-cl-day="${day}"]`).scrollIntoViewIfNeeded();
    const from = await side(own.id).locator(".cl-event", {hasText: title}).boundingBox();
    await page.mouse.move(from.x + 20, from.y + 8);
    await page.mouse.down();
    await page.mouse.move(...await spot(second, 11.2), {steps: 8});
    await page.mouse.up();
    let moved = [];
    for (let attempt = 0; attempt < 80 && moved[0]?.calendarId !== second; attempt++) {
        moved = await read();
        await page.waitForTimeout(100);
    }
    assert.deepEqual(moved.map(item => [item.calendarId, item.displayStart]), [[second, `${day}T11:00:00`]]);
    await side(second).locator(".cl-event:not(.cl-event-pending)", {hasText: title}).waitFor();

    // A new event goes into the calendar somebody has clicked into.
    await page.mouse.click(...await spot(second, 14.2));
    await eventually(async () => assert.equal(await page.locator('.cl-popover [data-cl-field="calendar"]').first().evaluate(select => select.selectedOptions[0].text.trim()), name));
    await side(second).locator(".cl-selection").waitFor();
    await page.keyboard.press("Escape");
    await page.reload();
    await side(second).locator(".cl-event", {hasText: title}).waitFor();
    await command(page, "calendar.view.split").click();
    await page.locator(".cl-side-by-side").waitFor({state: "detached"});
    await showOthers(true);
    await removeAll();
    await command(page, "module.mail").click();
}

// Somebody named with an @ gets the message. The letters are the chosen ones, a card is looked at before it is added, and conversations can begin with the oldest message.
async function checkComforts(page, engine, screenshot) {
    const stamp = `${engine} ${Date.now()}`, address = `mention-${Date.now()}@example.org`;
    const folders = (await call(page, "GET", "folders")).items, account = folders.find(folder => folder.role === "inbox").accountId;
    for (const left of folders.filter(folder => /^Cards (chromium|firefox|webkit) \d{13}$/.test(folder.name))) await call(page, "DELETE", `folders/${left.id}?permanent=true`);
    for (const contact of (await call(page, "POST", "contacts/query", {text: "Mentioned"})).items.filter(contact => /^Mentioned (chromium|firefox|webkit) \d{13}$/.test(contact.displayName))) await call(page, "DELETE", `contacts/${contact.contactId}`);
    await call(page, "POST", "contacts", {id: await page.evaluate(() => { const hex = Date.now().toString(16).padStart(12, "0"); return `${hex.slice(0, 8)}-${hex.slice(8)}-7000-8000-${crypto.randomUUID().slice(-12)}`; }),
        contact: {name: {given: "Mentioned", family: stamp}, emails: [{address}]}});
    await openSettings(page, "mail", "compose");
    await page.locator('[data-cl-field="font"]').selectOption("serif");
    await page.locator('[data-cl-field="fontSize"]').selectOption("14");
    await screenshot("compose-font");
    await command(page, "settings.close").click();

    await command(page, "mail.new").click();
    const editor = page.frameLocator(".cl-editor-frame").locator("body");
    await editor.click();
    await page.keyboard.type(`Ask @Mentioned ${engine}`);
    await page.locator(".cl-mention .cl-suggestion", {hasText: address}).waitFor();
    await screenshot("mention");
    await page.keyboard.press("Enter");
    await page.locator(".cl-people:has(#cl-to) .cl-chip", {hasText: `Mentioned ${stamp}`}).waitFor();
    await eventually(async () => assert.equal(await editor.locator(`a[href="mailto:${address}"]`).innerText(), `@Mentioned ${stamp}`));
    await page.keyboard.type("about it, not me@home.");
    await eventually(async () => assert.match(await editor.innerText(), /Ask\s@Mentioned .*\sabout it, not me@home\./));
    await eventually(async () => assert.equal(await page.locator(".cl-mention").count(), 0));
    await eventually(async () => assert.match(await editor.locator("div").first().evaluate(line => getComputedStyle(line).fontFamily + getComputedStyle(line).fontSize), /^Georgia.*18\.6/));
    await command(page, "compose.discard").click();
    if (await page.locator('[data-cl-command="dialog.confirm"]').isVisible()) await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});

    const cards = await call(page, "POST", "folders", {accountId: account, parentId: null, name: `Cards ${stamp}`});
    const letter = (number, more, body) => [`From: Ina Kai <ina@coast.example>`, "To: alice@example.test", `Subject: Card ${stamp}`, `Date: Mon, 0${number} Dec 2025 08:00:00 +0000`, `Message-ID: <${number}.${address}>`, "MIME-Version: 1.0", ...more, "", ...body, ""].join("\r\n");
    await bringLetter(page, cards.id, letter(1, ["Content-Type: text/plain"], ["The first letter."]));
    await bringLetter(page, cards.id, letter(2, [`In-Reply-To: <1.${address}>`, `References: <1.${address}>`, 'Content-Type: multipart/mixed; boundary="cut"'], ["--cut", "Content-Type: text/plain", "", "The second letter.",
        "--cut", 'Content-Type: text/vcard; name="ina.vcf"', 'Content-Disposition: attachment; filename="ina.vcf"', "", "BEGIN:VCARD", "VERSION:3.0", "UID:ina", "FN:Ina Kai", "N:Kai;Ina;;;", "ORG:Harbour Ltd", "TEL:+49 40 1", "END:VCARD", "--cut--"]));
    await page.reload();
    await page.locator(".cl-folder", {hasText: `Cards ${stamp}`}).locator(".cl-folder-open").click();
    await row(page, `Card ${stamp}`).click();
    await page.locator(".cl-attachments [data-cl-command='mail.attachment.view']", {hasText: "ina.vcf"}).click();
    await page.locator("[data-cl-viewed-contact]", {hasText: "Harbour Ltd"}).waitFor();
    await screenshot("contact-viewer");
    await command(page, "viewer.close").click();
    const dates = () => page.locator(".cl-detail .cl-card").evaluateAll(all => all.map(card => /0[12]\/12\/2025/.exec(card.innerText)?.[0]));
    await eventually(async () => assert.deepEqual(await dates(), ["02/12/2025", "01/12/2025"]));
    await call(page, "PATCH", "settings", {mail: {reading: {order: "oldestFirst"}}});
    await page.waitForFunction(() => /01\/12\/2025/.test(document.querySelector(".cl-detail .cl-card")?.innerText));
    await eventually(async () => assert.deepEqual(await dates(), ["01/12/2025", "02/12/2025"]));
    await call(page, "PATCH", "settings", {mail: null});
    await page.locator(".cl-folder", {hasText: "Inbox"}).first().locator(".cl-folder-open").click();
    await row(page, "Lunch on Friday?").waitFor();
    await call(page, "DELETE", `folders/${cards.id}?permanent=true`);
    for (const contact of (await call(page, "POST", "contacts/query", {text: `Mentioned ${stamp}`})).items) await call(page, "DELETE", `contacts/${contact.contactId}`);
}

// Newsletters of a folder of its own: the server keeps only the newest one from now on, and the page of the subscriptions knows the way out.
// Reports about a domain nobody else uses, from a folder of their own. The numbers begin at nothing, so they can be counted.
async function checkDmarc(page, engine, screenshot) {
    const stamp = Date.now(), domain = `d${stamp}.example`, wanted = `dmarc@${domain}`;
    const folders = (await call(page, "GET", "folders")).items, account = folders.find(folder => folder.role === "inbox").accountId;
    for (const left of folders.filter(folder => /^Reports (chromium|firefox|webkit) \d{13}$/.test(folder.name))) await call(page, "DELETE", `folders/${left.id}?permanent=true`);
    await call(page, "DELETE", `accounts/${account}/dmarc`);
    const box = await call(page, "POST", "folders", {accountId: account, parentId: null, name: `Reports ${engine} ${stamp}`});
    const record = (ip, count, result, other) => `<record><row><source_ip>${ip}</source_ip><count>${count}</count><policy_evaluated><disposition>none</disposition><dkim>${result}</dkim><spf>${result}</spf></policy_evaluated></row>
        <identifiers><header_from>${domain}</header_from></identifiers><auth_results><dkim><domain>${other}</domain><result>pass</result></dkim><spf><domain>${other}</domain><result>pass</result></spf></auth_results></record>`;
    for (const days of [1, 2]) {
        const begin = Math.floor(stamp / 86_400_000 - days) * 86_400;
        const report = `<feedback><report_metadata><org_name>receiver.example</org_name><report_id>${days}</report_id><date_range><begin>${begin}</begin><end>${begin + 86_399}</end></date_range></report_metadata>
            <policy_published><domain>${domain}</domain><p>none</p></policy_published>${record("192.0.2.10", 20, "pass", domain)}${record("198.51.100.20", 5, "fail", "news.example")}</feedback>`;
        await bringLetter(page, box.id, ["From: noreply@receiver.example", `To: ${wanted}`, `Subject: Report Domain: ${domain}`, `Date: ${new Date().toUTCString()}`, `Message-ID: <${days}.${domain}>`, "MIME-Version: 1.0", "Content-Type: text/xml",
            "Content-Disposition: attachment; filename=report.xml", "", report, ""].join("\r\n"));
    }

    await openSettings(page, "account", "dmarc");
    await page.locator('[data-cl-dmarc] [data-cl-field="address"]').fill(wanted);
    await screenshot("dmarc-new");
    await command(page, "settings.dmarc.save").click();
    const tile = name => page.locator(`[data-cl-tile="${name}"] dd`);
    await tile("messages").waitFor({timeout: 60_000});
    assert.deepEqual([await tile("messages").textContent(), await tile("passed").textContent(), await tile("failed").textContent()], ["50", "80%", "10"]);
    assert.equal(await page.locator('[data-cl-sender="198.51.100.20"]').getAttribute("data-cl-kind"), "unaligned");
    await page.locator('[data-cl-warning="unaligned"]', {hasText: "news.example"}).waitFor();

    // The bars say what they stand for to those who use the keys as well.
    await page.locator("[data-cl-chart]").focus();
    for (const key of ["ArrowLeft", "ArrowLeft"]) await page.keyboard.press(key);
    await page.locator(".cl-chart [role=status]", {hasText: "20 Passed, 5 Failed"}).waitFor({state: "attached"});
    await page.locator(".cl-tooltip", {hasText: "20 Passed"}).waitFor();
    await screenshot("dmarc");
    await page.locator('[data-cl-field="days"]').selectOption("365");
    await page.locator(".cl-chart figcaption", {hasText: "per week"}).waitFor();
    await command(page, "settings.dmarc.end").click();
    await command(page, "dialog.confirm").click();
    await page.locator('[data-cl-dmarc] [data-cl-field="address"]').waitFor();
    await page.keyboard.press("Escape");
    await page.locator(".cl-settings-screen").waitFor({state: "detached"});
    await call(page, "DELETE", `folders/${box.id}?permanent=true`);
}

async function checkCleanUp(page, engine, screenshot) {
    const stamp = `${engine} ${Date.now()}`, sender = `news-${Date.now()}@coast.example`;
    const folders = (await call(page, "GET", "folders")).items, account = folders.find(folder => folder.role === "inbox").accountId;
    for (const left of folders.filter(folder => /^News (chromium|firefox|webkit) \d{13}$/.test(folder.name))) await call(page, "DELETE", `folders/${left.id}?permanent=true`);
    const news = await call(page, "POST", "folders", {accountId: account, parentId: null, name: `News ${stamp}`});
    for (const number of [1, 2, 3]) {
        const letter = [`From: Coast News <${sender}>`, "To: alice@example.test", `Subject: Tides ${number}`, `Date: Mon, 0${number} Dec 2025 08:00:00 +0000`, `Message-ID: <${number}.${sender}>`,
            "List-Unsubscribe: <mailto:leave@coast.example?subject=leave%20me>", "MIME-Version: 1.0", "Content-Type: text/plain", "", "High water at noon.", ""].join("\r\n");
        await bringLetter(page, news.id, letter);
    }
    await page.reload();
    await page.locator(".cl-folder", {hasText: `News ${stamp}`}).locator(".cl-folder-open").click();
    await row(page, "Tides 3").click();
    await page.locator(".cl-card iframe").waitFor();
    await command(page, "mail.sweep").click();
    await command(page, "mail.sweep.alwaysLatest").waitFor();
    const menu = await page.locator(".cl-menu-list:popover-open").boundingBox();
    assert.ok(menu.x + menu.width <= page.viewportSize().width, "the menu stays inside the window");
    await screenshot("sweep-menu");
    await command(page, "mail.sweep.alwaysLatest").click();
    await screenshot("sweep-daily");
    await command(page, "dialog.confirm").click();
    for (const number of [1, 2]) await row(page, `Tides ${number}`).waitFor({state: "detached", timeout: 30_000});
    await row(page, "Tides 3").waitFor();

    await openSettings(page, "mail", "cleanUps");
    const rule = page.locator("[data-cl-clean-up]", {hasText: sender});
    await rule.locator("em", {hasText: "2 messages so far"}).waitFor();
    await page.locator('[data-cl-field="folder"]').selectOption({label: "Trash"});
    await page.locator('[data-cl-field="days"]').selectOption("730");
    await page.locator(".cl-settings-note", {hasText: "for good"}).waitFor();
    await screenshot("clean-ups");
    await command(page, "settings.cleanUps.add").click();
    await command(page, "dialog.confirm").click();
    const trash = page.locator("[data-cl-clean-up]", {hasText: "730 days"});
    await trash.waitFor();
    for (const entry of [trash, rule]) {
        await entry.locator('[data-cl-command="settings.cleanUps.delete"]').click();
        await entry.waitFor({state: "detached"});
    }

    await page.locator('[data-cl-page="newsletters"]').click();
    const entry = page.locator(`[data-cl-newsletter="${sender}"]`);
    await entry.locator("em", {hasText: "One message"}).waitFor();
    await entry.locator('[data-cl-command="settings.newsletters.leave"]').click();
    const way = entry.locator('[data-cl-command="settings.newsletters.write"]');
    await way.waitFor();
    await eventually(async () => assert.match(decodeURIComponent(await way.getAttribute("href")), /mailto:leave@coast\.example\?subject=leave/));
    await screenshot("newsletters");
    await entry.locator('[data-cl-command="settings.newsletters.delete"]').click();
    await command(page, "dialog.confirm").click();
    await entry.waitFor({state: "detached"});
    await command(page, "settings.close").click();
    await page.locator(".cl-folder", {hasText: "Inbox"}).first().locator(".cl-folder-open").click();
    await row(page, "Lunch on Friday?").waitFor();
    await call(page, "DELETE", `folders/${news.id}?permanent=true`);
    const bin = folders.find(folder => folder.role === "trash" && folder.accountId === account).id;
    const {items} = await call(page, "POST", "messages/query", {scope: {folderIds: [bin]}, filter: {from: sender}, limit: 50});
    if (items.length > 0) await call(page, "POST", "messages/batch", {target: {messageIds: items.map(item => item.message.id), sourceFolderId: bin}, action: {type: "delete", isPermanent: true}});
    await page.reload();
    await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
}

// How a folder looks, in which order it stands, how large messages are, and what stands between a message and a link that pretends.
async function checkFolderLook(page, engine, screenshot) {
    const archive = page.locator(".cl-folder", {has: page.locator('[data-cl-role="archive"]')}).first();
    await archive.hover();
    await archive.locator('[data-cl-command="folder.menu"]').click();
    await command(page, "folder.colour").click();
    await page.locator('.cl-folder-colours label[data-cl-swatch="purple"]').click();
    await archive.locator('.cl-folder-icon[data-cl-swatch="purple"]').waitFor();

    await command(page, "mail.sort").click();
    await command(page, "mail.sort.from").click();
    await page.locator(".cl-date-group").first().getByText("Ben Carter").waitFor();
    await screenshot("groups-by-sender");
    await page.locator('[data-cl-role="archive"]').first().click();
    await row(page, "Minutes of the December meeting").waitFor();
    await page.reload();
    await page.locator(".cl-date-group").first().getByText("Ben Carter").waitFor();
    await command(page, "mail.sort").click();
    await command(page, "mail.sort.receivedAt").click();

    await row(page, "Your account needs attention").click();
    const frame = page.locator('.cl-card:not(.cl-collapsed) iframe[style*="block-size"]').last();
    await frame.waitFor();
    const read = () => frame.evaluate(frame => [frame.contentDocument.querySelector("a").href, frame.contentDocument.querySelector("a").title, frame.contentDocument.documentElement.style.zoom]);
    const [address, title] = await read();
    assert.equal(title, "https://login.evil.example/confirm");
    await call(page, "PATCH", "settings", {appearance: {messageZoom: 130}});
    for (let attempt = 0; attempt < 50 && (await read())[2] === ""; attempt++) await page.waitForTimeout(100);
    await eventually(async () => assert.match((await read())[2], /^1(30%|\.3)$/));
    await screenshot("message-zoom");
    const [leaving] = await Promise.all([page.waitForEvent("popup"), page.evaluate(address => { window.open(address); }, address)]);
    await leaving.getByText("login.evil.example", {exact: true}).waitFor();
    await eventually(async () => assert.equal(await leaving.getByRole("link", {name: "Open the link anyway"}).getAttribute("href"), "https://login.evil.example/confirm"));
    await leaving.screenshot({path: `out/${engine}-leave.png`});
    await checkAccessibility(leaving, "leave");
    await leaving.close();
    await call(page, "PATCH", "settings", {appearance: null, mail: {folders: {colours: null}}, viewState: null});
    await page.reload();
    await row(page, "Harbour project").waitFor();
}

// People out of the address books, messages as files, and another address for the answers.
async function checkComposing(page, engine, screenshot) {
    const name = `Pick ${engine} ${Date.now()}`;
    const contact = await call(page, "POST", "contacts", {id: await page.evaluate(() => { const hex = Date.now().toString(16).padStart(12, "0"); return `${hex.slice(0, 8)}-${hex.slice(8)}-7000-8000-${crypto.randomUUID().slice(-12)}`; }),
        contact: {name: {given: name}, emails: [{address: "picked@example.org"}]}});
    await command(page, "mail.new").click();
    await page.locator(".cl-compose").waitFor();
    await command(page, "compose.people.to").click();
    await page.locator('[data-cl-field="peopleSearch"]').fill(name);
    await page.locator(`[data-cl-person="${name}"]`).check();
    await screenshot("compose-people");
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-people:has(#cl-to) .cl-chip", {hasText: name}).waitFor();
    await command(page, "compose.more").click();
    await command(page, "compose.replyTo").click();
    await page.locator("#cl-replyTo").fill("office@example.org ");
    await page.locator(".cl-people:has(#cl-replyTo) .cl-chip", {hasText: "office@example.org"}).waitFor();

    // By hand first, and then with the pointer: the editor is a page of its own, so a place to drop lies over it.
    await row(page, "Lunch on Friday?").click({button: "right"});
    await command(page, "mail.attachToDraft").click();
    await page.locator(".cl-compose .cl-file", {hasText: "Lunch on Friday"}).waitFor();
    const dragged = row(page, "The new logo");
    const [from, over] = [await dragged.boundingBox(), await page.locator(".cl-pane").boundingBox()];
    await page.mouse.move(from.x + 90, from.y + 20);
    await page.mouse.down();
    await page.mouse.move(from.x + 110, from.y + 26, {steps: 4});
    await page.locator(".cl-attach-drop").waitFor();
    await page.mouse.move(over.x + over.width / 2, over.y + over.height / 2, {steps: 6});
    await screenshot("compose-drop");
    await page.mouse.up();
    await page.locator(".cl-compose .cl-file", {hasText: "The new logo"}).waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-attach-drop").count(), 0));
    await screenshot("compose-attached");
    await command(page, "compose.discard").click();
    await page.locator(".cl-text-dialog").waitFor({timeout: 1500}).then(() => command(page, "dialog.confirm").click()).catch(() => {});
    await page.locator(".cl-compose").waitFor({state: "detached"});
    await call(page, "DELETE", `contacts/${contact.summary.contactId}`);
}

// Others read a calendar without an account, at an address nobody can guess, until its owner takes it back.
async function checkPublishing(page, engine, screenshot) {
    const own = (await call(page, "GET", "calendars")).items.find(calendar => calendar.canPublish);
    await call(page, "DELETE", `calendars/${own.id}/publication`);
    await page.goto(`${base}calendar`);
    const entry = page.locator(`.cl-calendar-entry[data-cl-calendar="${own.name}"]`).first();
    await entry.hover();
    await entry.locator('[data-cl-command="calendar.calendar.more"]').click();
    await command(page, "calendar.calendar.publish").click();
    await command(page, "dialog.confirm").click();
    const field = page.locator('[data-cl-field="publicAddress"]');
    await field.waitFor();
    const address = await field.inputValue();
    assert.match(address, /\/publish\/[0-9a-f]{64}\.ics$/);
    await page.locator('input[name="cl-publish-detail"][value="titles"]').check();
    for (let attempt = 0; attempt < 40 && (await call(page, "GET", `calendars/${own.id}/publication`)).detail !== "titles"; attempt++) await page.waitForTimeout(100);
    await screenshot("calendar-publish");
    const read = async () => { const answer = await page.request.get(address); return [answer.status(), answer.headers()["content-type"], (await answer.text()).slice(0, 15)]; };
    await eventually(async () => assert.deepEqual(await read(), [200, "text/calendar; charset=utf-8", "BEGIN:VCALENDAR"]));
    await command(page, "calendar.publish.stop").click();
    await field.waitFor({state: "detached"});
    await eventually(async () => assert.equal((await read())[0], 404));
    await page.keyboard.press("Escape");
    await eventually(async () => assert.equal(await page.locator(".cl-published").count(), 0));
    await page.goto(`${base}mail`);
    await row(page, "Harbour project").waitFor();
}

// What belongs to an event besides its time: where to meet online, categories and links. Then it is passed on.
async function checkEventExtras(page, engine, screenshot) {
    await call(page, "PATCH", "settings", {calendar: {meetingUrl: "https://meet.example.org/{id}"}});
    const title = `Extras ${engine} ${Date.now()}`;
    await page.goto(`${base}calendar`);
    await page.locator(".cl-calendar-entry").first().waitFor();
    await command(page, "calendar.event.new").click();
    await page.locator(".cl-event-form, .cl-quick-form").first().waitFor();
    if (await page.locator(".cl-event-form").count() === 0) await command(page, "calendar.event.moreOptions").click();
    const form = page.locator(".cl-event-form");
    await form.locator('[data-cl-field="title"]').fill(title);
    await command(page, "calendar.event.addMeeting").click();
    const place = await form.locator('[data-cl-field="location"]').inputValue();
    assert.match(place, /^https:\/\/meet\.example\.org\/[a-z2-9]{20}$/);
    await form.locator('[data-cl-field="location"]').fill("Room 7");
    await command(page, "calendar.event.categorize").click();
    await page.locator('[data-cl-command="calendar.category.Important"]').click();
    await form.locator('.cl-label[data-cl-label="Important"]').waitFor();
    await command(page, "calendar.event.addLink").click();
    await form.locator('[data-cl-field="linkAddress"]').fill("example.org/agenda");
    await form.locator('[data-cl-field="linkName"]').fill("Agenda");
    await page.keyboard.press("Enter");
    await form.getByRole("link", {name: "Agenda"}).waitFor();
    await screenshot("event-extras");
    await command(page, "calendar.event.save").click();
    await form.waitFor({state: "detached"});

    const block = page.locator(".cl-event", {hasText: title}).first();
    await block.waitFor();
    await eventually(async () => assert.equal(await block.locator(".cl-event-label").count(), 1));
    await block.click();
    const card = page.locator(".cl-peek");
    await card.getByRole("link", {name: "Agenda"}).waitFor();
    await eventually(async () => assert.equal(await card.getByRole("link", {name: "Agenda"}).getAttribute("href"), "https://example.org/agenda"));
    await eventually(async () => assert.equal(await card.getByRole("link", {name: "Join online"}).getAttribute("href"), place));
    await screenshot("event-extras-card");
    await command(page, "calendar.event.forward").click();
    await page.locator(".cl-compose .cl-file, .cl-compose [data-cl-attachment]", {hasText: ".ics"}).first().waitFor();
    await eventually(async () => assert.equal(await page.inputValue("#cl-subject"), title));
    await page.frameLocator(".cl-editor-frame").locator("body").getByText("Room 7").waitFor();
    await screenshot("event-forward");
    await command(page, "compose.discard").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});

    // A category alone is something to save.
    await page.goto(`${base}calendar`);
    await block.waitFor();
    await block.dblclick();
    await form.waitFor();
    await eventually(async () => assert.equal(await command(page, "calendar.event.save").isDisabled(), true));
    await command(page, "calendar.event.removeCategory").click();
    await command(page, "calendar.event.save").click();
    await form.waitFor({state: "detached"});
    await block.locator(".cl-event-label").waitFor({state: "detached"});
    await block.click();
    await command(page, "calendar.event.delete").click();
    await page.locator(".cl-text-dialog").waitFor({timeout: 1500}).then(() => command(page, "dialog.confirm").click()).catch(() => {});
    await block.waitFor({state: "detached"});
    await call(page, "PATCH", "settings", {calendar: null});
    await page.goto(`${base}mail`);
    await row(page, "Harbour project").waitFor();
}

async function checkCalendarSources(page, screenshot) {
    const {items, sources} = await call(page, "GET", "calendars");
    for (const source of sources) await call(page, "DELETE", `calendar-sources/${source.id}`);
    const added = page.locator(".cl-calendar-entry", {has: page.locator("small", {hasText: new URL(calendarServer).hostname})});
    await page.goto(`${base}calendar`);
    await page.locator(".cl-calendar-entry").first().waitFor();
    await command(page, "calendar.calendar.add").click();
    await page.locator('input[name="cl-calendar-kind"][value="web"]').check();
    await screenshot("calendar-from-web");
    await page.locator('input[name="cl-calendar-kind"][value="server"]').check();
    await page.locator('[data-cl-field="address"]').fill(calendarServer);

    // The list of calendars changes behind the dialog. What was typed stays.
    const before = items.find(calendar => !calendar.sourceId);
    const reread = page.waitForResponse(response => response.url().endsWith("/calendars") && response.request().method() === "GET");
    await call(page, "PATCH", `calendars/${before.id}`, {isVisible: before.isVisible});
    await reread;
    await page.locator('[data-cl-field="userName"]').fill(address);
    await page.locator('[data-cl-field="password"]').fill(password);
    await eventually(async () => assert.equal(await page.locator('[data-cl-field="address"]').inputValue(), calendarServer));
    await screenshot("calendar-from-server");
    await page.keyboard.press("Enter");
    await page.locator(".cl-calendar-dialog").waitFor({state: "detached", timeout: 25000});
    await added.first().waitFor();
    await screenshot("calendar-sources");

    await added.first().hover();
    await added.first().locator('[data-cl-command="calendar.calendar.more"]').click();
    await command(page, "calendar.source.remove").click();
    await command(page, "dialog.confirm").click();
    await added.first().waitFor({state: "detached"});
    assert.deepEqual((await call(page, "GET", "calendars")).sources, []);

    // Two that cowlook writes itself. The language of the browser says which country comes first.
    const add = async kind => {
        await command(page, "calendar.calendar.add").click();
        await page.locator(`input[name="cl-calendar-kind"][value="${kind}"]`).check();
    };
    await add("holidays");
    await eventually(async () => assert.equal(await page.locator('[data-cl-field="region"]').inputValue(), "gb-eng"));
    await page.locator('[data-cl-field="region"]').selectOption("de-by");
    await screenshot("calendar-holidays");
    await command(page, "dialog.confirm").click();
    const holidays = page.locator(".cl-calendar-entry", {hasText: "Holidays: Bavaria"});
    await holidays.waitFor();
    await add("birthdays");
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-calendar-entry", {hasText: "Birthdays"}).waitFor();
    await command(page, "calendar.calendar.add").click();
    await eventually(async () => assert.equal(await page.locator('input[name="cl-calendar-kind"][value="birthdays"]').count(), 0));
    await page.keyboard.press("Escape");
    await command(page, "calendar.view.month").click();
    await page.locator(".cl-month, .cl-calendar").getByText("New Year’s Day").first().waitFor();
    await screenshot("calendar-holidays-month");
    await holidays.hover();
    await holidays.locator('[data-cl-command="calendar.calendar.more"]').click();
    await eventually(async () => assert.equal(await page.locator('[data-cl-command="calendar.source.change"]').count(), 0));
    await command(page, "calendar.source.remove").click();
    await command(page, "dialog.confirm").click();
    await holidays.waitFor({state: "detached"});
    for (const source of (await call(page, "GET", "calendars")).sources) await call(page, "DELETE", `calendar-sources/${source.id}`);
    await page.goto(`${base}mail`);
    await row(page, "Harbour project").waitFor();
}

// A mail folder is shared with a colleague, with one right less than usual, and taken back.
async function checkSharing(page, screenshot) {
    const colleague = "bob@example.test";
    const inbox = (await call(page, "GET", "folders")).items.find(folder => folder.role === "inbox");
    const before = (await call(page, "GET", `folders/${inbox.id}/shares`)).items;
    const line = page.locator(`[data-cl-share="${colleague}"]`);
    await page.goto(`${base}mail`);
    const folder = page.locator(".cl-folder", {hasText: "Inbox"}).first();
    await folder.hover();
    await folder.locator('[data-cl-command="folder.menu"]').click();
    await command(page, "folder.share").click();
    await page.locator(".cl-share-dialog h3").waitFor();
    await page.locator("#cl-share").fill(colleague);
    await page.locator('.cl-share-dialog [data-cl-field="level"]').selectOption("editor");
    await command(page, "share.add").click();
    await page.locator(".cl-share-notice").waitFor();
    await eventually(async () => assert.equal(await line.locator('[data-cl-field="shareLevel"]').inputValue(), "editor"));
    await line.locator('[data-cl-command="share.details"]').click();
    await line.locator('[data-cl-right="insert"]').uncheck();
    await page.waitForFunction(name => document.querySelector(`[data-cl-share="${name}"] select`).value === "custom", colleague);
    // Whoever uses the keyboard keeps their place after a change, and stays in the dialog when the line has gone.
    await line.locator('[data-cl-right="flag"]').focus();
    await page.keyboard.press("Space");
    await page.locator('.cl-share-dialog[aria-busy="false"]').waitFor();
    await eventually(async () => assert.equal(await page.evaluate(() => document.activeElement.dataset.clRight), "flag"));
    await screenshot("sharing");
    await line.locator('[data-cl-command="share.remove"]').click();
    await line.waitFor({state: "detached"});
    await page.keyboard.press("Escape");
    await page.locator(".cl-share-dialog").waitFor({state: "detached"});

    // The development server shares this folder from the beginning.
    for (const {person, rights} of before) await call(page, "PUT", `folders/${inbox.id}/shares`, {person, rights});
}

// The editor loads slowly. Whoever writes the recipient and the subject meanwhile stays in their field.
async function checkFirstWords(page) {
    const editor = /\/Components\/Common\/Editor\.[^/]*js$/;
    let isLate = false;
    await page.route(editor, async route => {
        await new Promise(resolve => setTimeout(resolve, 2500));
        isLate = true;
        await route.continue();
    });
    await page.reload();
    await command(page, "mail.new").click();
    await page.waitForFunction(() => document.activeElement?.id === "cl-to");
    await page.keyboard.type(`${address},`);
    await page.locator(".cl-compose .cl-chip", {hasText: address}).waitFor();
    await page.locator("#cl-subject").click();
    await page.keyboard.type("First ");
    assert.equal(isLate, false, "The editor was there too early for this check.");
    await page.locator(".cl-compose iframe").contentFrame().locator("body[contenteditable]").waitFor();
    await page.waitForTimeout(300);
    await page.keyboard.type("words");
    await eventually(async () => assert.equal(await page.inputValue("#cl-subject"), "First words"));
    assert.equal(isLate, true, "The editor was not held back.");
    await page.unroute(editor);
    await command(page, "compose.discard").click();
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
}

// A message with a contact and an event as files, which go where they belong.
async function checkAttachedFiles(page, engine, screenshot) {
    const name = `Attached ${engine} ${Date.now()}`;
    await command(page, "mail.new").click();
    await page.locator("#cl-to").fill(`${address}, `);
    await page.fill("#cl-subject", name);
    await dropFiles(page, ".cl-compose", [
        {name: "person.vcf", type: "text/vcard", text: `BEGIN:VCARD\r\nVERSION:3.0\r\nUID:${name}\r\nN:${name};;;;\r\nFN:${name}\r\nEND:VCARD\r\n`},
        {name: "event.ics", type: "text/calendar", text: `BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Smoke//EN\r\nBEGIN:VEVENT\r\nUID:${name}\r\nDTSTAMP:20261201T080000Z\r\nSUMMARY:${name}\r\nDTSTART:20270301T110000Z\r\nDTEND:20270301T120000Z\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n`}
    ]);
    const letter = ["From: Clara <clara@example.org>", "To: ben@example.org", "Subject: From another day", "Date: Tue, 01 Dec 2026 08:00:00 +0000", "MIME-Version: 1.0",
        "Content-Type: multipart/mixed; boundary=b", "", "--b", "Content-Type: text/html", "", "<p>Kept for later</p>", "--b", "Content-Type: text/plain; name=notes.txt",
        "Content-Disposition: attachment; filename=notes.txt", "", "Written beside", "--b--", ""].join("\r\n");
    await dropFiles(page, ".cl-compose", [{name: "letter.eml", type: "message/rfc822", text: letter}]);
    await page.locator(".cl-compose", {hasText: "event.ics"}).waitFor();
    await page.locator(".cl-compose", {hasText: "letter.eml"}).waitFor();
    await command(page, "compose.send").click();
    await row(page, name).click({timeout: 40000});
    for (const [button, dialog, expected] of [["people", ".cl-import-dialog", "One contact was added."], ["calendar", ".cl-calendar-dialog", "1 event was imported."]]) {
        await command(page, `mail.attachment.${button}`).click();
        if (button === "people") await screenshot("attached-files");
        await page.locator(`${dialog} [data-cl-command="dialog.confirm"]:focus`).click();
        await page.locator(".cl-import-result", {hasText: expected}).waitFor();
        await command(page, "dialog.cancel").click();
        await page.locator(dialog).waitFor({state: "detached"});
    }

    // A message among the files opens above this one, and so does what is in it.
    await page.locator(".cl-attachments a", {hasText: "letter.eml"}).click();
    const viewer = page.locator(".cl-attached-message");
    await viewer.locator("h2", {hasText: "From another day"}).waitFor();
    await viewer.locator("iframe").contentFrame().getByText("Kept for later").waitFor();
    await screenshot("attached-message");
    await viewer.locator(".cl-attachments a", {hasText: "notes.txt"}).click();
    await page.locator(".cl-text-viewer pre", {hasText: "Written beside"}).waitFor();
    await page.keyboard.press("Escape");
    await viewer.locator("h2", {hasText: "From another day"}).waitFor();
    await page.keyboard.press("Escape");
    await viewer.waitFor({state: "detached"});
    for (const {contactId} of (await call(page, "POST", "contacts/query", {text: name})).items) await call(page, "DELETE", `contacts/${contactId}`);
    for (const {eventId} of (await call(page, "POST", "events/search", {text: name, zone: "UTC"})).items) await call(page, "DELETE", `events/${eventId}`);
    await command(page, "mail.close").click();
    await page.locator(".cl-card").first().waitFor({state: "detached"});

    // Both messages go along with a new one.
    await row(page, name).locator("input[type=checkbox]").check();
    await row(page, "Lunch on Friday?").locator("input[type=checkbox]").check();
    await row(page, name).click({button: "right"});
    await page.locator('.cl-context-menu [data-cl-command="mail.forwardAttached"]').click();
    for (const file of [name, "Lunch on Friday_"]) await page.locator(".cl-compose-files", {hasText: `${file}.eml`}).waitFor();
    await screenshot("forward-attached");
    await command(page, "compose.discard").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
    if (await command(page, "mail.clearSelection").count()) await command(page, "mail.clearSelection").click();
    await deleteForGood(page, name);
}

// A link to a mail address in a message opens the form in a window of its own, filled in and not sent.
async function checkMailLinks(page, engine, screenshot) {
    const subject = `Smoke link ${engine} ${Date.now()}`;
    await sendToMyself(page, subject, '<p>Write to <a href="mailto:dana@example.org?cc=ben@example.org&subject=Harbour%20fees&body=Dear%20Dana">the office</a></p>');
    await row(page, subject).click({timeout: 40000});
    const frame = page.locator('.cl-card:not(.cl-collapsed) iframe[style*="block-size"]').last();
    await frame.waitFor();

    // By its place. Whoever looks for it inside of the frame leaves listeners there, which WebKit reports as blocked scripts.
    const find = () => frame.evaluate(frame => {
        const link = frame.contentDocument.querySelector("a"), [outer, inner] = [frame, link].map(element => element.getBoundingClientRect());
        return {title: link.title, x: outer.x + inner.x + inner.width / 2, y: outer.y + inner.y + inner.height / 2};
    });
    let link = null, before;
    do {
        // The copy in Sent comes a moment later and moves everything.
        before = link;
        await page.waitForTimeout(700);
        link = await find();
    } while (link.y !== before?.y);
    assert.equal(link.title, "mailto:dana@example.org?cc=ben@example.org&subject=Harbour%20fees&body=Dear%20Dana");
    const [own] = await Promise.all([page.waitForEvent("popup"), page.mouse.click(link.x, link.y)]);
    await own.locator(".cl-people:has(#cl-to) .cl-chip", {hasText: "dana@example.org"}).waitFor({timeout: 30000});
    await own.locator(".cl-people:has(#cl-cc) .cl-chip", {hasText: "ben@example.org"}).waitFor();
    await eventually(async () => assert.equal(await own.inputValue("#cl-subject"), "Harbour fees"));
    await own.frameLocator(".cl-editor-frame").locator("body").getByText("Dear Dana").waitFor();
    assert.match(own.url(), /\/mail\/compose\/[0-9a-f-]{36}$/);
    await command(own, "compose.discard").click();
    await own.locator(".cl-text-dialog").waitFor({timeout: 1500}).then(() => command(own, "dialog.confirm").click()).catch(() => {});
    await own.waitForURL(url => !url.pathname.startsWith("/mail/compose/")).catch(() => {});
    await own.close();
    await command(page, "mail.close").click();
    await deleteForGood(page, subject);

    // Only the browser can say that such links lead here, and not every one knows how.
    await openSettings(page, "mail", "compose");
    await page.getByText("Undo send").first().waitFor();
    if (engine !== "webkit") {
        await command(page, "settings.links.take").click();
        await page.getByText("Your browser asks whether you agree.").waitFor();
        await screenshot("mail-links");
    }
    await page.keyboard.press("Escape");
}

// Events of a file, and the next days beside mail.
async function checkAgenda(page, engine, screenshot) {
    const tomorrow = new Date(Date.now() + 864e5).toISOString().slice(0, 10).replaceAll("-", "");
    const title = `Imported ${engine} ${Date.now()}, with a comma`;
    const event = page.locator(".cl-agenda-pane .cl-event", {hasText: title});
    const file = {name: "events.ics", mimeType: "text/calendar", buffer: Buffer.from(["BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Smoke//EN", "BEGIN:VEVENT", `UID:${title}`, "DTSTAMP:20261201T080000Z",
        `SUMMARY:${title}`, `DTSTART:${tomorrow}T110000Z`, `DTEND:${tomorrow}T120000Z`, "END:VEVENT", "END:VCALENDAR", ""].join("\r\n"))};
    // A file that misses its goal stays out of the way. Tasks have no use for files.
    await command(page, "module.tasks").click();
    await page.locator(".cl-task-board").waitFor();
    const misses = await dropFiles(page, "body", [{name: "events.ics", type: "text/calendar", text: file.buffer.toString()}]);
    assert.deepEqual(misses, {isTaken: true, isWelcome: false});
    await command(page, "module.calendar").click();
    await command(page, "calendar.calendar.add").click();
    await page.locator("input[name=cl-calendar-kind][value=file]").check();
    await page.setInputFiles("[data-cl-field=file]", file);
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-import-result", {hasText: /imported/}).waitFor();
    await command(page, "dialog.cancel").click();

    // The same file once more, dropped on the calendar together with one that is too large.
    const own = page.locator(".cl-calendar-entry[data-cl-files-into]").first();
    await own.waitFor();
    const files = [{name: "events.ics", type: "text/calendar", text: file.buffer.toString()}, {name: "huge.ics", type: "text/calendar", size: 11 << 20}];
    await holdFiles(page, ".cl-calendar-surface");
    await page.locator(".cl-file-drop[data-cl-over]").waitFor();
    await screenshot("drop");
    await page.locator(".cl-file-drop[data-cl-over]").waitFor({state: "detached"});
    assert.deepEqual(await dropFiles(page, ".cl-calendar-entry[data-cl-files-into]", files), {isTaken: true, isWelcome: true});
    await page.locator('.cl-calendar-dialog [data-cl-command="dialog.confirm"]:focus').click();
    await page.locator(".cl-import-result", {hasText: /already/}).waitFor();
    await page.locator(".cl-import-refused", {hasText: "huge.ics: The file is too large."}).waitFor();
    await screenshot("import");

    // The open dialog takes others.
    await dropFiles(page, ".cl-calendar-dialog h2", files.slice(0, 1));
    await page.locator(".cl-import-refused").waitFor({state: "detached"});
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-import-result", {hasText: /already/}).waitFor();
    await command(page, "dialog.cancel").click();

    await command(page, "module.mail").click();
    await row(page, "Lunch on Friday?").click();
    await command(page, "agenda.toggle").click();
    await event.waitFor();
    await page.locator('.cl-card iframe[style*="block-size"]').first().waitFor();
    await screenshot("agenda");
    await event.click();
    await page.locator(".cl-popover", {hasText: title}).waitFor();
    await escapeFrom(page, ".cl-popover");
    await page.locator(".cl-popover").waitFor({state: "detached"});

    // Whoever leaves while something is asked can go on elsewhere.
    await event.focus();
    await page.keyboard.press("Delete");
    await command(page, "dialog.confirm").waitFor();
    await page.goBack();
    await page.locator(".cl-calendar-surface").waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-shell[inert]").count(), 0));
    await command(page, "module.mail").click();
    await event.waitFor();

    // It is there again the next time, and Delete means the event and not the open message.
    await page.reload();
    await event.focus();
    await page.keyboard.press("Delete");
    await command(page, "dialog.confirm").click();
    await event.waitFor({state: "detached"});
    await row(page, "Lunch on Friday?").waitFor();
    await command(page, "agenda.close").click();
    await page.waitForFunction(() => document.activeElement.dataset.clCommand === "agenda.toggle");
}

// A list of its own with tasks that are arranged, repeated, done and taken back, and a task made from a message.
async function checkTasks(page, screenshot) {
    const name = `Smoke ${Date.now()}`;
    const task = text => page.locator(".cl-task-board .cl-task", {has: page.locator(".cl-task-title", {hasText: text})}).first();
    const list = page.locator(".cl-folder", {hasText: name});
    const read = () => page.locator(".cl-task-board .cl-task-list .cl-task-title").allInnerTexts();
    const inOrder = async (...expected) => {
        for (let attempt = 0; attempt < 60 && (await read()).join() !== expected.join(); attempt++) await page.waitForTimeout(100);
        await eventually(async () => assert.deepEqual(await read(), expected));
    };
    await row(page, "Harbour project").click();

    // The button moves down when the text of the message has come. Looking for the text itself would leave listeners of Playwright in
    // the frame, and WebKit reports them as blocked scripts at the next click.
    await page.locator('.cl-card iframe[style*="block-size"]').first().waitFor();
    await command(page, "mail.message.more").click();
    await command(page, "mail.message.task").click();
    await command(page, "mail.task.open").click();
    await command(page, "tasks.view.all").click();
    await task("Harbour project").click({button: "right"});
    await page.locator('.cl-context-menu [data-cl-command="tasks.delete"]').click();
    await command(page, "dialog.confirm").click();
    await task("Harbour project").waitFor({state: "detached"});

    // To follow up: flagged, and a task for tomorrow with a reminder.
    await command(page, "module.mail").click();
    await row(page, "Harbour project").click();
    await page.locator('.cl-card iframe[style*="block-size"]').first().waitFor();
    await command(page, "mail.message.followUp").click();
    await screenshot("follow-up");
    await command(page, "mail.followUp.TomorrowMorning").click();
    await command(page, "mail.task.open").click();
    await command(page, "tasks.view.all").click();
    await task("Harbour project").getByText(/Tomorrow/).first().waitFor();
    await task("Harbour project").first().click({button: "right"});
    await page.locator('.cl-context-menu [data-cl-command="tasks.delete"]').click();
    await command(page, "dialog.confirm").click();
    await command(page, "module.mail").click();
    await row(page, "Harbour project").click();
    await command(page, "mail.message.followUp").click();
    await page.locator('[data-cl-command="mail.followUp.flag"]').getByText("Remove flag").click();
    await command(page, "module.tasks").click();
    await command(page, "tasks.view.all").click();

    await command(page, "tasks.list.new").click();
    await page.fill(".cl-text-dialog input", name);
    await page.keyboard.press("Enter");
    await page.locator(".cl-task-header h1", {hasText: name}).waitFor();
    for (const title of ["Alpha", "Beta", "Gamma"]) {
        await page.fill(".cl-task-input > input", title);
        if (title === "Beta") {
            await command(page, "tasks.add.repeat").click();
            await command(page, "tasks.repeat.weekly").click();
            await page.locator(".cl-task-input .cl-chosen").nth(1).waitFor();
        }
        await page.keyboard.press("Enter");
        await task(title).waitFor();
    }

    // The newest is on top, but the clock of a test machine can step back. So this begins with the order that is there.
    let order = [], before;
    do {
        before = order;
        await page.waitForTimeout(800);
        order = await read();
    } while (order.join() !== before.join());
    assert.deepEqual([...order].sort(), ["Alpha", "Beta", "Gamma"]);
    const [first, second, third] = order;
    await task(first).dragTo(task(third));
    await inOrder(second, third, first);
    await task(third).locator(".cl-task-open").focus();
    await page.keyboard.press("Alt+ArrowUp");
    await inOrder(third, second, first);
    await eventually(async () => assert.equal(await page.evaluate(() => document.activeElement.closest(".cl-task")?.querySelector(".cl-task-title").textContent), third));
    await page.keyboard.press("Enter");
    await page.locator('.cl-task-pane[aria-busy="false"]').waitFor();
    await page.fill(".cl-task-step-input input", "First step");
    await page.keyboard.press("Enter");
    await task(third).getByText("0 of 1").waitFor();
    await screenshot("tasks");

    // The next occurrence takes the place of the one that is done. It comes with the answer of the server and moves what is
    // below it, so the click has to wait for it.
    await task("Beta").locator(".cl-task-check").click();
    await command(page, "tasks.completed").waitFor();
    await inOrder(third, second, first);
    await command(page, "tasks.completed").click();
    await page.locator(".cl-task.cl-done", {hasText: "Beta"}).waitFor();
    await inOrder(third, second, first, "Beta");
    await list.hover();
    await list.locator('[data-cl-command="tasks.list.menu"]').click();

    // The calendar server of the development environment lets nobody share, and the menu says so.
    await eventually(async () => assert.equal(await command(page, "tasks.list.share").isDisabled(), true));
    await eventually(async () => assert.equal(await page.locator('[data-cl-command="tasks.share"], [data-cl-shared]').count(), 0));
    await command(page, "tasks.list.delete").click();
    await command(page, "dialog.confirm").click();
    await list.waitFor({state: "detached"});
    await command(page, "module.mail").click();
}

// Who can see a list stands below its title and follows the dialog. Only mailcow can share one, so its answers are made up here;
// RigTests ask the real one.
async function checkListSharing(page, screenshot) {
    const colleague = "bob@example.test";
    const shared = kind => page.locator(`.cl-task-header [data-cl-shared="${kind}"]`);
    const everybody = {person: "everybody", kind: "everybody", name: null, normal: "read", private: "busy", confidential: "busy", canCreate: false, canDelete: false};
    let shares = [everybody], requests = [];
    const known = await call(page, "GET", `task-lists?today=${new Date().toISOString().slice(0, 10)}`);
    const sources = await call(page, "GET", "calendars");
    known.items.forEach(item => item.canShare = true);
    sources.accounts.forEach(account => account.canOpenShared = true);
    const lists = "**/api/v1/task-lists?*", calendars = "**/api/v1/calendars", sharing = "**/api/v1/calendars/*/sharing*";
    await page.route(lists, route => route.fulfill({json: known}));
    await page.route(calendars, route => route.fulfill({json: sources}));
    await page.route(sharing, route => {
        if (route.request().method() === "PUT") {
            const request = route.request().postDataJSON();
            requests.push(request);
            const person = request.person === everybody.person ? everybody : {kind: "person", name: "Bob Example"};
            shares = [...shares.filter(share => share.person !== request.person), {...person, ...request}];
        }
        return route.fulfill({json: {items: shares}});
    });
    try {
        await command(page, "module.tasks").click();
        await page.reload();
        await command(page, "tasks.list.open").click();
        await shared("everybody").waitFor();
        await command(page, "tasks.share").click();
        const line = page.locator(`[data-cl-share="${colleague}"]`);
        await page.locator('[data-cl-share="everybody"]').waitFor();
        await eventually(async () => assert.deepEqual(await page.locator('.cl-share-add [data-cl-field="level"] option').evaluateAll(all => all.map(option => option.value)), ["read", "edit"]));
        await page.locator("#cl-share").fill(colleague);
        await page.locator('.cl-share-add [data-cl-field="level"]').selectOption("edit");
        await command(page, "share.add").click();
        await line.waitFor();
        await eventually(async () => assert.equal(await line.locator('[data-cl-field="shareLevel"]').inputValue(), "edit"));
        await page.locator('[data-cl-share="everybody"] [data-cl-field="shareLevel"]').selectOption("none");
        await page.waitForFunction(() => document.querySelector('[data-cl-share="everybody"] select').value === "none"
            && document.querySelector(".cl-share-dialog").getAttribute("aria-busy") === "false");
        await screenshot("list-sharing");
        await command(page, "dialog.cancel").click();
        await shared("people").filter({hasText: "Bob Example"}).waitFor();
        assert.deepEqual(requests.map(({person, normal, canCreate, canDelete}) => [person, normal, canCreate, canDelete]),
            [[colleague, "write", true, true], ["everybody", "none", false, false]]);
        await screenshot("list-shared");
    } finally {
        for (const address of [lists, calendars, sharing]) await page.unroute(address);
    }
    await command(page, "module.mail").click();
}

// A mailbox of another server stands below the own one, and a message leaves from the one that is chosen.
// An event, a task and a contact go to the other mailbox, each in the way of its module. They are made there anew, so they get other ids.
async function checkMovesToOtherMailbox(page, other, account, screenshot) {
    const name = `Wanderer ${Date.now()}`, title = page.locator(`.cl-event-form [data-cl-field="calendar"]`);
    const id = () => page.evaluate(() => {
        // The server wants version 7, which browsers do not make yet.
        const id = crypto.randomUUID();
        return `${id.slice(0, 14)}7${id.slice(15)}`;
    });
    const calendars = (await call(page, "GET", "calendars")).items;
    const lists = (await call(page, "GET", `task-lists?today=2027-06-14`)).items;
    const books = (await call(page, "GET", "address-books")).items;
    const own = items => items.find(item => item.accountId !== account && item.canWrite);
    const at = local => ({kind: "zoned", local, zone: "Europe/Berlin"});
    const isMine = text => text?.startsWith("Wanderer ");

    // What a run that was interrupted has left.
    const readEvents = async () => (await call(page, "POST", "events/query", {start: "2027-06-14T00:00:00Z", end: "2027-06-20T00:00:00Z", zone: "Europe/Berlin"})).items;
    const readTasks = async () => (await call(page, "POST", "tasks/query", {today: "2027-06-14"})).items;
    for (const item of (await readEvents()).filter(item => isMine(item.title))) await call(page, "DELETE", `events/${item.eventId}`);
    for (const item of (await readTasks()).filter(item => isMine(item.title))) await call(page, "DELETE", `tasks/${item.taskId}`);
    for (const item of (await call(page, "POST", "contacts/query", {text: "Wanderer"})).items.filter(item => isMine(item.displayName))) await call(page, "DELETE", `contacts/${item.contactId}`);
    await call(page, "POST", "events", {id: await id(), calendarId: own(calendars).id, zone: "Europe/Berlin", event: {title: name, start: at("2027-06-16T12:00:00"), end: at("2027-06-16T13:00:00")}});
    await call(page, "POST", "tasks", {id: await id(), calendarId: own(lists).calendarId, task: {title: name}});
    await call(page, "POST", "contacts", {id: await id(), addressBookId: own(books).id, contact: {displayName: name}});

    await page.goto(`${base}calendar/week/2027-06-14`);
    const event = page.locator(".cl-surface .cl-event:not(.cl-event-pending)", {hasText: name});
    await event.dblclick();
    await title.locator("option", {hasText: other}).first().waitFor({state: "attached"});
    await title.selectOption(await title.locator("option", {hasText: other}).first().getAttribute("value"));
    await screenshot("other-mailbox-event");
    await command(page, "calendar.event.save").click();
    await page.locator(".cl-event-form").waitFor({state: "detached"});
    const find = async () => (await readEvents()).filter(item => item.title === name);
    let found = [];
    for (let attempt = 0; attempt < 60 && found[0]?.accountId !== account; attempt++) {
        found = await find();
        await page.waitForTimeout(100);
    }
    assert.deepEqual(found.map(item => item.accountId), [account]);
    await event.waitFor();
    await call(page, "DELETE", `events/${found[0].eventId}`);

    await command(page, "module.tasks").click();
    await command(page, "tasks.view.all").click();
    const task = page.locator(".cl-task-board .cl-task", {hasText: name});
    await task.click({button: "right"});
    await page.locator('.cl-context-menu [data-cl-command="tasks.moveTo"]', {hasText: other}).first().click();
    const query = async () => (await readTasks()).filter(item => item.title === name);
    let tasks = [];
    for (let attempt = 0; attempt < 60 && tasks[0]?.accountId !== account; attempt++) {
        tasks = await query();
        await page.waitForTimeout(100);
    }
    assert.deepEqual(tasks.map(item => item.accountId), [account]);
    await task.waitFor();
    await call(page, "DELETE", `tasks/${tasks[0].taskId}`);

    await command(page, "module.people").click();
    await page.locator(".cl-contact-row", {hasText: name}).click();
    const card = page.locator("[data-cl-contact-card][aria-busy=false]");
    await card.waitFor();
    const before = await card.getAttribute("data-cl-contact-card");
    await command(page, "people.move").click();
    await page.locator(".cl-contact .cl-menu-list:popover-open").waitFor();
    await screenshot("other-mailbox-contact");
    await page.locator('[data-cl-command="people.moveTo"]', {hasText: other}).first().click();
    await page.waitForFunction(before => ![before, undefined].includes(document.querySelector("[data-cl-contact-card][aria-busy=false]")?.dataset.clContactCard), before);
    const moved = await call(page, "GET", `contacts/${await card.getAttribute("data-cl-contact-card")}`);
    assert.deepEqual([moved.summary.displayName, moved.summary.accountId], [name, account]);
    await command(page, "people.delete").click();
    await command(page, "dialog.confirm").click();
    await card.waitFor({state: "detached"});
}

async function checkOtherMailbox(page, screenshot) {
    const other = "bob@example.test", subject = `Smoke ${Date.now()}`;
    const section = page.locator(`.cl-account-title[data-cl-account="${other}"]`);
    const removeAll = async () => {
        for (const account of (await call(page, "GET", "accounts")).items.filter(account => !account.isPrimary)) await call(page, "DELETE", `accounts/${account.id}`);
    };
    await removeAll();
    await openSettings(page, "account", "account");
    await command(page, "settings.account.new").click();
    await page.locator('[data-cl-field="address"]').fill(other);
    await page.locator('[data-cl-field="password"]').fill(password);
    await screenshot("other-mailbox-form");
    await command(page, "settings.account.add").click();
    await page.locator(`.cl-linked[data-cl-account="${other}"][data-cl-state="active"]`).waitFor();

    // Pages that belong to one mailbox ask which one.
    await page.locator('[data-cl-category="mail"]').click();
    await page.locator('[data-cl-page="compose"]').click();
    await eventually(async () => assert.equal(await page.locator('.cl-settings-content [data-cl-field="account"] option').count(), 2));
    await page.locator('[data-cl-page="rules"]').click();
    await page.locator('.cl-settings-content [data-cl-field="account"]').selectOption({label: other});
    await page.locator(".cl-rules").waitFor();
    await command(page, "settings.close").click();

    // The pane has both, and a message goes from one mailbox to the other and back.
    await section.waitFor();
    const inboxes = page.locator('.cl-folder:has([data-cl-role="inbox"])');
    const list = async (index, heading) => {
        await inboxes.nth(index).locator(".cl-folder-open").click();
        await page.locator(".cl-list-header h1", {hasText: heading}).waitFor();
        await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
    };
    const moveAcross = async (name, step) => {
        await row(page, name).click({button: "right"});
        await page.locator('.cl-context-menu [data-cl-command="mail.move"]').click();
        await page.locator(".cl-folder-choices h3", {hasText: other}).waitFor();
        await eventually(async () => assert.equal(await page.locator(".cl-folder-choices h3").count(), 2));
        await screenshot(`other-mailbox-move-${step}`);

        // The mailbox on the screen comes first, and nothing goes into the drafts of the other one.
        await eventually(async () => assert.equal(await page.locator(".cl-folder-choices button", {hasText: /^\s*Drafts\s*$/}).count(), 1));
        await page.locator(".cl-folder-choices button", {hasText: /^\s*Inbox\s*$/}).nth(1).click();
        await command(page, "dialog.confirm").click();
        await row(page, name).waitFor({state: "detached"});
    };
    await list(1, other);

    // Both inboxes in one list. A row says whose it is.
    await command(page, "mail.allInboxes.open").click();
    await page.locator(".cl-list-header h1", {hasText: /^All inboxes$/}).waitFor();
    for (const whose of [other, address]) await page.locator(".cl-row .cl-place", {hasText: whose}).first().waitFor();
    await eventually(async () => assert.equal(await page.locator('.cl-folder [aria-current="page"]').count(), 1));
    await screenshot("all-inboxes");
    await page.locator(".cl-row", {has: page.locator(".cl-place", {hasText: other})}).first().click();
    await page.locator(".cl-card").first().waitFor();
    await list(1, other);
    const wandering = (await page.locator(".cl-row:not(.cl-placeholder) .cl-subject").first().innerText()).trim();
    await moveAcross(wandering, 1);
    await list(0, "Inbox");
    await row(page, wandering).waitFor();
    await moveAcross(wandering, 2);
    await list(1, other);
    await row(page, wandering).waitFor();
    await screenshot("other-mailbox");

    // A new message begins in the mailbox on the screen, and another sender takes it to the other one.
    const accounts = (await call(page, "GET", "accounts")).items, account = accounts.find(account => account.address === other).id;

    // Each of them has a signature of its own.
    const signatures = [];
    for (const {id: accountId, address} of accounts) {
        const name = `From ${address}`, {signatures: all} = await call(page, "PUT", "signatures", {accountId, name, html: `<p>Regards from ${address}</p>`});
        signatures.push(all.find(signature => signature.name === name).id);
        await call(page, "PUT", "identities", {accountId, address, isDefault: true, signatureForNew: signatures.at(-1)});
    }
    const accountOfDraft = async () => (await call(page, "GET", "drafts")).items.find(draft => draft.subject === subject)?.accountId;
    const settles = async isThere => {
        for (let attempt = 0; attempt < 60 && (await accountOfDraft() === account) !== isThere; attempt++) await page.waitForTimeout(250);
        await eventually(async () => assert.equal(await accountOfDraft() === account, isThere));
    };
    await command(page, "mail.new").click();
    await page.locator("#cl-from").waitFor();
    await eventually(async () => assert.equal(await page.inputValue("#cl-from"), other));
    await page.fill("#cl-subject", subject);
    const signature = page.frameLocator(".cl-editor-frame").locator(".cowlook-signature");
    await signature.getByText(`Regards from ${other}`).click();
    await page.keyboard.press("End");
    await page.keyboard.type(", as ever");
    await settles(true);
    await page.locator("#cl-from").click();
    await page.locator('[data-cl-command="compose.takeSender"]', {hasText: address}).click();
    await settles(false);

    // Somebody has changed the signature, so it stays, and says so.
    await command(page, "compose.signature.follow").waitFor();
    assert.equal((await signature.innerText()).trim(), `Regards from ${other}, as ever`);
    await command(page, "compose.signature.follow").click();
    await signature.getByText(`Regards from ${address}`).waitFor();
    await command(page, "compose.signature.follow").waitFor({state: "detached"});
    for (const id of signatures) await call(page, "DELETE", `signatures/${id}`);
    await eventually(async () => assert.equal(await accountOfDraft() !== undefined, true));
    await command(page, "compose.discard").click();
    if (await command(page, "dialog.confirm").isVisible()) await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});

    // Its calendars, lists and address books stand below the own ones, each under the address of its mailbox.
    const heading = page.locator(`.cl-account-heading[data-cl-account="${other}"]`);
    await command(page, "module.calendar").click();
    await heading.waitFor();
    await screenshot("other-mailbox-calendar");
    await command(page, "calendar.calendar.add").click();
    await eventually(async () => assert.deepEqual(await page.locator('.cl-calendar-dialog [data-cl-field="account"] option').allInnerTexts(), [address, other]));
    await command(page, "dialog.cancel").click();
    await command(page, "calendar.event.new").click();
    const choices = page.locator('.cl-event-form [data-cl-field="calendar"] option, .cl-event-dialog [data-cl-field="calendar"] option');
    await choices.first().waitFor({state: "attached"});
    await eventually(async () => assert.ok((await choices.allInnerTexts()).some(name => name.endsWith(`(${other})`))));
    await page.keyboard.press("Escape");
    await command(page, "module.tasks").click();
    await heading.waitFor();
    await screenshot("other-mailbox-tasks");
    await command(page, "module.people").click();
    await heading.waitFor();
    await screenshot("other-mailbox-people");
    await command(page, "module.mail").click();
    await section.waitFor();

    await checkMovesToOtherMailbox(page, other, account, screenshot);
    await command(page, "module.mail").click();
    await section.waitFor();

    // Closed, it takes one line.
    await section.locator('[data-cl-command="folder.account.toggle"]').click();
    await page.waitForFunction(() => document.querySelectorAll('.cl-folder [data-cl-role="inbox"]').length === 1);

    await openSettings(page, "account", "account");
    await page.locator(`.cl-linked[data-cl-account="${other}"] [data-cl-command="settings.account.remove"]`).click();
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-linked[data-cl-account]").waitFor({state: "detached"});
    await command(page, "settings.close").click();
    await page.locator(".cl-account-title").first().waitFor({state: "detached"});
}

// Flagged messages stand beside the tasks. The title opens one in mail, and a tick removes the flag.
async function checkFlagged(page, screenshot) {
    const flagged = page.locator(".cl-task[data-cl-flagged]:not(.cl-done)", {hasText: "Harbour project"});
    await row(page, "Harbour project").hover();
    await row(page, "Harbour project").locator('[data-cl-command="mail.row.flag"]').click();
    await row(page, "Harbour project").locator(".cl-mark").first().waitFor();
    await command(page, "module.tasks").click();
    await command(page, "tasks.view.flagged").click();
    await flagged.first().locator(".cl-task-open").click();
    await page.locator(".cl-detail h2", {hasText: "Harbour project"}).waitFor();
    await command(page, "module.tasks").click();
    await flagged.first().waitFor();
    await screenshot("flagged");

    // A conversation has a flag on each of its messages.
    for (let open = await flagged.count(); open > 0; open--) {
        await eventually(async () => assert.equal(await flagged.count(), open));
        await flagged.first().locator(".cl-task-check").click();
        await flagged.nth(open - 1).waitFor({state: "detached"});
    }

    await command(page, "tasks.view.myDay").click();
    await command(page, "module.mail").click();
}

// A star puts somebody at hand among the folders and the address books. Two contacts of one person become one.
async function checkFavouritePeople(page, engine, screenshot) {
    const stamp = `${engine} ${Date.now()}`, address = `star-${Date.now()}@example.org`;
    await call(page, "PATCH", "settings", {mail: {folders: {people: []}}});
    for (const contact of (await call(page, "POST", "contacts/query", {text: "Star"})).items.filter(contact => /^Star (chromium|firefox|webkit) \d{13}$/.test(contact.displayName))) await call(page, "DELETE", `contacts/${contact.contactId}`);
    const id = () => { const hex = Date.now().toString(16).padStart(12, "0") + "7" + [...Array(3)].map(() => Math.floor(Math.random() * 16).toString(16)).join("") + "8" + [...Array(15)].map(() => Math.floor(Math.random() * 16).toString(16)).join(""); return hex.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/, "$1-$2-$3-$4-$5"); };
    for (const phones of [[], [{number: "+49 40 5555", kind: "voice", use: "work"}]])
        await call(page, "POST", "contacts", {id: id(), addressBookId: null, contact: {name: {given: "Star", family: stamp}, emails: [{address}], phones}});
    await command(page, "module.people").click();
    await page.locator("input[type=search]").first().fill(stamp);
    const people = page.locator(".cl-contact-row[data-cl-contact]");
    await page.waitForFunction(() => document.querySelectorAll(".cl-contact-row[data-cl-contact]").length === 2);

    await command(page, "people.newMore").click();
    await command(page, "people.duplicates").click();
    const group = page.locator("[data-cl-duplicates]", {hasText: stamp});
    await group.waitFor();
    await screenshot("duplicates");
    await group.locator('[data-cl-command="people.merge"]').click();
    await group.waitFor({state: "detached"});
    await command(page, "dialog.cancel").click();
    await page.waitForFunction(() => document.querySelectorAll(".cl-contact-row[data-cl-contact]").length === 1);
    await people.first().click();
    await page.locator(".cl-contact", {hasText: "+49 40 5555"}).waitFor();
    await command(page, "people.favourite").click();
    await page.locator(".cl-contact-row .cl-contact-star").waitFor();
    await page.locator("input[type=search]").first().fill("");
    await command(page, "people.favourites").click();
    await page.locator(".cl-contact-list h1", {hasText: "Favourites"}).waitFor();
    await page.waitForFunction(() => document.querySelectorAll(".cl-contact-row[data-cl-contact]").length === 1);
    await screenshot("people-favourites");

    await command(page, "module.mail").click();
    const entry = page.locator(".cl-folder", {has: page.locator('[data-cl-command="mail.person.open"]')});
    await entry.locator(".cl-folder-open").click();
    await page.locator('[data-cl-command="mail.person.open"][aria-current="page"]').waitFor();
    await eventually(async () => assert.equal(await page.locator('.cl-folders [aria-current="page"]').count(), 1));
    await eventually(async () => assert.equal(await page.locator("input[type=search]").first().inputValue(), `from:${address}`));
    await screenshot("folder-people");
    await entry.hover();
    await command(page, "mail.person.menu").click();
    await command(page, "mail.person.remove").click();
    await entry.waitFor({state: "detached"});
    await page.locator("input[type=search]").first().fill("");
    await page.locator("input[type=search]").first().press("Escape");
    for (const contact of (await call(page, "POST", "contacts/query", {text: stamp})).items) await call(page, "DELETE", `contacts/${contact.contactId}`);
    await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
}

// Somebody new is found, changed, written to and forgotten.
async function checkPeople(page, screenshot) {
    const family = `Smoke${Date.now()}`;
    const person = page.locator(".cl-contact-row", {hasText: family});
    await command(page, "module.people").click();
    await command(page, "people.new").click();
    await page.locator(".cl-contact-form input").nth(0).fill("Ada");
    await page.locator(".cl-contact-form input").nth(1).fill(family);
    await page.locator('.cl-contact-form input[type="email"]').fill("ada@example.org");
    // A picture is made small by the browser before it is stored.
    const drawn = await page.evaluate(() => {
        const canvas = document.createElement("canvas");
        [canvas.width, canvas.height] = [600, 900];
        canvas.getContext("2d").fillRect(100, 100, 300, 500);
        return canvas.toDataURL("image/png").split(",")[1];
    });
    const [chooser] = await Promise.all([page.waitForEvent("filechooser"), command(page, "people.photo.choose").click()]);
    await chooser.setFiles([{name: "ada.png", mimeType: "image/png", buffer: Buffer.from(drawn, "base64")}]);
    await page.locator(".cl-form-photo img").waitFor();

    // It can be dropped on the form as well.
    await command(page, "people.photo.remove").click();
    await page.locator(".cl-form-photo img").waitFor({state: "detached"});
    assert.deepEqual(await dropFiles(page, ".cl-contact-form h2", [{name: "ada.png", type: "image/png", base64: drawn}]), {isTaken: true, isWelcome: true});
    await page.locator(".cl-form-photo img").waitFor();
    await command(page, "people.save").click();
    await page.locator('.cl-contact[aria-busy="false"] img.cl-avatar').waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-contact img.cl-avatar").evaluate(async image => { await image.decode(); return image.naturalWidth; }), 256));
    await person.waitFor();
    await page.locator(".cl-search input").click();
    await page.keyboard.type(family.toLowerCase());
    await eventually(async () => assert.equal(await page.inputValue(".cl-search input"), family.toLowerCase()));
    await person.click();
    await command(page, "people.edit").click();
    await page.locator(".cl-contact-form textarea").fill("Met at the harbour");
    await command(page, "people.web.add").click();
    await page.locator('.cl-contact-form input[inputmode="url"]').fill("not a page");
    await command(page, "people.save").click();
    await page.locator('.cl-contact-form input[inputmode="url"][aria-invalid="true"]').fill("www.example.org/ada");

    // Nothing that was typed is lost by going somewhere else.
    await command(page, "module.mail").click();
    await command(page, "dialog.cancel").click();
    await command(page, "people.save").click();
    await page.locator(".cl-contact", {hasText: "Met at the harbour"}).waitFor();
    await eventually(async () => assert.equal(await command(page, "people.web").getAttribute("href"), "https://www.example.org/ada"));
    await screenshot("people");
    await command(page, "people.write").click();
    await page.locator(".cl-compose .cl-chip", {hasText: family}).waitFor();
    await command(page, "compose.close").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
    await command(page, "module.people").click();
    await person.click();
    await command(page, "people.delete").click();
    await command(page, "dialog.confirm").click();
    await person.waitFor({state: "detached"});

    // A distribution list. Its members become contacts, and it gives a message everybody at once.
    const list = page.locator(".cl-contact-row", {hasText: `Crew ${family}`});
    await command(page, "people.newMore").click();
    await command(page, "people.newList").click();
    await page.locator(".cl-contact-form input").first().fill(`Crew ${family}`);
    await page.locator("#cl-members").fill(`Ben ${family} <ben@example.org>, cleo.${family.toLowerCase()}@example.org, `);
    await page.locator(".cl-contact-form .cl-chip").nth(1).waitFor();
    await screenshot("people-list");
    await command(page, "people.save").click();
    await list.waitFor();
    await page.locator('.cl-contact[aria-busy="false"] .cl-contact-members li').nth(1).waitFor();
    await command(page, "people.edit").click();
    await page.locator(".cl-contact-form .cl-chip", {hasText: "cleo."}).locator("button").click();
    await command(page, "people.save").click();
    await page.waitForFunction(() => document.querySelectorAll(".cl-contact-members li").length === 1);
    await page.fill(".cl-search input", family.toLowerCase());
    for (const name of [`Crew ${family}`, `Ben ${family}`, `cleo.${family.toLowerCase()}`]) {
        const one = page.locator(".cl-contact-row", {hasText: name}).first();
        await one.click();
        await page.locator('.cl-contact[aria-busy="false"]', {hasText: name}).waitFor();
        await command(page, "people.delete").click();
        await command(page, "dialog.confirm").click();
        await one.waitFor({state: "detached"});
    }

    await page.fill(".cl-search input", "");

    // An address book of one's own: made, renamed and deleted.
    const book = page.locator(".cl-folder", {hasText: `Club ${family}`});
    await command(page, "people.book.add").click();
    await command(page, "people.book.new").click();
    await page.locator(".cl-text-dialog input").fill(family);
    await command(page, "dialog.confirm").click();
    const made = page.locator(".cl-folder", {hasText: family});
    await made.waitFor();
    await made.locator('[data-cl-command="people.book.menu"]').click();
    await command(page, "people.book.rename").click();
    await page.locator(".cl-text-dialog input").fill(`Club ${family}`);
    await command(page, "dialog.confirm").click();
    await book.waitFor();

    // Contacts of a file, and the address book as one.
    await command(page, "people.book.add").click();
    await command(page, "people.import").click();
    await page.locator('.cl-import-dialog [data-cl-field="book"]').selectOption({label: `Club ${family}`});
    await page.locator('.cl-import-dialog input[type="file"]').setInputFiles({name: "phone.vcf", mimeType: "text/vcard",
        buffer: Buffer.from(`BEGIN:VCARD\r\nVERSION:2.1\r\nN;ENCODING=QUOTED-PRINTABLE:${family};J=C3=B6rg\r\nTEL;CELL:+49 1\r\nEND:VCARD\r\n`)});
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-import-result", {hasText: "One contact was added."}).waitFor();
    await screenshot("people-import");
    await command(page, "dialog.cancel").click();
    await page.locator(".cl-contact-row", {hasText: `Jörg ${family}`}).waitFor();

    // By first name and back.
    await command(page, "people.order").click();
    await command(page, "people.order.firstName").click();
    await page.locator(".cl-contact-row", {hasText: `Jörg ${family}`}).waitFor();
    await screenshot("people-order");
    await command(page, "people.order").click();
    await page.locator('[data-cl-command="people.order.firstName"][aria-checked="true"]').waitFor();
    await command(page, "people.order.lastName").click();
    await page.locator(".cl-contact-row", {hasText: `Jörg ${family}`}).waitFor();

    // Two more are dropped on that address book: a card, and a table as Outlook and Gmail write it.
    await book.waitFor();
    await dropFiles(page, `.cl-folder:has-text("Club ${family}")`, [{name: "Ina.vcf", type: "text/vcard", text: `BEGIN:VCARD\r\nVERSION:3.0\r\nUID:Ina-${family}\r\nN:${family};Ina;;;\r\nFN:Ina ${family}\r\nEND:VCARD\r\n`},
        {name: "contacts.csv", type: "text/csv", text: `First Name,Last Name,Mobile Phone\r\nKai,${family},+49 2\r\n`}]);
    await eventually(async () => assert.equal(await page.locator('.cl-import-dialog [data-cl-field="book"]').evaluate(field => field.selectedOptions[0].text), `Club ${family}`));
    await page.locator('.cl-import-dialog [data-cl-command="dialog.confirm"]:focus').click();
    await page.locator(".cl-import-result", {hasText: "2 contacts were added."}).waitFor();
    await command(page, "dialog.cancel").click();
    await page.locator(".cl-contact-row", {hasText: `Kai ${family}`}).waitFor();
    await book.locator('[data-cl-command="people.book.menu"]').click();
    const [saved] = await Promise.all([page.waitForEvent("download"), command(page, "people.book.export").click()]);
    assert.equal(saved.suggestedFilename(), `Club ${family}.vcf`);
    assert.match(require("node:fs").readFileSync(await saved.path(), "utf8"), /^BEGIN:VCARD\r\n[^]*Jörg[^]*END:VCARD\r\n$/);

    // New contacts can go there. While they do, it stays.
    const usual = page.locator(".cl-folder", {has: page.locator('[data-cl-book="personal"]')}).filter({hasNotText: family}).first();
    await book.locator('[data-cl-command="people.book.menu"]').click();
    await command(page, "people.book.default").click();
    await book.locator('[data-cl-command="people.book.menu"]').click();
    await page.locator('[data-cl-command="people.book.default"][aria-checked="true"]').waitFor();
    await eventually(async () => assert.equal(await command(page, "people.book.delete").count(), 0));
    await page.keyboard.press("Escape");
    await usual.locator('[data-cl-command="people.book.menu"]').click();
    await command(page, "people.book.default").click();

    await book.locator('[data-cl-command="people.book.menu"]').click();
    await command(page, "people.book.delete").click();
    await command(page, "dialog.confirm").click();
    await book.waitFor({state: "detached"});
    await command(page, "module.mail").click();
}

// Small things: a colour, times with am and pm, a search from the list below the field, a message in its own window, an event from a mail.
async function checkComfort(page, screenshot) {
    const focused = name => page.waitForFunction(name => document.activeElement.dataset.clCommand === name, name);
    await openSettings(page, "general", "appearance");
    const colour = () => command(page, "mail.new").evaluate(element => getComputedStyle(element).backgroundColor);
    const before = await colour();
    await page.locator('.cl-accents [data-cl-accent="purple"]').click();
    await page.locator('.cl-workspace[data-cl-accent="purple"]').waitFor();
    await eventually(async () => assert.notEqual(await colour(), before));
    await page.keyboard.press("Escape");
    await openSettings(page, "general", "language");
    await page.selectOption("select[name=timeFormat]", "12h");
    await page.locator(".cl-row time", {hasText: /\d [ap]m$/i}).first().waitFor();
    await page.keyboard.press("Escape");
    await page.locator(".cl-settings-screen").waitFor({state: "detached"});

    const field = page.locator(".cl-search input");
    await field.click();
    await page.locator(".cl-search-box .cl-suggestion", {hasText: "has:attachment"}).click();
    await page.waitForFunction(() => document.querySelector(".cl-search input").value === "has:attachment");
    await row(page, "This week on the coast").waitFor({state: "detached"});
    await field.fill("");
    await row(page, "This week on the coast").waitFor();
    await eventually(async () => assert.match(await page.locator(".cl-search-box .cl-suggestion").first().innerText(), /has:attachment/));
    await screenshot("search");
    await page.keyboard.press("Escape");

    const opened = page.context().waitForEvent("page");
    // At the end of the row, where the message appears between the two clicks.
    const wide = await row(page, "This week on the coast").boundingBox();
    await page.mouse.dblclick(wide.x + wide.width - 260, wide.y + 14);
    const other = await opened;
    await other.locator(".cl-message-page .cl-card iframe").waitFor();
    assert.match(other.url(), /\/mail\/message\//);
    await other.close();

    // The card of the sender leads to everything they have written.
    await command(page, "mail.person").click();
    await command(page, "mail.person.contact").waitFor();
    await screenshot("person");
    await command(page, "mail.person.messages").click();
    await page.waitForFunction(() => document.querySelector(".cl-search input").value.startsWith("from:"));
    await row(page, "Harbour project").waitFor({state: "detached"});
    await field.fill("");
    await field.press("Escape");
    await row(page, "Harbour project").waitFor();
    await row(page, "This week on the coast").click();

    // A menu gets the focus, is used with keys and gives the focus back.
    await command(page, "mail.message.more").click();
    await focused("mail.message.unread");
    await page.keyboard.press("End");
    await focused("mail.message.save");
    await page.keyboard.press("Escape");
    await focused("mail.message.more");
    await command(page, "mail.message.more").click();
    await command(page, "mail.message.event").click();
    await page.locator(".cl-event-form").waitFor();
    await eventually(async () => assert.equal(await page.locator(".cl-form-title").inputValue(), "This week on the coast"));
    await screenshot("event-from-mail");
    await command(page, "calendar.event.closeForm").click();
    await command(page, "dialog.confirm").click();
    await page.locator(".cl-event-form").waitFor({state: "detached"});
    await page.goto(`${base}mail`);
    await row(page, "Harbour project").waitFor();

    // A table: Tab goes from cell to cell and makes a row at the end.
    await command(page, "mail.new").click();
    const text = page.frameLocator(".cl-editor-frame").locator("body");
    await text.click();
    await command(page, "compose.insertTable").click();
    await command(page, "compose.insertTable.size").click();
    await text.locator("table").waitFor();
    for (const word of ["a", "b", "c", "d", "e"]) {
        await page.keyboard.type(word);
        await page.keyboard.press("Tab");
    }
    await eventually(async () => assert.deepEqual(await text.locator("td").allInnerTexts().then(all => all.map(cell => cell.trim())), ["a", "b", "c", "d", "e", ""]));

    // The caret says which row and which column. One step back brings everything back.
    const cells = () => text.locator("td").allInnerTexts().then(all => all.map(cell => cell.trim()).join());
    const change = async (name, expected) => {
        await command(page, "compose.insertTable").click();
        await command(page, `compose.table.${name}`).click();
        await eventually(async () => assert.equal(await cells(), expected));
    };
    await text.locator("td", {hasText: "c"}).click();
    await page.locator('[data-cl-command="compose.insertTable"][aria-label="Change table"]').waitFor();
    await change("columnBefore", ",a,b,,c,d,,e,");
    await change("deleteRow", ",a,b,,e,");
    await page.keyboard.press("ControlOrMeta+z");
    await eventually(async () => assert.equal(await cells(), ",a,b,,c,d,,e,"));
    await command(page, "compose.discard").click();
    if (await command(page, "dialog.confirm").isVisible()) await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
}

// The text as HTML, in a message and in a signature. What cannot be sent is named, and nothing else is lost on the way.
async function checkHtml(page, engine, screenshot) {
    const text = page.frameLocator(".cl-editor-frame").locator("body"), field = page.locator('.cl-editor [data-cl-field="html"]'), note = page.locator(".cl-editor-note");
    const show = async () => {
        await command(page, "compose.html").click();
        await field.waitFor();
        await page.locator('[data-cl-command="compose.html"][aria-pressed="true"]').waitFor();
    };
    const hide = async () => {
        await command(page, "compose.html").click();
        await text.waitFor();
        await page.locator('[data-cl-command="compose.html"][aria-pressed="false"]').waitFor();
    };

    // No test asks the Internet. The browser must not ask there either, but only cowlook.
    const logo = "https://example.org/logo.png", relay = "**/api/v1/images/remote/*";
    await page.route(relay, route => route.fulfill({contentType: "image/svg+xml", body: '<svg xmlns="http://www.w3.org/2000/svg" width="40" height="30"/>'}));
    const seesLogo = () => eventually(async () => assert.equal(await text.locator('img[alt="Logo"]').evaluate(image => image.naturalWidth), 40));

    // A signature first. Rules nobody could make with the buttons stay in it.
    const name = `HTML ${engine} ${Date.now()}`, entry = page.locator(`[data-cl-text="${name}"]`);
    await openSettings(page, "mail", "compose");
    await command(page, "settings.signature.new").click();
    await page.locator('[data-cl-field="name"]:focus').waitFor();
    await page.keyboard.type(name);
    await text.waitFor();
    const [chooser] = await Promise.all([page.waitForEvent("filechooser"), command(page, "settings.signature.picture").click()]);
    await chooser.setFiles({name: "portrait.png", mimeType: "image/png", buffer: Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==", "base64")});
    const seesPortrait = () => eventually(async () => assert.equal(await text.locator('img[alt="portrait.png"]').evaluate(image => image.naturalWidth), 1));
    await seesPortrait();
    await show();
    const portrait = /<img[^>]+\/images\/signatures\/[^>]+>/.exec(await field.inputValue())[0];
    await field.fill('<table style="border-collapse: collapse;"><tr><td style="border-left: 3px solid #1f5fbf; padding-left: 10px;"><b>Alice</b><br>Harbour office</td></tr></table>'
        + `<img src="${logo}" alt="Logo">${portrait}`);
    await screenshot("signature-html");
    await hide();
    await seesLogo();
    await seesPortrait();
    await command(page, "settings.signature.save").click();
    await entry.waitFor();
    const signature = (await call(page, "GET", "senders")).signatures.find(other => other.name === name);
    assert.match(signature.html, /<td style="[^"]*border-left[^"]*"><b>Alice<\/b><br>Harbour office<\/td>/);
    assert.ok(signature.html.includes(`src="${logo}"`), "The signature has lost the address of its picture.");
    await command(page, "settings.close").click();

    await command(page, "mail.new").click();
    await text.click();
    await page.keyboard.type("First words");
    await show();
    await page.locator(".cl-editor-frame").waitFor({state: "hidden"});
    assert.match(await field.inputValue(), /First words/, "What was typed a moment ago is missing in the HTML.");
    assert.equal(await field.evaluate(area => document.activeElement === area), true, "The keys do not go into the HTML.");
    assert.equal(await command(page, "compose.format.bold").isDisabled(), true);

    // Rules of a style block go into the elements. Scripts are named while somebody writes, and again when they are gone.
    const layout = '<table><tbody><tr><td style="padding: 4px;">One</td><td>Two <b>bold</b> <i>words</i></td></tr></tbody></table>';
    await field.fill(`<style>.note { color: #cc0000 }</style><div class="note" onclick="go()">Red words</div>${layout}<pre>  two\n    lines</pre>`
        + '<div><div style="display: inline-block;">Left</div><div style="display: inline-block;">Right</div></div><p>End <img src="https://example.org/logo.png" alt="Logo"></p><script>go()</scr' + "ipt>");
    await eventually(async () => assert.match(await note.innerText(), /<script>/));
    assert.match(await note.innerText(), /onclick/);
    await checkAccessibility(page, "compose-html");
    await screenshot("compose-html");
    await hide();
    assert.match(await note.innerText(), /<script>/);
    await command(page, "compose.html.note").click();
    await note.waitFor({state: "detached"});
    assert.equal(await text.getByText("Red words").evaluate(line => getComputedStyle(line).color), "rgb(204, 0, 0)");
    assert.equal(await text.locator("script, style, [onclick]").count(), 0);
    assert.equal(await text.locator("pre").innerText(), "  two\n    lines");
    await seesLogo();

    // Blocks have lines of their own, and what stands beside each other stays like that. Once more changes nothing.
    await show();
    const first = await field.inputValue();
    assert.match(first, /\n {6}<td>Two <b>bold<\/b> <i>words<\/i><\/td>\n/);
    assert.match(first, /Left<\/div><div [^>]+>Right/);
    assert.ok(first.includes(`src="${logo}"`), "The message has lost the address of its picture.");
    assert.match(first, /<pre>  two\n    lines<\/pre>/);
    await field.fill(`${first}\n<p>Last</p>`);
    await hide();
    await show();
    assert.equal(await field.inputValue(), `${first}\n<p>Last</p>`);

    // Another signature takes its place there as well.
    await command(page, "compose.insertSignature").click();
    await page.locator('.cl-menu-list [data-cl-command="compose.signature.use"]', {hasText: name}).click();
    await eventually(async () => assert.match(await field.inputValue(), /<div class="cowlook-signature">[^]*Harbour office/));
    await field.press("ControlOrMeta+End");
    await field.pressSequentially("<p onclick>More</p>");
    const written = await field.inputValue();

    // The server keeps what can be sent. The message comes back from its tab as it was left.
    const draft = await page.locator("[data-cl-draft]").getAttribute("data-cl-draft");
    await row(page, "Harbour project").click();
    await field.waitFor({state: "detached"});
    await eventually(async () => assert.match((await call(page, "GET", `drafts/${draft}`)).html, /<p>More<\/p>/));
    await page.locator(".cl-compose-tabs button").last().click();
    await field.waitFor();
    assert.equal(await field.inputValue(), written);
    assert.match((await call(page, "GET", `drafts/${draft}`)).html, new RegExp(`<img[^>]+/images/drafts/${draft}/`), "The message has no copy of the picture in its signature.");
    await page.locator('[data-cl-command="compose.html"][aria-pressed="true"]').waitFor();
    await hide();
    await text.getByText("More").waitFor();
    await seesPortrait();

    // Whoever goes on to another message at once has lost the last words before.
    await text.getByText("More").click();
    await page.keyboard.press("End");
    await page.keyboard.type(" and more");
    await row(page, "Harbour project").click();
    await field.waitFor({state: "detached"});
    await eventually(async () => assert.match((await call(page, "GET", `drafts/${draft}`)).html, /More and more/));
    await page.locator(".cl-compose-tabs button").last().click();
    await text.getByText("More and more").waitFor();
    await eventually(async () => assert.equal(await command(page, "compose.format.bold").isEnabled(), true));
    await command(page, "compose.discard").click();
    if (await command(page, "dialog.confirm").isVisible()) await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});

    // Nobody needs the signature any more.
    await openSettings(page, "mail", "compose");
    await entry.locator('[data-cl-command="settings.signature.delete"]').click();
    await command(page, "dialog.confirm").click();
    await entry.waitFor({state: "detached"});
    await page.unroute(relay);
}

// A picture in the text: not wider than a recipient's window, smaller by menu and by its corner, with words for those who do not see it.
async function checkPictures(page, screenshot) {
    const text = page.frameLocator(".cl-editor-frame").locator("body"), picture = text.locator("img"), menu = command(page, "compose.changePicture");
    const width = async expected => eventually(async () => assert.equal(await picture.getAttribute("width"), expected));
    const choose = async name => {
        await menu.click();
        await command(page, `compose.picture.${name}`).click();
    };
    const drawn = await page.evaluate(() => {
        const canvas = Object.assign(document.createElement("canvas"), {width: 1000, height: 500}), pen = canvas.getContext("2d");
        pen.fillStyle = "#1f5fbf";
        pen.fillRect(0, 0, 1000, 500);
        return canvas.toDataURL("image/png").split(",")[1];
    });
    await command(page, "mail.new").click();
    await text.click();
    await page.keyboard.type("Look: ");
    const [chooser] = await Promise.all([page.waitForEvent("filechooser"), command(page, "compose.insertPicture").click()]);
    await chooser.setFiles({name: "sea.png", mimeType: "image/png", buffer: Buffer.from(drawn, "base64")});
    await width("640");
    assert.equal(await menu.count(), 0);
    await picture.click();
    await menu.waitFor();
    await page.locator(".cl-picture-layer").waitFor({state: "attached"});
    await screenshot("compose-picture");
    await choose("medium");
    await width("320");
    await page.keyboard.press("ControlOrMeta+z");
    await width("640");

    // Beside the picture, Shift and an arrow choose it as well.
    await text.click({position: {x: 5, y: 400}});
    await page.keyboard.press("ControlOrMeta+End");
    await eventually(async () => assert.equal(await menu.count(), 0));
    await page.keyboard.press("Shift+ArrowLeft");
    await choose("small");
    await width("160");
    await choose("text");
    await page.locator('[role="dialog"] input').fill("The sea in the morning");
    await command(page, "dialog.confirm").click();
    await eventually(async () => assert.equal(await picture.getAttribute("alt"), "The sea in the morning"));

    // The corner follows the pointer, and the height follows the width.
    const box = await page.locator(".cl-picture-layer span").boundingBox();
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    await page.mouse.down();
    await page.mouse.move(box.x + box.width / 2 + 90, box.y + 20, {steps: 5});
    await page.mouse.up();
    await width("250");
    const {width: wide, height: high} = await picture.boundingBox();
    assert.ok(Math.abs(wide / high - 2) < .05, `The picture is ${wide} by ${high}.`);
    const draft = await page.locator("[data-cl-draft]").getAttribute("data-cl-draft");
    await eventually(async () => assert.match((await call(page, "GET", `drafts/${draft}`)).html, /<img (?=[^>]*width="250")(?=[^>]*alt="The sea in the morning")/));
    await choose("remove");
    await eventually(async () => assert.equal(await picture.count(), 0));
    await page.locator(".cl-picture-layer").waitFor({state: "detached"});
    assert.match(await text.innerText(), /Look:/);
    await command(page, "compose.discard").click();
    if (await command(page, "dialog.confirm").isVisible()) await command(page, "dialog.confirm").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
}

// Dark, German, compact, and on a phone. No page is wider than the screen.
// Keys for signed and encrypted mail: made, locked, unlocked, saved and deleted. A message to oneself leaves encrypted and signed and comes back.
// For a message somebody has changed the answer of the server gets the protection of one.
async function checkKeys(page, screenshot) {
    const openKeys = async () => {
        await command(page, "settings.open").click();
        await page.locator('[data-cl-category="mail"]').click();
        await page.locator('[data-cl-page="keys"]').click();
        await command(page, "settings.key.create").waitFor();
    };
    const fill = (name, value) => page.locator(`.cl-key-form [data-cl-field="${name}"]`).fill(value);
    const removeSealed = async () => {
        for (const folder of (await call(page, "GET", "folders")).items.filter(item => ["inbox", "sent"].includes(item.role))) {
            const {items} = await call(page, "POST", "messages/query", {scope: {folderIds: [folder.id]}, limit: 50});
            const messageIds = items.map(item => item.message).filter(message => message.subject === "[...]" && message.from?.address === "alice@example.test").map(message => message.id);
            if (messageIds.length > 0) await call(page, "POST", "messages/batch", {target: {messageIds, sourceFolderId: folder.id}, action: {type: "delete", isPermanent: true}});
        }
    };
    for (const {id} of (await call(page, "GET", "keys")).items) await call(page, "DELETE", `keys/${id}`);
    await removeSealed();
    await openKeys();
    await command(page, "settings.key.create").click();
    await fill("name", "Smoke Größe");
    await fill("passphrase", "correct horse");
    await fill("passphraseAgain", "correct hors");
    await command(page, "settings.key.save").click();
    await page.locator('.cl-key-form [role="alert"]').waitFor();
    await screenshot("key-form");
    await fill("passphraseAgain", "correct horse");
    await command(page, "settings.key.save").click();
    const key = page.locator(".cl-key", {hasText: "Smoke Größe"});
    await key.waitFor();
    await eventually(async () => assert.match(await key.innerText(), /OpenPGP · Ed25519/));

    // Everybody may find it by the address.
    const isPublished = key.locator('[data-cl-field="isPublished"]');
    await eventually(async () => assert.ok(!await isPublished.isChecked(), "nothing is published without having asked"));
    await isPublished.check();
    for (let attempt = 0; attempt < 40 && !(await call(page, "GET", "keys")).items.some(item => item.isPublished); attempt++) await page.waitForTimeout(100);
    assert.ok((await call(page, "GET", "keys")).items.some(item => item.isPublished), "the key is published");
    await command(page, "settings.key.lock").click();
    await command(page, "settings.key.unlock").click();
    await fill("passphrase", "correct horse");
    await command(page, "settings.key.save").click();
    await command(page, "settings.key.lock").waitFor();
    await command(page, "settings.key.export").click();
    await fill("passphrase", "correct horse");
    const [file] = await Promise.all([page.waitForEvent("download"), command(page, "settings.key.save").click()]);
    assert.equal(file.suggestedFilename(), "alice@example.test.asc");
    await screenshot("keys");
    await command(page, "settings.key.lock").click();
    await command(page, "settings.key.unlock").waitFor();
    await command(page, "settings.close").click();

    const subject = `Smoke sealed ${Date.now()}`;
    const form = page.locator(".cl-compose");
    await command(page, "mail.new").click();
    await form.getByRole("combobox", {name: "To", exact: true}).fill("nobody@example.org");
    await page.keyboard.press("Enter");
    await page.locator("#cl-subject").fill(subject);
    await page.frameLocator(".cl-editor-frame").locator("body").click();
    await page.keyboard.type("Nobody else reads this.");
    await command(page, "compose.encrypt").click();
    await form.locator('[data-cl-protection="missing"]', {hasText: "nobody@example.org"}).waitFor();
    await eventually(async () => assert.ok(await command(page, "compose.send").isDisabled(), "nothing leaves while a key is missing"));
    await screenshot("sealed-missing");
    await form.locator(".cl-chip", {hasText: "nobody@example.org"}).focus();
    await page.keyboard.press("Delete");
    await form.getByRole("combobox", {name: "To", exact: true}).fill("alice@example.test");
    await page.keyboard.press("Enter");
    await command(page, "compose.sign").click();
    await form.locator('[data-cl-protection="ready"]', {hasText: "encrypted and signed"}).waitFor();
    await screenshot("sealed-ready");
    await command(page, "compose.send").click();
    await page.locator(".cl-text-dialog input").fill("correct horse");
    await screenshot("sealed-passphrase");
    await command(page, "dialog.confirm").click();
    await form.waitFor({state: "detached"});

    // Nobody else can read the subject. It is known here as soon as the message is open.
    await row(page, "[...]").first().waitFor({timeout: 40_000});
    await row(page, "[...]").first().click();
    await page.locator('.cl-card [data-cl-protection="opened"]', {hasText: "hidden"}).waitFor();
    await page.locator('[data-cl-signature="confirmed"]').waitFor();
    await page.locator(".cl-subject-line h2", {hasText: subject}).waitFor();
    await row(page, subject).waitFor();
    await eventually(async () => assert.equal(await row(page, subject).getByText("Has attachments").count(), 0));
    await eventually(async () => assert.equal(await page.frameLocator(".cl-card iframe").first().locator("body").getByText(`Subject: ${subject}`).count(), 0));
    await screenshot("sealed-opened");
    await command(page, "mail.close").click();

    // Everybody in Bcc gets a copy of their own.
    await command(page, "mail.new").click();
    await command(page, "compose.showBcc").click();
    await form.getByRole("combobox", {name: "Bcc", exact: true}).fill("alice@example.test");
    await page.keyboard.press("Enter");
    await command(page, "compose.encrypt").click();
    await form.locator('[data-cl-protection="ready"]', {hasText: "a copy of their own"}).waitFor();
    await screenshot("sealed-hidden");
    await command(page, "compose.discard").click();
    if (await command(page, "dialog.confirm").isVisible()) await command(page, "dialog.confirm").click();
    await form.waitFor({state: "detached"});
    await removeSealed();
    await row(page, "[...]").waitFor({state: "detached"});
    await row(page, subject).waitFor({state: "detached"});

    await page.evaluate(() => {
        const original = window.fetch;
        window.endKeys = () => window.fetch = original;
        window.protection = "locked";
        window.fetch = async (address, options) => {
            const path = new URL(address.url ?? address, location.href).pathname;
            if (path.endsWith("/actions/unlock")) window.protection = "opened";
            const response = await original(address, options);
            if (!path.endsWith("/body")) return response;
            const body = await response.json();
            const isLocked = window.protection === "locked";
            const ids = (await (await original("api/v1/keys", options)).json()).items.map(item => item.id);
            body.info.protection = {kind: "openpgp", encryption: window.protection, keyIds: isLocked ? ids : [], subject: isLocked ? null : "The quay",
                signatures: isLocked ? [] : [{verdict: "altered", name: "Dana Okafor", address: "dana@example.org", fingerprint: "0123456789ABCDEF"}]};
            return new Response(JSON.stringify(body), {status: 200, headers: response.headers});
        };
    });
    await row(page, "Lunch on Friday?").click();
    await page.locator('[data-cl-protection="locked"]').waitFor();
    await screenshot("message-locked");
    await page.locator('[data-cl-protection] [data-cl-field="passphrase"]').fill("correct horse");
    await page.keyboard.press("Enter");
    await page.locator('[data-cl-protection="opened"]', {hasText: "hidden"}).waitFor();
    await page.locator(".cl-subject-line h2", {hasText: "The quay"}).waitFor();
    await page.locator('[data-cl-signature="altered"]').waitFor();
    await screenshot("message-altered");
    await page.evaluate(() => window.endKeys());
    await command(page, "mail.close").click();
    await openKeys();
    await command(page, "settings.key.delete").click();
    await command(page, "dialog.confirm").click();
    await key.waitFor({state: "detached"});
    await command(page, "settings.close").click();
    await page.reload();
    await page.locator(".cl-row:not(.cl-placeholder)").first().waitFor();
}

async function checkAppearance(page, screenshot) {
    await call(page, "PATCH", "settings", {appearance: {theme: "dark"}, general: {language: "de"}, mail: {list: {density: "compact"}}});
    await page.reload();
    await page.locator('.cl-workspace[lang="de"][data-cl-theme="dark"][data-cl-density="compact"] .cl-row').first().waitFor();
    await screenshot("dark");

    // A message on white, in the dark. The switch is in the menu and stays.
    const isDark = () => page.locator(".cl-card iframe").first().evaluate(frame => frame.style.colorScheme);
    await row(page, "Lunch on Friday?").click();
    await page.locator('.cl-card iframe[style*="block-size"]').first().waitFor();
    await eventually(async () => assert.equal(await isDark(), "dark"));
    await command(page, "view.menu").click();
    await command(page, "view.lightReadingPane").click();
    await page.locator('.cl-card iframe.cl-light-card[style*="block-size"]').first().waitFor();
    await eventually(async () => assert.equal(await isDark(), "light"));
    await screenshot("dark-with-light-pane");
    await page.keyboard.press("Escape");
    await page.setViewportSize({width: 360, height: 780});
    const width = () => page.evaluate(() => document.documentElement.scrollWidth);
    await eventually(async () => assert.equal(await width(), 360));
    await screenshot("phone");
    await row(page, "Harbour project").click();
    await command(page, "mail.back").waitFor();
    await eventually(async () => assert.equal(await width(), 360));
    await screenshot("phone-read");
    await command(page, "mail.back").click();
    await command(page, "view.toggleFolderPane").click();
    await page.locator('.cl-drawer [data-cl-role="archive"]').click();
    await row(page, "Minutes of the December meeting").waitFor();
    await command(page, "mail.new").click();
    await page.locator(".cl-compose").waitFor();
    await eventually(async () => assert.equal(await width(), 360));
    await screenshot("phone-write");
    await command(page, "compose.close").click();
    await page.locator(".cl-compose").waitFor({state: "detached"});
}

// What follows a click takes a moment longer on a slow machine. So a check that reads the page is repeated until it is right, or time is over.
async function eventually(check) {
    for (const end = Date.now() + 10000; ;) {
        try {
            return await check();
        } catch (error) {
            if (!(error instanceof assert.AssertionError) || Date.now() > end) throw error;
            await new Promise(done => setTimeout(done, 100));
        }
    }
}

// Escape goes to what has the focus, and a panel that has just opened gets it a moment later.
async function escapeFrom(page, selector) {
    await page.waitForFunction(selector => document.activeElement?.closest(selector), selector);
    await page.keyboard.press("Escape");
}

async function run(engine) {
    // The full browser instead of the one that only draws pages: that refuses every notice.
    const browser = await playwright[engine].launch(engine === "chromium" ? {channel: "chromium"} : {});
    const page = await browser.newPage({viewport: {width: 1440, height: 920}, locale: "en-GB"});
    page.setDefaultTimeout(30000);
    const errors = [];
    await page.addInitScript(() => document.addEventListener("securitypolicyviolation", event =>
        console.error(JSON.stringify({page: location.pathname, directive: event.effectiveDirective, blocked: event.blockedURI, source: event.sourceFile, line: event.lineNumber}))));
    let step = "sign in";

    // The server answers one person 600 times a minute, which is plenty for somebody who also looks at what comes. This one has to rest.
    const asked = [];
    page.context().on("request", request => request.url().includes("/api/") && asked.push(Date.now()));
    const rest = async () => { while (asked.filter(time => time > Date.now() - 60000).length > 300) await page.waitForTimeout(500); };
    const report = text => errors.push(`${step}: ${text}`);
    page.on("pageerror", error => report(error.stack || error.message));
    page.on("console", message => message.type() === "error" && report(message.text()));
    page.on("response", response => response.status() >= 400 && report(`${response.status()} ${response.url()}`));
    const screenshot = async name => {
        await page.screenshot({path: `out/${engine}-${name}.png`, caret: "initial"});
        if (name !== "failed") await checkAccessibility(page, name);
    };
    try {
        await page.goto(base);
        await page.waitForURL("**/login");
        await page.fill("[name=address]", address);
        await page.fill("[name=password]", password);
        const started = Date.now();
        await page.keyboard.press("Enter");
        await page.locator(".cl-row:not(.cl-placeholder), .cl-day").first().waitFor({timeout: 30000});
        if (page.url().endsWith("/calendar")) {
            // A journey that was interrupted has left another first page behind.
            await call(page, "PATCH", "settings", {general: null});
            await page.goto(`${base}mail`);
        }

        await row(page, "Harbour project").waitFor({timeout: 30000});
        console.log(engine, "mail loaded in", Date.now() - started, "ms");
        const reset = async () => {
            await call(page, "PATCH", "settings", {appearance: null, general: null, mail: null, calendar: null, viewState: null});
            await page.reload();
            await row(page, "Harbour project").waitFor();
        };
        await reset();
        await screenshot("desktop");
        const steps = {
            organising: () => checkOrganising(page, screenshot), sharing: () => checkSharing(page, screenshot), reading: () => checkReading(page, screenshot), rules: () => checkRules(page, screenshot), sogo: () => checkSogo(page, screenshot), "spam filter": () => checkProtection(page, screenshot), "old mailbox": () => checkMailFetch(page, screenshot), "temporary addresses": () => checkTemporaryAddresses(page, screenshot), quarantine: () => checkQuarantine(page, screenshot), "quick steps": () => checkQuickSteps(page, screenshot), highlights: () => checkHighlights(page, screenshot), actions: () => checkActions(page, screenshot), templates: () => checkTemplates(page, screenshot), filing: () => checkFiling(page, screenshot), arriving: () => checkArriving(page, screenshot), colour: () => checkColour(page, screenshot), search: () => checkSearch(page, screenshot), "search places": () => checkSearchPlaces(page, screenshot), "as new": () => checkAsNew(page, screenshot),
            writing: () => checkWriting(page, engine, screenshot), frame: () => checkFrame(page, engine, screenshot), calendar: () => checkCalendar(page, engine, screenshot),
            help: () => checkHelp(page, screenshot), "usual ways": () => checkUsualWays(page, screenshot), "gmail keys": () => checkGmailKeys(page, screenshot), "file names": () => checkFileNames(page, screenshot), "calendar hours": () => checkCalendarHours(page, screenshot), "calendar habits": () => checkCalendarHabits(page, screenshot), "split view": () => checkSplitView(page, screenshot), "calendar sources": () => checkCalendarSources(page, screenshot), "event extras": () => checkEventExtras(page, engine, screenshot), publishing: () => checkPublishing(page, engine, screenshot), composing: () => checkComposing(page, engine, screenshot), html: () => checkHtml(page, engine, screenshot), pictures: () => checkPictures(page, screenshot), "folder look": () => checkFolderLook(page, engine, screenshot), "clean-up": () => checkCleanUp(page, engine, screenshot), dmarc: () => checkDmarc(page, engine, screenshot), comforts: () => checkComforts(page, engine, screenshot), agenda: () => checkAgenda(page, engine, screenshot), tasks: () => checkTasks(page, screenshot), "list sharing": () => checkListSharing(page, screenshot), "other mailbox": () => checkOtherMailbox(page, screenshot),
            flagged: () => checkFlagged(page, screenshot), "first words": () => checkFirstWords(page), "attached files": () => checkAttachedFiles(page, engine, screenshot), "mail links": () => checkMailLinks(page, engine, screenshot), notices: () => checkNotices(page, engine, screenshot),
            "favourite people": () => checkFavouritePeople(page, engine, screenshot), people: () => checkPeople(page, screenshot), comfort: () => checkComfort(page, screenshot),
            "view settings": () => checkViewSettings(page, screenshot), keys: () => checkKeys(page, screenshot), appearance: () => checkAppearance(page, screenshot)
        };
        const wanted = process.env.STEPS?.split(",");
        for (const [name, check] of Object.entries(steps).filter(([name]) => !wanted || wanted.includes(name))) {
            step = name;
            await rest();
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
        // GitHub shows this on the page of the run, where nobody has to sign in.
        if (process.env.GITHUB_ACTIONS) console.log(`::error title=${engine} failed at ${step}::${`${error.stack || error}\n${errors.join("\n")}`.slice(0, 1500).replaceAll("%", "%25").replaceAll("\r", "").replaceAll("\n", "%0A")}`);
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
