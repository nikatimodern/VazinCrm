const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const test = require("node:test");

test("module bookmarks resolve only to rendered cartable tabs", () => {
    const js = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/cartable/cartable.js"), "utf8");
    const start = js.indexOf("function resolveCartableLocation");
    const end = js.indexOf("const GetCartable =", start);
    assert.ok(start >= 0 && end > start);
    const tabs = new Set(["TDealsId", "TTransfersId", "TPrefactorFactorId", "TPreFactorsId", "TRequestAmountsId", "TInvoicesId"]);
    const context = { document: {
        getElementById: id => (tabs.has(id) || (tabs.has("TPrefactorFactorId") && ["allPreFactorTab", "allFactorTab"].includes(id))) ? { classList: { contains: () => false } } : null,
        querySelector: () => ({ id: Array.from(tabs)[0] })
    } };
    const resolve = vm.runInNewContext(js.slice(start, end) + "\nresolveCartableLocation", context);
    assert.equal(resolve("TFinancialExpertId", "FinancialDealTab").tab, "TDealsId");
    assert.equal(resolve("TFinancialExpertId", "FinancialDealTab").sub, undefined);
    assert.equal(resolve("TManagingDirectorId", "MDTransferTab").tab, "TTransfersId");
    assert.equal(resolve("TSalesAdminId").tab, "TPrefactorFactorId");
    assert.equal(resolve("TFinancialExpertId", "FinancialInvoiceTab").tab, "TInvoicesId");
    assert.equal(resolve("TTaminExpertId", "TaminInvoiceTab").tab, "TInvoicesId");
    assert.equal(resolve("TTaminExpertId", "TaminPrefactorTab").tab, "TPrefactorFactorId");
    assert.equal(resolve("TFinancialExpertId", "FinancialRequestTab").tab, "TRequestAmountsId");
    assert.equal(resolve("TManagingDirectorId", "MDRequestAmountTab").tab, "TRequestAmountsId");
    assert.equal(resolve("TManagingDirectorId").tab, "TRequestAmountsId");
    tabs.delete("TRequestAmountsId");
    assert.equal(resolve("TFinancialExpertId").tab, "TPrefactorFactorId");
    assert.equal(resolve("TTaminExpertId").tab, "TPrefactorFactorId");
    tabs.delete("TInvoicesId");
    assert.equal(resolve("TFinancialExpertId").tab, "TPrefactorFactorId");
    assert.equal(resolve("TPreFactorsId").tab, "TPrefactorFactorId");
    assert.equal(resolve("TPreFactorsId").sub, "allPreFactorTab");
    assert.equal(resolve("TTaminExpertId", "TaminPrefactorTab").sub, "allPreFactorTab");
    assert.equal(resolve("TPrefactorFactorId", "allFactorTab").sub, "allFactorTab");
    tabs.delete("TPreFactorsId");
    assert.equal(resolve("TPreFactorsId").tab, "TPrefactorFactorId");
    tabs.delete("TPrefactorFactorId");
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

test("envelope refresh coalesces overlapping reads and renders newly mounted Cartable badges", async () => {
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
    const burst = Array.from({ length: 10 }, () => refresh());
    assert.equal(responses.length, 2, "only one in-flight request");
    responses[1]({ countObj: { invoiceCount: 99 } });
    // The test executes a VM-context async function with a host Promise;
    // cross-realm promise adoption can take more than one microtask.
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(responses.length, 3, "one trailing read for the whole burst");
    assert.equal(envelope.textContent, 5, "invalidated response not rendered");
    responses[2]({ countObj: { invoiceCount: 4, requestAmountCount: 7 }, cartableTab: "TRequestAmountsId" });
    await Promise.all([stale, latest, ...burst]);
    assert.equal(badges["#TRequestAmountsId .badge-count"].textContent, 7);
    assert.equal(badges["#TInvoicesId .badge-count"].textContent, 4);
    assert.equal(envelope.textContent, 11);
    assert.equal(context.locationTabIdEnvelope, "TRequestAmountsId");
    const nextUser = refresh();
    context.window.userContext.id = "another";
    const newAccount = refresh();
    assert.equal(responses.length, 5, "a different account never waits for the old request");
    responses[4]({ countObj: { invoiceCount: 8 } });
    await newAccount;
    responses[3]({ countObj: { invoiceCount: 88 } });
    await nextUser;
    assert.equal(envelope.textContent, 8);
    const failed = refresh();
    responses[5](null);
    await failed;
    const retry = refresh();
    responses[6]({ countObj: { preFactorCount: 1 } });
    await retry;
    assert.equal(envelope.textContent, 1);
});


test("combined cartable refresh uses the requested page and preserves all filters", async () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/cartable/cartable.js"), "utf8");
    const start = source.indexOf("function initCartablePreFactorList");
    const end = source.indexOf("function cartableInvoiceFilterModel", start);
    const controls = {
        "#combinedPreFactorListStage": { value: "5" },
        "#searchId": { value: " 123 " },
        'input[name="financeFilter"]:checked': { value: "6" },
        'input[name="combinedPreFactorApprovalFilter"]:checked': { value: "1" },
        "[data-pf-list-cards]": {}, "[data-pf-list-count]": {},
        "[data-pf-list-page]": {}, "[data-pf-list-pages]": {},
        "[data-pf-list-prev]": {}, "[data-pf-list-next]": {},
        "[data-pf-list-empty]": {}, "[data-pf-list-scroll]": { scrollTop: 40 }
    };
    const pane = { dataset: { page: "1" }, querySelector: key => controls[key], querySelectorAll: () => [] };
    const requests = [];
    let version = 0, allowed = true, selectionSyncs = 0;
    const context = {
        document: { getElementById: id => id === "allPreFactorTab-pane" ? pane : null },
        window: { AccessLive: { can: () => allowed }, PreFactorChanges: {
            beginRead: () => { const readVersion = ++version; return { isCurrent: () => readVersion === version }; },
            renderList: (container, html) => { container.html = html; }
        }},
        varList: { filterVar: { DateFilterChk: true } },
        syncCombinedPreFactorSelection: () => selectionSyncs++,
        sendApiRequest: request => new Promise(resolve => requests.push({ ...request, resolve }))
    };
    const api = vm.runInNewContext(source.slice(start, end) + "\n({ load: GetPreFactorPartial, page: cartablePreFactorPage, model: combinedPreFactorFilter, exportRows: exportCartablePreFactorList })", context);
    const first = api.load(true, 2);
    assert.equal(api.page(pane), 2);
    const refresh = api.load(false, api.page(pane));
    assert.equal(requests[1].data.page, 2);
    assert.equal(requests[1].data._type, 6);
    assert.equal(requests[1].data.stage, 5);
    assert.equal(requests[1].data.approvalStatus, 1);
    assert.equal(requests[1].data.standalone, false);
    assert.equal(requests[1].data.serVal, "123");
    assert.equal(requests[1].data.filt.DateFilterChk, true);
    requests[0].onSuccess({ data: { html: "stale" } });
    requests[0].resolve();
    await first;
    assert.equal(api.page(pane), 2);
    assert.equal(controls["[data-pf-list-cards]"].html, undefined);
    requests[1].onSuccess({ data: { html: "current", page: 2, count: 1, totalCount: 51, pageSize: 50 } });
    requests[1].resolve();
    await refresh;
    assert.equal(pane.dataset.page, "2");
    assert.equal(pane.dataset.requestedPage, undefined);
    assert.equal(selectionSyncs, 1);
    assert.equal(controls["[data-pf-list-next]"].disabled, true);
    assert.equal(controls["[data-pf-list-scroll]"].scrollTop, 0);
    const exporting = api.exportRows(api.model());
    assert.equal(requests[2].url, "/Cartable/PrefactorExportToExcel");
    assert.equal(requests[2].data._type, 6);
    assert.equal(requests[2].data.stage, 5);
    requests[2].resolve();
    await exporting;
    allowed = false;
    await api.load();
    await api.exportRows(api.model());
    assert.equal(requests.length, 3);
});


test("combined factor selection survives busy buttons and re-rendered cards", () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/factor.js"), "utf8");
    const start = source.indexOf("function syncCombinedPreFactorSelection()");
    const end = source.indexOf("async function refreshChangedPreFactorInvoices", start);
    const makeButton = (id, disabled, busy) => {
        const card = { classList: { toggle: (key, value) => card[key] = value } };
        const label = { classList: { toggle: (key, value) => label[key] = value } };
        const button = {
            dataset: { pfId: id }, disabled, card, label,
            getAttribute: name => name === "aria-busy" && busy ? "true" : null,
            setAttribute: (key, value) => button[key] = value,
            closest: selector => selector === ".InfoDataItem_Prefactor" ? card : { querySelector: () => label }
        };
        return button;
    };
    const selected = makeButton("ABC", true, true);
    const other = makeButton("def", false, false);
    const unavailable = makeButton("abc", true, false);
    const context = {
        currentFactorContext: { combined: true, id: "abc" },
        document: { querySelectorAll: () => [selected, other, unavailable] }
    };
    vm.runInNewContext(source.slice(start, end) + "\nsyncCombinedPreFactorSelection();", context);
    assert.equal(selected["aria-pressed"], "true");
    assert.equal(selected.card.SelectedPf, true);
    assert.equal(selected.label["d-none"], false);
    assert.equal(other["aria-pressed"], "false");
    assert.equal(unavailable["aria-pressed"], "false");
});


test("pending pre-factor badge belongs only to the combined cartable tab", () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/Layout.js"), "utf8");
    const start = source.indexOf("const setCountEnvelope =");
    const end = source.indexOf("const GoToCarEnvelope =", start);
    const badges = new Map(["TPrefactorFactorId", "TInvoicesId", "TRequestAmountsId", "TTransfersId"].map(id =>
        [`#${id} .badge-count`, { textContent: "", classList: { toggle: () => {} } }]));
    const header = { textContent: "", classList: { toggle: () => {} } };
    const queries = [];
    const context = {
        document: { getElementById: id => id === "CountEnvelopeId" ? header : id === "CartableTabs" ?
            { querySelector: key => { queries.push(key); return badges.get(key); } } : null },
        locationTabIdEnvelope: "TPrefactorFactorId",
        notifyOnCountIncrease: () => {}
    };
    const setCount = vm.runInNewContext(source.slice(start, end) + "\nsetCountEnvelope", context);
    setCount({ preFactorCount: 71, invoiceCount: 3, requestAmountCount: 2, transferCount: 1 });
    assert.equal(header.textContent, 77);
    assert.equal(badges.get("#TPrefactorFactorId .badge-count").textContent, 71);
    assert.equal(queries.includes("#TPreFactorsId .badge-count"), false);
    setCount({});
    assert.equal(badges.get("#TPrefactorFactorId .badge-count").textContent, "");
});
