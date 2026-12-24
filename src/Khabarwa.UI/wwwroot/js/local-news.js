// Coordinates are used only in this document. Only the selected district slug persists.
(() => {
    const key = "khabarwa.local-district";
    const attemptKey = "khabarwa.local-district-attempt";
    let boundaries;

    function findDistrict(latitude, longitude, accuracy, data) {
        if (![latitude, longitude, accuracy].every(Number.isFinite) ||
            accuracy < 0 || accuracy > 5000 || latitude < 23.5 || latitude > 31.5 ||
            longitude < 77 || longitude > 89) return "";

        const qx = longitude * 10000, qy = latitude * 10000;
        const xScale = 11.132 * Math.cos(latitude * Math.PI / 180), yScale = 11.132;
        let match = "";
        let nearestDistSq = 25000 ** 2;

        for (const [slug, polygons] of Object.entries(data)) {
            for (const polygon of polygons) {
                let inside = false;
                for (const ring of polygon) {
                    let rx = 0, ry = 0, x0, y0;
                    for (let i = 0; i < ring.length; i += 2) {
                        rx += ring[i];
                        ry += ring[i + 1];
                        const x1 = (rx - qx) * xScale, y1 = (ry - qy) * yScale;
                        if (i > 0) {
                            if ((y0 > 0) !== (y1 > 0) && x0 + (x1 - x0) * (-y0) / (y1 - y0) > 0)
                                inside = !inside;
                            const dx = x1 - x0, dy = y1 - y0, lengthSquared = dx * dx + dy * dy;
                            if (lengthSquared > 0) {
                                const t = Math.max(0, Math.min(1, -(x0 * dx + y0 * dy) / lengthSquared));
                                const distSq = (x0 + t * dx) ** 2 + (y0 + t * dy) ** 2;
                                if (distSq < nearestDistSq) {
                                    nearestDistSq = distSq;
                                }
                            }
                        }
                        x0 = x1; y0 = y1;
                    }
                }
                if (inside) {
                    if (match && match !== slug) return "";
                    match = slug;
                }
            }
        }
        // Only select a district when the reported position and accuracy circle fit inside it.
        return match && nearestDistSq > Math.max(accuracy, 50) ** 2 ? match : "";
    }

    function getPosition() {
        return new Promise((resolve, reject) =>
            navigator.geolocation.getCurrentPosition(resolve, reject,
                { enableHighAccuracy: false, timeout: 8000, maximumAge: 60000 }));
    }

    async function detect() {
        if (!globalThis.isSecureContext || !navigator.geolocation) return "unsupported";
        let permission;
        try { permission = (await navigator.permissions?.query({ name: "geolocation" }))?.state; }
        catch { /* Some browsers do not expose geolocation permission state. */ }
        if (permission === "denied") return "denied";
        if (permission !== "granted") {
            try {
                if (sessionStorage.getItem(attemptKey)) return "unavailable";
                sessionStorage.setItem(attemptKey, "1");
            } catch { /* Storage may be unavailable. The layout limits attempts per visit. */ }
        }
        let position;
        try { position = await getPosition(); }
        catch (error) { return error?.code === 1 ? "denied" : "unavailable"; }

        try {
            boundaries ??= fetch(new URL("geo/bihar-districts.json?v=20261212a", document.baseURI),
                { signal: AbortSignal.timeout(5000) })
                .then(response => {
                    if (!response.ok) throw new Error("District data unavailable");
                    return response.json();
                }).catch(error => { boundaries = undefined; throw error; });
            const { latitude, longitude, accuracy } = position.coords;
            const district = findDistrict(latitude, longitude, accuracy, await boundaries);
            return district ? "district:" + district : "unmatched";
        } catch { return "unavailable"; }
    }

    globalThis.khabarwaLocalNews = Object.freeze({
        detect,
        getPreference() {
            try { return localStorage.getItem(key) || ""; } catch { return ""; }
        },
        setPreference(slug) {
            try {
                if (slug) localStorage.setItem(key, slug);
                else localStorage.removeItem(key);
            } catch { /* Manual choice still works without storage. */ }
        }
    });
})();
