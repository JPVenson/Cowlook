// Fills the mailboxes of a boat builder that does not exist and takes the pictures of the readme. scripts/screenshots.sh starts it.
// Every name, address and number in here is invented, and all domains are reserved for examples (RFC 2606).
const {chromium} = require("playwright-core");
const fs = require("node:fs");

const base = "http://localhost:5000/", password = "screenshots", home = "quay.example", me = `anna.berg@${home}`;
const only = (process.env.ONLY || "").split(",").filter(Boolean);
const command = (page, name) => page.locator(`[data-cl-command="${name}"]:visible`).first();

// The same mailbox every time.
let seed = 47;
const random = () => (seed = (seed * 48271) % 2147483647) / 2147483647;
const pick = list => list[Math.floor(random() * list.length)];
const between = (low, high) => low + Math.floor(random() * (high - low + 1));

const people = {
    ben: "Ben Carter <ben.carter@quay.example>", marco: "Marco Silva <marco.silva@quay.example>", dana: "Dana Okafor <dana.okafor@quay.example>", lena: "Lena Vogt <lena.vogt@quay.example>",
    jonas: "Jonas Hvid <jonas@hvid-rederi.example>", ines: "Ines Laurent <ines.laurent@voiles-laurent.example>", tomasz: "Tomasz Nowak <t.nowak@baltic-engines.example>", priya: "Priya Raman <priya.raman@lumen-electrics.example>",
    sofia: "Sofia Marin <sofia.marin@costa-charter.example>", harbour: "Harbour Office <office@harbour.example>", bank: "Coastal Bank <statements@coastal-bank.example>", survey: "Nils Brandt <n.brandt@classification.example>",
    oak: "Grete Holm <grete@holm-timber.example>", news: "The Boatyard Weekly <news@boatyard-weekly.example>", fair: "Nordic Boat Show <exhibitors@boatshow.example>", travel: "Ferry Bookings <tickets@islandferry.example>",
    emil: "Emil Sand <emil.sand@mail.example>", rosa: "Rosa Lindqvist <rosa.lindqvist@mail.example>", hugo: "Hugo Meyer <hugo.meyer@mail.example>", aisha: "Aisha Khan <aisha.khan@mail.example>", pavel: "Pavel Dvorak <p.dvorak@mail.example>",
    anna: `Anna Berg <${me}>`
};

// [minutes ago or [days ago, time], sender, subject, text, marks]. Marks: u unread, f flagged, p pinned, and after a colon a category. An "@" before a name is an attachment.
const inbox = [
    [14, "sofia", "Can we bring the handover forward?", "Dear Anna, our first charter guests arrive a week earlier than planned. Is there any chance to take over the boat before the weekend? We could send the crew already on", "u:customer"],
    [38, "tomasz", "Engine for hull 48 has left the factory", "Good morning Anna, the engine left our factory this morning. The truck should be with you in two days. You will need a crane for 1.4 tonnes. Papers are attached.", "u:supplier", "delivery-note-20481.pdf"],
    [55, "dana", "Photos from the sea trial", "Here are the best ones from yesterday. The third would look good on the website, and Jonas asked for the whole set.", "u", "sea-trial-1.jpg", "sea-trial-2.jpg"],
    [96, "priya", "Wiring diagram, second revision", "I have moved the charger to the port side as you asked. Please check page 4, the cable to the bow thruster is now 2 metres longer.", "f:waiting", "wiring-hull-47-rev2.pdf"],
    [131, "harbour", "Crane booking confirmed", "Your booking for the 40-tonne crane is confirmed. Please be at the slipway half an hour before.", ""],
    [[1, "17:42"], "lena", "Invoice 2026-118 is paid", "Hvid Rederi has paid the third instalment today. That leaves only the one due at the handover.", ":finance"],
    [[1, "16:20"], "ines", "Sail cloth: three samples for you", "Chère Anna, the samples are in the post. My favourite is the heavier one, it will keep its shape for longer on a boat that is sailed all year.", "u:supplier"],
    [[1, "15:03"], "marco", "Stand plan for the boat show", "I have put the small boat in front so that people can climb in. What do you think? We have to answer by Friday.", "f", "stand-plan.pdf"],
    [[1, "11:37"], "fair", "Your exhibitor passes", "Six passes are ready for you. Please name the people who will be at the stand.", "u"],
    [[1, "09:15"], "survey", "Survey report: two small remarks", "The inspection of the hull is complete. There are two remarks about the fire extinguishers, everything else is in order. The certificate follows when both are done.", "f:urgent", "survey-report.pdf"],
    [[2, "18:08"], "oak", "Oak for the deck", "The planks have been drying for three years now and are ready. I can bring 2.5 cubic metres, and keep the rest for the next boat.", ":supplier"],
    [[2, "14:26"], "jonas", "Name on the stern", "We have decided: she will be called Skagen. White letters, please, like those of her sister.", ":customer", "lettering.pdf"],
    [[2, "10:50"], "dana", "New website: texts to read", "The page about repairs is finished. Could you read it before it goes online?", "u"],
    [[3, "16:44"], "bank", "Your statement is ready", "A new statement for your business account can be downloaded.", ":finance"],
    [[3, "13:12"], "ben", "Apprentices start in the spring", "Two of them have signed. I would like to put both on hull 48 from the first day.", ""],
    [[3, "08:31"], "travel", "Your crossing on the 14th", "Booking 77-4102: two people and a van, outward 06:45. Please be there 40 minutes before.", "", "tickets.pdf"],
    [[4, "15:55"], "tomasz", "Price list for the new year", "Prices go up by three per cent from February. What you order in January still has the old price.", ":supplier", "price-list.xlsx"],
    [[5, "12:09"], "lena", "Hours of last month", "Please look over the table and tell me if a day is missing. I need it for the payroll.", "", "hours.xlsx"],
    [[6, "17:21"], "news", "Five workshops that build with wood again", "This week: why young builders return to oak, a visit to the last rope maker on the coast, and how to store epoxy in winter.", "u"],
    [[7, "09:47"], "sofia", "Thank you for the visit", "It was a pleasure to see the workshop. The whole team still talks about the smell of the wood.", ":customer"],
    [[8, "14:02"], "priya", "Solar panels on the cabin roof", "Four panels fit, and together they give about 680 watts on a good day.", "", "solar-layout.pdf"],
    [[9, "11:18"], "harbour", "Dredging at the north quay", "From the 11th to the 15th the north quay is closed. Please move your boats to the inner basin.", ""]
];

const conversation = [
    [[2, "09:05"], "ben", "Hull 47: launch plan", "<p>Hi Anna,</p><p>the paint is dry and the keel is on. I would like to launch on Thursday at high water, 10:40. Does that work for Jonas?</p><p>Ben</p>"],
    [[1, "08:12"], "anna", "Re: Hull 47: launch plan", "<p>Thursday is fine for him. He brings the whole crew, so let us have coffee for twelve.</p><p>Do you have the final weights? The harbour asks for them because of the crane.</p><p>Anna</p>"],
    [22, "ben", "Re: Hull 47: launch plan", null]
];

const support = [
    [26, "emil", "Water in the bilge after rain", "Hello, after the heavy rain there are about two litres of water below the floor. The boat is two years old. Is that covered by the warranty?", "u:urgent", "bilge.jpg"],
    [73, "rosa", "Spare key for the cabin door", "We have lost one of the two keys. The number on the lock is NQ-3318. Can you send us another one?", "u"],
    [140, "hugo", "Which oil for the deck?", "The deck turns grey in the sun. Which oil do you use, and how often should we do it?", "u"],
    [[1, "16:33"], "aisha", "Winter storage for a 9 metre boat", "Do you still have room in the hall until April? She is 9.20 metres long and has a mast of 12 metres.", "f"],
    [[1, "10:28"], "pavel", "Engine does not start when it is cold", "It turns, but it does not start below five degrees. I have recorded the sound for you.", "u", "engine.mp3"],
    [[2, "15:41"], "rosa", "Re: Your order 5120", "The cushions have arrived and fit perfectly. Thank you!", ""],
    [[3, "09:19"], "emil", "Appointment for the yearly check", "Any day in the second half of the month suits us.", ""],
    [[4, "13:57"], "hugo", "Manual for the heating", "The one on board is in Danish. Is there an English one?", "", "heating-da.pdf"]
];

// What lies in the other folders is seldom looked at and only has to be plausible.
const bulk = {
    subjects: ["Minutes of the meeting", "Measurements of the cabin", "Question about the railing", "Delivery on Monday", "Drawing of the galley", "Offer for the windows", "Varnish for the mast", "Re: Colour of the hull", "Order confirmation {n}", "Invoice {n}", "Reminder: fittings", "Change to the floor plan",
        "Weights and balance", "Test of the pumps", "Sample of the leather", "Certificate for the anchor chain", "Re: Date for the handover", "Transport to the harbour", "Cost of the new jib", "Photos of the keel"],
    texts: ["Here is what we have agreed on. Please tell me if something is missing.", "I have attached the latest version. The changes are on the second page.", "Thank you for the quick answer. We will do it as you have proposed.", "Could you have a look at this before the end of the week?",
        "The parts have arrived and are in the store, second shelf on the left.", "We need two more days for this, the material has come late."],
    project: ["Hull 47: drawing of the galley", "Hull 47: varnish for the mast", "Hull 47: order of the windows", "Hull 47: test of the pumps", "Hull 47: date for the handover", "Hull 47: weights and balance"],
    people: ["ben", "marco", "dana", "lena", "jonas", "ines", "tomasz", "priya", "sofia", "oak", "survey"]
};
const tree = {
    Projects: {count: 64, unread: 0, below: {"Hull 46 Anholt": [88, 0, "green"], "Hull 47 Skagen": [143, 6, "red"], "Hull 48 Ferry": [71, 3, "orange"]}},
    Customers: {count: 126, unread: 4, colour: "blue"}, Suppliers: {count: 97, unread: 2, colour: "teal"}, Invoices: {count: 118, unread: 0, colour: "purple"}, "Boat show": {count: 39, unread: 5}, Newsletters: {count: 52, unread: 31}
};

const encode = text => /^[\x20-\x7e]*$/.test(text) ? text : `=?utf-8?B?${Buffer.from(text).toString("base64")}?=`;
const lines = text => Buffer.from(text).toString("base64").replace(/.{76}/g, "$&\r\n");
const types = {pdf: "application/pdf", jpg: "image/jpeg", xlsx: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", mp3: "audio/mpeg", xml: "text/xml"};
let number = 0, pictures = {};

function when(at) {
    if (typeof at === "number") return new Date(Date.now() - at * 60_000);
    const day = new Date(Date.now() - at[0] * 86_400_000), [hour, minute] = at[1].split(":");
    day.setHours(Number(hour), Number(minute), between(0, 59));
    return day;
}

/** A message as it lies in a file. Files are pairs of a name and what is in them, or only names: then their size is invented too. */
function letter({at, from, to = people.anna, subject, text, html, files = [], picture, id = `${++number}.${Math.floor(random() * 1e9)}@${home}`, answers = []}) {
    const body = html ?? `<p>${text.replaceAll("\n", "</p><p>")}</p>`;
    const parts = [
        picture ? `Content-Type: multipart/related; boundary=r\r\n\r\n--r\r\nContent-Type: text/html; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n${lines(body)}\r\n--r\r\nContent-Type: image/jpeg\r\nContent-ID: <plan>\r\nContent-Disposition: inline\r\nContent-Transfer-Encoding: base64\r\n\r\n${picture.replace(/.{76}/g, "$&\r\n")}\r\n--r--`
            : `Content-Type: text/html; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n${lines(body)}`,
        ...files.map(file => {
            const [name, text_] = Array.isArray(file) ? file : [file], type = name.split(".").pop();
            const content = text_ ?? (type === "jpg" ? Buffer.from(name.startsWith("bilge") ? pictures.floor : pictures.boat, "base64") : Buffer.concat([Buffer.from(type === "pdf" ? "%PDF-1.7\n" : ""), Buffer.alloc(between(90, 900) * 1024, 32)]));
            return `Content-Type: ${types[type]}; name="${name}"\r\nContent-Disposition: attachment; filename="${name}"\r\nContent-Transfer-Encoding: base64\r\n\r\n${lines(content)}`;
        })
    ];
    return [`From: ${from}`, `To: ${to}`, `Subject: ${encode(subject)}`, `Date: ${when(at).toUTCString().replace("GMT", "+0000")}`, `Message-ID: <${id}>`,
        ...(answers.length ? [`In-Reply-To: <${answers.at(-1)}>`, `References: ${answers.map(one => `<${one}>`).join(" ")}`] : []),
        "MIME-Version: 1.0", "Content-Type: multipart/mixed; boundary=m", "", ...parts.flatMap(part => ["--m", part]), "--m--", ""].join("\r\n");
}

async function open(browser, address, options = {}) {
    const context = await browser.newContext({viewport: {width: 1440, height: 900}, deviceScaleFactor: 1.5, locale: "en-GB", timezoneId: "Europe/Berlin", ...options});
    await context.addInitScript(() => document.addEventListener("DOMContentLoaded", () => document.head.append(Object.assign(document.createElement("style"), {textContent: ".cl-workspace { --cl-font: Inter, sans-serif !important; }"}))));
    const page = await context.newPage();
    page.setDefaultTimeout(30_000);
    await page.goto(base);
    await page.fill("[name=address]", address);
    await page.fill("[name=password]", password);
    await page.keyboard.press("Enter");
    await page.locator(".cl-folder").first().waitFor();
    return page;
}

// As the page does it. The server lets one person write only so often in a minute, and then says how long to wait.
const call = (page, method, path, body, more = {}) => page.evaluate(async ([method, path, body, more]) => {
    const headers = {"Cowlook-Client": "screenshots"}, {session} = await (await fetch("/api/v1/bootstrap", {headers})).json();
    for (;;) {
        const response = await fetch(`/api/v1/${path}`, {method, body: typeof body === "string" ? new Blob([body]) : body && JSON.stringify(body),
            headers: {...headers, ...more, "Cowlook-Principal": session.principal.id, ...(body ? {"Content-Type": typeof body === "string" ? "application/octet-stream" : "application/json"} : {})}});
        if (response.status === 429) { await new Promise(resolve => setTimeout(resolve, 1000 * (Number(response.headers.get("Retry-After")) || 5))); continue; }
        if (!response.ok) throw new Error(`${method} ${path}: ${response.status} ${await response.text()}`);
        return response.status === 204 ? null : response.json();
    }
}, [method, path, body, more]);

const folders = async page => (await call(page, "GET", "folders")).items;

/** Puts letters into a folder and gives them their marks, by their subjects. */
async function fill(page, folder, letters, marks = [], unread = 0) {
    for (let start = 0; start !== null;) start = (await call(page, "POST", `folders/${folder.id}/actions/import-messages?start=${start}`, letters.map(one => `From demo Thu Jan  1 00:00:00 2026\r\n${one}\r\n`).join(""))).nextIndex ?? null;
    let all = [];
    for (let attempt = 0; attempt < 120 && all.length < letters.length; attempt++) {
        await page.waitForTimeout(500);
        all = [];
        for (let position = 0; ; position += 100) {
            const window = await call(page, "POST", "messages/query", {scope: {folderIds: [folder.id]}, position, limit: 100});
            all.push(...window.items.map(row => row.message));
            if (window.items.length < 100) break;
        }
    }
    if (all.length < letters.length) throw new Error(`${folder.name}: only ${all.length} of ${letters.length} letters have arrived`);

    const mark = (messages, action) => messages.length === 0 ? null : call(page, "POST", "messages/batch", {target: {messageIds: messages.map(message => message.id), sourceFolderId: folder.id}, action});
    const of = sign => all.filter(message => marks.some(([subject, text]) => subject === message.subject && text.split(":")[0].includes(sign)));
    const isNew = new Set([...of("u"), ...all.slice(0, unread)]);
    await mark([...isNew], {type: "setRead", value: false}); // what comes out of a file counts as read
    await mark(of("f"), {type: "setFlagged", value: true});
    await mark(of("p"), {type: "setPinned", value: true});
    for (const category of new Set(marks.map(([, text]) => text.split(":")[1]).filter(Boolean))) {
        await mark(all.filter(message => marks.some(([subject, text]) => subject === message.subject && text.split(":")[1] === category)), {type: "categorize", category, value: true});
    }
}

const written = (list, to) => list.map(([at, from, subject, text, , ...files]) => letter({at, from: people[from], to, subject, text, files}));
const marksOf = list => list.map(([, , subject, , marks]) => [subject, marks]);
const many = (count, oldest, to, subjects = bulk.subjects) => Array.from({length: count}, (_, index) => letter({
    at: [3 + Math.floor((index + random()) * oldest / count), `${between(7, 18)}:${between(10, 59)}`], from: people[pick(bulk.people)], to,
    subject: pick(subjects).replace("{n}", `2026-${between(100, 400)}`), text: pick(bulk.texts), files: random() < 0.15 ? [`plan-${between(1, 90)}.pdf`] : []
}));

/** Reports of other mail servers about the domain, for the page with the statistics. */
function reports() {
    const row = (ip, count, result, domain, extra = "") => `<record><row><source_ip>${ip}</source_ip><count>${count}</count><policy_evaluated><disposition>none</disposition><dkim>${result}</dkim><spf>${result}</spf></policy_evaluated></row><identifiers><header_from>${home}</header_from></identifiers>`
        + `<auth_results>${domain ? `<dkim><domain>${domain}</domain><result>pass</result></dkim><spf><domain>${domain}</domain><result>pass</result></spf>` : `<spf><domain>${home}</domain><result>softfail</result></spf>`}${extra}</auth_results></record>`;
    const result = [];
    for (let days = 1; days <= 30; days++) {
        const begin = Math.floor(Date.now() / 86_400_000 - days) * 86_400, isFree = [0, 6].includes(new Date(begin * 1000).getUTCDay());
        for (const [reporter, share] of [["mail-giant.example", 5], ["postbox.example", 3], ["webmail.example", 1]]) {
            const rows = [row("192.0.2.25", share * (isFree ? 2 : 9) + between(0, 6), "pass", home)];
            if (days % 7 === 3) rows.push(row("198.51.100.40", share * 7, "fail", "newsletter.example"));
            if (days % 4 === 1) rows.push(row(`203.0.113.${between(2, 9)}`, between(1, 5), "fail"));
            const xml = `<?xml version="1.0"?><feedback><report_metadata><org_name>${reporter}</org_name><report_id>${days}-${share}</report_id><date_range><begin>${begin}</begin><end>${begin + 86_399}</end></date_range></report_metadata><policy_published><domain>${home}</domain><p>none</p></policy_published>${rows.join("")}</feedback>`;
            result.push(letter({at: [days - 1 || 1, "05:30"], from: `reports@${reporter}`, to: `dmarc@${home}`, subject: `Report Domain: ${home} Submitter: ${reporter} Report-ID: ${days}-${share}`, text: "This is an aggregate report.", files: [["report.xml", xml]]}));
        }
    }
    return result;
}

/** The boat of the conversation from the side, and a wet floor, in the browser, which can draw. */
const draw = page => page.evaluate(() => {
    const canvas = Object.assign(document.createElement("canvas"), {width: 1040, height: 360}), c = canvas.getContext("2d");
    const path = (points, colour) => { c.beginPath(); c.moveTo(...points[0]); for (const p of points.slice(1)) p.length === 2 ? c.lineTo(...p) : c.bezierCurveTo(...p); c.closePath(); c.fillStyle = colour; c.fill(); };
    const sky = c.createLinearGradient(0, 0, 0, 360);
    sky.addColorStop(0, "#d6ebf7"); sky.addColorStop(1, "#f6fbfd");
    c.fillStyle = sky; c.fillRect(0, 0, 1040, 360);
    path([[506, 20], [512, 20], [514, 236], [504, 236]], "#8a5a33");
    path([[500, 34], [498, 218], [300, 218, 330, 130, 500, 34]], "#fffdf6");
    path([[520, 48], [520, 218], [690, 218, 660, 140, 520, 48]], "#f3ead8");
    path([[400, 236], [420, 206], [610, 206], [640, 236]], "#b9814f");
    for (const x of [440, 490, 540, 590]) { c.fillStyle = "#254a63"; c.beginPath(); c.roundRect(x, 213, 30, 14, 4); c.fill(); }
    path([[220, 236], [830, 226], [800, 276, 760, 300, 720, 306], [330, 306], [280, 300, 240, 270, 220, 236]], "#1f4e6e");
    path([[222, 240], [828, 230], [824, 238], [226, 248]], "#f3ead8");
    c.fillStyle = "#fff"; c.font = "600 20px Inter, sans-serif"; c.fillText("SKAGEN", 270, 276);
    for (const [y, colour] of [[292, "#7fb6cf"], [306, "#5d9fbe"], [324, "#3f86a8"]]) {
        c.beginPath(); c.moveTo(0, y);
        for (let x = 0; x <= 1040; x += 10) c.lineTo(x, y + Math.sin(x / 38 + y) * 5);
        c.lineTo(1040, 360); c.lineTo(0, 360); c.fillStyle = colour; c.fill();
    }
    const boat = canvas.toDataURL("image/jpeg", 0.92).split(",")[1];
    for (let x = 0; x < 1040; x += 130) { c.fillStyle = ["#9a6a3f", "#a87649", "#8f6038"][(x / 130) % 3]; c.fillRect(x, 0, 127, 360); }
    c.fillStyle = "#3f86a8aa"; c.beginPath(); c.ellipse(560, 230, 380, 110, 0.1, 0, 7); c.fill();
    return {boat, floor: canvas.toDataURL("image/jpeg", 0.92).split(",")[1]};
});

const weights = `<p>Hi Anna,</p><p>good news: the harbour has confirmed the crane, and the forecast is calm. Here are the <b>final weights</b>, measured this morning:</p>
<table style="border-collapse:collapse" cellpadding="7"><tr style="background:#1f4e6e;color:#ffffff"><th align="left">Part</th><th align="right">Planned</th><th align="right">Measured</th></tr>
<tr><td style="border-bottom:1px solid #cfd8dc">Hull and deck</td><td align="right" style="border-bottom:1px solid #cfd8dc">6,200 kg</td><td align="right" style="border-bottom:1px solid #cfd8dc">6,140 kg</td></tr>
<tr><td style="border-bottom:1px solid #cfd8dc">Keel</td><td align="right" style="border-bottom:1px solid #cfd8dc">3,400 kg</td><td align="right" style="border-bottom:1px solid #cfd8dc">3,410 kg</td></tr>
<tr><td>Mast and rigging</td><td align="right">480 kg</td><td align="right">465 kg</td></tr></table>
<p>So this is what the harbour will see on Thursday at 10:40:</p><p><img src="cid:plan" width="520" alt="The boat from the side"></p><p>Could you send the two files to Jonas? He wants to frame the drawing.</p><p>Ben</p>`;

async function prepare(browser) {
    for (const [name, letters, more] of [["support", support, {"Open cases": [34, 7], Warranty: [58, 0], Solved: [96, 0]}], ["info", [], {Press: [22, 2], Applications: [31, 4]}]]) {
        const page = await open(browser, `${name}@${home}`), own = (await folders(page)).find(folder => folder.role === "inbox"), to = `${name}@${home}`;
        pictures = await draw(page);
        await fill(page, own, [...written(letters, to), ...many(name === "info" ? 48 : 30, 90, to)], marksOf(letters), name === "info" ? 11 : 0);
        for (const [title, [count, unread]] of Object.entries(more)) {
            await fill(page, await call(page, "POST", "folders", {accountId: own.accountId, parentId: null, name: title}), many(count, 200, to), [], unread);
        }
        await call(page, "PUT", `folders/${own.id}/shares`, {person: me, scope: "mailbox", rights: ["see", "read", "keepSeen", "flag", "insert", "post", "createFolders", "deleteFolder", "delete", "expunge", "administer"]});
        await page.context().close();
    }

    const page = await open(browser, me), all = await folders(page), own = all.find(folder => folder.role === "inbox"), account = own.accountId;
    const make = (name, parentId = null) => call(page, "POST", "folders", {accountId: account, parentId, name});
    await call(page, "PUT", "categories", {items: [["urgent", "Urgent", "#d13438"], ["customer", "Customer", "#0078d4"], ["supplier", "Supplier", "#038387"], ["finance", "Finance", "#5c2e91"], ["waiting", "Waiting for", "#ca5010"]].map(([keyword, name, color]) => ({keyword, name, color}))});

    const ids = conversation.map((_, index) => `launch-${index}@${home}`), picture = pictures.boat;
    const talk = conversation.map(([at, from, subject, html], index) => letter({at, from: people[from], to: from === "anna" ? people.ben : people.anna, subject, html: html ?? weights, id: ids[index], answers: ids.slice(0, index),
        ...(html ? {} : {picture, files: ["weights-hull-47.xlsx", "side-view.jpg"]})}));
    await fill(page, all.find(folder => folder.role === "sent"), [talk[1], ...many(210, 300, people.jonas).map(one => one.replace(/^From: .*/, `From: ${people.anna}`))]);
    await fill(page, all.find(folder => folder.role === "archive"), many(160, 700, people.anna));
    await fill(page, all.find(folder => folder.role === "junk"), many(9, 20, people.anna), [], 9);

    const [colours, places] = [[], {}];
    for (const [name, {count, unread, colour, below = {}}] of Object.entries(tree)) {
        const folder = places[name] = await make(name);
        await fill(page, folder, many(count, 360, people.anna), [], unread);
        if (colour) colours.push({folderId: folder.id, colour});
        for (const [child, [size, fresh, tint]] of Object.entries(below)) {
            places[child] = await make(child, folder.id);
            await fill(page, places[child], many(size, 240, people.anna, child.startsWith("Hull 47") ? bulk.project : undefined), [], fresh);
            colours.push({folderId: places[child].id, colour: tint});
        }
    }
    places.Reports = await make("DMARC reports");
    await fill(page, places.Reports, reports());
    await fill(page, own, [talk[0], talk[2], ...written(inbox, people.anna), ...many(190, 120, people.anna)], [["Re: Hull 47: launch plan", "p:customer"], ...marksOf(inbox)]);

    const rule = (name, conditions, actions, more = {}) => ({name, enabled: true, match: "all", conditions, exceptions: [], actions, stopProcessing: false, ...more});
    await call(page, "PUT", `accounts/${account}/rules`, {items: [
        rule("Customers of hull 47", [{type: "from", addresses: ["jonas@hvid-rederi.example"]}], [{type: "categorize", category: "customer"}, {type: "flag"}]),
        rule("Invoices", [{type: "subject", values: ["Invoice", "Statement"]}, {type: "hasAttachment"}], [{type: "categorize", category: "finance"}, {type: "copyToFolder", folderId: places.Invoices.id}]),
        rule("Suppliers", [{type: "senderAddress", values: ["baltic-engines.example", "holm-timber.example", "voiles-laurent.example"]}], [{type: "categorize", category: "supplier"}]),
        rule("Repairs go to the workshop", [{type: "subjectOrBody", values: ["repair", "warranty"]}], [{type: "moveToFolder", folderId: (await folders(page)).find(folder => folder.isShared && folder.name === "Open cases").id}], {stopProcessing: true}),
        rule("Newsletters", [{type: "header", name: "List-Id", values: ["."]}], [{type: "markAsRead"}, {type: "moveToFolder", folderId: places.Newsletters.id}]),
        rule("DMARC reports", [{type: "to", addresses: [`dmarc@${home}`]}], [{type: "markAsRead"}, {type: "moveToFolder", folderId: places.Reports.id}]),
        rule("Large files while travelling", [{type: "size", minBytes: 10_485_760}], [{type: "copyToFolder", folderId: places.Projects.id}], {enabled: false})
    ]}, {"If-Match": "*"});
    await call(page, "PATCH", "settings", {mail: {layout: {folderWidth: 262}, folders: {favourites: [own.id, places["Hull 47 Skagen"].id], colours, categories: ["urgent"], collapsed: [],
        searches: [{id: "01a2b409-7ef6-7305-877e-000000000047", name: "Unread from suppliers", search: "is:unread category:supplier"}]}}});
    await call(page, "PUT", `accounts/${account}/dmarc`, {address: `dmarc@${home}`, afterReading: "markRead"});
    await page.context().close();
}

async function take(browser) {
    const wants = name => only.length === 0 || only.includes(name);
    const plain = await (await browser.newContext()).newPage();
    const shoot = async (page, name) => {
        await page.mouse.move(0, 0);
        await page.waitForTimeout(600);
        const picture = (await page.screenshot()).toString("base64");
        // A third of the size of a PNG, and every browser can show it.
        const small = await plain.evaluate(async source => {
            const image = Object.assign(new Image(), {src: `data:image/png;base64,${source}`});
            await image.decode();
            const canvas = Object.assign(document.createElement("canvas"), {width: image.width, height: image.height});
            canvas.getContext("2d").drawImage(image, 0, 0);
            return canvas.toDataURL("image/webp", 0.86).split(",")[1];
        }, picture);
        fs.writeFileSync(`/pictures/${name}.webp`, Buffer.from(small, "base64"));
        console.log(name, `${Math.round(small.length * 0.75 / 1024)} KB`);
    };
    const show = async (options, work) => {
        const page = await open(browser, me, options);
        await page.locator(".cl-row:not(.cl-placeholder)").nth(5).waitFor();
        await work(page);
        await page.context().close();
    };
    const read = async (page, subject) => {
        await page.locator(".cl-row:not(.cl-placeholder)", {hasText: subject}).first().click();
        await page.locator(".cl-card iframe").first().waitFor();
        await page.waitForTimeout(800);
    };
    const settings = async (page, category, name) => {
        await command(page, "settings.open").click();
        await page.locator(`[data-cl-category="${category}"]`).click();
        await page.locator(`[data-cl-page="${name}"]`).click();
    };

    for (const colorScheme of ["light", "dark"]) {
        if (wants("mail")) await show({colorScheme, viewport: {width: 1600, height: 1000}}, async page => {
            await read(page, "Hull 47: launch plan");
            await shoot(page, `mail-${colorScheme}`);
        });
    }
    const small = {viewport: {width: 1280, height: 800}};
    if (wants("shared")) await show(small, async page => {
        await page.locator(".cl-shared-title").evaluate(title => { title.style.scrollMarginTop = "14px"; title.scrollIntoView(); });
        await page.locator(".cl-shared-title ~ .cl-folder .cl-folder-open", {hasText: "support@"}).click();
        await read(page, "Water in the bilge");
        await shoot(page, "shared-mailboxes");
    });
    const search = async (page, words) => {
        await page.locator("[data-cl-search] input").fill(words);
        await page.keyboard.press("Enter");
        await page.locator(".cl-rows mark").first().waitFor();
    };
    if (wants("search")) await show(small, async page => {
        await search(page, "hull 47 weights");
        await read(page, "Re: Hull 47: launch plan");
        await shoot(page, "search");
    });
    if (wants("search-form")) await show(small, async page => {
        await search(page, "hull 47");
        await command(page, "mail.search.conditions").click();
        await page.locator(".cl-search-form").waitFor();
        await page.locator('[data-cl-field="from"]').fill("ben");
        await page.locator('[data-cl-field="attachments"]').check();
        await shoot(page, "search-form");
    });
    if (wants("rules")) await show(small, async page => {
        await settings(page, "mail", "rules");
        await page.locator("[data-cl-rule]").nth(4).waitFor();
        await shoot(page, "rules");
    });
    if (wants("appearance")) await show({...small, colorScheme: "dark"}, async page => {
        await settings(page, "general", "appearance");
        await shoot(page, "appearance");
    });
    if (wants("dmarc")) await show(small, async page => {
        await settings(page, "account", "dmarc");
        await page.locator("[data-cl-tile]").first().waitFor({timeout: 90_000});
        await page.locator("[data-cl-tile]").first().evaluate(tile => { tile.style.scrollMarginTop = "26px"; tile.scrollIntoView(); });
        await shoot(page, "dmarc");
    });
}

(async () => {
    const browser = await chromium.launch({channel: "chromium", args: ["--lang=en-GB"], env: {...process.env, LANGUAGE: "en_GB"}}), started = Date.now();
    try {
        if (!process.env.FILLED) await prepare(browser);
        console.log("filled after", Math.round((Date.now() - started) / 1000), "s");
        await take(browser);
    } catch (error) {
        console.error(error.message);
        process.exitCode = 1;
    } finally {
        await browser.close();
    }
})();
