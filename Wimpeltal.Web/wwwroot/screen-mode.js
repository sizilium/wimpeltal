// iPadOS reserves downward drags for leaving native fullscreen even when
// touchmove is cancelled. Its desktop UA can look like a Mac with touch.
// The device class comes from index.html (window.wimpeltalDevice), so the
// screen mode, the graphics budget and the diagnostics agree on one answer.
const device = window.wimpeltalDevice;
export const isIPad = device ? device.ipad : /iPad/.test(navigator.userAgent) || navigator.platform === "iPad" ||
    (navigator.maxTouchPoints > 1 && (navigator.platform === "MacIntel" || /Macintosh/.test(navigator.userAgent)));
export const installed = navigator.standalone === true ||
    matchMedia("(display-mode: standalone), (display-mode: fullscreen)").matches;
// Use the launch mode, not the fullscreen state after a gesture in a tab.
export const homeScreenApp = installed && (navigator.standalone === true || device?.mobile);
const quitNote = document.getElementById("quit-note");
export const appAtRest = () => homeScreenApp && quitNote && !quitNote.hidden;

const stage = document.getElementById("stage");
const root = document.documentElement;
// Standalone desktop/Android windows can still have system bars to hide.
const ua = navigator.userAgent;
const iphone = device ? device.iphone : !isIPad && /\biPhone\b/.test(ua);
export const iphoneSafari = iphone && !installed && /Version\/[^ ]+ Mobile\/[^ ]+ Safari\//.test(ua) &&
    !/CriOS|FxiOS|EdgiOS|OPiOS|DuckDuckGo|GSA\//.test(ua);
const fixed = isIPad || iphoneSafari || (iphone && installed) || matchMedia("(display-mode: fullscreen)").matches;
const standard = typeof stage.requestFullscreen === "function" && typeof document.exitFullscreen === "function";
const prefixed = typeof stage.webkitRequestFullscreen === "function" && typeof document.webkitExitFullscreen === "function";
const supported = standard ? document.fullscreenEnabled !== false : prefixed && document.webkitFullscreenEnabled !== false;
const nativeElement = () => document.fullscreenElement || document.webkitFullscreenElement;
const fitted = () => root.classList.contains("window-fit");
export const expanded = () => nativeElement() === stage || fitted();

let pending = false;
let fallback = false;

function sync() {
    stage.classList.toggle("native-fullscreen", nativeElement() === stage);
    document.dispatchEvent(new Event("wimpeltal-screen"));
}

function fit(enabled) {
    root.classList.toggle("window-fit", enabled);
    fallback = enabled && !fixed;
    sync();
}

export function installScreenMode() {
    if (fixed) root.classList.add("window-fit");
    document.addEventListener("fullscreenchange", sync);
    if (!standard) document.addEventListener("webkitfullscreenchange", sync);
    stage.addEventListener("webkitfullscreenerror", () => {
        if (!fixed && !standard && !nativeElement()) fit(true);
    });
    document.addEventListener("keydown", event => {
        const toggle = event.key === "F11" && !fixed;
        const exit = event.key === "Escape" && fallback && !stage.querySelector("dialog[open]");
        if (!toggle && !exit) return;
        event.preventDefault();
        event.stopPropagation();
        if (!event.repeat) setExpanded(!expanded());
    }, true);
}

export function syncScreenControl(input, nativeLabel, fitLabel) {
    input.parentNode.hidden = fixed;
    input.checked = expanded();
    input.previousElementSibling.textContent = supported && !fallback ? nativeLabel : fitLabel;
}

// Call the native method in the input event itself to keep user activation.
// Older WebKit returns void. Its change event is the source of truth.
export async function setExpanded(enabled) {
    if (fixed || pending || enabled === expanded()) return;
    if (!supported || fallback) return fit(enabled);
    pending = true;
    try {
        if (enabled) {
            if (standard) await stage.requestFullscreen({navigationUI: "hide"});
            else await stage.webkitRequestFullscreen();
        } else if (nativeElement() === stage) {
            if (standard) await document.exitFullscreen();
            else await document.webkitExitFullscreen();
        }
    } catch {
        if (enabled && !nativeElement()) fit(true);
        else sync();
    } finally {
        pending = false;
    }
}
