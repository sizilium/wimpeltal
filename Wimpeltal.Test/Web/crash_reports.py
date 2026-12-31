"""Exercise the optional report receiver, including browser interruption recovery.

    python crash_reports.py <php.exe> [chrome|firefox|webkit ...]
    python crash_reports.py <wimpeltal_reports.py> [chrome|firefox|webkit ...]

With a PHP executable the PHP reference in Hosting/ runs on PHP's built-in
server. With the Python port of the receiver, a small local server serves the
page and passes /crash-report.php to the receiver, as the web server does on
the host. Both write only into a temporary folder.
"""
import json
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import threading
import urllib.error
import urllib.request
from tempfile import TemporaryDirectory
from time import sleep
from playwright.sync_api import sync_playwright
import harness


def decode(line):
    """Detail report D F C O M S, see Hosting/README.md."""
    assert 500000 <= line <= 999999, line
    d, f, c, o, m, s = (int(x) for x in str(line))
    return {"device": d, "flags": f, "cause": c, "origin": o, "memory": m, "seconds": s}


def test(browser, url, private):
    context = browser.new_context()
    page = context.new_page()
    landing = url + "diagnostics-test.html"
    log = private / "reports.ndjson"
    page.set_default_timeout(7500)
    page.goto(landing)
    assert page.evaluate("typeof wimpeltalDiagnostics") == "undefined"
    assert not log.exists()
    page.goto(landing + "?diagnose=1")
    page.evaluate("""() => {
        const d = wimpeltalDiagnostics;
        d.mark("art");
        d.art(19, 1, false);
        d.mark("textures");
        d.atlas(1536, 1536);
        d.mark("game");
        d.frame(5000, 44, 1, true);
    }""")
    other = context.new_page()
    other.goto(landing + "?diagnose=1")
    other.close()
    assert not log.exists()
    # Restore a tab's storage snapshot as left by a killed browser process.
    saved = page.evaluate("sessionStorage.getItem('wimpeltal.diagnostics:' + location.pathname)")
    assert json.loads(saved)["phase"] == "game"
    assert json.loads(saved)["checkpoint"] == 210502
    assert json.loads(saved)["hidden"] is False
    # The same tab, but hidden before it died: most likely discarded in the background.
    hidden = json.loads(saved)
    hidden["detail"] += 20000
    hidden["hidden"] = True
    page.goto(landing)
    page.evaluate("v => sessionStorage.setItem('wimpeltal.diagnostics:' + location.pathname, v)", saved)
    with page.expect_response(lambda r: "crash-report.php" in r.url and r.request.post_data_json["line"] >= 500000) as response:
        page.goto(landing + "?diagnose=1")
    assert response.value.status == 204
    with page.expect_response(lambda r: "crash-report.php" in r.url and r.request.post_data_json["code"] == "memory"
                              and r.request.post_data_json["line"] >= 500000) as response:
        page.evaluate("wimpeltalDiagnostics.fail('Out of memory: PRIVATE-SLOT.save')")
    assert response.value.status == 204
    assert not response.value.request.headers.get("referer"), response.value.request.headers
    page.goto(landing)
    page.evaluate("v => sessionStorage.setItem('wimpeltal.diagnostics:' + location.pathname, v)", json.dumps(hidden))
    with page.expect_response(lambda r: "crash-report.php" in r.url and r.request.post_data_json["line"] >= 500000):
        page.goto(landing + "?diagnose=1")
    # A regular reload must not report the page as interrupted, in every
    # browser. The page reloads itself (location.reload, as the browser's
    # reload button does): Playwright's page.reload() in Firefox (Juggler)
    # fires neither beforeunload nor pagehide and reports the navigation as
    # "navigate", which no visitor's reload does (measured 2.3.77, I1:
    # location.reload, goto and link navigation are clean in Chrome, Firefox
    # and WebKit; only the driver's reload in Firefox left a false report).
    with page.expect_navigation():
        page.evaluate("setTimeout(() => location.reload(), 0)")
    page.wait_for_load_state("domcontentloaded")
    page.wait_for_timeout(500)
    records = [json.loads(line) for line in log.read_text().splitlines()]
    # Both reports of a pair leave at once; the receiver may store them in
    # either order. The detail line is the one >= 500000.
    pairs = [sorted(records[i:i + 2], key=lambda r: r["line"]) for i in range(0, len(records), 2)]
    assert [(a["phase"], a["code"], b["phase"], b["code"]) for a, b in pairs] == [
        ("game", "interrupted") * 2, ("bootstrap", "memory") * 2, ("game", "interrupted") * 2], records
    assert all(a["line"] < 500000 <= b["line"] for a, b in pairs), records
    # The first report of each pair keeps the checkpoint, the second carries
    # the detail number.
    assert [a["line"] for a, b in pairs] == [210502, 0, 210502], records
    killed, memory, discarded = (decode(b["line"]) for a, b in pairs)
    assert killed["flags"] & 2 == 0 and discarded["flags"] & 2 == 2, (killed, discarded)
    assert killed["cause"] == 0 and memory["cause"] == 4 and memory["origin"] == 0, (killed, memory)
    assert killed["device"] == memory["device"] == 9, (killed, memory)
    assert "PRIVATE" not in log.read_text()
    api = url + "crash-report.php"
    record = dict(pairs[1][1])
    del record["utc"]
    assert context.request.get(api).status == 405
    assert context.request.post(api, data={**record, "name":"test"}).status == 400
    assert context.request.post(api, data={**record, "line": 1000001}).status == 400
    assert context.request.post(api, data={**record, "code":"x"*1024}).status == 413
    assert context.request.post(api, data=record, headers={"Sec-Fetch-Site":"cross-site"}).status == 403
    assert context.request.get(url + "reports.ndjson").status == 404
    log.write_bytes(b' ' * 1048576)
    assert context.request.post(api, data=record).status == 204
    assert (private / "previous.ndjson").stat().st_size == 1048576
    assert json.loads(log.read_text())["code"] == "memory"
    context.close()
    log.unlink()


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def wait_for(port):
    for _ in range(100):
        with socket.socket() as sock:
            if sock.connect_ex(("127.0.0.1", port)) == 0:
                return
        sleep(.05)
    raise RuntimeError("server did not start")


class Front(SimpleHTTPRequestHandler):
    """Static files plus the receiver path, like the host's web server."""
    receiver = ""

    def forward(self):
        length = int(self.headers.get("Content-Length") or 0)
        body = self.rfile.read(length) if length else None
        headers = {k: v for k, v in self.headers.items()
                   if k.lower() in ("content-type", "content-length", "sec-fetch-site")}
        request = urllib.request.Request(self.receiver, data=body, method=self.command, headers=headers)
        try:
            status = urllib.request.urlopen(request, timeout=10).status
        except urllib.error.HTTPError as error:
            status = error.code
        self.send_response(status)
        self.send_header("Content-Length", "0")
        self.end_headers()

    def do_POST(self):
        if self.path.startswith("/crash-report.php"):
            return self.forward()
        self.send_error(405)

    def do_GET(self):
        if self.path.startswith("/crash-report.php"):
            return self.forward()
        return super().do_GET()

    def log_message(self, *args):
        pass


if len(sys.argv) < 2:
    harness.fail_usage("crash_reports.py <php.exe|wimpeltal_reports.py> [chrome|firefox|webkit ...]")
names = harness.browsers(sys.argv[2:], supported=harness.BROWSERS)
with TemporaryDirectory() as folder, sync_playwright() as pw:
    root = Path(folder) / "public"
    root.mkdir()
    private = root.parent / "wimpeltal-reports"
    private.mkdir()
    shutil.copy(harness.ROOT / "Wimpeltal.Web" / "wwwroot" / "diagnostics.js", root)
    # PHP can return the index page for a missing .ndjson file. Keep the 404 check exact.
    (root / "diagnostics-test.html").write_text('<script src="diagnostics.js" data-version="2.3.42"></script>')
    port = free_port()
    address = f"127.0.0.1:{port}"
    servers, front = [], None
    if sys.argv[1].endswith(".py"):
        inner = free_port()
        servers.append(subprocess.Popen([sys.executable, sys.argv[1], str(inner), str(private)]))
        wait_for(inner)
        handler = type("Handler", (Front,), {"receiver": f"http://127.0.0.1:{inner}/crash-report.php"})
        front = ThreadingHTTPServer(("127.0.0.1", port), partial(handler, directory=str(root)))
        threading.Thread(target=front.serve_forever, daemon=True).start()
    else:
        shutil.copy(harness.ROOT / "Hosting" / "crash-report.php", root)
        servers.append(subprocess.Popen([sys.argv[1], "-n", "-S", address, "-t", str(root)], stderr=subprocess.DEVNULL))
    try:
        wait_for(port)
        for name in names:
            with harness.browser(pw, name, swiftshader=False) as browser:
                test(browser, "http://" + address + "/", private)
            print(name, "crash reporting passed", flush=True)
    finally:
        if front:
            front.shutdown()
        for server in servers:
            server.terminate()
            server.wait()
