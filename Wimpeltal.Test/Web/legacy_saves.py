"""Old save formats in the browser: IndexedDB, restart, load and continue.

Puts the unchanged reference saves of every earlier format (Fixtures/Saves,
all archived formats) into the browser's save store, restarts the page,
loads each one, lets the game run on and checks that the clock moves past the
saved time. A second restart checks that loading left the stored original
untouched (saves are only rewritten by an explicit save).

    py -X utf8 legacy_saves.py <url|package folder> <chrome|firefox>
"""
import base64
import gzip
import sys

from playwright.sync_api import sync_playwright

import harness

FIXTURES = harness.ROOT / "Wimpeltal.Test" / "Fixtures" / "Saves"
# format -> saved game time in seconds (see Fixtures/Saves/README.md)
LEGACY = {0: 360, 1: 420, 2: 0, 3: 469, 4: 284, 5: 355, 6: 173, 7: 507, 8: 617, 9: 369, 10: 281, 11: 316, 12: 300, 13: 74}
assert {p.name for p in FIXTURES.glob("format-*.save.gz")} == {
    f"format-{version}.save.gz" for version in LEGACY
}, "Update LEGACY when adding a reference save"

if len(sys.argv) != 3:
    harness.fail_usage("legacy_saves.py <url|package folder> <chrome|firefox|webkit>")
[name] = harness.browsers(sys.argv[2:], supported=("chrome", "firefox"),
                          reason="IndexedDB restart is required in Chrome and Firefox only")

STORE = """([key, encoded]) => new Promise((resolve, reject) => {
    const request = indexedDB.open("wimpeltal", 1);
    request.onupgradeneeded = () => request.result.createObjectStore("saves");
    request.onsuccess = () => {
        const tx = request.result.transaction("saves", key === null ? "readonly" : "readwrite");
        const store = tx.objectStore("saves");
        if (key !== null) store.put(Uint8Array.from(atob(encoded), c => c.charCodeAt(0)), key);
        const all = store.getAllKeys();
        tx.oncomplete = () => { request.result.close(); resolve(all.result); };
        tx.onerror = () => reject(tx.error);
    };
    request.onerror = () => reject(request.error);
})"""
DIGEST = """key => new Promise((resolve, reject) => {
    const request = indexedDB.open("wimpeltal", 1);
    request.onsuccess = () => {
        const get = request.result.transaction("saves").objectStore("saves").get(key);
        get.onsuccess = async () => {
            request.result.close();
            const bytes = get.result;
            if (!bytes) return resolve(null);
            const hash = await crypto.subtle.digest("SHA-256", bytes);
            resolve([...new Uint8Array(hash)].map(b => b.toString(16).padStart(2, "0")).join(""));
        };
        get.onerror = () => reject(get.error);
    };
    request.onerror = () => reject(request.error);
})"""


def seconds(text):
    h, m, s = (int(part) for part in text.strip().split(":"))
    return h * 3600 + m * 60 + s


def run(browser, url):
    import hashlib
    context = browser.new_context(viewport={"width": 960, "height": 760}, locale="de-CH")
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    q = page.locator
    start = harness.diagnose(url)
    page.goto(start, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    expected = {}
    for version in LEGACY:
        raw = gzip.decompress((FIXTURES / f"format-{version}.save.gz").read_bytes())
        expected[f"Format{version}.save"] = hashlib.sha256(raw).hexdigest()
        page.evaluate(STORE, [f"Format{version}.save", base64.b64encode(raw).decode()])
    # A fresh page has to read all eleven originals from IndexedDB. Keep that
    # engine for the whole list, returning via the same menu a player uses.
    page.goto(start, wait_until="domcontentloaded")
    for index, (version, saved) in enumerate(LEGACY.items()):
        if index:
            q("[data-hud=game]").click()
            q("[data-action=ShowQuit]:visible").click()
            q("[data-action=QuitConfirm]:visible").click()
        q("#front-menu [data-menu=load]").click(timeout=90000)
        slot = q(f'[data-hub=load] button[data-slot="Format{version}"]')
        # The menu can open before the world has finished loading. The
        # pending Load action needs the same startup budget as the main menu.
        slot.click(timeout=90000)
        hud = q("#game-hud")
        if version == 8:
            # This mission opens with its lesson card, which covers the bar until closed.
            q("#letter button").first.click()
        hud.wait_for()
        clock = q("#game-hud time").first
        page.wait_for_function("""s => {
            const t = document.querySelector('#game-hud time')?.textContent.trim().split(':').map(Number);
            return t && t.length === 3 && t[0]*3600 + t[1]*60 + t[2] >= s;
        }""", arg=saved, timeout=20000)
        first = seconds(clock.text_content())
        assert saved <= first < saved + 60, (version, first)
        # Keep playing: the simulation must advance beyond the loaded time.
        play = q("[data-hud=play]")
        if play.is_visible() and play.get_attribute("aria-pressed") != "true":
            play.click()
        page.wait_for_function("""s => {
            const t = document.querySelector('#game-hud time').textContent.trim().split(':').map(Number);
            return t[0]*3600 + t[1]*60 + t[2] >= s + 3;
        }""", arg=first, timeout=30000)
        print(name, f"format {version}: loaded at {first} s, continued to",
              seconds(clock.text_content()), "s", flush=True)
        guard.check(f"format {version}")
    # Loading must not rewrite the stored originals.
    page.goto(start, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    for key, digest in expected.items():
        assert page.evaluate(DIGEST, key) == digest, f"{key} changed by loading"
    guard.check("after restart")
    context.close()
    print(name, "legacy formats", sorted(LEGACY), "load from IndexedDB, continue and stay unchanged", flush=True)


with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
    with harness.browser(pw, name) as browser:
        run(browser, url)
