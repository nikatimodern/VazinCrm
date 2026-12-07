let pFactor = {};
let pFactorItems = [];
let pFactorDescriptionItems = [];
let pfItemIndex = null;
let baseDesPfactor = [];
let typeSubmitPfactor;

let dealData = {};

const preFactorDescriptionSuffix = () => window.innerWidth < 992 ? "Mobile" : window.innerWidth < 1400 ? "Tablet" : "";
const preFactorDescriptionElement = prefix => document.getElementById(prefix + preFactorDescriptionSuffix());
const prePaymentPercentElement = () => preFactorDescriptionElement("prePaymentPercent");

document.addEventListener("input", (e) => {
    if (!e.target.closest("#PreFacItem")) return;
    if (e.target.matches("[name='weightCount']") || e.target.matches("[name='unitAmount']") || e.target.matches("[name='discount']")) {
        calculateItem("PreFacItem");
    }
});
document.addEventListener("change", (e) => {
    if (e.target.matches("#prePaymentPercent, #prePaymentPercentTablet, #prePaymentPercentMobile")) calculatePreFactorText();
});
document.addEventListener("change", (e) => {
    if (e.target.matches("#PreFactor input[type='radio'][name='official']")) {
        const currencyTypeElm = document.querySelector("#PfHeadFormId select[name='currencyType']");
        if (!currencyTypeElm) return;
        pFactor.officialType = Number(e.target.value);
        currencyTypeElm.disabled = pFactor.officialType === 1;
        currencyTypeElm.value = 0;
        
        calculatePreFactorTotals();
        showPFactorItems();
        generatePFactorDescriptions();
        calculatePreFactorText();
    }
});

const showModalAddPfactor = async (type, cusId = null, deal) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "create")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    typeSubmitPfactor = type;
    dealData = deal;
    FLshowLoading();
    baseDesPfactor = await getBaseDescription(0);
    if (!Array.isArray(baseDesPfactor)) { FLshowLoading(false); return; }
    pFactor.customerId = cusId;
    
    baseDesPfactor.filter(f => !f.official).map(item => {
        pFactorDescriptionItems.push({ text: item.text, isDeleted: false, official: item.official });
    });
    showPfDescriptionItems();
    toggleDisplayPrefactorModal();
    
    $("#official").checked = true;
    $("#PreFactor").modal("show");
    $("#date").val(await todayDate());
    
    $("#validityDade").val(await todayDate()); // await tomorrowDate()
    await getAllProductOp("PreFacItem");
    Unit(1);
    FLshowLoading(false);
};
const toggleDisplayPrefactorModal = (isHide = true) => {
    if (setting.setAmountByRoleType !== 2) return;
    /*
    document.querySelectorAll("#PreFactor .descriptionPreFactorBox").forEach(elm => elm.classList.toggle("hideDisplay", isHide));
    document.querySelector("#PreFactor .amountsPreFactorModalBox").classList.toggle("hideDisplay", isHide);
    document.querySelector("#PreFactor .bodyPreFactorModal").classList.toggle("col-xl-9", !isHide);
    
    const dlg = document.querySelector("#PreFactor .modal-dialog");
    dlg.classList.toggle("modal-xl", !isHide);
    dlg.classList.toggle("modal-lg", isHide);
    */
};
const upPfactor = async (id, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "edit")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    typeSubmitPfactor = type;
    
    await getAllProductOp("PreFacItem");
    Unit(1, "PreFacItem");
    baseDesPfactor = await getBaseDescription(0, id);
    if (!Array.isArray(baseDesPfactor)) return;
    
    const data = await getPreFactor(id);
    
    if (!data) return;
    
    toggleDisplayPrefactorModal(data.paymentAmount === 0);
    
    pFactor = data;
    pFactorItems = data.preFactorItems;
    pFactorDescriptionItems = data.descriptions;
    dealData.id = data.dealId;
    dealData.serialNumber = data.dealSerialNumber;
    
    document.querySelectorAll("#PreFactor input[name='official']").forEach((i) => {
        i.checked = Number(i.value) === pFactor.officialType;
    });
    
    const exportValue = data.export ? "1" : "0";
    document.querySelectorAll("#PreFactor input[name='export']").forEach((i) => {
        i.checked = (i.value === exportValue);
    });
    
    const currencyTypeElm = document.querySelector("#PfHeadFormId select[name='currencyType']");
    currencyTypeElm.value = data.currencyType ?? 0;
    currencyTypeElm.toggleAttribute("disabled", pFactor.officialType === 1);
    
    document.getElementById("serialNumber").value = pFactor.serialNumber;
    document.getElementById("date").value = pFactor.date;
    document.getElementById("validityDade").value = pFactor.validityDade;
    
    document.getElementById("sumTotalAmount").textContent = pFactor.sumTotalAmount.toLocaleString();
    document.getElementById("discount").value = pFactor.discount.toLocaleString();
    document.getElementById("totalTax").textContent = pFactor.totalTax.toLocaleString();
    document.getElementById("paymentAmount").textContent = pFactor.paymentAmount.toLocaleString();
    
    showPFactorItems();
    showPfDescriptionItems();
    ModalToggle("#PreFactor");
};

async function getPreFactor(id) {
    return await sendApiRequest({
        url: "/Factor/GetPFactor",
        params: { id },
    });
}

const cancelPreFactor = () => {
    ModalToggle("#PreFactor", "hide");
    
    mySer.emptyForm("PreFacItem");
    mySer.emptyForm("PfHeadFormId", [{ name: "currencyType", val: "0" }]);
    
    document.getElementById("serialNumber").value = "";
    document.getElementById("date").value = "";
    document.getElementById("validityDade").value = "";
    document.getElementById("discount").value = "";
    document.getElementById("sumTotalAmount").innerHTML = "";
    document.getElementById("totalTax").innerHTML = "";
    document.getElementById("paymentAmount").innerHTML = "";
    document.getElementById("preFactorItemId").innerHTML = "";
    document.getElementById("preFactorItemId").classList.remove("AlertReq");
    
    document.getElementById("descriptionId").value = "";
    document.getElementById("descriptionIdTablet").value = "";
    document.getElementById("descriptionIdMobile").value = "";
    
    document.querySelectorAll("#prePaymentPercent, #prePaymentPercentTablet, #prePaymentPercentMobile").forEach(select => {
        select.value = select.querySelector("option:default")?.value ?? select.options[0]?.value ?? "";
    });
    
    pFactor = {};
    pFactorItems = [];
    pFactorDescriptionItems = [];
    cancelUpdatePfItem();
};

/*const calculatePreFactorText = () => {
    const model = pFactorItems.filter(f => !f.isDeleted);
    const currencyTypeElm = document.querySelector("#PfHeadFormId select[name='currencyType']");
    const currencyTxt = currencyTypeElm.options[currencyTypeElm.selectedIndex].text.trim();
    const prePaymentPercent = Number(prePaymentPercentElm.value);
    
    let sumTotal = pFactor.paymentAmount;
    
    let valueText;
    const kelisheItems = model.filter(item => item.productSmallName.includes("کلیشه"));
    const cilandrItems = model.filter(item => item.productSmallName.includes("سیلندر"));
    
    let kelisheTotalAmount, cilandrTotalAmount;
    
    if (pFactor.officialType) {
        kelisheTotalAmount = kelisheItems.reduce((sum, item) => {
            let totalAmount = Number(SeparatedNumberRemove(item.totalAmount));
            return sum + totalAmount + (totalAmount * 0.1);
        }, 0);
        
        
        cilandrTotalAmount = cilandrItems.reduce((sum, item) => {
            let totalAmount = Number(SeparatedNumberRemove(item.totalAmount));
            return sum + totalAmount + (totalAmount * 0.1);
        }, 0);
    } else {
        kelisheTotalAmount = kelisheItems.reduce((sum, item) => sum + Number(SeparatedNumberRemove(item.totalAmount)), 0);
        cilandrTotalAmount = cilandrItems.reduce((sum, item) => sum + Number(SeparatedNumberRemove(item.totalAmount)), 0);
    }
    
    
    const totalWithoutBoth = sumTotal - (kelisheTotalAmount + cilandrTotalAmount); //مبلغ کل بدون کلیشه و سیلندر و مالیات
    
    const prePayment = (totalWithoutBoth * (prePaymentPercent / 100)) || 0;
    
    if (kelisheItems.length > 0 && cilandrItems.length > 0) {
        const finalTotalAmount = prePayment + kelisheTotalAmount + cilandrTotalAmount;
        valueText = `${prePaymentPercent} درصد مبلغ کل ${prePayment.toLocaleString()} ${currencyTxt} و تمام مبلغ کلیشه و سیلندر ${(kelisheTotalAmount + cilandrTotalAmount).toLocaleString()} ${currencyTxt} که جمعا معادل ${(finalTotalAmount).toLocaleString()} ${currencyTxt} می‌شود در ابتدای کار دریافت خواهد شد`;
    } else if (kelisheItems.length > 0) {
        const finalTotalAmount = prePayment + kelisheTotalAmount;
        valueText = `${prePaymentPercent} درصد مبلغ کل ${prePayment.toLocaleString()} ${currencyTxt} و تمام مبلغ کلیشه ${(kelisheTotalAmount).toLocaleString()} ${currencyTxt} که جمعا معادل ${(finalTotalAmount).toLocaleString()} ${currencyTxt} می‌شود در ابتدای کار دریافت خواهد شد`;
    } else if (cilandrItems.length > 0) {
        const finalTotalAmount = prePayment + cilandrTotalAmount;
        valueText = `${prePaymentPercent} درصد مبلغ کل ${prePayment.toLocaleString()} ${currencyTxt} و تمام مبلغ سیلندر ${(cilandrTotalAmount).toLocaleString()} ${currencyTxt} که جمعا معادل ${(finalTotalAmount).toLocaleString()} ${currencyTxt} می‌شود در ابتدای کار دریافت خواهد شد`;
    } else {
        valueText = `${prePaymentPercent} درصد از مبلغ کل معادل ${prePayment.toLocaleString()} ${currencyTxt} در ابتدای کار دریافت می‌شود `;
    }
    
    document.getElementById(descriptionInpId).value = valueText;
};*/

const calculatePreFactorText = () => {
    const model = pFactorItems.filter(f => !f.isDeleted);
    const currencyTypeElm = document.querySelector("#PfHeadFormId select[name='currencyType']");
    const currencyTxt = currencyTypeElm.options[currencyTypeElm.selectedIndex].text.trim();
    const prePaymentPercent = Number(prePaymentPercentElement()?.value) || 0;
    
    const sumTotal = Number(pFactor.paymentAmount) || 0;
    
    const kelisheItems = model.filter(item => item.productSmallName.includes("کلیشه"));
    const cilandrItems = model.filter(item => item.productSmallName.includes("سیلندر"));
    
    const kelisheTotalAmount = Math.round(
        kelisheItems.reduce((sum, item) => sum + (Number(SeparatedNumberRemove(item.totalAmount)) || 0), 0),
    );
    
    const cilandrTotalAmount = Math.round(
        cilandrItems.reduce((sum, item) => sum + (Number(SeparatedNumberRemove(item.totalAmount)) || 0), 0),
    );
    
    // مبلغ کل بدون کلیشه و سیلندر
    const totalWithoutBoth = Math.max(0, sumTotal - kelisheTotalAmount - cilandrTotalAmount);
    
    const prePayment = Math.round(totalWithoutBoth * prePaymentPercent / 100);
    const toolsTotalAmount = kelisheTotalAmount + cilandrTotalAmount;
    const finalTotalAmount = prePayment + toolsTotalAmount;
    
    let valueText;
    
    if (kelisheItems.length > 0 && cilandrItems.length > 0) {
        valueText =
            `${prePaymentPercent} درصد مبلغ کل ${prePayment.toLocaleString()} ${currencyTxt} ` +
            `و تمام مبلغ کلیشه و سیلندر ${toolsTotalAmount.toLocaleString()} ${currencyTxt} ` +
            `که جمعا معادل ${finalTotalAmount.toLocaleString()} ${currencyTxt} می‌شود ` +
            `در ابتدای کار دریافت خواهد شد`;
    } else if (kelisheItems.length > 0) {
        valueText =
            `${prePaymentPercent} درصد مبلغ کل ${prePayment.toLocaleString()} ${currencyTxt} ` +
            `و تمام مبلغ کلیشه ${kelisheTotalAmount.toLocaleString()} ${currencyTxt} ` +
            `که جمعا معادل ${finalTotalAmount.toLocaleString()} ${currencyTxt} می‌شود ` +
            `در ابتدای کار دریافت خواهد شد`;
    } else if (cilandrItems.length > 0) {
        valueText =
            `${prePaymentPercent} درصد مبلغ کل ${prePayment.toLocaleString()} ${currencyTxt} ` +
            `و تمام مبلغ سیلندر ${cilandrTotalAmount.toLocaleString()} ${currencyTxt} ` +
            `که جمعا معادل ${finalTotalAmount.toLocaleString()} ${currencyTxt} می‌شود ` +
            `در ابتدای کار دریافت خواهد شد`;
    } else {
        valueText =
            `${prePaymentPercent} درصد از مبلغ کل معادل ` +
            `${prePayment.toLocaleString()} ${currencyTxt} ` +
            `در ابتدای کار دریافت می‌شود`;
    }
    
    const descriptionInput = preFactorDescriptionElement("descriptionId");
    if (descriptionInput) descriptionInput.value = valueText;
};


const showPFactorItems = () => {
    document.getElementById("preFactorItemId").replaceChildren(
        generateInvoiceItemDom(pFactorItems, { onDelete: deletePfItem, onUpdate: showUpdatePfItem }),
    );
};

/*
const generateItemPfactorDom = (data, type = "edit-delete") => {
    let ob = `<div class="pf-items-list">`;
    
    data.forEach((item, index) => {
        if (item.isDeleted) return;
        
        item.product ??= "";
        item.discount ??= 0;
        item.row = index + 1;
        const beforeDiscountAmount = calculateTotalPrice(item.weightCount, item.unitAmount);
        
        const beforeDiscountAmountStr = beforeDiscountAmount ? beforeDiscountAmount.toLocaleString() : "-";
        const uAmount = item.unitAmount ? item.unitAmount.toLocaleString() : "-";
        const discountAmount = item.discount ? item.discount.toLocaleString() : "-";
        const tAmount = item.totalAmount ? item.totalAmount.toLocaleString() : "-";
        
        let actionButtons = "";
        
        if (type === "edit-delete") {
            actionButtons = `
                <button type="button" class="pf-item-action" onclick="deletePfItem(${index})">
                    <i class="fa fa-trash"></i>
                </button>
                <button type="button" class="pf-item-action" onclick="showUpdatePfItem(${index})">
                    <i class="fa fa-pencil"></i>
                </button>
            `;
        } else if (type === "select") {
            actionButtons = `
                <button type="button" class="buttonPurple2" onclick="selectPfactorItem('${item.id}')">
                    افزودن
                </button>
            `;
        }
        
        ob += `
            <div class="pf-item-row">
                <div class="InfoDataItemHead">${index + 1}</div>

                <div class="InfoDataItem">
                    <div class="pf-item-printable">
                        ${Number(item.printable) === 1 ? "چـاپـدار" : ""}
                    </div>

                    <div class="pf-item-content">
                        <div class="pf-item-field pf-item-product">
                            <label>شرح کالا</label>
                            <label>
                                <span>${item.productSmallName ?? ""}</span>
                                <span>${item.product ?? ""}</span>
                            </label>
                        </div>
                        
                        <div class="pf-item-field pf-item-quantity">
                            <label>تعداد/مقدار</label>
                            <label>${item.weightCount}</label>
                        </div>
                        
                        <div class="pf-item-field pf-item-unit">
                            <label>واحد</label>
                            <label>${item.unitTxt ?? ""}</label>
                        </div>
                        
                        <div class="pf-item-field pf-item-unit-amount">
                            <label>مبلغ واحد</label>
                            <label>
                                ${uAmount}
                                ${item.currencyTypeTxt ?? ""}
                            </label>
                        </div>
                        
                        <div class="pf-item-field pf-item-beforeDiscount">
                            <label><span class="d-none d-sm-inline">مبلغ </span>قبل تخفیف</label>
                            <label>
                                ${beforeDiscountAmountStr}
                                ${item.currencyTypeTxt ?? ""}
                            </label>
                        </div>
                        
                        <div class="pf-item-field pf-item-discount">
                            <label>تخفیف</label>
                            <label>
                                ${discountAmount}
                                ${item.currencyTypeTxt ?? ""}
                            </label>
                        </div>
                        
                        <div class="pf-item-field pf-item-total">
                            <label>مبلغ نهایی</label>
                            <label>
                                ${tAmount}
                                ${item.currencyTypeTxt ?? ""}
                            </label>
                        </div>
                    </div>

                    <div class="InfoDataItemOp pf-item-actions">
                        ${actionButtons}
                    </div>
                </div>
            </div>
        `;
    });
    
    ob += `</div>`;
    return ob;
};
*/

/*
const generateItemPfactorDom = (data, type = "edit-delete") => {
    let ob = `<div class="d-flex flex-column w-100" style="gap:5px">`;
    data.forEach((item, index) => {
        if (item.isDeleted) return;
        if (item.product == null) item.product = "";
        
        item.row = index + 1;
        const uAmount = item.unitAmount.toLocaleString();
        const tAmount = item.totalAmount.toLocaleString();
        
        let actionButtons = "";
        
        if (type === "edit-delete") {
            actionButtons = `
                <button class="flex-center" style="color:#3f0e6e">
                    <i class="fa fa-trash" onclick="deletePfItem(${index})"></i>
                </button>
                <button class="flex-center" style="color:#3f0e6e">
                    <i class="fa fa-pencil" onclick="showUpdatePfItem(${index})"></i>
                </button>
            `;
        } else if (type === "select") {
            actionButtons = `
                <button class="buttonPurple2" onclick="selectPfactorItem('${item.id}')">
                    افزودن
                </button>
            `;
        }
        
        ob += `
            <div class="d-flex w-100">
                <div class="InfoDataItemHead">
                    <label class="fbold">${index + 1}</label>
                </div>
                <div class="InfoDataItem">
                    <div class="flex-center flex-column flex-shrink-0 px-2" style="width: 22px">
                        <label class="fbold" style="writing-mode: sideways-lr">${Number(item.printable) === 1 ? "چـاپـدار" : ""}</label>
                    </div>
                    <div class="d-flex justify-content-between flex-wrap w-100">
                        <div class="col-12 col-lg-5 InfoDataItemOp">
                            <label>شرح کالا</label>
                            <label class="px-2 d-flex gap-1 fbold">
                                <span>${item.productSmallName}</span>
                                <span>${item.product}</span>
                            </label>
                        </div>
                        <div class="d-lg-none" style="width:90%;margin-block: 4px;margin-inline: auto; height:1px; background-color:rgba(0,0,0,0.15);"></div>
                        <div class="col-6 col-lg-1 InfoDataItemOp">
                            <label>تعداد/مقدار</label>
                            <label class="fbold">${item.weightCount}</label>
                        </div>
                        <div class="col-6 col-lg-1 InfoDataItemOp">
                            <label>واحد</label>
                            <label class="fbold">${item.unitTxt}</label>
                        </div>
                        <div class="d-lg-none" style="width:90%;margin-block: 4px;margin-inline: auto; height:1px; background-color:rgba(0,0,0,0.15);"></div>
                        <div class="col-6 col-lg-2 InfoDataItemOp">
                            <label>مبلغ واحد</label>
                            <label class="fbold">${uAmount === "0" ? "-" : uAmount} ${item.currencyTypeTxt ?? ""}</label>
                        </div>
                        <div class="col-6 col-lg-2 InfoDataItemOp">
                            <label>مبلغ کل</label>
                            <label class="fbold">${tAmount === "0" ? "-" : tAmount} ${item.currencyTypeTxt ?? ""}</label>
                        </div>
                    </div>

                    <div class="InfoDataItemOp col-auto flex-shrink-0" style="padding-inline: 6px">
                        ${actionButtons}
                    </div>
                </div>
            </div>
        `;
    });
    
    ob += `</div>`;
    return ob;
};
*/


const showPfDescriptionItems = () => {
    let items = "";
    pFactorDescriptionItems.forEach((item, index) => {
        if (!item.isDeleted) {
            items += `
                <li class="d-flex justify-content-between gap-1">
                    <p>${item.text}</p>
                    <span class="cursor-pointer" onclick="deletePfDescriptionItem(${index})">
                        <i class="fa fa-trash"></i>
                    </span>
                </li>
                <div style="width:95%;margin:4px auto;height:1px;background-color:rgba(0,0,0,0.1)"></div>
            `;
        }
    });
    items = `<ul class="mp">${items}</ul>`;
    
    document.querySelectorAll("#PfactorDescId, #PfactorDescIdTablet, #PfactorDescIdMobile").forEach(list => { list.innerHTML = items; });
};

const addPfDescriptionItem = () => {
    const inputElement = preFactorDescriptionElement("descriptionId");
    if (!inputElement) return;
    const val = inputElement.value;
    inputElement.value = "";
    
    if (!val.length) return;
    
    pFactorDescriptionItems.push({ text: val, isDeleted: false, dir: null });
    showPfDescriptionItems();
    
    setTimeout(() => {
        const listElement = preFactorDescriptionElement("PfactorDescId");
        if (listElement) listElement.scrollTop = listElement.scrollHeight;
    }, 100);
};


const deletePfDescriptionItem = (index) => {
    if (!pFactorDescriptionItems[index].id) {
        pFactorDescriptionItems.splice(index, 1);
    } else {
        pFactorDescriptionItems[index].isDeleted = true;
    }
    showPfDescriptionItems();
};

const addPfItem = async () => {
    document.getElementById("preFactorItemId").classList.remove("AlertReq");
    
    if (!await mySer.CheckValidForm("#PreFacItem")) return false;
    if (!validatePfItemDiscount("PreFacItem")) return false;
    
    const productCodeElm = document.querySelector("#PreFacItem select[name='productCode']");
    const unitElm = document.querySelector("#PreFacItem select[name='unit']");
    
    const data = mySer.convertFormToJSON("#PreFacItem");
    
    data.productSmallName = productCodeElm.options[productCodeElm.selectedIndex].text;
    data.unitTxt = unitElm.options[unitElm.selectedIndex].text;
    
    data.totalAmount = Number(SeparatedNumberRemove(data.totalAmount)) || 0;
    data.unitAmount = Number(SeparatedNumberRemove(data.unitAmount)) || 0;
    data.discount = Number(SeparatedNumberRemove(data.discount)) || 0;
    
    pFactorItems.push(data);
    pFactor.PreFactorItems = pFactorItems;
    
    calculatePreFactorTotals();
    showPFactorItems();
    calculatePreFactorText();
    
    mySer.emptyForm("PreFacItem");
    document.getElementById("printableF")?.focus();
    return true;
};

const updatePfItem = async () => {
    if (!await mySer.CheckValidForm("#PreFacItem")) return false;
    if (!validatePfItemDiscount("PreFacItem")) return false;
    
    const form = document.getElementById("PreFacItem");
    
    const productCode = form.elements.namedItem("productCode");
    const unit = form.elements.namedItem("unit");
    
    const data = mySer.convertFormToJSON("#PreFacItem");
    
    data.productSmallName = productCode.options[productCode.selectedIndex].text;
    data.unitTxt = unit.options[unit.selectedIndex].text;
    
    data.totalAmount = Number(SeparatedNumberRemove(data.totalAmount)) || 0;
    data.discount = Number(SeparatedNumberRemove(data.discount)) || 0;
    data.unit = Number(SeparatedNumberRemove(data.unit)) || 0;
    data.unitAmount = Number(SeparatedNumberRemove(data.unitAmount)) || 0;
    
    
    pFactorItems[pfItemIndex] = {
        ...pFactorItems[pfItemIndex],
        ...data,
    };
    
    
    calculatePreFactorTotals();
    showPFactorItems();
    calculatePreFactorText();
    
    toastifySuccess("با موفقیت ویرایش شد!");
    cancelUpdatePfItem();
};


const deletePfItem = (index) => {
    let item = pFactorItems[index];
    
    if (item.id) {
        item.isDeleted = true;
    } else {
        pFactorItems.splice(index, 1);
    }
    
    calculatePreFactorTotals();
    showPFactorItems();
    calculatePreFactorText();
};

const showUpdatePfItem = (index) => {
    if (window.innerWidth < 992) {
        ModalToggle("ItemPreFactorModal");
    }
    pfItemIndex = index;
    
    mySer.convertJsonToForm(pFactorItems[index], "PreFacItem");
    document.getElementById("AddBtnId").classList.add("d-none");
    document.getElementById("CancelBtnId").classList.add("d-none");
    document.getElementById("UpBtnId").classList.remove("d-none");
};

const cancelUpdatePfItem = () => {
    mySer.emptyForm("PreFacItem");
    pfItemIndex = null;
    
    document.getElementById("AddBtnId").classList.remove("d-none");
    document.getElementById("CancelBtnId").classList.remove("d-none");
    document.getElementById("UpBtnId").classList.add("d-none");
    
    if (window.innerWidth < 992) {
        canselModalItemPreFactor();
    }
};

const addItemPreFactor = async () => {
    FLshowLoading();
    const isValid = await addPfItem();
    FLshowLoading(false);
    if (isValid) {
        ModalToggle("ItemPreFactorModal");
        toastifySuccess("با موفقیت اضافه شد!");
    }
};

const canselModalItemPreFactor = () => {
    mySer.emptyForm("PreFacItem");
    ModalToggle("ItemPreFactorModal", "hide");
};

/*
const calculatePreFactorTotals = () => {
    return calculateInvoiceTotals({
        items: pFactorItems,
        invoice: pFactor,
        discountInputId: "discount",
        sumTotalAmountId: "sumTotalAmount",
        totalTaxId: "totalTax",
        paymentAmountId: "paymentAmount",
    });
};
*/

const calculatePreFactorTotals = (updateItemsFromDiscount = false) => {
    return calculateInvoiceTotals({
        items: pFactorItems,
        invoice: pFactor,
        discountInputId: "discount",
        sumTotalAmountId: "sumTotalAmount",
        totalTaxId: "totalTax",
        paymentAmountId: "paymentAmount",
        updateItemsFromDiscount,
    });
};

document.addEventListener("input", (e) => {
    if (!e.target.matches("#PreFactor #discount")) return;
    calculatePreFactorTotals(true);
    
    showPFactorItems();
    calculatePreFactorText();
});


const generatePFactorDescriptions = () => {
    if (pFactor.officialType === 0) { //اگر غیر رسمی بود
        pFactorDescriptionItems = pFactorDescriptionItems.filter(item => {
            if (item.official === true) {
                if (item.id == null) {
                    return false;
                    
                } else {
                    item.isDeleted = true;
                }
            }
            return true;
        });
    } else { //اگر رسمی بود
        pFactorDescriptionItems = [
            ...pFactorDescriptionItems.filter(item => !item.official),
            ...baseDesPfactor.filter(item => item.official),
        ];
    }
    showPfDescriptionItems();
    if (pFactor.officialType === 1) {
        setTimeout(() => {
            const listElement = preFactorDescriptionElement("PfactorDescId");
            if (listElement) listElement.scrollTop = listElement.scrollHeight;
        }, 100);
    }
};


const submitPreFactor = async () => {
    const dateInput = document.getElementById("date");
    const validityDateInput = document.getElementById("validityDade");
    
    if (!await mySer.CheckValidForm("#PfHeadFormId") || !validityDateInput.value || !dateInput.value) {
        return;
    }
    
    const activeItems = pFactorItems.filter(item => !item.isDeleted);
    
    if (!activeItems.length) {
        document.getElementById("preFactorItemId").classList.add("AlertReq");
        toastifyError("پیش فاکتور خالی است");
        return;
    }
    
    await submitPreFactorOk();
};

const submitPreFactorOk = async () => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", pFactor.id && pFactor.id !== '00000000-0000-0000-0000-000000000000' ? 'edit' : 'create')) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    const dateInput = document.getElementById("date");
    const validityDateInput = document.getElementById("validityDade");
    
    const currencyTypeElement = document.querySelector("#PfHeadFormId select[name='currencyType']");
    
    pFactor.serialNumber = Number(document.getElementById("serialNumber").value);
    pFactor.date = toEnglishDigits(dateInput.value);
    pFactor.validityDade = toEnglishDigits(validityDateInput.value);
    pFactor.descriptions = pFactorDescriptionItems;
    pFactor.export = document.getElementById("export").checked;
    pFactor.dealId = dealData.id;
    pFactor.dealSerialNumber = dealData.serialNumber;
    
    pFactor.currencyType = Number(currencyTypeElement.value);
    pFactor.currencyTypeTxt = currencyTypeElement.options[currencyTypeElement.selectedIndex].text.trim();
    
    await sendApiRequest({
        url: "/Factor/AddPrefactor",
        method: "POST",
        data: pFactor,
        successMsg: "پیش‌فاکتور با موفقیت ثبت شد.",
        
        onSuccess: async () => {
            if (typeSubmitPfactor === 0) { // PreFactor/Factor
                await GetPreFactorPartial();
            } else if (typeSubmitPfactor === 1) { // CustomerProfile
                await getAllPreFactor();
            } else if (typeSubmitPfactor === 2) { // SalesAdmin
                await GetPreFactorSalesAdmin();
            } else if (typeSubmitPfactor === 4) {  // Deal
                await refreshDealPreFactors();
                
                if (typeof getAllDeals === "function") {
                    await getAllDeals();
                }
                
                if (!isModalOpen("dealPreFactorsModal")) {
                    await showModalDealPreFactors(dealData);
                }
            }
            
            cancelPreFactor();
        },
    });
};

// Legacy callers remain on this compatibility path until stage 6.2.
async function refreshSharedPreFactorContext(passType) {
    if (passType === 0 && typeof GetPreFactorPartial === "function") await GetPreFactorPartial();
    else if (passType === 1 && typeof getAllPreFactor === "function") await getAllPreFactor();
    else if (passType === 4 && typeof refreshDealPreFactors === "function") await refreshDealPreFactors();
}

async function runSharedPreFactorWorkflow(id, operation) {
    const operations = {
        ApproveSales: ["ApproveSales", "تأیید فروش"],
        ApproveFinancial: ["ApproveFinancial", "تأیید مالی"],
        RejectFinancial: ["RejectFinancial", "لغو تأیید مالی"],
        RejectTaminExpert: ["RejectTamin", "لغو تأیید تأمین"]
    };
    const entry = operations[operation];
    if (!entry || window.AccessLive?.can("PreFactor", entry[0]) === false) return;
    const endpoint = operation === "ApproveSales" ? "AcceptSalesAdmin"
        : operation === "ApproveFinancial" ? "AcceptFinancial" : operation;
    await confirmAlert({
        title: entry[1],
        icon: "question",
        onConfirm: async () => await sendApiRequest({
            url: "/Factor/" + endpoint, params: { id },
            successMsg: "عملیات با موفقیت انجام شد",
            onSuccess: () => window.PreFactorChanges.publish(id)
        })
    });
}

function showSharedPreFactorClose(button) {
    const { pfId, pfAmount, pfSerial, pfCustomer } = button.dataset;
    ShowModalExpireDescription(pfId, pfAmount, pfSerial, pfCustomer, null, true);
}

let expirePfModalId = null;
let expirePfSharedContext = false;
let expirePfModalPassType = null;
const ShowModalExpireDescription = (PfId, amount, serial, name, _formCode, sharedContext = false) => {
    expirePfSharedContext = sharedContext;
    expirePfModalPassType = _formCode;
    expirePfModalId = PfId;
    
    document.getElementById("M_ex_Serial").textContent = serial;
    document.getElementById("M_ex_Name").textContent = name;
    document.getElementById("M_ex_TAmount").textContent = amount;
    ModalToggle("ModalExpireDescription", "show");
};

const SubmitDescExpirePreFactor = async () => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "close")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    if (!await mySer.CheckValidForm("#descExpirePfactor")) return;
    
    const data = mySer.convertFormToJSON("#descExpirePfactor");
    
    const description = Number(data.M_ex_Item) === 0
        ? data.des
        : document.getElementById("M_ex_Item").selectedOptions[0].text;
    
    const id = expirePfModalId;
    const sharedContext = expirePfSharedContext;
    const legacyPassType = expirePfModalPassType;
    await sendApiRequest({
        method: "POST",
        url: "/Factor/ExpirePreFactor",
        data: { id, description },
        successMsg: "پیش‌فاکتور با موفقیت بسته شد",
        onSuccess: async () => {
            if (sharedContext) {
                await window.PreFactorChanges.publish(id);
            } else if (legacyPassType === 3) {
                GetPreFactorSalesAdmin();
            } else if (legacyPassType === 4) {
                GetSelesExpertPartial();
            }
            ModalToggle("ModalExpireDescription", "hide");
        },
    });
};

document.addEventListener("change", (e) => {
    if (!e.target.matches("#ModalExpireDescription #M_ex_Item")) return;
    const textareaWrapper = document.getElementById("descExpirePfactorID");
    const textarea = document.getElementById("descExpirePfactorIdTxt");
    if (Number(e.target.value) === 0) {
        textareaWrapper.style.display = "";
        textarea.setAttribute("required", "");
    } else {
        textareaWrapper.style.display = "none";
        textarea.removeAttribute("required");
    }
});


const deletePreFactor = async (id, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "delete")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    const impact = await sendApiRequest({ url: "/Factor/GetPreFactorDeleteImpact", params: { id } });
    if (!impact) return;
    const related = [];
    if (impact.factors > 0) related.push(impact.factors + " فاکتور");
    if (impact.orders > 0) related.push(impact.orders + " حواله تولید");
    if (impact.statements > 0) related.push(impact.statements + " صورتحساب");
    await deleteItem({
        url: `/Factor/DelPreFactor/${id}`,
        text: related.length ? "این پیش‌فاکتور دارای " + related.join("، ") + " است. آیا با وجود اسناد مرتبط از حذف آن مطمئن هستید؟"
            : "آیا از حذف پیش‌فاکتور مطمئن هستید؟",
        callback: async () => {
            if (type === 0) { // PreFactor/Factor
                await GetPreFactorPartial();
            } else if (type === 1) { // CustomerProfile
                await getAllPreFactor();
                getAllDetailAmount();
            } else if (type === 2) { // SalesAdmin
                await GetPreFactorSalesAdmin();
            } else if (type === 4) { //deal
                await refreshDealPreFactors();
            }
        },
    });
};


let pfIdChangeUser;
async function showModalChangeUsersPf(pfId, cusId) {
    const fields = document.getElementById("changeUserPfFields");
    if (!fields || window.AccessLive?.isEditingLocked()) return;
    fields.replaceChildren();
    const data = await sendApiRequest({
        url: "/Customer/GetUsersForPreFactor",
        params: { cusId, pfId },
    });
    if (!data || (!data.canChangeSales && !data.canChangeSupply)) return;
    pfIdChangeUser = pfId;

    const addField = (id, title, options, addDefault) => {
        const wrapper = document.createElement("div");
        wrapper.className = fields.children.length ? "mt-3" : "";
        const label = document.createElement("label");
        label.htmlFor = id;
        label.className = "form-label fMedium";
        label.textContent = title;
        const select = document.createElement("select");
        select.id = id;
        select.className = "form-select";
        wrapper.append(label, select);
        fields.append(wrapper);
        createOption(select, options, addDefault, "انتخاب", true);
        select.dataset.originalValue = select.value;
    };
    const notice = document.getElementById("changeUserPfSalesNotice");
    notice?.replaceChildren();
    if (data.canChangeSales) {
        addField("selectOptUserPf", "کارشناس فروش", data.salesUsers, false);
        const note = document.createElement("small");
        note.className = "text-muted";
        note.textContent = "با تغییر کارشناس فروش، کارشناس فروش فاکتورهای مرتبط با این پیش‌فاکتور نیز تغییر می‌کند.";
        notice?.append(note);
    }
    if (data.canChangeSupply) addField("selectOptTaminPf", "کارشناس تأمین", data.taminUsers, true);
    ModalToggle("changeUserPfModal");
}

async function submitChangeUsersPf() {
    const modal = document.getElementById("changeUserPfModal");
    const token = modal?.querySelector('[name="__RequestVerificationToken"]')?.value;
    if (!token || window.AccessLive?.isEditingLocked()) return;
    const params = { pfId: pfIdChangeUser };
    const sales = document.getElementById("selectOptUserPf");
    const supply = document.getElementById("selectOptTaminPf");
    if (sales?.value && sales.value !== sales.dataset.originalValue) params.userId = sales.value;
    if (supply?.value && supply.value !== supply.dataset.originalValue) params.taminUserId = supply.value;
    if (!params.userId && !params.taminUserId) return;
    await sendApiRequest({
        url: "/Customer/ChangeUsersPreFactor",
        method: "POST",
        params,
        headers: { RequestVerificationToken: token },
        successMsg: "با موفقیت ثبت شد",
        onSuccess: () => ModalToggle("changeUserPfModal", "hide"),
    });
}

///////////////////////////////////////////////////////////////////////////////////////
const showModalReceiptsPreFactor = async (id) => {
    await getAllReceiptsPreFactor(id);
    $("#AttachmentReceiptModal").modal("show");
};

const getAllReceiptsPreFactor = async (id) => {
    try {
        FLshowLoading();
        const res = await axios(`/Factor/GetAttachmentsInvoiceUploaded/${id}`);
        if (res.status === 200) {
            const { attachments: receipts, accCredits } = res.data;
            
            const container = document.getElementById("ReceiptsContainer");
            container.innerHTML = "";
            if (receipts.length || accCredits.length) {
                receipts.forEach((fileItem) => {
                    const wrapperCard = document.createElement("div");
                    wrapperCard.style = "border:1px solid #ccc; border-radius:8px; padding:10px; text-align:center; box-shadow:0 0 4px rgba(0,0,0,0.1)";
                    
                    const imageBox = createImageBox(fileItem, null, null, false, fileItem._AttachType === 4, "ثبت شد");
                    
                    const footerCard = document.createElement("div");
                    footerCard.style.marginTop = "10px";
                    if (fileItem._AttachType === 5 || fileItem._AttachType === 6) {
                        footerCard.innerHTML = `<button class="buttonGreen2" style="min-width: 72px">ثبت واریزی</button>`;
                        footerCard.querySelector("button").addEventListener("click", () => openPaymentModal(fileItem));
                    } else {
                        footerCard.innerHTML = `<button class="buttonGray" style="min-width: 72px">ویرایش</button>`;
                        footerCard.querySelector("button").addEventListener("click", () => ShowEditModalInvoice(fileItem.entityId));
                    }
                    
                    wrapperCard.append(imageBox, footerCard);
                    container.appendChild(wrapperCard);
                });
                accCredits.forEach((acc) => {
                    const wrapperCard = document.createElement("div");
                    wrapperCard.style = "border:1px solid #ccc; border-radius:8px; padding:10px; text-align:center; box-shadow:0 0 4px rgba(0,0,0,0.1);";
                    
                    wrapperCard.innerHTML = `
                        <div class="boxAttach d-flex flex-column align-items-center justify-content-evenly gap-2" style="pointer-events: none;background-color: #f3f3f3">
                            <span class="fbold" style="font-size: 20px;color: #333">اعتباری</span>
                            <div class="d-flex flex-column align-items-center justify-content-center gap-2">
                                <div class="d-flex align-items-center justify-content-center flex-wrap gap-1">
                                    <span class="text-muted">مبلغ: </span>
                                    <span class="fMedium">${acc.credit.toLocaleString()} <span style="font-size: 12px">ريال</span></span>
                                </div>
                                <div class="d-flex align-items-center justify-content-center flex-wrap gap-1">
                                    <span class="text-muted">تاریخ: </span>
                                    <span class="fMedium">${acc.vosolDate}</span>
                                </div>
                            </div>
                            ${acc.accepted ? `<div class="watermark watermark--success">تایید شد</div>` : ""}
                        </div>
                    `;
                    
                    
                    const footerCard = document.createElement("div");
                    footerCard.style.marginTop = "10px";
                    footerCard.innerHTML = `
                        <button class="${acc.accepted ? "buttonCancel3" : "buttonGreen2"}" style="min-width:72px">
                            ${acc.accepted ? "لغو تایید" : "تایید"}
                        </button>
                    `;
                    footerCard.querySelector("button").addEventListener("click", () => acceptAcc(acc.id, !acc.accepted, acc.pfid));
                    
                    wrapperCard.appendChild(footerCard);
                    container.appendChild(wrapperCard);
                });
            } else {
                container.innerHTML = `
                    <div class="d-flex flex-column align-items-center pb-4">
                        <img src="/Img/no-data.jpg" style="width: clamp(120px, 20vw, 180px)" alt="">
                        <div style="color: #506a77;font-size: clamp(13px, 2.5vw, 15px)">هیچ رسید واریزی برای نمایش وجود ندارد!</div>
                    </div>
                `;
            }
            FLshowLoading(false);
        }
    } catch (err) {
        console.log(err);
    }
};
async function openPaymentModal(fileItem) {
    const divShow = document.getElementById("DivShowSanadPar");
    divShow.innerHTML = "";
    const imageBox = createImageBox(fileItem);
    divShow.appendChild(imageBox);
    
    window.SanadPayList = [fileItem]; // حذف
    //await ShowModalInvoice(1);
}
async function acceptAcc(id, accepted, pfId) {
    await sendApiRequest({
        url: "/Accountancy/ToggleAcceptAcc",
        params: { id, accepted },
        onSuccess: async () => {
            await getAllReceiptsPreFactor(pfId);
            await GetPreFactorFinancialExpert();
        },
    });
}
///////////////////////////////////////////////////////////////////////////////////////

const HandAccepting = async (id, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "approveCustomerManual")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    // The approval command checks the attachment requirement on the server without granting file visibility.
    await confirmAlert({
        title: "تأیید دستی پیش‌فاکتور",
        text: "آیا از تأیید پیش‌فاکتور به نمایندگی از مشتری اطمینان دارید؟",
        icon: "question",
        onConfirm: async () => await acceptPreFactorManual(id, type)
    });
};

const acceptPreFactorManual = async (id, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "approveCustomerManual")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    await sendApiRequest({
        url: "/Factor/AcceptPreFactorManual",
        params: { id },
        successMsg: "پیش‌فاکتور تایید شد",
        onSuccess: async () => {
            if (type === 0) {
                await refreshSharedPreFactorContext(0);
            } else if (type === 1) {
                await getAllPreFactor();
            } else if (type === 3) {
                await GetSelesExpertPartial();
            } else if (type === 4) {
                await refreshDealPreFactors();
                if (typeof getAllDeals === "function") {
                    await getAllDeals();
                }
            }
        },
    });
};

window.AcceptedAttachment = [];
let attachPfId;
let attachmentEditorRevision = 0;
const AttachDoc = async (id) => {
    const revision = ++attachmentEditorRevision;
    const host = document.getElementById("acceptedAttachmentEditorHost");
    const actions = document.getElementById("acceptedAttachmentEditorActions");
    if (!host || !actions) return;
    host.replaceChildren();
    actions.replaceChildren();
    attachPfId = id;
    window.AcceptedAttachment = [];
    await sendApiRequest({
        url: "/Factor/GetAcceptedPreFactorAttachmentEditor",
        params: { id },
        onSuccess: (res) => {
            if (revision !== attachmentEditorRevision) return;
            const data = res.data;
            const deletable = new Set((data.deletableIds || []).map(x => String(x).toLowerCase()));
            window.AcceptedAttachment = (data.attachments || []).map(file => ({
                ...file, canDelete: deletable.has(String(file.id).toLowerCase())
            }));
            const uploader = document.createElement("div");
            uploader.className = "container-uploader";
            if (data.canCreate) {
                const input = document.createElement("input");
                input.type = "file";
                input.id = "AcAtID";
                input.className = "uploadBtn";
                input.multiple = true;
                input.setAttribute("data-varList", "AcceptedAttachment");
                input.setAttribute("data-showList", "imageDisplayAcAt");
                input.setAttribute("data-managed-attachment-editor", "true");
                input.accept = ".jpg,.jpeg,.png,.gif,.webp,.jfif,.pdf,.doc,.docx,.xls,.xlsx,.txt,.zip,.rar,.7z,.bmp,.tif,.tiff";
                const label = document.createElement("label");
                label.htmlFor = input.id;
                label.innerHTML = '<i class="fa fa-upload"></i><span>درج فایل</span>';
                uploader.append(input, label);
            }
            const preview = document.createElement("div");
            preview.id = "imageDisplayAcAt";
            preview.className = "image-display";
            uploader.append(preview);
            host.append(uploader);
            if (data.canCreate || deletable.size > 0) {
                const submit = document.createElement("button");
                submit.type = "button";
                submit.className = "accepted-attachment-submit";
                submit.textContent = "ثبت";
                submit.addEventListener("click", SubmitAcAttach);
                actions.append(submit);
            }
            initializeUploadInputs(host);
            renderManagedAttachmentPreview(window.AcceptedAttachment, preview);
            ModalToggle("Attachments", "show");
        },
    });
};

const SubmitAcAttach = async () => {
    const changes = window.AcceptedAttachment.filter(file => !file.id || file.isDeleted);
    const model = { listAttach: changes, id: attachPfId };
    await sendApiRequest({
        url: "/Factor/AddAcPrefacAttachment",
        method: "POST",
        data: model,
        onSuccess: cancelAttachment,
    });
};

const cancelAttachment = () => {
    attachmentEditorRevision++;
    ModalToggle("Attachments", "hide");
    window.AcceptedAttachment = [];
    document.getElementById("acceptedAttachmentEditorHost")?.replaceChildren();
    document.getElementById("acceptedAttachmentEditorActions")?.replaceChildren();
};


const regUtamin = async (pfId, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "assignTamin")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    if (!await mySer.CheckValidForm(pfId)) return;
    
    const el = document.getElementById("S_" + pfId);
    
    await sendApiRequest({
        url: "/Factor/UtaminReg",
        params: { pfId, usId: el.value },
        onSuccess: async () => {
            if (type === 0) {
                await refreshSharedPreFactorContext(0);
            } else if (type === 1) {
                await getAllPreFactor();
            } else if (type === 4) {
                await refreshDealPreFactors();
            }
        },
    });
};

const resendRegUtamin = async (pfId, userTaminId, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "assignTamin")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    await sendApiRequest({
        url: "/Factor/ResendRegUtamin",
        params: { pfId, usId: userTaminId },
        onSuccess: async () => {
            if (type === 0) {
                await refreshSharedPreFactorContext(0);
            } else if (type === 1) {
                await getAllPreFactor();
            } else if (type === 4) {
                await refreshDealPreFactors();
            }
        },
    });
};

let smsSendedPfId;
let typeSubmitSmsSendPf;
const showMobileModal = async (id, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "sendToCustomer")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    typeSubmitSmsSendPf = type;
    smsSendedPfId = id;
    
    ModalToggle("MobileModal");
    
    await sendApiRequest({
        url: "/Factor/GetCustomerPhone",
        params: { id },
        onSuccess: async (res) => {
            document.getElementById("mobileid").value = res.data;
        },
    });
};

const SendToCustomer = async () => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "sendToCustomer")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    const toNumber = document.getElementById("mobileid").value;
    await sendApiRequest({
        url: "/Factor/SendToCustomer",
        params: { id: smsSendedPfId, toNumber },
        onSuccess: async () => {
            if (typeSubmitSmsSendPf === 0) {
                await refreshSharedPreFactorContext(0);
            } else if (typeSubmitSmsSendPf === 1) {
                await getAllPreFactor();
            } else if (typeSubmitSmsSendPf === 3) {
                await GetSelesExpertPartial();
            } else if (typeSubmitSmsSendPf === 4) {
                await refreshDealPreFactors();
            }
            
            ModalToggle("MobileModal", "hide");
        },
    });
};


let deliveredPfId;
let deliveredType;
const getUndeliveredOrderHeads = async () => {
    const result = await sendApiRequest({
        url: "/Order/GetUndeliveredOrderHeads",
        params: { pfId: deliveredPfId },
    });
    if (result == null) return;
    
    const data = result.trim();
    document.getElementById("UndeliveredOrderHeads").innerHTML = data;
    const deliveredOkBtn = document.getElementById("UndeliveredOrderHeadsModalOkBtn");
    if (data.includes("empty-msg")) {
        deliveredOkBtn.textContent = "اتمام کار";
        return false;
    } else {
        deliveredOkBtn.textContent = "تحویل همه و اتمام کار";
        return true;
    }
};

const delivered = async (id, type) => {
    deliveredPfId = id;
    deliveredType = type;
    
    const hasUndelivered = await getUndeliveredOrderHeads();
    
    if (hasUndelivered) {
        ModalToggle("UndeliveredOrderHeadsModal", "show");
    } else {
        await deliveredOk();
    }
};

const deliveredOk = async () => {
    await confirmAlert({
        title: "اتمام کار!",
        icon: "question",
        confirmText: "بله، به مشتری تحویل داده شد",
        onConfirm: async () => {
            if (await ChangePf(deliveredPfId, 7)) {
                if (deliveredType === 0) {
                    await refreshSharedPreFactorContext(0);
                } else if (deliveredType === 1) {
                    await getAllPreFactor();
                } else if (deliveredType === 4) {
                    await refreshDealPreFactors();
                }
                toastifySuccess("پیش فاکتور اتمام کار خورد");
                
                if (isModalOpen("UndeliveredOrderHeadsModal")) {
                    ModalToggle("UndeliveredOrderHeadsModal", "hide");
                }
            }
        },
    });
};

const backDelivered = async (pfId, passType) => {
    if (await ChangePf(pfId, 6)) {
        if (passType === 0) {
            await refreshSharedPreFactorContext(0);
        } else if (passType === 1) {
            await getAllPreFactor();
        } else if (passType === 4) {
            await refreshDealPreFactors();
        }
    }
};

const ChangePf = async (id, code) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", code === 7 ? "complete" : "undoComplete")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    const result = await sendApiRequest({
        url: "/Factor/ChangeStatePf",
        params: { id, code },
    });
    return result !== null;
};

const Backward = async (id, type) => {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "restoreInvalid")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    await confirmAlert({
        title: "بازگشت!",
        text: "با این اقدام پیش فاکتور به مرحله اول فرایند منتقل می شود. آیا مطمئن هستید؟",
        onConfirm: async () => {
            await sendApiRequest({
                url: "/Factor/Backward",
                params: { id },
                onSuccess: async () => {
                    if (type === 0) {
                        await GetPreFactorPartial();
                    } else if (type === 1) {
                        await getAllPreFactor();
                    } else if (type === 4) {
                        await refreshDealPreFactors();
                    } else if (type === 5) {
                        await GetPreFactorTaminExpert();
                    }
                },
            });
        },
    });
};

async function rejectPreFactor(id, type) { // رد تایید
    const urlMap = {
        12: `/Factor/RejectFinancial/${id}`,
        13: `/Factor/RejectTaminExpert/${id}`,
    };
    
    await sendApiRequest({
        url: urlMap[type],
        successMsg: "پیش‌فاکتور رد تایید شد و در انتظار تایید قرار گرفت",
        onSuccess: async () => {
            switch (type) {
                case 12:
                    await GetPreFactorFinancialExpert();
                    break;
                case 13:
                    await GetPreFactorTaminExpert();
                    break;
            }
        },
    });
}


const showModalDeliverItem = async (pfId, pfItemId) => {
    await sendApiRequest({
        url: "/Factor/GetPartialAllItemFactorDetail",
        params: { pfId, pfItemId },
        onSuccess: (res) => {
            document.getElementById("DeliverDetailBodyId").innerHTML = res.data;
            ModalToggle("DeliverDetailModal", "show");
            initDeliverDataTable("AllItemsFactorDetailTable");
        },
    });
};


const showModalDeliver = async (pfId) => {
    await sendApiRequest({
        url: "/Factor/GetPartialAllItemFactor",
        params: { pfId },
        onSuccess: (res) => {
            document.getElementById("DeliverBodyId").innerHTML = res.data;
            ModalToggle("DeliverModal", "show");
            initDeliverDataTable("AllItemsFactorTable");
        },
    });
};

const initDeliverDataTable = (tableId) => {
    const tableElement = document.getElementById(tableId);
    if (!tableElement) return;
    
    $(tableElement).DataTable({
        paging: false,
        scrollCollapse: true,
        responsive: true,
        //scrollY: "calc(100dvh - 400px)",
        ordering: false,
        searching: false,
        language: languageDatatable,
        layout: null,
    });
};

/* ----------------------------------------------- sendPreFactorToExternalSoftware ----------------------------------------------- */
let externalSotwarePfId;


/*renderExternalSoftwarePreFactors([
    {
        externalSoftwareId: 1,
        externalSoftwareTitle: "سپیدار پلی اتیلن",
        preFactorNumber: "140536",
        externalPreFactorNumber: "140536",
        creationDate: "1405/08/04",
        customerName: "شرکت وزین",
        invoicesCount: 2,
        viewUrl: "/Factor/ExternalDetails/123",
    },
]);*/
async function showPreFactorExternalSotwaresModal(id, serialNumber) {
    if (window.AccessLive && !window.AccessLive.can("PreFactor", "view")) { toastifyError("مجوز این عملیات روی پیش‌فاکتور را ندارید."); return; }
    ExternalFinancialHistory.setSendPermission("externalSoftwarePreFactorsModal", false);
    externalSotwarePfId = id;
    const history = new ExternalFinancialHistory({
        modal: "externalSoftwarePreFactorsModal", list: "externalSoftwarePreFactors",
    });
    history.list.replaceChildren();
    history.show({ title: `مدیریت ارسال پیش‌فاکتور ${serialNumber}` });
    await getPreFactorExternalSotwares(id);
}
async function getPreFactorExternalSotwares(id) {
    await sendApiRequest({
        url: "/Factor/GetExternalSoftwarePreFactors",
        params: { preFactorId: id },
        showLoading: false,
        onSuccess: (res) => {
            if (externalSotwarePfId === id) {
                ExternalFinancialHistory.setSendPermission("externalSoftwarePreFactorsModal", res.data?.capabilities?.canExport === true);
                renderExternalSoftwarePreFactors(res.data?.items ?? [], id);
            }
        },
    });
}



document.addEventListener("click", async (event) => {
    if (event.target.closest("#sendExternalPreFactorBtn")) {
        await sendPreFactorToExternalSoftware(externalSotwarePfId);
    }
});


/**
 * Renders external software pre-factor records.
 */

function renderExternalSoftwarePreFactors(items = [], sourceId = externalSotwarePfId) {
    const history = new ExternalFinancialHistory({
        modal: "externalSoftwarePreFactorsModal",
        list: "externalSoftwarePreFactors",
    });
    const ui = ExternalFinancialHistory;
    history.render(items, {
        emptyText: "این پیش‌فاکتور هنوز در نرم‌افزار مالی ثبت نشده است.",
        card: item => {
            const key = { sourceId, externalSoftwareId: item.externalSoftwareId, mappingId: item.mappingId };
            const card = {
                title: item.externalSoftwareTitle,
                missing: item.isMissing,
                fields: [
                    ["شماره پیش‌فاکتور", item.externalPreFactorNumber],
                    ["مشتری", item.customerName],
                ],
                registration: { date: item.creationDate, by: item.registeredBy },
            };
            if (item.isMissing) {
                card.status = "پیش‌فاکتور در نرم‌افزار مقصد پیدا نشد.";
                if (item.mappingId && item.canDeleteMissing) {
                    card.action = ui.missingMappingAction({
                        modal: history.modal, sourceId, softwareId: item.externalSoftwareId,
                        mappingId: item.mappingId, softwareTitle: item.externalSoftwareTitle,
                        url: "/Factor/DeleteMissingExternalPreFactorMapping",
                        onDeleted: () => getPreFactorExternalSotwares(sourceId),
                    });
                }
                return card;
            }

            if (item.viewUrl) card.view = ui.action("مشاهده سند", { href: item.viewUrl, icon: "fa-eye" });
            card.related = {
                title: "فاکتورهای مرتبط",
                emptyText: "هنوز فاکتوری صادر نشده است.",
                load: async () => {
                    const rows = await sendApiRequest({ url: "/PreFactorDestination/RelatedInvoices",
                        params: key, showLoading: false, showError: false });
                    return Array.isArray(rows) ? rows.map(row => ui.relatedItem({
                        title: "فاکتور فروش",
                        fields: [["شماره فاکتور", row.number], ["مشتری", row.customerName]],
                        registration: { date: row.registeredAt, by: row.registeredBy },
                        view: row.viewUrl ? ui.action("مشاهده سند", { href: row.viewUrl, icon: "fa-eye" }) : null,
                    })) : null;
                },
            };
            if (item.canSynchronizeDestination && item.requiresSynchronization) {
                card.discrepancy = {
                    message: "اقلام یا مبالغ پیش‌فاکتور با ERP مغایرت دارد.",
                    onSynchronize: event => openPreFactorSynchronization(event.currentTarget, key, history.modal),
                };
            }
            if (item.canMaintainDestination) {
                card.operations = [
                    ui.action("ویرایش انتقال", { icon: "fa-pencil-alt",
                        onClick: event => openPreFactorDestinationEdit(event.currentTarget, key, history.modal) }),
                ];
            }
            if (item.canDeleteDestination && !item.isMissing) {
                card.operations ??= [];
                card.operations.push(ui.action("حذف از مقصد", { icon: "fa-trash-alt", danger: true,
                    onClick: event => deletePreFactorDestination(event.currentTarget, key, history.modal) }));
            }
            return card;
        },
    });
}
