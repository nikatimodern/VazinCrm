/** Keep tab toolbars outside the flexible scroll region, including AJAX tables. */
function initCartableViewport() {
    const root = document.getElementById("cartableWorkspace");
    if (!root) return;
    let frame = 0;
    const update = () => {
        frame = 0;
        root.querySelectorAll(".cartable-document-scroll, .dt-scroll-body").forEach(region => {
            region.classList.add("cartable-viewport-scroll");
            for (let parent = region.parentElement; parent && parent !== root; parent = parent.parentElement) {
                parent.classList.add("cartable-viewport-fill");
            }
        });
    };
    update();
    const observer = new MutationObserver(() => {
        if (!frame) frame = requestAnimationFrame(update);
    });
    observer.observe(root, { childList:true, subtree:true });
    window.PageRuntime?.current?.signal?.addEventListener("abort", () => {
        observer.disconnect();
        cancelAnimationFrame(frame);
    }, { once:true });
}

/** Keep the existing search handlers, but use the first mobile icon click only to expand. */
function initCartableMobileSearch() {
    const root = document.getElementById("cartableWorkspace");
    if (!root) return;

    const mobile = window.matchMedia("(max-width: 767px)");
    const searches = [];

    root.querySelectorAll(".cartable-pane .search-group").forEach(group => {
        const input = group.querySelector("input[type='text'], input[type='search']");
        const icon = group.querySelector(".search-icon");
        if (!input || !icon) return;

        group.classList.add("cartable-mobile-search");
        const clearButton = group.querySelector(".cartable-mobile-search-clear");
        const syncClearState = () => group.classList.toggle("has-search-value", Boolean(input.value));

        clearButton?.addEventListener("click", event => {
            event.preventDefault();
            input.value = "";
            input.dispatchEvent(new Event("input", { bubbles: true }));
            if (mobile.matches) input.focus({ preventScroll: true });
            // Reuse the existing magnifier handler to refresh the list with an empty search.
            icon.click();
        });

        const expand = () => {
            group.classList.add("is-search-open");
            icon.setAttribute("aria-expanded", "true");
        };
        const collapse = () => {
            if (input.value.trim()) return;
            group.classList.remove("is-search-open");
            icon.setAttribute("aria-expanded", "false");
        };
        const syncViewport = () => {
            if (!mobile.matches) {
                group.classList.remove("is-search-open");
                ["role", "tabindex", "aria-label", "aria-controls", "aria-expanded"]
                    .forEach(attribute => icon.removeAttribute(attribute));
                return;
            }
            icon.setAttribute("role", "button");
            icon.setAttribute("tabindex", "0");
            icon.setAttribute("aria-label", "جستجو");
            icon.setAttribute("aria-controls", input.id);
            icon.setAttribute("aria-expanded", group.classList.contains("is-search-open") ? "true" : "false");
            if (input.value.trim()) expand();
        };

        // Capture the first click before initSearchInput's regular click-to-search handler.
        icon.addEventListener("click", event => {
            if (!mobile.matches) return;
            if (group.classList.contains("is-search-open")) {
                // The click must search, not close the field. Refocus only if an empty search would blur.
                if (!input.value.trim()) input.focus({ preventScroll: true });
                return;
            }
            // The first tap only expands; the shared search handler runs on later taps.
            event.preventDefault();
            event.stopImmediatePropagation();
            expand();
            input.focus({ preventScroll: true });
        }, true);

        icon.addEventListener("keydown", event => {
            if (!mobile.matches || (event.key !== "Enter" && event.key !== " ")) return;
            event.preventDefault();
            event.stopPropagation();
            if (group.classList.contains("is-search-open")) {
                icon.click();
                return;
            }
            expand();
            input.focus({ preventScroll: true });
        });

        input.addEventListener("focus", () => {
            if (mobile.matches) expand();
        });
        input.addEventListener("input", () => {
            syncClearState();
            if (mobile.matches && input.value.trim()) expand();
        });
        input.addEventListener("blur", () => {
            window.setTimeout(() => {
                if (mobile.matches && document.activeElement !== input) collapse();
            }, 150);
        });

        syncClearState();
        syncViewport();
        searches.push(syncViewport);
    });

    const onViewportChange = () => searches.forEach(sync => sync());
    mobile.addEventListener("change", onViewportChange);
    window.PageRuntime?.current?.signal?.addEventListener("abort", () => {
        mobile.removeEventListener("change", onViewportChange);
    }, { once: true });
}

let filConfigSession = null;
let fromWarning = false;


document.addEventListener("DOMContentLoaded", async () => {
    enableMomentumScrollScope(document.getElementById("cartableWorkspace"));
    initCartableViewport();
    initCartableMobileSearch();
    showTaminDropdown();
    void refreshCounterCartable();
    
    //////////////////////preFactor//////////////////////
    initCartablePreFactorList(document.getElementById("allPreFactorTab-pane"), "searchId", GetPreFactorPartial);
    initChangeRadio("financeFilter", () => GetPreFactorPartial());
    const pfList = document.getElementById("CPreFactorsId");
    if (pfList) window.preFactorListFilter = {};
    initCartablePreFactorList(pfList, "preFactorListSearch", GetStandalonePreFactors);

    //////////////////////factor//////////////////////
    initSearchInput("f_searchId", () => refreshFactorPartial(true));
    initChangeRadio("f_type", refreshFactorPartial);
    
    //////////////////////invoices//////////////////////
    initSearchInput("cartableInvoiceSearch", () => GetCartableInvoices());
    initChangeRadio("cartableInvoiceFilter", () => GetCartableInvoices());
    const invoicePane = document.getElementById("CInvoicesId");
    if (invoicePane) window.cartableInvoiceAdvancedFilter = {};
    invoicePane?.querySelectorAll("[data-invoice-filter]").forEach(el =>
        el.addEventListener("change", () => GetCartableInvoices()));
    invoicePane?.querySelector("[data-invoice-refresh]")?.addEventListener("click", () =>
        GetCartableInvoices(Number(invoicePane.dataset.page || 1)));
    invoicePane?.querySelector("[data-invoice-prev]")?.addEventListener("click", () =>
        GetCartableInvoices(Number(invoicePane.dataset.page || 1) - 1));
    invoicePane?.querySelector("[data-invoice-next]")?.addEventListener("click", () =>
        GetCartableInvoices(Number(invoicePane.dataset.page || 1) + 1));
    
    //////////////////////request amounts//////////////////////
    initSearchInput("cartableRequestSearch", () => GetCartableRequestAmounts());
    initChangeRadio("cartableRequestFilter", () => GetCartableRequestAmounts());
    const requestPane = document.getElementById("CRequestAmountsId");
    if (requestPane) {
        window.cartableRequestAdvancedFilter = {};
        const defaultStatus = requestPane.dataset.defaultStatus;
        requestPane.querySelectorAll("input[name='cartableRequestFilter']").forEach(radio =>
            radio.checked = radio.value === defaultStatus);
        initCartableRequestSelection(requestPane);
    }
    requestPane?.querySelector("[data-request-filter]")?.addEventListener("change", () => GetCartableRequestAmounts());
    requestPane?.querySelector("[data-request-refresh]")?.addEventListener("click", () =>
        GetCartableRequestAmounts(Number(requestPane.dataset.page || 1)));
    requestPane?.querySelector("[data-request-prev]")?.addEventListener("click", () =>
        GetCartableRequestAmounts(Number(requestPane.dataset.page || 1) - 1));
    requestPane?.querySelector("[data-request-next]")?.addEventListener("click", () =>
        GetCartableRequestAmounts(Number(requestPane.dataset.page || 1) + 1));

    //////////////////////financial deal//////////////////////
    initSearchInput("cartableDealSearch", () => GetCartableDeals());
    initChangeRadio("cartableDealFilter", () => GetCartableDeals());
    document.querySelector("[data-deal-refresh]")?.addEventListener("click", () => {
        if (dealTbl) dealTbl.ajax.reload(null, false);
        else void GetCartableDeals();
    });
    
    //////////////////////MD transfer//////////////////////
    initSearchInput("cartableTransferSearch", GetCartableTransfers);
    initChangeRadio("cartableTransferFilter", GetCartableTransfers);
    
    //////////////////////////////////////////////////
    
    const fFilterFromDash = JSON.parse(sessionStorage.getItem("fFilterFromDash"));
    if (fFilterFromDash && document.getElementById("allFactorTab-pane")) {
        sessionStorage.removeItem("fFilterFromDash");
        filConfigSession = {
            ContentFilterDiv: "f_ContentFilterId",
            filterCallBack: "refreshFactorPartial",
            txtSercheId: "f_searchId",
            varSearch: "",
            filterVar: { ...fFilterFromDash.filt },
            filterVarConfig: "varList2",
        };
    }
    
    const warningDetailsObj = JSON.parse(localStorage.getItem("warningDetails"));
    if (warningDetailsObj) {
        fromWarning = true;
        localStorage.removeItem("warningDetails");
        if (warningDetailsObj.pFactorSerialNumber != null) await showPrefac(warningDetailsObj.pFactorSerialNumber.toString());
        if (warningDetailsObj.factorSerialNumber != null) await showFac(warningDetailsObj.factorSerialNumber.toString());
    }
    
    
    //const tabId = location.hash?.split("=")[1];
    const { tab = "TPrefactorFactorId", sub } = getUrlParams();
    const location = resolveCartableLocation(tab, sub);
    GetCartable(location.tab, location.sub);
});

const exportExcelPreFactors = async () => {
    await exportCartablePreFactorList(combinedPreFactorFilter());
};

const exportExcelFactors = async () => {
    if (!document.getElementById("allFactorTab-pane") || window.AccessLive?.can("Factor", "ExportExcel") === false) return;
    const model = {
        fModel: {
            serVal: document.getElementById("f_searchId")?.value.trim() ?? "",
            _type: Number(document.querySelector("input[type='radio'][name='f_type']:checked")?.value ?? 0),
            filt: varList2?.filterVar || null,
        },
    };
    await sendApiRequest({
        url: "/Cartable/FactorExportToExcel",
        method: "POST",
        data: model,
        responseType: "blob",
        successMsg: null,
        onSuccess: (response) => {
            const blob = response.data;
            const url = URL.createObjectURL(blob);
            triggerDownload(url, "FactorsExcel.xlsx");
            URL.revokeObjectURL(url);
        },
    });
};


// Historical URLs already sent by SMS/notification/push cannot be recalled.
// Normalize only at the navigation boundary; all new producers use module IDs.
function resolveCartableLocation(tab, sub) {
    const visible = id => {
        const element = document.getElementById(id);
        return !!element && !element.classList.contains("d-none");
    };
    const modules = ["TPrefactorFactorId", "TPreFactorsId", "TInvoicesId", "TRequestAmountsId", "TDealsId", "TTransfersId"];
    const legacy = {
        TPreFactorsId: { default: "TPrefactorFactorId" },
        TSalesAdminId: { default: "TPrefactorFactorId" },
        TSalesExpertId: { default: "TPrefactorFactorId" },
        TTaminExpertId: { default: "TPrefactorFactorId", TaminPrefactorTab: "TPrefactorFactorId", TaminInvoiceTab: "TInvoicesId" },
        TFinancialExpertId: { default: "TPrefactorFactorId", FinancialPrefactorTab: "TPrefactorFactorId", FinancialInvoiceTab: "TInvoicesId", FinancialDealTab: "TDealsId", FinancialRequestTab: "TRequestAmountsId" },
        TManagingDirectorId: { default: "TRequestAmountsId", MDRequestAmountTab: "TRequestAmountsId", MDTransferTab: "TTransfersId" }
    };
    const aliases = Object.hasOwn(legacy, tab) ? legacy[tab] : null;
    const requested = aliases ? (Object.hasOwn(aliases, sub) ? aliases[sub] : aliases.default) : tab;
    const selected = modules.includes(requested) && visible(requested) ? requested : document.querySelector("#CartableTabs .TCar:not(.d-none)")?.id;
    const requestedSub = aliases && requested === "TPrefactorFactorId" ? "allPreFactorTab" : sub;
    const validSub = selected === requested && selected === "TPrefactorFactorId" &&
        ["allPreFactorTab", "allFactorTab"].includes(requestedSub) && visible(requestedSub);
    return { tab: selected, sub: validSub ? requestedSub : undefined };
}

const GetCartable = (tabId, subId) => {
    if (!tabId || !document.getElementById(tabId) || document.getElementById(tabId).classList.contains("d-none")) return;
    setUrlParams({ tab: tabId, sub: subId });
    document.querySelectorAll(".cartable-pane").forEach(el => el.classList.add("d-none"));
    document.querySelectorAll(".TCar").forEach(async (item) => {
        if (item.id === tabId) {
            item.classList.add("TCarActive");
            switch (tabId) {
                case "TPrefactorFactorId":
                    document.getElementById("CPrefactorFactorId")?.classList.remove("d-none");
                    removeTabAllFactorsDesktop();
                    if (window.innerWidth < 1400 && ["allPreFactorTab", "allFactorTab"].includes(subId) && document.getElementById(subId)) {
                        ShowTab(subId);
                    } else if (!document.getElementById("allPreFactorTab") && document.getElementById("allFactorTab")) {
                        ShowTab("allFactorTab");
                    }
                    const promises = [];
                    if (document.getElementById("allFactorTab-pane") && filConfigSession?.filterVar) {
                        const config = filConfigSession;
                        filConfigSession = null;
                        promises.push(FilterAccepted(config));
                        if (window.innerWidth < 1400) {
                            ShowTab("allFactorTab");
                        }
                    } else if (!fromWarning && document.getElementById("allFactorTab-pane")) {
                        promises.push(currentFactorContext.combined
                            ? loadCombinedPreFactorInvoices(currentFactorContext, false)
                            : GetFactorPartial({ ...currentFactorContext, passType: 0, showLoading: false }));
                    }
                    
                    if (!fromWarning && document.getElementById("allPreFactorTab-pane")) {
                        promises.push(GetPreFactorPartial(true, Number(document.getElementById("allPreFactorTab-pane").dataset.page || 1)));
                    }
                    

                    fromWarning = false;
                    await Promise.all(promises);
                    break;
                
                case "TPreFactorsId":
                    document.getElementById("CPreFactorsId")?.classList.remove("d-none");
                    await GetStandalonePreFactors(true, Number(document.getElementById("CPreFactorsId")?.dataset.page || 1));
                    break;

                case "TInvoicesId":
                    document.getElementById("CInvoicesId")?.classList.remove("d-none");
                    await GetCartableInvoices(Number(document.getElementById("CInvoicesId")?.dataset.page || 1));
                    break;
                
                case "TRequestAmountsId":
                    document.getElementById("CRequestAmountsId")?.classList.remove("d-none");
                    await GetCartableRequestAmounts(Number(document.getElementById("CRequestAmountsId")?.dataset.page || 1));
                    break;

                case "TDealsId":
                    document.getElementById("CDealsId")?.classList.remove("d-none");
                    await GetCartableDeals();
                    break;

                case "TTransfersId":
                    document.getElementById("CTransfersId")?.classList.remove("d-none");
                    await GetCartableTransfers();
                    break;
            }
        } else {
            document.getElementById(item.id).classList.remove("TCarActive");
        }
    });
};

function initCartablePreFactorList(pane, searchId, load) {
    if (!pane) return;
    initSearchInput(searchId, () => load());
    pane.querySelectorAll("[data-pf-list-filter]").forEach(el =>
        el.addEventListener("change", () => load()));
    pane.querySelector("[data-pf-list-prev]")?.addEventListener("click", () =>
        load(true, cartablePreFactorPage(pane) - 1));
    pane.querySelector("[data-pf-list-next]")?.addEventListener("click", () =>
        load(true, cartablePreFactorPage(pane) + 1));
}

function cartablePreFactorPage(pane) {
    return Number(pane?.dataset.requestedPage || pane?.dataset.page || 1);
}

function combinedPreFactorFilter(page = 1) {
    const pane = document.getElementById("allPreFactorTab-pane");
    if (!pane) return null;
    const stage = pane.querySelector("#combinedPreFactorListStage").value;
    return {
        serVal: pane.querySelector("#searchId").value.trim(),
        _type: Number(pane.querySelector('input[name="financeFilter"]:checked')?.value ?? 0),
        stage: stage === "" ? null : Number(stage),
        approvalStatus: Number(pane.querySelector('input[name="combinedPreFactorApprovalFilter"]:checked')?.value ?? -1),
        page: Math.max(1, page),
        standalone: false,
        filt: varList?.filterVar || null
    };
}

const GetPreFactorPartial = async (showLoading = true, page = 1) => {
    const pane = document.getElementById("allPreFactorTab-pane");
    if (!pane || window.AccessLive?.can("PreFactor", "View") === false) return;
    await loadCartablePreFactorList(pane, combinedPreFactorFilter(page), showLoading,
        () => GetPreFactorPartial(true, page));
};

function standalonePreFactorFilter(page = 1) {
    const pane = document.getElementById("CPreFactorsId");
    if (!pane) return null;
    const stage = pane.querySelector("#preFactorListStage").value;
    return {
        serVal: pane.querySelector("#preFactorListSearch").value.trim(),
        stage: stage === "" ? null : Number(stage),
        approvalStatus: Number(pane.querySelector('input[name="preFactorApprovalFilter"]:checked')?.value ?? -1),
        page: Math.max(1, page),
        standalone: true,
        filt: window.preFactorListFilter?.filterVar || null
    };
}

const GetStandalonePreFactors = async (showLoading = true, page = 1) => {
    const pane = document.getElementById("CPreFactorsId");
    if (!pane || window.AccessLive?.can("PreFactor", "View") === false) return;
    await loadCartablePreFactorList(pane, standalonePreFactorFilter(page), showLoading,
        () => GetStandalonePreFactors(true, page));
};

async function loadCartablePreFactorList(pane, model, showLoading, retry) {
    const container = pane.querySelector("[data-pf-list-cards]");
    const read = window.PreFactorChanges.beginRead(container, window.PageRuntime?.current?.signal);
    if (!read || !model) return;
    pane.dataset.requestedPage = String(model.page);
    try {
        await sendApiRequest({
            url: "/Cartable/PreFactorListPartial", method: "POST", data: model, signal: read.signal,
            skeleton: showLoading !== false ? { target: container, retry } : null,
            showLoading, successMsg: null,
            onSuccess: res => {
                if (!read.isCurrent()) return;
                const data = res.data;
                const pageChanged = Number(pane.dataset.page || 1) !== Number(data.page);
                window.PreFactorChanges.renderList(container, data.html);
                pane.dataset.page = String(data.page);
                if (!model.standalone) syncCombinedPreFactorSelection();
                if (pageChanged) {
                    const scroll = pane.querySelector("[data-pf-list-scroll]");
                    if (scroll) scroll.scrollTop = 0;
                }
                const format = value => Number(value || 0).toLocaleString("fa-IR");
                pane.querySelector("[data-pf-list-count]").textContent = format(data.count);
                const mobileCount = pane.querySelector("#CountMobileId");
                if (mobileCount) mobileCount.textContent = format(data.count);
                pane.querySelectorAll("[data-pf-approval-count]").forEach(badge => {
                    badge.textContent = format(data.filterCounts?.[badge.dataset.pfApprovalCount]);
                });
                const pages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));
                pane.querySelector("[data-pf-list-page]").textContent = format(data.page);
                pane.querySelector("[data-pf-list-pages]").textContent = format(pages);
                pane.querySelector("[data-pf-list-prev]").disabled = data.page <= 1;
                pane.querySelector("[data-pf-list-next]").disabled = data.page >= pages;
                const empty = pane.querySelector("[data-pf-list-empty]");
                empty.hidden = data.count !== 0;
                empty.textContent = model.approvalStatus === 1
                    ? "پیش‌فاکتوری در انتظار تأیید شما یافت نشد."
                    : "پیش‌فاکتوری با این فیلترها یافت نشد.";
            }
        });
    } finally {
        if (read.isCurrent()) delete pane.dataset.requestedPage;
    }
}

const exportStandalonePreFactors = async () => {
    await exportCartablePreFactorList(standalonePreFactorFilter());
};

async function exportCartablePreFactorList(model) {
    if (!model || window.AccessLive?.can("PreFactor", "ExportExcel") === false) return;
    await sendApiRequest({
        url: "/Cartable/PrefactorExportToExcel", method: "POST", data: model,
        responseType: "blob", successMsg: null,
        onSuccess: response => {
            const url = URL.createObjectURL(response.data);
            triggerDownload(url, "PrefactorsExcel.xlsx");
            URL.revokeObjectURL(url);
        }
    });
}

function cartableInvoiceFilterModel(pane, page = 1) {
    if (!pane) return null;
    const type = pane.querySelector("input[name='cartableInvoiceFilter']:checked")?.value;
    if (type === undefined) return null;
    const payType = pane.querySelector("#cartableInvoicePayType")?.value;
    return {
        serVal: pane.querySelector("#cartableInvoiceSearch")?.value.trim() ?? "",
        type: Number(type),
        page: Math.max(1, Number(page) || 1),
        payType: payType ? Number(payType) : null,
        filt: window.cartableInvoiceAdvancedFilter?.filterVar || null
    };
}

const GetCartableInvoices = async (page = 1) => {
    const pane = document.getElementById("CInvoicesId");
    if (!pane || pane.classList.contains("d-none") || window.AccessLive?.can("Accountancy", "View") === false) return;
    const container = pane.querySelector("#cartableInvoiceContent");
    const params = cartableInvoiceFilterModel(pane, page);
    if (!container || !params) return;
    // Use the common cancellable DOM-read helper to reject out-of-order results.
    const read = window.PreFactorChanges.beginRead(container, window.PageRuntime?.current?.signal);
    if (!read) return;
    const table = container.querySelector("table.paymentTable");
    if (table && $.fn.dataTable.isDataTable(table)) $(table).DataTable().destroy();
    await sendApiRequest({
        skeleton: { target: container, retry: () => GetCartableInvoices(params.page) },
        url: "/Accountancy/GetCartableInvoicesPartial",
        successMsg: null,
        method: "POST", signal: read.signal, data: params,
        onSuccess: (res) => {
            if (!read.isCurrent()) return;
            const data = res.data;
            const pageChanged = Number(pane.dataset.page || 1) !== Number(data.page);
            pane.dataset.page = String(data.page);
            container.innerHTML = data.html;
            const format = value => Number(value || 0).toLocaleString("fa-IR");
            pane.querySelector("#cartableInvoiceCount").textContent = format(data.count);
            const pages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));
            pane.querySelector("[data-invoice-page]").textContent = format(data.page);
            pane.querySelector("[data-invoice-pages]").textContent = format(pages);
            pane.querySelector("[data-invoice-prev]").disabled = data.page <= 1;
            pane.querySelector("[data-invoice-next]").disabled = data.page >= pages;
            pane.querySelectorAll("[data-invoice-status-count]").forEach(badge => {
                badge.textContent = format(data.filterCounts?.[badge.dataset.invoiceStatusCount]);
            });
            if (container.querySelector("table.paymentTable")) initPaymentPartial(55, false);
            if (pageChanged) pane.querySelector("[data-invoice-scroll]").scrollTop = 0;
        },
    });
};

const exportCartableInvoices = async () => {
    const pane = document.getElementById("CInvoicesId");
    if (!pane || pane.classList.contains("d-none") || window.AccessLive?.can("Accountancy", "ExportExcel") === false ||
        !pane.querySelector('[data-document-permission="Accountancy.ExportExcel"]')) return;
    const model = cartableInvoiceFilterModel(pane);
    if (!model) return;
    delete model.page;
    await sendApiRequest({
        url: "/Accountancy/CartableInvoicesExportToExcel", method: "POST", data: model,
        responseType: "blob", successMsg: null,
        onSuccess: response => {
            const url = URL.createObjectURL(response.data);
            triggerDownload(url, "Accountancy.xlsx");
            URL.revokeObjectURL(url);
        }
    });
};

function cartableRequestFilterModel(pane, page = 1) {
    if (!pane) return null;
    const type = pane.querySelector("input[name='cartableRequestFilter']:checked")?.value;
    if (type === undefined) return null;
    const kind = pane.querySelector("#cartableRequestKind")?.value;
    return {
        serVal: pane.querySelector("#cartableRequestSearch")?.value.trim() ?? "",
        type: Number(type), page: Math.max(1, Number(page) || 1),
        kind: kind ? Number(kind) : null,
        filt: window.cartableRequestAdvancedFilter?.filterVar || null
    };
}

const GetCartableRequestAmounts = async (page = 1) => {
    const pane = document.getElementById("CRequestAmountsId");
    if (!pane || pane.classList.contains("d-none") || window.AccessLive?.can("RequestAmount", "View") === false) return;
    const container = pane.querySelector("#cartableRequestContent");
    const params = cartableRequestFilterModel(pane, page);
    if (!container || !params) return;
    const read = window.PreFactorChanges.beginRead(container, window.PageRuntime?.current?.signal);
    if (!read) return;
    const scroll = pane.querySelector("[data-request-scroll]");
    await sendApiRequest({
            skeleton: { target: container, retry: () => GetCartableRequestAmounts(params.page) },
            url: "/RequestAmount/GetCartableRequestAmountsPartial", method: "POST",
            signal: read.signal, data: params, successMsg: null,
            onSuccess: res => {
                if (!read.isCurrent()) return;
                const data = res.data;
                const pageChanged = Number(pane.dataset.page || 1) !== Number(data.page);
                pane.dataset.page = String(data.page);
                container.innerHTML = data.html;
                const format = value => Number(value || 0).toLocaleString("fa-IR");
                pane.querySelector("#cartableRequestCount").textContent = format(data.count);
                const pages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));
                pane.querySelector("[data-request-page]").textContent = format(data.page);
                pane.querySelector("[data-request-pages]").textContent = format(pages);
                pane.querySelector("[data-request-prev]").disabled = data.page <= 1;
                pane.querySelector("[data-request-next]").disabled = data.page >= pages;
                pane.querySelectorAll("[data-request-status-count]").forEach(badge =>
                    badge.textContent = format(data.filterCounts?.[badge.dataset.requestStatusCount]));
                requestSelection?.refresh();
                if (pageChanged && scroll) scroll.scrollTop = 0;
            }
    });
};

const GetCartableTransfers = async () => {
    if (!document.getElementById("TTransfersId") || document.getElementById("CTransfersId")?.classList.contains("d-none") !== false) return;
    const val = document.getElementById("cartableTransferSearch")?.value.trim() ?? "";
    const type = document.querySelector("input[type='radio'][name='cartableTransferFilter']:checked")?.value;
    if (type === undefined) return;
    
    
    transferModel._type = Number(type);
    transferModel.serVal = val;
    
    if (transferTbl) {
        transferTbl.ajax.reload();
    } else {
        getAllTransfersDt("#cartableTransferTable", true);
    }
};


let requestSelection;

let dealTbl;
let dealModel = { filt: null, serVal: null };
const GetCartableDeals = async () => {
    if (!document.getElementById("TDealsId") || document.getElementById("CDealsId")?.classList.contains("d-none") !== false) return;
    
    const type = document.querySelector("input[type='radio'][name='cartableDealFilter']:checked")?.value ?? 0;
    dealModel._type = Number(type);
    dealModel.filt = window.dealConfigFilter?.filterVar;
    dealModel.serVal = document.getElementById("cartableDealSearch")?.value.trim() ?? "";

    if (dealTbl) {
        dealTbl.search(dealModel.serVal).draw();
    } else {
        getAllDealsDt();
    }
};

window.dealConfigFilter = {};
function getAllDealsDt() {
    const dealTableElm = document.getElementById("DealTable");
    
    dealTbl = $(dealTableElm).DataTable({
        pageLength: 50,
        lengthChange: false,
        processing: true,
        serverSide: true,
        search: { search: dealModel.serVal || "" },
        ordering: true,
        order: { name: "createDateTxt", dir: "desc" },
        scrollCollapse: true,
        scrollY: "clamp(150px, calc(100dvh - 315px), 100dvh)",
        responsive: true,
        ajax: {
            url: `/Deal/GetAllDealsDt`,
            type: "POST",
            data: (d) => {
                d.model = JSON.stringify(dealModel);
            },
            dataSrc: function (json) {
                const pane = document.getElementById("cartableDealPane");
                const format = value => Number(value || 0).toLocaleString("fa-IR");
                if (pane) {
                    pane.querySelector("#cartableDealCount").textContent = format(json.data?.length);
                    pane.querySelectorAll("[data-deal-status-count]").forEach(badge =>
                        badge.textContent = format(json.filterCounts?.[badge.dataset.dealStatusCount]));
                }
                
                return (json.data || []).map(row => ({
                    ...row,
                    canApproveFinancial: row.capabilities?.canApproveFinancial === true
                }));
            },
        },
        columnDefs: [
            { targets: "_all", defaultContent: "-" },
        ],
        columns: [
            { data: "serialNumber", responsivePriority: 1 },
            { data: "title", className: "wrap-text-minw" },
            { data: "createDateTxt", name: "createDateTxt", render: data => renderDateTimeHtml(data) },
            { data: "userCreator" },
            {
                data: "customerName",
                className: "wrap-text-minw",
                render: function (data, type, row) {
                    return `${data ?? ""}${row.customerCode ? " (کد مشتری: " + row.customerCode + ")" : ""}`;
                },
            },
            {
                data: "status",
                render: data => {
                    if (data === 1) return `<span class="fMedium financial-deal-state--open">باز</span>`;
                    if (data === 2) return `<span class="fMedium financial-deal-state--failed">ناموفق</span>`;
                    if (data === 3) return `<span class="fMedium financial-deal-state--success">موفق</span>`;
                    return "-";
                },
            },
            {
                data: "counts.preFactor",
                responsivePriority: 2,
                orderable: false,
                render: function (data) {
                    if (!data) return "-";
                    
                    return `
                        <button type="button" class="crm-btn crm-btn--neutral deal-document-action" data-action="pre-factors" data-title-right="مشاهده" aria-label="مشاهده">
                            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M19 17V5a2 2 0 0 0-2-2H4"/><path d="M8 21h12a2 2 0 0 0 2-2v-1a1 1 0 0 0-1-1H11a1 1 0 0 0-1 1v1a2 2 0 1 1-4 0V5a2 2 0 1 0-4 0v2a1 1 0 0 0 1 1h3"/></svg>
                            <span>${data}</span>
                        </button>
                    `;
                },
            },
            {
                data: "counts.factor",
                responsivePriority: 3,
                orderable: false,
                render: function (data) {
                    if (!data) return "-";
                    
                    return `
                        <button type="button" class="crm-btn crm-btn--neutral deal-document-action" data-action="factors" data-title-right="مشاهده" aria-label="مشاهده">
                            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M15 12h-5"/><path d="M15 8h-5"/><path d="M19 17V5a2 2 0 0 0-2-2H4"/><path d="M8 21h12a2 2 0 0 0 2-2v-1a1 1 0 0 0-1-1H11a1 1 0 0 0-1 1v1a2 2 0 1 1-4 0V5a2 2 0 1 0-4 0v2a1 1 0 0 0 1 1h3"/></svg>
                            <span>${data}</span>
                        </button>
                    `;
                },
            },
            {
                data: "counts.accountancy",
                responsivePriority: 4,
                orderable: false,
                render: function (data) {
                    if (!data) return "-";
                    
                    return `
                        <button type="button" class="crm-btn crm-btn--neutral deal-document-action" data-action="invoices" data-title-right="مشاهده" aria-label="مشاهده">
                            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M12 18H4a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5"/><path d="M18 12h.01"/><path d="M19 22v-6"/><path d="m22 19-3-3-3 3"/><path d="M6 12h.01"/><circle cx="12" cy="12" r="2"/></svg>
                            <span>${data}</span>
                        </button>
                    `;
                },
            },
            {
                data: "counts.orderHead",
                responsivePriority: 5,
                orderable: false,
                render: function (data) {
                    if (!data) return "-";
                    
                    return `
                        <button type="button" class="crm-btn crm-btn--neutral deal-document-action" data-action="orders" data-title-right="مشاهده" aria-label="مشاهده">
                            <svg fill="currentColor" viewBox="0 0 256 256"><path d="M72,104a8,8,0,0,1,8-8h96a8,8,0,0,1,0,16H80A8,8,0,0,1,72,104Zm8,40h96a8,8,0,0,0,0-16H80a8,8,0,0,0,0,16ZM232,56V208a8,8,0,0,1-11.58,7.15L192,200.94l-28.42,14.21a8,8,0,0,1-7.16,0L128,200.94,99.58,215.15a8,8,0,0,1-7.16,0L64,200.94,35.58,215.15A8,8,0,0,1,24,208V56A16,16,0,0,1,40,40H216A16,16,0,0,1,232,56Zm-16,0H40V195.06l20.42-10.22a8,8,0,0,1,7.16,0L96,199.06l28.42-14.22a8,8,0,0,1,7.16,0L160,199.06l28.42-14.22a8,8,0,0,1,7.16,0L216,195.06Z"></path></svg>
                            <span>${data}</span>
                        </button>
                    `;
                },
            },
            /*{
                data: "counts.report",
                orderable: false,
                render: function (data) {
                    if (!data) return "-";
                    
                    return `
                        <button type="button" class="crm-btn crm-btn--neutral deal-document-action" data-action="reports" data-title-right="مشاهده" aria-label="مشاهده">
                            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M8 2v4"/><path d="M12 2v4"/><path d="M16 2v4"/><rect width="16" height="18" x="4" y="4" rx="2"/><path d="M8 10h6"/><path d="M8 14h8"/><path d="M8 18h5"/></svg>
                            <span>${data}</span>
                        </button>
                    `;
                },
            },*/
            /*{
                data: "counts.supplyFactor",
                responsivePriority: 6,
                orderable: false,
                render: function (data) {
                    if (!data) {
                        return `
                            <button class="deal-document-add" data-action="supplyFactor-add">
                                <svg viewBox="0 0 16 16" fill="currentColor"><path d="M8.75 3.75a.75.75 0 0 0-1.5 0v3.5h-3.5a.75.75 0 0 0 0 1.5h3.5v3.5a.75.75 0 0 0 1.5 0v-3.5h3.5a.75.75 0 0 0 0-1.5h-3.5v-3.5Z" /></svg>
                                <span>ثبت</span>
                            </button>
                        `;
                    }
                    
                    return `
                        <button type="button" class="crm-btn crm-btn--neutral deal-document-action" data-action="supplyFactor" data-title-right="مشاهده" aria-label="مشاهده">
                            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path stroke="none" d="M0 0h24v24H0z" fill="none" /><path d="M5 21v-16a2 2 0 0 1 2 -2h10a2 2 0 0 1 2 2v16l-3 -2l-2 2l-2 -2l-2 2l-2 -2l-3 2" /><path d="M14.8 8a2 2 0 0 0 -1.8 -1h-2a2 2 0 1 0 0 4h2a2 2 0 1 1 0 4h-2a2 2 0 0 1 -1.8 -1" /><path d="M12 6v10" /></svg>
                            <span>${data}</span>
                        </button>
                    `;
                },
            },*/
            {
                data: "id",
                responsivePriority: 7,
                orderable: false,
                render: function (data, type, row) {
                    if (row.canApproveFinancial !== true) return "-";
                    if (row.financialStatus === 0) {
                        return `<button type="button" class="crm-btn crm-btn--success" onclick="closeDeal('${data}')">تایید سفارش</button>`;
                    } else if (row.financialStatus === 1) {
                        return `<button type="button" class="crm-btn crm-btn--danger" onclick="activeDeal('${data}')">بازگشت</button>`;
                    }
                    
                    return "-";
                },
            },
        ],
        createdRow: (row, data) => {
            if (data.financialStatus === 1) {
                row.classList.add("tableRow-bgGreen");
            }
        },
        language: languageDatatable,
        layout: { topStart: null, topEnd: null, bottomStart: null, bottomEnd: "paging" },
    });

    dealTableElm.addEventListener("click", async (e) => {
        const documentAction = e.target.closest(".deal-document-action, .deal-document-add");
        if (!documentAction) return;
        
        const rowElement = documentAction.closest("tr");
        const deal = dealTbl.row(rowElement).data();
        
        if (!deal) return;
        
        switch (documentAction.dataset.action) {
            case "pre-factors":
                await showModalDealPreFactors(deal);
                break;
            case "factors":
                await showModalDealFactors(deal);
                break;
            case "invoices":
                await showModalDealInvoices(deal);
                break;
            case "orders":
                await showModalDealOrders(deal);
                break;
            case "supplyFactor":
                await showModalDealSupplyFactors(deal);
                break;
            
            case "supplyFactor-add":
                await showSupplyFactorModal(deal.id);
                break;
        }
    });
}


const closeDeal = async (id) => {
    await confirmAlert({
        icon: "warning",
        text: "با تایید این سفارش، کارشناسان قادر به انجام هیچ اقدامی روی آن نخواهند بود.",
        confirmText: "بله، تایید شود",
        onConfirm: async () => await toggleFinancialStatusDeal(id, 1),
    });
};

const activeDeal = async (id) => {
    await toggleFinancialStatusDeal(id, 0);
};


const toggleFinancialStatusDeal = async (id, status) => {
    await sendApiRequest({
        url: `/Deal/ToggleFinancialStatusDeal`,
        params: { id, status },
        successMsg: status === 1 ? "سفارش با موفقیت تایید شد" : "سفارش به حالت فعال بازگشت",
        onSuccess: () => {
            dealTbl.ajax.reload();
        },
    });
};


////////////////////////////////////////////////////////

function initCartableRequestSelection(pane) {
    const content = pane.querySelector("#cartableRequestContent");
    const toggle = pane.querySelector("#requestSelectionModeBtn");
    if (!content || !toggle || requestSelection) return;

    const selection = new SelectionManager({
        container: content,
        selectionBar: pane.querySelector("#requestSelectionBar"),
        toggleBtn: toggle,
        itemSelector: ".layered-card",
        checkboxSelector: ".card-checkbox",
        onAction: async selectedIds => {
            if (!selectedIds.length) {
                toastifyError("لطفاً ابتدا درخواست‌های مورد نظر را انتخاب کنید.");
                return;
            }
            await showSetAmountPaymentItemModal(selectedIds);
        },
    });
    requestSelection = selection;
    window.PageRuntime?.current?.signal?.addEventListener("abort", () => {
        selection.destroy();
        if (requestSelection === selection) requestSelection = undefined;
    }, { once: true });
}

////////////////////////////////////////////////////////


const showPrefac = async (pfNumber) => {
    if (!document.getElementById("allPreFactorTab-pane")) return;
    document.getElementById("f0").checked = true;
    document.getElementById("combinedPreFactorApprovalAll").checked = true;
    document.getElementById("combinedPreFactorListStage").value = "";
    varList.filterVar = null;
    document.getElementById("ContentFilterId")?.replaceChildren();
    document.getElementById("searchId").value = pfNumber;
    await GetPreFactorPartial();
    if (window.innerWidth < 1400) {
        const allPreFactorTab = new bootstrap.Tab(document.getElementById("allPreFactorTab"));
        allPreFactorTab.show();
    }
};

const showFac = async (pfNumber) => {
    if (!document.getElementById("allFactorTab-pane")) return;
    document.getElementById("f_all").checked = true;
    document.getElementById("f_searchId").value = pfNumber;
    await GetFactorPartial();
    if (window.innerWidth < 1400) {
        ShowTab("allFactorTab");
    }
};


function removeTabAllFactorsDesktop() {
    if (window.innerWidth >= 1400) {
        document.getElementById("tabContentAllFactors")?.classList.remove("tab-content");
        document.getElementById("allPreFactorTab-pane")?.classList.remove("tab-pane", "fade");
        document.getElementById("allFactorTab-pane")?.classList.remove("tab-pane", "fade");
    } else {
        document.getElementById("tabContentAllFactors")?.classList.add("tab-content");
        document.getElementById("allPreFactorTab-pane")?.classList.add("tab-pane", "fade");
        document.getElementById("allFactorTab-pane")?.classList.add("tab-pane", "fade");
    }
}
window.addEventListener("resize", removeTabAllFactorsDesktop);


// Refresh only the active list, retaining the requested page during an in-flight read.
window.PreFactorChanges.subscribe("cartable", async ids => {
    if (window.AccessLive?.can("PreFactor", "View") === false) return;
    const activeTab = document.querySelector(".TCar.TCarActive")?.id;
    const combined = activeTab === "TPrefactorFactorId";
    const pane = document.getElementById(combined ? "allPreFactorTab-pane" :
        activeTab === "TPreFactorsId" ? "CPreFactorsId" : "");
    if (!pane) return;
    const load = combined ? GetPreFactorPartial : GetStandalonePreFactors;
    await load(false, cartablePreFactorPage(pane));
    if (document.querySelector(".TCar.TCarActive")?.id === activeTab &&
        typeof refreshChangedPreFactorInvoices === "function") await refreshChangedPreFactorInvoices(ids);
}, { signal: window.PageRuntime?.current?.signal });
