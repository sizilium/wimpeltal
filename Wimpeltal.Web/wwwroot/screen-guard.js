// Two rules for playing full screen: only the world zooms, never the page, and
// the screen does not switch itself off during a match.

// touch-action (wimpeltal.css) and the viewport line stop the pinch where they
// are honoured. Safari ignores the viewport line for fingers, but asks here first.
export function keepPageScale() {
    for (const name of ["gesturestart","gesturechange"])
        document.addEventListener(name,event => event.preventDefault(),{passive:false});
    // A pinch on a trackpad arrives as a wheel with Ctrl. The world handles its own.
    window.addEventListener("wheel",event => {
        if (event.ctrlKey && !event.defaultPrevented) event.preventDefault();
    },{passive:false});
}

export function keepScreenOn(wanted) {
    if (!navigator.wakeLock) return;
    let lock, asking = false;
    async function check() {
        const want = !document.hidden && wanted();
        if (!want) {
            lock?.release().catch(() => {});
            lock = null;
            return;
        }
        if (asking || lock && !lock.released) return;
        asking = true;
        // Refused in low power mode, or before the first touch: the next check asks again.
        try { lock = await navigator.wakeLock.request("screen"); } catch {}
        asking = false;
    }
    setInterval(check,5000);
    document.addEventListener("visibilitychange",check);
    // Some browsers grant it only while handling a touch or a key.
    for (const name of ["pointerup","keyup"]) window.addEventListener(name,check,{capture:true,passive:true});
}
