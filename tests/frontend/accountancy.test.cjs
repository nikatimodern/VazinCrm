const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const test = require("node:test");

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
            querySelector: key => key.startsWith("#accessLiveToken") ? { value: "csrf-test" } : key.endsWith(".transferDetailsWrapper") ? transfer : bank },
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
    assert.equal(calls[0].method, "POST");
    assert.equal(calls[0].headers.RequestVerificationToken, "csrf-test");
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


test("cheque reversal requests require POST and the existing antiforgery token", async () => {
    const source = fs.readFileSync(path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd/wwwroot/js/accountancy.js"), "utf8");
    const start = source.indexOf("async function removeVosolInvoice(");
    const end = source.indexOf("async function showPayment(", start);
    assert.ok(start >= 0 && end > start);
    const calls = [];
    let allowed = true;
    const context = {
        window: { AccessLive: { can: () => allowed } },
        document: { querySelector: () => ({ value: "csrf-test" }) },
        sendApiRequest: async request => calls.push(request),
        refreshInvoiceSuccess() {}, toastifyError() {}
    };
    const handlers = vm.runInNewContext(source.slice(start, end) + "\n({removeVosolInvoice,removeTransferInvoice})", context);
    await handlers.removeVosolInvoice("receipt");
    await handlers.removeTransferInvoice("transfer");
    assert.equal(calls.length, 2);
    assert.equal(calls[0].url, "/Accountancy/RemoveVosolInvoice");
    assert.equal(calls[1].url, "/Accountancy/RemoveTransferInvoice");
    for (const call of calls) {
        assert.equal(call.method, "POST");
        assert.equal(call.headers.RequestVerificationToken, "csrf-test");
    }
    allowed = false;
    await handlers.removeVosolInvoice("denied");
    await handlers.removeTransferInvoice("denied");
    assert.equal(calls.length, 2);
});
