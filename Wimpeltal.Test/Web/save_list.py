"""Save list (A3) and save failures (A4) in the browser.

- The list is ordered by last change (newest first), shows date and time in
  the page locale and, from the save itself, "free game" and the played time.
  Dates survive a restart (they are not file times).
- Deleting asks exactly once (touch, mouse and keyboard), removes the slot
  from IndexedDB and the list, never touches the resume slot, and refuses a
  slot another tab is playing.
- Repeated quick saves (F5) of one game keep one file.
- A full storage and a blocked storage get their own message; the game keeps
  running, and "save and leave" offers the delete list right there.

    py -X utf8 save_list.py <url|package folder> <screenshot folder> [chrome|firefox]

Storage full and blocked are simulated (IndexedDB calls throw the browser's
own DOMException names); a real quota was not exhausted.
"""
import base64
import gzip
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness

FIXTURES = harness.ROOT / "Wimpeltal.Test" / "Fixtures" / "Saves"
if len(sys.argv) < 3:
    harness.fail_usage("save_list.py <url|package folder> <screenshot folder> [chrome|firefox]")
target, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"),
                         reason="IndexedDB and Web Locks are checked in Chrome and Firefox")

PUT = """([key, encoded]) => new Promise((resolve, reject) => {
    const request = indexedDB.open("wimpeltal", 1);
    request.onupgradeneeded = () => request.result.createObjectStore("saves");
    request.onsuccess = () => {
        const tx = request.result.transaction("saves", "readwrite");
        tx.objectStore("saves").put(Uint8Array.from(atob(encoded), c => c.charCodeAt(0)), key);
        tx.oncomplete = () => { request.result.close(); resolve(); };
        tx.onerror = () => reject(tx.error);
    };
    request.onerror = () => reject(request.error);
})"""
KEYS = """() => new Promise((resolve, reject) => {
    const request = indexedDB.open("wimpeltal", 1);
    request.onsuccess = () => {
        const all = request.result.transaction("saves").objectStore("saves").getAllKeys();
        all.onsuccess = () => { request.result.close(); resolve(all.result.filter(key=>typeof key==="string").sort()); };
        all.onerror = () => reject(all.error);
    };
    request.onerror = () => reject(request.error);
})"""
RECOVERY = """write => new Promise((resolve, reject) => {
    const request = indexedDB.open("wimpeltal-recovery", 1);
    request.onupgradeneeded = () => request.result.createObjectStore("game");
    request.onsuccess = () => {
        const tx = request.result.transaction("game", write ? "readwrite" : "readonly");
        const store = tx.objectStore("game");
        if (write) { store.put("v2-test-slot", "revision"); store.put(new Uint8Array([7,7,7]), "snapshot"); }
        const rev = store.get("revision"), data = store.get("snapshot");
        tx.oncomplete = () => { request.result.close(); resolve([rev.result, data.result?.length]); };
        tx.onerror = () => reject(tx.error);
    };
    request.onerror = () => reject(request.error);
})"""
# Make IndexedDB writes fail the way a browser does when the quota is used
# up or storage is not allowed. Restored with window.restoreStorage().
FAIL = """kind => {
    const proto = IDBObjectStore.prototype;
    const put = proto.put, add = proto.add, open = indexedDB.open;
    const error = () => new DOMException(kind === "full" ? "The quota has been exceeded." : "The operation is insecure.",
        kind === "full" ? "QuotaExceededError" : "SecurityError");
    if (kind === "full") {
        // Like a real quota error: the write request aborts its transaction
        // and the transaction reports QuotaExceededError.
        const fail = function(original, value, key) {
            if (this.name !== "saves" || this.transaction.db.name !== "wimpeltal") return original.call(this, value, key);
            const tx = this.transaction;
            Object.defineProperty(tx, "error", {value: error(), configurable: true});
            tx.abort();
            return {};
        };
        proto.put = function(value, key) { return fail.call(this, put, value, key); };
        proto.add = function(value, key) { return fail.call(this, add, value, key); };
    } else {
        indexedDB.open = function(name, version) { if (name === "wimpeltal") throw error(); return open.call(indexedDB, name, version); };
    }
    window.restoreStorage = () => { proto.put = put; proto.add = add; indexedDB.open = open; };
}"""


def fixture(version):
    return base64.b64encode(gzip.decompress((FIXTURES / f"format-{version}.save.gz").read_bytes())).decode()


def run(browser, name, url):
    context = browser.new_context(viewport={"width": 390, "height": 844}, has_touch=True,
                                  is_mobile=name == "chrome", locale="en-GB")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    if name == "firefox":
        # Firefox has no mobile emulation: report a coarse pointer, as a phone does.
        context.add_init_script("""{
            const media = matchMedia.bind(window);
            window.matchMedia = query => /pointer:\\s*coarse/.test(query) && !/any-pointer/.test(query)
                ? {matches: true, media: query, onchange: null, addEventListener() {}, removeEventListener() {},
                   addListener() {}, removeListener() {}, dispatchEvent() { return false; }} : media(query);
        }""")
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    q = page.locator
    start = harness.diagnose(url)
    page.goto(start, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    assert page.evaluate("document.documentElement.classList.contains('touch-ui')"), "touch-ui"
    page.evaluate(PUT, ["Format0.save", fixture(0)])
    page.evaluate(PUT, ["Format1.save", fixture(1)])
    page.evaluate(PUT, ["quicksave-01-02-24-10-00-00.save", fixture(1)])
    page.evaluate(PUT, ["Spare.save", fixture(0)])
    recovery = page.evaluate(RECOVERY, True)
    page.evaluate("localStorage.setItem('wimpeltal.saveTimes', JSON.stringify({'Format1.save': new Date(2026,11,1,9,30).getTime()}))")

    def open_load(tab):
        tab.locator("[data-menu=load]").click()
        tab.locator("[data-hub=load] .slot-row").first.wait_for()

    def order(tab):
        return tab.locator("[data-hub=load] .slot-row").evaluate_all("rows => rows.map(r => r.dataset.name)")

    page.goto(start, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    open_load(page)
    # Newest first; undated saves after the dated ones, by name.
    assert order(page) == ["Format1", "quicksave-01-02-24-10-00-00", "Format0", "Spare"], order(page)
    meta = q("[data-hub=load] .slot-row small").all_inner_texts()
    assert "1 Dec 2026" in meta[0] and "Free game" in meta[0] and "7:00" in meta[0], meta
    assert "1 Feb 2024" in meta[1], meta
    assert "Free game" in meta[2] and "6:00" in meta[2], meta
    assert q("[data-hub=load] .slot-row b").nth(1).inner_text() == "Quick save"
    page.screenshot(path=out / f"{name}-load-list-390.png")
    for selector in ("button[data-slot]", ".slot-delete", ".hub-close"):
        for box in [b.bounding_box() for b in q(f"[data-hub=load] {selector}").all()]:
            assert box["height"] >= 44 and (selector == "button[data-slot]" or box["width"] >= 44), (selector, box)

    # Touch: cancel keeps it, the one confirmation deletes it.
    q('[data-delete="Format0"]').tap()
    confirm = q("[data-hub=load] .slot-confirm")
    confirm.wait_for()
    page.screenshot(path=out / f"{name}-delete-confirm-390.png")
    confirm.locator(".slot-keep").tap()
    assert confirm.is_hidden() and "Format0" in order(page)
    q('[data-delete="Format0"]').tap()
    confirm.locator(".slot-drop").tap()
    page.wait_for_function("() => !document.querySelector('[data-hub=load] [data-name=Format0]')")
    assert "Format0.save" not in page.evaluate(KEYS)
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SaveNames')").count("Format0") == 0
    assert page.evaluate(RECOVERY, False) == recovery, "resume slot must stay untouched"

    # Mouse and keyboard on a desktop window in the same browser profile.
    page.set_viewport_size({"width": 1280, "height": 800})
    q('[data-delete="Spare"]').focus()
    page.keyboard.press("Enter")
    confirm.wait_for()
    assert page.evaluate("document.activeElement.classList.contains('slot-keep')")
    page.keyboard.press("Escape")
    assert confirm.is_hidden() and "Spare" in order(page), order(page)
    q('[data-delete="Spare"]').click()
    confirm.locator(".slot-drop").click()
    page.wait_for_function("() => !document.querySelector('[data-hub=load] [data-name=Spare]')")
    page.screenshot(path=out / f"{name}-load-list-1280.png")

    # A second tab plays a game it saved as "Mine": the first tab must not
    # delete that slot. (The reference saves are AI-only games, watched as a
    # spectator, so the second tab starts its own game.)
    other = context.new_page()
    other.set_default_timeout(20000)
    other.goto(start, wait_until="domcontentloaded")
    other.locator("#front-menu").wait_for(timeout=90000)
    other.locator("[data-menu=new]").click()
    other.locator("#touch-start").click()
    hud = other.locator("[data-hud=game]")
    hud.wait_for()
    hud.click()
    other.locator("[data-hub=game] [data-action=ShowSave]").click()
    other.locator("#slot-name").fill("Mine")
    other.locator("#slot-write").click()
    other.locator("[data-hub=save]").wait_for(state="hidden")
    other.wait_for_timeout(500)
    # Saves of other tabs appear after a restart (the list is read at start).
    page.goto(start, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    open_load(page)
    q('[data-delete="Mine"]').click()
    confirm.locator(".slot-drop").click()
    q("[data-hub=load] > [role=alert]:not([hidden])").wait_for()
    assert "another tab" in q("[data-hub=load] > [role=alert]").inner_text()
    assert "Mine.save" in page.evaluate(KEYS)

    # Two quick saves of the running game keep one new quick save file.
    before = set(page.evaluate(KEYS))
    other.locator("#game").focus()
    for _ in range(2):
        other.keyboard.press("F5")
        other.wait_for_function("() => /saved|gespeichert/i.test(document.querySelector('#save-status').textContent)")
        other.wait_for_timeout(400)
    added = sorted(set(page.evaluate(KEYS)) - before)
    assert len(added) == 1 and added[0].startswith("quicksave-"), added
    # The player's earlier quick save is kept.
    assert "quicksave-01-02-24-10-00-00.save" in page.evaluate(KEYS)

    # Storage full: own message, the game runs on, the list deletes on the spot.
    other.evaluate(FAIL, "full")
    hud.click()
    other.locator("[data-hub=game] [data-action=ShowSave]").click()
    other.locator("#slot-name").fill("Full")
    other.locator("#slot-write").click()
    alert = other.locator("[data-hub=save] > [role=alert]")
    alert.wait_for()
    assert "storage is full" in alert.inner_text().lower(), alert.inner_text()
    assert other.evaluate("document.activeElement?.classList.contains('slot-delete')")
    other.screenshot(path=out / f"{name}-save-full.png")
    other.locator("[data-hub=save] .hub-close").click()
    # Save and leave: the delete list appears inside the leave dialog.
    hud.click()
    other.locator("[data-hub=game] [data-action=ShowQuit]").click()
    other.locator("#save-leave").click()
    cleanup = other.locator("[data-hub=quit] .slot-cleanup")
    cleanup.wait_for()
    assert other.locator("[data-hub=quit] > [role=alert]").is_visible()
    other.screenshot(path=out / f"{name}-leave-full.png")
    assert other.locator("[data-hub=quit]").is_visible() and other.locator("#front-menu").is_hidden()
    other.evaluate("restoreStorage()")
    other.locator("[data-hub=quit] [data-action=CloseBox]").click()

    # Storage blocked: a different message.
    other.evaluate(FAIL, "blocked")
    hud.click()
    other.locator("[data-hub=game] [data-action=ShowSave]").click()
    other.locator("#slot-name").fill("Blocked")
    other.locator("#slot-write").click()
    alert.wait_for()
    assert "does not allow saving" in alert.inner_text(), alert.inner_text()
    other.evaluate("restoreStorage()")
    other.locator("#slot-write").click()
    other.locator("[data-hub=save]").wait_for(state="hidden")
    assert "Blocked.save" in page.evaluate(KEYS)

    # Dates survive a restart; the new saves come first.
    other.close()
    page.goto(start, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    open_load(page)
    listed = order(page)
    assert listed[:3] == ["Blocked", added[0][:-5], "Mine"] and listed.index("Format1") == 3, listed
    assert "quicksave-01-02-24-10-00-00" in listed
    guard.check(name)
    context.close()
    print(name, "save list passed", flush=True)


with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            run(browser, name, url)
