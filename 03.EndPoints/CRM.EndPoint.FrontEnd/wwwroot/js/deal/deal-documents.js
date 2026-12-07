let currentDealDocumentData = {};

const renderDealDocumentAction = async (deal, id, entity, capability, labelled, onClick) => {
    const slot = document.getElementById(id + "Slot");
    slot?.replaceChildren();
    if (!slot || window.AccessLive?.can(entity, "Create") === false) return;
    const grants = await sendApiRequest({ url: "/Deal/GetRelatedDocumentCapabilities", params: { id: deal.id },
        showLoading: false, showError: false });
    if (currentDealDocumentData !== deal || grants?.[capability] !== true || window.AccessLive?.can(entity, "Create") === false) return;
    const action = document.createElement("button");
    action.id = id;
    action.type = "button";
    action.dataset.documentPermission = entity + ".Create";
    action.setAttribute("aria-label", labelled ? "ثبت گزارش جدید" : "ثبت پیش‌فاکتور جدید");
    action.className = labelled ? "buttonGreen0 d-flex align-items-center gap-1 flex-shrink-0" : "bg-transparent border-0 p-0";
    if (labelled) action.style.padding = "4px 10px";
    const icon = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    icon.setAttribute("viewBox", "0 0 24 24");
    icon.setAttribute("fill", "none");
    icon.setAttribute("stroke", "currentColor");
    icon.setAttribute("stroke-width", "2");
    icon.setAttribute("aria-hidden", "true");
    icon.style.width = labelled ? "18px" : "20px";
    const path = document.createElementNS(icon.namespaceURI, "path");
    path.setAttribute("d", "M12 4.5v15m7.5-7.5h-15");
    path.setAttribute("stroke-linecap", "round");
    path.setAttribute("stroke-linejoin", "round");
    icon.append(path);
    if (labelled) action.append("ثبت جدید");
    action.append(icon);
    action.addEventListener("click", onClick);
    slot.replaceChildren(action);
};

//Show modals
const showModalDealPreFactors = async (deal) => {
    currentDealDocumentData = deal;
    document.getElementById("dealPreFactorsTitle").textContent = `پیش‌فاکتورهای سفارش ${deal.serialNumber}`;
    await Promise.all([
        getPreFactorFromDeal(deal.id),
        renderDealDocumentAction(deal, "dealPreFactorsAdd", "PreFactor", "canCreatePreFactor", false,
            () => showModalAddPfactor(4, deal.customerId, deal))
    ]);
    ModalToggle("dealPreFactorsModal");
};

const showModalDealFactors = async (deal, sNumber) => {
    currentDealDocumentData = deal;
    const factorsModalTitle = document.querySelector("#FactorsModal .modal-title");
    factorsModalTitle.textContent = sNumber ? "فاکتورهای سپیداری" : "فاکتورها";
    factorsModalTitle.style.backgroundColor = sNumber ? "#451377" : "#00302d";
    
    document.getElementById("factorsTitleModal").textContent = `${deal.customerName}${deal.customerCode ? ` (کد مشتری: ${deal.customerCode})` : ""}`;
    
    await getAllFactorsModal(deal.id, 4, sNumber);
    ModalToggle("FactorsModal");
};

const showModalDealReports = async (deal) => {
    currentDealDocumentData = deal;
    document.getElementById("dealReportsTitle").textContent = `${deal.customerName}${deal.customerCode ? ` (کد مشتری: ${deal.customerCode})` : ""}`;
    await Promise.all([
        getReportFromDeal(deal.id),
        renderDealDocumentAction(deal, "dealReportsAdd", "Report", "canCreateReport", true, async () => {
            const model = deal.customer ?? { agentName: deal.customerName, mobile: deal.mobileNumber };
            await ShowModalReport(model, 4, deal.id, deal.serialNumber);
        })
    ]);
    ModalToggle("dealReportsModal");
};

const showModalDealOrders = async (deal) => {
    currentDealDocumentData = deal;
    document.getElementById("dealOrdersTitle").textContent = `${deal.customerName}${deal.customerCode ? ` (کد مشتری: ${deal.customerCode})` : ""}`;
    
    await getOrdersFromDeal(deal.id);
    ModalToggle("dealOrdersModal");
};

const showModalDealSupplyFactors = async (deal) => {
    currentDealDocumentData = deal;
    document.getElementById("dealSupplyFactorsTitle").textContent = `${deal.customerName}${deal.customerCode ? ` (کد مشتری: ${deal.customerCode})` : ""}`;
    
    await getSupplyFactorsFromDeal(deal.id);
    ModalToggle("supplyFactorsModal");
};

const showModalDealInvoices = async (deal) => {
    await getInvoicesFromDeal(deal.id);
};

//get
const getPreFactorFromDeal = async (dealId, isRefresh = false, showDeleted = false, showLoading = true) => {
    if (!dealId) return;
    const dealPreFactorsElm = document.getElementById("dealPreFactors");
    if (!dealPreFactorsElm) return;
    const read = window.PreFactorChanges.beginRead(dealPreFactorsElm, window.PageRuntime?.current?.signal);
    if (!read) return;
    if (dealPreFactorsElm.dataset.dealId !== String(dealId)) dealPreFactorsElm.replaceChildren();
    dealPreFactorsElm.dataset.dealId = String(dealId);
    if (isRefresh) dealPreFactorsElm.innerHTML = "";
    
    await sendApiRequest({
        url: "/Deal/GetAllPreFactorPartial",
        signal: read.signal, showLoading,
        skeleton: showLoading !== false ? { target: dealPreFactorsElm, retry: () => getPreFactorFromDeal(dealId, false, showDeleted, true) } : null,
        params: { dealId, showDeleted },
        onSuccess: (res) => {
            if (!read.isCurrent() || dealPreFactorsElm.dataset.dealId !== String(dealId)) return;
            if (res.data.count === 0) {
                dealPreFactorsElm.innerHTML = `
                    <div class="d-flex flex-column align-items-center pb-4">
                        <img src="/Img/no-data.jpg" style="width: clamp(120px, 20vw, 180px)" alt="">
                        <div style="color: #506a77;font-size: clamp(13px, 2.5vw, 15px)">هیچ پیش فاکتوری برای نمایش وجود ندارد!</div>
                    </div>
                `;
                dealPreFactorsElm.style.background = "#fff";
                return;
            }
            
            
            window.PreFactorChanges.renderList(dealPreFactorsElm, res.data.html);
        },
    });
};


const getReportFromDeal = async (dealId) => {
    if (!dealId) return;
    
    await sendApiRequest({
        url: "/Report/GetAllReportPartial",
        method: "POST",
        successMsg: null,
        params: { dealId },
        data: {},
        onSuccess: (res) => {
            document.getElementById("dealReports").innerHTML = res.data.html;
        },
    });
};

const getSupplyFactorsFromDeal = async (dealId) => {
    if (!dealId) return;
    
    await sendApiRequest({
        url: "/Supply/GetAllSupplyFactorsPartial",
        params: { dealId },
        onSuccess: (res) => {
            document.getElementById("dealSupplyFactors").innerHTML = res.data;
        },
    });
};

const getOrdersFromDeal = async (dealId) => {
    if (!dealId) return;
    
    await sendApiRequest({
        url: "/Order/GetAllDealOrdersPartial",
        params: { dealId },
        onSuccess: (res) => {
            for (const [key, data] of Object.entries(res.data)) {
                const containerElm = document.getElementById(`${key}Tab-pane`);
                const CountElm = document.getElementById(`${key}Count`);
                if (data.count) {
                    containerElm.innerHTML = data.html;
                    CountElm.style.display = "flex";
                    CountElm.textContent = data.count;
                } else {
                    CountElm.style.display = "none";
                    containerElm.innerHTML = `
                        <div class="d-flex flex-column align-items-center justify-content-center h-100 pb-4">
                            <img src="/Img/no-data.jpg" style="width: clamp(120px, 20vw, 180px)" alt="">
                            <div style="color: #506a77;font-size: clamp(13px, 2.5vw, 15px)">هیچ حواله ای برای نمایش وجود ندارد!</div>
                        </div>
                    `;
                }
            }
        },
    });
};

const getInvoicesFromDeal = async (dealId) => {
    if (!dealId) return;
    await ShowModalListInvoice(dealId, 3, null, 4, true);
};


// refresh
const refreshDealPreFactors = async () => await getPreFactorFromDeal(currentDealDocumentData?.id);
const refreshDealFactors = async () => {
    const dealId = currentDealDocumentData?.id;
    const loaded = modalPreFactorInvoiceContext && document.getElementById("FactorsModal")?.classList.contains("show")
        ? await loadDealPreFactorInvoices(modalPreFactorInvoiceContext)
        : await getAllFactorsModal(dealId, 4);
    if (dealId) document.dispatchEvent(new CustomEvent("crm:deal-factors-changed", { detail: { dealId } }));
    return loaded;
};
const refreshDealReports = async () => await getReportFromDeal(currentDealDocumentData?.id);
const refreshDealOrders = async () => await getOrdersFromDeal(currentDealDocumentData?.id);
const refreshDealSupplyFactors = async () => await getSupplyFactorsFromDeal(currentDealDocumentData?.id);


document.getElementById("dealPreFactorsRefresh")?.addEventListener("click", () => getPreFactorFromDeal(currentDealDocumentData.id, true));
document.getElementById("dealSupplyFactorsAdd")?.addEventListener("click", async () => await showSupplyFactorModal(currentDealDocumentData.id));

const deletedPrefactorToggle = initEyeToggle({
    selector: ".showDeletedPrefactor-icon",
    onShow: async () => await getPreFactorFromDeal(currentDealDocumentData.id, false, true),
    onHide: async () => await getPreFactorFromDeal(currentDealDocumentData.id, false, false),
    showTitle: "نمایش حذف‌شده‌ها",
    hideTitle: "مخفی کردن حذف‌شده‌ها",
    titlePosition: "left",
});

document.getElementById("dealPreFactorsModal")?.addEventListener("hidden.bs.modal", () => {
    deletedPrefactorToggle.isVisible = false;
});

window.PreFactorChanges.subscribe("deal-prefactors", async ids => {
    const list = document.getElementById("dealPreFactors");
    const modal = document.getElementById("dealPreFactorsModal");
    if (!list?.dataset.dealId || !modal || window.AccessLive?.can("PreFactor", "View") === false) return;
    // A nested action modal may temporarily hide its parent.
    const containsChangedCard = [...list.querySelectorAll("[data-prefactor-id]")]
        .some(card => ids.includes(card.dataset.prefactorId.toLowerCase()));
    if (!modal.classList.contains("show") && !containsChangedCard) return;
    await getPreFactorFromDeal(list.dataset.dealId, false, deletedPrefactorToggle?.isVisible === true, false);
    if (typeof refreshChangedPreFactorInvoices === "function") await refreshChangedPreFactorInvoices(ids);
}, { signal: window.PageRuntime?.current?.signal });
