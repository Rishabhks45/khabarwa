export function syncDialog(element, open) {
    if (!element || !element.isConnected) return;
    if (open && !element.open) element.showModal();
    else if (!open && element.open) element.close();
}
