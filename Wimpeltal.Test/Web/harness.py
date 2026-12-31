"""Shared start-up, browser and failure checks for the Wimpeltal web tests.

Import it from a test script in this folder (Python puts the script's folder
on sys.path). It can also serve a package for the runner:

    py -X utf8 harness.py serve <package folder>      # prints "PORT <n>"
    py -X utf8 harness.py hash <package folder>        # prints the content hash

Conventions shared with Test-Web.ps1:
- exit code 0 passed, 77 skipped (the test cannot run in that browser or
  profile), anything else failed;
- browser names are chrome, firefox and webkit; anything else is an error.
"""
import contextlib
import hashlib
import json
import os
import re
import sys
import threading
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))
from serve_web import Handler, Server  # noqa: E402

SKIP = 77
BROWSERS = ("chrome", "firefox", "webkit")


def fail_usage(message):
    print("USAGE ERROR:", message, file=sys.stderr, flush=True)
    raise SystemExit(2)


def browsers(names, default=("chrome", "firefox"), supported=("chrome", "firefox"), reason=""):
    """Validate requested browser names. Unknown names are an error.

    Names the test cannot run in are reported as skipped. If nothing is left
    the process ends with the skip code, never with "passed".
    """
    names = list(names) or list(default)
    unknown = [n for n in names if n not in BROWSERS]
    if unknown:
        fail_usage(f"unknown browser {unknown}; expected one of {', '.join(BROWSERS)}")
    run = []
    for name in names:
        if name in supported:
            run.append(name)
        else:
            print(f"SKIPPED {name}: {reason or 'not supported by this test'}", flush=True)
    if not run:
        raise SystemExit(SKIP)
    return run


def skip(reason):
    print("SKIPPED:", reason, flush=True)
    raise SystemExit(SKIP)


def launch_options(name, swiftshader=True):
    """Headless, muted launch options. Returns (browser type attribute, options)."""
    if name == "chrome":
        args = ["--mute-audio"]
        if swiftshader:
            args.append("--enable-unsafe-swiftshader")
        return "chromium", {"channel": "chrome", "headless": True, "args": args}
    if name == "firefox":
        # Firefox has no mute switch; volume_scale silences the output device only,
        # Web Audio graphs and analysers still see the full signal.
        return "firefox", {"headless": True, "firefox_user_prefs": {
            "webgl.force-enabled": True, "media.volume_scale": "0.0"}}
    if name == "webkit":
        return "webkit", {"headless": True}
    fail_usage(f"unknown browser {name!r}")


def engine(pw, name, swiftshader=True):
    kind, options = launch_options(name, swiftshader)
    return getattr(pw, kind), options


# Playwright's WebKit build for Windows (26.0, measured 2026-12-16) hands out
# memory that is not empty when a WebAssembly memory grows: the new pages hold
# data of earlier, freed blocks (10 of 10 game starts, also with 2.3.76; Chrome
# and Firefox 0 of 5). The specification requires zeroes and the .NET runtime
# relies on them: its garbage collector then reads a stray pointer in a fresh
# block and the start dies with "Out of bounds memory access" (2.3.77: 7 of 26
# contexts that load the game repeatedly; with the pages cleared 0 of 14).
# This is a fault of the test browser, not of the game, so the harness clears
# such pages. WIMPELTAL_WEBKIT_RAW=1 leaves the engine as it is.
WEBKIT_ZERO_GROW = """(() => {
    const grow = WebAssembly.Memory.prototype.grow;
    window.__dirtyGrows = 0;
    WebAssembly.Memory.prototype.grow = function (pages) {
        const old = grow.call(this, pages);
        const total = this.buffer.byteLength, begin = old * 65536;
        if (begin < total) {
            const view = new Uint32Array(this.buffer, begin, (total - begin) >> 2);
            for (let i = 0; i < view.length; i++) if (view[i]) { window.__dirtyGrows++; view.fill(0, i); break; }
        }
        return old;
    };
})();"""


def _clear_grown_memory(instance):
    new_context, new_page = instance.new_context, instance.new_page

    def context(*args, **kwargs):
        made = new_context(*args, **kwargs)
        made.add_init_script(WEBKIT_ZERO_GROW)
        return made

    def page(*args, **kwargs):
        made = new_page(*args, **kwargs)
        made.add_init_script(WEBKIT_ZERO_GROW)
        return made

    instance.new_context, instance.new_page = context, page


def use_mill(target):
    """Keep normal game tests on the short loading screen, including reloads."""
    target.add_init_script("try { localStorage.setItem('wimpeltal.intro','off') } catch {}")


def _browser_defaults(instance, intro):
    """Keep the offline worker out of every test that does not ask for it.

    A release package registers sw.js after the menu and then stores the
    whole game in the background. A worker also hides the requests it
    forwards from Playwright's routes, which many tests use to inject
    faults. Blocked, register() answers with nothing and offline.js stops.
    A test passes service_workers="allow" to get the real behaviour
    (offline_start.py).
    """
    new_context, new_page = instance.new_context, instance.new_page

    def create(factory, *args, **kwargs):
        kwargs.setdefault("service_workers", "block")
        made = factory(*args, **kwargs)
        if not intro:
            use_mill(made)
        return made

    def context(*args, **kwargs):
        return create(new_context, *args, **kwargs)

    def page(*args, **kwargs):
        return create(new_page, *args, **kwargs)

    instance.new_context, instance.new_page = context, page


@contextlib.contextmanager
def browser(pw, name, swiftshader=True, *, intro=False, **extra):
    """Launch a browser and always close it, also after a failed assertion."""
    kind, options = engine(pw, name, swiftshader)
    instance = kind.launch(**{**options, **extra})
    _browser_defaults(instance, intro)
    if name == "webkit" and os.environ.get("WIMPELTAL_WEBKIT_RAW") != "1":
        _clear_grown_memory(instance)
    try:
        yield instance
    finally:
        with contextlib.suppress(Exception):
            instance.close()


# Console messages of type "error" that are not a fault of the game. Every
# entry names why it is harmless. Tests add their own expected entries for
# faults they inject on purpose (aborted downloads and the like).
ALLOWED_CONSOLE = [
]


class Guard:
    """Collect page errors, unexpected console errors and crash reports.

    Attach it to a context (all pages) or a single page. check() raises with
    everything collected. Crash reports are answered locally with 204, so a
    report never leaves this machine.
    """

    def __init__(self, target, allow=(), reports_allowed=False):
        self.errors, self.console, self.reports, self.crashes = [], [], [], []
        self.allow = [re.compile(p) for p, _ in ALLOWED_CONSOLE] + [re.compile(p) for p in allow]
        self.reports_allowed = reports_allowed
        target.route("**/crash-report.php*", self._report)
        if hasattr(target, "pages"):  # BrowserContext
            for page in target.pages:
                self._watch(page)
            target.on("page", self._watch)
        else:
            self._watch(target)

    def _report(self, route):
        try:
            self.reports.append(route.request.post_data_json)
        except Exception:
            self.reports.append(route.request.post_data)
        route.fulfill(status=204)

    def _watch(self, page):
        page.on("pageerror", lambda e: self.errors.append(str(e)[:600]))
        page.on("crash", lambda *_: self.crashes.append(page.url))
        page.on("console", self._console)

    def _console(self, message):
        if message.type != "error":
            return
        text = message.text
        if any(p.search(text) for p in self.allow):
            return
        self.console.append(text[:600])

    def expect(self, *patterns):
        """Allow console errors caused by a fault the test injects itself."""
        self.allow += [re.compile(p) for p in patterns]

    def clear(self):
        self.errors.clear()
        self.console.clear()

    def problems(self):
        found = {}
        if self.errors:
            found["page errors"] = self.errors[:8]
        if self.console:
            found["console errors"] = self.console[:8]
        if self.crashes:
            found["crashed pages"] = self.crashes
        if self.reports and not self.reports_allowed:
            found["crash reports"] = self.reports[:4]
        return found

    def check(self, label=""):
        found = self.problems()
        assert not found, (label, found)


def reload(page, wait_until="domcontentloaded"):
    """Reload as a visitor does (location.reload, like the browser's button).

    Playwright's page.reload() in Firefox fires neither beforeunload nor
    pagehide, so the game counts it as an interrupted session and, with
    ?diagnose=1, reports it (2.3.77, I1). No visitor's reload does that.
    """
    with page.expect_navigation(wait_until=wait_until):
        page.evaluate("setTimeout(() => location.reload(), 0)")


def require_lite(url, test):
    """Skip (77) a test that checks the lite runtime when the package has no lite\\
    (a plain developer build; every release carries it, see Publish-Web.ps1)."""
    import urllib.request, urllib.error
    try:
        with urllib.request.urlopen(url + "lite/_framework/blazor.boot.json", timeout=10) as answer:
            if answer.status == 200:
                return
    except urllib.error.URLError:
        pass
    skip(f"{test} checks the lite runtime; this package has no lite\\ (not a release build)")


def diagnose(url):
    """Turn on the opt-in diagnostics so that a crash report would be sent.

    WIMPELTAL_TEST_PLAIN=1 keeps the plain address instead, so that a matrix row
    still covers the default start path that visitors get (no diagnostics code).
    """
    if os.environ.get("WIMPELTAL_TEST_PLAIN") == "1":
        return url
    return url + ("&" if "?" in url else "?") + "diagnose=1"


class _Quiet(Handler):
    def log_message(self, *args):
        pass


class _Release(_Quiet):
    """Also serves the precompressed .br copies like a production host."""

    def send_head(self):
        path = Path(self.translate_path(self.path))
        encoded = Path(str(path) + ".br")
        if ("br" not in self.headers.get("Accept-Encoding", "") or "Range" in self.headers
                or not path.is_file() or not encoded.is_file()):
            return super().send_head()
        self.remaining = None
        self.send_response(200)
        self.send_header("Content-Type", self.guess_type(str(path)))
        self.send_header("Content-Encoding", "br")
        self.send_header("Vary", "Accept-Encoding")
        self.send_header("Content-Length", str(encoded.stat().st_size))
        self.end_headers()
        return encoded.open("rb")


@contextlib.contextmanager
def serve(directory, compressed=False, sync_db=None):
    """Serve a folder read-only on a free 127.0.0.1 port. Yields the base URL."""
    from functools import partial
    handler = _Release if compressed else _Quiet
    server = Server(("127.0.0.1", 0), partial(handler, directory=str(directory)))
    server.sync_db = sync_db
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    try:
        yield f"http://127.0.0.1:{server.server_port}/"
    finally:
        server.shutdown()
        server.server_close()


@contextlib.contextmanager
def package_url(argument, compressed=False):
    """Accept a URL or a package folder. A folder is served for the duration."""
    if argument.startswith(("http://", "https://")):
        yield argument if argument.endswith("/") else argument + "/"
        return
    folder = Path(argument)
    if not (folder / "index.html").is_file():
        fail_usage(f"{folder} is not a web package (index.html missing)")
    with serve(folder, compressed) as url:
        yield url


def content_hash(folder):
    """SHA-256 over every file of a package except build.json, path-sorted."""
    folder = Path(folder)
    digest = hashlib.sha256()
    files = sorted((p for p in folder.rglob("*") if p.is_file()),
                   key=lambda p: p.relative_to(folder).as_posix())
    for path in files:
        rel = path.relative_to(folder).as_posix()
        if rel == "build.json":
            continue
        digest.update(f"{rel}\t{hashlib.sha256(path.read_bytes()).hexdigest()}\n".encode())
    return digest.hexdigest()


def package_info(folder):
    """Version and build data of a package folder, for receipts."""
    folder = Path(folder)
    info = {}
    build = folder / "build.json"
    if build.is_file():
        info = json.loads(build.read_text(encoding="utf8"))
    index = folder / "index.html"
    if index.is_file():
        match = re.search(r'data-version="([^"]+)"', index.read_text(encoding="utf8"))
        if match:
            info.setdefault("version", match.group(1))
            info["indexVersion"] = match.group(1)
    info["lite"] = (folder / "lite" / "_framework").is_dir()
    return info


def version_from_props():
    from xml.etree import ElementTree
    props = ElementTree.parse(ROOT / "Directory.Build.props")
    return ".".join(props.findtext(".//WimpeltalVersion" + p) for p in ("Major", "Minor", "Patch"))


def versions(names=BROWSERS):
    """Python, Playwright and browser versions for a run receipt."""
    import platform
    from importlib.metadata import version as package_version
    from playwright.sync_api import sync_playwright
    found = {"python": platform.python_version(), "playwright": package_version("playwright")}
    with sync_playwright() as pw:
        for name in names:
            try:
                with browser(pw, name) as instance:
                    found[name] = instance.version
            except Exception as error:  # a missing browser is recorded, not fatal here
                found[name] = "unavailable: " + str(error).splitlines()[0][:120]
    return found


def _main(argv):
    if len(argv) >= 2 and argv[0] == "serve":
        with serve(Path(argv[1]), compressed="--br" in argv) as url:
            print("PORT", url.rsplit(":", 1)[1].strip("/"), flush=True)
            threading.Event().wait()
    elif len(argv) == 2 and argv[0] == "hash":
        print(content_hash(argv[1]))
    elif argv[:1] == ["versions"]:
        print(json.dumps(versions(tuple(argv[1:]) or BROWSERS)))
    elif len(argv) == 2 and argv[0] == "info":
        print(json.dumps(package_info(argv[1])))
    else:
        fail_usage("harness.py serve <folder> [--br] | hash <folder> | info <folder> | versions [browser ...]")


if __name__ == "__main__":
    _main(sys.argv[1:])
