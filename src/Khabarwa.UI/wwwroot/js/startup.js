(() => {
    const boot = document.getElementById("kw-boot");
    const message = document.getElementById("kw-boot-message");
    const retry = document.getElementById("kw-boot-retry");
    const show = text => { if (boot?.isConnected && message && retry) { message.textContent = text; retry.hidden = false; } };
    retry?.addEventListener("click", () => location.reload());
    const timer = setTimeout(() => show("लोड होने में थोड़ा अधिक समय लग रहा है।"), 20000);
    Promise.resolve().then(() => {
        if (!window.Blazor?.start) throw new Error("Blazor runtime unavailable");
        return window.Blazor.start();
    }).then(() => clearTimeout(timer)).catch(error => {
        clearTimeout(timer);
        console.error("Khabarwa startup failed", error);
        show("खबरवा शुरू नहीं हो सका। फिर कोशिश करें।");
    });
})();
