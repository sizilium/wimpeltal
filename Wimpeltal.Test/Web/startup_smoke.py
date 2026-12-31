"""Simulate failed downloads without affecting the user's active game."""
import re
import sys
from playwright.sync_api import sync_playwright
import harness

# Console lines that these deliberately broken downloads must produce. Any
# other console error, page error or crash report still fails the run.
NETWORK = (r"^Failed to load resource: net::ERR_CONNECTION_RESET$",)


GRAPHICS = {
    # German in Chrome (system locale), English in Firefox (en-US default).
    "lost": (r"^Grafikkontext unterbrochen\. Bitte die Seite neu laden, um weiterzuspielen\.$",
             r"^Graphics rendering was interrupted\. Reload the page to continue playing\.$"),
    # Since 2.3.77 (I1) the failed allocation ends the start like a lost context:
    # fail() logs its own message once (wimpeltal.js), no rejected call any more.
    "allocation": (r"^Error: WebGL 2 texture allocation failed \(1285\)$",),
}


def check_asset(browser, url, mode, module="System.Private.CoreLib"):
    """A fresh profile prevents the Blazor asset cache from bypassing a failed request."""
    page = browser.new_page(viewport={"width": 1366, "height": 768}, locale="de-CH")
    requests = []
    guard = harness.Guard(page)
    guard.expect(*NETWORK)
    if mode == "corrupt":
        # The flipped byte is the injected fault; the runtime logs it once per attempt.
        guard.expect(r"checksum mismatch")
    errors = guard.errors
    body = None

    def interrupt(route):
        nonlocal body
        byte_range = route.request.headers.get("range")
        requests.append(byte_range)
        if mode == "once" and len(requests) > 1:
            return route.continue_()
        if not byte_range:
            return route.abort("connectionreset")
        if body is None:
            response = page.request.get(route.request.url)
            assert response.status == 200
            body = response.body()
        if mode == "whole":
            # Some hosts ignore Range and send HTTP 200.
            return route.fulfill(status=200, body=body, content_type="application/wasm")
        first, last = map(int, re.fullmatch(r"bytes=(\d+)-(\d+)", byte_range).groups())
        last = min(last, len(body) - 1)
        part = body[first:last + 1]
        if mode == "corrupt" and first == 0:
            part = bytes([part[0] ^ 1]) + part[1:]
        route.fulfill(status=206, body=part, content_type="application/wasm",
                      headers={"Content-Range": f"bytes {first}-{last}/{len(body)}"})

    page.route(f"**/{module}*.wasm*", interrupt)
    page.goto(url, wait_until="domcontentloaded")
    page.wait_for_selector("#retry-start:visible, #front-menu:visible", timeout=90000)
    assert requests[:2] == [None, None], requests
    if mode == "corrupt":
        assert page.locator("#network-help").is_visible()
        assert page.locator("#retry-start").is_visible()
        assert any("checksum mismatch" in msg for msg in errors), errors
        # The checksum failure is the expected page error; nothing else may happen.
        # WebKit cuts the same page error short ("... failed 0 Error: Download ...").
        guard.errors[:] = [e for e in guard.errors if "checksum mismatch" not in e
                           and not re.match(r"Error: Failed to start platform\. Reason: Error: download '\S*/_framework/"
                                            + module + r"\.\w+\.wasm'", e)]
        guard.check(mode)
    else:
        guard.check(mode)
        assert page.locator("#front-menu").is_visible(), requests
        assert page.locator("#startup-error").is_hidden()
    if mode == "once":
        assert len(requests) == 2
    else:
        assert requests[2] == "bytes=0-262143", requests
        assert len(requests) == (3 if mode == "whole" else 2 + (len(body) + 262143) // 262144)
    print(module, mode, len(requests), "requests, expected outcome", flush=True)
    page.close()


def check_graphics_failure(browser, url, mode):
    """A failed atlas upload must not be masked by a later ready callback."""
    page = browser.new_page(viewport={"width": 768, "height": 1024}, has_touch=True)
    guard = harness.Guard(page)
    # The game logs its on-screen message once with console.error (observed text).
    guard.expect(*GRAPHICS[mode])
    page.add_init_script("""(() => {
        const proto = WebGL2RenderingContext.prototype;
        const upload = proto.texImage2D;
        proto.texImage2D = function(...args) {
            if (args.length === 9 && args[3] >= 1024 && !window.injected) {
                window.injected = true;
                if ('MODE' === 'lost')
                    this.canvas.dispatchEvent(new Event('webglcontextlost', {cancelable:true}));
                else
                    this.getError = () => this.OUT_OF_MEMORY;
            }
            return upload.apply(this,args);
        };
    })()""".replace("MODE", mode))
    page.goto(url, wait_until="domcontentloaded")
    page.locator("#retry-start").wait_for(timeout=60000)
    assert page.evaluate("window.injected")
    assert page.locator("#front-menu").is_hidden()
    assert page.locator("#startup-error").is_visible()
    # The injected loss or allocation failure is reported on screen, not as a script error.
    guard.check("graphics " + mode)
    page.close()


def check_stalled_boot(browser, url):
    # Freeze Blazor.start, then advance the real startup watchdog alone.
    page = browser.new_page(has_touch=True, viewport={"width": 744, "height": 1133})
    # This case sends one deliberate "startup" report; it is asserted below.
    guard = harness.Guard(page, reports_allowed=True)
    page.add_init_script("""(() => {
        const schedule = window.setTimeout;
        window.setTimeout = (fn, delay, ...args) => {
            if (delay === 90000) window.fireWatchdog = fn;
            return schedule(fn, delay, ...args);
        };
        Object.defineProperty(navigator,"platform",{value:"iPad"});
    })()""")
    page.route("**/blazor.webassembly.js", lambda route: route.fulfill(
        content_type="application/javascript", body="window.Blazor={start:()=>new Promise(()=>{})}"))
    page.goto(url + "?diagnose=1", wait_until="domcontentloaded")
    checkpoint = page.locator("#boot-checkpoint")
    checkpoint.wait_for(timeout=5000)
    assert " / runtime / " in checkpoint.inner_text()
    assert page.locator("#retry-start").is_hidden()
    reports = guard.reports
    with page.expect_response("**/crash-report.php"):
        page.evaluate("window.fireWatchdog()")
    assert " / runtime / " in checkpoint.inner_text()
    page.locator("#retry-start").wait_for(timeout=5000)
    assert page.locator("#front-menu").is_hidden()
    for _ in range(30):
        if len(reports) >= 2:
            break
        page.wait_for_timeout(100)
    pair = sorted(reports, key=lambda r: r["line"])
    assert len(pair) == 2 and [r["code"] for r in pair] == ["startup"] * 2, reports
    assert pair[0]["line"] < 500000 <= pair[1]["line"] <= 999999, reports
    assert all(pair[0][k] == pair[1][k] for k in ("version", "phase", "code")), reports
    device, flags, cause, origin, memory, seconds = (int(x) for x in str(pair[1]["line"]))
    # iPad (navigator.platform above), no error object, no origin. Flag 1 (lite) only
    # where the package ships the lite runtime (a release; a plain build has none).
    lite = 1 if page.evaluate("document.documentElement.dataset.lite === 'true'") else 0
    assert (device, flags, cause, origin) == (6, lite, 0, 0) and seconds <= 2, (lite, pair[1])
    page.unroute("**/blazor.webassembly.js")
    page.locator("#retry-start").tap()
    page.locator("#front-menu").wait_for(timeout=90000)
    assert page.evaluate("document.documentElement.dataset.safeBoot") is None
    assert len(reports) == 2, reports
    guard.check("stalled boot")
    print("stalled startup and normal retry passed", flush=True)
    page.close()


if len(sys.argv) < 2:
    harness.fail_usage("startup_smoke.py <url|package folder> [chrome|firefox ...]")
names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
with harness.package_url(sys.argv[1]) as url, sync_playwright() as playwright:
  for name in names:
    with harness.browser(playwright, name) as browser:
        for mode in ("once", "ranges", "corrupt", "whole"):
            check_asset(browser, url, mode)
        check_asset(browser, url, "ranges", "dotnet.native")
        page = browser.new_page(viewport={"width": 390, "height": 844}, locale="de-CH")
        page.set_default_timeout(60000)
        guard = harness.Guard(page)
        guard.expect(*NETWORK)
        # Injected faults of this case: both downloads are aborted once. Observed
        # messages (Chrome 158; Firefox below): the aborted request, the inline start script that
        # then finds no Blazor, and the failed dynamic import of wimpeltal.js.
        guard.expect(r"^Failed to load resource: net::ERR_FAILED$",
                     r"^ReferenceError: Blazor is not defined",
                     r"Failed to fetch dynamically imported module: \S*/wimpeltal\.js",
                     # Firefox 146: the aborted script is logged as a bare "Error",
                     # the import as "error loading dynamically imported module".
                     r"^Error$",
                     r"^TypeError: error loading dynamically imported module: \S*/wimpeltal\.js",
                     # WebKit 26: the same three faults in its own words.
                     r"^ReferenceError: Can't find variable: Blazor$",
                     r"^TypeError: Importing a module script failed\.$",
                     r"^Error: AggregateException_ctor_DefaultMessage \(TypeError: Importing a module script failed\.\)$")
        for pattern in ("**/blazor.webassembly.js*", "**/wimpeltal.js*"):
            page.route(pattern, lambda route: route.abort())
            page.goto(url, wait_until="domcontentloaded")
            page.locator("#retry-start").wait_for()
            assert page.locator(".loading-mill").is_hidden()
            assert page.locator("#loading").is_hidden()
            assert page.locator("#startup-error").is_visible()
            page.unroute(pattern)
        page.locator("#retry-start").click()
        page.locator("#front-menu").wait_for()
        assert page.locator("#startup-error").is_hidden()
        guard.check("module download")
        page.close()
        print(name, "recovered after runtime and module download failures")
        check_stalled_boot(browser, url)
        if name == "webkit":
            # Observed with WebKit 26: the hook on 9-argument texImage2D never fires
            # (window.injected stays false), so the fault cannot be injected this way.
            print("PARTLY SKIPPED webkit: graphics failure injection does not reach WebKit's atlas upload", flush=True)
        else:
            for mode in ("lost", "allocation"):
                check_graphics_failure(browser, url, mode)
            print(name, "graphics startup failures remained visible")
