"""The game in Chrome on a weak Android tablet (emulator): start, play, store, play without network.

    py android_offline.py <package folder> [--keep]
    py android_offline.py <package folder> --coop <output folder>

Not part of the sets "gate" and "full": it needs Google's Android emulator
with a device (default name "weak_tab", 2 cores, 2 GB) and Chrome inside it.
Where they are: ANDROID_SDK_ROOT, ANDROID_AVD_HOME, WIMPELTAL_AVD. A running
emulator is used as it is; otherwise this test starts one and closes it at the
end (--keep leaves it running). The emulator runs with the graphics card of
the PC ("-gpu host"): with the software renderer "swiftshader" the emulator
program itself crashed twice (0xC0000005) while 2.3.77 was loading, after the
page was opened and before the menu (2026-12-16, emulator 37.3; "-gpu swangle"
also selected swiftshader, other software modes were not tried, and why it
crashes is not known). So the device is weak in memory and processor, not in
graphics.

The package is served on 127.0.0.1 and "adb reverse" makes the same port
reachable on the device as http://localhost:<port>/, a secure context, which
service workers need (the emulator's own host address 10.0.2.2 is none).
"Without network" means that the host hangs up, as in offline_start.py:
aeroplane mode would not cut the adb tunnel.

A package without offline.json (before 2.3.78) is only started and played,
which gives the comparison when a newer package fails here.
"""
import json
import os
import re
import subprocess
import sys
import threading
import time
from functools import partial
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

arguments = [a for a in sys.argv[1:] if a != "--keep"]
keep = "--keep" in sys.argv[1:]
coop = len(arguments)==3 and arguments[1]=="--coop"
if coop:
    out = Path(arguments[2])
    out.mkdir(parents=True, exist_ok=True)
    arguments = arguments[:1]
    keep = False
if len(arguments) != 1 or arguments[0].startswith(("http://", "https://")):
    harness.fail_usage("android_offline.py <package folder> [--keep]")
package = Path(arguments[0])
if not (package / "index.html").is_file() or not (package / "build.json").is_file():
    harness.fail_usage(f"{package} is not a release package (index.html, build.json)")

SDK = Path(os.environ.get("ANDROID_SDK_ROOT") or os.environ.get("ANDROID_HOME") or str(Path.home() / "android-sdk"))
AVD_HOME = os.environ.get("ANDROID_AVD_HOME") or str(Path.home() / ".android/avd")
AVD = os.environ.get("WIMPELTAL_AVD") or "weak_tab"
ADB = SDK / "platform-tools" / ("adb.exe" if os.name == "nt" else "adb")
EMULATOR = SDK / "emulator" / ("emulator.exe" if os.name == "nt" else "emulator")
CHROME = "com.android.chrome"
if not ADB.is_file() or not EMULATOR.is_file():
    harness.fail_usage(f"no Android SDK with emulator and platform-tools in {SDK} (ANDROID_SDK_ROOT)")
HASHED = re.compile(r"/_framework/[^/]*\.[a-z0-9]{10}\.[a-z.]+$")
# Android's memory killer names the process it ends. "has died" alone is not counted as a failure: the one
# such line that was read came with "Killing ...: isolated not needed", Chrome giving up a helper process.
# The page's own process is watched through Playwright's crash event.
KILLED = re.compile(r"(lowmemorykiller|lmkd).*com\.android\.chrome", re.I)
DIED = re.compile(r"com\.android\.chrome\S* .*has died")

STATE = """async () => {
    const out = { data: { ...document.documentElement.dataset }, deviceMemory: navigator.deviceMemory,
                  cores: navigator.hardwareConcurrency, agent: navigator.userAgent, secure: isSecureContext,
                  controlled: !!(navigator.serviceWorker && navigator.serviceWorker.controller), snapshots: [] };
    try {
        for (const name of (await caches.keys()).filter(n => n.startsWith("wimpeltal-offline-")))
            out.snapshots.push([name, (await (await caches.open(name)).keys()).length]);
        out.worker = !!(await navigator.serviceWorker.getRegistration());
        const estimate = navigator.storage && navigator.storage.estimate ? await navigator.storage.estimate() : null;
        if (estimate) out.usedMB = Math.round(estimate.usage / 1048576);
    } catch (error) { out.error = String(error); }
    return out;
}"""


def adb(*args, timeout=90):
    done = subprocess.run([str(ADB), *args], capture_output=True, text=True, timeout=timeout,
                          encoding="utf8", errors="replace")
    return ((done.stdout or "") + (done.stderr or "")).strip()


def note(text, **data):
    print(text, json.dumps(data, ensure_ascii=False) if data else "", flush=True)


def free():
    found = re.search(r"MemAvailable:\s+(\d+)", adb("shell", "cat", "/proc/meminfo"))
    return round(int(found.group(1)) / 1024) if found else None


class Host(harness._Release):
    """The package host; with down set it hangs up on every request."""
    down = False
    answered = 0

    def do_GET(self):
        if Host.down:
            self.close_connection = True
            return
        Host.answered += 1
        super().do_GET()

    def end_headers(self):
        path, _, query = self.path.partition("?")
        fixed = HASHED.search(path) or query.startswith("art=")
        self.send_header("Cache-Control", "public, max-age=31536000, immutable" if fixed else "no-cache")
        super().end_headers()


def device():
    """Returns the emulator process this test started, or None when one was already running."""
    started = None
    if coop and re.search(r"^\S+\s+(?:device|offline|unauthorized)\b",adb("devices"),re.M):
        raise RuntimeError("This benchmark needs its own disposable emulator.")
    if not re.search(r"^emulator-\d+\s", adb("devices"), re.M):
        environment = dict(os.environ, ANDROID_SDK_ROOT=str(SDK), ANDROID_HOME=str(SDK), ANDROID_AVD_HOME=AVD_HOME)
        started = subprocess.Popen(
            [str(EMULATOR), "-avd", AVD, "-gpu", "host", "-no-window", "-no-audio", "-no-boot-anim", "-no-snapshot",
             "-no-metrics", *(["-read-only"] if coop else [])], env=environment, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        note("emulator started", avd=AVD)
    limit = time.time() + 300
    while adb("shell", "getprop", "sys.boot_completed", timeout=30) != "1":
        assert started is None or started.poll() is None, "the emulator ended while starting"
        assert time.time() < limit, "Android did not finish starting within five minutes"
        time.sleep(3)
    assert CHROME in adb("shell", "pm", "list", "packages", CHROME), "no Chrome on this device"
    return started


def chrome():
    """Starts Chrome without its first-run pages and returns the local port of its remote control."""
    adb("shell", f"echo 'chrome --disable-fre --no-default-browser-check --no-first-run' > /data/local/tmp/chrome-command-line")
    adb("shell", "am", "set-debug-app", "--persistent", CHROME)
    adb("shell", "am", "start", "-n", f"{CHROME}/com.google.android.apps.chrome.Main", "-d", "about:blank")
    limit = time.time() + 120
    while "chrome_devtools_remote" not in adb("shell", "cat", "/proc/net/unix"):
        assert time.time() < limit, "Chrome on the device did not open its remote control"
        time.sleep(2)
    return int(adb("forward", "tcp:0", "localabstract:chrome_devtools_remote").split()[-1])


def menu(page, url, seconds=420):
    start = time.time()
    page.goto(url + "index.html?lang=en", wait_until="domcontentloaded", timeout=120000)
    page.locator("#front-menu:visible, #startup-error:visible").first.wait_for(timeout=seconds * 1000)
    assert page.locator("#front-menu").is_visible(), page.locator("#setup").inner_text()[:300]
    return round(time.time() - start, 1)


def play(page, seconds=300):
    start = time.time()
    page.locator("[data-menu=new]").click()
    page.locator("#touch-start").click(timeout=seconds * 1000)
    guide = page.locator("#production-guide footer > button")
    try:
        guide.wait_for(timeout=8000)
        guide.click()
    except Exception:
        pass
    page.locator("#game-hud:not([hidden])").wait_for(timeout=seconds * 1000)
    page.wait_for_timeout(8000)
    assert not page.locator("#startup-error").is_visible(), "the running game shows the start error"
    return round(time.time() - start, 1)


listed = json.loads((package / "offline.json").read_text(encoding="utf8")) if (package / "offline.json").is_file() else None
version = json.loads((package / "build.json").read_text(encoding="utf8")).get("version")
started = forwarded = server = None
try:
    started = device()
    forwarded = chrome()
    server = harness.Server(("127.0.0.1", 0), partial(Host, directory=str(package)))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    port = server.server_port
    adb("reverse", f"tcp:{port}", f"tcp:{port}")
    adb("logcat", "-c")
    url = f"http://localhost:{port}/"
    with sync_playwright() as pw:
        browser = pw.chromium.connect_over_cdp(f"http://127.0.0.1:{forwarded}")
        context = browser.contexts[0]
        page = context.pages[0] if context.pages else context.new_page()
        if coop:
            from types import SimpleNamespace
            from coop_performance import measure
            note("Android emulator",avd=AVD, freeMiB=free(), chrome=browser.version,
                 device=page.evaluate("[navigator.userAgent,navigator.deviceMemory,navigator.hardwareConcurrency]"))
            options=SimpleNamespace(limit=0,throttle=1,minutes=20,frames=120,out=out)
            for n in (3,4):
                measure(browser,url,n,options,android=True)
                note("available after closing tab",team=n,freeMiB=free())
            kills=[s for s in adb("logcat","-d","-v","brief",timeout=120).splitlines() if KILLED.search(s)]
            assert not kills, kills[:4]
            note("Android co-op passed",version=version)
            sys.exit(0)
        page.set_default_timeout(120000)
        errors, crashed = [], []
        page.on("pageerror", lambda error: errors.append(str(error)[:300]))
        page.on("crash", lambda: crashed.append(True))
        control = context.new_cdp_session(page)
        page.goto("about:blank")
        control.send("Storage.clearDataForOrigin", {"origin": url.rstrip("/"), "storageTypes": "all"})
        control.send("Network.clearBrowserCache")

        seconds = menu(page, url)
        state = page.evaluate(STATE)
        note("menu", version=version, seconds=seconds, freeMB=free(), data=state["data"], deviceMemory=state["deviceMemory"],
             cores=state["cores"], agent=state["agent"])
        assert state["secure"], "the page is no secure context; offline play cannot be checked"
        assert "Android" in state["agent"], "this is not Chrome on Android"

        if listed:
            page.locator("html[data-offline]:not([data-offline=preparing])").wait_for(state="attached", timeout=900000)
            state = page.evaluate(STATE)
            lite = state["data"].get("lite") == "true"
            expected = len(listed["common"]) + len(listed["lite"]) + 1 + (0 if lite else len(listed["runtime"]))
            note("stored", state=state["data"].get("offline"), snapshots=state["snapshots"], expected=expected,
                 liteForGood=lite, usedMB=state.get("usedMB"), freeMB=free())
            assert state["data"].get("offline") == "ready", ("the game was not stored", state["data"].get("offline"), state.get("error"))
            assert state["worker"] and len(state["snapshots"]) == 1 and state["snapshots"][0][1] == expected, \
                ("the stored game does not fit the runtime that started", state["snapshots"], expected)

        note("play with network", seconds=play(page), freeMB=free())
        assert not crashed, "the page crashed while playing"

        if listed:
            control.send("Network.clearBrowserCache")
            Host.down = True
            before = Host.answered
            seconds = menu(page, url)
            state = page.evaluate(STATE)
            assert state["controlled"], "the start without network did not run under the worker"
            note("menu without network", seconds=seconds, freeMB=free())
            note("play without network", seconds=play(page), freeMB=free())
            assert Host.answered == before, "the host answered although it was down"
            Host.down = False
        assert not crashed, "the page crashed"
        assert not errors, errors[:5]
        page.goto("about:blank")
    log = adb("logcat", "-d", "-v", "brief", timeout=120).splitlines()
    kills = [line[:200] for line in log if KILLED.search(line)]
    note("logcat", chromeProcessesEnded=sum(1 for line in log if DIED.search(line)), endedByMemoryKiller=len(kills))
    assert not kills, ("Android ended a Chrome process during the test", kills[:5])
    print("android", version, "start, play" + (", stored game and play without network" if listed else "") + " passed")
finally:
    Host.down = False
    if server:
        adb("reverse", "--remove", f"tcp:{server.server_port}")
        server.shutdown()
        server.server_close()
    if forwarded:
        adb("forward", "--remove", f"tcp:{forwarded}")
    if started and not keep:
        adb("emu", "kill")
        try:
            started.wait(60)
        except subprocess.TimeoutExpired:
            started.kill()
