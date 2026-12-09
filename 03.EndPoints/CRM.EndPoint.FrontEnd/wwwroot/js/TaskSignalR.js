var taskList = [];

// اتصال به SignalR Hub
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/taskHub") // آدرس SignalR Hub
    .withAutomaticReconnect()
    .build();

let signalRRetryTimer = null;
let signalRRetryDelay = 5000;
let signalRSessionEnded = false;
let signalRStartAttempt = null;
let signalRNeedsAccessRefresh = false;

function scheduleSignalRRetry() {
    if (signalRRetryTimer !== null || signalRSessionEnded) return;
    signalRRetryTimer = setTimeout(() => {
        signalRRetryTimer = null;
        void startSignalR();
    }, signalRRetryDelay);
    signalRRetryDelay = Math.min(signalRRetryDelay * 2, 30000);
}

connection.onreconnected(connectionId => {
    signalRNeedsAccessRefresh = false;
    signalRRetryDelay = 5000;
    window.signalRConnectionId = connectionId;
    // Changes could have happened while this tab was disconnected.
    window.dispatchEvent(new CustomEvent("erp:access-reconnected"));
});

// Invalidation notification only: never trust client-supplied permissions.
connection.on("AccessPermissionsChanged", event => {
    window.dispatchEvent(new CustomEvent("erp:access-changed", { detail: event }));
});

// Hub role groups are assigned when the socket connects. Refresh them after
// the HTTP session receives its new role claims.
let accessRoleReconnect = false;
window.addEventListener("erp:roles-refreshed", async () => {
    if (accessRoleReconnect || connection.state !== signalR.HubConnectionState.Connected) return;
    accessRoleReconnect = true;
    try {
        await connection.stop();
        await startSignalR();
    } catch (error) {
        console.error("Could not refresh SignalR role groups.", error);
    } finally {
        accessRoleReconnect = false;
    }
});

connection.onclose(async () => {
    signalRNeedsAccessRefresh = true;
    window.signalRConnectionId = null;
    // Automatic reconnect has a finite retry budget and does not cover initial failures.
    if (!accessRoleReconnect && await signalRSessionIsValid()) scheduleSignalRRetry();
});

async function signalRSessionIsValid() {
    try {
        const response = await fetch("/AccessLive/Session", { credentials: "same-origin", cache: "no-store",
            headers: { "X-Requested-With": "XMLHttpRequest", "X-Current-Page": location.pathname + location.search } });
        if (response.status === 401 || response.status === 403) {
            signalRSessionEnded = true;
            if (signalRRetryTimer !== null) clearTimeout(signalRRetryTimer);
            signalRRetryTimer = null;
            location.assign(response.status === 401 ? response.headers.get("X-Login-Url") || "/Account/Login" : "/Dashboard/Index?accessRevoked=1");
            return false;
        }
    } catch { /* A network outage is retried; it never grants access. */ }
    return true;
}

async function startSignalR() {
    if (signalRSessionEnded || signalRStartAttempt || connection.state !== signalR.HubConnectionState.Disconnected) return;
    if (signalRRetryTimer !== null) {
        clearTimeout(signalRRetryTimer);
        signalRRetryTimer = null;
    }
    signalRStartAttempt = connection.start();
    try {
        await signalRStartAttempt;
        window.signalRConnectionId = connection.connectionId;
        if (signalRNeedsAccessRefresh) {
            // Access edits may have been missed while the socket was unavailable.
            window.dispatchEvent(new CustomEvent("erp:access-reconnected"));
        }
        signalRNeedsAccessRefresh = false;
        signalRRetryDelay = 5000;
    } catch (err) {
        console.error("SignalR Error:", err);
        signalRNeedsAccessRefresh = true;
        if (await signalRSessionIsValid()) scheduleSignalRRetry();
    } finally {
        signalRStartAttempt = null;
    }
}

void startSignalR();

////////// Carizo notification ////////////
connection.on("ReceiveNotification", async (item) => {
    if (window.AccessLive?.can("Carizo", "View") === false) return;
    if (!taskList.includes(item.id)) {
        taskList.push(item.id);
        notification(item.id, item.title, item.description, item.dateMiladi, item.entityType, item.entityId);
    }
});

////////// notificationChange ////////////
connection.on("notifActionRequired", (text, link) => {
    notificationChange(text, { link, isBlank: true }, "actionRequired");
});
connection.on("notifInfo", (text, link) => {
    notificationChange(text, { link, isBlank: true }, "info");
});
connection.on("notifTask", (text, link = "/carizo/Index") => {
    notificationChange(text, { link, isBlank: true }, "task");
});
connection.on("notifSystem", (text, link) => {
    notificationChange(text, { link, isBlank: true }, "default");
});


////////// Count Cartable ////////////

let cartableRefreshTimer;
connection.on("countOfPendingCartable", () => {
    if (window.AccessLive?.can("Cartable", "View") === false || (!document.getElementById("CountEnvelopeId") && !document.getElementById("CartableTabs"))) return;
    clearTimeout(cartableRefreshTimer);
    cartableRefreshTimer = setTimeout(() => refreshCounterCartable(), 200);
});

////////// ShowReport ////////////
connection.on("ShowReport", async () => {
    if (window.AccessLive?.can("Report", "View") !== false && typeof getAllReports === "function") await getAllReports(false);
});


////////// AccessDeniedMessage ////////////
connection.on("ShowAccessDeniedMessage", function (message) {
    toastifyError(message);
});


////////// Chat ////////////
connection.on("NotifChat", async (mainChatId, text) => {
    if (window.AccessLive?.can("Chat", "View") === false) return;
    if (location.pathname.toLowerCase() !== "/chat/main") {
        notificationChange(text, { link: "/Chat/Main", isBlank: false }, "chat");
        refreshCounterCartable();
        return;
    }
    const { mci } = getUrlParams();
    if (mci === mainChatId) {
        await showChat(mainChatId, false);
    }
    showListChats();
});
connection.on("UpdateChat", async (mainChatId) => {
    if (window.AccessLive?.can("Chat", "View") === false) return;
    if (location.pathname.toLowerCase() !== "/chat/main") return;
    const { mci } = getUrlParams();
    if (mci === mainChatId) {
        await showChat(mainChatId, false);
    }
    showListChats();
});


////////// connectionCall ////////////
const connectionCall = new signalR.HubConnectionBuilder()
    .withUrl("/CallHub")
    .build();

connectionCall
    .start()
    .catch(err => console.error("SignalR Error:", err));

connectionCall.on("IncomingCall", handleIncomingCall);
connectionCall.on("CallAnswered", handleCallAnswered);
connectionCall.on("CallEnded", handleCallEnded);

const callHistoryBtn = document.getElementById("callHistoryReportBtn");

// Incoming call
function handleIncomingCall(callerTextNumber, number, destNumber, uniqueid, srcIsInternal) {
    if (window.AccessLive?.can("CallRecording", "View") === false) return;
    if (!notificationIncomingCall(callerTextNumber, uniqueid, destNumber)) return;
    if (srcIsInternal) return;
    
    localStorage.setItem("callData", JSON.stringify(number));
    
    callHistoryBtn.classList.remove("is-answered", "is-open", "is-ended");
    callHistoryBtn.classList.add("is-visible", "is-ringing");
}

// Call answered
async function handleCallAnswered(uniqueid) {
    if (!answerCallNotif(uniqueid)) return;
    
    await showIncomingCallReport();
    
    callHistoryBtn.classList.remove("is-ringing");
    callHistoryBtn.classList.add("is-answered");
}

// Call ended
async function handleCallEnded(uniqueid) {
    if (!closeCallNotif(uniqueid)) return;
    
    closeIncomingCallReport();
}

// Show call report
async function showIncomingCallReport() {
    if (isModalOpen("incomingCallReportModal")) {
        ModalToggle("incomingCallReportModal", "hide");
        return;
    }
    const mobileNumber = JSON.parse(localStorage.getItem("callData"));
    if (!mobileNumber) return;
    
    // callHistoryBtn.classList.remove("is-ringing", "is-answered");
    callHistoryBtn.classList.add("is-open");
    
    ModalToggle("incomingCallReportModal", "show");
    
    await sendApiRequest({
        url: "/Report/GetCallReport",
        params: { mobileNumber },
        onSuccess: (res) => {
            document.getElementById("incomingCallReportContainer").innerHTML = res.data.html;
        },
    });
}

// Close call report
function closeIncomingCallReport() {
    callHistoryBtn.classList.add("is-ended");
    
    setTimeout(() => {
        ModalToggle("incomingCallReportModal", "hide");
        localStorage.removeItem("callData");
        
        callHistoryBtn.classList.remove("is-visible", "is-ringing", "is-answered", "is-open", "is-ended");
    }, 5000);
}


////////// sms toastify ////////////
connection.on("SmsSuccess", () => {
    //toastifySuccess("پیامک با موفقیت ارسال شد");
    updateSmsToast("پیامک با موفقیت ارسال شد", "success");
});

connection.on("SmsFailed", (message) => {
    //toastifyError("ارسال پیامک ناموفق بود");
    updateSmsToast(message || "ارسال پیامک ناموفق بود", "error");
});

connection.on("SmsSending", () => {
    showSmsSendingToast();
});


let smsToast = null;
let smsToastTimer = null;

function showSmsSendingToast() {
    clearTimeout(smsToastTimer);
    
    if (smsToast) {
        smsToast.hideToast();
        smsToast = null;
    }
    
    const notifDiv = document.createElement("div");
    notifDiv.className = "flex-center gap-3";
    
    notifDiv.innerHTML = `
        در حال ارسال پیامک
        <span class="spinner-border spinner-border-sm"></span>
    `;
    
    smsToast = createToast("info", "", {
        node: notifDiv,
        duration: -1,
        stopOnFocus: false,
        style: {
            cursor: "auto",
        },
    });
}

function updateSmsToast(text, type) {
    clearTimeout(smsToastTimer);
    
    if (!smsToast) {
        smsToast = createToast(type, text, {
            duration: -1,
            stopOnFocus: false,
        });
    } else {
        const element = smsToast.toastElement;
        
        element.textContent = text;
        
        element.style.background =
            type === "success"
                ? "linear-gradient(135deg, rgba(2,81,75,1) 21%, rgba(0,59,54,1) 100%)"
                : "linear-gradient(135deg, rgba(121,9,9,1) 21%, rgba(78,0,0,0.9) 100%)";
    }
    
    const currentToast = smsToast;
    
    smsToastTimer = setTimeout(() => {
        currentToast?.hideToast();
        
        if (smsToast === currentToast) {
            smsToast = null;
        }
    }, type === "success" ? 3000 : 5000);
}
