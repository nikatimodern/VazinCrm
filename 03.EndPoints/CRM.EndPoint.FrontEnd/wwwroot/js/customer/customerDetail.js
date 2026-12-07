let custId = null;
let cust = null;
let userRel = [];
let selExperts = [];

document.addEventListener("DOMContentLoaded", async () => {
    custId = getUrlParams().id;
    enableMomentumScrollScope(document.getElementById("customerDetailWorkspace"));
    await GetCustomer();
    await getCustomerSelRelation();
    await getCustomerRel();
    
    document.getElementById("addExpertsBtn").addEventListener("click", getSelExperts);
});


const getCustomerRel = async () => {
    await sendApiRequest({
        url: "/Customer/GetCustomerRel",
        params: { id: custId },
        onSuccess: res => {
            const container = document.getElementById("custRelId");
            container.innerHTML = res.data || '<div class="cd-empty"><i class="fa fa-search" aria-hidden="true"></i><span>مشتری مشابهی یافت نشد.</span></div>';
        },
    });
};

const GetCustomer = async () => {
    const loadingModal = document.getElementById("loadingModalUp");
    
    if (loadingModal) loadingModal.style.display = "flex";
    
    
    cust = await getCustomer(custId);
    
    
    document.getElementById("juridicalTxt").textContent = cust.juridical === 0 ? "حقیقی" : "حقوقی";
    document.getElementById("agentName").textContent = `${cust.sex === 1 ? "جناب آقای " : "سرکار خانم "}${cust.agentName ?? ""}`;
    document.getElementById("agentMeliCode").textContent = cust.agentMeliCode || "-";
    document.getElementById("tel").textContent = cust.tel || "-";
    document.getElementById("mobile").textContent = cust.mobile || "-";
    document.getElementById("workSenf").textContent = cust.workSenfTxt || "-";
    document.getElementById("workSenfDescription").textContent = cust.workSenfDescription || "-";
    
    const juridicalDiv = document.getElementById("JuridicalUpDiv");
    
    if (cust.juridical === 1) {
        juridicalDiv.style.display = "block";
        
        document.getElementById("companyName").textContent = cust.companyName || "-";
        document.getElementById("shenaseMeli").textContent = cust.shenaseMeli || "-";
        document.getElementById("eghtesadiCode").textContent = cust.eghtesadiCode || "-";
        document.getElementById("numberRegister").textContent = cust.numberRegister || "-";
    } else {
        juridicalDiv.style.display = "none";
    }
    
    document.getElementById("postalCode").textContent = cust.postalCode || "-";
    document.getElementById("province").textContent = cust.province || "-";
    document.getElementById("city").textContent = cust.city || "-";
    document.getElementById("address").textContent = cust.address || "-";
    document.getElementById("openProfileCustomerIcon").onclick = () => openCustomerProfile(cust.id);
    
    
    const status = document.getElementById("statusId");
    
    status.textContent = cust.accepted ? "تایید شده" : "در دست تایید";
    status.classList.toggle("cd-success", cust.accepted);
    status.classList.toggle("cd-pending", !cust.accepted);
    
    if (loadingModal) loadingModal.style.display = "none";
    
    return cust;
    
};

const delUser = async (uId, cId) => {
    const model = {
        UserId: uId,
        CustomerId: cId,
    };
    
    await sendApiRequest({
        url: "/Customer/RemoveUserCustomer",
        method: "POST",
        data: model,
        successMsg: null,
        onSuccess: getCustomerSelRelation,
    });
};


const getCustomerSelRelation = async () => {
    userRel = await sendApiRequest({
        url: "/Customer/GetCustomerSelRelation",
        params: { id: custId },
    });
    
    const content = document.getElementById("selContentId");
    
    content.replaceChildren();
    if (!Array.isArray(userRel) || !userRel.length) {
        const message = document.createElement("span");
        message.className = "cd-muted";
        message.textContent = Array.isArray(userRel) ? "کارشناس مرتبطی ثبت نشده است." : "دریافت کارشناسان مرتبط ناموفق بود.";
        content.appendChild(message);
        return;
    }

    userRel.forEach(item => {
        const chip = document.createElement("div");
        chip.className = "cd-expert-chip";
        const name = document.createElement("span");
        name.textContent = item.fullName;
        const remove = document.createElement("button");
        remove.type = "button";
        remove.className = "cd-remove";
        remove.setAttribute("aria-label", `حذف ${item.fullName}`);
        remove.title = "حذف ارتباط";
        remove.innerHTML = '<i class="fa fa-times" aria-hidden="true"></i>';
        remove.addEventListener("click", () => delUser(item.id, custId));
        chip.append(name, remove);
        content.appendChild(chip);
    });
};


async function getSelExperts() {
    const modalBodyElm = document.querySelector("#expertsModal .modal-body");
    modalBodyElm.innerHTML = "";
    
    document.getElementById("loadingModalUpModal").style.display = "flex";
    
    const data = await CrmSer.getUsers(2);
    
    const filteredData = data.filter(item => !(userRel || []).some(user => user.id === item.id));
    
    showSelExperts(filteredData);
    document.getElementById("loadingModalUpModal").style.display = "none";
}


const showSelExperts = (data) => {
    selExperts = [];
    
    const modalBodyElm = document.querySelector("#expertsModal .modal-body");
    
    const divElm = document.createElement("div");
    divElm.className = "cd-expert-options";

    if (!data.length) {
        const message = document.createElement("p");
        message.className = "cd-empty";
        message.textContent = "کارشناس دیگری برای افزودن وجود ندارد.";
        divElm.appendChild(message);
    }

    data.forEach(item => {
        const option = document.createElement("button");
        option.type = "button";
        option.className = "cd-expert-option";
        option.textContent = item.text;
        option.setAttribute("aria-pressed", "false");

        option.addEventListener("click", () => {
            const index = selExperts.indexOf(item.id);
            if (index === -1) selExperts.push(item.id);
            else selExperts.splice(index, 1);
            option.setAttribute("aria-pressed", String(index === -1));
        });

        divElm.appendChild(option);
    });

    modalBodyElm.appendChild(divElm);
};

const addSelExperts = async () => {
    const model = {
        customerId: cust.id,
        selExperts,
    };
    
    await sendApiRequest({
        url: "/Customer/AddSelsToCustomers",
        method: "POST",
        data: model,
        onSuccess: async () => {
            ModalToggle("expertsModal");
            await getCustomerSelRelation();
        },
    });
};

