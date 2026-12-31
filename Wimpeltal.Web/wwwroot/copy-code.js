// Keep the accessible name and the touch target stable during confirmation.
export function copyCode(button, code, label) {
    button.type = "button";
    button.title = label;
    button.setAttribute("aria-label", label);
    button.innerHTML = `<svg aria-hidden="true" width="22" height="22" viewBox="0 0 24 24" fill="none"
        stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" style="vertical-align:middle">
        <path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/>
        <rect x="8" y="8" width="13" height="14" rx="2"/></svg>`;
    const icon = button.firstElementChild;
    const drawing = icon.innerHTML;
    let timer;
    button.onclick = async () => {
        try {
            await navigator.clipboard.writeText(code.value ?? code.textContent);
            if (!icon.isConnected) return;
            clearTimeout(timer);
            icon.innerHTML = '<path d="m4 12 5 5 11-11"/>';
            timer = setTimeout(() => { icon.innerHTML = drawing; },1500);
        } catch {
            if (code.select) { code.focus(); code.select(); }
            else window.getSelection().selectAllChildren(code);
        }
    };
}
