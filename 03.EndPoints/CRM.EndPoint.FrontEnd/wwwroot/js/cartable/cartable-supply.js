(() => {
/*------------- SALES MODAL -------------*/
const setAmountSalesModal = document.getElementById("setAmountSalesModal");
let salesPreFactor;

let submitSalesModalWithAcceptPf;
let canEditSalesPrice = false;
let salesRequestVersion = 0;
const showModalSetAmount = async (pfId, withAcceptPf = true) => {
    if (!setAmountSalesModal || salesSubmitting || window.AccessLive?.isEditingLocked()) return;
    const version = ++salesRequestVersion;
    const result = await sendApiRequest({ url: "/Factor/GetPFactor", params: { id: pfId, includePricingActions: true } });
    if (version !== salesRequestVersion || !result?.preFactor) return;
    if (withAcceptPf ? !result.canApproveTamin : !result.canEditSalesAmount) return;
    submitSalesModalWithAcceptPf = withAcceptPf;
    canEditSalesPrice = result.canEditSalesAmount === true;
    salesPreFactor = result.preFactor;
    salesPreFactor.preFactorItems = (salesPreFactor.preFactorItems || []).filter(item => !item.isDeleted);
    createSetAmountSalesItem();
    initSalesModal();
    ModalToggle(setAmountSalesModal, "show");
    setAmountSalesModal.querySelector(".btnLeft").textContent = submitSalesModalWithAcceptPf ? "تایید" : "ثبت";
};

function initSalesModal() {
    setAmountSalesModal.querySelector(".modal-title").innerText = (submitSalesModalWithAcceptPf ? "تایید پیش‌فاکتور " : "بهای فروش پیش‌فاکتور ") + salesPreFactor.serialNumber;
    setAmountSalesModal.querySelector(".pf-official-badge").innerText = salesPreFactor.officialType ? "رسمی" : "غیر رسمی";
    setAmountSalesModal.querySelector(".pf-official-badge").style.backgroundColor = salesPreFactor.officialType ? "#162636" : "#3f5f80";
    setAmountSalesModal.querySelector(".pf-export-badge").style.display = salesPreFactor.export ? "flex" : "none";
}

function createSetAmountSalesItem() {
    const container = setAmountSalesModal.querySelector("#setAmountSalesForm");
    container.innerHTML = "";
    
    const isOfficial = salesPreFactor.officialType === 1;
    
    salesPreFactor.preFactorItems.forEach((item, index) => {
        const fieldset = document.createElement("fieldset");
        fieldset.id = `setAmountSalesForm-${index}`;
        const totalLabel = isOfficial && item.discount ? " با مالیات و تخفیف" : isOfficial ? " با مالیات" : item.discount ? " با تخفیف" : "";
        
        fieldset.innerHTML = `
            <div class="d-flex flex-wrap align-items-center justify-content-around setAmountSalesItem ${index % 2 ? "bgPurple" : "bgGreen"}" style="border: 1px solid;border-radius: 6px;overflow: hidden">
                <div class="d-flex col-12 justify-content-around p-1 px-2" style="background-color: ${index % 2 ? "rebeccapurple" : "#04857c"};color: #fff">
                    <div class="d-flex align-items-center justify-content-center gap-1 pe-2">
                        <span class="flex-shrink-0" style="color: #e1e1e1">شرح کالا: </span>
                        <span class="fMedium text-center">${escapeHtml(item.productSmallName ?? "")} ${escapeHtml(item.product ?? "")} ${item.printable ? "<span class='fbold'>(چاپدار)</span>" : ""}</span>
                    </div>
                    <div class="d-flex align-items-center justify-content-center gap-1">
                        <span class="flex-shrink-0" style="color: #e1e1e1">مقدار: </span>
                        <span class="fMedium text-center" style="white-space: nowrap">
                            <span>${escapeHtml(item.weightCount)} </span>
                            <span>${escapeHtml(item.unitTxt ?? "")}</span>
                        </span>
                    </div>
                </div>

                <div class="d-flex flex-wrap col-12 justify-content-around p-2">
                    <div class="d-flex align-items-center gap-1 gap-xl-2 col-6 col-xl-auto pe-2">
                        <span class="flex-shrink-0" style="color: #535353">مبلغ واحد: </span>
                        ${canEditSalesPrice ? `<input type="text" inputmode="numeric" class="currencyNumber form-control inpAmount fbold" style="border: 1px solid #b5b3b3;height: 26px;" name="unitAmount" value="${item.unitAmount ? item.unitAmount.toLocaleString() : ""}" required placeholder="به ریال">` : `<strong>${item.unitAmount?.toLocaleString() ?? "-"}</strong>`}
                    </div>
                    <div class="d-flex align-items-center gap-1 gap-xl-2 col-6 col-xl-auto">
<!--                         <span class="flex-shrink-0" style="color: #535353">${`مبلغ کل${totalLabel}: `}</span> -->
                        <span class="flex-shrink-0" style="color: #535353">مبلغ نهایی: </span>
                        <input type="text" inputmode="numeric" class="currencyNumber form-control inpAmount fbold" style="border: 1px solid #b5b3b3;height: 26px;" name="totalAmount" value="${item.totalAmount ? item.totalAmount.toLocaleString() : ""}" disabled>
                    </div>
                </div>
            </div>
            ${index !== salesPreFactor.preFactorItems.length - 1 ? `<div style="width: 95%;height:1px; margin: 10px auto;background-color:darkviolet"></div>` : ""}
        `;
        
        fieldset.querySelector("input[name='unitAmount']")?.addEventListener("input", (e) => {
            const totalInput = fieldset.querySelector("input[name='totalAmount']");
            const totalPrice = calculateTotalPrice(item.weightCount, e.target.value);
            totalInput.value = totalPrice ? totalPrice.toLocaleString() : "";
            setAmountSalesModal.querySelector(".btnLeft").textContent = submitSalesModalWithAcceptPf ? "ثبت و تایید" : "ثبت";
        });
        
        container.appendChild(fieldset);
    });
}

const toggleSalesModal = () => {
    ModalToggle(setAmountSalesModal, "hide");
    setAmountSalesModal.querySelector(".btnLeft").textContent = submitSalesModalWithAcceptPf ? "تایید" : "ثبت";
};

let salesSubmitting = false;
const submitSalesModal = async () => {
    if (salesSubmitting || !salesPreFactor || window.AccessLive?.isEditingLocked()) return;
    salesSubmitting = true;
    const id = salesPreFactor.id;
    try {
        const saved = await submitAmountSalesModal();
        if (!saved) return;
        if (submitSalesModalWithAcceptPf) {
            if (!await acceptTaminExpert(id, false)) {
                if (saved.changed) await window.PreFactorChanges.publish(id);
                return;
            }
        } else {
            toastifySuccess("با موفقیت ثبت شد");
        }
        toggleSalesModal();
        if (saved.changed || submitSalesModalWithAcceptPf) await window.PreFactorChanges.publish(id);
    } finally { salesSubmitting = false; }
};

async function submitAmountSalesModal() {
    if (!canEditSalesPrice) return { changed: false };
    if (window.AccessLive?.can("PreFactor", "EditSalesAmount") === false ||
        !await mySer.CheckValidForm("setAmountSalesForm")) return null;
    const model = [];
    for (let i = 0; i < salesPreFactor.preFactorItems.length; i++) {
        const original = salesPreFactor.preFactorItems[i];
        const json = mySer.convertFormToJSON(`setAmountSalesForm-${i}`);
        const amount = Number(toEnglishDigits(String(json.unitAmount ?? "")).replace(/[,،]/g, ""));
        if (!Number.isFinite(amount) || amount < 0 || json.unitAmount === "") return null;
        if (amount !== Number(original.unitAmount)) model.push({ id: original.id, prefactorId: salesPreFactor.id, unitAmount: amount });
    }
    if (!model.length) return { changed: false };
    const result = await sendApiRequest({ url: "/Factor/UpdatePrefactorItems", method: "POST", successMsg: null, data: model, returnFullResponse: true });
    if (!result) return null;
    for (const change of model) {
        const item = salesPreFactor.preFactorItems.find(row => row.id === change.id);
        if (item) item.unitAmount = change.unitAmount;
    }
    return { changed: true };
}

/*------------- SUPPLY MODAL -------------*/

const setAmountTaminModal = document.getElementById("setAmountTaminModal");
let taminPreFac;
let suppliesData = [];
let supplyAccess = { canCreate: false, editableIds: new Set(), deletableIds: new Set() };
let dirtySupplyIds = new Set();
let supplyRequestVersion = 0;
let supplySubmitting = false;
const existingSupply = row => !!row.id && row.id !== "00000000-0000-0000-0000-000000000000";
const supplyKey = row => String(row.id).toLowerCase();
const mayEditSupply = row => existingSupply(row) ? supplyAccess.editableIds.has(supplyKey(row)) : supplyAccess.canCreate;
const mayDeleteSupply = row => existingSupply(row) ? supplyAccess.deletableIds.has(supplyKey(row)) : supplyAccess.canCreate;
const markSupplyDirty = row => { if (existingSupply(row)) dirtySupplyIds.add(supplyKey(row)); };

const submitSupplyModal = async () => {
    if (supplySubmitting || !taminPreFac || window.AccessLive?.isEditingLocked()) return;
    supplySubmitting = true;
    try {
        const id = await submitAmountTaminModal();
        if (!id) return;
        toggleSupplyModal();
        await window.PreFactorChanges.publish(id);
    } finally { supplySubmitting = false; }
};

let hasSupplyAmountSetting;
let hasSupplySetting;
async function showSetSupplyModal(pfId, hasSupplyAmount = true, hasSupply = true) {
    if (!setAmountTaminModal || window.AccessLive?.can("Supply", "view") === false || supplySubmitting) return;
    const version = ++supplyRequestVersion;
    const [pf, data] = await Promise.all([
        getPreFactor(pfId),
        sendApiRequest({ url: "/Supply/GetSupplies", params: { pfId, includeActions: true } })
    ]);
    if (version !== supplyRequestVersion || !pf || !Array.isArray(data?.items)) return;
    taminPreFac = pf;
    taminPreFac.preFactorItems = (pf.preFactorItems || []).filter(item => !item.isDeleted);
    hasSupplyAmountSetting = hasSupplyAmount;
    hasSupplySetting = hasSupply;
    supplyAccess = {
        canCreate: data.canCreate === true && !!addItemSupplyModal,
        editableIds: new Set(addItemSupplyModal ? (data.editableIds || []).map(id => String(id).toLowerCase()) : []),
        deletableIds: new Set((data.deletableIds || []).map(id => String(id).toLowerCase()))
    };
    dirtySupplyIds.clear();
    suppliesData = [];
    supplyItemsExtra = [];
    supplyItemsWaste = [];
    const amountInputs = addItemSupplyModal?.querySelector("#supplierAmountInputsWrapper");
    amountInputs?.classList.toggle("d-none", !hasSupplyAmountSetting);
    amountInputs?.querySelectorAll("input[name='unitAmount']").forEach(input => {
        input.disabled = !hasSupplyAmountSetting;
        input.required = hasSupplyAmountSetting;
    });
    if (data.baseData && addItemSupplyModal) setupSupplyItemModal(data.baseData);
    initSupplyModal();
    renderSupplyCreateActions();
    createSetAmountTaminItems(data.items.filter(x => x.supplyType === 1));
    createSetAmountTaminExtras(data.items.filter(x => x.supplyType === 2));
    createSetAmountTaminWaste(data.items.filter(x => x.supplyType === 3));
    const save = document.getElementById("supplySaveAction");
    save.replaceChildren();
    if (supplyAccess.canCreate || supplyAccess.editableIds.size || supplyAccess.deletableIds.size) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "btnGroupBase btnLeft btnLeftGreen fMedium";
        button.textContent = "ثبت";
        button.addEventListener("click", submitSupplyModal);
        save.append(button);
    }
    ModalToggle(setAmountTaminModal, "show");
}

function renderSupplyCreateActions() {
    setAmountTaminModal.querySelectorAll("[data-supply-create]").forEach(slot => {
        slot.replaceChildren();
        if (!supplyAccess.canCreate || !hasSupplyAmountSetting) return;
        const extra = slot.dataset.supplyCreate === "extra";
        const button = document.createElement("button");
        button.type = "button";
        button.className = extra ? "buttonGray py-1 mx-auto flex-center gap-2" : "buttonCancel3 mt-2 py-1 mx-auto flex-center gap-2";
        button.style.width = "140px";
        button.textContent = extra ? "افزودن هزینه اضافی" : "افزودن ضایعات";
        button.addEventListener("click", extra ? toggleSupplyExtraItemModal : toggleSupplyWasteItemModal);
        slot.append(button);
    });
}

function initSupplyModal() {
    setAmountTaminModal.querySelector(".modal-title").innerText = "بهای تامین پیش‌فاکتور " + taminPreFac.serialNumber;
    setAmountTaminModal.querySelector(".pf-official-badge").innerText = taminPreFac.officialType ? "رسمی" : "غیر رسمی";
    setAmountTaminModal.querySelector(".pf-official-badge").style.backgroundColor = taminPreFac.officialType ? "#162636" : "#3f5f80";
    setAmountTaminModal.querySelector(".pf-export-badge").style.display = taminPreFac.export ? "flex" : "none";
}

function toggleSupplyModal() {
    ModalToggle(setAmountTaminModal, "hide");
    suppliesData = [];
    supplyItemsExtra = [];
    supplyItemsWaste = [];
}


const addItemSupplyModal = document.getElementById("addItemSupplyModal");
const weightInputSupplyItemModal = addItemSupplyModal?.querySelector("#weightMobile");

let isSetupSupplyModal = false;
function setupSupplyItemModal(data) {
    if (!addItemSupplyModal || !data) return;
    
    function setupSelectOptions() {
        ["#supplierIdMobile", "#addExtraItemSupplierId"].forEach(id => {
            const select = document.querySelector(id);
            if (!select) return;
            if (select.tomselect) {
                select.tomselect.clear(true);
                select.tomselect.clearOptions();
                select.tomselect.addOptions(data.suppliers || []);
                select.tomselect.refreshOptions(false);
            } else {
                new TomSelect(select, { options: data.suppliers || [], placeholder: "انتخاب تامین کننده", maxItems: 1, selectOnTab: true });
            }
        });
        createOption("#addExtraItemSupplyTitle", data.extraBaseItems || []);
    }


    function setupEventListener() {
        const totalPriceInput = addItemSupplyModal.querySelector("#totalAmountMobile");
        const unitPriceInput = addItemSupplyModal.querySelector("#unitAmountMobile");
        const addItemSupplyForm = addItemSupplyModal.querySelector("#addItemSupplyForm");
        
        function updateTotal() {
            const totalPrice = calculateTotalPrice(weightInputSupplyItemModal.value, unitPriceInput.value);
            totalPriceInput.value = totalPrice ? totalPrice.toLocaleString() : "";
            updateCurrencyHint(totalPriceInput);
        }
        
        unitPriceInput?.addEventListener("input", () => { if (hasSupplyAmountSetting) updateTotal(); });
        
        weightInputSupplyItemModal.addEventListener("input", () => {
            /*const remain = parseFloat(e.target.max) || 0;
            if (parseFloat(e.target.value) > remain) {
                e.target.value = remain;
            } else if (parseFloat(e.target.value) < 0) {
                e.target.value = 0;
            }*/
            
            if (hasSupplyAmountSetting) {
                updateTotal();
            }
        });
        
        
        addItemSupplyForm.addEventListener("submit", async (e) => {
            e.preventDefault();
            await submitTaminItemFromModal();
        });
    }
    setupSelectOptions();
    if (!isSetupSupplyModal) {
        setupEventListener();
        isSetupSupplyModal = true;
    }
}


function initAddItemSupplyModal(supplyIndex, excludeIdx = null) {
    const pfItem = taminPreFac.preFactorItems[supplyIndex];
    
    addItemSupplyModal.querySelector("#previewItemTitle").innerText =
        `${pfItem.productSmallName ?? ""} ${pfItem.product ?? ""} ${pfItem.printable ? "(چاپدار)" : ""}`;
    
    addItemSupplyModal.querySelector("#previewItemWeight").innerText =
        `${Number(pfItem.weightCount)?.toLocaleString(undefined, { maximumFractionDigits: 4 }) ?? ""} ${pfItem.unitTxt ?? ""}`;
    
    addItemSupplyModal.querySelector("#previewItemUnitAmount").innerText = pfItem.unitAmount.toLocaleString();
    
    addItemSupplyModal.querySelector("#weightTxtMobile").textContent = pfItem.unitTxt;
    
    /*   const supplyItems = suppliesData[supplyIndex] || [];
       const total = supplyItems.filter((i, idx) => !i.isDeleted && idx !== excludeIdx).reduce((sum, x) => sum + (parseFloat(x.weight) || 0), 0);

       const remain = pfItem.weightCount - total;
       weightInputSupplyItemModal.max = remain > 0 ? remain : 0;
       weightInputSupplyItemModal.placeholder = `حداکثر ${remain}`;
       //weightInputSupplyItemModal.value = remain;

       if (parseFloat(weightInputSupplyItemModal.value) > remain) {
           weightInputSupplyItemModal.value = remain;
       }*/
}


function toggleSupplyItemModal(index = null) {
    if (!addItemSupplyModal || (index !== null && !supplyAccess.canCreate)) return;
    mySer.emptyForm("addItemSupplyForm");
    //addItemSupplyModal.querySelector("#addItemSupplyForm").reset();
    
    addItemSupplyModal.dataset.editIndex = "";
    
    if (index !== null) {
        addItemSupplyModal.dataset.index = index;
        initAddItemSupplyModal(index);
    } else {
        addItemSupplyModal.dataset.index = "";
        weightInputSupplyItemModal.removeAttribute("max");
        weightInputSupplyItemModal.placeholder = "";
    }
    
    ModalToggle(addItemSupplyModal);
}

function handleDeleteSupplyItem(divPfItemId, supplyItemIndex) {
    const divPfItem = setAmountTaminModal.querySelector(`#${divPfItemId}`);
    const supplyIndex = Number(divPfItemId.split("-")[1]);
    const supplyItems = suppliesData[supplyIndex];
    
    const item = supplyItems[supplyItemIndex];
    if (!item || !mayDeleteSupply(item)) return;
    markSupplyDirty(item);
    if (existingSupply(item)) {
        item.isDeleted = true;
    } else {
        supplyItems.splice(supplyItemIndex, 1);
    }
    
    refreshInfoItemsSupplies(divPfItem, supplyItems);
}

function handleEditSupplyItem(divPfItemId, supplyItemIndex) {
    const supplyIndex = Number(divPfItemId.split("-")[1]);
    const item = suppliesData[supplyIndex][supplyItemIndex];
    if (!item || !mayEditSupply(item) || !addItemSupplyModal) return;
    
    mySer.convertJsonToForm(item, "addItemSupplyForm");
    
    addItemSupplyModal.dataset.index = supplyIndex;
    addItemSupplyModal.dataset.editIndex = supplyItemIndex;
    
    initAddItemSupplyModal(supplyIndex, supplyItemIndex);
    ModalToggle(addItemSupplyModal, "show");
}

async function submitTaminItemFromModal() {
    if (!addItemSupplyModal || !taminPreFac || supplySubmitting || window.AccessLive?.isEditingLocked() || !await mySer.CheckValidForm("addItemSupplyForm")) return;
    
    const index = addItemSupplyModal.dataset.index;
    const editIndex = addItemSupplyModal.dataset.editIndex;
    
    const supplierSelect = addItemSupplyModal.querySelector("#supplierIdMobile");
    const divPfItem = setAmountTaminModal.querySelector(`#setAmountTaminItems-${index}`);
    
    const supplyItems = suppliesData[index];
    const pfItem = taminPreFac.preFactorItems[index];
    
    const dataObj = {
        ...mySer.convertFormToJSON("addItemSupplyForm", hasSupplyAmountSetting ? [] : ["unitAmount", "totalAmount"]),
        supplierTxt: supplierSelect.options[supplierSelect.selectedIndex].text,
        pfId: taminPreFac.id,
        pfSerial: taminPreFac.serialNumber.toString(),
        pfItemId: pfItem.id,
        productCode: pfItem.productCode,
        itemTitle: `${pfItem.productSmallName ?? ""} ${pfItem.product ?? ""}${pfItem.printable ? " (چاپدار)" : ""}`,
        supplyType: 1,
        supplyTypeTxt: "هزینه تولید",
    };
    
    if (editIndex !== "") {
        const original = supplyItems[Number(editIndex)];
        if (!original || !mayEditSupply(original)) return;
        markSupplyDirty(original);
        supplyItems[Number(editIndex)] = {
            ...supplyItems[Number(editIndex)],
            ...dataObj,
        };
    } else {
        if (!supplyAccess.canCreate) return;
        supplyItems.push(dataObj);
    }
    refreshInfoItemsSupplies(divPfItem, supplyItems);
    ModalToggle(addItemSupplyModal, "hide");
}


function refreshInfoItemsSupplies(divPfItem, supplyItems) {
    const infoContainer = divPfItem.querySelector(".infoContainerSupply");
    infoContainer.innerHTML = supplyItems.some(i => !i.isDeleted)
        ? `<table class="table table-bordered supplyItemsTable">
                <thead>
                    <tr>
                        <th>تامین کننده</th>
                        <th>مقدار</th>
                        <th>بهای تامین واحد</th><th>بهای تامین کل</th>
                        <th>عملیات</th>
                    </tr>
                </thead>
                <tbody>
                </tbody>
            </table>`
        : `<span class="d-flex align-items-center justify-content-center py-1 text-center">هیچ تامین کننده ای ثبت نشده است!</span>`;
    
    supplyItems.forEach((supplyItem, index) => {
        if (!supplyItem.isDeleted) {
            infoContainer.querySelector("tbody").appendChild(createInfoItem(divPfItem.id, supplyItem, index));
        }
    });
}

function createInfoItem(divPfItemId, supplyItem, supplyItemIndex) {
    const infoItem = document.createElement("tr");
    infoItem.dataset.index = supplyItemIndex;
    
    infoItem.innerHTML = `
        <td>${escapeHtml(supplyItem.supplierTxt ?? "")}</td>
        <td>${Number(supplyItem.weight)?.toLocaleString(undefined, { maximumFractionDigits: 4 }) ?? ""}</td>
        <td>${supplyItem.unitAmount?.toLocaleString() ?? "-"}</td><td>${supplyItem.totalAmount?.toLocaleString() ?? "-"}</td>
            <td>
                <span class="d-flex gap-2 justify-content-center align-items-center" style="font-size: 13px">
                    ${mayDeleteSupply(supplyItem) ? `<button class="mp" type="button" onclick="handleDeleteSupplyItem('${divPfItemId}', ${supplyItemIndex})" style="display:flex;justify-content:center;align-items:center;color:#333;border:none;background-color:transparent">
                      <i class="mp fa fa-trash"></i>
                    </button>` : ""}
                    ${mayEditSupply(supplyItem) ? `<button class="mp" type="button" onclick="handleEditSupplyItem('${divPfItemId}', ${supplyItemIndex})" style="display:flex;justify-content:center;align-items:center;color:#333;border:none;background-color:transparent">
                      <i class="mp fa fa-pencil"></i>
                    </button>` : ""}
                </span>
            </td>
        `;
    return infoItem;
}


function createSetAmountTaminItems(normalItems) {
    const container = setAmountTaminModal.querySelector("#setAmountTaminWrapper");
    container.innerHTML = "";
    suppliesData.length = 0;
    
    taminPreFac.preFactorItems.forEach((item, index) => {
        const divPfItem = document.createElement("div");
        divPfItem.id = `setAmountTaminItems-${index}`;
        divPfItem.className = "flex-grow-1";
        
        divPfItem.innerHTML = `
            <div class="d-flex flex-column align-items-center justify-content-around setAmountSalesItem ${index % 2 ? "bgPurple" : "bgGreen"}" style="border: 1px solid;border-radius: 6px;overflow: hidden">
                <div class="d-flex flex-column col-12 flex-grow-1">
                    <div class="d-flex col-12 justify-content-around p-1 px-2" style="background-color: ${index % 2 ? "rebeccapurple" : "#04857c"};color: #fff">
                        <div class="flex-center gap-1 pe-2">
                            <span class="flex-shrink-0" style="color: #e1e1e1">شرح کالا: </span>
                            <span class="fMedium text-center">${escapeHtml(item.productSmallName ?? "")} ${escapeHtml(item.product ?? "")} ${item.printable ? "<span class='fbold'>(چاپدار)</span>" : ""}</span>
                        </div>
                        <div class="flex-center gap-1">
                            <span class="flex-shrink-0" style="color: #e1e1e1">مقدار: </span>
                            <span class="fMedium text-center" style="white-space: nowrap">
                                <span>${Number(item.weightCount)?.toLocaleString(undefined, { maximumFractionDigits: 4 }) ?? ""}</span>
                                <span>${escapeHtml(item.unitTxt ?? "")}</span>
                            </span>
                        </div>
                    </div>
                </div>
                <div class="d-flex flex-column gap-2 align-items-center justify-content-center w-100 p-2 px-1 px-sm-2 px-lg-3">
                    <div class="infoContainerSupply col-12" style="font-size:clamp(11px,2.5vw,13px)">
                    </div>
                    ${supplyAccess.canCreate ? `<button type="button" onclick="toggleSupplyItemModal(${index})" class="flex-center gap-1 ${index % 2 ? "buttonPurple2" : "buttonGreen2"}" style="height: 26px;font-size: 12px;padding-inline: 10px !important;" >
                        افزودن تامین
                        <svg style="width: 16px;height: 16px" fill="none" viewBox="0 0 24 24" stroke-width="2" stroke="currentColor"><path stroke-linecap="round" stroke-linejoin="round" d="M12 4.5v15m7.5-7.5h-15"></path></svg>
                    </button>` : ""}
                </div>
            </div>
            ${index !== taminPreFac.preFactorItems.length - 1 ? `<div style="width: 95%;height:1px; margin: 10px auto;background-color:darkviolet"></div>` : ""}
        `;
        
        const supplyItems = normalItems.filter(x => x.pfItemId === item.id);
        suppliesData.push(supplyItems);
        
        refreshInfoItemsSupplies(divPfItem, supplyItems);
        
        container.appendChild(divPfItem);
    });
}


function showExtraTaminWrapper(show = true, wrapperSelector, wrapperBtnSelector) {
    setAmountTaminModal.querySelector(wrapperSelector).classList.toggle("d-none", !show);
    setAmountTaminModal.querySelector(wrapperBtnSelector).classList.toggle("d-none", show);
}


const addExtraItemSupplyModal = document.getElementById("addExtraItemSupplyModal");
function toggleSupplyExtraItemModal() {
    if (!addExtraItemSupplyModal) return;
    mySer.emptyForm("addExtraItemSupplyForm");
    addExtraItemSupplyModal.dataset.index = "";
    ModalToggle(addExtraItemSupplyModal);
}
const addWasteItemSupplyModal = document.getElementById("addWasteItemSupplyModal");
function toggleSupplyWasteItemModal() {
    if (!addWasteItemSupplyModal) return;
    mySer.emptyForm("addWasteItemSupplyForm");
    addWasteItemSupplyModal.dataset.index = "";
    ModalToggle(addWasteItemSupplyModal);
}

let supplyItemsExtra = [];
function createSetAmountTaminExtras(extraItems) {
    supplyItemsExtra = [...extraItems];
    
    const extraSelect = addExtraItemSupplyModal?.querySelector("#addExtraItemSupplyTitle");
    const supplierSelect = addExtraItemSupplyModal?.querySelector("#addExtraItemSupplierId");
    const infoContainerExtras = setAmountTaminModal.querySelector(".infoContainerExtras");
    const submitBtnExtra = addExtraItemSupplyModal?.querySelector("#addExtraItemSupplyForm .addExtraItemSupplySubmitBtn");
    
    function handleEditExtra(idx) {
        if (!hasSupplyAmountSetting || !supplyItemsExtra[idx] || !mayEditSupply(supplyItemsExtra[idx]) || !addExtraItemSupplyModal) return;
        toggleSupplyExtraItemModal();
        addExtraItemSupplyModal.dataset.index = idx;
        const item = supplyItemsExtra[idx];
        mySer.convertJsonToForm(item, "addExtraItemSupplyForm");
    }
    
    function handleDeleteExtra(idx) {
        const item = supplyItemsExtra[idx];
        if (!hasSupplyAmountSetting || !item || !mayDeleteSupply(item)) return;
        markSupplyDirty(item);
        if (existingSupply(item)) {
            item.isDeleted = true;
        } else {
            supplyItemsExtra.splice(idx, 1);
        }
        refreshExtraItems();
    }
    
    function createInfoItem(supplyItemExtra, supplyItemExtraIndex) {
        const infoItem = document.createElement("tr");
        infoItem.dataset.index = supplyItemExtraIndex;
        
        infoItem.innerHTML = `
            <td>${escapeHtml(supplyItemExtra.itemTitle ?? "-")}</td>
            <td>${escapeHtml(supplyItemExtra.supplierTxt ?? "-")}</td>
            <td>${supplyItemExtra.totalAmount?.toLocaleString() ?? 0}</td>
            <td>
                <span class="d-flex gap-2 justify-content-center align-items-center" style="font-size: 13px">
                    ${hasSupplyAmountSetting && mayDeleteSupply(supplyItemExtra) ? `<button class="mp deleteBtnExtra flex-center" type="button" style="color:#333;border:none;background-color:transparent">
                      <i class="mp fa fa-trash"></i>
                    </button>` : ""}
                    ${hasSupplyAmountSetting && mayEditSupply(supplyItemExtra) ? `<button class="mp editBtnExtra flex-center" type="button" style="color:#333;border:none;background-color:transparent">
                      <i class="mp fa fa-pencil"></i>
                    </button>` : ""}
                </span>
            </td>
        `;
        
        infoItem.querySelector(".deleteBtnExtra")?.addEventListener("click", () => handleDeleteExtra(supplyItemExtraIndex));
        infoItem.querySelector(".editBtnExtra")?.addEventListener("click", () => handleEditExtra(supplyItemExtraIndex));
        
        return infoItem;
    }
    
    function refreshExtraItems() {
        const hasExtra = supplyItemsExtra.some(x => !x.isDeleted);
        showExtraTaminWrapper(hasExtra, "#extraTaminWrapper", "#showExtraTaminWrapperBtn");
        infoContainerExtras.innerHTML = hasExtra ?
            `<table class="table table-bordered supplyItemsTable">
                <thead>
                    <tr>
                        <th>عنوان هزینه</th>
                        <th>تامین کننده</th>
                        <th>بهای کل</th>
                        <th>عملیات</th>
                    </tr>
                </thead>
                <tbody>
                </tbody>
            </table>` : "";
        
        supplyItemsExtra.forEach((item, idx) => {
            if (!item.isDeleted) {
                infoContainerExtras.querySelector("tbody").appendChild(createInfoItem(item, idx));
            }
        });
    }
    
    async function handleSubmitExtra() {
        if (!hasSupplyAmountSetting || window.AccessLive?.isEditingLocked() || !await mySer.CheckValidForm("addExtraItemSupplyForm")) return;
        const editIndex = addExtraItemSupplyModal.dataset.index;
        
        const selectedOptionSupTxt = supplierSelect.options[supplierSelect.selectedIndex];
        const selectedOptionExtraTxt = extraSelect.options[extraSelect.selectedIndex];
        const data = {
            ...mySer.convertFormToJSON("addExtraItemSupplyForm"),
            itemTitle: selectedOptionExtraTxt.text,
            supplierTxt: selectedOptionSupTxt.value ? selectedOptionSupTxt.text : null,
            pfId: taminPreFac.id,
            pfSerial: taminPreFac.serialNumber.toString(),
            supplyType: 2,
            supplyTypeTxt: "هزینه اضافی",
        };
        if (!data.supplierId)
            data.supplierId = null;
        
        
        delete data.pfItemId;
        
        if (editIndex !== "") {
            const original = supplyItemsExtra[editIndex];
            if (!original || !mayEditSupply(original)) return;
            markSupplyDirty(original);
            supplyItemsExtra[editIndex] = {
                ...supplyItemsExtra[editIndex],
                ...data,
            };
        } else {
            if (!supplyAccess.canCreate) return;
            supplyItemsExtra.push(data);
        }
        
        toggleSupplyExtraItemModal();
        refreshExtraItems();
        
        const amountTaminContainer = setAmountTaminModal.querySelector("#amountTaminContainer");
        amountTaminContainer.scrollTo({ top: amountTaminContainer.scrollHeight, behavior: "smooth" });
    }
    
    if (submitBtnExtra) submitBtnExtra.onclick = handleSubmitExtra;
    
    refreshExtraItems();
}

let supplyItemsWaste = [];
function createSetAmountTaminWaste(wasteItems) {
    supplyItemsWaste = [...wasteItems];
    
    const infoContainerWaste = setAmountTaminModal.querySelector(".infoContainerWaste");
    const submitBtnWaste = addWasteItemSupplyModal?.querySelector("#addWasteItemSupplyForm .addWasteItemSupplySubmitBtn");
    
    function handleEditWaste(idx) {
        if (!hasSupplyAmountSetting || !supplyItemsWaste[idx] || !mayEditSupply(supplyItemsWaste[idx]) || !addWasteItemSupplyModal) return;
        toggleSupplyWasteItemModal();
        addWasteItemSupplyModal.dataset.index = idx;
        const item = supplyItemsWaste[idx];
        mySer.convertJsonToForm(item, "addWasteItemSupplyForm");
    }
    
    function handleDeleteWaste(idx) {
        const item = supplyItemsWaste[idx];
        if (!hasSupplyAmountSetting || !item || !mayDeleteSupply(item)) return;
        markSupplyDirty(item);
        if (existingSupply(item)) {
            item.isDeleted = true;
        } else {
            supplyItemsWaste.splice(idx, 1);
        }
        refreshWasteItems();
    }
    
    function createInfoItem(supplyItem, index) {
        const infoItem = document.createElement("tr");
        infoItem.dataset.index = index;
        
        infoItem.innerHTML = `
            <td>${escapeHtml(supplyItem.itemTitle ?? "")}</td>
            <td>${Number(supplyItem.weight)?.toLocaleString(undefined, { maximumFractionDigits: 4 }) ?? ""}</td>
            <td>${supplyItem.totalAmount?.toLocaleString() ?? 0}</td>
            <td>
                <span class="d-flex gap-2 justify-content-center align-items-center" style="font-size: 13px;color:#333">
                    ${hasSupplyAmountSetting && mayDeleteSupply(supplyItem) ? `<span class="deleteBtnExtra d-inline-flex cursor-pointer">
                      <i class="mp fa fa-trash"></i>
                    </span>` : ""}
                    ${hasSupplyAmountSetting && mayEditSupply(supplyItem) ? `<span class="editBtnExtra d-inline-flex cursor-pointer">
                      <i class="mp fa fa-pencil"></i>
                    </span>` : ""}
                </span>
            </td>
        `;
        
        infoItem.querySelector(".deleteBtnExtra")?.addEventListener("click", () => handleDeleteWaste(index));
        infoItem.querySelector(".editBtnExtra")?.addEventListener("click", () => handleEditWaste(index));
        
        return infoItem;
    }
    
    function refreshWasteItems() {
        const hasWaste = supplyItemsWaste.some(x => !x.isDeleted);
        showExtraTaminWrapper(hasWaste, "#wasteTaminWrapper", "#showWasteTaminWrapperBtn");
        
        infoContainerWaste.innerHTML = hasWaste ? `
            <table class="table table-bordered supplyItemsTable">
                <thead>
                    <tr>
                        <th>عنوان ضایعات</th>
                        <th>وزن</th>
                        <th>بهای کل</th>
                        <th>عملیات</th>
                    </tr>
                </thead>
                <tbody></tbody>
            </table>` : "";
        
        supplyItemsWaste.forEach((item, idx) => {
            if (!item.isDeleted) {
                infoContainerWaste.querySelector("tbody").appendChild(createInfoItem(item, idx));
            }
        });
    }
    
    async function handleSubmitWaste() {
        if (!hasSupplyAmountSetting || window.AccessLive?.isEditingLocked() || !await mySer.CheckValidForm("addWasteItemSupplyForm")) return;
        const editIndex = addWasteItemSupplyModal.dataset.index;
        
        const data = {
            ...mySer.convertFormToJSON("addWasteItemSupplyForm"),
            pfId: taminPreFac.id,
            pfSerial: taminPreFac.serialNumber.toString(),
            supplyType: 3,
            supplyTypeTxt: "ضایعات",
        };
        
        if (editIndex !== "") {
            const original = supplyItemsWaste[editIndex];
            if (!original || !mayEditSupply(original)) return;
            markSupplyDirty(original);
            supplyItemsWaste[editIndex] = {
                ...supplyItemsWaste[editIndex],
                ...data,
            };
        } else {
            if (!supplyAccess.canCreate) return;
            supplyItemsWaste.push(data);
        }
        
        toggleSupplyWasteItemModal();
        refreshWasteItems();
        
        const amountTaminContainer = setAmountTaminModal.querySelector("#amountTaminContainer");
        amountTaminContainer.scrollTo({ top: amountTaminContainer.scrollHeight, behavior: "smooth" });
    }
    
    if (submitBtnWaste) submitBtnWaste.onclick = handleSubmitWaste;
    
    refreshWasteItems();
}

const submitAmountTaminModal = async () => {
    const model = [...suppliesData.flat(), ...supplyItemsExtra, ...supplyItemsWaste]
        .filter(row => existingSupply(row) ? dirtySupplyIds.has(supplyKey(row)) : !row.isDeleted);
    if (!model.length) return true;
    if (model.some(row => row.isDeleted ? !mayDeleteSupply(row) : !mayEditSupply(row))) {
        toastifyError("مجوز ثبت تغییرات بهای تأمین را ندارید.");
        return false;
    }
    const id = taminPreFac.id;
    const result = await sendApiRequest({
        url: "/Supply/AddSupply", method: "POST", data: model,
        successMsg: "بهای تامین با موفقیت ثبت شد", returnFullResponse: true
    });
    if (!result) return false;
    
    return id;
};

const acceptTaminExpert = async (id, publish = true) => {
    return await sendApiRequest({
        url: "/Factor/AcceptTaminExpert",
        params: { id },
        successMsg: "پیش فاکتور تایید شد.",
        onSuccess: () => publish ? window.PreFactorChanges.publish(id) : undefined,
    });
};

Object.assign(window, { showModalSetAmount, toggleSalesModal, submitSalesModal, showSetSupplyModal, toggleSupplyModal, submitSupplyModal, toggleSupplyItemModal, handleDeleteSupplyItem, handleEditSupplyItem, submitTaminItemFromModal, toggleSupplyExtraItemModal, toggleSupplyWasteItemModal, acceptTaminExpert });
})();
