(() => {
    const root = document.getElementById("hrEmployeeWorkspace");
    if (!root) return;
    enableMomentumScrollScope(root);

    const runtimeSignal = window.PageRuntime?.current?.signal;
    let lifecycle;
    // Request-only state. Never write directory filters or selected records
    // into the browser URL; the server-rendered links remain fallback routes.
    let snapshotUrl = new URL(window.location.href);
    let operationPending = false;

    function isHrIndexUrl(url) {
        const form = root.querySelector("[data-hr-search-url]");
        if (!form || url.origin !== location.origin) return false;
        const normalize = path => path.toLowerCase().replace(/\/+$/, "").replace(/\/index$/, "");
        return normalize(url.pathname) === normalize(new URL(form.action, location.href).pathname);
    }
    runtimeSignal?.addEventListener("abort", () => lifecycle?.abort(), { once: true });

    function mountHr({ initial = false, catalogData = null, completedContract = false } = {}) {
    lifecycle = new AbortController();
    const pageSignal = lifecycle.signal;

    // Short page-size and sorting lists use native selects, without a search box.
    // Keep TomSelect for the other HR selectors.
    const hrSelectSelector = "select:not([data-hr-history-select]):not([data-hr-native-select])";
    const ownedSelects = new Set();

    function syncHrSelect(select) {
        select.tomselect?.sync();
    }

    function syncHrFormSelects(form) {
        form.querySelectorAll("select").forEach(syncHrSelect);
    }

    function enhanceHrSelects(container, signal = pageSignal) {
        if (typeof window.TomSelect !== "function") return;
        for (const select of container.querySelectorAll(hrSelectSelector)) {
            if (!container.contains(select) || select.tomselect || !select.getClientRects().length) continue;
            const empty = [...select.options].find(option => option.value === "");
            const candidateUrl = select.dataset.hrAccountCandidates;
            const candidateOptions = candidateUrl ? {
                valueField: "value", labelField: "text", preload: "focus",
                loadThrottle: 300,
                load: async (search, callback) => {
                    try {
                        const url = new URL(candidateUrl, location.href);
                        url.searchParams.set("search", search);
                        const response = await fetch(url.href, { credentials: "same-origin", cache: "no-store", signal });
                        if (!response.ok) throw new Error("Candidate lookup failed");
                        const rows = await response.json();
                        callback(rows.map(x => ({ value: x.id, text: [x.firstName, x.lastName, x.userName ? "(" + x.userName + ")" : ""].filter(Boolean).join(" ") })));
                    } catch { callback(); }
                },
                onType() { this.clearOptions(option => this.items.includes(option.value)); }
            } : {};
            const control = new window.TomSelect(select, {
                ...candidateOptions,
                create: false,
                maxItems: 1,
                allowEmptyOption: Boolean(empty && !select.required),
                placeholder: empty?.textContent.trim() || "جستجو و انتخاب",
                searchField: ["text"],
                sortField: [{ field: "$order" }],
                maxOptions: null,
                closeAfterSelect: true,
                plugins: ["dropdown_input"],
                render: {
                    no_results: () => '<div class="no-results">نتیجه‌ای یافت نشد.</div>'
                }
            });
            // The shared arrow belongs to the actual TomSelect control, not its wrapper.
            control.wrapper.classList.add("show-dropdown-arrow");
            ownedSelects.add(control);
            // Keep selection changes on the native select; search typing must
            // not mark unrelated forms dirty or trigger a directory submit.
            control.control_input?.setAttribute("placeholder", "جستجو...");
            control.control_input?.setAttribute("aria-label", select.labels?.[0]?.textContent.trim() || "جستجو و انتخاب");
            control.dropdown.addEventListener("input", event => event.stopPropagation(), { signal });
            control.dropdown.addEventListener("change", event => event.stopPropagation(), { signal });
        }
    }

    function bindSelectResets(container, signal = pageSignal) {
        for (const form of new Set([...container.querySelectorAll(hrSelectSelector)].map(select => select.form).filter(Boolean))) {
            form.addEventListener("reset", () => queueMicrotask(() => {
                if (!signal.aborted) syncHrFormSelects(form);
            }), { signal });
        }
    }
    bindSelectResets(root);
    for (const modal of root.querySelectorAll(".modal")) {
        modal.addEventListener("shown.bs.modal", () => enhanceHrSelects(modal), { signal: pageSignal });
        modal.addEventListener("hide.bs.modal", () => {
            modal.querySelectorAll("select").forEach(select => select.tomselect?.close());
        }, { signal: pageSignal });
    }
    root.addEventListener("shown.bs.tab", event => {
        const panelId = event.target.getAttribute("aria-controls");
        const pane = panelId && root.querySelector("#" + CSS.escape(panelId));
        if (pane) enhanceHrSelects(pane);
    }, { signal: pageSignal });
    root.addEventListener("hide.bs.tab", event => {
        const panelId = event.target.getAttribute("aria-controls");
        const pane = panelId && root.querySelector("#" + CSS.escape(panelId));
        pane?.querySelectorAll("select").forEach(select => select.tomselect?.close());
    }, { signal: pageSignal });
    function bindDetails(container, signal = pageSignal) {
        for (const details of container.querySelectorAll("details")) {
            details.addEventListener("toggle", () => {
                if (details.open) enhanceHrSelects(details, signal);
                else details.querySelectorAll("select").forEach(select => select.tomselect?.close());
            }, { signal });
        }
    }
    bindDetails(root);
    pageSignal?.addEventListener("abort", () => {
        for (const control of ownedSelects) {
            if (control.input.tomselect === control) control.destroy();
        }
        ownedSelects.clear();
    }, { once: true });
    enhanceHrSelects(root);
    root.addEventListener("hide.bs.modal", event => {
        if (operationPending && event.target.dataset.hrSaving === "true") event.preventDefault();
    }, { signal: pageSignal });
    root.addEventListener("click", async event => {
        const link = event.target.closest("#hrEmployeeDossier a[href], #hrCareer a[href]");
        if (!link || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || link.hasAttribute("download")) return;
        const url = new URL(link.href);
        const editor = url.searchParams.get("editor");
        if (!isHrIndexUrl(url) ||
            !(editor === "contracts" && url.searchParams.has("contractPage") || editor === "history" && url.searchParams.has("historyPage"))) return;
        event.preventDefault();
        if (operationPending) return;
        const modal = link.closest(".modal");
        if (editor === "contracts") {
            if (modal.querySelector(".modal-body")?.getAttribute("aria-busy") !== "true")
                void loadContractDossier(modal, url);
            return;
        }
        operationPending = true;
        modal.dataset.hrSaving = "true";
        link.setAttribute("aria-busy", "true");
        try {
            if (!await refreshHrFragments(url) && !runtimeSignal?.aborted)
                toastifyError("دریافت اطلاعات انجام نشد.");
        } finally {
            delete modal.dataset.hrSaving;
            link.removeAttribute("aria-busy");
            operationPending = false;
        }
    }, { signal: pageSignal });

    root.addEventListener("change", event => {
        const select = event.target.closest("#hrCareer [data-hr-history-select]");
        if (!select) return;
        // Reuse the standalone history pagination path without page navigation.
        const link = document.createElement("a");
        link.href = select.value;
        link.hidden = true;
        select.after(link);
        link.click();
        link.remove();
    }, { signal: pageSignal });

    // History is a read-only child dialog. Native modal dialogs use the top
    // layer and make the parent inert without hiding or reinitializing Bootstrap.
    root.addEventListener("click", event => {
        const link = event.target.closest("#hrEditEmployee.show .hr-employment-history-link a[href]");
        if (!link || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        const url = new URL(link.href);
        if (!isHrIndexUrl(url) || url.searchParams.get("editor") !== "history") return;
        event.preventDefault();
        if (operationPending || root.querySelector("#hrCareerOverlay")) return;
        openCareerHistory(link, url);
    }, { signal: pageSignal });

    function openCareerHistory(trigger, initialUrl) {
        const parent = trigger.closest("#hrEditEmployee");
        const endpoint = trigger.dataset.hrHistoryEndpoint;
        if (!parent || !parent.classList.contains("show") || !endpoint) return;
        const scope = new AbortController();
        const signal = scope.signal;
        const dialog = document.createElement("dialog");
        dialog.id = "hrCareerOverlay";
        dialog.className = "hr-employee-modal hr-career-overlay";
        dialog.dir = "rtl";
        dialog.setAttribute("aria-labelledby", "hrCareerOverlayTitle");
        dialog.innerHTML = `
            <div class="modal-content">
                <div class="modal-header">
                    <div class="hr-record-heading-content">
                        <h2 class="hr-heading modal-title mb-0" id="hrCareerOverlayTitle">سوابق شغلی</h2>
                        <strong class="hr-record-name" data-hr-history-name></strong>
                        <div class="hr-record-meta" data-hr-history-meta></div>
                    </div>
                    <button type="button" class="btn-close" data-hr-history-close aria-label="بستن" autofocus></button>
                </div>
                <div class="modal-body hr-history-body" data-hr-history-body></div>
                <div class="modal-footer">
                    <button type="button" class="hr-action" data-hr-history-close>بستن</button>
                </div>
            </div>`;
        dialog.querySelector("[data-hr-history-name]").textContent = parent.querySelector(".hr-record-name")?.textContent.trim() || "";
        dialog.querySelector("[data-hr-history-meta]").textContent = parent.querySelector(".hr-record-meta")?.textContent.trim() || "";
        const body = dialog.querySelector("[data-hr-history-body]");
        const avatarPath = parent.querySelector("[data-hr-avatar-fallback]")?.dataset.hrAvatarFallback || "/Img/User.png";
        const loadingImage = new URL("Loading.gif", new URL(avatarPath, location.href)).href;
        let pending = false;
        let requestedUrl = initialUrl;

        function dismiss(restoreFocus = true) {
            if (signal.aborted) return;
            scope.abort();
            if (dialog.open) dialog.close();
            dialog.remove();
            if (restoreFocus && trigger.isConnected && parent.classList.contains("show")) trigger.focus({ preventScroll: true });
        }

        function showLoading() {
            const status = document.createElement("div");
            status.className = "hr-career-overlay-status";
            status.setAttribute("role", "status");
            const image = document.createElement("img");
            image.src = loadingImage;
            image.alt = "";
            const message = document.createElement("span");
            message.textContent = "در حال دریافت اطلاعات...";
            status.append(image, message);
            (body.querySelector(".hr-history-scroll") || body).replaceChildren(status);
            body.setAttribute("aria-busy", "true");
        }

        async function loadHistory(url) {
            if (pending || signal.aborted) return;
            pending = true;
            requestedUrl = url;
            showLoading();
            try {
                const requestUrl = new URL(endpoint, location.href);
                requestUrl.search = url.search;
                requestUrl.searchParams.delete("editor");
                const html = await sendApiRequest({
                    url: requestUrl.href, method: "GET", responseType: "text",
                    headers: { Accept: "text/html" }, showLoading: false, showError: false, signal
                });
                if (typeof html !== "string") throw new Error("History request failed");
                const doc = new DOMParser().parseFromString(html, "text/html");
                const historyBody = doc.querySelector("#hrCareer .modal-body");
                if (!historyBody) throw new Error("History markup was not returned");
                if (signal.aborted) return;
                body.replaceChildren(...historyBody.childNodes);
                const scrollArea = body.querySelector(".hr-history-scroll");
                if (scrollArea) scrollArea.scrollTop = 0;
            } catch (error) {
                if (signal.aborted) return;
                const status = document.createElement("div");
                status.className = "hr-career-overlay-status";
                status.setAttribute("role", "alert");
                const message = document.createElement("span");
                message.textContent = "دریافت تاریخچه تغییرات انجام نشد.";
                const retry = document.createElement("button");
                retry.type = "button";
                retry.className = "hr-action";
                retry.setAttribute("data-hr-history-retry", "");
                retry.textContent = "تلاش مجدد";
                status.append(message, retry);
                (body.querySelector(".hr-history-scroll") || body).replaceChildren(status);
            } finally {
                pending = false;
                if (!signal.aborted) body.removeAttribute("aria-busy");
            }
        }

        dialog.addEventListener("change", event => {
            const select = event.target.closest("[data-hr-history-select]");
            if (!select) return;
            loadHistory(new URL(select.value, location.href));
        }, { signal });
        dialog.addEventListener("click", event => {
            if (event.target.closest("[data-hr-history-close]")) {
                dismiss();
                return;
            }
            if (event.target.closest("[data-hr-history-retry]")) {
                loadHistory(requestedUrl);
                return;
            }
            const link = event.target.closest("a[href]");
            if (!link || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            const url = new URL(link.href);
            if (!isHrIndexUrl(url) ||
                url.searchParams.get("employeeId") !== initialUrl.searchParams.get("employeeId")) return;
            const editor = url.searchParams.get("editor");
            if (editor !== "history") return;
            event.preventDefault();
            loadHistory(url);
        }, { signal });
        // Do not let Escape bubble to the underlying Bootstrap modal.
        dialog.addEventListener("keydown", event => {
            if (event.key !== "Escape") return;
            event.preventDefault();
            event.stopPropagation();
            dismiss();
        }, { signal });
        dialog.addEventListener("cancel", event => {
            event.preventDefault();
            dismiss();
        }, { signal });
        dialog.addEventListener("close", () => dismiss(), { signal });
        parent.addEventListener("hide.bs.modal", () => dismiss(false), { signal });
        pageSignal.addEventListener("abort", () => dismiss(false), { once: true, signal });

        // Keep the dialog inside the parent for Bootstrap's existing focus trap.
        parent.querySelector(".modal-content").append(dialog);
        dialog.showModal();
        loadHistory(initialUrl);
    }

    function restoreHrAvatar(avatar) {
        if (avatar.getAttribute("src") !== avatar.dataset.hrAvatarFallback)
            avatar.src = avatar.dataset.hrAvatarFallback;
    }

    function checkHrAvatars(container) {
        for (const avatar of container.querySelectorAll("[data-hr-avatar-fallback]"))
            if (avatar.complete && !avatar.naturalWidth) restoreHrAvatar(avatar);
    }

    root.addEventListener("error", event => {
        if (event.target.matches?.("img[data-hr-avatar-fallback]")) restoreHrAvatar(event.target);
    }, { capture: true, signal: pageSignal });
    checkHrAvatars(root);

    function updateAccountLinkButton(content) {
        const select = content.querySelector("[data-hr-account-candidates]");
        const submit = select?.form?.querySelector('button[type="submit"]');
        if (submit) submit.disabled = !select.value;
    }

    function setAccountMode(content, mode, signal = pageSignal) {
        const select = content.querySelector("[data-hr-account-candidates]");
        select?.tomselect?.close();
        for (const panel of content.querySelectorAll("[data-hr-account-mode]"))
            panel.hidden = panel.dataset.hrAccountMode !== mode;
        const notice = content.querySelector("[data-hr-account-empty-notice]");
        if (notice) notice.hidden = mode !== "empty";
        if (mode === "select") {
            enhanceHrSelects(content, signal);
            updateAccountLinkButton(content);
        }
    }

    function selectCreatedAccount(content, account) {
        if (!account?.id) throw new Error("Missing created account identifier.");
        const createForm = content.querySelector('[data-hr-account-mode="create"] form');
        createForm.reset();
        setAccountMode(content, "select");
        const select = content.querySelector("[data-hr-account-candidates]");
        const text = [account.firstName, account.lastName, account.userName ? "(" + account.userName + ")" : ""].filter(Boolean).join(" ");
        if (select.tomselect) {
            select.tomselect.addOption({ value: account.id, text });
            select.tomselect.setValue(account.id);
        } else {
            if (![...select.options].some(option => option.value === account.id))
                select.add(new Option(text, account.id));
            select.value = account.id;
        }
        updateAccountLinkButton(content);
    }

    async function refreshAccountPane(modal, data, result) {
        const employeeId = String(data.get("EmployeeId") || "").toLowerCase();
        const personalVersion = modal.querySelector('[data-hr-employee-form] input[name="RowVersion"]');
        // Update the previously loaded personal form only if its version was
        // the one actually used for this account mutation.
        if (result.rowVersion && personalVersion?.value === data.get("RowVersion")) {
            personalVersion.value = result.rowVersion;
            personalVersion.defaultValue = result.rowVersion;
        }
        const endpoint = root.querySelector("[data-hr-editor-url]")?.dataset.hrEditorUrl;
        if (!endpoint) return false;
        const url = new URL(endpoint, location.href);
        url.search = snapshotUrl.search;
        url.searchParams.set("employeeId", employeeId);
        url.searchParams.set("editor", "account");
        const html = await sendApiRequest({
            url: url.href, method: "GET", responseType: "text", showLoading: false, showError: false,
            headers: { Accept: "text/html" }, signal: pageSignal
        });
        if (pageSignal.aborted || !modal.isConnected || typeof html !== "string") return false;
        const fresh = new DOMParser().parseFromString(html, "text/html").querySelector("#hrEditEmployee");
        const source = fresh?.querySelector("#hrAccountPane");
        const pane = modal.querySelector("#hrAccountPane");
        if (fresh?.dataset.hrEmployeeId?.toLowerCase() !== employeeId || source?.dataset.hrLoaded !== "true" || !pane)
            return false;
        for (const select of pane.querySelectorAll("select")) {
            if (select.tomselect) {
                ownedSelects.delete(select.tomselect);
                select.tomselect.destroy();
            }
        }
        pane.replaceChildren(...source.childNodes);
        pane.dataset.hrLoaded = "true";
        bindLoadedEditorPane(pane, pageSignal);

        const photo = fresh.querySelector(".hr-employee-avatar")?.getAttribute("src");
        if (photo) {
            const headerAvatar = modal.querySelector(".hr-employee-avatar");
            if (headerAvatar) headerAvatar.setAttribute("src", photo);
            const row = [...root.querySelectorAll(".hr-personnel-card")].find(card =>
                [...card.querySelectorAll(".hr-personnel-actions a[href]")].some(link =>
                    new URL(link.href, location.href).searchParams.get("employeeId")?.toLowerCase() === employeeId));
            row?.querySelector(".hr-personnel-avatar")?.setAttribute("src", photo);
            checkHrAvatars(modal);
            if (row) checkHrAvatars(row);
        }
        bootstrap.Modal.getInstance(modal)?.handleUpdate();
        return true;
    }

    async function saveForm(event, form, contract = false) {
        event.preventDefault();
        const submitButton = form.querySelector('button[type="submit"]');
        if (operationPending || !submitButton || submitButton.disabled) return;
        const data = new FormData(form);
        const feedback = form.querySelector("[data-hr-save-feedback]");
        feedback.hidden = true;
        const modal = form.closest(".modal");
        const content = modal?.querySelector(".modal-content");
        const originalLabel = submitButton.innerHTML;
        const showError = message => {
            feedback.textContent = message;
            feedback.hidden = false;
            feedback.scrollIntoView({ block: "nearest" });
        };
        operationPending = true;
        submitButton.disabled = true;
        submitButton.textContent = "در حال ذخیره...";
        form.setAttribute("aria-busy", "true");
        if (modal) modal.dataset.hrSaving = "true";
        if (content) content.inert = true;
        let saved = false;
        let refreshed = false;
        try {
            const result = await sendApiRequest({
                url: form.action,
                method: "POST",
                data,
                successMsg: null,
                showLoading: false,
                showError: false,
                logError: false,
                onError: ({ response }) => {
                    if (runtimeSignal?.aborted) return;
                    const message = response?.data?.message;
                    showError(message || (response?.status === 403 ? "مجوز انجام این عملیات را ندارید."
                        : response?.status === 404 ? "پرونده یا قرارداد پیدا نشد."
                        : response?.status === 413 ? "حجم فایل از حد مجاز بیشتر است."
                        : "نتیجهٔ ذخیره مشخص نیست. وضعیت پرونده را بررسی کنید."));
                }
            });
            if (!result?.message || runtimeSignal?.aborted) return;
            saved = true;
            delete form.dataset.hrDirty;
            toastifySuccess(result.message);
            // Settings have no dependent content on this page.
            if (form.hasAttribute("data-hr-warning-form")) {
                const days = form.elements.namedItem("Days");
                days.defaultValue = days.value;
                refreshed = true;
                return;
            }
            const url = new URL(snapshotUrl);
            let createEmployee = false;
            let catalog = null;
            if (form.hasAttribute("data-hr-career-form")) {
                url.searchParams.set("employeeId", data.get("EmployeeId"));
                url.searchParams.set("editor", form.dataset.hrCareerTab || "employment");
                url.searchParams.delete("historyPage");
            } else if (contract) {
                url.searchParams.set("employeeId", data.get("EmployeeId"));
                url.searchParams.set("editor", "contracts");
            } else if (form.hasAttribute("data-hr-employee-form")) {
                const employeeId = data.get("Id") || result.employeeId;
                if (!employeeId) throw new Error("Missing saved personnel identifier.");
                createEmployee = !data.get("Id");
                url.searchParams.set("lastEmployeeId", employeeId);
                url.searchParams.set("employeeId", employeeId);
                url.searchParams.set("editor", "employee");
                url.searchParams.delete("contractPage");
            } else if (form.hasAttribute("data-hr-account-change")) {
                form.querySelectorAll('input[type="password"]').forEach(input => { input.value = ""; });
                if (data.get("Operation") === "Create") {
                    selectCreatedAccount(form.closest(".hr-account-content"), result.account);
                    refreshed = true;
                } else {
                    refreshed = await refreshAccountPane(modal, data, result);
                }
                if (!refreshed && !runtimeSignal?.aborted)
                    showError("عملیات ثبت شد؛ دریافت وضعیت تازه ناموفق بود. پرونده را دوباره باز کنید.");
                return;
            } else if (form.hasAttribute("data-hr-organization-form")) {
                catalog = { id: data.get("Id"), name: String(data.get("Name") || "").trim() };
            }
            if (modal?.dataset.hrLazyEditor === "true") url.searchParams.set("lazyEditor", "true");
            refreshed = await refreshHrFragments(url, { createEmployee, catalog, completedContract: contract });
            if (!refreshed && !runtimeSignal?.aborted)
                showError("ذخیره انجام شد. دریافت اطلاعات تازه ناموفق بود. برای جلوگیری از ثبت تکراری، ابتدا اطلاعات را دوباره بازخوانی کنید.");
        } catch (error) {
            if (!runtimeSignal?.aborted) showError(saved ? "ذخیره انجام شد، اما دریافت اطلاعات تازه ناموفق بود." : "نتیجهٔ ذخیره مشخص نیست. اطلاعات را بررسی کنید.");
        } finally {
            operationPending = false;
            if (modal) delete modal.dataset.hrSaving;
            if (content) content.inert = false;
            form.removeAttribute("aria-busy");
            if (submitButton.isConnected) {
                submitButton.innerHTML = originalLabel;
                submitButton.disabled = saved && (!refreshed || contract);
            }
        }
    }

    for (const form of root.querySelectorAll("[data-hr-organization-form]")) {
        const fields = form.elements;
        const editor = form.closest(".modal");
        const title = editor.querySelector(".modal-title");
        const positionSwitch = form.querySelector("[data-hr-position-switch]");
        const positionState = form.querySelector("[data-hr-position-state]");
        const setCatalogEnabled = enabled => {
            fields.namedItem("Enabled").value = String(enabled);
            if (!positionSwitch) return;
            positionSwitch.checked = enabled;
            positionState.textContent = enabled ? "فعال" : "غیرفعال";
            positionState.classList.toggle("text-success", enabled);
            positionState.classList.toggle("text-danger", !enabled);
        };
        positionSwitch?.addEventListener("change", () => setCatalogEnabled(positionSwitch.checked), { signal: pageSignal });
        const hydrateCatalog = data => {
            form.reset();
            fields.namedItem("Id").value = data.itemId || "";
            const codeDisplay = form.querySelector("[data-hr-code-display]");
            codeDisplay.textContent = data.itemId
                ? (data.code || "—")
                : "پس از ثبت به‌صورت خودکار تعیین می‌شود.";
            fields.namedItem("Name").value = data.name || "";
            const related = fields.namedItem("RelatedId");
            if (related) {
                for (const option of related.options) option.disabled = option.value === data.itemId;
                related.value = data.related || "";
                if (related.selectedIndex < 0) related.value = "";
            }
            setCatalogEnabled(data.enabled !== "false");
            syncHrFormSelects(form);
            fields.namedItem("Version").value = data.version || "";
            title.textContent = data.itemId ? title.dataset.editTitle : title.dataset.addTitle;
            form.querySelector("[data-hr-save-feedback]").hidden = true;
        };
        editor.addEventListener("show.bs.modal", event => hydrateCatalog(event.relatedTarget?.dataset || {}), { signal: pageSignal });
        if (catalogData && editor.classList.contains("show")) hydrateCatalog(catalogData);
        form.addEventListener("submit", event => { void saveForm(event, form); }, { signal: pageSignal });
    }
    root.querySelector("[data-hr-warning-form]")?.addEventListener("submit", event => {
        void saveForm(event, event.currentTarget);
    }, { signal: pageSignal });

    function bindEmployeeForms(container, signal = pageSignal) {
    for (const button of container.querySelectorAll(".hr-personnel-birth-date [data-hr-date-picker]")) {
        const input = root.querySelector("#" + CSS.escape(button.dataset.hrDatePicker));
        if (!input) continue;
        const error = input.parentElement.parentElement.querySelector(".hr-birth-date-error");
        button.addEventListener("click", () => {
            if (!input.disabled) input.focus();
        }, { signal: signal });
        input.addEventListener("input", () => {
            const value = toEnglishDigits(input.value);
            const digits = value.replace(/\D/g, "").slice(0, 8);
            const digitsBeforeCaret = value.slice(0, input.selectionStart).replace(/\D/g, "").length;
            const masked = [digits.slice(0, 4), digits.slice(4, 6), digits.slice(6)].filter(Boolean).join("/");
            if (input.value !== masked) {
                input.value = masked;
                let caret = 0;
                for (let count = 0; count < digitsBeforeCaret && caret < masked.length; caret++) {
                    if (masked[caret] !== "/") count++;
                }
                input.setSelectionRange(caret, caret);
            }
            input.setCustomValidity("");
            input.removeAttribute("aria-invalid");
            if (error) error.hidden = true;
        }, { signal: signal });
        input.addEventListener("change", () => {
            if (!input.value.trim()) return;
            const parts = /^(\d{4})\/(\d{2})\/(\d{2})$/.exec(toEnglishDigits(input.value));
            const valid = parts && (() => {
                const [year, month, day] = parts.slice(1).map(Number);
                if (year < 1 || month < 1 || month > 12 || day < 1 || day > 31) return false;
                const date = new persianDate([year, month, day]).toLeapYearMode("astronomical");
                return date.year() === year && date.month() === month && date.date() === day;
            })();
            const message = valid ? "" : "تاریخ شمسی معتبری با قالب سال/ماه/روز وارد کنید.";
            input.setCustomValidity(message);
            if (message) input.setAttribute("aria-invalid", "true");
            else input.removeAttribute("aria-invalid");
            if (error) {
                error.textContent = message;
                error.hidden = !message;
            }
        }, { signal: signal });
        input.form?.addEventListener("submit", event => {
            if (input.disabled || !input.value.trim()) return;
            input.dispatchEvent(new Event("change", { bubbles: true }));
            if (!input.checkValidity()) {
                event.preventDefault();
                input.reportValidity();
            }
        }, { signal: signal });
    }

    for (const content of container.querySelectorAll(".hr-account-content")) {
        const select = content.querySelector("[data-hr-account-candidates]");
        select?.addEventListener("change", () => updateAccountLinkButton(content), { signal });
        for (const button of content.querySelectorAll("[data-hr-account-mode-target]")) {
            button.addEventListener("click", () => {
                if (operationPending || signal.aborted) return;
                const mode = button.dataset.hrAccountModeTarget;
                const createForm = content.querySelector('[data-hr-account-mode="create"] form');
                if (mode === "create" || !createForm?.closest("[data-hr-account-mode]")?.hidden) {
                    createForm?.reset();
                    const feedback = createForm?.querySelector("[data-hr-save-feedback]");
                    if (feedback) feedback.hidden = true;
                }
                if (mode === "empty" && select) {
                    if (select.tomselect) select.tomselect.clear();
                    else select.value = "";
                    const feedback = select.form?.querySelector("[data-hr-save-feedback]");
                    if (feedback) feedback.hidden = true;
                }
                setAccountMode(content, mode, signal);
            }, { signal });
        }
        updateAccountLinkButton(content);
    }

    for (const form of container.querySelectorAll("[data-hr-account-change]")) {
        form.addEventListener("submit", async event => {
            event.preventDefault();
            if (operationPending || !form.reportValidity()) return;
            if (form.elements.namedItem("Operation").value === "Unlink") {
                const result = await Swal.fire({
                    icon: "warning", title: "قطع ارتباط حساب",
                    text: "حساب کاربری حذف یا غیرفعال نمی‌شود. ارتباط آن با این پرونده قطع شود؟",
                    showCancelButton: true, confirmButtonText: "قطع ارتباط", cancelButtonText: "انصراف"
                });
                if (!result.isConfirmed || signal.aborted) return;
            }
            await saveForm(event, form);
        }, { signal });
    }

    // A switch changes only the linked account state, so other tabs are left untouched.
    for (const form of container.querySelectorAll("[data-hr-account-form]")) {
        const toggle = form.querySelector("[data-hr-account-switch]");
        const state = form.querySelector("[data-hr-account-state]");
        const feedback = form.querySelector("[data-hr-save-feedback]");
        if (!toggle || !state) continue;
        let confirmed = toggle.checked;
        form.addEventListener("submit", event => event.preventDefault(), { signal: signal });
        toggle.addEventListener("change", async () => {
            const requested = toggle.checked;
            toggle.checked = confirmed;
            if (operationPending || toggle.disabled) return;
            operationPending = true;
            toggle.disabled = true;
            feedback.hidden = true;
            form.setAttribute("aria-busy", "true");
            const modal = form.closest(".modal");
            if (modal) modal.dataset.hrSaving = "true";
            try {
                const data = new FormData(form);
                data.set("Enabled", String(requested));
                const result = await sendApiRequest({
                    url: form.action, method: "POST", data, showLoading: false, showError: false,
                    successMsg: null, logError: false,
                    onError: ({ response }) => {
                        if (runtimeSignal?.aborted) return;
                        feedback.textContent = response?.data?.message || "تغییر وضعیت حساب تأیید نشد. دوباره بررسی کنید.";
                        feedback.hidden = false;
                    }
                });
                if (result?.message && !runtimeSignal?.aborted) {
                    confirmed = requested;
                    toggle.defaultChecked = confirmed;
                    state.textContent = confirmed ? "فعال" : "غیرفعال";
                    state.classList.toggle("text-success", confirmed);
                    state.classList.toggle("text-danger", !confirmed);
                    toastifySuccess(result.message);
                }
            } finally {
                toggle.checked = confirmed;
                toggle.disabled = false;
                form.removeAttribute("aria-busy");
                if (modal) delete modal.dataset.hrSaving;
                operationPending = false;
            }
        }, { signal: signal });
    }

    for (const form of container.querySelectorAll("[data-hr-employment-type-form]")) {
        const select = form.querySelector("[data-hr-type-select]");
        const custom = form.querySelector("[data-hr-type-custom]");
        if (!select || !custom) continue;
        const input = custom.querySelector("input");
        const syncType = () => {
            const adding = select.value === "__new__";
            custom.hidden = !adding;
            input.disabled = !adding;
            input.required = adding;
            select.name = adding ? "" : "EmploymentType";
        };
        select.addEventListener("change", syncType, { signal: signal });
        form.addEventListener("reset", () => queueMicrotask(syncType), { signal: signal });
        syncType();
    }

    // Check the current editor, including panes loaded after this form.
    for (const form of container.querySelectorAll("#hrEditEmployee [data-hr-employee-form], #hrEditEmployee [data-hr-career-form]")) {
        const markDirty = () => { form.dataset.hrDirty = "true"; };
        form.addEventListener("input", markDirty, { signal });
        form.addEventListener("change", markDirty, { signal });
        form.addEventListener("submit", event => {
            const editor = form.closest("#hrEditEmployee");
            if ([...editor.querySelectorAll("[data-hr-employee-form], [data-hr-career-form]")].some(other => other !== form && other.dataset.hrDirty === "true")) {
                event.preventDefault();
                const feedback = form.querySelector("[data-hr-save-feedback]");
                feedback.textContent = "در بخش دیگری تغییرات ذخیره‌نشده دارید. ابتدا آن تغییرات را ذخیره کنید یا فرم را دوباره باز کنید.";
                feedback.hidden = false;
                feedback.scrollIntoView({ block: "nearest" });
            }
        }, { signal });
        form.addEventListener("reset", () => { delete form.dataset.hrDirty; }, { signal });
    }
    for (const form of container.querySelectorAll("[data-hr-employee-form], [data-hr-career-form]")) {
        const editor = form.closest(".modal");
        editor.addEventListener("hidden.bs.modal", () => {
            form.querySelectorAll(".sdate").forEach(input => $(input).data("myPersianDatepicker")?.hide());
        }, { signal: signal });
        signal?.addEventListener("abort", () => disposeDateTimePickers(form), { once: true });
        form.addEventListener("submit", event => {
            if (!event.defaultPrevented) void saveForm(event, form);
        }, { signal: signal });
    }

    container.querySelectorAll(".hr-education-uploader").forEach(uploader => {
        const input = uploader.querySelector(".hr-education-file");
        const fileList = uploader.querySelector(".hr-education-file-list");
        const error = uploader.querySelector(".hr-education-file-error");
        const acceptedTypes = new Set(["application/pdf", "image/jpeg", "image/png"]);

        const renderFile = file => {
            fileList.replaceChildren();
            if (!file) return;
            const row = document.createElement("div");
            row.className = "hr-education-file-row";
            const icon = document.createElement("i");
            icon.className = file.type === "application/pdf" ? "fa fa-file-pdf" : "fa fa-file-image";
            icon.setAttribute("aria-hidden", "true");
            const name = document.createElement("span");
            name.className = "hr-education-file-name";
            name.textContent = file.name;
            const size = document.createElement("span");
            size.className = "hr-education-file-size";
            size.textContent = `${(file.size / (1024 * 1024)).toFixed(2)} مگابایت`;
            const remove = document.createElement("button");
            remove.type = "button";
            remove.className = "hr-education-file-remove crm-mobile-density-exempt";
            remove.setAttribute("aria-label", "حذف فایل انتخاب‌شده");
            const removeIcon = document.createElement("i");
            removeIcon.className = "fa fa-times";
            removeIcon.setAttribute("aria-hidden", "true");
            remove.append(removeIcon);
            remove.addEventListener("click", () => {
                input.value = "";
                fileList.replaceChildren();
                error.hidden = true;
            }, { signal: signal });
            row.append(icon, name, size, remove);
            fileList.append(row);
        };

        const acceptFiles = files => {
            error.hidden = true;
            const file = files?.[0];
            if (!file) return;
            if (!acceptedTypes.has(file.type) || file.size > Number(input.dataset.maxSize)) {
                input.value = "";
                fileList.replaceChildren();
                error.textContent = !acceptedTypes.has(file.type)
                    ? "فقط فایل PDF یا تصویر JPG و PNG قابل انتخاب است."
                    : "حجم فایل باید حداکثر ۵ مگابایت باشد.";
                error.hidden = false;
                return;
            }
            if (files.length > 1) {
                error.textContent = "فقط یک مدرک تحصیلی انتخاب کنید.";
                error.hidden = false;
            }
            renderFile(file);
        };

        input.addEventListener("change", () => acceptFiles(input.files), { signal: signal });
        for (const eventName of ["dragover", "drop"]) {
            uploader.addEventListener(eventName, event => {
                event.preventDefault();
                if (eventName === "dragover") uploader.classList.add("dragover");
            }, { signal: signal });
        }
        for (const eventName of ["dragleave", "drop"]) {
            uploader.addEventListener(eventName, () => uploader.classList.remove("dragover"), { signal: signal });
        }
        uploader.addEventListener("drop", event => {
            if (input.matches(":disabled") || !event.dataTransfer.files.length) return;
            const files = new DataTransfer();
            files.items.add(event.dataTransfer.files[0]);
            input.files = files.files;
            acceptFiles(event.dataTransfer.files);
        }, { signal: signal });
    });


    }
    bindEmployeeForms(root);

    function bindLoadedEditorPane(container, signal) {
        bindSelectResets(container, signal);
        bindDetails(container, signal);
        bindEmployeeForms(container, signal);
        enhanceHrSelects(container, signal);
        checkHrAvatars(container);
        if (typeof dateTimePicker === "function") dateTimePicker(container);
    }

    let editorOpening = false;
    let contractBinding;
    const editorTabs = {
        hrPersonalPane: "employee", hrEmploymentPane: "employment",
        hrAssignmentPane: "organization", hrAccountPane: "account"
    };

    function showEditorStatus(target, retry = null) {
        const status = document.createElement("div");
        status.className = "hr-editor-loading";
        status.setAttribute("role", retry ? "alert" : "status");
        if (!retry) {
            const image = document.createElement("img");
            image.src = root.querySelector("[data-hr-loading-url]").dataset.hrLoadingUrl;
            image.alt = "";
            status.append(image);
        }
        const label = document.createElement("span");
        label.textContent = retry ? "دریافت اطلاعات انجام نشد." : "در حال دریافت اطلاعات...";
        status.append(label);
        if (retry) {
            const button = document.createElement("button");
            button.type = "button";
            button.className = "hr-action";
            button.textContent = "تلاش مجدد";
            button.addEventListener("click", retry, { once: true });
            status.append(button);
        }
        target.replaceChildren(status);
    }

    function wireLazyEditor(modal, url, trigger = null) {
        const session = new AbortController();
        const signal = AbortSignal.any([pageSignal, session.signal]);
        const pending = new Set();
        const endpoint = root.querySelector("[data-hr-editor-url]").dataset.hrEditorUrl;
        const cleanControls = () => {
            disposeDateTimePickers(modal);
            for (const select of modal.querySelectorAll("select")) {
                const control = select.tomselect;
                if (control) {
                    ownedSelects.delete(control);
                    control.destroy();
                }
            }
        };
        signal.addEventListener("abort", cleanControls, { once: true });
        modal.addEventListener("hide.bs.modal", () => {
            if (modal.dataset.hrSaving !== "true") session.abort();
        }, { signal: pageSignal });
        modal.addEventListener("hidden.bs.modal", () => {
            editorOpening = false;
            session.abort();
            bootstrap.Modal.getInstance(modal)?.dispose();
            modal.remove();
            const returnTarget = trigger?.isConnected ? trigger : [...root.querySelectorAll(".hr-personnel-actions a[href]")].find(link => {
                const params = new URL(link.href, location.href).searchParams;
                return params.get("employeeId") === url.searchParams.get("employeeId") && params.get("editor") === "employee";
            });
            returnTarget?.focus({ preventScroll: true });
        }, { once: true, signal: pageSignal });
        modal.addEventListener("shown.bs.modal", () => {
            editorOpening = false;
            enhanceHrSelects(modal, signal);
        }, { signal });

        async function load(tab, pane = null) {
            if (signal.aborted || pending.has(tab) || pane?.dataset.hrLoaded === "true") return;
            pending.add(tab);
            let target = pane || modal.querySelector(".modal-body");
            showEditorStatus(target);
            target.setAttribute("aria-busy", "true");
            try {
                const requestUrl = new URL(endpoint, location.href);
                requestUrl.search = url.search;
                requestUrl.searchParams.set("editor", tab);
                const html = await sendApiRequest({
                    url: requestUrl.href, responseType: "text", showLoading: false, showError: false,
                    headers: { Accept: "text/html" }, signal
                });
                if (signal.aborted || !modal.isConnected) return;
                const fresh = typeof html === "string" && new DOMParser().parseFromString(html, "text/html").querySelector("#hrEditEmployee");
                if (!fresh || fresh.dataset.hrEmployeeId?.toLowerCase() !== url.searchParams.get("employeeId")?.toLowerCase())
                    throw new Error("Missing employee editor.");
                if (pane) {
                    const source = fresh.querySelector("#" + CSS.escape(pane.id));
                    if (source?.dataset.hrLoaded !== "true") throw new Error("Missing employee tab.");
                    pane.replaceChildren(...source.childNodes);
                    bindLoadedEditorPane(pane, signal);
                    pane.dataset.hrLoaded = "true";
                } else {
                    const content = fresh.querySelector(".modal-content");
                    if (!content) throw new Error("Missing employee editor content.");
                    const hadFocus = modal.contains(document.activeElement);
                    modal.querySelector(".modal-content").replaceWith(content);
                    target = modal.querySelector(".modal-body");
                    if (hadFocus && !modal.contains(document.activeElement)) modal.focus({ preventScroll: true });
                    modal.dataset.hrEmployeeId = fresh.dataset.hrEmployeeId;
                    modal.dataset.hrLazyEditor = "true";
                    snapshotUrl = new URL(url.href);
                    snapshotUrl.searchParams.set("lazyEditor", "true");
                    bindLoadedEditorPane(modal, signal);
                }
                bootstrap.Modal.getInstance(modal)?.handleUpdate();
            } catch (error) {
                if (!signal.aborted) showEditorStatus(target, () => void load(tab, pane));
            } finally {
                pending.delete(tab);
                target.removeAttribute("aria-busy");
            }
        }
        modal.addEventListener("shown.bs.tab", event => {
            const id = event.target.getAttribute("aria-controls");
            if (!editorTabs[id]) return;
            const pane = modal.querySelector("#" + CSS.escape(id));
            if (pane) void load(editorTabs[id], pane);
        }, { signal });
        return () => load("employee");
    }

    function openLazyEmployeeEditor(url, trigger) {
        if (editorOpening) return;
        editorOpening = true;
        const old = root.querySelector("#hrEditEmployee");
        if (old) {
            disposeDateTimePickers(old);
            for (const select of old.querySelectorAll("select")) {
                if (select.tomselect) {
                    ownedSelects.delete(select.tomselect);
                    select.tomselect.destroy();
                }
            }
            bootstrap.Modal.getInstance(old)?.dispose();
            old.remove();
        }
        const modal = document.createElement("div");
        modal.id = "hrEditEmployee";
        modal.className = "modal fade hr-employee-modal";
        modal.tabIndex = -1;
        modal.dir = "rtl";
        modal.setAttribute("aria-hidden", "true");
        modal.setAttribute("aria-labelledby", "hrEditEmployee_title");
        modal.innerHTML = '<div class="modal-dialog modal-lg modal-dialog-centered modal-dialog-scrollable"><div class="modal-content"><div class="modal-header"><h2 class="modal-title hr-heading mb-0" id="hrEditEmployee_title"></h2><button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="بستن"></button></div><div class="modal-body"></div></div></div>';
        modal.querySelector("h2").textContent = trigger.closest(".hr-personnel-card")?.querySelector(".hr-personnel-name")?.textContent.trim() || "پرونده پرسنلی";
        root.append(modal);
        const load = wireLazyEditor(modal, url, trigger);
        bootstrap.Modal.getOrCreateInstance(modal).show(trigger);
        void load();
    }

    function removeContractDialog(modal) {
        if (!modal) return;
        disposeDateTimePickers(modal);
        for (const select of modal.querySelectorAll("select")) {
            if (select.tomselect) {
                ownedSelects.delete(select.tomselect);
                select.tomselect.destroy();
            }
        }
        bootstrap.Modal.getInstance(modal)?.dispose();
        modal.remove();
    }

    function rebindContractDialogs(initial = false, completedContract = false) {
        contractBinding?.abort();
        contractBinding = new AbortController();
        const signal = AbortSignal.any([pageSignal, contractBinding.signal]);
        bindContractDialogs(initial, completedContract, signal);
    }

    async function loadContractDossier(modal, url) {
        const target = modal.querySelector(".modal-body");
        if (!target || target.getAttribute("aria-busy") === "true") return;
        const request = new AbortController();
        const signal = AbortSignal.any([pageSignal, request.signal]);
        modal.addEventListener("hide.bs.modal", () => request.abort(), { once: true, signal });
        target.setAttribute("aria-busy", "true");
        showEditorStatus(target);
        try {
            const endpoint = root.querySelector("[data-hr-contract-url]").dataset.hrContractUrl;
            const requestUrl = new URL(endpoint, location.href);
            requestUrl.search = url.search;
            const html = await sendApiRequest({
                url: requestUrl.href, responseType: "text", showLoading: false, showError: false,
                headers: { Accept: "text/html" }, signal
            });
            if (signal.aborted || !modal.isConnected) return;
            const doc = typeof html === "string" && new DOMParser().parseFromString(html, "text/html");
            const fresh = doc && doc.querySelector("#hrEmployeeDossier");
            const content = fresh?.querySelector(".modal-content");
            if (!content || fresh.dataset.hrEmployeeId?.toLowerCase() !== url.searchParams.get("employeeId")?.toLowerCase())
                throw new Error("Missing contract dossier.");
            contractBinding?.abort();
            removeContractDialog(root.querySelector("#hrContractEditor"));
            const hadFocus = modal.contains(document.activeElement);
            modal.querySelector(".modal-content").replaceWith(content);
            modal.dataset.hrEmployeeId = fresh.dataset.hrEmployeeId;
            modal.dataset.hrRequestedEditor = "contracts";
            delete modal.dataset.initialized;
            const editor = doc.querySelector("#hrContractEditor");
            if (editor) {
                root.append(editor);
                if (typeof dateTimePicker === "function") dateTimePicker(editor);
                checkHrAvatars(editor);
            }
            snapshotUrl = new URL(url.href);
            snapshotUrl.searchParams.delete("lazyEditor");
            rebindContractDialogs();
            if (editor) {
                const editorSignal = AbortSignal.any([pageSignal, contractBinding.signal]);
                bindSelectResets(editor, editorSignal);
                editor.addEventListener("shown.bs.modal", () => enhanceHrSelects(editor, editorSignal), { signal: editorSignal });
                editor.addEventListener("hide.bs.modal", () => {
                    editor.querySelectorAll("select").forEach(select => select.tomselect?.close());
                }, { signal: editorSignal });
            }
            checkHrAvatars(modal);
            if (hadFocus && !modal.contains(document.activeElement)) modal.focus({ preventScroll: true });
            bootstrap.Modal.getInstance(modal)?.handleUpdate();
        } catch (error) {
            if (!signal.aborted) showEditorStatus(target, () => void loadContractDossier(modal, url));
        } finally {
            target.removeAttribute("aria-busy");
            request.abort();
        }
    }

    function openLazyContractDossier(url, trigger) {
        if (editorOpening) return;
        editorOpening = true;
        contractBinding?.abort();
        removeContractDialog(root.querySelector("#hrContractEditor"));
        removeContractDialog(root.querySelector("#hrEmployeeDossier"));
        const modal = document.createElement("div");
        modal.id = "hrEmployeeDossier";
        modal.className = "modal fade hr-employee-modal";
        modal.tabIndex = -1;
        modal.dir = "rtl";
        modal.setAttribute("aria-hidden", "true");
        modal.setAttribute("aria-labelledby", "hrEmployeeDossierTitle");
        modal.innerHTML = '<div class="modal-dialog modal-xl modal-dialog-centered modal-dialog-scrollable"><div class="modal-content"><div class="modal-header"><h2 class="modal-title hr-heading mb-0" id="hrEmployeeDossierTitle"></h2><button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="بستن"></button></div><div class="modal-body"></div></div></div>';
        modal.querySelector("h2").textContent = trigger.closest(".hr-personnel-card")?.querySelector(".hr-personnel-name")?.textContent.trim() || "قراردادهای پرسنلی";
        modal.addEventListener("shown.bs.modal", () => { editorOpening = false; }, { once: true, signal: pageSignal });
        modal.addEventListener("hidden.bs.modal", () => {
            editorOpening = false;
            if (!modal.querySelector(".modal-body")?.querySelector("[data-hr-dossier-editor]") && trigger.isConnected)
                trigger.focus({ preventScroll: true });
        }, { signal: pageSignal });
        root.append(modal);
        bootstrap.Modal.getOrCreateInstance(modal).show(trigger);
        void loadContractDossier(modal, url);
    }

    const mountedLazyEditor = root.querySelector('#hrEditEmployee[data-hr-lazy-editor="true"]');
    if (mountedLazyEditor) {
        const url = new URL(snapshotUrl);
        url.searchParams.set("employeeId", mountedLazyEditor.dataset.hrEmployeeId);
        wireLazyEditor(mountedLazyEditor, url);
    }

    const searchInput = root.querySelector("#hrSearch");
    const searchForm = searchInput?.form;
    const searchClear = root.querySelector(".hr-search-clear");
    if (searchForm && searchInput && searchClear && !searchInput.disabled && searchForm.dataset.hrSearchUrl) {
        const searchDelay = 300;
        const list = root.querySelector(".hr-directory-scroll");
        const filterInput = searchForm.elements.namedItem("filter");
        const pageSizeInput = searchForm.elements.namedItem("pageSize");
        const sortInput = searchForm.elements.namedItem("sort");
        const readState = (page = 1, filter = filterInput.value) => ({
            search: searchInput.value.trim(), filter,
            pageSize: pageSizeInput.value, sort: sortInput.value, page: String(page)
        });
        let applied = readState(list.dataset.hrPage || 1);
        let requestedFilter = applied.filter;
        let searchTimer;
        let searchRequest;
        let composing = false;

        function rememberState(url, state) {
            for (const [key, value] of Object.entries(state)) url.searchParams.set(key, value);
            return url;
        }

        // Preserve the actual server page (including a clamped page) for
        // modal operations and post-save refreshes.
        rememberState(snapshotUrl, applied);

        function cancelSearch() {
            clearTimeout(searchTimer);
            searchTimer = undefined;
            searchRequest?.abort();
            searchRequest = undefined;
            list.removeAttribute("aria-busy");
        }

        function scheduleSearch() {
            cancelSearch();
            searchClear.hidden = !searchInput.value;
            if (composing || searchInput.value.trim() === applied.search && requestedFilter === applied.filter) return;
            searchTimer = setTimeout(() => {
                searchTimer = undefined;
                if (pageSignal.aborted || !searchForm.isConnected || composing) return;
                void searchDirectory();
            }, searchDelay);
        }

        async function searchDirectory(page = 1) {
            cancelSearch();
            if (pageSignal.aborted || !searchForm.isConnected || composing ||
                operationPending || editorOpening || root.querySelector(".modal.show")) return;
            const state = readState(page, requestedFilter);
            // Any changed search/filter/sort/page-size starts on page one.
            if (["search", "filter", "pageSize", "sort"].some(key => state[key] !== applied[key])) state.page = "1";
            const url = rememberState(new URL(searchForm.action, location.href), state);
            const endpoint = new URL(searchForm.dataset.hrSearchUrl, location.href);
            endpoint.search = url.search;
            const request = new AbortController();
            searchRequest = request;
            list.setAttribute("aria-busy", "true");
            try {
                const html = await sendApiRequest({
                    url: endpoint.href, responseType: "text", showLoading: false, showError: false,
                    successMsg: null, signal: request.signal
                });
                if (request.signal.aborted || pageSignal.aborted || searchRequest !== request ||
                    !searchForm.isConnected || searchInput.value.trim() !== state.search) return;
                if (typeof html !== "string") throw new Error("Missing personnel search response.");
                const packet = new DOMParser().parseFromString(html, "text/html").querySelector("[data-hr-directory-search-response]");
                const stats = root.querySelector(".hr-statistics-panel");
                const result = root.querySelector(".hr-directory-result");
                const footer = root.querySelector(".hr-directory-paging");
                const nextStats = packet?.querySelector(".hr-statistics-panel");
                const nextResult = packet?.querySelector(".hr-directory-result");
                const nextList = packet?.querySelector(".hr-directory-scroll");
                const nextFooter = packet?.querySelector(".hr-directory-paging");
                if (!stats || !result || !footer || !nextStats || !nextResult || !nextList || !nextFooter)
                    throw new Error("Invalid personnel search response.");
                stats.replaceWith(nextStats);
                result.replaceWith(nextResult);
                list.replaceChildren(...nextList.childNodes);
                list.scrollTop = 0;
                checkHrAvatars(list);
                footer.replaceWith(nextFooter);
                state.page = nextList.dataset.hrPage || state.page;
                list.dataset.hrPage = state.page;
                filterInput.value = state.filter;
                applied = state;
                requestedFilter = state.filter;
                snapshotUrl = rememberState(url, state);
                // The input stays mounted; never move focus to the workspace.
            } catch (error) {
                if (!request.signal.aborted && !pageSignal.aborted) {
                    requestedFilter = applied.filter;
                    pageSizeInput.value = applied.pageSize;
                    sortInput.value = applied.sort;
                    console.error("Personnel search failed.", error);
                    toastifyError("جستجوی پرسنل انجام نشد. دوباره تلاش کنید.");
                }
            } finally {
                if (searchRequest === request) {
                    searchRequest = undefined;
                    list.removeAttribute("aria-busy");
                }
            }
        }

        searchForm.addEventListener("submit", event => {
            event.preventDefault();
            if (event.submitter?.classList.contains("hr-search-submit")) searchInput.focus({ preventScroll: true });
            void searchDirectory();
        }, { signal: pageSignal });

        // All normal list controls use the same local request pipeline.
        // Leave modifier-clicks and unrelated navigation links untouched.
        root.addEventListener("click", async event => {
            const link = event.target.closest(".hr-statistics-total[href], .hr-statistics-sub[href], .hr-statistics-arrow[href], .hr-directory-clear-filter[href], .hr-directory-paging a[href], .hr-personnel-actions a[href]");
            if (!link || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            const url = new URL(link.href, location.href);
            if (!isHrIndexUrl(url)) return;
            event.preventDefault();
            if (operationPending || editorOpening || root.querySelector(".modal.show")) return;
            if (link.closest(".hr-personnel-actions")) {
                const employeeId = url.searchParams.get("employeeId");
                const editor = url.searchParams.get("editor");
                if (!employeeId || !["employee", "contracts"].includes(editor)) return;
                cancelSearch();
                rememberState(url, applied);
                if (editor === "employee") openLazyEmployeeEditor(url, link);
                else openLazyContractDossier(url, link);
                return;
            }
            if (link.closest(".hr-directory-paging")) {
                void searchDirectory(Number(url.searchParams.get("page")) || 1);
            } else {
                requestedFilter = url.searchParams.get("filter") || "All";
                void searchDirectory();
            }
        }, { signal: pageSignal });

        pageSignal.addEventListener("abort", cancelSearch, { once: true });
        root.addEventListener("show.bs.modal", cancelSearch, { signal: pageSignal });
        searchInput.addEventListener("compositionstart", () => {
            composing = true;
            cancelSearch();
        }, { signal: pageSignal });
        searchInput.addEventListener("compositionend", () => {
            composing = false;
            scheduleSearch();
        }, { signal: pageSignal });
        searchInput.addEventListener("input", event => {
            if (!event.isComposing) scheduleSearch();
        }, { signal: pageSignal });
        searchInput.addEventListener("search", scheduleSearch, { signal: pageSignal });
        searchInput.addEventListener("keydown", event => {
            if (event.key !== "Enter" || event.isComposing || composing || event.repeat) return;
            event.preventDefault();
            searchForm.requestSubmit();
        }, { signal: pageSignal });
        searchClear.addEventListener("click", () => {
            cancelSearch();
            searchInput.value = "";
            searchClear.hidden = true;
            searchInput.focus({ preventScroll: true });
            if (applied.search !== "" || requestedFilter !== applied.filter) searchForm.requestSubmit();
        }, { signal: pageSignal });
    }

    function bindContractDialogs(initial, completedContract, pageSignal) {
    const dossier = root.querySelector("#hrEmployeeDossier");
    if (dossier && !dossier.dataset.initialized) {
        dossier.dataset.initialized = "true";
        const signal = pageSignal;
        const dossierModal = bootstrap.Modal.getOrCreateInstance(dossier);
        const canRestore = () => root.isConnected && !signal?.aborted &&
            !root.closest('[aria-busy="true"]');
        let ready = dossier.classList.contains("show");
        dossier.addEventListener("shown.bs.modal", () => { ready = true; }, { signal });
        dossier.addEventListener("hide.bs.modal", () => { ready = false; }, { signal });
        dossier.addEventListener("click", event => {
            const trigger = event.target.closest("[data-hr-dossier-editor]");
            if (!ready || !trigger || !dossier.contains(trigger)) return;
            const editor = root.querySelector("#" + trigger.dataset.hrDossierEditor);
            if (!editor) return;
            const editorModal = bootstrap.Modal.getOrCreateInstance(editor);
            ready = false;
            // Bootstrap supports one visible modal at a time. Wait for its backdrop
            // and focus trap to be released before opening the next modal.
            dossier.addEventListener("hidden.bs.modal", () => {
                if (!canRestore()) return;
                editor.addEventListener("hidden.bs.modal", () => {
                    if (canRestore()) dossierModal.show();
                }, { once: true, signal });
                editorModal.show(trigger);
            }, { once: true, signal });
            dossierModal.hide();
        }, { signal });
        // The selected record is resolved and authorized by the server, including
        // after contract pagination and the existing post/redirect/get workflow.
        const requestedEditor = dossier.dataset.hrRequestedEditor;
        const employeeEditor = root.querySelector("#hrCareer") || (["employee", "employment", "organization", "career", "account"].includes(requestedEditor)
            ? root.querySelector("#hrEditEmployee")
            : null);
        if (initial && employeeEditor) {
            bootstrap.Modal.getOrCreateInstance(employeeEditor).show();
        } else if (initial && requestedEditor === "contracts") {
            dossierModal.show();
        }
        if (!initial && root.querySelector("#hrContractEditor.show")) {
            root.querySelector("#hrContractEditor").addEventListener("hidden.bs.modal", () => {
                if (canRestore()) dossierModal.show();
            }, { once: true, signal });
        }
    }

    const modal = root.querySelector("#hrContractEditor");
    if (!modal || modal.dataset.initialized) return;
    modal.dataset.initialized = "true";
    const form = modal.querySelector("#hrContractForm");
    const terms = modal.querySelector("#hrContractTerms");
    const resolution = modal.querySelector("#hrContractResolution");
    const termination = modal.querySelector("#hrTerminationField");
    const note = modal.querySelector("#hrContractOperationNote");
    const submit = modal.querySelector("#hrContractSubmit");
    const dateError = modal.querySelector("#hrContractDateError");
    const endRequired = modal.querySelector("#hrContractEndRequired");
    const endEditor = modal.querySelector("#hrContractEndEditor");
    const endDisplay = modal.querySelector("#hrContractEndDisplay");
    const dateInputs = [...modal.querySelectorAll("input.sdate")];
    const field = name => form.elements.namedItem(name);
    const startInput = field("StartDateText");
    const endInput = field("EndDateText");
    const endPickerButton = modal.querySelector('[data-hr-date-picker="hrContractEnd"]');
    const captions = { 1: "افزودن قرارداد", 2: "ویرایش قرارداد", 3: "تمدید قرارداد", 4: "تأیید قرارداد", 5: "لغو پیش‌نویس", 6: "فسخ قرارداد" };

    function parseDate(value) {
        const parts = /^(\d{4})\/(\d{2})\/(\d{2})$/.exec(toEnglishDigits(value.trim()));
        if (!parts) return null;
        const [year, month, day] = parts.slice(1).map(Number);
        if (year < 1 || month < 1 || month > 12 || day < 1 || day > 31) return null;
        const date = new persianDate([year, month, day]).toLeapYearMode("astronomical");
        return date.year() === year && date.month() === month && date.date() === day
            ? date.valueOf()
            : null;
    }

    function showDateError(input, message) {
        dateError.textContent = message;
        dateError.hidden = !message;
        dateInputs.forEach(dateInput => {
            const invalid = dateInput === input;
            dateInput.setCustomValidity(invalid ? message : "");
            if (invalid) dateInput.setAttribute("aria-invalid", "true");
            else dateInput.removeAttribute("aria-invalid");
        });
        return input;
    }

    function validateDates() {
        const dates = new Map();
        for (const input of dateInputs) {
            if (input.matches(":disabled") || !input.value) continue;
            const date = parseDate(input.value);
            if (date === null) return showDateError(input, "تاریخ شمسی معتبری با قالب سال/ماه/روز وارد کنید.");
            dates.set(input, date);
        }
        const end = field("EndDateText");
        const startDate = dates.get(field("StartDateText"));
        const endDate = dates.get(end);
        if (startDate !== undefined && endDate !== undefined && endDate < startDate) {
            return showDateError(end, "«تا تاریخ» نمی‌تواند قبل از «از تاریخ» باشد.");
        }
        return showDateError(null, "");
    }

    function updateEndDate() {
        const fixed = field("Term").value === "1";
        endInput.disabled = terms.disabled || !fixed;
        endInput.required = !endInput.disabled;
        endRequired.hidden = !endInput.required;
        endPickerButton.disabled = endInput.disabled;
        endEditor.hidden = !fixed;
        endDisplay.hidden = fixed;
        if (!fixed) endInput.value = "";
    }

    function openDatePicker(input) {
        if (input.matches(":disabled")) return;
        if (document.activeElement === input) input.click();
        else input.focus();
    }

    function prepareEndPicker() {
        const picker = $(endInput).data("myPersianDatepicker");
        if (!picker) return;
        const start = parseDate(startInput.value);
        const end = parseDate(endInput.value);
        picker.model.options.checkDate = day => start === null || day >= start;
        const viewDate = end !== null && (start === null || end >= start) ? end : start;
        if (viewDate !== null) picker.getState().setViewDateTime("unix", viewDate);
        picker.model.view.render();
    }

    for (const button of modal.querySelectorAll("[data-hr-date-picker]")) {
        button.addEventListener("click", () => {
            openDatePicker(modal.querySelector("#" + button.dataset.hrDatePicker));
        }, { signal: pageSignal });
    }
    endInput.addEventListener("focus", prepareEndPicker, { signal: pageSignal });
    endInput.addEventListener("click", prepareEndPicker, { signal: pageSignal });
    startInput.addEventListener("change", event => {
        // The shared picker dispatches a synthetic change after closing.
        if (!event.isTrusted && parseDate(startInput.value) !== null) openDatePicker(endInput);
    }, { signal: pageSignal });
    field("Term").addEventListener("change", updateEndDate, { signal: pageSignal });
    for (const input of dateInputs) {
        input.addEventListener("input", () => {
            const value = toEnglishDigits(input.value);
            const digits = value.replace(/\D/g, "").slice(0, 8);
            const digitsBeforeCaret = value.slice(0, input.selectionStart).replace(/\D/g, "").length;
            const masked = [digits.slice(0, 4), digits.slice(4, 6), digits.slice(6)].filter(Boolean).join("/");
            if (input.value !== masked) {
                input.value = masked;
                let caret = 0;
                for (let count = 0; count < digitsBeforeCaret && caret < masked.length; caret++) {
                    if (masked[caret] !== "/") count++;
                }
                input.setSelectionRange(caret, caret);
            }
            showDateError(null, "");
        }, { signal: pageSignal });
        input.addEventListener("change", validateDates, { signal: pageSignal });
    }
    field("Term").addEventListener("change", validateDates, { signal: pageSignal });
    modal.addEventListener("show.bs.modal", event => {
        const trigger = event.relatedTarget;
        const operation = Number(trigger?.dataset.operation);
        if (!Object.hasOwn(captions, operation)) { event.preventDefault(); return; }
        form.reset();
        delete form.dataset.hrCompleted;
        const feedback = form.querySelector("[data-hr-save-feedback]");
        feedback.classList.remove("text-success");
        feedback.classList.add("text-danger");
        feedback.hidden = true;
        showDateError(null, "");
        submit.disabled = false;
        field("Operation").value = String(operation);
        field("ContractId").value = trigger.dataset.contractId || "";
        field("RowVersion").value = trigger.dataset.rowVersion || "";
        modal.querySelector("#hrContractEditorTitle").textContent = captions[operation];
        submit.textContent = operation === 4 ? "تأیید نهایی" : operation === 5 ? "لغو پیش‌نویس" : operation === 6 ? "ثبت فسخ" : "ذخیره پیش‌نویس";
        const hasTerms = operation <= 3;
        const hasResolution = operation === 5 || operation === 6;
        terms.hidden = !hasTerms;
        terms.disabled = !hasTerms;
        resolution.hidden = !hasResolution;
        resolution.disabled = !hasResolution;
        termination.hidden = operation !== 6;
        field("TerminationDateText").disabled = operation !== 6;
        field("TerminationDateText").required = operation === 6;
        field("Term").value = operation === 2 ? trigger.dataset.term || "1" : "1";
        syncHrSelect(field("Term"));
        field("AgreementDateText").value = trigger.dataset.agreement || "";
        field("StartDateText").value = trigger.dataset.start || "";
        field("EndDateText").value = trigger.dataset.end || "";
        const number = trigger.dataset.number || "";
        note.textContent = operation === 1 ? "شماره قرارداد پس از ذخیره پیش‌نویس به‌صورت خودکار تعیین می‌شود."
            : operation === 2 ? "شماره قرارداد: " + number
            : operation === 3 ? "تمدید قرارداد " + number + " با یک پیش‌نویس و شماره جدید ثبت می‌شود."
            : operation === 4 ? "قرارداد " + number + " پس از تأیید مستقیماً قابل ویرایش نیست."
            : operation === 5 ? "پیش‌نویس " + number + " لغو می‌شود و در سوابق باقی می‌ماند."
            : operation === 6 ? "قرارداد " + number + " با ثبت تاریخ مؤثر و دلیل فسخ تعیین تکلیف می‌شود." : "";
        note.hidden = !note.textContent;
        updateEndDate();
    }, { signal: pageSignal });
    form.addEventListener("submit", event => {
        const invalidDate = validateDates();
        if (invalidDate) {
            event.preventDefault();
            invalidDate.reportValidity();
            return;
        }
        void saveForm(event, form, true);
    }, { signal: pageSignal });
    modal.addEventListener("hidden.bs.modal", () => {
        modal.querySelectorAll(".sdate").forEach(input => {
            $(input).data("myPersianDatepicker")?.hide();
        });
    }, { signal: pageSignal });
    pageSignal?.addEventListener("abort", () => disposeDateTimePickers(modal), { once: true });
    window.addEventListener("pageshow", () => { if (!form.dataset.hrCompleted) submit.disabled = false; }, { signal: pageSignal });
    if (completedContract && modal.classList.contains("show")) {
        form.dataset.hrCompleted = "true";
        submit.disabled = true;
        const message = form.querySelector("[data-hr-save-feedback]");
        message.classList.remove("text-danger");
        message.classList.add("text-success");
        message.textContent = "عملیات ثبت شد و فهرست قراردادها به‌روز شد.";
        message.hidden = false;
    }
    }

    rebindContractDialogs(initial, completedContract);
    }

    // A server snapshot supplies fresh row versions, permissions, statistics and
    // form values. Keep live modal/dialog elements (Bootstrap owns their focus
    // trap/backdrop), replace only their content, then remount scoped handlers.
    async function refreshHrFragments(url, options = {}) {
        try {
            const response = await fetch(url.href, {
                credentials: "same-origin", cache: "no-store",
                headers: { Accept: "text/html", "X-Page-Navigation": "true" },
                signal: runtimeSignal
            });
            if (!response.ok || runtimeSignal?.aborted) return false;
            const doc = new DOMParser().parseFromString(await response.text(), "text/html");
            // The shared layout returns page markup in an inert template.
            const fresh = doc.querySelector("template[data-page-body]")?.content.querySelector("#hrEmployeeWorkspace")
                || doc.getElementById("hrEmployeeWorkspace");
            const section = fresh?.querySelector(":scope > section");
            const currentSection = root.querySelector(":scope > section");
            if (!section || !currentSection || !root.isConnected) return false;
            const active = root.querySelector(":scope > .modal.show");
            const activeId = options.createEmployee ? "hrEditEmployee" : active?.id;
            if (activeId && !fresh.querySelector("#" + CSS.escape(activeId))) return false;
            if (options.openEditor && !fresh.querySelector(options.openEditor === "contracts" ? "#hrEmployeeDossier" : "#hrEditEmployee")) return false;
            let catalogData = null;
            if (options.catalog) {
                const row = [...section.querySelectorAll("[data-item-id]")].find(button =>
                    options.catalog.id ? button.dataset.itemId === options.catalog.id : button.dataset.name === options.catalog.name);
                catalogData = row ? { ...row.dataset } : {};
            }

            // Dispose controls/listeners before replacing their DOM. No page
            // navigation, modal hide/show, or global loading is involved.
            lifecycle?.abort();
            if (options.createEmployee && active?.id === "hrCreateEmployee") {
                const previousEdit = root.querySelector("#hrEditEmployee");
                if (previousEdit) {
                    bootstrap.Modal.getInstance(previousEdit)?.dispose();
                    previousEdit.remove();
                }
                active.id = "hrEditEmployee";
                active.setAttribute("aria-labelledby", "hrEditEmployee_title");
            }
            const previousScroll = currentSection.querySelector(".hr-directory-scroll")?.scrollTop ?? 0;
            currentSection.replaceWith(section);
            const nextScroll = section.querySelector(".hr-directory-scroll");
            if (nextScroll) nextScroll.scrollTop = previousScroll;
            const freshModals = [...fresh.querySelectorAll(":scope > .modal")];
            const ids = new Set(freshModals.map(item => item.id));
            for (const existing of root.querySelectorAll(":scope > .modal")) {
                if (!ids.has(existing.id) && !existing.classList.contains("show")) {
                    bootstrap.Modal.getInstance(existing)?.dispose();
                    existing.remove();
                }
            }
            for (const next of freshModals) {
                const existing = root.querySelector("#" + CSS.escape(next.id));
                if (!existing) { root.append(next); continue; }
                delete existing.dataset.initialized;
                if (existing === active && options.completedContract) continue;
                const targetContent = existing.querySelector(".modal-dialog > .modal-content");
                const sourceContent = next.querySelector(".modal-dialog > .modal-content");
                if (targetContent && sourceContent) targetContent.replaceWith(sourceContent);
                if (next.hasAttribute("data-hr-requested-editor"))
                    existing.dataset.hrRequestedEditor = next.dataset.hrRequestedEditor;
                if (next.id === "hrEmployeeDossier")
                    existing.dataset.hrEmployeeId = next.dataset.hrEmployeeId;
                if (next.id === "hrEditEmployee") {
                    for (const attribute of ["data-hr-lazy-editor", "data-hr-employee-id"]) {
                        if (next.hasAttribute(attribute)) existing.setAttribute(attribute, next.getAttribute(attribute));
                        else existing.removeAttribute(attribute);
                    }
                }
            }
            snapshotUrl = new URL(url.href);
            mountHr({ initial: Boolean(options.openEditor), catalogData, completedContract: options.completedContract });
            if (typeof dateTimePicker === "function") dateTimePicker(root);
            if (typeof initializeUploadInputs === "function") initializeUploadInputs(root);
            if (active?.classList.contains("show")) bootstrap.Modal.getInstance(active)?.handleUpdate();
            return true;
        } catch (error) {
            if (!runtimeSignal?.aborted) console.error("HR fragment refresh failed.", error);
            return false;
        }
    }

    mountHr({ initial: true });
})();
