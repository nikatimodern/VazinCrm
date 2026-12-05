(() => {
    const root = document.getElementById("hrEmployeeWorkspace");
    if (!root) return;

    const signal = window.PageRuntime?.current?.signal;
    const defaultCenter = { lat: 35.6892, lng: 51.3890 };

    function loadGoogleMaps(key) {
        if (window.google?.maps?.Map) return Promise.resolve(window.google.maps);
        if (window.hrGoogleMapsLoading) return window.hrGoogleMapsLoading;

        const url = new URL("https://maps.googleapis.com/maps/api/js");
        url.search = new URLSearchParams({
            key, loading: "async", callback: "hrGoogleMapsReady", language: "fa"
        });
        const script = document.createElement("script");
        script.src = url.href;
        script.async = true;

        const previousAuthFailure = window.gm_authFailure;
        window.gm_authFailure = () => {
            document.dispatchEvent(new Event("hr-google-maps-auth-failed"));
            previousAuthFailure?.();
        };

        window.hrGoogleMapsLoading = new Promise((resolve, reject) => {
            window.hrGoogleMapsReady = () => {
                delete window.hrGoogleMapsReady;
                resolve(window.google.maps);
            };
            script.onerror = () => {
                script.remove();
                delete window.hrGoogleMapsReady;
                delete window.hrGoogleMapsLoading;
                window.gm_authFailure = previousAuthFailure;
                reject(new Error("Google Maps failed to load."));
            };
            document.head.append(script);
        });
        return window.hrGoogleMapsLoading;
    }

    for (const picker of root.querySelectorAll(".hr-location")) {
        if (picker.dataset.initialized) continue;
        picker.dataset.initialized = "true";

        const latitude = picker.querySelector('[name="Latitude"]');
        const longitude = picker.querySelector('[name="Longitude"]');
        const toggle = picker.querySelector("[data-hr-map-open]");
        const panel = picker.querySelector("[data-hr-map-panel]");
        const canvas = picker.querySelector("[data-hr-map-canvas]");
        const label = picker.querySelector("[data-hr-map-value]");
        const load = picker.querySelector("[data-hr-map-load]");
        const status = picker.querySelector("[data-hr-map-status]");
        const key = picker.dataset.googleMapsKey?.trim();
        let marker;
        let mapClick;
        let authFailed = false;

        function selectedPoint() {
            if (latitude.value === "" || longitude.value === "") return null;
            return { lat: Number(latitude.value), lng: Number(longitude.value) };
        }

        function updateSelection() {
            const point = selectedPoint();
            label.textContent = point ? latitude.value + ", " + longitude.value : "موقعیتی انتخاب نشده";
            marker?.setPosition(point);
            marker?.setVisible(Boolean(point));
        }

        toggle.addEventListener("click", () => {
            panel.hidden = !panel.hidden;
            toggle.setAttribute("aria-expanded", String(!panel.hidden));
        });
        picker.querySelector("[data-hr-map-clear]").addEventListener("click", () => {
            latitude.value = "";
            longitude.value = "";
            updateSelection();
        });

        if (!key) {
            load.hidden = true;
            status.textContent = "کلید Google Maps در تنظیمات برنامه وارد نشده است.";
        }

        document.addEventListener("hr-google-maps-auth-failed", () => {
            authFailed = true;
            mapClick?.remove();
            canvas.hidden = true;
            load.hidden = true;
            status.textContent = "Google Maps کلید این سایت را نپذیرفت.";
        }, { signal });

        load.addEventListener("click", async () => {
            load.disabled = true;
            status.textContent = "در حال بارگذاری نقشه…";
            try {
                const maps = await loadGoogleMaps(key);
                if (signal?.aborted || !picker.isConnected || authFailed) return;

                const point = selectedPoint();
                canvas.hidden = false;
                const map = new maps.Map(canvas, {
                    center: point ?? defaultCenter,
                    zoom: point ? 16 : 12,
                    clickableIcons: false,
                    streetViewControl: false,
                    fullscreenControl: false,
                    draggableCursor: "crosshair"
                });
                marker = new maps.Marker({ map, clickable: false });
                mapClick = map.addListener("click", ({ latLng }) => {
                    if (!latLng) return;
                    latitude.value = latLng.lat().toFixed(6);
                    longitude.value = latLng.lng().toFixed(6);
                    updateSelection();
                });
                updateSelection();
                load.hidden = true;
                status.textContent = "برای انتخاب موقعیت، روی نقشه کلیک کنید.";
            } catch {
                canvas.hidden = true;
                status.textContent = "بارگذاری Google Maps انجام نشد. دوباره تلاش کنید.";
            } finally {
                load.disabled = false;
            }
        });
        signal?.addEventListener("abort", () => {
            mapClick?.remove();
            marker?.setMap(null);
        }, { once: true });
        updateSelection();
    }
})();
