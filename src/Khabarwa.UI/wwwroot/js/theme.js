// Runs before CSS and Blazor, preventing a light-theme startup flash.
(() => {
    const key = "khabarwa.theme";
    const valid = value => ["light", "dark", "system"].includes(value);
    const media = window.matchMedia("(prefers-color-scheme: dark)");
    function read() {
        try { const value = localStorage.getItem(key); return valid(value) ? value : "light"; }
        catch { return "light"; }
    }
    let preference = read();
    let nextId = 1;
    const listeners = new Map();
    const resolve = () => preference === "system" ? (media.matches ? "dark" : "light") : preference;
    function apply() {
        const resolved = resolve();
        document.documentElement.dataset.theme = resolved;
        document.documentElement.dataset.themePreference = preference;
        document.documentElement.style.colorScheme = resolved;
        for (const callback of listeners.values()) {
            try { callback(resolved); } catch { /* ignore disposed subscribers */ }
        }
    }
    apply();
    media.addEventListener("change", () => { if (preference === "system") apply(); });
    window.addEventListener("storage", event => { if (event.key === key || event.key === null) { preference = read(); apply(); } });
    window.khabarwaTheme = {
        get: () => preference,
        resolved: resolve,
        set: value => {
            if (!valid(value)) return preference;
            preference = value;
            try { localStorage.setItem(key, value); } catch { /* in-memory preference remains usable */ }
            apply();
            return preference;
        },
        toggle: () => window.khabarwaTheme.set(resolve() === "dark" ? "light" : "dark"),
        subscribe: dotNetRef => {
            const id = nextId++;
            listeners.set(id, resolved => { dotNetRef?.invokeMethodAsync("OnThemeChanged", resolved)?.catch(() => listeners.delete(id)); });
            return id;
        },
        unsubscribe: id => { listeners.delete(id); }
    };
})();
