/* Shared-shell navigation: prepare off-DOM, then commit only the page snapshot. */
(() => {
    "use strict";
    const content = document.getElementById("mainContent");
    if (!content || !document.querySelector("template[data-page-body]")) return;
    const normalize = url => url.pathname.toLowerCase().replace(/\/$/, "");
    const supported = url => url.origin === location.origin && /^https?:$/.test(url.protocol) &&
        !/\./.test(url.pathname.split("/").at(-1)) &&
        !/^(?:login|logout|logoff|signout|download|export|print|delete|remove|approve|reject|toggle|upload|save|submit)/i.test(url.pathname.split("/")
                                                                                                                                  .filter(Boolean)
                                                                                                                                  .at(-1) || "");
    let pending = null, generation = 0, currentUrl = location.href, nativeNavigation = false;
    let pageStyles = [];
    const normal = url => {
        nativeNavigation = true;
        location.assign(url.href);
    };
    const executable = script => !script.type || /^(?:text|application)\/javascript$/.test(script.type);

    function packet(doc, url) {
        const body = doc.querySelector("template[data-page-body]");
        if (!body) return null;
        const section = doc.querySelector("template[data-page-scripts]");
        const scripts = [...body.content.querySelectorAll("script"), ...section?.content.querySelectorAll("script") || []].filter(executable);
        const root = doc.createElement("div");
        root.dataset.pageRoot = "";
        root.dataset.pageKey = url.pathname + url.search;
        root.append(body.content.cloneNode(true));
        return { snapshot: PageDom.snapshot(root), scripts, styles: doc.querySelector("template[data-page-styles]")?.content, title: doc.title };
    }
    function menu(url) {
        // The sidebar is a persistent shell. Never reload it or open groups
        // just because page content changed via Virtual DOM.
        window.erpMenu?.highlight(url);
    }
    function styles(fragment) {
        pageStyles.forEach(element => element.remove());
        pageStyles = [];
        if (!fragment) return;
        Array.from(fragment.children).forEach(element => {
            const clone = document.importNode(element, true);
            document.head.append(clone);
            pageStyles.push(clone);
        });
    }
    function cancel() {
        pending?.controller.abort();
        pending?.observer.disconnect();
        pending?.loader.remove();
        pending = null;
        content.removeAttribute("aria-busy");
    }
    async function commit(data, modules, url, push, version) {
        if (version !== generation) return;
        if (typeof bootstrap !== "undefined") await Promise.all(Array.from(document.querySelectorAll(".modal.show"), element => new Promise(resolve => {
            const instance = bootstrap.Modal.getInstance(element);
            if (!instance) {
                resolve();
                return;
            }
            const timeout = setTimeout(resolve, 1000);
            element.addEventListener("hidden.bs.modal", () => {
                clearTimeout(timeout);
                resolve();
            }, { once: true });
            instance.hide();
        })));
        if (version !== generation) return;
        PageRuntime.unmount();
        styles(data.styles);
        const root = PageDom.patch(content.firstElementChild, data.snapshot);
        if (root.parentNode !== content) content.replaceChildren(root);
        if (typeof prepareResponsiveForms === "function") prepareResponsiveForms();
        if (push) history.pushState({ pageNavigation: true }, "", url.href);
        currentUrl = url.href;
        if (data.title) document.title = data.title;
        menu(url);
        window.scrollTo(0, 0);
        await PageRuntime.mount(root, modules);
        if (version === generation) {
            cancel();
            root.setAttribute("tabindex", "-1");
            root.focus({ preventScroll: true });
        }
    }
    async function navigate(url, push = true, initial = false, refresh = false) {
        if (!initial && !refresh && url.href === currentUrl && !pending) return;
        cancel();
        const version = ++generation;
        const controller = new AbortController();
        const loader = document.createElement("div");
        loader.className = "workspace-navigation-loader";
        loader.setAttribute("role", "status");
        loader.setAttribute("aria-label", "در حال بارگذاری صفحه");
        loader.innerHTML = `
            <div class="workspace-navigation-loader-card" aria-hidden="true">
                <div class="workspace-navigation-loader-emblem"></div>
                <div class="workspace-navigation-loader-name"></div>
                <div class="workspace-navigation-loader-progress"></div>
            </div>
        `;
        
        const logoIcon = document.querySelector(".menuHeader .logoCompany-icon")?.cloneNode(true);
        const logoText = document.querySelector(".menuHeader .logoCompany-text")?.cloneNode(true);
        if (logoIcon) loader.querySelector(".workspace-navigation-loader-emblem").append(logoIcon);
        if (logoText) loader.querySelector(".workspace-navigation-loader-name").append(logoText);
        content.append(loader);
        const placeLoader = () => {
            const main = content.getBoundingClientRect();
            const headerBottom = document.getElementById("mainHeader")?.getBoundingClientRect().bottom ?? 0;
            loader.style.left = `${main.left}px`;
            loader.style.width = `${main.width}px`;
            loader.style.top = `${Math.max(main.top, headerBottom, 0)}px`;
        };
        placeLoader();
        const observer = new ResizeObserver(placeLoader);
        observer.observe(content);
        window.addEventListener("resize", placeLoader, { signal: controller.signal });
        content.setAttribute("aria-busy", "true");
        pending = { controller, loader, observer };
        try {
            let doc = document;
            if (!initial) {
                const response = await fetch(url, {
                    credentials: "same-origin",
                    signal: controller.signal,
                    headers: { Accept: "text/html", "X-Page-Navigation": "true" },
                });
                if (version !== generation) return;
                const destination = new URL(response.url);
                if (response.redirected && !supported(destination)) {
                    normal(destination);
                    return;
                }
                if (!response.ok || !response.headers.get("content-type")?.includes("text/html")) throw new Error("Invalid page response.");
                doc = new DOMParser().parseFromString(await response.text(), "text/html");
                url = destination;
            }
            const data = packet(doc, url);
            if (!data) {
                if (refresh) throw new Error("Missing page content.");
                normal(url);
                return;
            }
            const modules = await PageRuntime.prepare(data.scripts, url);
            if (controller.signal.aborted || version !== generation) return;
            await commit(data, modules, url, push, version);
            return version === generation;
        } catch (error) {
            if (error.name === "AbortError" || version !== generation) return;
            console.error("Page navigation failed.", error);
            cancel();
            if (refresh) return false;
            if (initial) {
                content.textContent = "بارگذاری صفحه انجام نشد؛ صفحه را دوباره بارگذاری کنید.";
            } else normal(url);
        }
    }
    // A feature may update its own list without replacing the mounted page.
    // Keep the shared navigation URL in sync without adding a history entry.
    window.replaceWorkspacePageUrl = href => {
        const url = new URL(href, location.href);
        if (pending || nativeNavigation || !supported(url) || normalize(url) !== normalize(new URL(location.href))) return false;
        history.replaceState(history.state, "", url.href);
        currentUrl = url.href;
        if (content.firstElementChild?.hasAttribute("data-page-root"))
            content.firstElementChild.dataset.pageKey = url.pathname + url.search;
        return true;
    };
    window.refreshWorkspacePage = href => {
        const url = new URL(href, location.href);
        return supported(url) ? navigate(url, url.href !== currentUrl, false, true) : Promise.resolve(false);
    };
    document.addEventListener("click", event => {
        if (nativeNavigation || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        const link = event.target.closest("a[href]");
        if (!link ||
            link.hasAttribute("download") ||
            link.hasAttribute("data-bs-toggle") ||
            (link.target && link.target !== "_self") ||
            link.getAttribute("href").trim().startsWith("#")
        ) return;

        const url = new URL(link.href);
        if (!supported(url) || (url.pathname === location.pathname && url.search === location.search && url.hash)) return;
        event.preventDefault();
        navigate(url);
        if (typeof toggleMobileDrawer === "function") toggleMobileDrawer(false);
    });
    window.navigation?.addEventListener("navigate", event => {
        if (nativeNavigation ||
            !event.cancelable ||
            !event.canIntercept ||
            event.destination.sameDocument ||
            event.navigationType === "reload" ||
            event.formData ||
            event.downloadRequest
        ) return;
        const url = new URL(event.destination.url);
        if (supported(url)) {
            event.preventDefault();
            navigate(url);
        }
    });
    window.addEventListener("popstate", () => supported(new URL(location.href)) ? navigate(new URL(location.href), false) : location.reload());
    window.addEventListener("pagehide", () => {
        cancel();
        PageRuntime.unmount();
    });
    const start = () => navigate(new URL(location.href), false, true);
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start, { once: true }); else start();
})();
