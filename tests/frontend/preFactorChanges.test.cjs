const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const test = require("node:test");
const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/preFactorChanges.js"), "utf8");
const first = "a0000000-0000-0000-0000-000000000001";
const second = "a0000000-0000-0000-0000-000000000002";

function setup() {
    const events = [], errors = [], window = {};
    class CustomEvent {
        constructor(type, options) { this.type = type; this.detail = options.detail; }
    }
    vm.runInNewContext(source, {
        window, CustomEvent,
        document: { dispatchEvent: event => events.push(event) },
        console: { error: message => errors.push(message) }
    });
    return { changes: window.PreFactorChanges, events, errors };
}

test("publishes only normalized nonempty record IDs", async () => {
    const { changes, events } = setup();
    await changes.publish(["invalid", null, "00000000-0000-0000-0000-000000000000"]);
    assert.equal(events.length, 0);
    await changes.publish([first.toUpperCase(), first, second]);
    assert.equal(events[0].type, "crm:prefactor-changed");
    assert.deepEqual(Array.from(events[0].detail.preFactorIds), [first, second]);
    assert.deepEqual(Object.keys(events[0].detail), ["preFactorIds"]);
    assert.equal(Object.isFrozen(events[0].detail.preFactorIds), true);
});

test("coalesces concurrent invalidations per subscriber and awaits refresh", async () => {
    const { changes } = setup();
    const calls = [];
    changes.subscribe("page", ids => calls.push(Array.from(ids)));
    await Promise.all([changes.publish(first), changes.publish(second), changes.publish(first)]);
    assert.deepEqual(calls, [[first, second]]);
});

test("queues a subsequent refresh when a change arrives during a request", async () => {
    const { changes } = setup();
    const calls = [];
    let release, started;
    const entered = new Promise(resolve => { started = resolve; });
    const blocked = new Promise(resolve => { release = resolve; });
    changes.subscribe("page", async ids => {
        calls.push(Array.from(ids));
        if (calls.length === 1) { started(); await blocked; }
    });
    const pending = changes.publish(first);
    await entered;
    const next = changes.publish(second);
    const duplicate = changes.publish(second);
    release();
    await Promise.all([pending, next, duplicate]);
    assert.deepEqual(calls, [[first], [second]]);
});

test("replaces duplicate registrations and aborts page subscriptions", async () => {
    const { changes } = setup();
    const controller = new AbortController();
    const calls = [];
    changes.subscribe("page", () => calls.push("old"), { signal: controller.signal });
    changes.subscribe("page", () => calls.push("new"), { signal: controller.signal });
    await changes.publish(first);
    const pending = changes.publish(second);
    controller.abort();
    await pending;
    await changes.publish(first);
    assert.deepEqual(calls, ["new"]);
});

test("a failed refresh cannot block other consumers or fail a completed mutation", async () => {
    const { changes, errors } = setup();
    let called = 0;
    changes.subscribe("failed", () => { throw new Error("sensitive response"); });
    changes.subscribe("other", () => { called++; });
    await changes.publish(first);
    assert.equal(called, 1);
    assert.deepEqual(errors, ["Pre-factor presentation refresh failed."]);
});
