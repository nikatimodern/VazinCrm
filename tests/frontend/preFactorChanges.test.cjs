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
        window, CustomEvent, AbortController, AbortSignal,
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

test("latest list request supersedes older reads for the same host only", () => {
    const { changes } = setup();
    const host = { isConnected: true }, other = { isConnected: true };
    const firstRead = changes.beginRead(host);
    const otherRead = changes.beginRead(other);
    const nextRead = changes.beginRead(host);
    assert.equal(firstRead.signal.aborted, true);
    assert.equal(firstRead.isCurrent(), false);
    assert.equal(nextRead.isCurrent(), true);
    assert.equal(otherRead.isCurrent(), true);
    host.isConnected = false;
    assert.equal(nextRead.isCurrent(), false);
});

test("page abort prevents stale list response from rendering", () => {
    const { changes } = setup();
    const page = new AbortController();
    const host = { isConnected: true };
    const read = changes.beginRead(host, page.signal);
    assert.equal(read.isCurrent(), true);
    page.abort();
    assert.equal(read.signal.aborted, true);
    assert.equal(read.isCurrent(), false);
});

test("list reconciliation retains unchanged cards, removes missing IDs and follows server order", () => {
    const { changes } = setup();
    const previous = [{ id: first, markup: "unchanged" }, { id: second, markup: "old action" }, { id: "removed", markup: "old" }];
    const next = [{ id: second, markup: "new action" }, { id: first, markup: "unchanged" }, { id: "new", markup: "new" }];
    const decisions = changes.planCards(previous, next);
    assert.deepEqual(Array.from(decisions, x => [x.id, x.reuse]), [[second, false], [first, true], ["new", false]]);
});

test("removed or changed permission controls cannot be retained from previous server markup", () => {
    const { changes } = setup();
    const previous = [{ id: first, markup: "<button>edit</button>" }, { id: second, markup: "<button>delete</button>" }];
    const next = [{ id: first, markup: "<span>view only</span>" }];
    assert.deepEqual(Array.from(changes.planCards(previous, next), x => [x.id, x.reuse]), [[first, false]]);
});

test("multiple active hosts reconcile independently", () => {
    const { changes } = setup();
    const old = [{ id: first, markup: "a" }, { id: second, markup: "b" }];
    const next = [{ id: first, markup: "changed" }];
    const firstHost = changes.planCards(old, next);
    const secondHost = changes.planCards(old.slice(0, 1), next);
    assert.deepEqual(Array.from(firstHost, x => [x.id, x.reuse]), [[first, false]]);
    assert.deepEqual(Array.from(secondHost, x => [x.id, x.reuse]), [[first, false]]);
});

test("operation disclosure toggles immediately, stays local and supports rapid reversal", () => {
    const { changes } = setup();
    const classList = () => {
        const values = new Set();
        return { toggle: (key, enabled) => enabled ? values.add(key) : values.delete(key), contains: key => values.has(key) };
    };
    const panel = { id: "local-operations", classList: classList() };
    const attributes = new Map([["aria-controls", panel.id], ["aria-expanded", "false"]]);
    const toggle = {
        classList: classList(),
        getAttribute: name => attributes.get(name),
        setAttribute: (name, value) => attributes.set(name, value),
        closest: () => ({ querySelector: () => panel })
    };
    changes.toggleOperations(toggle);
    assert.equal(attributes.get("aria-expanded"), "true");
    assert.equal(panel.classList.contains("is-open"), true);
    changes.toggleOperations(toggle);
    assert.equal(attributes.get("aria-expanded"), "false");
    assert.equal(panel.classList.contains("is-open"), false);
    for (let i = 0; i < 20; i++) {
        changes.toggleOperations(toggle);
        assert.equal(panel.classList.contains("is-open"), i % 2 === 0);
    }
    attributes.set("aria-controls", "another-card");
    changes.toggleOperations(toggle);
    assert.equal(panel.classList.contains("is-open"), false);
});

// The related-order list is deliberately independent of registration permission.
test("related order list opens outside registration stages only when orders exist", async () => {
    const orderSource = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/order.js"), "utf8");
    const code = orderSource.slice(orderSource.indexOf("let preFactorOrderContext"));
    let data, opened = 0, created = 0;
    const controls = [{}, {}], empty = {}, body = {}, title = {}, count = {};
    const modal = {
        classList: { contains: () => true },
        querySelectorAll: () => controls,
        querySelector: key => ({ "[data-order-title]": title, "[data-order-count]": count,
            "[data-order-list]": body, "[data-order-empty]": empty })[key]
    };
    const api = new Function("document", "sendApiRequest", "ModalToggle", "showModalCreateOrder", code +
        "\nreturn {showPreFactorOrderCards, createPreFactorOrderFromList};")(
        { getElementById: () => modal }, async () => ({ status: 200, data }),
        () => opened++, async () => created++);
    for (const [count, registrationAllowed, canCreate, expected] of [
        [0, false, false, false], [1, false, false, true],
        [0, true, false, true], [0, true, true, true],
        [1, true, true, true]
    ]) {
        data = { pfId: "p", count, registrationAllowed, canCreate, html: "row" };
        const before = opened;
        const button = { dataset: { pfId: "p" }, disabled: false, isConnected: true };
        await api.showPreFactorOrderCards(button);
        assert.equal(opened > before, expected);
        assert.equal(button.disabled, !expected);
        if (expected) {
            assert.equal(empty.hidden, count > 0);
            assert.equal(controls.every(c => c.hidden === !canCreate), true);
            assert.equal(created, 0);
        }
    }
});

// Regression tests use the actual shared completion functions, with a controlled DOM and transport.
const preFactorSource = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/preFactor.js"), "utf8");
function completionSetup() {
    const pending = [], confirmations = [], changes = [], modals = [];
    const host = { isConnected: true, innerHTML: "old", replaceChildren() { this.innerHTML = ""; } };
    const submit = { isConnected: true, disabled: false, textContent: "" };
    const start = preFactorSource.indexOf("let deliveredPfId;");
    const end = preFactorSource.indexOf("const backDelivered = ", start);
    assert.ok(start >= 0 && end > start);
    const code = preFactorSource.slice(start, end);
    const context = {
        document: { getElementById: id => id === "UndeliveredOrderHeads" ? host : id === "UndeliveredOrderHeadsModalOkBtn" ? submit : null },
        window: { PreFactorChanges: { publish: async id => changes.push(["publish", id]) } },
        sendApiRequest: request => new Promise(resolve => pending.push({ request, resolve })),
        ModalToggle: (...args) => modals.push(args),
        confirmAlert: async options => { confirmations.push(options); },
        ChangePf: async (id, code) => { changes.push([id, code]); return true; },
        isModalOpen: () => false, toastifySuccess: () => {}
    };
    const handlers = vm.runInNewContext(code + "\n({ delivered, deliveredOk })", context);
    return { ...handlers, host, submit, pending, confirmations, changes, modals };
}

test("completion read failure never confirms an empty voucher list", async () => {
    const h = completionSetup();
    const request = h.delivered(first, null, true);
    h.pending[0].resolve(null);
    await request;
    assert.equal(h.confirmations.length, 0);
    assert.equal(h.submit.disabled, true);
});

test("completion ignores stale read and confirms only current record", async () => {
    const h = completionSetup();
    const a = h.delivered(first, null, true);
    const b = h.delivered(second, null, true);
    h.pending[0].resolve('<p class="empty-msg">empty</p>');
    await a;
    assert.equal(h.confirmations.length, 0);
    h.pending[1].resolve('<p class="empty-msg">empty</p>');
    await b;
    assert.equal(h.confirmations.length, 1);
    await h.confirmations[0].onConfirm();
    assert.deepEqual(h.changes.map(x => Array.from(x)), [[second, 7], ["publish", second]]);
});

test("completion without OrderHead.View does not request child records", async () => {
    const h = completionSetup();
    await h.delivered(first, null, false);
    assert.equal(h.pending.length, 0);
    assert.equal(h.confirmations.length, 1);
});

// The standalone operational list sends status with every list/export request and renders the server's scoped counts.
test("standalone pre-factor approval radio updates request and server counters", async () => {
    const cartableSource = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/cartable/cartable.js"), "utf8");
    const start = cartableSource.indexOf("function standalonePreFactorFilter");
    const end = cartableSource.indexOf("function cartableInvoiceFilterModel", start);
    assert.ok(start >= 0 && end > start);
    const controls = {
        "#preFactorListStage": { value: "0" },
        "#preFactorListSearch": { value: "  sample  " },
        'input[name="preFactorApprovalFilter"]:checked': { value: "1" },
        "[data-pf-list-scroll]": { scrollTop: 500 }, "[data-pf-list-cards]": {}, "[data-pf-list-count]": {}, "[data-pf-list-page]": {}, "[data-pf-list-pages]": {},
        "[data-pf-list-prev]": {}, "[data-pf-list-next]": {}, "[data-pf-list-empty]": {}
    };
    const badges = [1].map(key => ({ dataset: { pfApprovalCount: String(key) } }));
    const pane = { dataset: {}, querySelector: key => controls[key], querySelectorAll: () => badges };
    const requests = [], rendered = [];
    let version = 0;
    const context = {
        document: { getElementById: () => pane },
        window: { preFactorListFilter: { filterVar: { CusFilterChd: true } }, PreFactorChanges: {
            beginRead: () => { const own = ++version; return { isCurrent: () => own === version, signal: {} }; },
            renderList: (_, html) => rendered.push(html)
        } },
        sendApiRequest: async request => requests.push(request)
    };
    const handlers = vm.runInNewContext(cartableSource.slice(start, end) + "\n({ standalonePreFactorFilter, GetStandalonePreFactors, exportStandalonePreFactors })", context);
    const filter = handlers.standalonePreFactorFilter(2);
    assert.equal(filter.approvalStatus, 1);
    assert.equal(filter.stage, 0);
    assert.equal(Object.hasOwn(filter, "_type"), false);
    assert.equal(Object.hasOwn(filter, "pageSize"), false);
    assert.equal(filter.page, 2);
    assert.equal(filter.filt.CusFilterChd, true);
    await handlers.GetStandalonePreFactors();
    controls['input[name="preFactorApprovalFilter"]:checked'].value = "-1";
    await handlers.GetStandalonePreFactors();
    assert.equal(requests[1].data.approvalStatus, -1);
    requests[0].onSuccess({ data: { html: "stale" } });
    assert.equal(rendered.length, 0);
    requests[1].onSuccess({ data: { html: "current", count: 2, totalCount: 2, page: 1, pageSize: 50, filterCounts: { "1": 3, "-1": 2 } } });
    assert.equal(rendered[0], "current");
    assert.equal(controls["[data-pf-list-scroll]"].scrollTop, 500);
    assert.equal(badges[0].textContent, Number(3).toLocaleString("fa-IR"));
    assert.equal(controls["[data-pf-list-count]"].textContent, Number(2).toLocaleString("fa-IR"));
    assert.equal(controls["[data-pf-list-page]"].textContent, Number(1).toLocaleString("fa-IR"));
    assert.equal(controls["[data-pf-list-pages]"].textContent, Number(1).toLocaleString("fa-IR"));
    assert.equal(controls["[data-pf-list-next]"].disabled, true);
    await handlers.exportStandalonePreFactors();
    assert.equal(requests[2].data.approvalStatus, -1);
    assert.equal(Object.hasOwn(requests[2].data, "pageSize"), false);
    await handlers.GetStandalonePreFactors(true, 2);
    requests[3].onSuccess({ data: { html: "second page", count: 20, totalCount: 70, page: 2, pageSize: 50, filterCounts: { "1": 3, "-1": 70 } } });
    assert.equal(controls["[data-pf-list-scroll]"].scrollTop, 0);
    assert.equal(controls["[data-pf-list-count]"].textContent, Number(20).toLocaleString("fa-IR"));
    assert.equal(controls["[data-pf-list-pages]"].textContent, Number(2).toLocaleString("fa-IR"));
    assert.equal(controls["[data-pf-list-prev]"].disabled, false);
    assert.equal(controls["[data-pf-list-next]"].disabled, true);
});

test("module bookmarks resolve only to rendered cartable tabs", () => {
    const js = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/cartable/cartable.js"), "utf8");
    const start = js.indexOf("function resolveCartableLocation");
    const end = js.indexOf("const GetCartable =", start);
    assert.ok(start >= 0 && end > start);
    const tabs = new Set(["TDealsId", "TTransfersId", "TPreFactorsId", "TRequestAmountsId", "TInvoicesId"]);
    const context = { document: {
        getElementById: id => tabs.has(id) ? { classList: { contains: () => false } } : null,
        querySelector: () => ({ id: Array.from(tabs)[0] })
    } };
    const resolve = vm.runInNewContext(js.slice(start, end) + "\nresolveCartableLocation", context);
    assert.equal(resolve("TFinancialExpertId", "FinancialDealTab").tab, "TDealsId");
    assert.equal(resolve("TFinancialExpertId", "FinancialDealTab").sub, undefined);
    assert.equal(resolve("TManagingDirectorId", "MDTransferTab").tab, "TTransfersId");
    assert.equal(resolve("TSalesAdminId").tab, "TPreFactorsId");
    assert.equal(resolve("TFinancialExpertId", "FinancialInvoiceTab").tab, "TInvoicesId");
    assert.equal(resolve("TTaminExpertId", "TaminInvoiceTab").tab, "TInvoicesId");
    assert.equal(resolve("TTaminExpertId", "TaminPrefactorTab").tab, "TPreFactorsId");
    assert.equal(resolve("TFinancialExpertId", "FinancialRequestTab").tab, "TRequestAmountsId");
    assert.equal(resolve("TManagingDirectorId", "MDRequestAmountTab").tab, "TRequestAmountsId");
    assert.equal(resolve("TManagingDirectorId").tab, "TRequestAmountsId");
    tabs.delete("TRequestAmountsId");
    assert.equal(resolve("TFinancialExpertId").tab, "TPreFactorsId");
    assert.equal(resolve("TTaminExpertId").tab, "TPreFactorsId");
    tabs.delete("TInvoicesId");
    assert.equal(resolve("TFinancialExpertId").tab, "TPreFactorsId");
    tabs.delete("TPreFactorsId");
    assert.equal(resolve("TFinancialExpertId").tab, "TDealsId");
    assert.equal(resolve("TDealsId", "FinancialDealTab").sub, undefined);
    assert.equal(resolve("TDealsId").tab, "TDealsId");
    assert.notEqual(resolve("TTaminExpertId", "TaminInvoiceTab").tab, "TInvoicesId");
    tabs.delete("TTransfersId");
    assert.notEqual(resolve("TManagingDirectorId", "MDTransferTab").tab, "TTransfersId");
});


test("invoice filters, pagination, stale responses and permission denial", async () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/cartable/cartable.js"), "utf8");
    const start = source.indexOf("function cartableInvoiceFilterModel");
    const end = source.indexOf("function cartableRequestFilterModel", start);
    assert.ok(start >= 0 && end > start);
    const controls = {
        '[data-document-permission="Accountancy.ExportExcel"]': {},
        "#cartableInvoiceSearch": { value: "  sample  " },
        "#cartableInvoicePayType": { value: "4" },
        "input[name='cartableInvoiceFilter']:checked": { value: "1" },
        "#cartableInvoiceContent": { querySelector: () => null },
        "#cartableInvoiceCount": {},
        "[data-invoice-page]": {},
        "[data-invoice-pages]": {},
        "[data-invoice-prev]": {},
        "[data-invoice-next]": {},
        "[data-invoice-scroll]": { scrollTop: 300 }
    };
    const badges = [-1, 1, 2, 3].map(value => ({ dataset: { invoiceStatusCount: String(value) } }));
    const pane = { dataset: { page: "1" }, classList: { contains: () => false }, querySelector: key => controls[key], querySelectorAll: () => badges };
    const requests = [];
    let current = 0, allowed = true;
    const context = {
        document: { getElementById: () => pane },
        window: {
            AccessLive: { can: () => allowed },
            cartableInvoiceAdvancedFilter: { filterVar: { DateFilterChk: true, fromDate: "1405/01/01" } },
            PreFactorChanges: { beginRead: () => {
                const version = ++current;
                return { isCurrent: () => version === current };
            } }
        },
        sendApiRequest: async req => { requests.push(req); },
        updateFilterSwitchState: () => {},
        initPaymentPartial: () => {}
    };
    const { load, exportRows } = vm.runInNewContext(source.slice(start, end) + "\n({ load: GetCartableInvoices, exportRows: exportCartableInvoices })", context);
    await load(1);
    await load(2);
    assert.equal(requests[1].method, "POST");
    assert.equal(requests[1].data.serVal, "sample");
    assert.equal(Object.hasOwn(requests[1].data, "accType"), false);
    assert.equal(requests[1].data.payType, 4);
    assert.equal(requests[1].data.type, 1);
    assert.equal(requests[1].data.page, 2);
    assert.equal(requests[1].data.filt.fromDate, "1405/01/01");
    requests[0].onSuccess({ data: { html: "stale", page: 1, count: 50, totalCount: 51, pageSize: 50 } });
    assert.notEqual(controls["#cartableInvoiceContent"].innerHTML, "stale");
    const result = { data: { html: "current", page: 2, count: 1, totalCount: 51, pageSize: 50, filterCounts: { "-1": 60, "1": 51, "2": 7, "3": 2 } } };
    requests[1].onSuccess(result);
    assert.equal(pane.dataset.page, "2");
    assert.equal(badges[2].textContent, Number(7).toLocaleString("fa-IR"));
    assert.equal(controls["#cartableInvoiceContent"].innerHTML, "current");
    assert.equal(controls["[data-invoice-scroll]"].scrollTop, 0);
    assert.equal(controls["[data-invoice-next]"].disabled, true);
    assert.equal(controls["[data-invoice-prev]"].disabled, false);
    controls["[data-invoice-scroll]"].scrollTop = 100;
    await load(2);
    requests[2].onSuccess(result);
    assert.equal(controls["[data-invoice-scroll]"].scrollTop, 100);
    await exportRows();
    assert.equal(requests[3].url, "/Accountancy/CartableInvoicesExportToExcel");
    assert.equal(requests[3].responseType, "blob");
    const { page, ...listFilters } = requests[2].data;
    assert.deepEqual(JSON.parse(JSON.stringify(requests[3].data)), JSON.parse(JSON.stringify(listFilters)));
    allowed = false;
    await load(1);
    await exportRows();
    assert.equal(requests.length, 4);
});


test("unified request queue preserves batch selection across scoped paging and rejects stale results", async () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/cartable/cartable.js"), "utf8");
    const start = source.indexOf("function cartableRequestFilterModel");
    const end = source.indexOf("const GetCartableTransfers", start);
    assert.ok(start >= 0 && end > start);
    const controls = {
        "#cartableRequestSearch": { value: "  sample  " },
        "#cartableRequestKind": { value: "2" },
        "input[name='cartableRequestFilter']:checked": { value: "2" },
        "#cartableRequestContent": { querySelector: () => ({}) },
        "#cartableRequestCount": {},
        "[data-request-page]": {},
        "[data-request-pages]": {},
        "[data-request-prev]": {},
        "[data-request-next]": {},
        "[data-request-scroll]": { scrollTop: 40 },
        "#requestSelectionModeBtn": {}
    };
    const badges = [{ dataset: { requestStatusCount: "2" } }];
    let allowed = true, current = 0, cleared = 0, refreshed = 0;
    const calls = [];
    const pane = { dataset: { page: "1" }, classList: { contains: () => false },
        querySelector: key => controls[key], querySelectorAll: () => badges };
    const context = {
        document: { getElementById: () => pane },
        window: {
            AccessLive: { can: () => allowed },
            cartableRequestAdvancedFilter: { filterVar: { DateFilterChk: true } },
            PreFactorChanges: { beginRead: () => {
                const version = ++current;
                return { isCurrent: () => version === current };
            } }
        },
        requestSelection: { hideSelectionMode: () => cleared++, refresh: () => refreshed++ },
        sendApiRequest: async opts => { calls.push(opts); }
    };
    const load = vm.runInNewContext(source.slice(start, end) + "\nGetCartableRequestAmounts", context);
    await load(1);
    await load(2);
    assert.equal(cleared, 0);
    assert.equal(calls[1].url, "/RequestAmount/GetCartableRequestAmountsPartial");
    assert.equal(calls[1].data.serVal, "sample");
    assert.equal(calls[1].data.kind, 2);
    assert.equal(calls[1].data.type, 2);
    assert.equal(calls[1].data.page, 2);
    assert.equal(calls[1].data.filt.DateFilterChk, true);
    calls[0].onSuccess({ data: { html: "stale" } });
    assert.notEqual(controls["#cartableRequestContent"].innerHTML, "stale");
    calls[1].onSuccess({ data: { html: "current", page: 2, pageSize: 50, totalCount: 51, count: 1, filterCounts: { "2": 51 } } });
    assert.equal(pane.dataset.page, "2");
    assert.equal(controls["#cartableRequestContent"].innerHTML, "current");
    assert.equal(controls["[data-request-scroll]"].scrollTop, 0);
    assert.equal(controls["[data-request-next]"].disabled, true);
    assert.equal(badges[0].textContent, Number(51).toLocaleString("fa-IR"));
    assert.equal(refreshed, 1);
    assert.equal(cleared, 0);
    allowed = false;
    await load(1);
    assert.equal(calls.length, 2);
});


test("group payment stays in the chosen filter and retains selections across pages", async () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/site.js"), "utf8");
    const start = source.indexOf("class SelectionManager");
    const end = source.indexOf("class Dropdown", start);
    assert.ok(start >= 0 && end > start);
    class Element {
        constructor(id = "") {
            this.dataset = { id };
            this.listeners = {};
            const classes = new Set();
            this.classList = {
                toggle(name, force) { if (force) classes.add(name); else classes.delete(name); },
                remove: name => classes.delete(name),
                contains: name => classes.has(name)
            };
            this.checked = false;
            this.disabled = false;
        }
        addEventListener(name, fn) { this.listeners[name] = fn; }
        removeEventListener(name) { delete this.listeners[name]; }
        contains(item) { return item === this; }
        querySelector() { return null; }
        querySelectorAll() { return []; }
    }
    const root = new Element(), toggle = new Element(), bar = new Element(), all = new Element(),
        action = new Element(), cancel = new Element(), clear = new Element(), count = new Element();
    bar.querySelector = s => ({ ".select-all": all, ".selection-action-btn": action, ".cancel-selection": cancel, ".clear-selection": clear })[s];
    bar.querySelectorAll = () => [count];
    let rows = [];
    root.querySelectorAll = () => rows;
    const row = (id, eligible) => {
        const element = new Element(id), box = new Element();
        element.querySelector = () => eligible ? box : null;
        return element;
    };
    const doc = new Element();
    doc.querySelector = s => ({ "#root": root, "#bar": bar, "#toggle": toggle })[s];
    const Manager = vm.runInNewContext(source.slice(start, end) + "\nSelectionManager", { HTMLElement: Element, document: doc });
    let submitted;
    const manager = new Manager({ container: root, selectionBar: bar, toggleBtn: toggle,
        itemSelector: ".layered-card", checkboxSelector: ".card-checkbox",
        onAction: ids => { submitted = Array.from(ids); } });
    rows = [row("approval", false)];
    manager.refresh();
    doc.listeners.click({ target: toggle });
    assert.equal(manager.selectionMode, true);
    manager.selectAllItems();
    assert.equal(manager.getSelectedIds().length, 0);
    rows = [row("a", true), row("b", true)];
    manager.refresh();
    manager.selectAllItems();
    assert.equal(count.textContent, 2);
    rows = [row("c", true)];
    manager.refresh();
    assert.equal(count.textContent, 2);
    assert.equal(all.checked, false);
    manager.selectAllItems();
    assert.equal(count.textContent, 3);
    rows = [row("approval", false)];
    manager.refresh();
    assert.equal(count.textContent, 3);
    assert.equal(action.disabled, false);
    rows = [row("a", true), row("b", true)];
    manager.refresh();
    assert.equal(rows[0].querySelector().checked, true);
    assert.equal(all.checked, true);
    manager.deselectAllItems();
    await action.listeners.click();
    assert.deepEqual(submitted, ["c"]);
    cancel.listeners.click();
    assert.equal(manager.getSelectedIds().length, 0);
    assert.equal(manager.selectionMode, false);
    manager.destroy();
});

test("envelope refresh uses latest response and renders newly mounted Cartable badges", async () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/Layout.js"), "utf8");
    const start = source.indexOf("let envelopeReadVersion");
    const end = source.indexOf("const setCountChat", start);
    const badgeStart = source.indexOf("const setCountEnvelope =");
    const badgeEnd = source.indexOf("const GoToCarEnvelope", badgeStart);
    assert.ok(start >= 0 && end > start && badgeStart >= 0 && badgeEnd > badgeStart);
    const responses = [];
    const makeBadge = () => ({ textContent: "", classList: { toggle() {} } });
    const envelope = makeBadge();
    const badges = { "#TPreFactorsId .badge-count": makeBadge(), "#TInvoicesId .badge-count": makeBadge(),
        "#TRequestAmountsId .badge-count": makeBadge(), "#TTransfersId .badge-count": makeBadge() };
    let mounted = false;
    const context = {
        window: { userContext: { id: "actor" }, addEventListener() {} },
        document: { getElementById: id => id === "CountEnvelopeId" ? envelope :
            id === "CartableTabs" && mounted ? { querySelector: selector => badges[selector] } : null },
        locationTabIdEnvelope: undefined,
        sendApiRequest: () => new Promise(resolve => responses.push(resolve)),
        setCountEmail() {}, setCountChat() {}, notifyOnCountIncrease() {}
    };
    const refresh = vm.runInNewContext(source.slice(start, end) + "\n" + source.slice(badgeStart, badgeEnd) + "\nrefreshCounterCartable", context);
    const outside = refresh();
    responses[0]({ countObj: { preFactorCount: 2, requestAmountCount: 3 } });
    await outside;
    assert.equal(envelope.textContent, 5);
    assert.equal(badges["#TRequestAmountsId .badge-count"].textContent, "");
    mounted = true;
    const stale = refresh(), latest = refresh();
    responses[2]({ countObj: { invoiceCount: 4, requestAmountCount: 7 }, cartableTab: "TRequestAmountsId" });
    await latest;
    responses[1]({ countObj: { invoiceCount: 99 } });
    await stale;
    assert.equal(badges["#TRequestAmountsId .badge-count"].textContent, 7);
    assert.equal(badges["#TInvoicesId .badge-count"].textContent, 4);
    assert.equal(envelope.textContent, 11);
    assert.equal(context.locationTabIdEnvelope, "TRequestAmountsId");
    const nextUser = refresh();
    context.window.userContext.id = "another";
    responses[3]({ countObj: { invoiceCount: 88 } });
    await nextUser;
    assert.equal(envelope.textContent, 11);
});


test("payment status uses read-only child lookup and shared unframed status controls", () => {
    const view = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/Views/Accountancy/GetAllPaymentPartial.cshtml"), "utf8");
    const start = view.indexOf("case AccStatusEnum.در_دست_تایید:");
    const end = view.indexOf("case AccStatusEnum.رد_شده:", start);
    assert.ok(start >= 0 && end > start);
    const status = view.slice(start, end);
    assert.ok(status.includes('class="crm-btn crm-btn--danger" onclick="showModalNotAccept'));
    assert.ok(status.includes('showPayment(\'@item.Id\', @(item.PayType == PayTypeEnum.اعتباری ? "true" : "false"))'));
    assert.ok(status.includes('onclick="showPayment(\'@item.Id\')">منتقل شده'));
    assert.ok(status.includes('class="crm-action-icon" aria-label="لغو وصول"'));
    assert.ok(status.includes('class="crm-action-icon" aria-label="لغو انتقال"'));
    assert.ok(status.includes('class="crm-action-icon" aria-label="بازگشت"'));
    assert.ok(!status.includes("ShowEditVosolInvoiceModal"));
    assert.ok(!status.includes("ShowEditTransferInvoiceModal"));
    assert.ok(!status.includes(">×</button>"));
});


test("transferred cheque settlement displays persisted transfer and never edits it", async () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/accountancy.js"), "utf8");
    const start = source.indexOf("const ShowVosolCheckInvoiceModal =");
    const end = source.indexOf("function closeModalVosolInvoice()", start);
    assert.ok(start >= 0 && end > start);
    const make = () => {
        const classes = new Set();
        return { value: "", required: false, disabled: false, textContent: "",
            classList: { toggle(name, flag) { if (flag) classes.add(name); else classes.delete(name); },
                contains: name => classes.has(name) },
            dispatchEvent() {} };
    };
    const bank = make(), bankWrapper = make(), transfer = make(), beneficiary = make(), recipient = make(), amount = make(), date = make();
    const controls = {
        "select[name='bankAccountId']": bank,
        "input[name='reciveAmount']": amount,
        "input[name='vosolDate']": date,
        ".toBankAccountWrapperSelect": bankWrapper,
        ".transferDetailsWrapper": transfer,
        "[data-transfer-beneficiary]": beneficiary,
        "[data-transfer-recipient]": recipient
    };
    let record = { credit: 213000, vosolDate: "1405/09/10", accountancyTransfer: { beneficiary: "recipient company", toName: "recipient name" } };
    let bankLoads = 0, suspended = 0;
    const calls = [];
    const ctx = {
        checkAccId: undefined, window: {},
        getAccountancy: async () => ({ accData: record }),
        document: { getElementById: () => ({ querySelector: key => controls[key] }),
            querySelector: key => key.endsWith(".transferDetailsWrapper") ? transfer : bank },
        getAllBankAccounts: async () => { bankLoads++; },
        suspendPaymentListModal: () => suspended++, ModalToggle() {},
        Event: class {},
        mySer: { CheckValidForm: async () => true, convertFormToJSON: () => ({ reciveAmount: 213000, vosolDate: date.value, bankAccountId: "stale" }) },
        bankAccountSelectionText: () => "company bank",
        sendApiRequest: async req => { calls.push(req); }
    };
    const {open, submit} = vm.runInNewContext(source.slice(start, end) + "\n({open:ShowVosolCheckInvoiceModal,submit:submitVosolInvoice})", ctx);
    bank.value = "stale";
    await open("transferred");
    assert.equal(bankLoads, 0);
    assert.equal(bank.disabled, true);
    assert.equal(bank.required, false);
    assert.equal(bankWrapper.classList.contains("d-none"), true);
    assert.equal(transfer.classList.contains("d-none"), false);
    assert.equal(beneficiary.textContent, "recipient company");
    assert.equal(recipient.textContent, "recipient name");
    await submit();
    assert.equal(calls.length, 1);
    assert.equal(calls[0].url, "/Factor/VosolCheckInvoice");
    assert.equal(calls[0].data.id, "transferred");
    assert.equal(calls[0].data.bankAccountId, null);
    assert.equal(calls[0].data.bankAccountTxt, null);
    record = { credit: 100, vosolDate: "", bankAccountId: "active-bank" };
    await open("ordinary");
    assert.equal(bankLoads, 1);
    assert.equal(bank.disabled, false);
    assert.equal(bank.required, true);
    assert.equal(transfer.classList.contains("d-none"), true);
    assert.equal(beneficiary.textContent, "—");
    await submit();
    assert.equal(calls.length, 2);
    assert.equal(calls[1].data.bankAccountId, "active-bank");
    assert.equal(calls[1].data.bankAccountTxt, "company bank");
    assert.equal(suspended, 2);
});
