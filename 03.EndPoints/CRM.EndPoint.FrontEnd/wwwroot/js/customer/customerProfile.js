document.addEventListener("DOMContentLoaded", async () => {
    
    await Promise.all([getAllPreFactor(), GetFactorPartial({ passType: 1, customerId: customerId })]);
    
    showTaminDropdown();
    getAllDetailAmount();
    removeTabFactorsDesktop();
    
    focusTargetPf();
});

function focusTargetPf() {
    const targetPf = sessionStorage.getItem("targetPf");
    if (!targetPf) return;
    sessionStorage.removeItem("targetPf");
    
    const el = document.querySelector(`[data-serialnumber="${targetPf}"]`);
    if (!el) return;
    el.scrollIntoView({ behavior: "smooth", block: "center" });
    
    flashItem(el, { duration: 2500 });
}


const removeTabFactorsDesktop = () => {
    if (window.innerWidth >= 1400) {
        document.getElementById("tabContentFactors").classList.remove("tab-content");
        document.getElementById("preFactorTab-pane").classList.remove("tab-pane", "fade");
        document.getElementById("factorTab-pane").classList.remove("tab-pane", "fade");
    } else {
        document.getElementById("tabContentFactors").classList.add("tab-content");
        document.getElementById("preFactorTab-pane").classList.add("tab-pane", "fade");
        document.getElementById("factorTab-pane").classList.add("tab-pane", "fade");
    }
    window.addEventListener("resize", removeTabFactorsDesktop);
};

const getAllDetailAmount = () => {
    axios(`/Factor/GetDetailAmount?cusId=${customerId}`).then((res) => {
        document.getElementById("AllFacAmountId").textContent = res.data.facAmount.toLocaleString();
        document.getElementById("AllFacPaymentId").textContent = res.data.allPrePayment.toLocaleString();
        document.getElementById("AllRemainedId").textContent = res.data.remained.toLocaleString();
        document.getElementById("WalletId").textContent = res.data.wallet.toLocaleString();
        
        const walletBalance = document.getElementById("wallet-balance");
        if (res.data.wallet > 0) {
            walletBalance.classList.remove("walledNotCredit");
            walletBalance.classList.add("walledCredit");
        } else {
            walletBalance.classList.remove("walledCredit");
            walletBalance.classList.add("walledNotCredit");
        }
    });
};


const getAllPreFactor = async (showDeleted = false, showLoading = true) => {
    const container = document.getElementById("PreFactorDivList");
    const read = window.PreFactorChanges.beginRead(container, window.PageRuntime?.current?.signal);
    if (!read) return;
    await sendApiRequest({
        signal: read.signal, showLoading,
        skeleton: showLoading !== false ? { target: container, retry: () => getAllPreFactor(showDeleted, true) } : null,
        url: "/Customer/GetAllPreFactorPartial",
        params: { customerId: customerId, showDeleted },
        onSuccess: (res) => {
            if (!read.isCurrent()) return;
            window.PreFactorChanges.renderList(container, res.data.html);
            document.getElementById("preFactorCount").innerHTML = res.data.count;
            if (deletedToggleIcon?.isVisible && !showDeleted) {
                deletedToggleIcon.isVisible = false;
            }
        },
    });
};


const deletedToggleIcon = initEyeToggle({
    selector: ".showDeletedPrefactor-icon",
    onShow: async () => await getAllPreFactor(true),
    onHide: async () => await getAllPreFactor(false),
    showTitle: "نمایش حذف‌شده‌ها",
    hideTitle: "مخفی کردن حذف‌شده‌ها",
    titlePosition: "left",
});

window.PreFactorChanges.subscribe("customer-profile", async ids => {
    if (!document.getElementById("PreFactorDivList") || window.AccessLive?.can("PreFactor", "View") === false) return;
    await getAllPreFactor(deletedToggleIcon?.isVisible === true, false);
    if (typeof refreshChangedPreFactorInvoices === "function") await refreshChangedPreFactorInvoices(ids);
}, { signal: window.PageRuntime?.current?.signal });
