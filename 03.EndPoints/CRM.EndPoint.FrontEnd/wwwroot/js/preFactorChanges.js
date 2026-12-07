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

    return Object.freeze({ eventName, publish, subscribe });
})();
