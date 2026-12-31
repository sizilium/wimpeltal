"""Run against a published AOT + Lite release. Emulated hints, not device RAM.

    py -X utf8 boot_recovery.py <url|package folder> [chrome]
"""
import json
import sys
from playwright.sync_api import sync_playwright
import harness


def check(browser, url, ua, platform, memory, cores, width, lite, eco, recover=False, missing=0, drop_birch=False):
    size = {"width": width, "height": 1024}
    page = browser.new_page(has_touch=True, screen=size, viewport=size, user_agent=ua)
    requests, errors, reports = [], [], []
    page.on("request", lambda r: requests.append(r.url))
    messages = []
    page.on("console", lambda msg: messages.append(msg.text[:480]) if msg.type == "error" else None)
    page.on("pageerror", lambda e: errors.append(str(e)))
    if missing:
        page.add_init_script("""const validateWasm = WebAssembly.validate;
            WebAssembly.validate = bytes => bytes.length !== MISSING && validateWasm(bytes);
        """.replace("MISSING", str(missing)))

    def report(route):
        reports.append(route.request.post_data_json)
        route.fulfill(status=204)

    page.route("**/crash-report.php", report)
    if recover:
        # A missing optional file must fall back to the original.
        page.route("**/compact/terrain-materials.webp*", lambda route: route.abort())
    if drop_birch:
        # An unavailable optional tree must not prevent the rest of the game loading.
        page.route("**/birch.webp*", lambda route: route.abort())
    page.add_init_script("""(() => {
        const [platform, ram, cores, recover] = SETTINGS;
        Object.defineProperty(navigator, "platform", {value: platform});
        Object.defineProperty(navigator, "deviceMemory", {value: ram || undefined});
        Object.defineProperty(navigator, "hardwareConcurrency", {value: cores});
        Object.defineProperty(navigator, "maxTouchPoints", {value: 5});
        const key = "wimpeltal.diagnostics:" + location.pathname;
        if (recover) {
            // Even a repeated crash in this build cannot override graphics.
            const path = location.pathname;
            sessionStorage.setItem("wimpeltal.starting:" + path, String(Date.now()));
            sessionStorage.setItem("wimpeltal.graphicsRetry:" + path, String(Date.now()));
            localStorage.setItem("wimpeltal.safeStart:" + path,
                JSON.stringify({on:true, sticky:true, n:3, t: Date.now(), p:"art"}));
            localStorage.setItem("wimpeltal.run:" + location.pathname + ":killed",
                JSON.stringify({t: Date.now()-15000, p: "art", h: 0}));
            localStorage.setItem("wimpeltal.graphics", "high");
        }
        // With sequential loading the diagnostic slot identifies the
        // only active decoder. Other profiles can be working on any sheet.
        const get = CanvasRenderingContext2D.prototype.getImageData;
        const put = Storage.prototype.setItem;
        window.glStarts = [];
        const context = HTMLCanvasElement.prototype.getContext;
        HTMLCanvasElement.prototype.getContext = function(kind, ...options) {
            if (kind === "webgl2" && this.id === "game")
                glStarts.push(JSON.parse(sessionStorage.getItem(key))?.phase);
            return context.call(this, kind, ...options);
        };
        window.menuReads = 0;
        CanvasRenderingContext2D.prototype.getImageData = function(...args) {
            const state = JSON.parse(sessionStorage.getItem(key));
            if (document.documentElement.dataset.lite && state?.phase === "art" && [6,8,10,11,12,13,15,16,19].includes(Math.floor(state.checkpoint/100)%100)) {
                window.menuReads++;
                throw new Error("Menu sheet scanned at startup");
            }
            return get.apply(this, args);
        };
        window.marks = [];
        Storage.prototype.setItem = function(k, v) {
            if (k === key && JSON.parse(v).phase === "art") marks.push(JSON.parse(v).checkpoint);
            return put.call(this, k, v);
        };
    })()""".replace("SETTINGS", json.dumps([platform, memory, cores, recover])))
    try:
        page.goto(url + "?diagnose=1", wait_until="domcontentloaded")
        page.locator("#front-menu:visible, #startup-error:visible").first.wait_for(timeout=90000)
        assert page.locator("#front-menu").is_visible(), messages[-6:]
        native = [s for s in requests if "dotnet.native." in s and s.endswith(".wasm")]
        assert len(native) == 1, native
        # The same tablet runtime runs even after a crash.
        tablet = page.evaluate("wimpeltalDevice.ipad") and page.locator("meta[name=tablet-runtime]").count() > 0
        kind = "tablet" if "/_framework/tablet/" in native[0] else "lite" if "/lite/_framework/" in native[0] else "full"
        lite = lite and bool(page.locator("meta[name=lite-runtime]").count())
        assert kind == ("tablet" if tablet else "lite" if lite else "full"), native
        assert page.evaluate("document.documentElement.dataset.lowBoot === 'true'") == eco
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0", timeout=90000)
        if recover:
            assert page.evaluate("localStorage.getItem('wimpeltal.graphics')") == "high"
            assert page.evaluate("document.documentElement.dataset.safeReason") is None
            assert page.evaluate("document.documentElement.dataset.safeBoot") is None
            assert any("/terrain-materials.webp" in u and "/compact/" not in u for u in requests)
            assert any("/birch.webp" in u for u in requests)
            page.locator("[data-menu=options]").click()
            assert page.locator("#game-graphics").input_value() == "high"
            assert not page.locator(".safe-start").count()
        if lite:
            assert page.evaluate("menuReads === 0")
            assert page.evaluate("marks.filter(x => Math.floor(x/100)%100 === 10).map(x=>x%10)") == [0,1,2,3]
        if eco and not recover:
            for name in ("buildings-civic", "buildings-trades", "buildings-frontier"):
                paths = [u for u in requests if "/" + name + ".webp" in u]
                assert len(paths) == 1 and "/compact/" in paths[0], paths
            phase = "art" if page.evaluate("wimpeltalDevice.android") else "textures"
            assert page.evaluate("glStarts") == [phase], page.evaluate("glStarts")
            assert page.evaluate("marks.filter(x => Math.floor(x/100)%100 === 12).map(x=>x%10)") == [0,1,2,3]
            for asset in ["workers-directions", "settlement-markers", "goods", "watch-hut"]:
                assert any("/compact/" + asset + ".webp" in u for u in requests), asset
            assert not any("workers-turn.webp" in u for u in requests)
            assert any("/compact/menu-icons.webp" in u for u in requests)
            first_mark = 400600 if lite else 100600
            assert page.evaluate("x => marks.filter(m => m >= x && m < x+100)", first_mark) == list(range(first_mark, first_mark + 4))
        if drop_birch:
            birch = [s for s in requests if "/birch.webp" in s]
            assert len(birch) == 2 and "retry=1" in birch[-1], birch
        assert not reports and not errors, (reports, errors)
        print(platform, width, cores, "lite", lite, "eco", eco, "recovery", recover, "passed", flush=True)
    except Exception:
        print(errors, reports, page.evaluate("window.marks?.slice(-5)"), flush=True)
        raise
    finally:
        page.close()


def check_local_hint(browser, url):
    # A killed tab can lose sessionStorage and keep only the local boot hint.
    page = browser.new_page()
    reports = []
    page.route("**/crash-report.php", lambda r: (reports.append(r.request.post_data_json), r.fulfill(status=204)))
    page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(
        content_type="application/javascript", body="window.Blazor={start:()=>new Promise(()=>{})}"))
    page.goto(url + "?diagnose=1")
    page.evaluate("""() => {
        wimpeltalDiagnostics.mark("art");
        wimpeltalDiagnostics.art(9,0,true,1);
        window.name = localStorage.getItem("wimpeltal.diagnostics:/:boot");
    }""")
    # Simulate abrupt termination by restoring only the persistent checkpoint.
    page.add_init_script("""if (window.name) {
        localStorage.setItem("wimpeltal.diagnostics:/:boot", window.name);
        window.name = "";
    }""")
    page.reload()
    assert "↶ art / 401001" in page.locator("#boot-checkpoint").inner_text()
    page.evaluate('wimpeltalDiagnostics.mark("menu")')
    assert not page.evaluate('localStorage.getItem("wimpeltal.diagnostics:/:boot")')
    assert not reports, reports
    page.close()
    print("local art checkpoint without session storage passed", flush=True)


def check_local_debug(browser, base):
    page = browser.new_page()
    reports = []
    page.route("**/crash-report.php", lambda r: (reports.append(r.request), r.fulfill(status=204)))
    page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(
        content_type="application/javascript", body="window.Blazor={start:()=>new Promise(()=>{})}"))
    page.goto(base)
    page.evaluate(r"""() => {
        const d = window.wimpeltalDiagnostics;
        d.mark("game");
        d.fail("NullReferenceException: PRIVATE.save\n   at Wimpeltal.Game.Update(int privateArgument)", "engine");
    }""")
    page.goto(base + "diagnose.html")
    text = page.locator("body").inner_text()
    assert "Wimpeltal.Game.Update" in text and "NullReferenceException" in text
    assert "PRIVATE" not in text and "privateArgument" not in text and not reports
    page.close()
    print("Loopback diagnostics stay local and exclude arguments", flush=True)


def check_error_checkpoints(browser, base):
    page = browser.new_page()
    reports = []
    page.route("**/crash-report.php", lambda r: (reports.append(r.request.post_data_json), r.fulfill(status=204)))
    page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(
        content_type="application/javascript", body="window.Blazor={start:()=>new Promise(()=>{})}"))
    page.goto(base + "?diagnose=1")
    for phase, code, checkpoint in [("menu", "promise", 400100), ("art", "engine", 402100)]:
        reports.clear()
        page.evaluate("""phase => {
            const d = wimpeltalDiagnostics;
            d.mark("art");
            d.art(20,0,true,0);
            const error = new TypeError("private test data");
            if (phase === "menu") {
                d.mark("menu");
                d.menu("new");
                window.dispatchEvent(new PromiseRejectionEvent("unhandledrejection",
                    {promise:Promise.resolve(),reason:error}));
            } else d.fail(error, "engine");
        }""", phase)
        # Since 2.3.77 each failure sends the checkpoint, then a detail line
        # (>= 500000: device, flags, error class 1 = TypeError, origin ...).
        page.wait_for_timeout(400)
        assert len(reports) == 2, reports
        report, detail = reports
        assert (report["phase"],report["code"],report["line"]) == (phase,code,checkpoint),report
        assert (detail["phase"],detail["code"]) == (phase,code) and detail["line"] >= 500000, detail
        assert str(detail["line"])[2] == "1", detail
        assert "private test data" not in str(reports) and len(report) == 7 and len(detail) == 7
    trace = page.evaluate('localStorage.getItem("wimpeltal.trace:/")')
    assert "TypeError" in trace and "private test data" not in trace
    page.close()
    print("menu + art reports include checkpoints without raw errors", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 2:
        harness.fail_usage("boot_recovery.py <url|package folder> [chrome]")
    harness.browsers(sys.argv[2:], default=("chrome",), supported=("chrome",),
                     reason="device hints and the WebGL fault hooks are set up for Chrome")
    with harness.package_url(sys.argv[1]) as base, sync_playwright() as pw, harness.browser(pw, "chrome") as browser:
        info = browser.new_context()
        try:
            build = info.request.get(base + "build.json")
            release = not build.ok or build.json().get("release")
            if release:
                harness.require_lite(base, "boot_recovery")
        finally:
            info.close()
        if base in ("http://127.0.0.1:8080/", "http://localhost:8080/"):
            check_local_debug(browser, base)
        check_local_hint(browser, base)
        check_error_checkpoints(browser, base)
        mac = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15) AppleWebKit/605.1.15 Version/18.0 Safari/605.1.15"
        android = "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 Chrome/128.0.0.0 Safari/537.36"
        check(browser, base, mac, "MacIntel", None, 6, 744, True, True)
        check(browser, base, mac, "MacIntel", None, 6, 744, True, True, recover=True)
        check(browser, base, android.replace("Android 10","Android 8.1"), "Linux armv8l", 2, 4, 800, True, True)
        check(browser, base, android, "Linux armv8l", 4, 8, 800, True, True)
        check(browser, base, android, "Linux armv8l", None, 8, 800, True, False)
        check(browser, base, android, "Linux armv8l", 8, 8, 800, False, False, recover=True)
        check(browser, base, android, "Linux armv8l", 4, 8, 800, True, True, drop_birch=True)
        desktop = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 Chrome/128.0.0.0 Safari/537.36"
        check(browser, base, desktop, "Linux x86_64", 4, 8, 800, True, True)
        check(browser, base, desktop, "Linux x86_64", None, 8, 800, True, False)
        if release:
            for feature in [28, 31]:
                check(browser, base, android, "Linux armv8l", 8, 8, 800, True, True, missing=feature)
        else:
            print("Preview without Lite, skipping fallback for unsupported WebAssembly features", flush=True)
        check(browser, base, android, "Linux armv8l", 8, 8, 800, False, False)
