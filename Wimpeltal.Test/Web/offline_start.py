"""Offline play in a real browser, on a copy of a release package.

One visit with network stores the game; after that it starts and plays without
network. The test also holds what must not change: with network every answer
comes from the host, a new package replaces the stored one, the host can
switch offline play off, and a page that embeds the game stores nothing.

Service workers are blocked in every other test (harness.browser); this one
allows them. A route of Playwright does not see requests a worker forwards, so
this test changes the files of the served copy instead of routing. "Without
network" means that the host hangs up on every request without an answer:
Playwright's own offline switch stops Firefox before the worker is asked.
The host answers like the production host (compressed copies, "no-cache",
"immutable" for files with a hash), and before the start without network the
browser's own caches are emptied where the browser allows it (Chrome), so that
only the stored game can carry that start. The browser runs with a German
locale: the runtime then also asks for its language files.
"""
import json
import re
import shutil
import sys
import tempfile
import threading
import time
from functools import partial
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

if len(sys.argv) != 3 or sys.argv[1].startswith(("http://", "https://")):
    harness.fail_usage("offline_start.py <package folder> <chrome|firefox|webkit>")
[name] = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
source = Path(sys.argv[1])
if not (source / "offline.json").is_file() or not (source / "sw.js").is_file():
    harness.fail_usage(f"{source} is not a release package with offline play (offline.json, sw.js)")
kill = Path(__file__).resolve().parents[2] / "Hosting" / "sw-kill.js"

STATE = """async () => {
    const registration = await navigator.serviceWorker.getRegistration();
    const names = await caches.keys();
    return { worker: !!registration, controlled: !!navigator.serviceWorker.controller,
             snapshots: names.filter(n => n.startsWith("wimpeltal-offline-")).sort(),
             other: names.filter(n => !n.startsWith("wimpeltal-offline-")).length,
             mark: localStorage.getItem("offline-test-mark"), state: document.documentElement.dataset.offline || "" };
}"""
PAGE_TEXT = "async () => (await (await fetch('index.html?probe=' + Date.now())).text())"
DROP_OTHER_CACHES = """async () => {
    for (const name of await caches.keys()) if (!name.startsWith("wimpeltal-offline-")) await caches.delete(name);
}"""
DROP_SNAPSHOTS = """async () => {
    for (const name of await caches.keys()) if (name.startsWith("wimpeltal-offline-")) await caches.delete(name);
}"""
IPAD = ("Mozilla/5.0 (iPad; CPU OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) "
        "Version/17.5 Mobile/15E148 Safari/604.1")
HASHED = re.compile(r"/_framework/[^/]*\.[a-z0-9]{10}\.[a-z.]+$")


class Host(harness._Release):
    """The package host; with down set it hangs up on every request."""
    down = False

    def do_GET(self):
        if Host.down:
            self.close_connection = True
            return
        super().do_GET()

    def end_headers(self):
        path, _, query = self.path.partition("?")
        fixed = HASHED.search(path) or query.startswith("art=")
        self.send_header("Cache-Control", "public, max-age=31536000, immutable" if fixed else "no-cache")
        super().end_headers()


def change(path, text):
    """Writes a file of the served copy; its compressed copies would hide the change."""
    for suffix in (".br", ".gz"):
        # Windows refuses while the server still sends the file.
        for attempt in range(50):
            try:
                Path(str(path) + suffix).unlink(missing_ok=True)
                break
            except PermissionError:
                if attempt == 49:
                    raise
                time.sleep(.1)
    path.write_text(text, encoding="utf8")


def menu(page, url, query="index.html?lang=en"):
    page.goto(url + query, wait_until="domcontentloaded")
    page.locator("#front-menu:visible, #startup-error:visible").first.wait_for(timeout=120000)
    assert page.locator("#front-menu").is_visible(), page.locator("#setup").inner_text()[:300]


def unreachable(page, url):
    try:
        page.goto(url + "index.html?lang=en", wait_until="domcontentloaded", timeout=20000)
    except Exception:
        # Let the browser finish showing its own error page before the next address.
        page.wait_for_timeout(1500)
        page.goto("about:blank")
        return True
    return not page.locator("#front-menu").is_visible()


def offline_state(page, wanted, seconds=180):
    page.locator(f"html[data-offline={wanted}]").wait_for(state="attached", timeout=seconds * 1000)


def play(page):
    page.locator("[data-menu=new]").click()
    page.locator("#touch-start").click()
    page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0")
    guide = page.locator("#production-guide footer > button")
    try:
        guide.wait_for(timeout=4000)
        guide.click()
    except Exception:
        pass
    page.locator("#game-hud:not([hidden])").wait_for()
    page.wait_for_timeout(3000)
    assert not page.locator("#startup-error").is_visible()


with tempfile.TemporaryDirectory(prefix="wimpeltal-offline-") as temp:
    site = Path(temp) / "site"
    shutil.copytree(source, site)
    index, build, config, worker = site / "index.html", site / "build.json", site / "game-config.json", site / "sw.js"
    original = index.read_text(encoding="utf8")
    change(site / "embed.html",
           '<!doctype html><title>embed</title><iframe src="index.html?lang=en" style="width:1200px;height:760px"></iframe>')

    server = harness.Server(("127.0.0.1", 0), partial(Host, directory=str(site)))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{server.server_port}/"
    with sync_playwright() as pw, harness.browser(pw, name) as browser:
        context = browser.new_context(service_workers="allow", locale="de-DE", viewport={"width": 1280, "height": 800})
        context.set_default_timeout(90000)
        # A lost connection is reported by the browser itself on the console;
        # which requests may be lost is checked below, request by request.
        watch = harness.Guard(context, allow=[r"ERR_EMPTY_RESPONSE|ERR_CONNECTION|ERR_FAILED|NetworkError|Failed to load resource"])
        lost = []

        def failed(request):
            # The worker tries the page itself on the network first, and that
            # try is expected to fail; what counts is what the page did not get.
            if request.url.startswith(url) and request.service_worker is None:
                lost.append(request.url[len(url):])
        context.on("requestfailed", failed)
        page = context.new_page()

        def nothing_lost(label):
            # Music is not stored, and a report cannot be sent without network.
            missed = [path for path in lost if not path.startswith(("audio/", "crash-report.php"))]
            assert not missed, (label + ": the stored game lacks files", missed[:8])
            lost.clear()

        # 1. First visit: not controlled by a worker, the game is stored in the background.
        menu(page, url)
        page.evaluate("localStorage.setItem('offline-test-mark', 'kept')")
        first = page.evaluate(STATE)
        assert not first["controlled"], ("the first visit must not be taken over by the worker", first)
        offline_state(page, "ready")
        stored = page.evaluate(STATE)
        assert stored["worker"] and len(stored["snapshots"]) == 1, stored
        listed = json.loads((site / "offline.json").read_text(encoding="utf8"))
        count = page.evaluate("""async name => (await (await caches.open(name)).keys()).length""", stored["snapshots"][0])
        expected = len(listed["common"]) + len(listed["runtime"]) + len(listed["lite"]) + 1
        assert count == expected, (count, expected)
        assert not any(f.startswith("audio/") or f.endswith((".br", ".gz")) or f == "sw.js"
                       for group in ("common", "runtime", "lite") for f in listed[group]), "offline.json lists files that must stay out"

        # 2. With network, under the worker: the host's answer wins over the snapshot.
        change(index, original.replace("</body>", "<!-- changed on the host --></body>"))
        menu(page, url)
        online = page.evaluate(STATE)
        assert online["controlled"], ("the second visit must run under the worker", online)
        assert "changed on the host" in page.evaluate("document.documentElement.outerHTML"), "with network the page must come from the host"
        assert "changed on the host" in page.evaluate(PAGE_TEXT), "with network a file must come from the host"
        offline_state(page, "ready")
        nothing_lost(name + " online")

        # 3. Without network: menu, a new game, the folder address and the lite runtime.
        # The host copy stays changed and the browser's other caches are emptied:
        # only the snapshot can answer now.
        page.evaluate(DROP_OTHER_CACHES)
        if name == "chrome":
            context.new_cdp_session(page).send("Network.clearBrowserCache")
        Host.down = True
        menu(page, url)
        assert "changed on the host" not in page.evaluate("document.documentElement.outerHTML"), "offline the page must come from the snapshot"
        assert "changed on the host" not in page.evaluate(PAGE_TEXT), "offline a file must come from the snapshot"
        offline_state(page, "ready", 30)
        play(page)
        menu(page, url, "")
        menu(page, url, "index.html?lang=de&lite=1")
        assert page.locator("html").get_attribute("data-lite") == "true", "?lite=1 did not take the lite runtime"
        play(page)
        nothing_lost(name + " offline")
        watch.check(name + " offline")
        # Counter-check: without the snapshot the same start must fail.
        page.evaluate(DROP_SNAPSHOTS)
        assert unreachable(page, url), "the game started without network and without a snapshot: the test proves nothing"
        lost.clear()
        watch.clear()  # WebKit reports the page that could not load as a page error
        Host.down = False
        change(index, original)
        menu(page, url)
        offline_state(page, "ready")

        # 4. A new package on the host replaces the snapshot.
        info = json.loads(build.read_text(encoding="utf8"))
        info["contentSha256"] = "0123456789abcdef" + info["contentSha256"][16:]
        change(build, json.dumps(info))
        change(index, original.replace("</body>", "<!-- second package --></body>"))
        menu(page, url)
        deadline = time.time() + 180
        while time.time() < deadline:
            now = page.evaluate(STATE)
            if now["state"] == "ready" and now["snapshots"] == ["wimpeltal-offline-0123456789abcdef"]:
                break
            page.wait_for_timeout(500)
        else:
            raise AssertionError(("the new package did not replace the snapshot", now))
        Host.down = True
        menu(page, url)
        assert "second package" in page.evaluate(PAGE_TEXT), "offline the new package must be served"
        nothing_lost(name + " offline, second package")
        Host.down = False

        # 5. The emergency worker file: the snapshots go, nothing is answered any more, the rest stays.
        worker_file = worker.read_text(encoding="utf8")
        change(worker, kill.read_text(encoding="utf8"))
        page.goto(url + "diagnose.html", wait_until="domcontentloaded")
        deadline = time.time() + 60
        while time.time() < deadline:
            now = page.evaluate(STATE)
            if not now["snapshots"]:
                break
            # With a reload twice a second this step failed in two of four
            # runs on one package (2.3.80); with three seconds it passed five
            # of five. Assumed, not proven: Chrome looks for a new worker file
            # about a second after a page load and puts that off while the old
            # worker still answers requests, so fast reloads starve the update.
            page.wait_for_timeout(3000)
            page.goto(url + "diagnose.html", wait_until="domcontentloaded")
        else:
            raise AssertionError(("sw-kill.js did not remove the snapshots", now))
        assert now["mark"] == "kept" and now["other"] >= 1, ("sw-kill.js removed more than the offline data", now)
        watch.check(name + " update")
        Host.down = True
        assert unreachable(page, url), "after sw-kill.js nothing may be answered without network"
        lost.clear()
        watch.clear()
        Host.down = False
        change(worker, worker_file)

        # 6. The host switches offline play off: worker and snapshots go, the rest stays.
        menu(page, url)
        offline_state(page, "ready")
        setting = json.loads(config.read_text(encoding="utf8"))
        change(config, json.dumps({**setting, "offline": False}))
        menu(page, url)
        offline_state(page, "off", 60)
        off = page.evaluate(STATE)
        assert not off["worker"] and not off["snapshots"], ("switched off, but worker or snapshot remain", off)
        assert off["mark"] == "kept" and off["other"] >= 1, ("switching off removed more than the offline data", off)
        change(config, json.dumps(setting))
        watch.check(name)
        context.close()

        # 7. Embedded in another page: no worker, nothing stored.
        context = browser.new_context(service_workers="allow", locale="de-DE", viewport={"width": 1280, "height": 800})
        context.set_default_timeout(90000)
        watch = harness.Guard(context)
        page = context.new_page()
        page.goto(url + "embed.html", wait_until="domcontentloaded")
        frame = page.frame_locator("iframe")
        frame.locator("#front-menu").wait_for(timeout=120000)
        page.wait_for_timeout(9000)
        inside = page.frames[1].evaluate(STATE)
        assert not inside["worker"] and not inside["snapshots"] and not inside["state"], ("an embedded game must store nothing", inside)
        watch.check(name + " embedded")
        context.close()

        # 8. A tablet that always runs on the lite runtime stores no full runtime
        # and must start and play without network from that smaller snapshot.
        context = browser.new_context(service_workers="allow", locale="de-DE", viewport={"width": 1180, "height": 820},
                                      user_agent=IPAD)
        context.set_default_timeout(90000)
        watch = harness.Guard(context, allow=[r"ERR_EMPTY_RESPONSE|ERR_CONNECTION|ERR_FAILED|NetworkError|Failed to load resource"])
        context.on("requestfailed", failed)
        page = context.new_page()
        lost.clear()
        menu(page, url)
        root = page.locator("html")
        assert root.get_attribute("data-lite") == "true" and root.get_attribute("data-safe-boot") != "true", \
            "the tablet profile did not start on the lite runtime"
        offline_state(page, "ready")
        tablet = page.evaluate(STATE)
        count = page.evaluate("""async name => (await (await caches.open(name)).keys()).length""", tablet["snapshots"][0])
        common = set(listed["common"])
        compact = {key for key in common if "compact/" + key in common and key != "windmill.webp"}
        expected = len(common - compact) + len(listed["lite"]) + len(listed.get("tablet", [])) + 1
        assert count == expected, ("a tablet should store only compact art, lite and its own runtime", count, expected)
        page.evaluate("localStorage.setItem('wimpeltal.graphics','high')")
        page.evaluate(DROP_OTHER_CACHES)
        if name == "chrome":
            context.new_cdp_session(page).send("Network.clearBrowserCache")
        Host.down = True
        menu(page, url)
        play(page)
        nothing_lost(name + " tablet offline")
        watch.check(name + " tablet")
        Host.down = False
        context.close()
    server.shutdown()
    server.server_close()
    print(name, "offline start, play, lite runtime, update, emergency file, off switch, embedding and tablet passed")
