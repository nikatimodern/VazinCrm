let transferTbl;
let transferModel = { _type: -1, serVal: "" };
let transferData = {};
var transferAttachment = [];

const transferModal = document.getElementById("transferModal");
const transferFields = {
    fromSelect: transferModal?.querySelector("[name='fromAccountId']"),
    fromInput: transferModal?.querySelector("[name='fromAccountTxt']"),
    toSelect: transferModal?.querySelector("[name='toAccountId']"),
    toInput: transferModal?.querySelector("[name='toAccountTxt']"),
    header: transferModal?.querySelector(".modalHeader-invoice"),
};


async function showModalTransfer(type) {
    if (window.AccessLive?.can("Transfer", "create") === false) { toastifyError("مجوز ثبت نقل و انتقال را ندارید."); return; }
    transferData.transferType = type;
    
    setTransferModalUI(type);
    ModalToggle(transferModal, "show");
    await loadTransferAccounts(type);
}

function setTransferModalUI(type) {
    const { fromSelect, fromInput, toSelect, toInput, header } = transferFields;
    
    if (type === 1) {
        fromSelect.classList.add("d-none");
        fromInput.classList.remove("d-none");
        
        toSelect.classList.remove("d-none");
        toInput.classList.add("d-none");
        toInput.value = "";
        
        toggleElementsRequired([fromInput, toSelect], true);
        toggleElementsRequired([fromSelect, toInput], false);
        
        header.innerText = "ثبت واریز";
        transferModal.classList.add("deposit-mode");
        transferModal.classList.remove("backward-mode");
        
    } else if (type === 2) {
        fromSelect.classList.remove("d-none");
        fromInput.classList.add("d-none");
        fromInput.value = "";
        
        toSelect.classList.add("d-none");
        toInput.classList.remove("d-none");
        
        toggleElementsRequired([fromInput, toSelect], false);
        toggleElementsRequired([fromSelect, toInput], true);
        
        header.innerText = "ثبت برداشت";
        transferModal.classList.remove("deposit-mode");
        transferModal.classList.add("backward-mode");
    }
}

const loadTransferAccounts = async (type) => {
    const { fromSelect, toSelect } = transferFields;
    await getAllBankAccounts([{
        element: type === 1 ? toSelect : fromSelect, type: [1],
        historicalId: transferData.id ? (type === 1 ? transferData.toAccountId : transferData.fromAccountId) : null,
        historicalText: type === 1 ? transferData.toAccountTxt : transferData.fromAccountTxt,
    }]);
};

function cancelTransferModal() {
    ModalToggle(transferModal, "hide");
    mySer.emptyForm("transferForm");
    transferData = {};
    transferAttachment = [];
}

async function submitTransferModal() {
    if (window.AccessLive?.can("Transfer", transferData.id && transferData.id !== "00000000-0000-0000-0000-000000000000" ? "edit" : "create") === false) { toastifyError("مجوز ثبت نقل و انتقال را ندارید."); return; }
    if (!await mySer.CheckValidForm("transferForm")) return;
    if (transferAttachment.every(item => item.isDeleted)) {
        toastifyError("رسید پرداخت اجباری است");
        return;
    }
    const formData = mySer.convertFormToJSON("transferForm");
    const fromAccountElm = transferModal.querySelector("#transferForm select[name='fromAccountId']");
    const toAccountElm = transferModal.querySelector("#transferForm select[name='toAccountId']");
    
    const model = {
        ...transferData,
        ...formData,
        attachments: transferAttachment,
        toAccountId: formData.toAccountId || null,
        fromAccountId: formData.fromAccountId || null,
        toAccountTxt: formData.toAccountTxt || bankAccountSelectionText(toAccountElm),
        fromAccountTxt: formData.fromAccountTxt || bankAccountSelectionText(fromAccountElm),
    };
    
    await sendApiRequest({
        url: "/Transfer/AddTransfer",
        method: "POST",
        data: model,
        onSuccess: () => {
            cancelTransferModal();
            transferTbl.ajax.reload();
        },
    });
}

function getAllTransfersDt(selector, isCartable = false) {
    transferTbl = $(selector).DataTable({
        paging: !isCartable,
        lengthMenu: [10, 25, 50, 100, { label: "همه", value: -1 }],
        pageLength: 10,
        processing: true,
        serverSide: true,
        search: {
            return: true,
        },
        ordering: true,
        order: [[1, "desc"]],
        filter: true,
        stateSave: false,
        scrollCollapse: true,
        scrollY: "calc(100dvh - 400px)",
        responsive: true,
        ajax: {
            url: `/Transfer/GetAllTransfersDt`,
            type: "POST",
            data: (d) => {
                d.model = JSON.stringify(transferModel);
            },
            dataSrc: function (json) {
                if (isCartable) {
                    document.getElementById("cartableTransferCount").textContent = json.recordsFiltered;
                    
                    updateFilterSwitchState({
                        wrapperSelector: "#cartableTransferPane",
                        filterData: json.filterCounts,
                        currentFilterValue: transferModel._type,
                        searchValue: transferModel.serVal,
                        onChange: (type) => {
                            transferModel._type = Number(type);
                            transferTbl.ajax.reload();
                        },
                    });
                }
                return (json.data || []);
            },
        },
        columns: [
            { data: "transferNumber" },
            { data: "createDateTxt", render: data => `<span dir="ltr">${renderDateTimeHtml(data)}</span>` },
            {
                data: "amount",
                render: data => renderMoneyHtml(data, { className: "fbold" }),
            },
            { data: "fromAccountTxt" },
            { data: "toAccountTxt" },
            {
                data: "transferType",
                render: data => {
                    if (data === 1) return `<span class="badge badge-green">واریز</span>`;
                    if (data === 2) return `<span class="badge badge-red">برداشت</span>`;
                },
                orderable: false,
                defaultContent: "-",
            },
            { data: "transferDate" },
            { data: "userCreator", orderable: false },
            {
                data: "status",
                orderable: false,
                render: (data, _, row) => {
                    if (isCartable && data === 1 && row.capabilities?.canChangeStatus && row.capabilities?.canApprove) {
                        return `
                            <button type="button" class="crm-btn crm-btn--success" onclick="changeStatusTransfer('${row.id}', 2)">تایید</button>
                            <button type="button" class="crm-btn crm-btn--danger" onclick="changeStatusTransfer('${row.id}', 0)">برگشت</button>
                        `;
                    }
                    
                    if (!isCartable && data === 0 && row.capabilities?.canChangeStatus) {
                        return `<button class="buttonGreen2" onclick="changeStatusTransfer('${row.id}', 1)">ارسال به مدیرعامل</button>`;
                    }
                    
                    const STATUS_COLORS = { 0: "#777", 1: "#CC9900", 2: "#006400", 3: "#8b0000" };
                    let label = `<span class="fbold" style="color: ${STATUS_COLORS[data]}">${row.statusTxt}</span>`;
                    if (isCartable && data === 2 && row.capabilities?.canChangeStatus && row.capabilities?.canApprove) {
                        label += `
                            <span style="cursor:pointer;color:#333" onclick="changeStatusTransfer('${row.id}', 1)" data-title-right="بازگشت">
                              <svg style="width:16px" fill="none" viewBox="0 0 24 24" stroke-width="1.5" stroke="currentColor"><path stroke-linecap="round" stroke-linejoin="round" d="m15 15 6-6m0 0-6-6m6 6H9a6 6 0 0 0 0 12h3"></path></svg>
                            </span>
                        `;
                    }
                    return label;
                },
            },
            {
                data: "id",
                render: (data, _, row) => {
                    if (!isCartable && (row.status === 0 || row.status === 3)) return `
                        <div class="inline-flex-center gap-1">
                            ${row.capabilities?.canEdit ? `<button type="button" data-document-permission="Transfer.Edit" class="icon-button icon-button--green" onclick="editTransfer('${data}')"><i class="fa fa-pencil"></i></button>` : ""}
                            ${row.capabilities?.canDelete ? `<button type="button" data-document-permission="Transfer.Delete" class="icon-button icon-button--red" onclick="deleteTransfer('${data}')"><i class="fa fa-trash"></i></button>` : ""}
                        </div>
                    `;
                    
                    return `
                        <button type="button" class="crm-btn crm-btn--neutral crm-btn--icon" aria-label="پیوست‌ها" onclick="showAttachments('${data}', 12)">
                            <i class="fa fa-paperclip"></i>
                        </button>
                    `;
                },
                orderable: false,
            },
        ],
        createdRow: (row, data) => {
            if (data.transferType === 1) {
                row.classList.add("tableRow-bgGreen");
            } else if (data.transferType === 2) {
                row.classList.add("tableRow-bgRed");
            }
        },
        language: languageDatatable,
        layout: isCartable ? null : layoutDatatable,
        initComplete: () => {
            document.querySelectorAll("#transferTable_wrapper > div.row").forEach((row) => {
                row.classList.add("d-flex", "flex-wrap");
                row.classList.remove("row");
            });
        },
        
    });
}


const editTransfer = async (id) => {
    if (window.AccessLive?.can("Transfer", "edit") === false) { toastifyError("مجوز این عملیات را ندارید."); return; }
    const data = await sendApiRequest({
        url: `/Transfer/GetTransfer`,
        params: { id },
    });
    if (!data) return;
    
    transferData = data.transfer;
    transferAttachment = data.attachments;
    
    await loadTransferAccounts(transferData.transferType);
    mySer.convertJsonToForm(transferData, "transferForm");
    setTransferModalUI(transferData.transferType);
    
    FileUpReload("transferAttach");
    
    ModalToggle(transferModal);
};

const deleteTransfer = async (id) => {
    if (window.AccessLive?.can("Transfer", "delete") === false) { toastifyError("مجوز این عملیات را ندارید."); return; }
    await deleteItem({
        url: `/Transfer/DeleteTransfer/${id}`,
        callback: () => {
            transferTbl.ajax.reload(null, false);
        },
    });
};

async function changeStatusTransfer(id, status) {
    if (window.AccessLive?.can("Transfer", "changeStatus") === false) { toastifyError("مجوز این عملیات را ندارید."); return; }
    await sendApiRequest({
        url: "/Transfer/ChangeTransferStatus",
        method: "PATCH",
        params: { id },
        data: { status },
        successMsg: status === 2 ? "با موفقیت تایید شد." : null,
        onSuccess: () => {
            transferTbl.ajax.reload(null, false);
        },
    });
}
