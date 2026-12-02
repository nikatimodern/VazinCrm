/* Server-owned capabilities and live invalidation; no client-side scope evaluation. */
(() => {
    "use strict";
    const token = document.querySelector("#accessLiveToken input[name='__RequestVerificationToken']");
    if (!token) return;
    const dirtyEditors = new Set();
    const lockedEditors = new Set();
    const registrations = new WeakMap();
    const lockedEntities = new Set();
    let state = bootstrap();
    let pending = null;
    let pageVersion = 0;
    let queued = false;
    let banner;

    function bootstrap(root = document) {
        const script = root.querySelector("script[data-access-state]") ||
            root.querySelector("template[data-page-body]")?.content.querySelector("script[data-access-state]");
        if (!script) return null;
        try { return JSON.parse(script.textContent); }
        catch (error) { console.error("Invalid access bootstrap.", error); return null; }
    }
    function pageRoot() { return document.querySelector("#mainContent [data-page-root]") || document.querySelector("template[data-page-body]")?.content || document; }
    function dependencies(root = pageRoot()) {
        const entities = new Set();
        root.querySelectorAll("[data-access-entities]").forEach(element =>
            (element.dataset.accessEntities || "").split(/[ ,]+/).filter(Boolean).forEach(name => entities.add(name.toLowerCase())));
        root.querySelectorAll("[data-document-permission]").forEach(element =>
            entities.add(element.dataset.documentPermission.split(".")[0].toLowerCase()));
        document.querySelectorAll(".modal.show[data-access-entities],.modal.show [data-access-entities]").forEach(element =>
            (element.dataset.accessEntities || "").split(/[ ,]+/).filter(Boolean).forEach(name => entities.add(name.toLowerCase())));
        return entities;
    }
    function can(entity, action) {
        const name = String(entity || "").toLowerCase();
        const key = String(action || "");
        if (!key || lockedEntities.has(name)) return false;
        const capability = "can" + key.charAt(0).toUpperCase() + key.slice(1);
        return state?.entities?.[name]?.capabilities?.[capability] === true;
    }
    function markSaved(editor) {
        if (!editor) return;
        for (const candidate of dirtyEditors)
            if (candidate === editor || editor.contains?.(candidate)) dirtyEditors.delete(candidate);
    }
    function editorFor(element) {
        return element.closest?.("[data-access-editor]") ||
            element.closest?.("form,[contenteditable='true']") || element;
    }
    function recordEdit(event) {
        const element = event.target;
        if (element.closest?.("[data-access-ignore-dirty],#accessLiveToken")) return;
        if (!element.matches?.("input:not([type=search]):not([readonly]):not([disabled]),textarea,select,[contenteditable='true']") && !element.isContentEditable) return;
        const editor = editorFor(element);
        if (editor) dirtyEditors.add(editor);
    }
    function activeEditors() {
        for (const editor of dirtyEditors) if (!editor.isConnected) dirtyEditors.delete(editor);
        return [...dirtyEditors].filter(editor => registrations.get(editor)?.isDirty?.() !== false);
    }
    function warn(message, revoked = false) {
        if (!banner) {
            banner = document.createElement("div");
            banner.id = "accessLiveBanner";
            banner.className = "access-live-banner";
            banner.setAttribute("role", "alert");
            banner.setAttribute("dir", "rtl");
            const text = document.createElement("span");
            const button = document.createElement("button");
            button.type = "button";
            banner.append(text, button);
            document.body.append(banner);
        }
        banner.firstElementChild.textContent = message;
        banner.lastElementChild.textContent = revoked ? "بازگشت به داشبورد" : "بارگذاری مجدد";
        banner.lastElementChild.onclick = () => revoked ? location.replace("/Dashboard/Index?accessRevoked=1") : location.reload();
    }
    function lock(editor) {
        if (lockedEditors.has(editor)) return;
        lockedEditors.add(editor);
        editor.dataset.accessLocked = "true";
        const custom = registrations.get(editor)?.lock;
        if (custom) { custom(); return; }
        editor.querySelectorAll("input,select,textarea,button:not([data-bs-dismiss]):not([data-access-cancel]),[contenteditable='true']").forEach(control => {
            if (control.isContentEditable) control.contentEditable = "false";
            else control.disabled = true;
        });
        if (editor.isContentEditable) editor.contentEditable = "false";
        if (editor.matches?.("input,select,textarea,button")) editor.disabled = true;
    }
    function relevantChanges(previous, latest) {
        return [...dependencies()].filter(entity => previous?.entities?.[entity]?.revision !== latest.entities?.[entity]?.revision);
    }
    async function readState() {
        const response = await fetch("/AccessLive/Sync", {
            method: "POST", credentials: "same-origin", cache: "no-store",
            headers: { RequestVerificationToken: token.value, "X-Requested-With": "XMLHttpRequest", "X-Current-Page": location.pathname + location.search }
        });
        if (response.status === 401) {
            location.assign(response.headers.get("X-Login-Url") || "/Account/Login");
            throw new Error("Session expired.");
        }
        if (!response.ok) throw new Error("Access synchronization failed: " + response.status);
        return response.json();
    }
    async function reconcile() {
        const previous = state;
        const version = pageVersion;
        let latest;
        try { latest = await readState(); }
        catch (error) {
            if (version !== pageVersion) return;
            console.error("Could not synchronize access.", error);
            const editors = activeEditors();
            if (editors.length) {
                dependencies().forEach(entity => lockedEntities.add(entity));
                editors.forEach(lock);
            }
            warn("بررسی دسترسی انجام نشد؛ برای ادامه صفحه را تازه‌سازی کنید.");
            return;
        }
        if (version !== pageVersion) return; // A newer page response already supplied its own access state.
        state = latest;
        const changed = relevantChanges(previous, latest);
        const rolesChanged = !!previous && JSON.stringify(previous.roles) !== JSON.stringify(latest.roles);
        if (rolesChanged) window.dispatchEvent(new CustomEvent("erp:roles-refreshed"));
        const allChanges = [...new Set([...Object.keys(previous?.entities || {}), ...Object.keys(latest.entities)])]
            .filter(entity => previous?.entities?.[entity]?.revision !== latest.entities[entity]?.revision);
        // Menu entries may depend on actions and scope breadth as well as View.
        if (allChanges.length) void window.erpMenu?.refresh?.();
        if (allChanges.length) window.dispatchEvent(new CustomEvent("erp:access-state", {
            detail: { previous, current: latest, entities: allChanges, affected: changed }
        }));
        if (!changed.length) return;
        const required = pageRoot().querySelector("[data-access-primary]")?.dataset.accessPrimary?.split(".") || [];
        const primary = required[0]?.toLowerCase();
        const action = required[1] || "View";
        const capability = "can" + action.charAt(0).toUpperCase() + action.slice(1);
        const revoked = primary && latest.entities[primary]?.capabilities?.[capability] !== true;
        const editors = activeEditors();
        if (!editors.length) {
            if (revoked && primary !== "dashboard") location.replace("/Dashboard/Index?accessRevoked=1");
            else location.reload();
            return;
        }
        changed.forEach(entity => lockedEntities.add(entity));
        editors.forEach(lock);
        warn(revoked ? "مجوز مشاهده لغو شده است؛ اطلاعات واردشده حفظ شده‌اند، اما ثبت متوقف است."
            : "دسترسی مرتبط تغییر کرده است؛ اطلاعات واردشده حفظ شده‌اند. برای ادامه صفحه را تازه‌سازی کنید.", !!revoked);
    }
    function refresh() {
        queued = true;
        if (pending) return pending;
        pending = (async () => { do { queued = false; await reconcile(); } while (queued); })()
            .finally(() => { pending = null; });
        return pending;
    }
    document.addEventListener("input", recordEdit, true);
    document.addEventListener("change", recordEdit, true);
    document.addEventListener("reset", event => markSaved(event.target), true);
    document.addEventListener("hidden.bs.modal", event => markSaved(event.target));
    document.addEventListener("erp:editor-saved", event => markSaved(event.detail?.editor));
    document.addEventListener("submit", event => {
        if (!event.target.closest?.("[data-access-locked='true']")) return;
        event.preventDefault(); event.stopImmediatePropagation();
    }, true);
    document.addEventListener("click", event => {
        if (event.target.closest?.("[data-bs-dismiss],[data-access-cancel]")) return;
        const permission = event.target.closest?.("[data-document-permission]")?.dataset.documentPermission;
        const blocked = permission && !can(...permission.split("."));
        if (!blocked && !event.target.closest?.("[data-access-locked='true']")) return;
        if (blocked || event.target.closest?.("button,a,[role=button],input,select,textarea,[contenteditable]")) {
            event.preventDefault(); event.stopImmediatePropagation();
        }
    }, true);
    const workspace = document.getElementById("mainContent");
    if (workspace) {
        let root = workspace.querySelector("[data-page-root]");
        new MutationObserver(() => {
            const next = workspace.querySelector("[data-page-root]");
            if (next === root) return;
            root = next;
            pageVersion++;
            dirtyEditors.clear(); lockedEditors.clear(); lockedEntities.clear();
            banner?.remove(); banner = null;
            state = bootstrap(next || document);
        }).observe(workspace, { childList: true });
    }
    window.AccessLive = Object.freeze({
        can, refresh, markSaved,
        isEditingLocked: () => lockedEditors.size > 0,
        registerEditor(editor, behavior) {
            registrations.set(editor, behavior);
            return { markDirty: () => dirtyEditors.add(editor), markSaved: () => markSaved(editor), dispose: () => {
                dirtyEditors.delete(editor); lockedEditors.delete(editor); registrations.delete(editor);
            } };
        }
    });
    window.addEventListener("erp:access-changed", () => { void refresh(); });
    window.addEventListener("erp:access-reconnected", () => { void refresh(); });
})();
