const playwright = require("playwright-core");
const assert = require("node:assert/strict");

const command = (page, name) => page.locator(`[data-cl-command="${name}"]:visible`).first();

async function run(engine) {
    const browser = await playwright[engine].launch();
    const page = await browser.newPage({viewport: {width: 1440, height: 920}, locale: "en-GB"});
    page.setDefaultTimeout(12000);
    const errors = [];
    await page.addInitScript(() => document.addEventListener("securitypolicyviolation", event => {
        console.error(JSON.stringify({document: location.pathname, directive: event.effectiveDirective,
            blocked: event.blockedURI, line: event.lineNumber, sample: event.sample, source: event.sourceFile,
            styles: Array.from(document.querySelectorAll("style"), el => el.textContent.slice(0, 100))}));
    }));
    page.on("pageerror", error => errors.push(error.message));
    page.on("console", msg => {
        if (msg.type() === "error") errors.push(msg.text());
    });
    page.on("response", response => {
        if (!response.ok() && response.status() >= 400)
            errors.push(`${response.status()} ${response.url()}`);
    });
    const screenshot = name => page.screenshot({path: `out/${engine}-${name}.png`, caret: "initial"});
    const choose = async (index, value) => {
        const field = page.locator("select").nth(index);
        await field.selectOption(value);
        await page.waitForFunction(([i, v]) => {
            const input = document.querySelectorAll("select")[i];
            return input && input.value === v && !input.disabled;
        }, [index, value]);
    };
    try {
        await page.goto("http://localhost:5000/");
        await page.waitForURL("**/login");
        if (engine !== "webkit") await screenshot("login");
        await page.locator("form button").focus();
        const started = Date.now();
        await page.keyboard.press("Enter");
        await page.locator(".cl-row").first().waitFor();
        console.log(engine, "mail loaded in", Date.now()-started, "ms");
        const count = await page.locator(".cl-row").count();
        assert.ok(count >= 8);
        await page.locator(".cl-row").nth(0).locator("input[type=checkbox]").check();
        await page.locator(".cl-row").nth(1).locator("input[type=checkbox]").check();
        await page.locator('[data-cl-command="mail.bulkArchive"]').waitFor();
        assert.equal(await page.locator(".cl-selection-count").innerText(), "2 selected");
        await page.locator('[data-cl-command="mail.clearSelection"]').click();
        await page.locator('[data-cl-command="mail.bulkArchive"]').waitFor({state: "detached"});
        await page.locator(".cl-row").first().locator("input[type=checkbox]").check();
        assert.equal(await page.locator(".cl-row").first().locator("input[type=checkbox]").isChecked(), true);
        await page.locator('[data-cl-command="mail.clearSelection"]').click();
        await page.locator(".cl-row").first().click();
        await command(page, "mail.pin").click();
        await command(page, "mail.undo").waitFor();
        await command(page, "mail.undo").click();
        await command(page, "mail.undo").waitFor({state: "detached"});
        await screenshot("desktop");
        // Hold a request, then return a malformed body to exercise the recoverable error path.
        let release;
        const pending = new Promise(resolve => { release = resolve; });
        await page.route("**/api/v1/development/messages/query", async route => {
            await pending;
            await route.fulfill({contentType: "application/json", body: "{"});
        }, {times: 1});
        const search = page.locator("input[type=search]");
        await search.fill("coastal");
        await page.locator('.cl-list[aria-busy="true"] .cl-rows [role=status]').waitFor();
        assert.equal(await page.locator(".cl-row").count(), 0);
        release();
        await command(page, "mail.retry").click();
        await page.waitForFunction(() => document.querySelectorAll(".cl-row").length === 1);
        assert.equal(await search.inputValue(), "coastal");
        await search.fill("");
        await page.waitForFunction(n => document.querySelectorAll(".cl-row").length === n, count);
        const unreadCount = await page.locator(".cl-row.cl-unread").count();
        await page.locator(".cl-filters button").nth(1).click();
        await page.waitForFunction(n => document.querySelectorAll(".cl-row").length === n, unreadCount);
        await search.fill("coastal");
        await page.waitForFunction(() => document.querySelectorAll(".cl-row").length === 1);
        await page.locator(".cl-row").first().click();
        await command(page, "mail.reply").click();
        assert.equal(await page.locator("input[type=email]").nth(1).inputValue(), "nora@atelier.example");
        await page.locator("textarea").fill("A fictional reply.");
        await command(page, "compose.preview").click();
        await page.locator("article.cl-preview").waitFor();
        await screenshot("reply");
        await page.keyboard.press("Escape");
        await command(page, "mail.markRead").click();
        await page.waitForFunction(() => document.querySelectorAll(".cl-row").length === 0);
        // Restore the fictional fixture so each browser engine starts with the same unread state.
        await page.locator(".cl-filters button").nth(0).click();
        await page.waitForFunction(() => document.querySelectorAll(".cl-row").length === 1);
        await page.locator(".cl-row").first().click();
        await command(page, "mail.markRead").click();
        await page.waitForFunction(() => document.querySelector(".cl-row[aria-current]")?.classList.contains("cl-unread"));
        await command(page, "settings.open").click();
        await page.locator('[data-cl-category="general"]').click();
        await page.locator('[data-cl-page="appearance"]').click();
        await page.locator('label.cl-settings-card:has(input[name="theme"][value="dark"])').click();
        await page.locator('[data-cl-category="mail"]').click();
        await page.locator('[data-cl-page="list"]').click();
        await page.locator('label.cl-settings-card:has(input[name="density"][value="compact"])').click();
        await page.locator('[data-cl-category="general"]').click();
        await page.locator('[data-cl-page="language"]').click();
        await choose(0, "de");
        await page.locator('[lang="de"].cl-workspace[data-cl-theme="dark"][data-cl-density="compact"]').waitFor();
        await page.reload();
        await page.locator('.cl-workspace[lang="de"][data-cl-theme="dark"][data-cl-density="compact"] .cl-row').first().waitFor();
        await screenshot("dark");
        await page.setViewportSize({width:360, height:780});
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 360);
        await screenshot("phone");
        await page.locator(".cl-row").nth(1).click();
        await command(page, "mail.back").waitFor();
        await screenshot("phone-read");
        await command(page, "mail.back").click();
        await command(page, "view.toggleFolderPane").click();
        await page.locator(".cl-drawer .cl-folders button").nth(2).click();
        await page.locator(".cl-rows .cl-empty").waitFor();
        await command(page, "mail.new").click();
        await page.locator(".cl-compose").waitFor();
        await screenshot("phone-write");
        await page.keyboard.press("Escape");
        await command(page, "settings.open").click();
        await page.locator('[data-cl-category="general"]').click();
        await page.locator('[data-cl-page="language"]').click();
        await choose(0, "auto");
        await page.locator('[data-cl-category="mail"]').click();
        await page.locator('[data-cl-page="list"]').click();
        await page.locator('label.cl-settings-card:has(input[name="density"][value="cozy"])').click();
        await page.locator('[data-cl-category="general"]').click();
        await page.locator('[data-cl-page="appearance"]').click();
        await page.locator('label.cl-settings-card:has(input[name="theme"][value="system"])').click();
        await page.locator('[data-cl-category="account"]').click();
        await page.locator('[data-cl-page="account"]').click();
        await command(page, "session.signOut").click();
        await page.waitForURL("**/login");
        await page.goto("http://localhost:5000/mail");
        await page.waitForURL("**/login");
        assert.deepEqual(errors, []);
        console.log(engine, "passed");
    } catch (error) {
        await screenshot("failed");
        console.error(await page.locator("body").innerText().then(s => s.slice(0, 240)), errors.slice(0, 10));
        throw error;
    } finally {
        await browser.close();
    }
}

(async () => {
    for (const engine of process.env.BROWSERS.split(",")) await run(engine);
})().catch(error => {console.error(error); process.exitCode = 1;});
