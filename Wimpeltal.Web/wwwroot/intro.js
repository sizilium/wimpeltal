// Keep the chosen quality across turns. Load only the current orientation.
function movieQuality() {
    let quality;
    try { quality = localStorage.getItem("wimpeltal.graphics"); } catch {}
    const connection = navigator.connection;
    const limited = connection?.saveData || ["slow-2g","2g","3g"].includes(connection?.effectiveType);
    const mobile = window.wimpeltalDevice.mobile;
    const weak = document.documentElement.dataset.lowBoot || navigator.deviceMemory <= (mobile ? 4 : 2) ||
        mobile && navigator.hardwareConcurrency <= 4;
    const low = limited || quality === "low" || quality !== "high" && weak;
    return low ? "low" : "high";
}

// Continue the film's last camera move into the menu painting. At one
// second from the end the bridge and mill register at different centres
// in the two cuts. Both layers follow the same camera, with a single
// uniform scale so the castle and water wheel keep their proportions.
function enterValley(overlay, video, ms) {
    const portrait = video.videoHeight > video.videoWidth;
    const w = overlay.clientWidth, h = overlay.clientHeight;
    const fit = getComputedStyle(video).objectFit === "contain" ? Math.min : Math.max;
    const filmWidth = video.videoWidth * fit(w / video.videoWidth, h / video.videoHeight);
    const filmZoom = filmWidth / (portrait ? 780 : 1536);
    const menuZoom = Math.max(w / 1536, h / 1024);
    const x = portrait ? 224 : 0, y = -16;
    const valley = document.createElement("div");
    valley.className = "intro-valley";
    video.before(valley);
    overlay.style.setProperty("--arrival", ms + "ms");
    overlay.classList.add("arriving");
    const camera = {delay:ms * .21, duration:ms * .58, easing:"cubic-bezier(.35,0,.29,1)", fill:"both"};
    const pose = (dx, dy, zoom) => `translate(${dx}px,${dy}px) scale(${zoom})`;
    valley.animate({transform:[pose(-x * filmZoom, -y * filmZoom, filmZoom / menuZoom), "none"]}, camera);
    // Open both letterbox bars in one piece even when the shot pans
    // sideways and the video edge is already inside the viewport.
    const filmHeight = filmWidth * video.videoHeight / video.videoWidth;
    if (filmHeight < h) {
        const half = filmHeight / (2 * filmZoom);
        const bars = `inset(${(512 + y - half) * 100 / 1024}% 0 ${(512 - y - half) * 100 / 1024}%)`;
        valley.animate({clipPath:[bars, "inset(0% 0 0%)"]}, camera);
    }
    video.animate({transform:["none", pose(x * menuZoom, y * menuZoom, menuZoom / filmZoom)]}, camera);
    video.animate({opacity:[1,0]}, {delay:ms * .15, duration:ms * .2, fill:"both", easing:"ease-in-out"});
    for (const button of overlay.querySelectorAll("button"))
        button.animate({opacity:[1,0]}, {duration:ms * .2, fill:"both"});
    return valley;
}

export function playIntro(onStart, done) {
    const setup = document.getElementById("setup");
    const overlay = document.getElementById("intro");
    const video = document.getElementById("intro-video");
    const sound = document.getElementById("intro-sound");
    const skipButton = document.getElementById("intro-skip");
    const warning = document.getElementById("save-read-error");
    const events = new AbortController();
    const {signal} = events;
    const on = (target, type, listener) => target.addEventListener(type, listener, {signal});
    // A tap may come before the game module has loaded. Keep the Web Audio
    // context it activates, but don't start menu sounds under the film.
    let context, releaseAudio;
    const audioReady = new Promise(resolve => { releaseAudio = resolve; });
    function activateAudio(event) {
        if (!event.isTrusted || document.hidden || context?.state === "running") return;
        const Context = window.AudioContext || window.webkitAudioContext;
        if (!Context) return;
        try {
            context ??= new Context();
            if (context.state !== "running") context.resume().catch(() => {});
        } catch { /* The menu can try again when it opens. */ }
    }
    for (const type of ["pointerup","touchend","keydown"])
        window.addEventListener(type, activateAudio, {capture:true, passive:true, signal});
    // Keep the live film over the actual menu as the loading panel goes away.
    // Move it before assigning src so no playing video gets reparented.
    setup.before(overlay);
    let playing = false, fading = false, awaitingSound = false, stalled, deadline;
    const portrait = matchMedia("(orientation: portrait)");
    const quality = movieQuality();
    // A separate, seek-friendly 720p cut keeps phones off the desktop 1080p stream.
    const phone = ["iphone", "android-phone"].includes(window.wimpeltalDevice.kind);
    const wide = phone && quality === "high" ? "phone" : quality;
    const source = () => "./intro/" + (portrait.matches ? "portrait-" + quality : "landscape-" + wide) + ".mp4";
    let turn, previous, resumeAt = 0, generation = 0, still, valley;

    // Hold one frame while the same decoder changes source. Audio, controls
    // and the browser's playback permission belong to this video element.
    function switchTo(url) {
        generation++;
        clearTimeout(stalled);
        overlay.setAttribute("aria-busy", "true");
        video.src = url;
        stalled = setTimeout(fallback, 4000);
        if (!document.hidden) play();
    }
    function reframe() {
        clearTimeout(turn);
        if (fading || signal.aborted || document.hidden || video.getAttribute("src") === source()) return;
        turn = setTimeout(() => {
            if (fading || signal.aborted || document.hidden || video.getAttribute("src") === source()) return;
            if (video.duration - video.currentTime < 2) return;
            if (!previous) {
                previous = video.getAttribute("src");
                resumeAt = video.currentTime;
                if (playing && video.readyState >= 2) {
                    still = document.createElement("canvas");
                    still.width = Math.min(960,video.videoWidth);
                    still.height = Math.round(still.width * video.videoHeight / video.videoWidth);
                    still.getContext("2d")?.drawImage(video,0,0,still.width,still.height);
                    video.after(still);
                }
            }
            switchTo(source());
        }, 90);
    }
    on(portrait, "change", reframe);
    on(video, "loadedmetadata", () => {
        if (resumeAt > 0 && Math.abs(video.currentTime - resumeAt) > .02)
            video.currentTime = Math.min(resumeAt,video.duration);
    });
    function dissolve(ms) {
        if (fading || signal.aborted) return;
        fading = true;
        overlay.removeAttribute("aria-busy");
        onStart();
        done({audioReady});
        if (ms >= 1200 && video.videoWidth && video.animate && CSS.supports("height:100dvh") &&
            !matchMedia("(prefers-reduced-motion: reduce)").matches)
            valley = enterValley(overlay, video, ms);
        const delay = valley ? Math.round(ms * .67) : 0;
        overlay.style.transition = `opacity ${ms - delay}ms ease-in-out ${delay}ms`;
        overlay.style.opacity = "0";
        clearTimeout(deadline);
        on(overlay, "transitionend", () => { if (video.paused || video.ended) finish(); });
        deadline = setTimeout(finish, ms + 650);
    }
    function skip() {
        if (!playing || fading) return finish();
        video.pause();
        dissolve(240);
    }
    function dismiss(handoff = false) {
        if (signal.aborted) return;
        events.abort();
        observer.disconnect();
        clearTimeout(stalled);
        clearTimeout(turn);
        still?.remove();
        if (valley) {
            valley.remove();
            overlay.classList.remove("arriving");
            for (const animation of overlay.getAnimations({subtree:true})) animation.cancel();
        }
        clearTimeout(deadline);
        overlay.removeAttribute("aria-busy");
        overlay.hidden = true;
        setup.classList.remove("intro-pending", "intro-ready");
        video.pause();
        video.removeAttribute("src");
        video.load();
        if (handoff) releaseAudio(context);
        else context?.close().catch(() => {});
    }
    function finish() {
        if (signal.aborted) return;
        dismiss(true);
        onStart();
        done({audioReady});
    }
    // On first-frame failure the original mill timer keeps running. After
    // playback began, a decoder or network error must not strand the menu.
    function fallback() {
        if (signal.aborted) return;
        if (previous && previous !== video.getAttribute("src")) {
            const original = previous;
            previous = null;
            switchTo(original);
        } else if (playing) finish();
        else dismiss();
    }
    function setSound(enabled) {
        sound.classList.toggle("awaiting-sound", awaitingSound);
        video.muted = !enabled;
        sound.setAttribute("aria-pressed", String(enabled));
    }
    async function play() {
        const attempt = generation;
        try { await video.play(); }
        catch (error) {
            if (signal.aborted || document.hidden || attempt !== generation) return;
            if (error.name !== "NotAllowedError" || video.muted) return fallback();
            // The browser may require a gesture for audio. Keep the same source
            // and start the film immediately, even after a hard reload.
            awaitingSound = true;
            setSound(false);
            return play();
        }
    }
    const recovery = () => {
        if (!warning.hidden || setup.classList.contains("failed")) finish();
    };
    const observer = new MutationObserver(recovery);
    observer.observe(warning, {attributes:true, attributeFilter:["hidden"]});
    observer.observe(setup, {attributes:true, attributeFilter:["class"]});
    recovery();
    if (signal.aborted) return;

    on(video, "error", fallback);
    // Slow decoders can skip the final timeupdate events. In that case
    // retain the last frame for the dissolve before releasing the decoder.
    on(video, "ended", () => {
        if (!fading) dissolve(1400);
        else if (getComputedStyle(overlay).opacity === "0") finish();
    });
    on(video, "timeupdate", () => {
        const remaining = video.duration - video.currentTime;
        if (playing && !video.paused && remaining > 0 && remaining <= 1.65)
            dissolve(Math.max(1200, Math.round(remaining * 1000)));
    });
    on(video, "playing", () => {
        clearTimeout(stalled);
        overlay.removeAttribute("aria-busy");
        previous = null;
        resumeAt = 0;
        still?.remove();
        still = null;
        if (playing) return;
        playing = true;
        onStart();
        overlay.classList.add("playing");
        performance.mark("wimpeltal-film");
        deadline = setTimeout(finish, 40000);
    });
    on(video, "waiting", () => {
        clearTimeout(stalled);
        stalled = setTimeout(fallback, 4000);
    });
    on(window, "pagehide", finish);
    on(document, "visibilitychange", () => {
        if (fading && document.hidden) return finish();
        if (document.hidden) {
            clearTimeout(stalled);
            video.pause();
        } else {
            reframe();
            play();
        }
    });
    function unlock() {
        awaitingSound = false;
        setSound(true);
        if (video.paused) play();
    }
    // A touch gesture grants activation on release, a mouse click on press.
    // Keep that gesture from also skipping the film, even on a long press.
    let usedPointer = false;
    function unlockPointer(event) {
        if (event.type === "pointerdown") usedPointer = false;
        if (!awaitingSound || fading || !event.isTrusted || !event.isPrimary ||
            event.button !== 0 || event.target !== overlay ||
            (event.pointerType === "mouse") !== (event.type === "pointerdown")) return;
        usedPointer = true;
        unlock();
    }
    on(overlay, "pointerdown", unlockPointer);
    on(overlay, "pointerup", unlockPointer);
    on(overlay, "click", event => {
        if (fading || skipButton.contains(event.target)) return skip();
        if (usedPointer && event.target === overlay) {
            usedPointer = false;
            return;
        }
        if (awaitingSound) return unlock();
        if (sound.contains(event.target)) {
            setSound(video.muted);
            if (video.paused) play();
        } else skip();
    });
    window.addEventListener("keydown", event => {
        if (event.altKey || event.ctrlKey || event.metaKey || event.isComposing ||
            event.key !== "Escape" && event.target === sound) return;
        if (awaitingSound && event.isTrusted && !event.repeat && !fading &&
            event.target !== skipButton && event.key !== "Escape" &&
            (event.key.length === 1 || event.key === "Enter" || event.key.startsWith("Arrow"))) {
            event.preventDefault();
            event.stopImmediatePropagation();
            return unlock();
        }
        if (!["Escape","Enter"," "].includes(event.key)) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        if (event.repeat) return;
        skip();
    }, {capture:true, signal});
    overlay.hidden = false;
    // Muting is a choice for this viewing only.
    setSound(true);
    video.src = source();
    play();
    return dismiss;
}
