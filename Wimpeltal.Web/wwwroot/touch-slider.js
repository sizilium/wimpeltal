// A2: the same finger behaviour for every range control in the menus.
// - A drag that starts anywhere on the 44 px control follows the finger,
//   also outside the track, and never scrolls the page or the dialog.
// - A tap sets the value at that place.
// - A vertical swipe that starts on the control scrolls the dialog instead.
// - Every different value is sent once ("input"), "change" once at the end.
// Mouse, pen and keyboard keep the native range behaviour.
const moveSlop = 8;

function scrollParent(node) {
    for (let el = node.parentElement; el; el = el.parentElement) {
        const style = getComputedStyle(el);
        if (/(auto|scroll)/.test(style.overflowY) && el.scrollHeight > el.clientHeight) return el;
    }
    return null;
}

// Use the native step for mouse, keyboard and the touch calculation below.
export function percentSlider(input) {
    input.type = "range";
    input.min = 0;
    input.max = 100;
    input.step = 5;
    return fingerSlider(input);
}

export function fingerSlider(input) {
    if (!input || input.dataset.finger) return input;
    input.dataset.finger = "true";
    let finger, initial, startX, startY, lastY, mode, scroller;
    function valueAt(x) {
        const rect = input.getBoundingClientRect();
        const min = Number(input.min || 0), max = Number(input.max || 100);
        const step = Number(input.step) > 0 ? Number(input.step) : 1;
        // Leave room for the thumb so both ends are reachable.
        const inset = Math.min(10, rect.width / 4);
        let fraction = Math.max(0, Math.min(1, (x - rect.left - inset) / Math.max(1, rect.width - 2 * inset)));
        if (getComputedStyle(input).direction === "rtl") fraction = 1 - fraction;
        return Math.min(max, Math.max(min, min + Math.round(fraction * (max - min) / step) * step));
    }
    function set(x) {
        const value = valueAt(x);
        if (input.valueAsNumber === value) return;
        input.value = String(value);
        input.dispatchEvent(new Event("input", {bubbles:true}));
    }
    const own = list => Array.from(list).find(touch => touch.identifier === finger);
    input.addEventListener("touchstart", event => {
        if (finger !== undefined || event.touches.length !== 1 || input.disabled) return;
        event.preventDefault();
        const touch = event.touches[0];
        finger = touch.identifier;
        initial = input.value;
        startX = touch.clientX;
        startY = lastY = touch.clientY;
        mode = null;
        scroller = scrollParent(input);
    }, {passive:false});
    input.addEventListener("touchmove", event => {
        const touch = own(event.touches);
        if (!touch) return;
        event.preventDefault();
        if (!mode) {
            const dx = touch.clientX - startX, dy = touch.clientY - startY;
            if (Math.max(Math.abs(dx), Math.abs(dy)) < moveSlop) return;
            mode = Math.abs(dx) >= Math.abs(dy) ? "drag" : "scroll";
        }
        if (mode === "drag") set(touch.clientX);
        else if (scroller) scroller.scrollTop -= touch.clientY - lastY;
        lastY = touch.clientY;
    }, {passive:false});
    input.addEventListener("touchend", event => {
        const touch = own(event.changedTouches);
        if (!touch) return;
        event.preventDefault();
        if (!mode) set(touch.clientX);
        finger = undefined;
        if (mode !== "scroll" && input.value !== initial)
            input.dispatchEvent(new Event("change", {bubbles:true}));
    }, {passive:false});
    input.addEventListener("touchcancel", () => { finger = undefined; });
    return input;
}
