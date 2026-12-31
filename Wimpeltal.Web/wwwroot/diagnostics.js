// Runs before Blazor, module parsing, WebGL and save restoration. Keep this
// classic script parseable even by browsers that can't start the game.
(function () {
    "use strict";
    var explicit = /(?:^|[?&])diagnose=1(?:&|$)/.test(location.search);
    var local = /^(localhost|127[.]0[.]0[.]1|\[::1\])$/.test(location.hostname) && location.port === "8080";
    if (!explicit && !local) return;
    // Keep the strict seven-field receiver contract. Interrupted boots,
    // timeouts and context losses use line for a numeric checkpoint. Every
    // report is followed by a detail report with line >= 500000 (see
    // Hosting/README.md): device, runtime, cause class, origin, memory, time.
    var profile = 0, fast = false, step = 0, artStage = 0, atlasBytes = 0, sample = 0, longest = 0;
    function checkpoint() {
        return profile * 100000 + (fast ? 10000 : retry && phase !== "game" && phase !== "menu" ? 20000 : 0) + Math.min(99, step) * 100 +
            (phase === "art" ? artStage : Math.min(99, Math.ceil(atlasBytes / 8388608)));
    }
    var version = document.currentScript.getAttribute("data-version");
    var display = explicit && document.getElementById("boot-checkpoint");
    var key = "wimpeltal.diagnostics:" + location.pathname;
    // The local preview and explicit diagnostics keep a bounded history. A static
    // reader can display it even if the browser cannot start the runtime again.
    var traceKey = "wimpeltal.trace:" + new URL(".", document.baseURI).pathname;
    var started = Date.now(), events = [], retry = false, imageBytes = 0, lastStage = "";
    var phaseStart = started, runtimeLite = false;
    var traceDeleted = false;
    window.addEventListener("storage", function (event) {
        if (event.key === null || event.key === traceKey && event.newValue === null) {
            traceDeleted = true;
            events.length = 0;
        }
    });
    function heapBytes() {
        try {
            var runtime = window.getDotnetRuntime && window.getDotnetRuntime(0);
            if (runtime) return runtime.Module.HEAPU8.byteLength;
        } catch (_) {}
        return 0;
    }
    function trace(event) {
        if (traceDeleted) return;
        // Keep the boot sequence and the most recent failures even in long games.
        if (events.length >= 96) events.splice(80, 1);
        var heap = heapBytes();
        events.push((Date.now() - started) + "ms " + event + (heap ? " wasm=" + Math.ceil(heap / 1048576) + "MiB" : ""));
        try {
            var records = JSON.parse(localStorage.getItem(traceKey) || "[]");
            if (!Array.isArray(records)) records = [];
            records = records.filter(function (r) {
                return r && r.start !== started && r.start > Date.now() - 7200000 && typeof r.text === "string";
            }).slice(-2);
            records.push({start:started, text:version + " " + new Date(started).toISOString() + "\n" + events.join("\n")});
            localStorage.setItem(traceKey, JSON.stringify(records));
        } catch (_) {}
    }
    var link = document.getElementById("boot-log");
    if (link && explicit) link.hidden = false;
    // Safari may discard the whole tab without an error event. Keep one
    // short-lived local boot hint, never used as a cross-tab server report.
    var bootKey = key + ":boot", lastBoot = "", ownMark = "";
    try {
        var prior = JSON.parse(localStorage.getItem(bootKey));
        if (prior && prior.version === version && prior.time <= Date.now() && Date.now() - prior.time < 7200000 &&
            /^(bootstrap|runtime|art|textures|sprites|storage)$/.test(prior.phase) &&
            Number.isInteger(prior.checkpoint) && prior.checkpoint >= 0 && prior.checkpoint < 500000)
            lastBoot = "↶ " + prior.phase + " / " + prior.checkpoint;
    } catch (_) {}
    function clearBoot() {
        if (!ownMark) return;
        try { if (localStorage.getItem(bootKey) === ownMark) localStorage.removeItem(bootKey); } catch (_) {}
        ownMark = "";
    }
    var phase = "bootstrap", sent = 0, failed = false;
    var ua = navigator.userAgent;
    // The page defines the device class before this script. Keep a local
    // fallback for test pages that load only this file.
    var device = window.wimpeltalDevice || {
        kind: /iPhone|iPod/.test(ua) ? "iphone" : /iPad/.test(ua) || /Macintosh/.test(ua) && navigator.maxTouchPoints > 1 ? "ipad" :
            /Android/i.test(ua) ? "android-tablet" : "pc"
    };
    var ios = device.kind === "iphone" || device.kind === "ipad";
    var android = device.kind === "android-phone" || device.kind === "android-tablet";
    var platform = ios ? "ios" : android ? "android" : /Windows/.test(ua) ? "windows" : "other";
    var major = ios && ua.match(/(?:OS |Version\/)(\d{1,2})[._]/);
    var browser = /Firefox|FxiOS/.test(ua) ? "firefox" : /Chrome|CriOS/.test(ua) ? "chrome" :
        /Safari/.test(ua) ? "safari" : "other";

    // Detail report, one decimal digit per field: D F C O M S.
    // D device: 5 iPhone, 6 iPad, 7 Android phone, 8 Android tablet, 9 PC or other.
    // F flags: +1 small runtime, +2 page hidden before the failure.
    // C cause class, O origin file, M WebAssembly memory, S seconds since phase start.
    var deviceDigit = {"iphone":5, "ipad":6, "android-phone":7, "android-tablet":8}[device.kind] || 9;
    var memorySteps = [64, 128, 192, 256, 320, 384, 512, 768];
    var secondSteps = [1, 3, 10, 30, 60, 120, 300, 900, 3600];
    function bucket(value, steps) {
        for (var i = 0; i < steps.length; i++) if (value < steps[i]) return i;
        return steps.length;
    }
    function detail(cause, origin, hidden, time) {
        var heap = heapBytes();
        var memory = heap ? 1 + bucket(heap / 1048576, memorySteps) : 0;
        var flags = (runtimeLite ? 1 : 0) + (hidden ? 2 : 0);
        return deviceDigit * 100000 + flags * 10000 + cause * 1000 + origin * 100 + memory * 10 +
            bucket(Math.max(0, (time || Date.now()) - phaseStart) / 1000, secondSteps);
    }
    // Only well-known error classes are safe to retain. Never transmit or
    // record arbitrary error messages, file names, stacks or save contents.
    function describe(reason) {
        var name = "", message = "";
        try {
            name = reason && typeof reason === "object" ? String(reason.name || reason.constructor && reason.constructor.name || "") : "";
            message = String(reason && reason.message || reason);
        } catch (_) {}
        var text = name + " " + message;
        var cause =
            /ExitStatus|Aborted\(|runtime (?:has )?(?:already )?exited/i.test(text) ? 8 :
            /out of memory|allocat|memory growth|memory access out of bounds|out of bounds memory access|index out of bounds/i.test(text) ? 4 :
            /RuntimeError|unreachable/i.test(text) ? 3 :
            /^\s*(?:System|Microsoft|Wimpeltal)\.[\w.]*Exception\b|\b\w+Exception:/.test(message) ? 5 :
            /Failed to fetch|NetworkError|Load failed|network connection was lost|download|fetch/i.test(text) ? 6 :
            reason instanceof Error === false && !(reason && typeof reason === "object" && "name" in reason && "message" in reason) ? 9 :
            /TypeError/.test(name) ? 1 :
            /RangeError|ReferenceError|SyntaxError|EvalError|URIError/.test(name) ? 2 :
            /Error$/.test(name) && name !== "Error" || /DOMException/.test(name) ? 7 : 0;
        var kind = "";
        try {
            var match = text.match(
                /\b(?:EncodingError|AbortError|InvalidStateError|QuotaExceededError|SecurityError|TimeoutError|NotSupportedError|NotAllowedError|OperationError|NetworkError|TypeError|RangeError|ReferenceError|SyntaxError|RuntimeError|CompileError|LinkError|ExitStatus|JSException|InvalidOperationException|NullReferenceException|IndexOutOfRangeException|ArgumentException|ArgumentOutOfRangeException|KeyNotFoundException|OutOfMemoryException)\b/);
            if (match) kind = match[0];
        } catch (_) {}
        return {cause: cause, kind: kind, message: message};
    }
    // Index of the file that raised the error, never its name or URL.
    function originOf(file, reason) {
        var where = file || "";
        try {
            if (!where && reason && reason.stack) {
                var first = String(reason.stack).split("\n").filter(function (line) {
                    return /[@(]|wasm/.test(line) && !/^\w*Error\b|^\s*$/.test(line);
                })[0] || "";
                if (/wasm-function|wasm:\/\//.test(first)) return 6;
                var url = first.match(/(https?:\/\/[^\s)]+?|blob:[^\s)]+?):\d+(?::\d+)?\)?\s*$/);
                where = url ? url[1] : "";
            }
            if (!where) return 0;
            if (/wasm-function|wasm:\/\//.test(where)) return 6;
            var parsed = new URL(where, document.baseURI);
            if (parsed.origin !== window.location.origin) return 7;
            var path = parsed.pathname, base = new URL(".", document.baseURI).pathname;
            if (path === base || /\/index\.html$/.test(path)) return 1;
            if (/\/wimpeltal\.js$/.test(path)) return 2;
            if (/\/_framework\/blazor\.webassembly\.js$/.test(path)) return 5;
            if (/\/_framework\//.test(path)) return 4;
            if (/\.wasm$/.test(path)) return 6;
            if (path.indexOf(base) === 0 && /\.m?js$/.test(path)) return 3;
            return 7;
        } catch (_) { return 0; }
    }

    // Resolves once the report was answered or failed; never rejects.
    function send(code, at, build, line, reserved) {
        if (!explicit || !window.fetch) return Promise.resolve();
        if (!reserved) {
            if (sent >= 8) return Promise.resolve();
            sent++;
        }
        // Never transmit exception text, stack, URL, raw UA, IDs or game data.
        try {
            return fetch("./crash-report.php", {
                method: "POST", mode: "same-origin", credentials: "omit", redirect: "error",
                referrer: "", referrerPolicy: "no-referrer", keepalive: true,
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ version: build, phase: at, code: code, platform: platform,
                    browser: browser, iosMajor: major ? Number(major[1]) : 0, line: line || 0 })
            }).then(function (res) { trace("report " + code + " HTTP " + res.status); },
                function () { trace("report " + code + " offline"); });
        } catch (_) { return Promise.resolve(); }
    }
    // Two reports per event: the checkpoint, then the detail number. The
    // second leaves once the first was answered (or failed), so the lines of
    // one page arrive in this order. A page that leaves meanwhile cannot wait:
    // pagehide sends the waiting second lines at once (keepalive), and those
    // two may then arrive in either order. Lines of different tabs may always
    // interleave; the receiver keeps them as they come.
    var waiting = [];
    function flushWaiting() {
        while (waiting.length) waiting[0]();
    }
    function sendPair(code, at, line, more) {
        if (!explicit || sent > 6 || !window.fetch) return;
        sent += 2;
        var second = function () {
            var i = waiting.indexOf(second);
            if (i < 0) return;
            waiting.splice(i, 1);
            send(code, at, version, more, true);
        };
        waiting.push(second);
        send(code, at, version, line, true).then(second, second);
        if (leaving) flushWaiting();
    }
    var hiddenAt = 0, leaving = false;
    function record() {
        if (failed || leaving) return;
        var json = JSON.stringify({phase: phase, version: version, time: Date.now(), checkpoint: checkpoint(),
            detail: detail(0, 0, document.hidden, Date.now()), hidden: !!document.hidden});
        try { sessionStorage.setItem(key, json); } catch (_) {}
        return json;
    }
    function mark(next) {
        if (next !== phase) {
            step = sample = longest = artStage = 0;
            fast = false;
            phaseStart = Date.now();
        }
        phase = next;
        if (!failed && phase !== lastStage) {
            lastStage = phase;
            trace(phase + " " + checkpoint());
        }
        // Keep this useful even when Safari drops the tab's session storage.
        if (display && !failed) {
            display.textContent = version + " / " + phase + " / " + checkpoint();
            if (lastBoot) display.append(document.createElement("br"), lastBoot);
            display.hidden = false;
            if (phase === "menu" || phase === "game") display = null;
        }
        if (failed) return;
        var json = record();
        if (phase === "game" || phase === "menu") clearBoot();
        else {
            ownMark = json;
            try { localStorage.setItem(bootKey, json); } catch (_) {}
        }
    }
    function clear() {
        clearBoot();
        try { sessionStorage.removeItem(key); } catch (_) {}
    }
    var reported = typeof WeakSet === "function" ? new WeakSet() : null;
    function error(reason, fallback, file, direct) {
        if (failed) return;
        if (reason && typeof reason === "object") {
            // The game's safety net reports its own failures once, then
            // rethrows them. Listeners ignore what it already handled.
            if (reported && reported.has(reason) || !direct && reason.wimpeltalReported) return;
            try { if (reported) reported.add(reason); } catch (_) {}
        }
        var info = describe(reason), message = info.message;
        var code = info.cause === 4 ? "memory" : /webgl|shader/i.test(message) ? "graphics" :
            info.cause === 6 ? "network" : info.cause === 3 || info.cause === 8 || /webassembly|wasm/i.test(message) ? "wasm" :
            /syntax|unexpected token/i.test(message) ? "syntax" : fallback;
        var hidden = document.hidden || hiddenAt > 0;
        trace("error " + code + " " + phase + " " + checkpoint() + (info.kind ? " " + info.kind : "") + (hidden ? " hidden" : ""));
        if (local) {
            // Keep only managed method names. No arguments, paths, URLs or save data.
            var stack = message.slice(0, 8192);
            var frames = stack.match(/^\s*at Wimpeltal(?:\.[a-zA-Z0-9_]+){2,8}(?=\s*\()/gm) || [];
            var type = stack.match(/^[A-Za-z]{1,48}Exception(?=:)/);
            if (type || frames.length)
                trace((type ? type[0] : "engine") + " " + frames.slice(0, 8).map(function (s) { return s.trim(); }).join(" "));
        }
        // A script line number would displace the checkpoint. The detail
        // report names the file by index instead.
        sendPair(code, phase, checkpoint(), detail(info.cause, originOf(file, reason), hidden));
    }
    try {
        var previous = JSON.parse(sessionStorage.getItem(key));
        if (previous && Date.now() - previous.time < 7200000 && previous.version === version) {
            var line = Number.isInteger(previous.checkpoint) && previous.checkpoint >= 0 && previous.checkpoint < 500000
                ? previous.checkpoint : 0;
            var more = Number.isInteger(previous.detail) && previous.detail >= 500000 && previous.detail <= 999999
                ? previous.detail : 0;
            trace("interrupted " + previous.phase + " " + line + " " + more);
            if (more) sendPair("interrupted", previous.phase, line, more);
            else send("interrupted", previous.phase, version, line);
        }
    } catch (_) {}
    mark(phase);
    // Browsers may report the page hidden after pagehide. Never rewrite the
    // record a regular leave has just removed.
    window.addEventListener("pagehide", function () { leaving = true; flushWaiting(); clear(); });
    window.addEventListener("pageshow", function (e) { if (e.persisted) { leaving = false; mark(phase); } });
    // A tab discarded in the background is not a crash. Keep the visibility
    // in the record, which pagehide does not clear in a killed process.
    document.addEventListener("visibilitychange", function () {
        if (document.hidden) hiddenAt = Date.now();
        else hiddenAt = 0;
        record();
    });
    window.addEventListener("error", function (e) { error(e.error !== undefined && e.error !== null ? e.error : e.message, "script", e.filename); });
    window.addEventListener("unhandledrejection", function (e) { error(e.reason, "promise"); });
    window.wimpeltalDiagnostics = {
        mark: mark,
        boot: function (lite, low, recovery) {
            retry = recovery;
            runtimeLite = !!lite;
            trace(platform + " " + device.kind + " " + browser + (lite ? " lite" : " full") + (low ? " low" : "") +
                (retry ? " graphics-retry" : ""));
            record();
        },
        image: function (name, compact, width, height) {
            imageBytes += width * height * 4;
            trace(name + (compact ? " compact " : " ") + width + "x" + height +
                " rgba-sum=" + Math.ceil(imageBytes / 1048576) + "MiB");
        },
        trace: trace,
        menu: function (action) {
            if (phase !== "menu" || failed) return;
            var names = ["new", "missions", "load", "tutorial", "options", "resume", "start", "close"];
            var index = names.indexOf(action);
            step = index < 0 ? 99 : index + 1;
            trace("menu " + (names[index] || "other") + " " + checkpoint());
            mark(phase);
        },
        art: function (index, quality, lite, stage) {
            profile = lite ? 4 : quality + 1;
            step = index + 1;
            artStage = (lite ? quality * 10 : 0) + (stage || 0);
            mark(phase);
        },
        atlas: function (width, height) {
            if (phase !== "textures") return;
            atlasBytes += width * height * 4;
            trace("atlas " + (step + 1) + " " + width + "x" + height + " sum=" +
                Math.ceil(atlasBytes / 1048576) + "MiB");
            step++;
            mark(phase);
        },
        frame: function (now, elapsed, quality, boosted) {
            if (phase !== "game") return;
            longest = Math.max(longest, elapsed);
            if (sample && now - sample < 3000 && fast === boosted) return;
            sample = now;
            if (profile !== 4) profile = quality + 1;
            fast = boosted;
            step = Math.ceil(longest / 10);
            longest = 0;
            mark(phase);
        },
        // A failure the game survived: reported once, nothing stops.
        report: function (reason, fallback) {
            error(reason, fallback || "engine", "", true);
        },
        fail: function (reason, fallback) {
            if (failed) return;
            trace("stop " + (fallback || "startup") + " " + phase + " " + checkpoint());
            if (fallback === "contextlost" || fallback === "no-webgl2")
                sendPair(fallback, phase, checkpoint(), detail(0, 0, document.hidden || hiddenAt > 0));
            else if (reason && reason.message === "Startup stalled")
                sendPair("startup", phase, checkpoint(), detail(0, 0, document.hidden || hiddenAt > 0));
            else error(reason, fallback || "startup", "", true);
            failed = true;
            clear();
        }
    };
})();
