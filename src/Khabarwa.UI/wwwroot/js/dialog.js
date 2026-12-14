const drawerState = new WeakMap();
const closeTimeoutMs = 300;

function registerDrawer(element) {
    const state = { pointerId: null, closePromise: null };
    drawerState.set(element, state);
    const outside = event => {
        if (event.target !== element) return false;
        const rect = element.getBoundingClientRect();
        return event.clientX < rect.left || event.clientX > rect.right
            || event.clientY < rect.top || event.clientY > rect.bottom;
    };
    element.addEventListener("pointerdown", event => {
        state.pointerId = event.isPrimary && event.button === 0 && outside(event) ? event.pointerId : null;
    });
    element.addEventListener("pointercancel", () => { state.pointerId = null; });
    element.addEventListener("pointerup", event => {
        const dismiss = state.pointerId === event.pointerId && outside(event);
        state.pointerId = null;
        if (dismiss && !state.closePromise) element.querySelector("[data-dialog-dismiss]")?.click();
    });
    return state;
}

export function syncDialog(element, open, drawer = false) {
    if (!element || !element.isConnected) return;
    if (drawer && !drawerState.has(element)) registerDrawer(element);
    if (open && !element.open) element.showModal();
    else if (!open && element.open) {
        if (drawer) return closeDrawer(element);
        element.close();
    }
}

export function closeDrawer(element) {
    const state = drawerState.get(element);
    if (!state || !element.open) return Promise.resolve();
    if (!state.closePromise) {
        element.dataset.closing = "";
        const current = getComputedStyle(element).animationName;
        const animations = current === "kw-drawer-out"
            ? element.getAnimations().filter(animation => animation.animationName === current) : [];
        let timeout;
        const finished = Promise.allSettled(animations.map(animation => animation.finished));
        const limit = new Promise(resolve => { timeout = setTimeout(resolve, closeTimeoutMs); });
        state.closePromise = Promise.race([finished, limit]).then(() => {
            clearTimeout(timeout);
            if (element.open) element.close();
            delete element.dataset.closing;
            state.closePromise = null;
        });
    }
    return state.closePromise;
}
