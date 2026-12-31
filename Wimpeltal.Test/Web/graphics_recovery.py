"""Exercise WebGL context loss during startup and after reaching the menu.

Startup gets one retry with the original profile. A failure in a running game
must preserve the resume slot and wait for the player. Simulated iPad mini.
"""
import re
import sys
from playwright.sync_api import sync_playwright
import harness


# Same iPad profile and art as the normal 2.4.1 startup before removing
# safe mode. Retrying must not decode more than that normal startup.
RGBA_BUDGET = 33


def check(browser, base, mode):
    tablet = {"width": 744, "height": 1133}
    context = browser.new_context(has_touch=True, screen=tablet, viewport=tablet,
        user_agent="Mozilla/5.0 (iPad; CPU OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Version/18.0 Mobile/15E148 Safari/604.1")
    page = context.new_page()
    reports = []
    page.route("**/crash-report.php", lambda r: (reports.append(r.request.post_data_json), r.fulfill(status=204)))
    # Since 2.3.77 every report is followed by a detail line >= 500000
    # (Hosting/README.md); the checks below look at the checkpoint lines.
    def checkpoints():
        lines = [r for r in reports if r["line"] < 500000]
        details = [r for r in reports if r["line"] >= 500000]
        assert len(details) == len(lines), reports
        return lines
    page.add_init_script("""(() => {
        const mode = 'MODE';
        Object.defineProperty(navigator, "deviceMemory", {value: undefined});
        Object.defineProperty(navigator, "hardwareConcurrency", {value: 4});
        sessionStorage.starts = Number(sessionStorage.starts || 0) + 1;
        window.addEventListener("DOMContentLoaded", () => {
            const {lowBoot, lite, tablet} = document.documentElement.dataset;
            const profiles = JSON.parse(sessionStorage.profiles || "[]");
            profiles.push({lowBoot, lite, tablet});
            sessionStorage.profiles = JSON.stringify(profiles);
        });
        if (mode === 'alloc') {
            const get = WebGL2RenderingContext.prototype.getError;
            window.armed = sessionStorage.starts === '1';
            WebGL2RenderingContext.prototype.getError = function() {
                if (window.armed) { window.armed = false; window.injected = true; return this.OUT_OF_MEMORY; }
                return get.call(this);
            };
            return;
        }
        if (mode === 'missing') {
            const get = HTMLCanvasElement.prototype.getContext;
            HTMLCanvasElement.prototype.getContext = function(kind, ...args) {
                return kind === 'webgl2' ? null : get.call(this, kind, ...args);
            };
            return;
        }
        const upload = WebGL2RenderingContext.prototype.texImage2D;
        WebGL2RenderingContext.prototype.texImage2D = function(...args) {
            const result = upload.apply(this, args);
            if (!window.injected && (mode !== 'repeat' || args.length === 9 && args[3] >= 1024 && args[8] === null) && (mode === 'repeat' || sessionStorage.starts === '1')) {
                window.injected = true;
                this.getExtension("WEBGL_lose_context").loseContext();
            }
            return result;
        };
    })()""".replace("MODE", mode))
    try:
        page.goto(base + "?diagnose=1", wait_until="domcontentloaded")
        if mode != "missing":
            page.wait_for_function("Number(sessionStorage.starts) >= 2", timeout=90000)
        profile = 400000 if page.locator("meta[name=lite-runtime]").count() else 100000
        if mode == "missing":
            page.locator("#retry-start:visible").wait_for(timeout=90000)
            assert "WebGL 2" in page.locator("#startup-error").inner_text()
            page.wait_for_timeout(200)
            assert [r["code"] for r in checkpoints()] == ["no-webgl2"], reports
            assert checkpoints()[0]["line"] == profile, reports
        elif mode == "alloc":
            page.locator("#front-menu:visible").wait_for(timeout=90000)
            assert page.evaluate("document.documentElement.dataset.safeBoot") is None
            assert page.evaluate("Number(sessionStorage.starts)") == 2
            lines = checkpoints()
            assert [(r["phase"], r["code"]) for r in lines] == [("textures", "memory")], reports
            # In a running game: the failure arrives as BrowserGame.Frame passes it
            # on (Program.cs: catch -> BrowserInterop.Fail -> fail()).
            page.locator("[data-menu=new]").tap()
            page.locator("#touch-start").tap()
            page.locator("#production-guide header button").wait_for()
            page.wait_for_function("!sessionStorage.getItem('wimpeltal.bootRetry:' + location.pathname)")
            message = page.evaluate("""async () => {
                const game = await import("./wimpeltal.js");
                window.armed = true;
                try { game.texture(987654, 64, 64, 1, new Uint8Array(64 * 64 * 4)); }
                catch (error) { game.fail("JSException: " + error.message + "\\n   at BrowserTexture.Upload"); return error.message; }
                return "no failure";
            }""")
            assert message.startswith("WebGL 2 texture allocation failed"), message
            page.locator("#retry-start:visible").wait_for()
            alert = page.locator("#startup-error [role=alert]").inner_text()
            assert "Grafikspeicher" in alert or "graphics memory" in alert, alert
            assert not page.locator("#game-hud:visible").count()
            page.wait_for_timeout(300)
            assert [(r["phase"], r["code"]) for r in checkpoints()][-1][1] == "memory", reports
        else:
            target = "#front-menu" if mode == "once" else "#retry-start"
            page.locator(target + ":visible").wait_for(timeout=90000)
            assert page.evaluate("document.documentElement.dataset.safeBoot") is None
            assert page.evaluate("Number(sessionStorage.starts)") == 2
            lines = checkpoints()
            assert all(r["phase"] == "textures" and r["code"] == "contextlost" and profile <= r["line"] < profile + 100000
                       for r in lines), reports
            assert len(lines) == (1 if mode == "once" else 2), reports
            if mode == "repeat":
                assert lines[0]["line"] >= profile + 100 and lines[1]["line"] >= profile + 20100, reports
            if mode == "once":
                page.locator("[data-menu=new]").tap()
                page.locator("#touch-start").tap()
                page.locator("#production-guide header button").wait_for()
                page.wait_for_function("!sessionStorage.getItem('wimpeltal.bootRetry:' + location.pathname)")
                page.evaluate("document.querySelector('#game').getContext('webgl2').getExtension('WEBGL_lose_context').loseContext()")
                page.locator("#retry-start:visible").wait_for()
        page.wait_for_timeout(1200)
        assert page.evaluate("Number(sessionStorage.starts)") == (1 if mode == "missing" else 2)
        profiles = page.evaluate("JSON.parse(sessionStorage.profiles)")
        assert len(profiles) == (1 if mode == "missing" else 2) and profiles[0] == profiles[-1], profiles
        if mode == "alloc":
            # Engine stopped, no game behind the message.
            assert page.locator("#retry-start").is_visible()
        assert page.locator("#retry-start").is_visible()
        assert not page.locator("#production-guide").count()
        reader = page.context.new_page()
        reader.goto(base + "diagnose.html")
        history = reader.locator("pre").inner_text()
        assert "workers-directions.webp compact" in history and "HTTP 204" in history, history[-450:]
        assert "WebGL2 request" in history and "rgba-sum=" in history
        # Compare every attempt, including the retry, with a normal startup.
        art = max(int(v) for v in re.findall(r"rgba-sum=(\d+)MiB", history))
        print(mode, "rgba-sum", art, "MiB", flush=True)
        assert art <= RGBA_BUDGET, (mode, art, RGBA_BUDGET)
        assert "dotnet" not in reader.evaluate("performance.getEntriesByType('resource').map(e=>e.name).join()")
        if mode == "once":
            assert "graphics-retry" in history and "ready" in history and "contextlost" in history, history[-450:]
            assert checkpoints()[-1]["phase"] in ("game", "menu")
            print(history[-430:], flush=True)
        reader.locator("#clear").click()
        page.wait_for_timeout(150)
        page.evaluate("wimpeltalDiagnostics.trace('after deletion')")
        reader.reload()
        assert not reader.locator("pre").inner_text()
        reader.close()
        print(mode, reports, "passed", flush=True)
    except Exception:
        print(mode, reports, ascii(page.evaluate("[sessionStorage.starts,document.body.innerText.slice(0,250)]")), flush=True)
        raise
    finally:
        context.close()


if __name__ == "__main__":
    # graphics_recovery.py <url|package folder> [modes] [chrome]
    # modes: a comma list of once, repeat, missing, alloc (default: all).
    if len(sys.argv) < 2:
        harness.fail_usage("graphics_recovery.py <url|package folder> [once,repeat,missing,alloc] [chrome]")
    rest = sys.argv[2:]
    modes = ("once", "repeat", "missing", "alloc")
    if rest and rest[0] not in harness.BROWSERS:
        modes = tuple(rest.pop(0).split(","))
    harness.browsers(rest, default=("chrome",), supported=("chrome",),
                     reason="the WebGL fault hooks are set up for Chrome")
    with harness.package_url(sys.argv[1]) as base, sync_playwright() as pw, harness.browser(pw, "chrome") as browser:
        for mode in modes:
            check(browser, base, mode)
