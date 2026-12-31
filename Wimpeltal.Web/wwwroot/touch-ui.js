// A1: finger-sized controls follow the input device, not the window width.
// `html.touch-ui` is set for a coarse primary pointer and for every device
// class other than "pc" (index.html), e.g. an iPad with a trackpad. A PC
// with a mouse keeps the compact desktop layout, also at tablet widths.
const root = document.documentElement;
const coarse = matchMedia("(pointer: coarse)");

function sync() {
    root.classList.toggle("touch-ui", coarse.matches || window.wimpeltalDevice?.mobile === true);
}
sync();
coarse.addEventListener?.("change", sync);

export function touchUi() { return root.classList.contains("touch-ui"); }

// Input-device hints (A9): a hint is offered only where that input exists.
export function hasKeyboardHints() {
    return !touchUi() || matchMedia("(any-pointer: fine)").matches;
}

// Scroll only the dialog. For tall sections keep the heading in view.
export function revealMenuSection(section, end = section, behavior = "smooth") {
    let panel = section.closest(".game-menu, #touch-setup > section, #touch-setup .mission-list");
    if (panel && getComputedStyle(panel).display === "contents") panel = section.closest(".setup-realm, .setup-world");
    if (!panel || panel.scrollHeight <= panel.clientHeight) return;
    const top = panel.getBoundingClientRect().top + panel.clientTop;
    const style = getComputedStyle(panel);
    // On short screens the result buttons stay over the scrolling content.
    const footer = panel.querySelector(":scope > footer");
    const covered = footer && getComputedStyle(footer).position === "sticky"
        ? footer.getBoundingClientRect().height : 0;
    const start = section.getBoundingClientRect().top - top - parseFloat(style.paddingTop);
    const bottom = end.getBoundingClientRect().bottom - top - panel.clientHeight + covered + parseFloat(style.paddingBottom);
    const distance = Math.min(start, bottom);
    if (distance > 0) panel.scrollBy({
        top: Math.ceil(distance),
        behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "instant" : behavior
    });
}
