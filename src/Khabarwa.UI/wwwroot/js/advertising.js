// CMP integration is deliberately absent by default. Only a real, deployment-specific
// consent provider may supply canLoadAds(); no default consent or user tracking here.
const mounted = new WeakMap();
let publisher = null;
let loader = null;

function load(client) {
    if (publisher && publisher !== client) return Promise.reject(new Error("Publisher changed"));
    if (loader) return loader;
    publisher = client;
    loader = new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.async = true;
        script.crossOrigin = "anonymous";
        script.src = "https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js?client=" + encodeURIComponent(client);
        script.onload = resolve;
        script.onerror = reject;
        document.head.appendChild(script);
    });
    return loader;
}

export async function mount(host, client, unit) {
    if (!(host instanceof HTMLElement) || mounted.has(host) ||
        !/^ca-pub-[0-9]{16}$/.test(client) || !/^[0-9]{1,32}$/.test(unit)) return;
    const state = { cancelled: false };
    mounted.set(host, state);
    const consent = window.khabarwaAdvertisingConsent;
    if (typeof consent?.canLoadAds !== "function") return;
    try {
        if (await consent.canLoadAds() !== true || state.cancelled || !host.isConnected || host.clientWidth <= 0) return;
        await load(client);
        if (await consent.canLoadAds() !== true || state.cancelled || !host.isConnected || host.clientWidth <= 0) return;
        const label = document.createElement("div");
        label.className = "mt-4 text-xs text-slate-500";
        label.textContent = "विज्ञापन";
        const ins = document.createElement("ins");
        ins.className = "adsbygoogle";
        ins.style.display = "block";
        ins.dataset.adClient = client;
        ins.dataset.adSlot = unit;
        ins.dataset.adFormat = "auto";
        ins.dataset.fullWidthResponsive = "true";
        host.replaceChildren(label, ins);
        (window.adsbygoogle = window.adsbygoogle || []).push({});
    } catch {
        if (host.isConnected) host.replaceChildren();
    }
}

export function unmount(host) {
    if (!(host instanceof HTMLElement)) return;
    const state = mounted.get(host);
    if (state) state.cancelled = true;
    mounted.delete(host);
    host.replaceChildren();
}
