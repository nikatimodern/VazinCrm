let pfactorID = null;
let factorID = null;
let Invo_id = null;
let Invo_type = null;
let InvoiceType = null;
let invoicePassType = null;
let invoiceSharedPreFactor = false;
let invoiceReadVersion = 0;
let invoiceListRealizedDepositsOnly = false;
let AccType = null;

let AccParentId = null;
let isEditInvoiceModal = false;
let invoiceItemId;

window.SanadPayList = [];

document.addEventListener("change", (e) => {
    if (e.target.matches("#InvoiceModalId input[type='radio'][name='payType']")) {
        const type = Number(e.target.value);
        if (type === 3) {
            document.getElementById("SanadParId")?.classList.remove("AlertReqRadio");
        }
        PayFormChange("InvoiceModalId", type);
    } else if (e.target.matches("#AttachInvoiceModalId input[type='radio'][name='payTypeAttach']")) {
        PayAttachFormChange(Number(e.target.value));
    }
});

const initPaymentPartial = (type, internalScroll = true) => {
    const isMobile = window.innerWidth < 767;
    $(`#allPaymentTable${type}`).DataTable({
        paging: false,
        ...(internalScroll ? { scrollCollapse: true, scrollY: "calc(100dvh - 400px)" } : {}),
        responsive: true,
        ordering: false,
        searching: false,
        language: languageDatatable,
        columnDefs: [
            {
                targets: "_all",
                render: data => typeof data === "string" ? (data.trim() || "-") : (data ?? "-"),
            },
        ],
        columns: type === 55 || type === 56
            ? [
                { responsivePriority: 4 },
                { responsivePriority: 9 },
                { responsivePriority: 1 },
                { responsivePriority: 3 },
                { responsivePriority: 5 },
                { responsivePriority: 2 },
                { responsivePriority: 7 },
                { responsivePriority: 8 },
                { responsivePriority: isMobile ? 9 : 1 },
                { responsivePriority: isMobile ? 10 : 1 },
            ] :
            [
                { responsivePriority: 7 },
                { responsivePriority: 6 },
                { responsivePriority: 3 },
                { responsivePriority: 4 },
                { responsivePriority: 5 },
                { responsivePriority: 8 },
                { responsivePriority: 2 },
                { responsivePriority: 1 },
            ],
        layout: null,
    });
};

const initWalletPartial = () => {
    $(`#allWalletTable`).DataTable({
        paging: false,
        scrollCollapse: true,
        scrollY: "calc(100dvh - 400px)",
        responsive: true,
        ordering: false,
        searching: false,
        language: languageDatatable,
        columns:
            [
                { responsivePriority: 6 },
                { responsivePriority: 7 },
                { responsivePriority: 3 },
                { responsivePriority: 2 },
                { responsivePriority: 4 },
                { responsivePriority: 8 },
                { responsivePriority: 1 },
                { responsivePriority: 5 },
            ],
        layout: null,
    });
};


const RefreshDataInvoice = async (id = Invo_id, type = Invo_type) => {

    if (!id) return;
    const version = ++invoiceReadVersion;
    const passType = invoicePassType;
    FLshowLoading();
    
    const [amountData, paymentData] = await Promise.all([
        invoiceListRealizedDepositsOnly ? Promise.resolve("") : getAllAmountPartial(id, type),
        getAllPaymentPartial(id, type, invoicePassType,
            invoiceListRealizedDepositsOnly, invoiceListRealizedDepositsOnly),
    ]);
    
    if (!paymentData || version !== invoiceReadVersion || Invo_id !== id || Invo_type !== type || !document.getElementById("PayContentId")) {
        FLshowLoading(false);
        return false;
    }
    const paymentContent = document.getElementById("PayContentId");
    paymentContent.innerHTML = paymentData.html;
    document.getElementById("PayContentSumId").innerHTML = amountData;

    const bulkActions = document.getElementById("invoiceListBulkActions");
    if (bulkActions) {
        bulkActions.replaceChildren();
        const sendAllButton = paymentContent.querySelector("#changeStatusAllAccBtn");
        if (sendAllButton) {
            const footer = sendAllButton.parentElement;
            bulkActions.append(sendAllButton);
            if (footer?.childElementCount === 0) footer.remove();
        }
        bulkActions.classList.toggle("d-none", !sendAllButton);
    }
    
    initPaymentPartial(passType);
    
    if (paymentData.data?.customerId) {
        customerId = paymentData.data.customerId;
    }
    FLshowLoading(false);
    return true;
};

const getAllAmountPartial = async (id, type) => { //type{1=prefactor 2=Factor 3=deal 4=customer}
    return await sendApiRequest({
        url: "/Accountancy/GetAllAmountPartial",
        params: { type, id },
        showLoading: false,
    });
};

const getAllPaymentPartial = async (id, type, passType, depositsOnly = false, realizedDepositsOnly = false, returnsOnly = false) => {
    return await sendApiRequest({
        url: "/Accountancy/GetAllPaymentPartial",
        params: { type, id, passType, depositsOnly, realizedDepositsOnly, returnsOnly },
        showLoading: false,
    });
};

const ShowModalCustomerListInvoice = async () => {
    await ShowModalListInvoice(customerId, 5, null, 1, false);
};

const ShowModalInvoiceWallet = async () => {
    await ShowModalListInvoice(customerId, 4, null, 1, true);
};


const cancelModalWallet = async () => {
    ModalToggle("#WalletListModalId", "hide");
    await ShowModalInvoice(1);
};


const CheckWallet = async () => {
    return await sendApiRequest({
        url: "/Accountancy/CheckWallet",
        params: { cusId: customerId },
        showLoading: false,
    });
};

const getAndShowWalletModal = async () => {
    await sendApiRequest({
        url: "/Accountancy/GetWalletPartialIfAny",
        params: { cusId: customerId, pfId: pfactorID },
        onSuccess: (res) => {
            document.getElementById("WalletContentId").innerHTML = res.data;
            initWalletPartial();
            
            ModalToggle("#WalletListModalId");
        },
    });
};

const addInvoiceWalletToPf = async (id) => {
    if (window.AccessLive?.can("Accountancy", "useWallet") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    const token = document.querySelector('#WalletContentId input[name="__RequestVerificationToken"]')?.value;
    if (!token) return;
    await sendApiRequest({
        method: "POST",
        url: "/Accountancy/AddInvoiceWalletToPf",
        params: { id, pfId: pfactorID },
        headers: { RequestVerificationToken: token },
        successMsg: null,
        onSuccess: async () => {
            ModalToggle("#WalletListModalId", "hide");
            await refreshInvoiceSuccess();
        },
    });
};

let checkAccId;
let transferBeneficiaryOptions;
async function initTransferBeneficiarySelect(select, selectedValue = "") {
    if (!select) return;
    if (!transferBeneficiaryOptions) {
        transferBeneficiaryOptions = getCustomersList().then(customers => {
            if (!Array.isArray(customers)) throw new Error("Could not load customers.");
            return customers.map(customer => {
                const text = [customer.companyName, customer.agentName, customer.customerCode]
                    .filter(value => value !== null && value !== undefined && String(value).trim() !== "")
                    .join(" - ");
                return { value: customer.id, text };
            }).filter(option => option.value);
        }).catch(error => {
            transferBeneficiaryOptions = null;
            throw error;
        });
    }
    const options = await transferBeneficiaryOptions;
    if (!select.tomselect) {
        new TomSelect(select, {
            options,
            valueField: "value",
            labelField: "text",
            searchField: "text",
            maxItems: 1,
            maxOptions: null,
            openOnFocus: true,
            placeholder: "انتخاب یا جستجوی شخص...",
            dropdownParent: "body",
        });
        select.tomselect.dropdown.style.zIndex = "2000";
    }
    if (selectedValue && !select.tomselect.options[selectedValue]) {
        select.tomselect.addOption({ value: selectedValue, text: selectedValue });
    }
    select.tomselect.setValue(selectedValue, true);
}
function transferBeneficiarySelection(select) {
    const value = select?.value ?? "";
    return {
        customerId: /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value) ? value : null,
        beneficiary: select?.tomselect?.options[value]?.text ?? value,
    };
}

const ShowVosolCheckInvoiceModal = async (itemId) => {
    const result = await getAccountancy(itemId);
    const acc = result?.accData;
    if (!acc) return;
    checkAccId = itemId;

    const vosolModal = document.getElementById("InvoiceVosolModalId");
    const transfer = acc.accountancyTransfer;
    const isTransferred = Boolean(transfer && !transfer.isDeleted);
    const bankAccountSelect = vosolModal.querySelector("select[name='bankAccountId']");

    vosolModal.querySelector("input[name='reciveAmount']").value = Number(acc.credit ?? 0).toLocaleString();
    vosolModal.querySelector("input[name='vosolDate']").value = acc.vosolDate ?? "";
    vosolModal.querySelector(".toBankAccountWrapperSelect").classList.toggle("d-none", isTransferred);
    vosolModal.querySelector(".transferDetailsWrapper").classList.toggle("d-none", !isTransferred);
    vosolModal.querySelector("[data-transfer-beneficiary]").textContent = isTransferred ? transfer.beneficiary || "—" : "—";
    vosolModal.querySelector("[data-transfer-recipient]").textContent = isTransferred ? transfer.toName || "—" : "—";

    bankAccountSelect.disabled = isTransferred;
    bankAccountSelect.required = !isTransferred;
    if (!isTransferred) {
        await getAllBankAccounts([{ element: "#InvoiceVosolModalId select[name='bankAccountId']", type: [1], historicalId: acc.vosoled ? acc.bankAccountId : null, historicalText: acc.bankAccountTxt }]);
        bankAccountSelect.value = acc.bankAccountId ?? "";
        bankAccountSelect.dispatchEvent(new Event("change", { bubbles: true }));
    } else {
        bankAccountSelect.value = "";
    }

    suspendPaymentListModal();
    ModalToggle("InvoiceVosolModalId", "show");
};

async function submitVosolInvoice() {
    if (window.AccessLive?.can("Accountancy", "settle") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    if (!await mySer.CheckValidForm("PayFactorVosolFormId")) return;
    const bankAccountSelect = document.querySelector("#InvoiceVosolModalId [name='bankAccountId']");
    const isTransferred = !document.querySelector("#InvoiceVosolModalId .transferDetailsWrapper").classList.contains("d-none");
    // Transfer is already persisted. Settling the cheque must not create/edit it.
    const model = {
        ...mySer.convertFormToJSON("PayFactorVosolFormId"),
        id: checkAccId,
        bankAccountId: isTransferred ? null : bankAccountSelect.value || null,
        bankAccountTxt: isTransferred ? null : bankAccountSelectionText(bankAccountSelect) || null,
    };

    await sendApiRequest({
        url: "/Factor/VosolCheckInvoice",
        method: "POST",
        headers: { RequestVerificationToken: document.querySelector("#accessLiveToken input[name='__RequestVerificationToken']")?.value },
        data: model,
        onSuccess: async () => {
            closeModalVosolInvoice();
            await refreshInvoiceSuccess();
        },
    });
}

function closeModalVosolInvoice() {
    mySer.emptyForm("PayFactorVosolFormId");
    ModalToggle("InvoiceVosolModalId", "hide");
    restorePaymentListModal();
}


const ShowVosolEtebariInvoiceModal = async (parentId, pfId, original = null) => {
    suspendPaymentListModal();
    AccParentId = parentId;
    InvoiceType = 1;
    pfactorID = pfId;
    
    document.getElementById("DivEtebariId")?.classList.add("d-none");
    
    await ShowModalInvoice(1, original);
};

const ShowVosolInvoiceModal = async (itemId, pfId, payType, isTransfered, original = null) => {
    if (payType === 2) { // چکی
        await ShowVosolCheckInvoiceModal(itemId);
    } else {
        await ShowVosolEtebariInvoiceModal(itemId, pfId, original);
    }
};

/* --------------------- InvoiceTransfer --------------------- */

let invoiceTransferId;
let suspendedPaymentListModal = false;

function suspendPaymentListModal() {
    const modal = document.getElementById("customerDepositsModal");
    if (!modal || !modal.classList.contains("show")) return;
    suspendedPaymentListModal = true;
    ModalToggle(modal, "hide");
}

function restorePaymentListModal() {
    if (!suspendedPaymentListModal) return;
    suspendedPaymentListModal = false;
    ModalToggle("customerDepositsModal", "show");
}

async function ShowTransferInvoiceModal(itemId) {
    suspendPaymentListModal();
    invoiceTransferId = itemId;
    await initTransferBeneficiarySelect(document.querySelector("#InvoiceTransferFormId select[name='beneficiary']"));
    ModalToggle("InvoiceTransferModalId");
}
async function submitTransferInvoice() {
    if (window.AccessLive?.can("Accountancy", "transfer") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    if (!await mySer.CheckValidForm("InvoiceTransferFormId")) return;
    const model = {
        ...mySer.convertFormToJSON("InvoiceTransferFormId"),
        accountancyId: invoiceTransferId,
    };
    Object.assign(model, transferBeneficiarySelection(document.querySelector("#InvoiceTransferFormId select[name='beneficiary']")));
    
    await sendApiRequest({
        url: "/Accountancy/AddAccountancyTransfer",
        method: "POST",
        headers: { RequestVerificationToken: document.querySelector("#accessLiveToken input[name='__RequestVerificationToken']")?.value },
        data: model,
        onSuccess: async () => {
            closeModalTransferInvoice();
            await refreshInvoiceSuccess();
        },
    });
}

function closeModalTransferInvoice() {
    mySer.emptyForm("InvoiceTransferFormId");
    ModalToggle("InvoiceTransferModalId", "hide");
    restorePaymentListModal();
}


const ShowPreFactorInvoiceList = (id, serial, hideAddInvoiceBtns = false) =>
    ShowModalListInvoice(id, 1, serial, 2, hideAddInvoiceBtns, false, true);

const ShowModalListInvoice = async (id, type, ser, passType, hideAddInvoiceBtns = false, realizedDepositsOnly = false, sharedPreFactor = false) => {
    if (!document.getElementById("InvoiceListModalId")) return;
    invoiceSharedPreFactor = sharedPreFactor && type === 1;
    invoicePassType = passType;
    invoiceListRealizedDepositsOnly = realizedDepositsOnly;
    
    Invo_id = id;
    Invo_type = type;
    
    if (!await RefreshDataInvoice(id, type)) return;
    if (type === 1) { //PreFactor
        pfactorID = id;
        InvoiceType = 1;
        document.getElementById("TitleListInvoiceId").innerText = "صورت‌حساب های پیش‌فاکتور " + ser;
    } else if (type === 2) { //Factor
        factorID = id;
        InvoiceType = 2;
        document.getElementById("TitleListInvoiceId").innerText = "واریزی های فاکتور شماره " + ser;
    } else if (type === 3) { //Deal
        InvoiceType = 1;
    } else if (type === 4) { //Wallet
        InvoiceType = 1;
        document.getElementById("TitleListInvoiceId").innerText = "کیف پول";
    } else if (type === 5) { //Customer
        InvoiceType = 1;
        document.getElementById("TitleListInvoiceId").innerText = "صورت‌حساب های مشتری";
    }
    
    document.getElementById("addInvoiceBtns")?.classList.toggle("d-none", hideAddInvoiceBtns); // نمایش یا عدم نمایش دکمه های واریزی و برگشتی
    /*if (!hideAddInvoiceBtns) {
        document.querySelector("#addInvoiceBtns .deposit-btn")?.classList.toggle("d-none", passType === 5); // کارتابل مالی دکمه واریزی نمایش داده نشود فقط برگشتی نمایش داده شود
    }*/
    
    enableMomentumScroll(document.querySelector("#InvoiceListModalId .invoice-list-body"));
    ModalToggle("#InvoiceListModalId", "show");
};


const ShowModalAddInvoice = async () => {
    if (window.AccessLive?.can("Accountancy", "create") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    const hasWallet = await CheckWallet();
    
    if (hasWallet) {
        await getAndShowWalletModal();
        return;
    }
    
    await ShowModalInvoice(1);
};


const ShowModalInvoice = async (acType = 1, original = null) => {
    AccType = acType;
    await getAllBankAccounts([{ element: "#InvoiceModalId select[name='bankAccountId']", type: [1], historicalId: original?.bankAccountId, historicalText: original?.bankAccountTxt }]);
    
    const invoiceModalElm = document.getElementById("InvoiceModalId");
    if (AccType === 1) {
        invoiceModalElm.querySelector(".modalHeader-invoice").innerText = InvoiceType === 1 ? "ثبت واریزی" : "ثبت واریز";
        invoiceModalElm.classList.add("deposit-mode");
        invoiceModalElm.classList.remove("backward-mode");
    } else if (AccType === 2) {
        invoiceModalElm.querySelector(".modalHeader-invoice").innerText = "برگشت مبلغ";
        invoiceModalElm.classList.remove("deposit-mode");
        invoiceModalElm.classList.add("backward-mode");
        invoiceModalElm.querySelector("#DivEtebariId")?.classList.add("d-none");
    }
    
    document.querySelector("#InvoiceModalId input[name='reciveDate']").value = await todayDate();
    
    ModalToggle(invoiceModalElm);
};

async function getAccountancy(id, parent) {
    return await sendApiRequest({
        url: "/Accountancy/getAccountancy",
        params: { id, parent },
    });
}

const ShowEditModalInvoice = async (id) => {
    if (window.AccessLive?.can("Accountancy", "edit") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    FLshowLoading();
    try {
        const result = await getAccountancy(id);
        if (!result?.accData) return;
        if (result.capabilities?.canEdit !== true) {
            toastifyError("این صورتحساب با وضعیت یا دسترسی فعلی قابل ویرایش نیست.");
            return;
        }
        const data = result.accData;
    
        isEditInvoiceModal = true;
        invoiceItemId = id;
        InvoiceType = data.invoiceType;
    
        if (InvoiceType === 1) {
            pfactorID = data.pfid;
        } else if (InvoiceType === 2) {
            factorID = data.fid;
        }
    
        if (data.parentId) {
            await ShowVosolInvoiceModal(data.parentId, data.pfid, data.payType, undefined, data);
        } else {
            await ShowModalInvoice(data.accType, data);
        }
    
        data.reciveAmount = data.accType === 2 ? data.backWard : data.credit;
        mySer.convertJsonToForm(data, "PayFactorFormId");
    
        PayFormChange("InvoiceModalId", data.payType);
    
        document.getElementById("DivShowSanadPar").innerHTML = "";
        window.SanadPayList = result.listAttach;
        FileUpReload("upSanadPay");
    } finally {
        FLshowLoading(false);
    }
};


async function removeVosolInvoice(id) {
    if (window.AccessLive?.can("Accountancy", "settle") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    await sendApiRequest({
        url: "/Accountancy/RemoveVosolInvoice",
        method: "POST",
        headers: { RequestVerificationToken: document.querySelector("#accessLiveToken input[name='__RequestVerificationToken']")?.value },
        params: { id: id },
        onSuccess: () => {
            refreshInvoiceSuccess();
        },
    });
}
async function removeTransferInvoice(id) {
    if (window.AccessLive?.can("Accountancy", "transfer") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    await sendApiRequest({
        url: "/Accountancy/RemoveTransferInvoice",
        method: "POST",
        headers: { RequestVerificationToken: document.querySelector("#accessLiveToken input[name='__RequestVerificationToken']")?.value },
        params: { id: id },
        onSuccess: () => {
            refreshInvoiceSuccess();
        },
    });
}

let accountancyDetailsRequestVersion = 0;

async function showAccountancyDetails(id, parent = false) {
    const modal = document.getElementById("AccountancyDetailsModalId");
    if (!modal) return;
    const version = ++accountancyDetailsRequestVersion;
    const data = await getAccountancy(id, parent);
    if (!data?.accData || version !== accountancyDetailsRequestVersion) return;

    const accountancy = data.accData;
    const payType = Number(accountancy.payType);
    const isReturn = Number(accountancy.accType) === 2;
    const isCheque = payType === 2;
    const isBarter = payType === 4;
    const transfer = isCheque ? accountancy.accountancyTransfer : null;
    const hasBankId = !!accountancy.bankAccountId &&
        accountancy.bankAccountId !== "00000000-0000-0000-0000-000000000000";
    const showBank = payType === 1 || isBarter ||
        (isCheque && !transfer && accountancy.vosoled && (hasBankId || !!accountancy.bankAccountTxt));

    // The historical account label belongs to this authorized statement. Only
    // resolve its exact ID for older records that have no saved label.
    let bankText = accountancy.bankAccountTxt;
    if (showBank && hasBankId && !bankText?.trim()) {
        const accounts = await getAllBankAccountsJson(false, 1);
        if (version !== accountancyDetailsRequestVersion) return;
        bankText = Array.isArray(accounts)
            ? accounts.find(bank => bank.type === 1 &&
                String(bank.value).toLowerCase() === String(accountancy.bankAccountId).toLowerCase())?.accountName
            : null;
        bankText ||= "حساب بانکی قبلی";
    }

    const value = (key, text) => {
        modal.querySelector(`[data-accountancy-value="${key}"]`).textContent =
            text == null || String(text).trim() === "" ? "—" : text;
    };
    const field = (key, visible) => {
        modal.querySelector(`[data-accountancy-field="${key}"]`).classList.toggle("d-none", !visible);
    };
    const label = (key, text) => {
        modal.querySelector(`[data-accountancy-label="${key}"]`).textContent = text;
    };

    modal.classList.toggle("backward-mode", isReturn);
    modal.classList.toggle("deposit-mode", Number(accountancy.accType) === 1);
    modal.querySelector("#accountancyDetailsTitle").textContent =
        [accountancy.accTypeTxt || (isReturn ? "برگشتی" : "واریزی"), accountancy.payTypeTxt]
            .filter(Boolean).join(" ");
    const amount = isReturn ? accountancy.backWard : accountancy.credit;
    const amountNumber = amount == null ? NaN : Number(amount);
    value("amount", Number.isFinite(amountNumber) ? amountNumber.toLocaleString("fa-IR") : null);
    const hint = modal.querySelector('[data-accountancy-value="amountHint"]');
    hint.textContent = Number.isFinite(amountNumber) ? formatAmountHint(amountNumber) : "";
    hint.classList.toggle("d-none", !hint.textContent);
    field("status", !!accountancy.statusTxt);
    value("status", accountancy.statusTxt);
    field("receiveDate", isCheque);
    value("receiveDate", accountancy.reciveDate);
    label("date", isCheque || payType === 3 ? "تاریخ وصول" : "تاریخ پرداخت");
    value("date", accountancy.vosolDate);
    field("bank", showBank);
    value("bank", bankText);
    field("beneficiary", isBarter || !!transfer);
    value("beneficiary", transfer ? transfer.beneficiary : accountancy.beneficiary);
    field("recipient", isBarter || !!transfer);
    label("recipient", transfer ? "نام گیرنده" : "واریز به نام");
    value("recipient", transfer ? transfer.toName : accountancy.toName);

    const receiptSection = modal.querySelector("[data-accountancy-receipts]");
    const gallery = receiptSection.querySelector(".image-display");
    const attachments = Array.isArray(data.listAttach) ? data.listAttach : [];
    gallery.replaceChildren(...attachments.map(file => createImageBox(file)));
    receiptSection.classList.toggle("d-none", attachments.length === 0);
    receiptSection.querySelector("#accountancyDetailsReceiptTitle").textContent =
        isCheque ? "تصویر چک و مستندات" : "رسید پرداخت";

    enableMomentumScroll(modal.querySelector(".modal-body"));
    ModalToggle(modal, "show");
}

async function checkEtebariWarning() {
    if (isEditInvoiceModal || AccParentId || AccType !== 1) {
        return true;
    }
    
    const hasAnyEtebari = await sendApiRequest({
        url: "/Factor/HasAnyEtebari",
        params: { pfId: pfactorID },
    });
    
    if (hasAnyEtebari === true) {
        return await confirmAlert({
            title: "هشدار!",
            text: "برای این پیش‌فاکتور قبلا یک واریزی اعتباری ثبت شده است. اگر این واریزی مربوط به آن مورد اعتباری نیست، تایید کنید تا ثبت شود.",
            icon: "warning",
            confirmButtonColor: "#0d6efd",
            confirmText: "تایید",
        });
    }
    
    return true;
}


const submitInvoice = async () => {
    if (window.AccessLive?.can("Accountancy", isEditInvoiceModal ? "edit" : "create") === false) { toastifyError("مجوز ثبت واریزی را ندارید."); return; }
    if (!await mySer.CheckValidForm("PayFactorFormId")) return;
    
    const accData = mySer.convertFormToJSON("PayFactorFormId");
    
    const isSanadRequired = document.getElementById("upSanadPay").required;
    if (isSanadRequired) {
        if (setting.attPfPayment && accData.payType !== 3 && window.SanadPayList.every(item => item.isDeleted)) {
            toastifyError("سند واریزی اجباریست");
            document.getElementById("SanadParId").classList.add("AlertReqRadio");
            return;
        }
    }
    
    if (Invo_type !== 5 && accData.payType !== 3 && !await checkEtebariWarning()) {
        return;
    }
    
    if (isEditInvoiceModal) accData.id = invoiceItemId;
    
    accData.invoiceType = InvoiceType ?? 1;
    accData.accType = AccType;
    accData.parentId = AccParentId;
    accData.customerId = customerId;
    
    if (Invo_type !== 5) { // مشتری نبود
        if (InvoiceType === 1) {
            accData.pfid = pfactorID;
        } else if (InvoiceType === 2) {
            accData.fid = factorID;
        }
    }
    
    if (accData.payType === 1) {
        accData.bankAccountTxt = bankAccountSelectionText(document.querySelector("#PayFactorFormId [name='bankAccountId']"));
    } else if (accData.payType === 4) {
        accData.bankAccountId = null;
    } else {
        accData.bankAccountId = null;
        accData.bankAccountTxt = null;
    }
    
    if (accData.payType !== 4) {
        accData.beneficiary = null;
        accData.toName = null;
    }
    
    
    await sendApiRequest({
        url: "/Factor/AddPayAttachment",
        method: "POST",
        data: { accData, listAttach: window.SanadPayList },
        successMsg: isEditInvoiceModal ? "با موفقیت ویرایش شد" : "با موفقیت ثبت شد",
        onSuccess: async () => {
            closeModalInvoice();
            const pfListModal = document.getElementById("preFactorListModal");
            if (isModalOpen(pfListModal)) {
                ModalToggle(pfListModal, "hide");
            }
            await refreshInvoiceSuccess();
        },
    });
};


async function refreshInvoiceSuccess() {
    const sharedPfId = invoiceSharedPreFactor && Invo_type === 1 ? Invo_id : null;
    await RefreshDataInvoice();

    if (Invo_type === 5 && Invo_id) {
        document.dispatchEvent(new CustomEvent("crm:customer-payments-changed", { detail: { customerId: Invo_id } }));
    }

    if (typeof window.refreshSupplyDemandDeposits === "function") {
        await window.refreshSupplyDemandDeposits();
    }
    if (typeof window.refreshSupplyDemandTable === "function") {
        window.refreshSupplyDemandTable();
    }
    
    if (sharedPfId) {
        await window.PreFactorChanges.publish(sharedPfId);
        if (typeof GetCartableInvoices === "function" && document.getElementById("CInvoicesId")?.classList.contains("d-none") === false)
            await GetCartableInvoices(Number(document.getElementById("CInvoicesId")?.dataset.page || 1));
        if (typeof getAllDetailAmount === "function") getAllDetailAmount();
        return;
    }

    const currentPath = window.location.pathname.toLowerCase();
    if (currentPath.includes("customer")) { //1 پروفایل مشتری
        await getAllPreFactor();
        getAllDetailAmount();
        
    } else if (currentPath.includes("deal")) { //4 سفارشات
        await refreshDealPreFactors();
        
    } else if (currentPath.includes("check")) { //چک ها
        await getReceivedChecks();
        
    } else if (currentPath.includes("cartable")) { // کارتابل
        const { tab, sub } = getUrlParams();
        switch (tab) {
            case "TPrefactorFactorId": //2 پیش‌فاکتور و فاکتور
                await GetPreFactorPartial();
                break;
            case "TInvoicesId":
                await GetCartableInvoices(Number(document.getElementById("CInvoicesId")?.dataset.page || 1));
                break;
            case "TPreFactorsId":
                await GetStandalonePreFactors(false, Number(document.getElementById("CPreFactorsId")?.dataset.page || 1));
                break;
        }
    }
}


const resetInvoiceModal = () => {
    const invoiceModalId = document.getElementById("InvoiceModalId");
    if (!invoiceModalId) return;
    AccParentId = null;
    isEditInvoiceModal = false;
    invoiceItemId = null;
    invoiceModalId.classList.remove("deposit-mode", "backward-mode");
    invoiceModalId.querySelector(".modalHeader-invoice").textContent = "";
    mySer.emptyForm("PayFactorFormId");
    PayFormChange("InvoiceModalId", 1);
    window.SanadPayList = [];
    invoiceModalId.querySelector("#SanadParId").classList.remove("AlertReqRadio");
    invoiceModalId.querySelector("#DivEtebariId")?.classList.remove("d-none");
    toggleElementsRequired(document.getElementById("upSanadPay"), true);
    invoiceModalId.querySelector("#DivShowSanadPar").innerHTML = "";
    const upSanadPay = invoiceModalId.querySelector("#upSanadPay");
    if (upSanadPay) upSanadPay.value = "";
};

const closeModalInvoice = () => {
    ModalToggle("InvoiceModalId", "hide");
    restorePaymentListModal();
};

document.addEventListener("hidden.bs.modal", (e) => {
    if (e.target.id === "InvoiceModalId") resetInvoiceModal();
});


let accType_pfList;
async function showModalPreFactorList(accType) {
    const preFactorListModal = document.getElementById("preFactorListModal");
    if (!preFactorListModal) return;
    accType_pfList = accType;
    await getAllPreFactorList();
    if (!preFactorListModal.isConnected) return;
    preFactorListModal.querySelector("#preFactorListSearch").value = "";
    ModalToggle(preFactorListModal);
}

const getAllPreFactorList = async (search = "") => {
    await sendApiRequest({
        url: "/Factor/GetAllPreFactorList",
        params: { search },
        onSuccess: (res) => {
            const container = document.querySelector("#preFactorListModal #preFactorListContainer");
            if (container) container.innerHTML = res.data;
        },
    });
};

document.addEventListener("keyup", async (e) => {
    if (e.key !== "Enter" || !e.target.matches("#preFactorListModal #preFactorListSearch") || e.target.disabled) return;
    const searchInput = e.target;
    toggleElementsDisabled(searchInput);
    try {
        await getAllPreFactorList(searchInput.value.trim());
    } finally {
        if (searchInput.isConnected) {
            toggleElementsDisabled(searchInput, false);
            searchInput.focus();
        }
    }
});


async function selectPfFromPfListModal(pfId) {
    InvoiceType = 1;
    pfactorID = pfId;
    accType_pfList === 1 ? await ShowModalAddInvoice() : await ShowModalInvoice(accType_pfList);
}


async function changeStatusAllAcc(button) {
    if (window.AccessLive?.can("Accountancy", "sendToFinancial") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    const ids = (button?.dataset.accountancyIds || "").split(",").filter(Boolean);
    if (!ids.length || button.disabled) return;
    button.disabled = true;
    try {
        await sendApiRequest({
            url: "/Accountancy/ChangeStatusAllAcc",
            method: "POST",
            headers: { RequestVerificationToken: document.querySelector("#accessLiveToken input[name='__RequestVerificationToken']")?.value },
            data: ids,
            successMsg: "به مالی ارسال شد.",
            onSuccess: async () => {
                if (button.closest("#InvoiceListModalId")) ModalToggle("#InvoiceListModalId", "hide");
                await refreshInvoiceSuccess();
            },
        });
    } finally {
        button.disabled = false;
    }
}

async function changeStatusAcc(id) {
    if (window.AccessLive?.can("Accountancy", "sendToFinancial") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    await sendApiRequest({
        url: "/Accountancy/ChangeStatusAcc",
        method: "POST",
        headers: { RequestVerificationToken: document.querySelector("#accessLiveToken input[name='__RequestVerificationToken']")?.value },
        params: { id },
        successMsg: "به مالی ارسال شد.",
        onSuccess: refreshInvoiceSuccess,
    });
}

async function acceptFinancialFromModal() {
    const id = pfactorID;
    await acceptFinancial(id, () => {
        if (Invo_type === 1 && Invo_id === id) ModalToggle("InvoiceListModalId", "hide");
    });
}


async function acceptFinancial(pfId, beforeRefresh = null) {
    return await sendApiRequest({
        url: `/Factor/AcceptFinancial`,
        params: { id: pfId },
        returnFullResponse: true,
        onSuccess: async () => {
            beforeRefresh?.();
            await window.PreFactorChanges.publish(pfId);
            showAlert({ icon: "success", title: "پیش‌فاکتور تایید شد." });
        },
    });
}

async function acceptAccountancy(id, status, description = null, offerFinancialTransfer = false, beforeRefresh = null) {
    const result = await sendApiRequest({
        url: `/Accountancy/AcceptAccountancy`,
        method: "POST",
        data: { id, description },
        params: { status },
        successMsg: status === 2 ? "تایید شد" : status === 3 ? "رد شد" : null,
        onSuccess: async () => {
            beforeRefresh?.();
            await refreshInvoiceSuccess();
            if (status !== 2 || !offerFinancialTransfer || !document.getElementById("depositFinancialHistory")) return;

            const confirmed = await confirmAlert({
                title: "واریزی در نرم‌افزار مالی هم ثبت شود؟",
                icon: "question",
                confirmText: "باز کردن ارتباط مالی",
                cancelText: "بعداً"
            });
            if (confirmed) await openDepositFinancial(id);
        },
    });
    
    return result !== null;
}



function PayFormChange(modalId, type) {
    const modal = document.getElementById(modalId);
    if (!modal) return;
    
    // تنظیمات نمایش فیلدها برای هر نوع پرداخت
    // گزینه‌هایی که تعریف نشده‌اند، به‌صورت پیش‌فرض false در نظر گرفته می‌شوند.
    const config = {
        1: { // نقدی
            transactionTitle: "اطلاعات تراکنش بانکی",
            vosolDateText: "تاریخ پرداخت",
            uploaderText: "تصویر رسید را انتخاب کنید یا اینجا رها کنید",
            showVosolDate: true,
            showAmount: true,
            showToBankSelect: true,
            showSanadPay: true,
            showInvoiceTypes: true,
        },
        2: { // چکی
            transactionTitle: "اطلاعات تراکنش بانکی",
            vosolDateText: "تاریخ وصول",
            uploaderText: "تصویر چک را انتخاب کنید یا اینجا رها کنید",
            showVosolDate: true,
            showAmount: true,
            showReceiveDate: true,
            showSanadPay: true,
            showInvoiceTypes: true,
        },
        3: { // اعتباری
            transactionTitle: "اطلاعات تراکنش بانکی",
            vosolDateText: "تاریخ وصول",
            uploaderText: "تصویر رسید را انتخاب کنید یا اینجا رها کنید",
            showVosolDate: true,
            showAmount: true,
            showSanadPay: true,
            showInvoiceTypes: true,
        },
        4: { // تهاتری
            transactionTitle: "اطلاعات تراکنش بانکی",
            vosolDateText: "تاریخ پرداخت",
            uploaderText: "تصویر رسید را انتخاب کنید یا اینجا رها کنید",
            toNamePlaceholder: "نام صاحب حساب واریز شده",
            showVosolDate: true,
            showAmount: true,
            showBeneficiary: true,
            showToBankText: true,
            showToName: true,
            showToNameLabel: true,
            showSanadPay: true,
            showInvoiceTypes: true,
        },
    };
    
    const current = config[Number(type)];
    if (!current) return;
    
    // نمایش یا مخفی کردن فیلد و تنظیم اجباری بودن آن
    const toggleField = (wrapperSelector, inputSelector, visible) => {
        const wrapper = modal.querySelector(wrapperSelector);
        wrapper?.classList.toggle("d-none", !visible);
        
        if (inputSelector) {
            const input = modal.querySelector(inputSelector);
            input.toggleAttribute("required", !!visible);
        }
    };
    
    // نمایش فیلدها بر اساس نوع پرداخت انتخاب‌شده
    toggleField(".VosolDateDiv", ".VosolDateDiv input", current.showVosolDate);
    toggleField(".transactionAmountWrapper", "input[name='reciveAmount']", current.showAmount);
    toggleField(".ReceiveDateDiv", "input[name='reciveDate']", current.showReceiveDate);
    toggleField(".beneficiaryWrapper", ".beneficiaryWrapper input", current.showBeneficiary);
    toggleField(".toBankAccountWrapperSelect", ".toBankAccountWrapperSelect select", current.showToBankSelect);
    toggleField(".toBankAccountWrapperTxt", ".toBankAccountWrapperTxt input", current.showToBankText);
    toggleField(".toNameWrapper", ".toNameWrapper input", current.showToName);
    toggleField(".sanadPayBox", null, current.showSanadPay);
    toggleField("#invoiceTypeBoxId", null, current.showInvoiceTypes);
    
    // تغییر عنوان بخش اطلاعات تراکنش
    modal.querySelector(".transactionBankBox .sectionTitle-invoice").textContent = current.transactionTitle || "";
    
    // تغییر متن تاریخ پرداخت یا وصول
    const vosolDate = modal.querySelector(".VosolDateDiv");
    vosolDate.querySelector("label").textContent = current.vosolDateText || "";
    vosolDate.querySelector("input").placeholder = current.vosolDateText || "";
    
    // تنظیم فیلد نام صاحب حساب
    const toName = modal.querySelector(".toNameWrapper");
    toName.querySelector("label").classList.toggle("d-none", !current.showToNameLabel);
    toName.querySelector("input").placeholder = current.toNamePlaceholder || "";
    
    // تغییر متن انتخاب تصویر رسید یا چک
    const uploaderSpan = modal.querySelector(".sanadPayBox .container-uploader span");
    if (uploaderSpan) {
        uploaderSpan.textContent = current.uploaderText;
    }
}

const PayAttachFormChange = (type) => {
    switch (type) {
        case 1:
            document.getElementById("PayAttachFormId").classList.add("d-none");
            document.querySelector("#AttachInvoiceModalId .container-uploader").classList.remove("d-none");
            document.querySelector("#AttachInvoiceModalId .container-uploader span").textContent = "تصویر رسید را انتخاب کنید یا اینجا رها کنید";
            break;
        case 2:
            document.getElementById("PayAttachFormId").classList.add("d-none");
            document.querySelector("#AttachInvoiceModalId .container-uploader").classList.remove("d-none");
            document.querySelector("#AttachInvoiceModalId .container-uploader span").textContent = "تصویر چک را انتخاب کنید یا اینجا رها کنید";
            break;
        case 3:
            document.querySelector("#AttachInvoiceModalId .container-uploader").classList.add("d-none");
            document.getElementById("PayAttachFormId").classList.remove("d-none");
            document.getElementById("PayAttachFormId").classList.remove("d-none");
            break;
    }
};


const delPayment = async (id) => {
    if (window.AccessLive?.can("Accountancy", "delete") === false) { toastifyError("مجوز این عملیات روی واریزی را ندارید."); return; }
    await deleteItem({
        url: `/Accountancy/DelAccountancy/${id}`,
        callback: refreshInvoiceSuccess,
    });
};

