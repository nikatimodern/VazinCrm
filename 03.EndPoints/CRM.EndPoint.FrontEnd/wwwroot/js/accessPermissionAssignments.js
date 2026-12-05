/* Permission-centric inspection and narrow, revision-checked grant edits. */
class AccessPermissionAssignments {
    constructor({ root, csrf, signal, onSaved }) {
        this.root = root;
        this.modal = root.querySelector("#acPermissionAssignmentsModal");
        this.controls = this.modal.querySelector("[data-assignment-controls]");
        this.editor = this.modal.querySelector("[data-assignment-editor]");
        this.mode = this.editor?.elements.namedItem("mode");
        this.members = this.editor?.elements.namedItem("members");
        this.conditionMode = this.editor?.elements.namedItem("conditionMode");
        this.csrf = csrf;
        this.signal = signal;
        this.onSaved = onSaved;
        this.accessHandle = this.editor && window.AccessLive?.registerEditor?.(this.editor, { isDirty: () => this.dirty() });
        this.page = 1;
        this.filter = "all";
        this.search = "";
        this.readVersion = 0;
        this.tab = "roles";
        this.roleNameOrder = new Intl.Collator("fa", { sensitivity: "base", numeric: true });
        this.get("[data-assignment-user-search]").addEventListener("input", () => {
            clearTimeout(this.searchTimer);
            this.searchTimer = setTimeout(() => { void this.changeQuery(); }, 300);
        }, { signal });
        this.get("[data-assignment-filter]").addEventListener("change", () => { void this.changeQuery(); }, { signal });
        this.get("[data-assignment-role-search]").addEventListener("input", () => this.renderRoles(), { signal });
        this.get("[data-assignment-role-filter]").addEventListener("change", () => this.renderRoles(), { signal });
        this.modal.addEventListener("click", event => {
            if (event.target.closest("[data-assignment-rules]")) { void this.openRules(); return; }
            if (event.target.closest("[data-dependency-add]")) this.addDependency();
            if (event.target.closest("[data-dependency-remove]")) {
                event.target.closest("[data-dependency-row]")?.remove();
                this.syncSaveState();
            }
            const edit = event.target.closest("[data-assignment-edit]");
            if (edit) { void this.openEditor(edit.dataset.assignmentEdit, edit.dataset.id); return; }
            const tab = event.target.closest("[data-assignment-tab]");
            if (tab) { void this.switchTab(tab.dataset.assignmentTab); return; }
            if (event.target.closest("[data-assignment-cancel-editor]")) this.closeEditor();
            if (event.target.closest("[data-assignment-reload]")) void this.reload();
            if (event.target.closest("[data-assignment-prev]")) void this.turnPage(-1);
            if (event.target.closest("[data-assignment-next]")) void this.turnPage(1);
            if (event.target.closest("[data-condition-add-group]")) this.addConditionGroup();
            if (event.target.closest("[data-condition-add-row]")) {
                const group = event.target.closest("[data-condition-group]");
                this.addConditionRow(group);
            }
            if (event.target.closest("[data-condition-remove]")) {
                event.target.closest("[data-condition-row], [data-condition-group]")?.remove();
                this.syncSaveState();
            }
        }, { signal });
        this.modal.addEventListener("keydown", event => {
            const tab = event.target.closest("[data-assignment-tab]");
            if (!tab || !["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
            event.preventDefault();
            const next = event.key === "Home" ? "roles" : event.key === "End" ? "users" : this.tab === "roles" ? "users" : "roles";
            void this.switchTab(next).then(() => this.get(`[data-assignment-tab='${this.tab}']`).focus());
        }, { signal });
        this.mode?.addEventListener("change", () => { this.syncMembers(); this.syncConditions(); }, { signal });
        this.conditionMode?.addEventListener("change", () => this.syncConditions(), { signal });
        this.editor?.addEventListener("input", () => this.syncSaveState(), { signal });
        this.editor?.addEventListener("change", () => this.syncSaveState(), { signal });
        this.editor?.addEventListener("submit", event => { event.preventDefault(); void this.save(); }, { signal });
        this.modal.addEventListener("hide.bs.modal", event => {
            if (this.saving) { event.preventDefault(); return; }
            if (!this.allowClose && this.dirty()) {
                event.preventDefault();
                void this.discard().then(confirmed => {
                    if (confirmed) { this.allowClose = true; bootstrap.Modal.getInstance(this.modal)?.hide(); }
                });
            }
        }, { signal });
        this.modal.addEventListener("hidden.bs.modal", () => {
            this.allowClose = false;
            this.read?.abort();
            this.readVersion++;
            clearTimeout(this.searchTimer);
            this.closeEditor();
        }, { signal });
        window.addEventListener("beforeunload", event => {
            if (!this.dirty()) return;
            event.preventDefault(); event.returnValue = "";
        }, { signal });
        this.scrollCleanup = typeof enableMomentumScroll === "function" ? enableMomentumScroll(this.get(".modal-body")) : null;
    }
    get(selector) { return this.modal.querySelector(selector); }
    el(tag, value, className) {
        const node = document.createElement(tag);
        if (value != null) node.textContent = String(value);
        if (className) node.className = className;
        return node;
    }
    scopeLabel(scope) {
        if (scope === 2 && this.data?.supportsScope === false) return "دارای مجوز";
        return ({ 0: "بدون مجوز", 1: "فقط اطلاعات خود", 2: "همهٔ اطلاعات", 3: "خود + کاربران انتخابی", 4: "همه به‌جز کاربران انتخابی" })[scope] || "نامعتبر";
    }
    error(message = "") { const node = this.get("[data-assignment-error]"); node.textContent = message; node.hidden = !message; }
    setBusy(busy) {
        this.controls.disabled = busy;
        this.get("[data-assignment-reload]").disabled = busy;
        this.modal.setAttribute("aria-busy", String(busy));
        if (busy) this.picker?.disable(); else this.picker?.enable();
    }
    async open(permission) {
        if (!permission || !await this.discard()) return;
        this.closeEditor();
        this.permissionId = permission.id;
        this.data = null;
        this.page = 1; this.filter = "all"; this.search = "";
        this.get("[data-assignment-user-search]").value = "";
        this.get("[data-assignment-filter]").value = this.filter;
        this.get("[data-assignment-role-search]").value = "";
        this.get("[data-assignment-role-filter]").value = "all";
        this.get("#acAssignmentsTitle").textContent = "دارندگان و مدیریت «" + permission.title + "»";
        this.get("[data-assignment-key]").textContent = permission.fullKey;
        this.get("[data-assignment-summary]").replaceChildren();
        this.get("[data-assignment-roles]").replaceChildren();
        this.get("[data-assignment-users]").replaceChildren();
        await this.switchTab("roles");
        bootstrap.Modal.getOrCreateInstance(this.modal).show();
        await this.load();
    }
    async load() {
        this.read?.abort();
        this.read = new AbortController();
        const version = ++this.readVersion;
        this.error(); this.setBusy(true);
        this.get("[data-assignment-status]").textContent = "در حال دریافت دارندگان مجوز…";
        try {
            const data = await sendApiRequest({
                url: "/AccessCatalogAdmin/PermissionAssignments", params: { permissionId: this.permissionId, search: this.search, filter: this.filter, page: this.page },
                signal: AbortSignal.any([this.signal, this.read.signal]), showLoading: false, showError: false
            });
            if (this.signal.aborted || version !== this.readVersion) return;
            if (!data?.roles || !data?.users) {
                this.error("دریافت دارندگان انجام نشد؛ تازه‌سازی را بزنید.");
                this.get("[data-assignment-status]").textContent = "اطلاعات دریافت نشد."; return;
            }
            this.data = data; this.page = data.page;
            this.render();
            this.get("[data-assignment-status]").textContent = data.isActive
                ? "دارندگان مجوز در ابتدای فهرست‌اند؛ برای اعطای مجوز جدید، «همه» یا «بدون مجوز» را انتخاب کنید."
                : "این مجوز یا انتیتی غیرفعال است؛ مجوزهای ثبت‌شده اجازهٔ اجرا نمی‌دهند. حذف و ارث‌بری همچنان ممکن است.";
        } finally {
            if (version === this.readVersion && !this.signal.aborted) this.setBusy(!!this.saving);
        }
    }
    render() {
        const summary = this.get("[data-assignment-summary]"); summary.replaceChildren();
        for (const [key, label] of [["roleCount", "نقش دارای مجوز"], ["userCount", "کاربر دارای مجوز"], ["directGrantCount", "اجازهٔ شخصی"], ["denyCount", "منع شخصی"]]) {
            const stat = this.el("div", null, "ac-assignment-stat");
            stat.append(this.el("strong", this.data.summary[key].toLocaleString("fa-IR")), this.el("span", label)); summary.append(stat);
        }
        this.syncScopeFilters();
        this.renderRoles(); this.renderUsers();
    }
    emptyRow(body, message) {
        const row = this.el("tr"), cell = this.el("td", message, "ac-muted"); cell.colSpan = 4; row.append(cell); body.append(row);
    }
    editButton(type, id, label) {
        const button = this.el("button", label, "ac-btn"); button.type = "button";
        button.dataset.assignmentEdit = type; button.dataset.id = id; return button;
    }
    syncScopeFilters() {
        // Fixed native filters need no search widget; unavailable scopes are not selectable.
        for (const select of [this.get("[data-assignment-role-filter]"), this.get("[data-assignment-filter]")]) {
            for (const option of select.querySelectorAll("[data-scoped-filter], [data-selected-filter]")) {
                option.hidden = option.hasAttribute("data-selected-filter") ? !this.data.supportsSelectedUsers : !this.data.supportsScope;
                option.disabled = option.hidden;
            }
        }
    }
    decorateRow(row, scope, personal = null) {
        row.className = "ac-assignment-row " + (scope > 0 ? "is-allowed" : "is-denied");
        if (personal === true) row.classList.add("is-custom");
        if (personal === false) row.classList.add("is-explicit-deny");
    }
    roleMatchesScope(scope, filter) {
        switch (filter) {
            case "holders": return scope > 0;
            case "none": return scope === 0;
            case "own": return scope === 1;
            case "allScope": return scope === 2;
            default: return true;
        }
    }
    renderRoles() {
        if (!this.data) return;
        const body = this.get("[data-assignment-roles]"); body.replaceChildren();
        const term = this.get("[data-assignment-role-search]").value.trim().toLocaleLowerCase();
        const filter = this.get("[data-assignment-role-filter]").value;
        const rows = this.data.roles
            .filter(role => this.roleMatchesScope(role.scope, filter) && role.name.toLocaleLowerCase().includes(term))
            .sort((a, b) => Number(b.scope > 0) - Number(a.scope > 0) || this.roleNameOrder.compare(a.name, b.name));
        for (const role of rows) {
            const row = this.el("tr"), action = this.el("td");
            this.decorateRow(row, role.scope);
            if (this.editor) action.append(this.editButton("role", role.id, "تغییر دامنه"));
            const name = this.el("td", role.name), count = this.el("td", role.memberCount.toLocaleString("fa-IR")), scope = this.el("td");
            scope.append(this.el("span", this.scopeLabel(role.scope), "ac-assignment-scope"));
            count.dataset.label = "تعداد اعضا"; scope.dataset.label = "دامنهٔ مجوز نقش";
            row.append(name, count, scope, action); body.append(row);
        }
        if (!rows.length) this.emptyRow(body, "نقشی مطابق جست‌وجو و دامنهٔ انتخاب‌شده پیدا نشد.");
    }
    renderUsers() {
        const body = this.get("[data-assignment-users]"); body.replaceChildren();
        for (const user of this.data.users) {
            const row = this.el("tr"), identity = this.el("td"), scope = this.el("td"), source = this.el("td"), action = this.el("td");
            this.decorateRow(row, user.scope, user.isAllowed);
            scope.dataset.label = "دامنهٔ مجوز"; source.dataset.label = "منبع و تنظیم شخصی";
            identity.append(this.el("strong", user.name || user.userName), this.el("small", user.userName, "ac-assignment-username"));
            scope.append(this.el("span", this.scopeLabel(user.scope), "ac-assignment-scope"));
            if (user.scope && !user.viewScope && !this.data.fullKey.endsWith(".View") && this.data.fullKey !== "Factor.ViewExternal")
                scope.append(this.el("small", "مجوز دارد؛ مشاهدهٔ این بخش را ندارد.", "ac-assignment-warning"));
            source.append(this.el("strong", user.isAllowed === null ? "ارث‌بری از نقش‌ها" : user.isAllowed ? "اجازهٔ شخصی؛ جایگزین نقش‌ها" : "منع شخصی؛ مسدودکنندهٔ نقش‌ها"));
            if (this.data.grantToAllAccounts) source.append(this.el("small", "مجوز پایه برای همهٔ حساب‌ها"));
            if (user.sources.length || !this.data.grantToAllAccounts) {
                source.append(this.el("small", user.sources.length ? "نقش‌ها: " + user.sources.join("، ") : "هیچ نقشی این مجوز را نمی‌دهد."));
            }
            if (user.isAllowed && user.selectedUsers.length) source.append(this.el("small", "کاربران محدوده: " + user.selectedUsers.map(person => person.name || person.userName).join("، ")));
            if (user.canManage && this.editor) action.append(this.editButton("user", user.id, "تنظیم مجوز"));
            else action.textContent = user.canManage ? "فقط مشاهده" : "حساب محافظت‌شده";
            row.append(identity, scope, source, action); body.append(row);
        }
        if (!this.data.users.length) this.emptyRow(body, "کاربری در این فیلتر پیدا نشد.");
        this.get("[data-assignment-page-label]").textContent = `${this.data.total.toLocaleString("fa-IR")} کاربر · صفحهٔ ${this.data.page.toLocaleString("fa-IR")} از ${this.data.totalPages.toLocaleString("fa-IR")}`;
        this.get("[data-assignment-prev]").disabled = this.data.page <= 1;
        this.get("[data-assignment-next]").disabled = this.data.page >= this.data.totalPages;
    }
    async switchTab(tab) {
        if (this.saving || tab !== this.tab && !await this.discard()) return;
        if (tab !== this.tab) this.closeEditor();
        this.tab = tab;
        this.modal.querySelectorAll("[data-assignment-tab]").forEach(button => {
            const selected = button.dataset.assignmentTab === tab;
            button.setAttribute("aria-selected", String(selected)); button.tabIndex = selected ? 0 : -1;
        });
        this.modal.querySelectorAll("[data-assignment-panel]").forEach(panel => panel.hidden = panel.dataset.assignmentPanel !== tab);
    }
    values() {
        return JSON.stringify(this.target?.type === "rules" ? this.ruleValues() :
            [this.mode.value, [...this.members.selectedOptions].map(option => option.value).sort(), this.conditionValues()]);
    }
    dirty() { return !!this.target && this.values() !== this.original; }
    async discard() {
        return !this.dirty() || !!await confirmAlert({ title: "تغییرات ذخیره نشده", text: "تغییر همین مجوز ذخیره نشده است. بدون ذخیره ادامه می‌دهید؟", confirmText: "ادامه بدون ذخیره", cancelText: "انصراف", icon: "warning" });
    }
    closeEditor() {
        if (this.picker && this.members.tomselect === this.picker) this.picker.destroy();
        this.picker = null;
        window.AccessLive?.markSaved(this.editor);
        this.get("[data-assignment-dependencies]")?.replaceChildren();
        this.target = null; if (this.editor) this.editor.hidden = true;
    }
    async openEditor(type, id) {
        if (!this.data || this.saving || !await this.discard()) return;
        this.closeEditor();
        const record = (type === "role" ? this.data.roles : this.data.users).find(item => item.id === id);
        if (!record || type === "user" && !record.canManage) return;
        this.target = { type, record };
        this.setEditorMode(false);
        this.get("[data-assignment-editor-title]").textContent = (type === "role" ? "نقش: " : "کاربر: ") + (record.name || record.userName);
        this.get("[data-assignment-mode-label]").textContent = type === "role" ? "دامنهٔ مجوز این نقش" : "تنظیم شخصی همین مجوز";
        this.get("[data-assignment-editor-note]").textContent = type === "role"
            ? `این تغییر فقط همین مجوز را برای نقش ثبت می‌کند. این نقش ${record.memberCount.toLocaleString("fa-IR")} عضو دارد؛ تنظیم شخصی کاربران همچنان مقدم است.`
            : "تنظیم شخصی جایگزین مجوز نقش‌هاست. برای پیروی از نقش‌ها «ارث‌بری» را انتخاب کنید؛ «منع شخصی» اجازهٔ نقش‌ها را هم مسدود می‌کند.";
        this.mode.replaceChildren();
        if (type === "user") this.mode.add(new Option("ارث‌بری از نقش‌ها؛ حذف تنظیم شخصی", "-1"));
        this.mode.add(new Option(type === "role" ? "بدون مجوز از این نقش" : "منع شخصی", "0"));
        const choices = this.data.supportsScope ? [1, 2] : [2];
        if (type === "user" && this.data.supportsSelectedUsers) choices.push(3, 4);
        for (const scope of choices) { const option = new Option(this.scopeLabel(scope), String(scope)); option.disabled = !this.data.isActive; this.mode.add(option); }
        this.mode.value = String(type === "role" ? record.scope : record.isAllowed === null ? -1 : record.isAllowed ? record.overrideScope : 0);
        this.members.replaceChildren();
        const initial = type === "user" ? record.selectedUsers : [];
        initial.forEach(user => this.members.add(new Option(user.name || user.userName, user.id, true, true)));
        if (type === "user" && this.data.supportsSelectedUsers && typeof TomSelect === "function") {
            this.picker = new TomSelect(this.members, {
                plugins: ["remove_button"], valueField: "id", labelField: "name", searchField: ["name", "userName"],
                create: false, maxItems: 100, dropdownParent: "#acPermissionAssignmentsModal", options: initial,
                shouldLoad: query => query.trim().length >= 2,
                load: async (query, callback) => {
                    const data = await sendApiRequest({ url: "/AccessCatalogAdmin/ScopeUsers", params: { search: query.trim() }, signal: this.signal, showLoading: false, showError: false });
                    callback(this.target?.record.id === id && Array.isArray(data) ? data.filter(user => user.id !== id) : []);
                },
                render: { option: (user, escape) => `<div>${escape(user.name)}<small>${escape(user.userName)}</small></div>` }
            });
        }
        this.openConditions(record.conditions);
        this.editor.hidden = false; this.syncMembers(); this.original = this.values(); this.syncSaveState();
        this.editor.scrollIntoView({ block: "nearest" }); this.mode.focus();
    }
    syncSaveState() { this.editor.querySelector("[type=submit]").disabled = !this.dirty() || this.target?.type !== "rules" && !!this.mode.selectedOptions[0]?.disabled; }
    setEditorMode(rules) {
        this.get("[data-assignment-mode-field]").hidden = this.mode.disabled = rules;
        this.get("[data-assignment-rule-details]").hidden = !rules;
        this.get("[data-condition-mode-label]").textContent = rules ? "شرایط پیش‌فرض مجوز" : "شرایط تخصیص";
        for (const [index, title] of (rules ? ["پیش‌فرض برنامه", "پیش‌فرض سفارشی", "بدون شرط پیش‌فرض"] :
            ["ارث‌بری از پیش‌فرض مجوز", "شرایط اختصاصی", "بدون شرایط اختیاری"]).entries()) {
            this.conditionMode.options[index].text = title;
        }
    }
    async openRules() {
        if (!this.data?.isActive || !this.editor || this.saving || !await this.discard()) return;
        this.closeEditor();
        this.error();
        this.saving = true;
        this.setBusy(true);
        try {
            const record = await sendApiRequest({ url: "/AccessCatalogAdmin/PermissionRules", params: { permissionId: this.permissionId },
                signal: this.signal, showLoading: false, showError: false,
                onError: error => this.error(error.response?.data?.message || "قواعد مجوز دریافت نشد.") });
            if (!record || this.signal.aborted) return;
            this.target = { type: "rules", record };
            this.setEditorMode(true);
            this.syncMembers();
            this.get("[data-assignment-editor-title]").textContent = "شرایط پیش‌فرض و وابستگی‌های مجوز";
            this.get("[data-assignment-editor-note]").textContent = "پیش‌فرض فقط بر تخصیص‌هایی اعمال می‌شود که آن را به ارث می‌برند. وابستگی‌ها برای همهٔ تخصیص‌ها بررسی می‌شوند.";
            const { users, roleAssignments, personalAssignments, permissions } = record.impact;
            const count = value => value.toLocaleString("fa-IR");
            this.get("[data-assignment-rule-impact]").textContent = `دامنهٔ احتمالی تغییر: ${count(users)} کاربر، ${count(roleAssignments)} تخصیص نقش و ${count(personalAssignments)} تخصیص شخصی در ${count(permissions.length)} مجوز.`;
            this.get("[data-assignment-rule-impact]").title = permissions.join("، ");
            const builtIn = record.builtInDependencies.map(edge => `${edge.target.entity}.${edge.target.action}`);
            const definitions = record.builtInDefaults.length ? `گروه‌های پیش‌فرض برنامه: ${count(record.builtInDefaults.length)}.` : "";
            this.get("[data-assignment-built-in]").textContent = [definitions,
                builtIn.length ? "وابستگی‌های الزامی برنامه: " + builtIn.join("، ") : ""].filter(Boolean).join(" ");
            this.get("[data-assignment-dependencies]").replaceChildren();
            for (const edge of record.settings?.dependencies || []) this.addDependency(edge);
            const groups = record.settings?.defaultGroups;
            this.openConditions({ mode: groups == null ? 0 : groups.length ? 1 : 2, groups });
            this.editor.hidden = false;
            this.original = record.requiresRepair ? null : this.values();
            if (record.requiresRepair) this.error("قواعد ذخیره‌شده خوانده نشدند. پس از بررسی، تنظیم جایگزین را ذخیره کنید.");
            this.syncSaveState();
            this.editor.scrollIntoView({ block: "nearest" });
            this.conditionMode.focus();
        } finally { this.saving = false; if (!this.signal.aborted) this.setBusy(false); }
    }
    addDependency(initial) {
        const container = this.get("[data-assignment-dependencies]");
        if (container.children.length >= 16) return;
        const choices = this.target.record.dependencyChoices;
        const key = edge => `${edge.target.entity}.${edge.target.action}`;
        const targets = [...new Set(choices.map(key))];
        if (initial && !targets.includes(key(initial))) targets.push(key(initial));
        if (!targets.length) return;
        const row = this.el("div", null, "ac-fields");
        row.setAttribute("data-dependency-row", "");
        const target = this.conditionSelect("مجوز موردنیاز", targets.map(value => [value, value]), "data-dependency-target");
        if (initial) target.select.value = key(initial);
        const relation = this.conditionSelect("نوع وابستگی", [], "data-dependency-kind");
        row.append(target.wrapper, relation.wrapper, this.conditionButton("حذف وابستگی", "data-dependency-remove"));
        container.append(row);
        const render = edge => {
            const available = choices.filter(choice => key(choice) === target.select.value);
            relation.select.replaceChildren();
            relation.select.required = true;
            relation.select.add(new Option("انتخاب نوع وابستگی", ""));
            for (const choice of available) {
                const title = ["هر محدودهٔ معتبر", "همهٔ اطلاعات", "دسترسی به رکورد"][choice.kind];
                relation.select.add(new Option(choice.link ? `${title} · ${choice.link}` : title, String(choices.indexOf(choice))));
            }
            if (edge) {
                const match = available.find(choice => choice.kind === edge.kind && choice.link === edge.link);
                if (match) relation.select.value = String(choices.indexOf(match));
            }
        };
        render(initial);
        target.select.addEventListener("change", () => { render(); this.syncSaveState(); }, { signal: this.signal });
        this.syncSaveState();
    }
    ruleValues() {
        const { mode, groups } = this.conditionValues();
        const defaults = mode === 0 ? null : groups;
        const dependencies = [...this.get("[data-assignment-dependencies]").querySelectorAll("[data-dependency-kind]")]
            .map(select => select.value === "" ? null : this.target.record.dependencyChoices[Number(select.value)]);
        return defaults == null && !dependencies.length ? null : { defaultGroups: defaults, dependencies };
    }
    async saveRules() {
        const settings = this.ruleValues();
        if (this.conditionMode.value === "1" && (!settings.defaultGroups.length || settings.defaultGroups.some(group => !group.conditions.length))) {
            this.error("برای پیش‌فرض سفارشی، دست‌کم یک گروه با شرط معتبر تعریف کنید.");
            return;
        }
        this.saving = true; this.setBusy(true); this.error();
        try {
            const response = await sendApiRequest({ url: "/AccessCatalogAdmin/SavePermissionRules", method: "POST",
                data: { permissionId: this.permissionId, expectedRevision: this.target.record.revision, settings },
                headers: { RequestVerificationToken: this.csrf }, showLoading: false, showError: false, successMsg: null,
                onError: error => this.error(error.response?.data?.message || "ذخیرهٔ قواعد انجام نشد.") });
            if (!response?.success || this.signal.aborted) return;
            this.closeEditor(); this.onSaved?.(); toastifySuccess("قواعد مجوز ذخیره شد.");
            await this.load();
        } finally { this.saving = false; if (!this.signal.aborted) this.setBusy(false); }
    }
    syncMembers() { this.get("[data-assignment-members-label]").hidden = !this.target || this.target.type !== "user" || !["3", "4"].includes(this.mode.value); }
    openConditions(config) {
        const types = this.data.conditionTypes || [];
        this.conditionMode.options[1].disabled = !types.length;
        this.conditionMode.value = [0, 1, 2].includes(config?.mode) ? String(config.mode) : "0";
        this.get("[data-condition-groups]").replaceChildren();
        for (const group of config?.groups || []) this.addConditionGroup(group);
        this.syncConditions();
    }
    syncConditions() {
        const panel = this.get("[data-assignment-conditions]");
        const groups = this.get("[data-assignment-groups]");
        const rules = this.target?.type === "rules";
        panel.hidden = !rules && (!this.target || Number(this.mode.value) <= 0 ||
            !(this.data.conditionTypes?.length || this.data.defaultGroups?.length || this.target.record.conditions));
        groups.hidden = panel.hidden || this.conditionMode.value !== "1";
        for (const field of groups.querySelectorAll("input, select, button")) field.disabled = groups.hidden;
        const defaults = this.get("[data-assignment-defaults]");
        defaults.hidden = panel.hidden || this.conditionMode.value !== "0";
        defaults.textContent = rules ? "پیش‌فرض تعریف‌شده در برنامه اعمال می‌شود." :
            this.data.defaultGroups?.length ? "شرایط پیش‌فرض مجوز اعمال می‌شوند." : "این مجوز شرایط پیش‌فرض ندارد.";
    }
    conditionValues() {
        if (this.target?.type !== "rules" && (Number(this.mode.value) <= 0 || this.get("[data-assignment-conditions]").hidden)) return null;
        const mode = Number(this.conditionMode.value);
        const groups = mode === 1 ? Array.from(this.get("[data-condition-groups]").children, group => ({
            target: Number(group.querySelector("[data-condition-target]").value),
            conditions: Array.from(group.querySelectorAll("[data-condition-row]"), row => ({
                type: row.querySelector("[data-condition-type]").value,
                operator: Number(row.querySelector("[data-condition-operator]").value),
                value: row.querySelector("[data-condition-value]")?.value ?? ""
            }))
        })) : [];
        return { mode, groups };
    }
    conditionButton(text, attribute) {
        const button = this.el("button", text, "ac-btn");
        button.type = "button"; button.setAttribute(attribute, "");
        return button;
    }
    conditionSelect(label, values, attribute) {
        const wrapper = this.el("label", label), select = this.el("select");
        select.setAttribute(attribute, "");
        select.required = true;
        for (const [value, text] of values) select.add(new Option(text, value));
        wrapper.append(select);
        return { wrapper, select };
    }
    addConditionGroup(config) {
        const container = this.get("[data-condition-groups]");
        if (container.children.length >= (this.target.type === "rules" ? 16 : 32)) return;
        const group = this.el("fieldset", null, "ac-fields");
        group.setAttribute("data-condition-group", "");
        group.setAttribute("aria-label", "گروه شرط");
        const targets = [[0, "وضعیت کاربر"], [1, "وضعیت رکورد"]].filter(([target]) =>
            this.data.conditionTypes.some(type => type.target === target));
        if (!targets.length) return;
        const { wrapper, select } = this.conditionSelect("نوع گروه", targets, "data-condition-target");
        if (config) select.value = String(config.target);
        const rows = this.el("div", null, "ac-fields");
        rows.setAttribute("data-condition-rows", "");
        const actions = this.el("div", null, "ac-toolbar-actions");
        actions.append(this.conditionButton("افزودن شرط", "data-condition-add-row"), this.conditionButton("حذف گروه", "data-condition-remove"));
        group.append(wrapper, rows, actions);
        container.append(group);
        select.addEventListener("change", () => { rows.replaceChildren(); this.addConditionRow(group); }, { signal: this.signal });
        for (const condition of config?.conditions || []) this.addConditionRow(group, condition);
        if (!rows.children.length) this.addConditionRow(group);
    }
    addConditionRow(group, config) {
        if (this.get("[data-condition-groups]").querySelectorAll("[data-condition-row]").length >= 32) return;
        const target = Number(group.querySelector("[data-condition-target]").value);
        const types = this.data.conditionTypes.filter(type => type.target === target);
        const row = this.el("div", null, "ac-fields");
        row.setAttribute("data-condition-row", "");
        const { wrapper, select } = this.conditionSelect("شرط", types.map(type => [type.key, type.label || type.key]), "data-condition-type");
        if (config && !types.some(type => type.key === config.type)) select.add(new Option(config.type, config.type));
        if (config) select.value = config.type;
        const fields = this.el("div", null, "ac-fields");
        row.append(wrapper, fields, this.conditionButton("حذف شرط", "data-condition-remove"));
        group.querySelector("[data-condition-rows]").append(row);
        const renderFields = initial => {
            const type = types.find(item => item.key === select.value);
            const operations = (type?.operators || []).map(value => [value, ({ 0: "برابر", 1: "نابرابر" })[value] || value]);
            const operator = this.conditionSelect("عملگر", operations, "data-condition-operator");
            if (initial) operator.select.value = String(initial.operator);
            const valueLabel = this.el("label", "مقدار");
            let control;
            if (type?.input === 0 || type?.input === 3) {
                control = this.el("select");
                const options = type.options.length ? type.options : [{ value: "true", label: "بله" }, { value: "false", label: "خیر" }];
                for (const item of options) control.add(new Option(item.label, item.value));
            } else {
                control = this.el("input");
                control.type = type?.input === 2 ? "number" : "text";
            }
            control.setAttribute("data-condition-value", "");
            control.required = true;
            if (initial) control.value = initial.value;
            valueLabel.append(control);
            fields.replaceChildren(operator.wrapper, valueLabel);
        };
        renderFields(config);
        select.addEventListener("change", () => renderFields(null), { signal: this.signal });
        this.syncSaveState();
    }
    async changeQuery() {
        if (!await this.discard()) {
            this.get("[data-assignment-user-search]").value = this.search; this.get("[data-assignment-filter]").value = this.filter; return;
        }
        this.closeEditor(); this.page = 1;
        this.search = this.get("[data-assignment-user-search]").value.trim(); this.filter = this.get("[data-assignment-filter]").value;
        await this.load();
    }
    async reload() { if (this.saving || !await this.discard()) return; this.closeEditor(); await this.load(); }
    async turnPage(direction) { if (this.saving || !await this.discard()) return; this.closeEditor(); this.page += direction; await this.load(); }
    async save() {
        if (!this.target || this.saving || !this.dirty() || !this.editor.reportValidity() || this.editor.dataset.accessLocked === "true") return;
        if (this.target.type === "rules") { await this.saveRules(); return; }
        const { type, record } = this.target, mode = Number(this.mode.value);
        const selected = type === "user" && [3, 4].includes(mode) ? [...this.members.selectedOptions].map(option => option.value) : [];
        if ([3, 4].includes(mode) && !selected.length) { this.error("حداقل یک کاربر برای محدوده انتخاب کنید."); return; }
        const conditions = this.conditionValues();
        if (conditions?.mode === 1 && (!conditions.groups.length || conditions.groups.some(group => !group.conditions.length))) {
            this.error("برای حالت اختصاصی، دست‌کم یک گروه با شرط معتبر تعریف کنید.");
            return;
        }
        this.saving = true; this.setBusy(true); this.error();
        try {
            const result = await sendApiRequest({ url: "/AccessCatalogAdmin/SavePermissionGrant", method: "POST",
                data: { permissionId: this.permissionId, targetType: type, targetId: record.id, expectedRevision: record.revision,
                    isAllowed: type === "user" ? mode === -1 ? null : mode > 0 : null, scope: Math.max(0, mode), selectedUserIds: selected, conditions },
                headers: { RequestVerificationToken: this.csrf }, showLoading: false, showError: false, successMsg: null,
                onError: error => this.error(error.response?.data?.message || "ذخیره انجام نشد. دوباره تلاش کنید.")
            });
            if (!result?.success || this.signal.aborted) return;
            this.closeEditor(); this.onSaved?.(); toastifySuccess("مجوز ذخیره شد.");
            await this.load();
        } finally { this.saving = false; if (!this.signal.aborted) this.setBusy(false); }
    }
    dispose() {
        clearTimeout(this.searchTimer); this.read?.abort(); this.readVersion++;
        this.closeEditor(); this.accessHandle?.dispose(); this.scrollCleanup?.(); bootstrap.Modal.getInstance(this.modal)?.dispose();
    }
}
