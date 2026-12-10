let factor = {};
let factorItems = [];
let factorDescriptionItems = [];
let fItemIndex = null;
let typeSubmitFactor;

let supplyData = [];

let factorIssueBalance = null;
let factorIssueBalanceRequest = 0;

const resetFactorIssueBalance = () => {
    factorIssueBalanceRequest++;
    factorIssueBalance = null;
    const section = document.getElementById("factorIssueCustomerBalance");
    if (section) section.hidden = true;
    setFactorIssueBalanceLoading(false);
};

const setFactorIssueBalanceLoading = isLoading => {
    const button = document.getElementById("factorIssueBalanceRefresh");
    if (!button) return;
    button.disabled = isLoading;
    button.setAttribute("aria-busy", String(isLoading));
    button.querySelector("i")?.classList.toggle("fa-spin", isLoading);
};

const renderFactorIssueBalance = () => {
    const section = document.getElementById("factorIssueCustomerBalance");
    if (!section || section.hidden || !factorIssueBalance) return;
    const format = value => value.toLocaleString("fa-IR");
    const { totalPayments, customerBalance } = factorIssueBalance;
    const projectedBalance = customerBalance + (Number(factor.paymentAmount) || 0);
    document.getElementById("factorIssueTotalPayments").textContent = format(totalPayments);
    const renderBalance = (id, value) => {
        const element = document.getElementById(id);
        const status = value > 0 ? "بدهکار" : value < 0 ? "بستانکار" : "تسویه";
        element.textContent = `${format(Math.abs(value))} ${status}`;
        element.classList.toggle("text-danger", value > 0);
        element.classList.toggle("text-success", value < 0);
    };
    renderBalance("factorIssueCurrentBalance", customerBalance);
    renderBalance("factorIssueProjectedBalance", projectedBalance);
};

const loadFactorIssueBalance = async pfId => {
    const section = document.getElementById("factorIssueCustomerBalance");
    if (!section || !pfId) return;
    const requestId = ++factorIssueBalanceRequest;
    setFactorIssueBalanceLoading(true);
    factorIssueBalance = null;
    section.hidden = false;
    for (const id of ["factorIssueTotalPayments", "factorIssueCurrentBalance", "factorIssueProjectedBalance"]) {
        const element = document.getElementById(id);
        element.textContent = "—";
        element.classList.remove("text-danger", "text-success");
    }
    const message = document.getElementById("factorIssueBalanceMessage");
    message.textContent = "در حال دریافت اطلاعات مالی...";
    const data = await sendApiRequest({
        url: "/Factor/GetFactorIssueCustomerBalance",
        params: { pfId },
        showLoading: false,
        showError: false
    }).catch(() => null);
    if (requestId !== factorIssueBalanceRequest) return;
    setFactorIssueBalanceLoading(false);
    if (!data || !Number.isFinite(data.totalPayments) || !Number.isFinite(data.customerBalance)) {
        message.textContent = "اطلاعات مالی مشتری دریافت نشد.";
        return;
    }
    factorIssueBalance = data;
    message.textContent = "";
    renderFactorIssueBalance();
};

const refreshFactorIssueBalance = async () => {
    const section = document.getElementById("factorIssueCustomerBalance");
    if (!section || section.hidden || !factor.pfactorID || factor.id || factor.parentReturnedId) return;
    if (document.getElementById("factorIssueBalanceRefresh")?.disabled) return;
    await calculateFactorTotals();
    await loadFactorIssueBalance(factor.pfactorID);
};

document.addEventListener("change", async (e) => {
    if (e.target.matches("#Factor input[type='radio'][name='f_official']")) {
        const currencyTypeElm = document.querySelector("#FHeadFormId select[name='currencyType']");
        if (!currencyTypeElm) return;
        factor.officialType = Number(e.target.value);
        currencyTypeElm.toggleAttribute("disabled", factor.officialType === 1);
        await calculateFactorTotals();
        showFactorItems();
    }
});

document.addEventListener("input", (e) => {
    if (!e.target.closest("#FacItem")) return;
    if (e.target.matches("[name='weightCount']") || e.target.matches("[name='unitAmount']") || e.target.matches("[name='discount']")) {
        calculateItem("FacItem");
    }
});

const AddFactor = async (pfId, type = 1) => {
    if (window.AccessLive && !window.AccessLive.can("Factor", "create")) { toastifyError("مجوز این عملیات روی فاکتور را ندارید."); return; }
    resetFactorIssueBalance();
    if (!await isAllowedToAddFactor(pfId)) return;
    
    typeSubmitFactor = type;
    currentFactorContext.passType = type;
    
    
    await getAllProductOp("FacItem");
    Unit(2);
    
    const baseDesFactor = await getBaseDescription(1);
    if (!Array.isArray(baseDesFactor)) return;
    const pfData = await getPreFactor(pfId);
    
    supplyData = await getSuppliesByPfId(pfId);
    if (!supplyData?.length) {
        toastifyError("بهای تامینی ثبت نشده است!");
        return;
    }
    
    const supplyWeights = new Map();
    
    supplyData.forEach(supply => {
        const weight = Number(supply.weight) || 0;
        
        supplyWeights.set(supply.pfItemId, (supplyWeights.get(supply.pfItemId) || 0) + weight);
    });
    
    factorItems = pfData.preFactorItems.map(pfItem => {
        const weightCount = supplyWeights.get(pfItem.id) ?? pfItem.weightCount;
        return {
            ...pfItem,
            pfItemId: pfItem.id,
            id: null,
            weightCount,
            totalAmount: calculateTotalPrice(weightCount, pfItem.unitAmount),
        };
    });
    
    pfData.descriptions.forEach(item => {
        item.id = null;
    });
    
    factor = {
        ...pfData,
        pfactorID: pfData.id,
        pfactorSerialNumber: pfData.serialNumber,
        serialNumber: null,
        id: null,
        factorItems,
        date: await todayDate(),
        descriptions: [],
    };
    
    const currencyTypeElm = document.querySelector("#FHeadFormId select[name='currencyType']");
    currencyTypeElm.value = pfData.currencyType ?? 0;
    currencyTypeElm.toggleAttribute("disabled", factor.officialType === 1);
    
    factorDescriptionItems = [];
    const official = factor.officialType === 1;
    baseDesFactor
        .filter(item => item.official === official)
        .forEach(item => {
            const description = { ...item, isDeleted: false };
            
            factor.descriptions.push(description);
            factorDescriptionItems.push(description);
        });
    
    document.getElementsByName("f_official").forEach(radio => {
        radio.checked = Number(radio.value) === factor.officialType;
    });
    
    document.getElementsByName("f_export").forEach(radio => {
        radio.checked = Number(radio.value) === (factor.export ? 1 : 0);
    });
    
    document.getElementById("f_serialNumber").value = factor.serialNumber ?? "";
    document.getElementById("f_date").value = factor.date ?? "";
    document.getElementById("f_discount").value = factor.discount?.toLocaleString() ?? "0";
    
    
    await calculateFactorTotals();
    showFactorItems();
    showFDescriptionItems();
    
    ModalToggle("Factor", "show");
    FLshowLoading(false);
    await loadFactorIssueBalance(pfId);
};


const upFactor = async (id, type = 1) => {
    if (window.AccessLive && !window.AccessLive.can("Factor", "edit")) { toastifyError("مجوز این عملیات روی فاکتور را ندارید."); return; }
    resetFactorIssueBalance();
    typeSubmitFactor = type;
    currentFactorContext.passType = type;
    
    Unit(2);
    await getAllProductOp("FacItem");
    
    const data = await getFactor(id);
    
    if (!data) return;
    
    factor = data;
    factorItems = data.factorItems;
    factorDescriptionItems = data.descriptions;
    
    const currencyTypeElm = document.querySelector("#FHeadFormId select[name='currencyType']");
    currencyTypeElm.value = data.currencyType ?? 0;
    currencyTypeElm.toggleAttribute("disabled", factor.officialType === 1);
    
    document.getElementsByName("f_official").forEach(radio => {
        radio.checked = Number(radio.value) === factor.officialType;
    });
    
    document.getElementsByName("f_export").forEach(radio => {
        radio.checked = Number(radio.value) === (factor.export ? 1 : 0);
    });
    
    document.getElementById("f_SerialFormId").elements.namedItem("f_serialNumber").value = factor.serialNumber;
    document.getElementById("f_dateFormId").elements.namedItem("f_date").value = factor.date;
    document.getElementById("snFinancialFormId").elements.namedItem("snFinancial").value = factor.snFinancial;
    
    showFactorItems();
    showFDescriptionItems();
    
    document.getElementById("f_sumTotalAmount").textContent = factor.sumTotalAmount.toLocaleString();
    document.getElementById("f_discount").value = factor.discount.toLocaleString();
    document.getElementById("f_totalTax").textContent = factor.totalTax.toLocaleString();
    document.getElementById("f_paymentAmount").textContent = factor.paymentAmount.toLocaleString();
    //document.getElementById("f_reciveAmount").value = factor.reciveAmount.toLocaleString();
    
    ModalToggle("Factor", "show");
};


const returnFactor = async (fid, type = 1) => {
    if (window.AccessLive && !window.AccessLive.can("Factor", "create")) { toastifyError("مجوز این عملیات روی فاکتور را ندارید."); return; }
    resetFactorIssueBalance();
    typeSubmitFactor = type;
    currentFactorContext.passType = type;
    
    const modalFactor = document.getElementById("Factor");
    const modalItemFactor = document.getElementById("ItemFactorModal");
    [modalFactor, modalItemFactor].forEach(el => el.classList.add("returned-factor"));
    
    
    FLshowLoading();
    Unit(2);
    await getAllProductOp("FacItem");
    factor = await getFactor(fid);
    factor.id = null;
    factor.serialNumber = null;
    factor.parentReturnedId = fid;
    factor.sepidarId = null;
    factor.snFinancial = null;
    factor.descriptions = factor.descriptions.map((f) => ({ ...f, id: null }));
    factor.factorItems = factor.factorItems.map((f) => ({ ...f, id: null }));
    factor.date = await todayDate();
    
    factorItems = factor.factorItems;
    factorDescriptionItems = factor.descriptions;
    
    
    const currencyTypeElm = document.querySelector("#FHeadFormId select[name='currencyType']");
    currencyTypeElm.value = factor.currencyType ?? 0;
    toggleElementsDisabled(currencyTypeElm, factor.officialType === 1);
    
    
    modalFactor.querySelectorAll("input[name='f_official']").forEach((i) => {
        i.checked = Number(i.value) === factor.officialType;
    });
    
    const exportValue = factor.export ? "1" : "0";
    modalFactor.querySelectorAll("input[name='f_export']").forEach((i) => {
        i.checked = (i.value === exportValue);
    });
    
    
    modalFactor.querySelector("#f_dateFormId input[name='f_date']").value = factor.date;
    modalFactor.querySelector("#snFinancialFormId input[name='snFinancial']").value = factor.snFinancial;
    
    const modalTitle = modalFactor.querySelector(".factor-modal-title");
    modalTitle.textContent = "فاکتور برگشتی";
    
    modalFactor.querySelectorAll(".modal-body .buttonGreen3").forEach((el) => {
        el.classList.replace("buttonGreen3", "buttonCancel3");
    });
    
    
    showFactorItems();
    showFDescriptionItems();
    modalFactor.querySelector("#f_sumTotalAmount").textContent = factor.sumTotalAmount.toLocaleString();
    modalFactor.querySelector("#f_totalTax").textContent = factor.totalTax.toLocaleString();
    modalFactor.querySelector("#f_paymentAmount").textContent = factor.paymentAmount.toLocaleString();
    modalFactor.querySelector("#f_discount").value = factor.discount.toLocaleString();
    
    ModalToggle(modalFactor, "show");
    FLshowLoading(false);
};

const getFactor = async (id) => {
    return await sendApiRequest({
        url: "/Factor/GetFactor/",
        params: { id },
    });
};

const showFactorItems = () => {
    document.getElementById("FactorItemId").replaceChildren(
        generateInvoiceItemDom(factorItems, { onDelete: deleteFItem, onUpdate: showUpdateFItem }),
    );
};


document.addEventListener("input", async (event) => {
    if (!event.target.matches("#Factor #f_discount")) return;
    await calculateFactorTotals(true);
    
    showFactorItems();
});


const addFItem = async () => {
    if (!await mySer.CheckValidForm("#FacItem")) return false;
    if (!validatePfItemDiscount("FacItem")) return false;
    
    const productCodeElm = document.querySelector("#FacItem select[name='productCode']");
    const unitElm = document.querySelector("#FacItem select[name='unit']");
    
    let data = mySer.convertFormToJSON("#FacItem");
    
    data.productSmallName = productCodeElm.options[productCodeElm.selectedIndex].text;
    data.unitTxt = unitElm.options[unitElm.selectedIndex].text;
    
    factorItems.push(data);
    factor.factorItems = factorItems;
    
    
    await calculateFactorTotals();
    showFactorItems();
    //calculateFactorText();
    mySer.emptyForm("FacItem");
    
    return true;
};


const addItemFactor = async () => {
    FLshowLoading();
    const isValid = await addFItem();
    FLshowLoading(false);
    if (isValid) {
        ModalToggle("ItemFactorModal");
        toastifySuccess("با موفقیت اضافه شد!");
    }
};


const canselModalItemFactor = () => {
    mySer.emptyForm("FacItem");
    ModalToggle("ItemFactorModal", "hide");
};


const showUpdateFItem = (index) => {
    if (window.innerWidth < 992) {
        ModalToggle("ItemFactorModal", "show");
    }
    fItemIndex = index;
    const item = factorItems[index];
    
    mySer.convertJsonToForm(item, "FacItem");
    
    document.getElementById("f_AddBtnId").classList.add("d-none");
    document.getElementById("f_CancelBtnId").classList.add("d-none");
    document.getElementById("f_UpBtnId").classList.remove("d-none");
    
    
    toggleElementsDisabled(document.querySelector("#FacItem select[name='unit']"), item.pfItemId)
};


const cancelUpdateFItem = () => {
    mySer.emptyForm("FacItem");
    fItemIndex = null;
    
    document.getElementById("f_AddBtnId").classList.remove("d-none");
    document.getElementById("f_CancelBtnId").classList.remove("d-none");
    document.getElementById("f_UpBtnId").classList.add("d-none");
    
    toggleElementsDisabled(document.querySelector("#FacItem select[name='unit']"), false)
    
    if (window.innerWidth < 992) {
        canselModalItemFactor();
    }
};


const updateFItem = async () => {
    if (!await mySer.CheckValidForm("#FacItem")) return false;
    if (!validatePfItemDiscount("FacItem")) return false;
    
    const form = document.getElementById("FacItem");
    
    const productCode = form.elements.namedItem("productCode");
    const unit = form.elements.namedItem("unit");
    
    const data = mySer.convertFormToJSON("#FacItem");
    
    if (productCode.value) {
        data.productSmallName = productCode.options[productCode.selectedIndex].text;
    }
    
    //اگر کسب و کار کوچک بود این موارد باید برداشته شود
    data.unitTxt = unit.options[unit.selectedIndex].text;
    //تا اینجا
    
    //اگر کسب و کار کوچک بود این موارد باید فعال شود
    //if (unit.value != "") {
    //    data.unitTxt = unit.options[unit.selectedIndex].text;
    //}
    //تا اینجا
    
    factorItems[fItemIndex] = {
        ...factorItems[fItemIndex],
        ...data,
    };
    
    await calculateFactorTotals();
    showFactorItems();
    //calculateFactorText();
    
    toastifySuccess("با موفقیت ویرایش شد!");
    cancelUpdateFItem();
};


const deleteFItem = async (index) => {
    let item = factorItems[index];
    
    if (item.id != null) {
        item.isDeleted = true;
        // factorItems = factorItems.filter(f => f.isDeleted !== true);
    } else {
        factorItems.splice(index, 1);
    }
    
    await calculateFactorTotals();
    showFactorItems();
    calculateFactorText();
};


const calculateFactorTotals = (updateItemsFromDiscount = false) => {
    return new Promise((resolve) => {
        calculateInvoiceTotals({
            items: factorItems,
            invoice: factor,
            discountInputId: "f_discount",
            sumTotalAmountId: "f_sumTotalAmount",
            totalTaxId: "f_totalTax",
            paymentAmountId: "f_paymentAmount",
            updateItemsFromDiscount,
        });
        renderFactorIssueBalance();
        resolve(true);
    });
};

const calculateFactorText = () => {
    const model = factorItems.filter(f => !f.isDeleted);
    const currencyTypeElm = document.querySelector("#FHeadFormId select[name='currencyType']");
    const currencyTxt = currencyTypeElm.options[currencyTypeElm.selectedIndex].text.trim();
    
    let sumTotal = Number(SeparatedNumberRemove(document.getElementById("f_sumTotalAmount").textContent));
    
    let valueText;
    const kelisheItems = model.filter(item => item.productSmallName.includes("کلیشه"));
    const cilandrItems = model.filter(item => item.productSmallName.includes("سیلندر"));
    
    let kelisheTotalAmount = kelisheItems.reduce((sum, item) => sum + Number(SeparatedNumberRemove(item.totalAmount)), 0);
    let cilandrTotalAmount = cilandrItems.reduce((sum, item) => sum + Number(SeparatedNumberRemove(item.totalAmount)), 0);
    
    const totalWithoutBoth = sumTotal - (kelisheTotalAmount + cilandrTotalAmount); //مبلغ کل بدون کلیشه و سیلندر و مالیات
    
    if (kelisheItems.length > 0 && cilandrItems.length > 0) {
        const finalTotalAmount = (totalWithoutBoth / 2) + kelisheTotalAmount + cilandrTotalAmount;
        valueText = `50 درصد مبلغ کل ${(totalWithoutBoth / 2).toLocaleString()} ${currencyTxt} و تمام مبلغ کلیشه و سیلندر ${(kelisheTotalAmount + cilandrTotalAmount).toLocaleString()} ${currencyTxt} که جمعا معادل ${finalTotalAmount.toLocaleString()} ${currencyTxt} می‌شود در ابتدای کار دریافت خواهد شد`;
    } else if (kelisheItems.length > 0) {
        const finalTotalAmount = (totalWithoutBoth / 2) + kelisheTotalAmount;
        valueText = `50 درصد مبلغ کل ${(totalWithoutBoth / 2).toLocaleString()} ${currencyTxt} و تمام مبلغ کلیشه ${kelisheTotalAmount.toLocaleString()} ${currencyTxt} که جمعا معادل ${finalTotalAmount.toLocaleString()} ${currencyTxt} می‌شود در ابتدای کار دریافت خواهد شد`;
    } else if (cilandrItems.length > 0) {
        const finalTotalAmount = (totalWithoutBoth / 2) + cilandrTotalAmount;
        valueText = `50 درصد مبلغ کل ${(totalWithoutBoth / 2).toLocaleString()} ${currencyTxt} و تمام مبلغ سیلندر ${cilandrTotalAmount.toLocaleString()} ${currencyTxt} که جمعا معادل ${finalTotalAmount.toLocaleString()} ${currencyTxt} می‌شود در ابتدای کار دریافت خواهد شد`;
    } else {
        valueText = `50 درصد از مبلغ کل معادل ${(sumTotal / 2).toLocaleString()} ${currencyTxt} در ابتدای کار دریافت می‌شود `;
    }
    
    ["f_descriptionId", "f_descriptionIdMobile", "f_descriptionIdTablet"].forEach(id => {
        const element = document.getElementById(id);
        
        if (!element) return;
        element.value = valueText;
    });
};


const showFDescriptionItems = () => {
    let items = "";
    
    factorDescriptionItems.forEach((item, index) => {
        if (item.isDeleted) return;
        
        items += `
            <li class="d-flex justify-content-between gap-1">
                <p>${item.text}</p>
                <span onclick="deleteFDescriptionItem(${index})">
                    <i style="cursor: pointer;" class="fa fa-trash"></i>
                </span>
            </li>
        `;
    });
    
    const content = `<ul class="mp">${items}</ul>`;
    
    ["factorDescId", "factorDescIdMobile", "factorDescIdTablet"].forEach(id => {
        const element = document.getElementById(id);
        
        if (!element) return;
        element.innerHTML = content;
    });
};


const addFDescriptionItem = () => {
    let val;
    if (window.innerWidth >= 992 && window.innerWidth < 1400) {
        val = $("#f_descriptionIdTablet").val();
        
    } else if (window.innerWidth < 992) {
        val = $("#f_descriptionIdMobile").val();
    } else {
        val = $("#f_descriptionId").val();
    }
    
    factorDescriptionItems.push({ text: val, isDeleted: false, dir: "" });
    
    $("#f_descriptionId").val("");
    $("#f_descriptionIdMobile").val("");
    $("#f_descriptionIdTablet").val("");
    showFDescriptionItems();
    
};

const deleteFDescriptionItem = (index) => {
    if (factorDescriptionItems[index].id == null) {
        factorDescriptionItems.splice(index, 1);
    } else {
        factorDescriptionItems[index].isDeleted = true;
    }
    showFDescriptionItems();
};


const isAllowedToAddFactor = async (pfId) => {
    const data = await sendApiRequest({
        url: "/Factor/IsAllowedToAddFactor",
        params: { pfId },
    });
    
    if (data.status) return true;
    
    const errorModalElm = document.getElementById("ErrorModalId");
    //errorModalElm.querySelector(".modal-title").textContent = "برای صدور فاکتور ابتدا باید موارد زیر را برطرف نمایید:";
    
    const container = document.createElement("div");
    container.classList.add("error-list");
    data.errors.forEach(err => {
        const wrapper = document.createElement("div");
        wrapper.classList.add("error-item");
        
        wrapper.innerHTML = `
            <h6>${err.title}</h6>
            <div class="d-flex align-items-center gap-2">
                <p>${err.message}</p>
                ${err.code === 32 ? `<button class="btn btn-sm btn-secondary">صورتحساب</button>` : ""}
            </div>
        `;
        wrapper.querySelector("button")?.addEventListener("click", async () => {
            if (err.code === 32) {
                ModalToggle(errorModalElm, "hide");
                await ShowModalListInvoice(pfId, 1, "", 5, true);
            }
        });
        
        container.appendChild(wrapper);
    });
    errorModalElm.querySelector("#ErrorContentId").innerHTML = "";
    errorModalElm.querySelector("#ErrorContentId").appendChild(container);
    ModalToggle(errorModalElm);
    
    return false;
};


//OfficialRqModal
const submitFactor = async () => {
    if (!await mySer.CheckValidForm("#f_dateFormId") || !await mySer.CheckValidForm("#f_SerialFormId")) return;
    
    const activeItems = factorItems.filter(item => !item.isDeleted);
    if (!activeItems.length) {
        document.getElementById("FactorItemId").classList.add("AlertReq");
        toastifyError("فاکتور خالی است");
        return;
    }
    
    if (!factor.parentReturnedId) { // اگر فاکتور برگشتی نبود
        const sumTotalSupply = supplyData.reduce((sum, cur) => sum + (cur.supplyType === 3 ? -cur.totalAmount : cur.totalAmount), 0);
        if (factor.sumTotalAmount <= sumTotalSupply) {
            const result = await Swal.fire({
                title: "زیان در ثبت فاکتور!",
                text: "مبلغ نهایی فاکتور کمتر از بهای تمام‌شده است و ثبت آن منجر به زیان خواهد شد. آیا مایل به ثبت فاکتور هستید؟",
                icon: "warning",
                showCancelButton: true,
                cancelButtonColor: "#adadad",
                confirmButtonColor: "#0d6efd",
                cancelButtonText: "خیر",
                confirmButtonText: "بله، ثبت شود",
            });
            if (!result.isConfirmed) return;
        }
    }
    
    await submitFactorOK(Number(typeSubmitFactor));
};

let factorSaveInProgress = false;

const submitFactorOK = async (type, unlinkSepidar = false) => {
    if (window.AccessLive && !window.AccessLive.can("Factor", factor.id && factor.id !== "00000000-0000-0000-0000-000000000000" ? "edit" : "create")) { toastifyError("مجوز این عملیات روی فاکتور را ندارید."); return; }
    if (factorSaveInProgress) return;
    factor.snFinancial = document.querySelector("#snFinancialFormId input[name='snFinancial']").value || null;
    factor.date = document.querySelector("#f_dateFormId input[name='f_date']").value;
    factor.descriptions = factorDescriptionItems;
    factor.export = document.getElementById("f_export").checked;

    const currencyTypeElm = document.querySelector("#FHeadFormId select[name='currencyType']");
    factor.currencyType = Number(currencyTypeElm.value);
    factor.currencyTypeTxt = currencyTypeElm.options[currencyTypeElm.selectedIndex].text.trim();

    const emptyGuid = "00000000-0000-0000-0000-000000000000";
    const isNew = !factor.id || factor.id === emptyGuid;
    const payload = {
        ...factor,
        id: factor.id || emptyGuid,
        serialNumber: factor.serialNumber ?? 0,
        factorItems: factorItems.map(item => ({
            ...item,
            id: item.id || emptyGuid,
            factorId: isNew ? emptyGuid : factor.id,
            weightCount: item.weightCount == null ? null : String(SeparatedNumberRemove(item.weightCount)),
            productCode: item.productCode || null,
            pfItemId: item.pfItemId || null,
            supplierId: item.supplierId || null,
        })),
        descriptions: factorDescriptionItems.map(item => ({
            ...item,
            id: isNew ? null : item.id ?? null,
            factorId: isNew ? null : factor.id,
        })),
    };

    factorSaveInProgress = true;
    let res;
    try {
        res = await sendApiRequest({
            url: "/Factor/AddFactor",
            method: "POST",
            params: { unlinkSepidar },
            headers: { "Content-Type": "application/json" },
            data: payload,
            successMsg: null,
        });
    } finally {
        factorSaveInProgress = false;
    }

    if (!res) return;

    if (res.status === 200) {
        toastifySuccess("فاکتور با موفقیت ثبت شد.");
        cancelFactor();
        const linkedPreFactorId = payload.pfactorID;
        const savedFactorId = payload.id;
        const combinedRefresh = !!linkedPreFactorId && currentFactorContext.combined && currentFactorContext.id === linkedPreFactorId && document.querySelector(".TCar.TCarActive")?.id === "TPrefactorFactorId";
        if (linkedPreFactorId) await window.PreFactorChanges.publish(linkedPreFactorId);
        if (type === 0) {
            if (!combinedRefresh) await refreshFactorPartial();
        } else if (type === 1) {
            await refreshFactorPartial();
            getAllDetailAmount();
        } else if (type === 4) {
            if (isModalOpen("FactorsModal") && !modalPreFactorInvoiceContext) {
                await refreshDealFactors();
            }
        } else if (type === 5) {
            await getAllFactorsModal(linkedPreFactorId, 5);
        } else if (type === 6) {
            await getAllFactorsModal(savedFactorId, 6);
        }
        if (isModalOpen("FactorsModal")) await refreshDealFactors();
    } else if (res.status === 201) {
        const result = await Swal.fire({
            title: "خطا در همگام‌سازی با سپیدار!",
            text: "فاکتور معادل در سیستم سپیدار یافت نشد. برای ثبت تغییرات، لازم است ارتباط این فاکتور با سپیدار قطع شود. آیا تایید می‌کنید؟",
            icon: "error",
            showCancelButton: true,
            cancelButtonColor: "#adadad",
            confirmButtonColor: "#e64942",
            cancelButtonText: "انصراف",
            confirmButtonText: "ارتباط قطع شود",
        });

        if (result.isConfirmed) {
            await submitFactorOK(type, true);
        }
    } else {
        toastifyError("پاسخ ثبت فاکتور معتبر نیست.");
    }
};


const cancelFactor = () => {
    resetFactorIssueBalance();
    const modalFactor = document.getElementById("Factor");
    const modalItemFactor = document.getElementById("ItemFactorModal");
    
    ModalToggle(modalFactor, "hide");
    mySer.emptyForm("FacItem");
    $("#snFinancial").val("");
    $("#serialNumber").val("");
    $("#date").val("");
    $("#validityDade").val("");
    $("#sumTotalAmount").text("");
    $("#discount").val("");
    $("#totalTax").text("");
    $("#paymentAmount").text("");
    $("#f_descriptionId").val("");
    $("#F_currencyTypeSelect").val("0");
    
    factor = {};
    factorItems = [];
    $("#FactorItemId").children().remove();
    cancelUpdateFItem();
    document.getElementById("FactorItemId").classList.remove("AlertReq");
    
    const modalTitle = modalFactor.querySelector(".factor-modal-title");
    modalTitle.textContent = "صدور فاکتور";
    modalFactor.querySelectorAll(".modal-body .buttonCancel3").forEach((el) => el.classList.replace("buttonCancel3", "buttonGreen3"));
    [modalFactor, modalItemFactor].forEach(el => el.classList.remove("returned-factor"));
};


const deleteFactor = async (id, type) => {
    if (window.AccessLive && !window.AccessLive.can("Factor", "delete")) { toastifyError("مجوز این عملیات روی فاکتور را ندارید."); return; }
    await deleteItem({
        url: `/Factor/DelFactor/${id}`,
        callback: async response => {
            const linkedId = response.data?.preFactorId;
            const combinedRefresh = !!linkedId && currentFactorContext.combined && currentFactorContext.id === linkedId && document.querySelector(".TCar.TCarActive")?.id === "TPrefactorFactorId";
            if (linkedId) await window.PreFactorChanges.publish(linkedId);
            if (type === 0) {
                if (!combinedRefresh) await refreshFactorPartial();
                
            } else if (type === 1) {
                await refreshFactorPartial();
                
                getAllDetailAmount();
            } else if (type === 4) {
                if (!modalPreFactorInvoiceContext) await refreshDealFactors();
            } else if (type === 5 || type === 6) {
                await getAllFactorsModal(id, type);
            }
        },
    });
};


let currentFactorContext = {
    id: null,
    serialNumber: null,
    passType: 0,
    customerId: null,
};

const GetFactorPartial = async ({ id, element, serialNumber, passType = 0, showLoading = true, customerId = null, openExternalMatch = false } = {}) => {
    if (document.getElementById("cartableWorkspace")?.dataset.factorView === "false" || window.AccessLive?.can("Factor", "View") === false) return;
    if (passType === 4) {
        return await showModalDealFactors(currentDealDocumentData);
    }
    
    const context = { id, serialNumber, passType, customerId };
    currentFactorContext = context;
    
    updateFactorUI(element, passType, serialNumber);
    
    const model = {
        passType,
        customerId,
        fModel: {
            serVal: document.getElementById("f_searchId")?.value.trim() ?? "",
            _type: Number(document.querySelector("input[type='radio'][name='f_type']:checked")?.value ?? 0),
            filt: varList2?.filterVar || null,
            EntityId: id,
        },
    };
    
    await sendApiRequest({
        url: "/Cartable/FactorPartial",
        skeleton: passType === 0 ? { target: "#fAcceptedList" } : null,
        method: "POST",
        showLoading,
        data: model,
        successMsg: null,
        onSuccess: (res) => {
            if (currentFactorContext !== context) return;
            renderFactorPartial(res.data, passType);
            if (openExternalMatch && passType === 0)
                openMatchedExternalFactor(res.data, model.fModel.serVal);
        },
    });
};


const refreshFactorPartial = async (showLoading = true, openExternalMatch = false) => {
    if (modalPreFactorInvoiceContext && document.getElementById("FactorsModal")?.classList.contains("show"))
        return await loadDealPreFactorInvoices(modalPreFactorInvoiceContext, showLoading);
    if (currentFactorContext.combined) {
        return await loadCombinedPreFactorInvoices(currentFactorContext, showLoading, openExternalMatch === true);
    }
    await GetFactorPartial({ ...currentFactorContext, showLoading, openExternalMatch: openExternalMatch === true });
};

function openMatchedExternalFactor(data, search) {
    if (!data?.autoOpenFactorId || !search ||
        document.getElementById("f_searchId")?.value.trim() !== search) return;

    const modal = document.getElementById("externalSoftwareFactorsModal");
    if (!modal || modal.classList.contains("show")) return;

    const button = Array.from(document.querySelectorAll("#fAcceptedList [data-factor-transfer-id]"))
        .find(item => item.dataset.factorTransferId.toLowerCase() === String(data.autoOpenFactorId).toLowerCase());
    if (button && !button.disabled) button.click();
}


const updateFactorUI = (element, passType, serialNumber) => {
    document.querySelectorAll("#cartableWorkspace .pf-accepted-card__invoice-selected-label").forEach(label => label.classList.add("d-none"));
    document.querySelectorAll("#cartableWorkspace .pf-accepted-card__factor-button[aria-pressed=\"true\"]")
        .forEach(button => button.setAttribute("aria-pressed", "false"));
    if (!element) {
        if (passType === 0 && !serialNumber) {
            document.getElementById("HideFactorPartialId")?.classList.add("d-none");
            document.querySelectorAll("#PfAcceptedList .SelectedPf").forEach(card => card.classList.remove("SelectedPf"));
        }
        return;
    }
    
    document.querySelectorAll("#cartableWorkspace .SelectedPf").forEach(card => card.classList.remove("SelectedPf"));
    document.querySelector(".SelectedPf")?.classList.remove("SelectedPf");
    element.closest(".InfoDataItem_Prefactor")?.classList.add("SelectedPf");
    
    if (passType === 0) {
        document.getElementById("f_all").checked = true;
        const chip = document.getElementById("HideFactorPartialId");
        document.getElementById("SelectedFactorPrefactorSerial").textContent = serialNumber ?? "";
        chip.classList.toggle("d-none", !serialNumber);
        document.getElementById("f_searchId").value = "";
    } else {
        toggleFactorTitle(serialNumber);
    }
    
    if (window.innerWidth < 1400) {
        ShowTab(passType === 0 ? "allFactorTab" : "factorTab");
    }
};

const renderFactorPartial = (data, passType) => {
    if (passType === 0) {
        document.getElementById("fAcceptedList").innerHTML = data.html;
        document.getElementById("fCountId").innerHTML = data.count;
        document.getElementById("fCountMobileId").innerText = data.count;
        
    } else {
        document.getElementById("DetailDivList").innerHTML = data.html;
        document.getElementById("factorCount").innerHTML = data.count;
        document.getElementById("DivFacListId").classList.remove("d-none");
    }
};

const toggleFactorTitle = (serialNumber) => {
    const allFactorTitle = document.getElementById("allFactorTitle");
    const relatedFactorTitle = document.getElementById("relatedFactorTitle");
    
    if (serialNumber) {
        allFactorTitle.classList.add("d-none");
        relatedFactorTitle.classList.remove("d-none");
        document.getElementById("relatedPfSerialNumber").textContent = serialNumber;
    } else {
        allFactorTitle.classList.remove("d-none");
        relatedFactorTitle.classList.add("d-none");
    }
};

const showSepidarFactors = async (pfSerialNumber, element, passType) => { // PassType: 1 = customerProfile | 0 = cartable
    if (passType === 4) {
        return await showModalDealFactors(currentDealDocumentData, pfSerialNumber);
    }
    currentFactorContext = { serialNumber: pfSerialNumber, passType };
    updateFactorUI(element, passType, pfSerialNumber);
    
    await sendApiRequest({
        url: "/Customer/GetSepidarFactors",
        params: { pfSerialNumber },
        onSuccess: (res) => renderFactorPartial(res.data, passType),
    });
};


let crmFactorId;
const showSepidarFactorsModal = async (pfSerialNumber, fId, type) => {
    await sendApiRequest({
        url: "/Customer/GetSepidarFactors",
        params: { pfSerialNumber, passType: 2 },
        onSuccess: (res) => {
            document.getElementById("sepidarFactors").innerHTML = res.data.html;
            ModalToggle("sepidarFactorsModal");
            
            typeSubmitFactor = type;
            crmFactorId = fId;
        },
    });
};

const updateFactorFinancial = async (sepidarId) => {
    if (window.AccessLive && !window.AccessLive.can("Factor", "editFinancial")) { toastifyError("مجوز این عملیات روی فاکتور را ندارید."); return; }
    await sendApiRequest({
        url: "/Factor/UpdateFactorFinancial",
        method: "POST",
        data: { crmFactorId, sepidarId },
        onSuccess: async () => {
            if (typeSubmitFactor === 0) {
                await refreshFactorPartial();
            } else if (typeSubmitFactor === 1) {
                getAllDetailAmount();
                await refreshFactorPartial();
            } else if (typeSubmitFactor === 4) {
                await refreshDealFactors();
            } else if (typeSubmitFactor === 6) {
                await getAllFactorsModal(model.crmFactorId, 6);
            }
            ModalToggle("sepidarFactorsModal", "hide");
        },
    });
};


const hideSelectedFactor = async () => {
    document.getElementById("HideFactorPartialId").classList.add("d-none");
    document.getElementById("SelectedFactorPrefactorSerial").textContent = "";
    document.querySelector(".SelectedPf")?.classList.remove("SelectedPf");
    
    await GetFactorPartial();
};


const hideFact = async () => {
    // document.getElementById("DivFacListId").classList.add("d-none");
    await GetFactorPartial({ passType: 1, customerId });
    
    document.querySelector(".SelectedPf").classList.remove("SelectedPf");
    
    toggleFactorTitle();
    
    if (window.innerWidth < 1400) {
        ShowTab("preFactorTab");
    }
};

const getAllFactorsModal = async (id, type, pfSerialNumber) => {
    modalPreFactorInvoiceContext = null;
    modalPreFactorInvoiceRevision++;
    if (!id) return;
    let loaded = false;
    
    const apiUrl = pfSerialNumber
        ? `/Customer/GetSepidarFactors?pfSerialNumber=${pfSerialNumber}`
        : `/Cartable/GetAllFactorsPartialModal?id=${id}&type=${type}`;
    
    await sendApiRequest({
        url: apiUrl,
        onSuccess: async (res) => {
            const factorsWrapper = document.getElementById("factorsBodyModal");
            if (res.status === 200) {
                loaded = true;
                if (res.data.count) {
                    factorsWrapper.innerHTML = res.data.html;
                } else {
                    factorsWrapper.innerHTML = `
                        <div class="d-flex flex-column align-items-center pb-4">
                            <img src="/Img/no-data.jpg" style="width: clamp(120px, 20vw, 180px)" alt="">
                            <div style="color: #506a77;font-size: clamp(13px, 2.5vw, 15px)">هیچ فاکتوری برای نمایش وجود ندارد!</div>
                        </div>
                    `;
                    factorsWrapper.style.background = "#fff";
                }
            }
        },
    });
    return loaded;
};


const acceptFactor = async (id, type, passType) => {
    if (window.AccessLive && !window.AccessLive.can("Factor", Number(type) === 2 ? "approve" : "cancel")) { toastifyError("مجوز این عملیات روی فاکتور را ندارید."); return; }
    await sendApiRequest({
        url: "/Factor/AcceptFactor",
        params: { id, type },
        successMsg: type === 2 ? "با موفقیت تایید نهایی شد" : type === 3 ? "ابطال شد" : null,
        onSuccess: async () => {
            if (passType === 0) {
                await refreshFactorPartial();
            } else if (passType === 1) {
                getAllDetailAmount();
                await refreshFactorPartial();
            } else if (passType === 4) {
                await refreshDealFactors();
            } else if (passType === 6) {
                await getAllFactorsModal(id, 6);
            }
        },
    });
};
// FactorPartial is also used outside Cartable; load the shared allocation workspace once when needed.
let salesFactorAllocationAssets = null;
async function openSalesFactorAllocationWorkspace(button, id) {
    if (button.disabled) return;
    const label = button.innerHTML;
    button.disabled = true;
    button.setAttribute("aria-busy", "true");
    try {
        if (typeof showSalesFactorAllocations !== "function") {
            if (!salesFactorAllocationAssets) {
                salesFactorAllocationAssets = new Promise((resolve, reject) => {
                    const script = document.createElement("script");
                    script.src = button.dataset.allocationScript;
                    script.onload = resolve;
                    script.onerror = () => {
                        script.remove();
                        salesFactorAllocationAssets = null;
                        reject(new Error("allocation-assets"));
                    };
                    document.head.append(script);
                });
            }
            // Footer allocation actions are icon-only; keep the icon intact during lazy loading.
            button.querySelector("i")?.classList.add("fa-spin");
            await salesFactorAllocationAssets;
        }
        await showSalesFactorAllocations(id);
    } catch {
        toastifyError("پنجره تخصیص باز نشد؛ دوباره تلاش کنید.");
    } finally {
        button.innerHTML = label;
        button.disabled = false;
        button.removeAttribute("aria-busy");
    }
}


// Display both invoice sources in the existing Cartable factor column.
let modalPreFactorInvoiceContext = null;
let modalPreFactorInvoiceRevision = 0;

async function loadDealPreFactorInvoices(context, showLoading = true) {
    const wrapper = document.getElementById("factorsBodyModal");
    if (!wrapper || !context?.id) return false;
    const request = ++modalPreFactorInvoiceRevision;
    const response = await sendApiRequest({
        url: "/Cartable/GetPreFactorInvoicesModal",
        params: { id: context.id, customerProfile: context.customerProfile === true },
        showLoading,
        returnFullResponse: true
    });
    if (!response || request !== modalPreFactorInvoiceRevision ||
        modalPreFactorInvoiceContext !== context || !wrapper.isConnected) return false;
    wrapper.innerHTML = response.data.html;
    wrapper.style.background = "#f9fafb";
    return true;
}

async function showPreFactorInvoices(button) {
    if (button.disabled) return;
    const { pfId, pfSerial, pfPassType } = button.dataset;
    if (pfPassType === "4" || pfPassType === "1" || button.dataset.pfInvoiceModal === "true") {
        const modal = document.getElementById("FactorsModal");
        if (!modal) return;
        const context = { id: pfId, serialNumber: pfSerial, customerProfile: pfPassType === "1" };
        modalPreFactorInvoiceContext = context;
        button.disabled = true;
        button.setAttribute("aria-busy", "true");
        try {
            if (await loadDealPreFactorInvoices(context)) {
                const title = modal.querySelector(".modal-title");
                title.textContent = "فاکتورهای مرتبط";
                title.style.backgroundColor = "#00302d";
                document.getElementById("factorsTitleModal").textContent = "فاکتورهای پیش‌فاکتور " + pfSerial;
                ModalToggle("FactorsModal", "show");
            }
        } finally {
            if (button.isConnected) {
                button.disabled = false;
                button.removeAttribute("aria-busy");
            }
        }
        return;
    }
    if (!document.getElementById("fAcceptedList") || window.AccessLive?.can("Factor", "View") === false) return;
    updateFactorUI(button, 0, pfSerial);
    currentFactorContext = {
        id: pfId, serialNumber: pfSerial, passType: 0, customerId: null,
        combined: true
    };
    button.disabled = true;
    button.setAttribute("aria-busy", "true");
    try {
        await loadCombinedPreFactorInvoices(currentFactorContext);
    } finally {
        button.disabled = false;
        button.removeAttribute("aria-busy");
    }
}

let combinedInvoiceRequest = 0;

async function loadCombinedPreFactorInvoices(context, showLoading = true, openExternalMatch = false) {
    const wrapper = document.getElementById("fAcceptedList");
    if (!wrapper || window.AccessLive?.can("Factor", "View") === false) return;
    const request = ++combinedInvoiceRequest;
    const search = document.getElementById("f_searchId")?.value.trim() ?? "";
    const response = await sendApiRequest({
        url: "/Cartable/FactorPartial", method: "POST", showLoading,
        data: { passType: 0, includeExternal: true, fModel: {
            EntityId: context.id, serVal: search,
            _type: Number(document.querySelector("input[name='f_type']:checked")?.value ?? 0),
            filt: varList2?.filterVar || null
        } },
        successMsg: null, returnFullResponse: true
    });
    if (response && request === combinedInvoiceRequest && currentFactorContext === context && wrapper.isConnected) {
        renderFactorPartial(response.data, 0);
        syncCombinedPreFactorSelection();
        if (openExternalMatch) openMatchedExternalFactor(response.data, search);
    }
}

// The selected factor context can outlive a page of pre-factor cards.
function syncCombinedPreFactorSelection() {
    const context = currentFactorContext;
    if (!context.combined || !context.id) return;
    for (const button of document.querySelectorAll("#PfAcceptedList .pf-accepted-card__view-factors-btn")) {
        const available = !button.disabled || button.getAttribute("aria-busy") === "true";
        const selected = available && button.dataset.pfId?.toLowerCase() === context.id.toLowerCase();
        button.setAttribute("aria-pressed", String(selected));
        button.closest(".InfoDataItem_Prefactor")?.classList.toggle("SelectedPf", selected);
        button.closest(".pf-accepted-card__workflow")?.querySelector(".pf-accepted-card__invoice-selected-label")?.classList.toggle("d-none", !selected);
    }
}

async function refreshChangedPreFactorInvoices(ids) {
    const changed = id => typeof id === "string" && ids.includes(id.toLowerCase());
    if (modalPreFactorInvoiceContext && changed(modalPreFactorInvoiceContext.id) &&
        document.getElementById("FactorsModal")?.classList.contains("show")) {
        await loadDealPreFactorInvoices(modalPreFactorInvoiceContext, false);
        return;
    }
    const context = currentFactorContext;
    if (!context.combined || !changed(context.id) || !document.getElementById("fAcceptedList") ||
        document.querySelector(".TCar.TCarActive")?.id !== "TPrefactorFactorId") return;
    const button = [...document.querySelectorAll("#PfAcceptedList .pf-accepted-card__view-factors-btn")]
        .find(element => element.dataset.pfId?.toLowerCase() === context.id.toLowerCase());
    if (!button || button.disabled) {
        await hideSelectedFactor();
        return;
    }
    await loadCombinedPreFactorInvoices(context, false);
}
