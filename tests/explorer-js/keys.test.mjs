// Tests of the key handling in wwwroot/explorer.js, with Node's own test runner and no packages:
//   node --test tests/explorer-js/keys.test.mjs
// The page is a stand-in: only what the handler asks of an element and of the document.

import assert from "node:assert/strict";
import {copyFileSync, mkdtempSync, rmSync} from "node:fs";
import {tmpdir} from "node:os";
import {dirname, join} from "node:path";
import {after, test} from "node:test";
import {fileURLToPath, pathToFileURL} from "node:url";

const source = join(dirname(fileURLToPath(import.meta.url)),
    "../../src/ServiceBusEmulatorExplorer/wwwroot/explorer.js");

// A copy named .mjs loads as a module on every Node version, whatever the folder says about .js files.
const folder = mkdtempSync(join(tmpdir(), "explorer-js-"));
const copy = join(folder, "explorer.mjs");
copyFileSync(source, copy);
after(() => rmSync(folder, {recursive: true, force: true}));

globalThis.HTMLElement = class {
};

let loads = 0;

// A fresh copy of the module, listening on a document of its own; returns the handler it registered.
async function listen() {
    const listeners = [];
    globalThis.document = {addEventListener: (type, listener) => listeners.push({type, listener})};
    const module = await import(`${pathToFileURL(copy).href}?load=${++loads}`);
    return {module, listeners};
}

function element({tagName = "TD", inRow = false, tabList = null, isTab = false} = {}) {
    const made = new HTMLElement();
    made.tagName = tagName;
    made.clicks = 0;
    made.focused = 0;
    made.click = () => made.clicks++;
    made.focus = () => made.focused++;
    made.matches = selector => selector === "[role=tab]" && isTab;
    made.closest = selector => selector === ".message-row" ? (inRow ? {} : null)
        : selector === ".detail-tabs" ? tabList : null;
    return made;
}

function tabs(count) {
    const tabList = {};
    const made = Array.from({length: count}, () => element({tagName: "BUTTON", tabList, isTab: true}));
    tabList.querySelectorAll = () => made;
    return made;
}

function press(listener, target, key, more = {}) {
    const event = {target, key, prevented: 0, preventDefault: () => event.prevented++, ...more};
    listener(event);
    return event;
}

test("listening is set up once, on keydown", async () => {
    const {module, listeners} = await listen();

    assert.equal(module.listenForKeys(), true);
    assert.equal(module.listenForKeys(), true);

    assert.deepEqual(listeners.map(entry => entry.type), ["keydown"]);
});

test("listening answers false when the browser refuses", async () => {
    const {module} = await listen();
    globalThis.document = {
        addEventListener: () => {
            throw new Error("refused");
        }
    };

    assert.equal(module.listenForKeys(), false);
});

test("Space on a cell of a message row is a click on it and does not scroll", async () => {
    const {module, listeners} = await listen();
    module.listenForKeys();
    const cell = element({inRow: true});

    const event = press(listeners[0].listener, cell, " ");

    assert.equal(cell.clicks, 1);
    assert.equal(event.prevented, 1);
});

test("a held Space does not scroll and does not click again", async () => {
    const {module, listeners} = await listen();
    module.listenForKeys();
    const cell = element({inRow: true});

    const event = press(listeners[0].listener, cell, " ", {repeat: true});

    assert.equal(cell.clicks, 0);
    assert.equal(event.prevented, 1);
});

test("Space is left alone on a checkbox of a row, outside a row, and with a modifier", async () => {
    const {module, listeners} = await listen();
    module.listenForKeys();
    const {listener} = listeners[0];
    const checkbox = element({tagName: "INPUT", inRow: true});
    const elsewhere = element();
    const cell = element({inRow: true});

    const events = [
        press(listener, checkbox, " "),
        press(listener, elsewhere, " "),
        press(listener, cell, " ", {ctrlKey: true}),
        press(listener, cell, " ", {altKey: true}),
        press(listener, cell, " ", {metaKey: true})
    ];

    assert.deepEqual(events.map(event => event.prevented), [0, 0, 0, 0, 0]);
    assert.deepEqual([checkbox.clicks, elsewhere.clicks, cell.clicks], [0, 0, 0]);
});

test("another key on a message row is left alone", async () => {
    const {module, listeners} = await listen();
    module.listenForKeys();
    const cell = element({inRow: true});

    const event = press(listeners[0].listener, cell, "Enter");

    assert.equal(cell.clicks, 0);
    assert.equal(event.prevented, 0);
});

for (const [key, from, to] of [
    ["ArrowRight", 0, 1],
    ["ArrowRight", 1, 0],
    ["ArrowLeft", 1, 0],
    ["ArrowLeft", 0, 1],
    ["Home", 1, 0],
    ["End", 0, 1]
]) {
    test(`${key} on tab ${from} chooses tab ${to}, moves the focus and does not scroll`, async () => {
        const {module, listeners} = await listen();
        module.listenForKeys();
        const made = tabs(2);

        const event = press(listeners[0].listener, made[from], key);

        assert.equal(event.prevented, 1);
        assert.deepEqual([made[to].focused, made[to].clicks], [1, 1]);
    });
}

test("the arrow keys go round a list of three tabs", async () => {
    const {module, listeners} = await listen();
    module.listenForKeys();
    const made = tabs(3);

    press(listeners[0].listener, made[2], "ArrowRight");
    press(listeners[0].listener, made[0], "ArrowLeft");

    assert.deepEqual(made.map(tab => tab.clicks), [1, 0, 1]);
});

test("another key on a tab, and a tab outside the message panel, are left alone", async () => {
    const {module, listeners} = await listen();
    module.listenForKeys();
    const {listener} = listeners[0];
    const made = tabs(2);
    const foreign = element({tagName: "BUTTON", isTab: true});

    const events = [press(listener, made[0], "a"), press(listener, foreign, "ArrowRight")];

    assert.deepEqual(events.map(event => event.prevented), [0, 0]);
    assert.deepEqual(made.map(tab => tab.clicks + tab.focused), [0, 0]);
});

test("a key on something that is not an element is left alone", async () => {
    const {module, listeners} = await listen();
    module.listenForKeys();

    const event = press(listeners[0].listener, {}, " ");

    assert.equal(event.prevented, 0);
});
