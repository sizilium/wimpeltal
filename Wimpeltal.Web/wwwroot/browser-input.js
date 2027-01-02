import { shipTap, orderShip, previewVoyage } from "./ship-ui.js";
import { siegeTap, previewSiegeRoute, orderSelectedSiege } from "./siege-ui.js";
import { targeting, setSurvey, dispatchSurvey, coopKey } from "./hud.js";
// A secondary click invokes a context action only after release, never during a pan.
export function installGameInput(canvas, point, input, invoke, resumeAudio, fullscreen, focusTools, showRank) {
    installKeyboardViewport(canvas.parentElement);
    installRotationReset(canvas.parentElement);
    const pressed = new Set();
    const systemKeys = ["Escape", "PageUp", "PageDown", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "F5", "F6"];
    const special = { Enter: 10, Backspace: 8, Delete: 24 };
    let right, left;

    // Survey pins are buttons over the terrain. Share the canvas gesture
    // recogniser so a pan or pinch starting on a pin never cancels an order.
    function onWorld(type, listener, options) {
        canvas.parentElement.addEventListener(type, event => {
            if (event.target === canvas || event.target.matches(".survey-marker")) listener(event);
        }, options);
    }

    function keyboard(event, tabAction = 0) {
        const enabled = !event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey;
        const axis = (positive, negative) => enabled ? Number(pressed.has(positive)) - Number(pressed.has(negative)) : 0;
        invoke("Keyboard", axis("KeyD", "KeyA"), axis("KeyS", "KeyW"), tabAction);
        if (tabAction) coopKey(tabAction);
    }
    canvas.addEventListener("keydown", event => {
        if (event.metaKey) {
            // macOS sends no keyup for a letter released while Cmd is held.
            if (pressed.size) {
                pressed.clear();
                keyboard(event, 4);
            }
            return;
        }
        if (event.key === "Escape" && targeting()) {
            event.preventDefault();
            setSurvey(false);
            return;
        }
        if (event.key === "F6" && event.ctrlKey && !event.altKey && !event.shiftKey) {
            event.preventDefault();
            if (!event.repeat) focusTools();
            return;
        }
        if (event.key === "Tab" && canvas.classList.contains("main-menu") && !document.fullscreenElement)
            return;
        resumeAudio();
        pressed.add(event.code);
        const mod = Number(event.shiftKey) | (Number(event.ctrlKey) << 1) | (Number(event.altKey) << 2);
        let tabAction = mod & 6 ? 4 : 0;
        if (event.key === "Tab" && !event.repeat) {
            if (event.ctrlKey) tabAction = 5;
            else if (!event.altKey) tabAction = event.shiftKey ? 2 : 1;
        }
        keyboard(event, tabAction);
        if (!mod && !event.repeat && ["9","0","p","P"," "].includes(event.key) &&
            !invoke("EditingText") && coopKey(0, event.key)) {
            event.preventDefault();
            return;
        }
        if (event.key === "Tab") {
            event.preventDefault();
            return;
        }
        // Continuous panning and held Tab already use the pressed state above.
        // Repeated characters belong to a focused name field, never a toggle.
        if (event.repeat && (event.key === "F5" || event.key === "F6" ||
            ((event.key.length === 1 || event.key === "Enter") && !invoke("EditingText")))) {
            event.preventDefault();
            return;
        }
        const key = systemKeys.indexOf(event.key);
        if (key >= 0) {
            event.preventDefault();
            if (!(event.key === "Escape" && event.repeat)) input(6, undefined, key, key === 1 || key === 2 ? mod : 0);
        } else if (event.ctrlKey && event.code === "KeyF") {
            event.preventDefault();
            if (!event.repeat) fullscreen();
        } else if (event.key === "Pause" ||
            (event.key === " " && !mod && !event.isComposing &&
             !canvas.classList.contains("main-menu") && !invoke("EditingText"))) {
            event.preventDefault();
            if (!event.repeat) input(5, undefined, 112, 0);
        } else {
            const text = !(mod & 6) || event.getModifierState("AltGraph");
            const code = special[event.key] ?? (text && event.key.length === 1 ? event.key.charCodeAt(0) : 0);
            if (code && input(5, undefined, code, mod)) event.preventDefault();
        }
    });
    canvas.addEventListener("keyup", event => {
        if (event.key === "Tab" && !pressed.has(event.code)) return;
        pressed.delete(event.code);
        keyboard(event, event.key === "Tab" ? (event.ctrlKey || event.altKey || event.shiftKey ? 4 : 3) : 0);
    });

    // The world receives a press and its committed action together on release.
    // Road tracing already consumes the press, including the final step.
    function primary(p) {
        const tracing = document.querySelector('[data-hud="build"][data-action-code="BuildRoadStarred"]');
        input(0,p,0,0,1);
        if (!tracing && document.activeElement === canvas) input(1,p,0,0,1);
    }
    // Call only after a click or tap has been distinguished from a pan or
    // pinch. A survey consumes the primary click and a context click cancels it.
    function useWorldTools(p, marker) {
        invoke("HudAction", "world");
        if (marker) {
            if (marker.isConnected && invoke("CancelSurvey", Number(marker.dataset.worker)))
                dispatchSurvey("cancelled");
            else setSurvey(false);
            return true;
        }
        if (!targeting()) {
            if (shipTap(p,invoke)) { siegeTap(null,invoke); return true; }
            return siegeTap(p,invoke);
        }
        if (p) dispatchSurvey(invoke("SurveyAt", p[0], p[1]));
        else setSurvey(false);
        return true;
    }
    function grabCursor(p) {
        return !targeting() && !canvas.classList.contains("main-menu") && invoke("CursorDrag", ...p, true) >= 0;
    }
    onWorld("contextmenu", event => event.preventDefault());
    onWorld("click", event => {
        // Keyboard and assistive activation. Pointer presses finish below.
        if (!event.detail && event.target !== canvas) {
            canvas.focus({preventScroll:true});
            useWorldTools(null, event.target);
        }
    });
    // Some browsers emit a normal click after an overlapping press. Cancel the
    // entire gesture across the canvas, HUD and dialogs, even if the pointer
    // crossed from one of them to another. Keyboard clicks have detail zero.
    let interrupted = false;
    window.addEventListener("mousedown", event => {
        if (event.button !== 0 && event.button !== 2) return;
        interrupted = (event.buttons & 3) === 3;
        if (!interrupted) return;
        if (right) input(7);
        right = left = null;
        event.preventDefault();
        event.stopImmediatePropagation();
    }, true);
    function suppressInterruptedClick(event) {
        if (!interrupted || !event.detail) return;
        event.preventDefault();
        event.stopImmediatePropagation();
    }
    window.addEventListener("click", suppressInterruptedClick, true);
    window.addEventListener("auxclick", suppressInterruptedClick, true);
    onWorld("mousedown", event => {
        if (event.button !== 0 && event.button !== 2) return;
        if (event.target !== canvas) event.preventDefault();
        canvas.focus();
        resumeAudio();
        const p = point(event);
        if (event.button === 2) {
            right = { origin: p, last: p, x: event.clientX, y: event.clientY, moved: false };
            input(0, p, 0, 0, 3);
        } else left = {origin:p, target:event.target, x:event.clientX, y:event.clientY};
    });
    canvas.addEventListener("pointermove", event => {
        if(event.pointerType==="mouse" && !event.buttons){ previewSiegeRoute(()=>point(event)); previewVoyage(()=>point(event)); }
    });
    canvas.addEventListener("pointerleave",()=>{ previewSiegeRoute(null); previewVoyage(null); });
    window.addEventListener("mousemove", event => {
        if (left?.carry) {
            if (event.buttons & 1) invoke("CursorDrag", ...point(event), false);
            else left = null;
        } else if (left && Math.hypot(event.clientX-left.x, event.clientY-left.y) >= 8) {
            // Dragging the build cursor moves it, any other press ends here.
            if (left.target === canvas && grabCursor(left.origin)) left.carry = true;
            else left = null;
        }
        if (!right) return;
        if (!(event.buttons & 2)) { right = null; input(7); return; }
        if (!right.moved) {
            // Ignore mouse jitter in CSS pixels. Retain the full first displacement.
            if (Math.hypot(event.clientX - right.x, event.clientY - right.y) < 3) return;
            right.moved = true;
        }
        const p = point(event);
        const dx = p[0] - right.last[0], dy = p[1] - right.last[1];
        right.last = p;
        if (!dx && !dy) return;
        input(4, right.origin, dx, dy, 3);
    });
    window.addEventListener("mouseup", event => {
        if (event.button === 2 && right) {
            input(7);
            if (!right.moved && event.target === canvas &&
                Math.hypot(event.clientX - right.x, event.clientY - right.y) < 3) {
                if ((targeting() || !orderShip(right.origin) && !orderSelectedSiege(right.origin)) && !useWorldTools()) input(3,right.origin,0,0,1);
            }
            right = null;
        } else if (event.button === 0 && left) {
            const {origin,target,carry} = left;
            left = null;
            if (carry) return;
            if (event.target !== target) return;
            if (useWorldTools(origin, target !== canvas && target)) return;
            primary(origin);
        }
    });
    // Claim only touches on the world. Dialogs and save fields retain
    // native scrolling, selection and activation, including assistive clicks.
    let gesture = null, coast = 0;
    function stopCoasting() {
        cancelAnimationFrame(coast);
        coast = 0;
    }
    function glide({vx,vy,time}) {
        const now = performance.now();
        if (now - time > 80 || Math.hypot(vx,vy) < .24 ||
            matchMedia("(prefers-reduced-motion: reduce)").matches) return;
        let last = now;
        function frame(at) {
            const dt = Math.min(40, Math.max(0, at - last));
            last = at;
            const decay = Math.exp(-dt / 105);
            if (at-now > 340 || Math.hypot(vx,vy) < .04 ||
                !invoke("TouchPan",vx*105*(1-decay),vy*105*(1-decay))) return;
            vx *= decay;
            vy *= decay;
            coast = requestAnimationFrame(frame);
        }
        coast = requestAnimationFrame(frame);
    }
    for (const name of ["pointerdown","touchstart","wheel","keydown","resize","blur"])
        window.addEventListener(name,stopCoasting,{capture:true,passive:true});
    const grabDelay = 250;
    function pickUpCursor() {
        if (!gesture?.grab || gesture.pan) return;
        clearTimeout(gesture.grab);
        gesture.grab = null;
        if (!grabCursor(gesture.origin)) return;
        clearTimeout(gesture.hold);
        gesture.carry = true;
    }
    function cancelTouch() {
        clearTimeout(gesture?.hold);
        clearTimeout(gesture?.grab);
        gesture = null;
    }
    function midpoint(touches) {
        const a = point(touches[0]), b = point(touches[1]);
        return [(a[0]+b[0])/2, (a[1]+b[1])/2];
    }
    function span(touches) {
        return Math.hypot(touches[0].clientX - touches[1].clientX,
                          touches[0].clientY - touches[1].clientY);
    }
    onWorld("touchstart", event => {
        event.preventDefault();
        canvas.focus({preventScroll:true});
        resumeAudio();
        if (event.touches.length > 1) {
            const fresh = !gesture?.pan && !gesture?.pair && !gesture?.pinch &&
                (gesture ? performance.now() - gesture.since < 150 : event.changedTouches.length === 2);
            cancelTouch();
            if (event.touches.length === 2 && !canvas.classList.contains("main-menu")) {
                gesture = {pinch:span(event.touches), center:midpoint(event.touches),
                    since:performance.now(), distance:fresh ? 0 : Infinity};
            }
            return;
        }
        const finger = event.touches[0], p = point(finger);
        const since = performance.now();
        gesture = { origin:p, last:p, x:finger.clientX, y:finger.clientY, since, time:since, vx:0, vy:0 };
        if (event.target !== canvas) gesture.marker = event.target;
        else if (!targeting() && !canvas.classList.contains("main-menu")) {
            // Knights can move out from under the finger before a hold
            // completes. Snapshot the target without firing a world action.
            const hit = invoke("TooltipKey", ...p);
            const context = gesture.context = () => {
                const {x,y} = gesture;
                cancelTouch();
                if (hit?.startsWith("knight:")) showRank(x,y,hit);
                else if (!useWorldTools()) input(3,p,0,0,1);
            };
            gesture.hold = setTimeout(context,480);
            // A short hold on the build cursor picks it up. The long press on
            // whatever stands there then waits for a release without a move.
            gesture.startedAt = event.timeStamp;
            gesture.grab = setTimeout(pickUpCursor, grabDelay);
        }
    }, {passive:false});
    onWorld("touchmove", event => {
        event.preventDefault();
        if (!gesture) return;
        if ("pinch" in gesture) {
            if (event.touches.length !== 2) return;
            const next = span(event.touches), center = midpoint(event.touches);
            const [x,y] = gesture.center;
            gesture.distance += Math.abs(next-gesture.pinch) + Math.hypot(center[0]-x,center[1]-y);
            if (gesture.pinch >= 8 && next >= 8)
                invoke("TouchZoom",x,y,center[0],center[1],next/gesture.pinch);
            gesture.pinch = next;
            gesture.center = center;
            return;
        }
        const finger = event.touches[0];
        // Under load a queued move can beat the grab timer. Use the actual
        // contact interval so a held cursor doesn't pan the map instead.
        if (gesture.grab && !gesture.pan && event.timeStamp - gesture.startedAt >= grabDelay)
            pickUpCursor();
        if (gesture.carry) {
            if (!gesture.carried && Math.hypot(finger.clientX-gesture.x, finger.clientY-gesture.y) < 8) return;
            gesture.carried = true;
            invoke("CursorDrag", ...point(finger), false);
            return;
        }
        if (!gesture.pan) {
            if (Math.hypot(finger.clientX-gesture.x, finger.clientY-gesture.y) < 8) return;
            if (canvas.classList.contains("main-menu")) { cancelTouch(); return; }
            clearTimeout(gesture.hold);
            clearTimeout(gesture.grab);
            gesture.pan = true;
        }
        const next = point(finger);
        const dx = next[0]-gesture.last[0], dy = next[1]-gesture.last[1];
        if (gesture.pair) gesture.pair.distance += Math.hypot(dx,dy);
        const now = performance.now(), dt = Math.max(12,now-gesture.time);
        const speedLimit = Math.min(1, 2.2 * dt / Math.max(1, Math.hypot(dx,dy)));
        gesture.vx = .3 * gesture.vx + .7 * dx * speedLimit / dt;
        gesture.vy = .3 * gesture.vy + .7 * dy * speedLimit / dt;
        gesture.time = now;
        invoke("TouchPan",dx,dy);
        gesture.last = next;
    }, {passive:false});
    onWorld("touchend", event => {
        event.preventDefault();
        if (!gesture) return;
        if ("pinch" in gesture && event.touches.length === 1) {
            // The remaining finger may continue panning but must never place an object.
            const finger = event.touches[0];
            gesture = {pan:true, last:point(finger), vx:0, vy:0, time:performance.now(),
                       pair:gesture, x:finger.clientX, y:finger.clientY};
            return;
        }
        if (event.touches.length) return;
        if (gesture.carried) { cancelTouch(); return; }
        if (gesture.carry && performance.now()-gesture.since >= 480) { gesture.context(); return; }
        const tap = gesture;
        cancelTouch();
        const pair = tap.pair || ("pinch" in tap && tap);
        if (pair && pair.distance < 7 && performance.now()-pair.since < 260) {
            invoke("TouchZoom",...pair.center,...pair.center,0);
            return;
        }
        if (tap.pan) { glide(tap); return; }
        if (pair) return;
        const p = tap.origin;
        const end = event.changedTouches[0];
        if (end && Math.hypot(end.clientX-tap.x, end.clientY-tap.y) >= 8) return;
        if (useWorldTools(p, tap.marker)) return;
        primary(p);
    }, {passive:false});
    onWorld("touchcancel",cancelTouch);
    function reset() {
        stopCoasting();
        cancelTouch();
        pressed.clear();
        keyboard({}, 4);
        if (right) input(7);
        right = left = null;
    }
    canvas.addEventListener("blur", reset);
    window.addEventListener("resize",cancelTouch);
    installMenuSwipes();
    window.addEventListener("blur", reset);
    document.addEventListener("visibilitychange", () => { if (document.hidden) reset(); });
    // A mouse wheel sends one event per notch, a trackpad dozens of small ones
    // per swipe. The first event answers at once, then a step per notch or
    // per 100 px of travel. Pinching (ctrlKey) reports much smaller values.
    let travel = 0, wheeled = -Infinity;
    onWorld("wheel", event => {
        event.preventDefault();
        const delta = event.deltaY * ([1, 34, 400][event.deltaMode] ?? 1) * (event.ctrlKey ? 5 : 1);
        if (!delta) return;
        const pause = event.timeStamp - wheeled;
        wheeled = event.timeStamp;
        if (delta * travel < 0) travel = 0;
        travel += delta;
        if (pause < 150 && Math.abs(travel) < 100 && !(Math.abs(delta) >= 60 && pause >= 25)) return;
        travel = 0;
        input(8, point(event), 0, -Math.sign(delta));
    }, {passive: false});
}

// Horizontal navigation only on discrete pages. Native vertical scrolling,
// range controls and transport reordering retain ownership of their gestures.
function installMenuSwipes() {
    const host = document.getElementById("game-menus");
    let swipe;
    host.addEventListener("touchstart", event => {
        swipe = null;
        const panel = event.target.closest(".game-menu");
        if (!panel || event.touches.length !== 1 ||
            event.target.closest("input,select,textarea,label,.hub-close,.priority-order")) return;
        const tabs = panel.querySelector(".build-tabs:not([hidden]), .menu-tabs, .post-zones");
        if (!tabs) return;
        const finger = event.touches[0];
        swipe = {tabs,x:finger.clientX,y:finger.clientY};
    },{passive:true});
    host.addEventListener("touchmove", event => {
        if (!swipe) return;
        const finger = event.touches[0];
        const dx = Math.abs(finger.clientX - swipe.x), dy = Math.abs(finger.clientY - swipe.y);
        if (dy > 10 && dy > dx) swipe = null;
        else if (dx > 12 && dx > dy * 1.5 && event.cancelable) event.preventDefault();
    },{passive:false});
    host.addEventListener("touchcancel", () => { swipe = null; });
    host.addEventListener("touchend", event => {
        if (!swipe) return;
        const {tabs,x,y} = swipe;
        swipe = null;
        if (!tabs.getClientRects().length || event.touches.length) return;
        const finger = event.changedTouches[0];
        const dx = finger.clientX - x, dy = finger.clientY - y;
        if (Math.abs(dx) < Math.max(40, Math.abs(dy)*1.5)) return;
        if (event.cancelable) event.preventDefault();
        const pages = [...tabs.querySelectorAll("button:enabled:not([hidden])")];
        const index = pages.findIndex(tab => tab.getAttribute("aria-pressed") === "true");
        if (index >= 0) pages[index - Math.sign(dx)]?.click();
    },{passive:false});
}

// Turning a phone can leave the page of iOS scrolled or zoomed by a rest. The
// fixed stage is then drawn in one place and hit in another. The system reports
// its last step late, so put the page back a few times.
function installRotationReset(stage) {
    const viewport = window.visualViewport;
    let wide = innerWidth > innerHeight, timers = [];
    function settle() {
        // A text field brings its own shift (installKeyboardViewport).
        if (document.activeElement?.matches('textarea,input:not([type=range],[type=checkbox],[type=radio])')) return;
        window.scrollTo(0, 0);
        for (const node of [document.documentElement, document.body, stage]) node.scrollTop = node.scrollLeft = 0;
        const meta = document.querySelector('meta[name=viewport]');
        if (viewport && Math.abs(viewport.scale - 1) > .01 && meta) {
            const content = meta.content;
            meta.content = content + ',minimum-scale=1';
            requestAnimationFrame(() => meta.content = content);
        }
    }
    function turned() {
        const now = innerWidth > innerHeight;
        if (now === wide) return;
        wide = now;
        timers.forEach(clearTimeout);
        timers = [0, 120, 400, 900].map(delay => setTimeout(settle, delay));
    }
    window.addEventListener('resize', turned);
    window.addEventListener('orientationchange', () => setTimeout(turned, 60));
}

// Keep the game and its hit targets in layout coordinates. While a text field is
// in use, its dialog is shifted as a whole, in full size, so that the field sits
// in the middle of what the soft keyboard leaves visible.
function installKeyboardViewport(stage) {
    const viewport = window.visualViewport;
    if (!viewport) return;
    const selector = 'textarea:not([readonly]),input:not([type=range],[type=checkbox],[type=radio],[readonly])';
    // Not every browser reports its keyboard (fullscreen on the iPad does not),
    // and a report can come late. A touch device therefore assumes one from the
    // first moment, which also spares the page the pan of iOS to the field.
    const touchOnly = matchMedia('(pointer:coarse)');
    let overlay, panel, shut, shift = 0, drop = 0, frame, settle, watch, manual = false, restoring = false;
    // iOS can keep an old offsetTop after the keyboard has closed. A viewport
    // of full height cannot be panned, so its offset then is a leftover.
    let stale = 0;
    // Android closes its keyboard without taking the focus from the field. Once
    // the browser has reported a keyboard, it also reports the end of it.
    let seen = false;
    function release() {
        clearInterval(watch);
        watch = 0;
        if (panel) panel.style.removeProperty('translate');
        if (shut) shut.style.translate = shut.style.zIndex = '';
        if (overlay) {
            overlay.classList.remove('keyboard-open');
            overlay.style.removeProperty('position');
        }
        overlay = panel = shut = null;
        shift = drop = 0;
    }
    function fit() {
        frame = 0;
        const field = document.activeElement;
        const host = field?.matches(selector) && !field.closest('[hidden]') && field.closest('#mp-overlay,#game-menus');
        // A WebView may already have shortened innerHeight while the stage
        // still occupies the original layout viewport.
        const layoutHeight = Math.max(window.innerHeight, document.documentElement.clientHeight, stage.clientHeight);
        const untouched = viewport.height >= layoutHeight - 1;
        const reported = layoutHeight - viewport.height * viewport.scale > 80;
        if (untouched) stale = viewport.offsetTop;
        if (reported) seen = true;
        if (!host || (!reported && (seen || !touchOnly.matches))) {
            // WebKit can finish panning *after* blur or when a form is removed.
            if ((restoring || panel) && Math.abs(viewport.scale - 1) < .01) {
                if (window.scrollX || window.scrollY) window.scrollTo(0, 0);
                stage.scrollTop = stage.scrollLeft = 0;
                document.body.scrollTop = 0;
                if (untouched && !settle) restoring = false;
            }
            release();
            return;
        }
        const form = [...host.children].find(child => child.contains(field));
        if (panel !== form) {
            release();
            overlay = host;
            panel = form;
            shut = [...form.querySelectorAll('.hub-close')].find(button => button.offsetParent);
            overlay.classList.add('keyboard-open');
            // Fixed overlays can follow Safari's automatic pan a second time.
            overlay.style.position = 'absolute';
            // The system may move the page or the form at any time after the last
            // event it reports. Look again while the field is in use.
            watch = setInterval(() => { if (!manual) fit(); }, 200);
        }
        // A late keyboard pan can leave the field visible but clip its action.
        const next = field.nextElementSibling;
        const action = next?.matches(".save-sync :is([data-sync=join],[data-sync=transfer]):not([hidden])") ? next : null;
        // Bring the field into the open part of its own scrollers first.
        for (let node = field.parentElement; node && node !== overlay; node = node.parentElement) {
            if (node.scrollHeight <= node.clientHeight || !/auto|scroll/.test(getComputedStyle(node).overflowY)) continue;
            const box = node.getBoundingClientRect(), input = field.getBoundingClientRect();
            const end = action?.getBoundingClientRect().bottom ?? input.bottom;
            const bottom = end - input.top <= box.height - 12 ? end : input.bottom;
            if (input.top < box.top + 6 || bottom > box.bottom - 6)
                node.scrollTop += (input.top + bottom - box.top - box.bottom) / 2;
        }
        // The visible part and the field in the same coordinates, also in browsers
        // where client rects already reflect the pan. With a leftover offset the true
        // part lies up to `stale` higher: use only what is visible either way.
        const start = document.documentElement.getBoundingClientRect().top + window.scrollY + viewport.offsetTop;
        const landscape = stage.clientWidth > layoutHeight;
        // Leave room for the floating bar above the keyboard.
        const height = reported ? viewport.height - Math.min(80, viewport.height / 4)
            : Math.min(viewport.height, Math.max(150, layoutHeight * (landscape ? .4 : .48)));
        const close = reported ? start + height - Math.min(stale, viewport.offsetTop, height / 3) : start + height;
        const input = field.getBoundingClientRect();
        let wanted = shift + (start + close - input.top - input.bottom) / 2;
        if (action) {
            const end = action.getBoundingClientRect().bottom;
            if (end - input.top <= close - start - 8)
                wanted = Math.min(wanted, shift + close - end - 4);
        }
        if (Math.abs(wanted - shift) >= 1) {
            shift = wanted;
            panel.style.translate = '0 ' + shift + 'px';
        }
        // The header may now lie above the screen. The way out stays in reach.
        if (shut) {
            // The stage can be letterboxed on tablets. Its clipped top
            // edge, not just the viewport, bounds the tappable close button.
            const top = Math.max(start,stage.getBoundingClientRect().top);
            const lower = Math.max(0, top + 2 - shut.getBoundingClientRect().top + drop);
            if (Math.abs(lower - drop) >= 1) {
                drop = lower;
                shut.style.translate = '0 ' + drop + 'px';
                shut.style.zIndex = 5;
            }
        }
    }
    function schedule() {
        if (!frame && (restoring || panel || document.activeElement?.matches(selector)))
            frame = requestAnimationFrame(fit);
    }
    function viewportChanged() {
        manual = false;
        schedule();
        if (!frame) return;
        // Keep restoration armed until the normal viewport actually returns.
        clearTimeout(settle);
        settle = setTimeout(() => {
            settle = 0;
            schedule();
        }, 450);
    }
    function focus(event) {
        if (!event.target.matches(selector)) return;
        restoring = true;
        manual = false;
        // At once, before iOS decides whether it pans the page to the field.
        if (event.type === 'focusin') {
            seen = false;
            fit();
        }
        viewportChanged();
    }
    // A swipe through the form is the player's own choice, until the next letter.
    stage.addEventListener('touchmove', event => {
        if (panel?.contains(event.target)) manual = true;
    }, {passive:true, capture:true});
    // The form moves while the finger that focused the field is still pressing.
    // The click of that press then lands on whatever lies there now, mostly the
    // backdrop, which closes the dialog. It belongs to the field alone.
    let pressed;
    window.addEventListener('mousedown', event => {
        pressed = event.target.closest?.(selector);
    }, true);
    window.addEventListener('click', event => {
        const field = pressed;
        pressed = null;
        if (!field || !event.detail || event.target === field) return;
        event.stopImmediatePropagation();
        event.preventDefault();
    }, true);
    // A tap on the field calls the keyboard again. A tap beside every control puts
    // it away, also where the system leaves the focus in the field.
    stage.addEventListener('click', event => {
        const field = document.activeElement;
        if (!field?.matches(selector) || !touchOnly.matches) return;
        if (event.target === field) {
            if (!seen) return;
            seen = false;
            viewportChanged();
        } else if (panel && !event.target.closest('button,a,label,input,select,textarea,summary')) field.blur();
    });
    stage.addEventListener('focusin', focus);
    stage.addEventListener('focusout', focus);
    stage.addEventListener('input', event => {
        if (!event.target.matches(selector)) return;
        manual = false;
        schedule();
    });
    viewport.addEventListener('resize', viewportChanged);
    viewport.addEventListener('scroll', viewportChanged);
    window.addEventListener('resize', viewportChanged);
    window.addEventListener('scroll', schedule, {passive:true});
}
