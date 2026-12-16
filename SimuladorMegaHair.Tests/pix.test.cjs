const { test } = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");
const path = require("node:path");

test("Pix consulta saldo, revalida, pausa e encerra ao sair", () => {
    let now = 0, timer, visibility, element;
    const calls = [];
    const document = {
        hidden: false,
        addEventListener: (_, fn) => visibility = fn,
        removeEventListener: (_, fn) => { assert.equal(fn, visibility); visibility = null; }
    };
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, "../SimuladorMegaHair.Web/wwwroot/js/pix.js"), "utf8"), {
        document, HTMLElement: class {}, Date: { now: () => now },
        customElements: { define: (_, Type) => element = new Type() },
        setTimeout: (fn, ms) => timer = () => { now += ms; fn(); },
        clearTimeout: () => timer = null
    });
    element.isConnected = true;
    element.querySelector = selector => ({ click: () => calls.push(selector.includes("not") ? "remote" : "local") });
    element.connectedCallback();
    for (let i = 0; i < 5; i++) timer();
    assert.equal(now, 15000);
    assert.deepEqual(calls, ["local", "local", "local", "local", "remote"]);
    document.hidden = true;
    visibility();
    assert.equal(timer, null);
    document.hidden = false;
    visibility();
    assert.equal(calls.length, 6);
    assert.equal(calls.at(-1), "remote");
    for (let i = 0; i < 16; i++) timer();
    assert.equal(now, 75000);
    element.disconnectedCallback();
    assert.equal(timer, null);
    assert.equal(visibility, null);
});
