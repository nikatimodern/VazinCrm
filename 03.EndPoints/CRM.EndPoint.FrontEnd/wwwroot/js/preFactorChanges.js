/* Shared post-success invalidation for pre-factor presentation consumers. */
window.PreFactorChanges = (() => {
    const eventName = "crm:prefactor-changed";
    const subscriptions = new Map();
    const idPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

    function subscribe(key, refresh, { signal } = {}) {
        if (typeof key !== "string" || !key || typeof refresh !== "function" || signal?.aborted) return () => {};
        subscriptions.get(key)?.dispose();
        const pending = new Set();
        let running = null;
        let disposed = false;

        function dispose() {
            disposed = true;
            pending.clear();
            signal?.removeEventListener("abort", dispose);
            if (subscriptions.get(key) === subscription) subscriptions.delete(key);
        }

        function enqueue(ids) {
            if (disposed || signal?.aborted) return Promise.resolve();
            ids.forEach(id => pending.add(id));
            if (!running) {
                running = Promise.resolve().then(async () => {
                    try {
                        while (!disposed && !signal?.aborted && pending.size) {
                            const batch = [...pending];
                            pending.clear();
                            try {
                                await refresh(batch);
                            } catch (error) {
                                if (error?.name !== "AbortError" && !disposed && !signal?.aborted) {
                                    console.error("Pre-factor presentation refresh failed.");
                                }
                            }
                        }
                    } finally {
                        running = null;
                    }
                });
            }
            return running;
        }

        const subscription = { enqueue, dispose };
        subscriptions.set(key, subscription);
        signal?.addEventListener("abort", dispose, { once: true });
        return dispose;
    }

    // IDs are invalidation hints only, never permission or business data.
    async function publish(idOrIds) {
        const ids = [...new Set((Array.isArray(idOrIds) ? idOrIds : [idOrIds])
            .filter(id => typeof id === "string" && idPattern.test(id) && id !== "00000000-0000-0000-0000-000000000000")
            .map(id => id.toLowerCase()))];
        if (!ids.length) return;
        const jobs = [...subscriptions.values()].map(subscription => subscription.enqueue(ids));
        document.dispatchEvent(new CustomEvent(eventName, {
            detail: Object.freeze({ preFactorIds: Object.freeze(ids) })
        }));
        await Promise.all(jobs);
    }

    // The full filtered response remains authoritative for membership and ordering.
    const reads = new WeakMap();
    const rendered = new WeakMap();

    function beginRead(container, pageSignal) {
        if (!container) return null;
        reads.get(container)?.abort();
        const controller = new AbortController();
        reads.set(container, controller);
        const signal = pageSignal ? AbortSignal.any([controller.signal, pageSignal]) : controller.signal;
        return {
            signal,
            isCurrent: () => container.isConnected && reads.get(container) === controller && !signal.aborted
        };
    }

    function cardKey(card) {
        return card?.dataset?.prefactorId?.toLowerCase() || "";
    }

    function planCards(previous, next) {
        const old = new Map(previous.map(card => [card.id, card]));
        return next.map(card => ({
            id: card.id,
            reuse: old.has(card.id) && old.get(card.id).markup === card.markup
        }));
    }

    // Local disclosure: no Bootstrap data API scan, scrollHeight read or transition lock.
    function setOperationsOpen(toggle, panel, open) {
        if (!toggle || !panel) return false;
        toggle.setAttribute("aria-expanded", String(open));
        toggle.classList.toggle("collapsed", !open);
        panel.classList.toggle("is-open", open);
        panel.inert = !open;
        return true;
    }

    function toggleOperations(toggle) {
        const operations = toggle?.closest(".pf-compact-operations");
        const panel = operations?.querySelector(".pf-compact-more");
        if (!panel || toggle.getAttribute("aria-controls") !== panel.id) return;
        setOperationsOpen(toggle, panel, toggle.getAttribute("aria-expanded") !== "true");
    }

    function renderList(container, html) {
        if (!container || typeof html !== "string") return false;
        const template = document.createElement("template");
        template.innerHTML = html;
        const next = template.content.firstElementChild;
        const current = container.firstElementChild;
        const valid = wrapper => wrapper?.classList.contains("pf-accepted-list") &&
            [...wrapper.children].every(card => cardKey(card)) &&
            new Set([...wrapper.children].map(cardKey)).size === wrapper.children.length;
        const snapshot = wrapper => [...wrapper.children].map(card => ({
            id: cardKey(card), markup: rendered.get(card) ?? card.outerHTML
        }));
        if (template.content.children.length !== 1 || !valid(next)) {
            container.innerHTML = html;
            return false;
        }
        const incoming = [...next.children];
        const newSnapshot = snapshot(next);
        if (container.children.length !== 1 || !valid(current)) {
            incoming.forEach((card, i) => rendered.set(card, newSnapshot[i].markup));
            container.replaceChildren(next);
            return true;
        }
        const oldCards = new Map([...current.children].map(card => [cardKey(card), card]));
        const decisions = planCards(snapshot(current), newSnapshot);
        const wanted = new Set(decisions.map(card => card.id));
        for (const [id, card] of oldCards) if (!wanted.has(id)) card.remove();

        decisions.forEach((decision, i) => {
            const old = oldCards.get(decision.id);
            let card = old;
            if (!decision.reuse) {
                card = incoming[i];
                rendered.set(card, newSnapshot[i].markup);
                const selected = old?.querySelector('.pf-accepted-card__view-factors-btn[aria-pressed="true"]');
                const button = card.querySelector(".pf-accepted-card__view-factors-btn");
                if (selected && button && !button.disabled) {
                    button.setAttribute("aria-pressed", "true");
                    card.querySelector(".pf-accepted-card__invoice-selected-label")?.classList.remove("d-none");
                    card.querySelector(".InfoDataItem_Prefactor")?.classList.add("SelectedPf");
                }
                const oldToggle = old?.querySelector('.pf-compact-toggle[aria-expanded="true"]');
                const newToggle = card.querySelector(".pf-compact-toggle");
                const newPanel = card.querySelector(".pf-compact-more");
                if (oldToggle) setOperationsOpen(newToggle, newPanel, true);
                if (old) old.replaceWith(card);
            } else {
                rendered.set(card, newSnapshot[i].markup);
            }
            if (current.children[i] !== card) current.insertBefore(card, current.children[i] ?? null);
        });
        return true;
    }

    return Object.freeze({ eventName, publish, subscribe, beginRead, renderList, planCards, toggleOperations });
})();
