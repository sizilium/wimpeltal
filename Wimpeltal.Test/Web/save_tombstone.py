"""Two save list repairs of 2.3.77 in the browser.

1. (R1-Web item 7) A deleted save stays deleted, also when the earlier "siedler" database still
holds an older copy under the same name (2.3.77, repair R1-Web item 7).

    py -X utf8 save_tombstone.py <url|package folder> [chrome|firefox ...]

The earlier database is read-only for the game (storage.js): it is never
changed or deleted. readSaves fills gaps from it, so deleting the current copy
of "Shared" used to let the older one come back at the next start. Now the
deletion leaves a mark (array key ["deleted", "Shared.save"]) in the current
store, in the same transaction as the deletion.

Checks: the delete works and survives two restarts; the earlier database is
unchanged; a save that exists only in the earlier database keeps no delete
button; a mark that cannot be written refuses the deletion (nothing deleted,
"Could not delete" shown).

2. (R1-Web item 8, Core quick save fallback) The rolling quick save of a
session cannot be replaced when another tab wrote over it: tab A quick-saves
(F5), tab B loads that quick save and saves over it by name, tab A quick-saves
again. The refused rolling save must fall back to a NEW quick save file, the
status line must end in the success state with no error left on screen, and
the list must then hold both quick saves.
"""
import base64
import os
import gzip
import sys
from playwright.sync_api import sync_playwright
import harness

SAVE = gzip.decompress((harness.ROOT / "Wimpeltal.Test" / "Fixtures" / "Saves" / "format-2.save.gz").read_bytes())

SEED = """encoded => new Promise((resolve, reject) => {
    const bytes = Uint8Array.from(atob(encoded), c => c.charCodeAt(0));
    const put = (name, keys) => new Promise((ok, fail) => {
        const req = indexedDB.open(name, 1);
        req.onupgradeneeded = () => req.result.createObjectStore("saves");
        req.onerror = () => fail(req.error);
        req.onsuccess = () => {
            const tx = req.result.transaction("saves", "readwrite");
            for (const key of keys) tx.objectStore("saves").put(bytes, key);
            tx.oncomplete = () => { req.result.close(); ok(); };
            tx.onabort = () => fail(tx.error);
        };
    });
    put("siedler", ["Old.save", "Shared.save"]).then(() => put("wimpeltal", ["Shared.save", "Mine.save"])).then(resolve, reject);
})"""

KEYS = """name => new Promise(resolve => {
    const req = indexedDB.open(name, 1);
    req.onsuccess = () => {
        const all = req.result.transaction("saves").objectStore("saves").getAllKeys();
        all.onsuccess = () => { req.result.close(); resolve(all.result.map(k => JSON.stringify(k)).sort()); };
    };
})"""


def boot(page, url):
    page.goto(url, wait_until="domcontentloaded")
    page.locator("#front-menu").wait_for(timeout=150000)


def listed(page):
    page.locator("#front-menu [data-menu=load]").click()
    panel = page.locator("[data-hub=load]")
    panel.locator(".slot-row").first.wait_for()
    page.wait_for_timeout(500)  # the delete buttons of read-only saves go after a key read
    rows = panel.locator(".slot-row").evaluate_all(
        "rows => rows.map(r => r.dataset.name + (r.querySelector('[data-delete]') ? '' : ' (no delete)'))")
    return panel, sorted(rows)


def close(page):
    page.locator("[data-hub=load] .hub-close").click()
    page.locator("#front-menu").wait_for(state="visible")


def check(browser, url, name):
    context = browser.new_context(viewport={"width": 1280, "height": 800})
    page = context.new_page()
    page.set_default_timeout(20000)
    guard = harness.Guard(page)
    try:
        boot(page, url)
        page.evaluate(SEED, base64.b64encode(SAVE).decode())
        harness.reload(page)
        page.locator("#front-menu").wait_for(timeout=150000)
        legacy_before = page.evaluate(KEYS, "siedler")
        panel, rows = listed(page)
        assert rows == ["Mine", "Old (no delete)", "Shared"], rows

        # A mark that cannot be written: nothing is deleted. (Skipped with
        # WIMPELTAL_TOMBSTONE_PLAIN=1, to show the plain bug on an old build.)
        plain = os.environ.get("WIMPELTAL_TOMBSTONE_PLAIN") == "1"
        page.evaluate("""() => {
            const put = IDBObjectStore.prototype.put;
            IDBObjectStore.prototype.put = function (value, key) {
                // The mark is refused the way a full or failing store refuses
                // a write: the transaction with the deletion in it aborts.
                const request = put.call(this, value, key);
                if (Array.isArray(key)) this.transaction.abort();
                return request;
            };
            window.restorePut = () => { IDBObjectStore.prototype.put = put; };
        }""")
        if not plain:
            panel.locator('[data-delete="Shared"]').click()
            panel.locator(".slot-confirm .slot-drop").click()
            panel.locator(":scope > [role=alert]:not([hidden])").wait_for()
            assert page.evaluate(KEYS, "wimpeltal") == ['"Mine.save"', '"Shared.save"'], "deleted without its mark"
        page.evaluate("restorePut()")
        if not plain:
            print(name, "mark refused: delete refused, save kept:", panel.locator(":scope > [role=alert]").inner_text(), flush=True)

        # The real deletion.
        panel.locator('[data-delete="Shared"]').click()
        panel.locator(".slot-confirm .slot-drop").click()
        page.wait_for_function("!document.querySelector('[data-hub=load] .slot-row[data-name=\"Shared\"]')")
        stored = page.evaluate(KEYS, "wimpeltal")
        assert plain or stored == ['"Mine.save"', '["deleted","Shared.save"]'], stored
        for restart in (1, 2):
            harness.reload(page)
            page.locator("#front-menu").wait_for(timeout=150000)
            panel, rows = listed(page)
            assert rows == ["Mine", "Old (no delete)"], (name, "deleted save came back after restart", restart, rows)
            close(page)
        assert page.evaluate(KEYS, "siedler") == legacy_before, "the earlier database was changed"
        guard.check("tombstone")
        print(name, "deleted save stays deleted after two restarts; earlier database unchanged", flush=True)
    finally:
        context.close()


WATCH_STATUS = """() => {
    const label = document.querySelector('#save-status');
    window.statusLog = [];
    // Every single change, also one undone before the next paint: class
    // changes with the old value, text changes with the added text.
    new MutationObserver(records => {
        for (const r of records) {
            if (r.type === 'attributes') statusLog.push(['class', (r.oldValue ?? '') + ' -> ' + label.className, performance.now()]);
            else for (const n of r.addedNodes) statusLog.push(['text', n.textContent, performance.now()]);
        }
    }).observe(label, {childList: true, characterData: true, subtree: true, attributes: true, attributeOldValue: true});
    // Paints in which the label showed an error. Not counted: the autosave warning of a tab
    // that lost the resume slot to another tab (check_quick_fallback opens one; the warning
    // is as old as 2.3.76 and no error of the save under test).
    window.errorFrames = 0;
    const frame = () => { if (label.classList.contains('error') && label.textContent && !/Autosave/.test(label.textContent)) errorFrames++; requestAnimationFrame(frame); };
    requestAnimationFrame(frame);
}"""


def new_game(page):
    page.locator("#front-menu [data-menu=new]").click()
    page.locator("#touch-start").click()
    hud = page.locator("[data-hud=game]")
    hud.wait_for(timeout=60000)
    return hud


def quick_save(page):
    page.locator("#game").focus()
    page.keyboard.press("F5")


def check_quick_fallback(browser, url, name):
    # The phone layout, as in save_list.py: the game menu sits behind the HUD button.
    context = browser.new_context(viewport={"width": 390, "height": 844}, has_touch=True,
                                  is_mobile=name == "chrome", locale="en-GB")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    a = context.new_page()
    a.set_default_timeout(30000)
    guard = harness.Guard(context)
    try:
        boot(a, url)
        new_game(a)
        a.evaluate(WATCH_STATUS)
        quick_save(a)
        a.wait_for_function("() => /saved|gespeichert/i.test(document.querySelector('#save-status').textContent)")
        first = [k for k in a.evaluate(KEYS, "wimpeltal") if k.startswith('"quicksave-')]
        assert len(first) == 1, first
        quick = first[0].strip('"')[:-5]

        b = context.new_page()
        b.set_default_timeout(30000)
        boot(b, url)
        b.locator("#front-menu [data-menu=load]").click()
        b.locator(f'[data-hub=load] .slot-row[data-name="{quick}"] .slot-main').click()
        hud = b.locator("[data-hud=game]")
        hud.wait_for(timeout=60000)
        b.wait_for_timeout(1500)  # let the loaded game run on, so its bytes differ
        hud.click()
        b.locator("[data-hub=game] [data-action=ShowSave]").click()
        b.locator("#slot-name").fill(quick)
        b.locator("#slot-write").click()
        b.locator("#slot-overwrite").click()
        b.locator("[data-hub=save]").wait_for(state="hidden")
        b.close()

        a.evaluate("statusLog.length = 0; errorFrames = 0")
        quick_save(a)
        a.wait_for_function("() => /saved|gespeichert/i.test(document.querySelector('#save-status').textContent)"
                            " && !document.querySelector('#save-status').classList.contains('error')")
        a.wait_for_timeout(1000)
        log = a.evaluate("statusLog")
        label = a.evaluate("[document.querySelector('#save-status').className, document.querySelector('#save-status').textContent]")
        assert "error" not in label[0], (name, "error left on screen", label, log)
        after = sorted(k.strip('"')[:-5] for k in a.evaluate(KEYS, "wimpeltal") if k.startswith('"quicksave-'))
        assert len(after) == 2 and quick in after, (name, "no second quick save", after)
        a.wait_for_timeout(4000)
        # The success note clears by itself. Tab b took over the resume slot, so this tab's next
        # checkpoint may then show the autosave warning (2.3.77c in Chrome: 2.7 s later, every run).
        left = a.evaluate("document.querySelector('#save-status').textContent")
        assert left == "" or "Autosave" in left, ("success note did not clear", left, a.evaluate("statusLog"))
        error_frames = a.evaluate("errorFrames")
        guard.check("quick save fallback")
        print(name, "quick save fallback: refused rolling save -> new quick save", after, "; status ends saved;",
              "frames painted with an error:", error_frames, flush=True)
        print(name, "status changes:", [(k, t, round(ms)) for k, t, ms in log], flush=True)
        assert error_frames == 0, (name, "the refused rolling save showed an error", log)
    finally:
        context.close()


if __name__ == "__main__":
    if len(sys.argv) < 2:
        harness.fail_usage("save_tombstone.py <url|package folder> [chrome|firefox ...]")
    names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox"))
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                if os.environ.get("WIMPELTAL_SAVES_ONLY") != "quick":
                    check(browser, url, name)
                if os.environ.get("WIMPELTAL_SAVES_ONLY") != "tombstone":
                    check_quick_fallback(browser, url, name)
    print("save tombstone passed", flush=True)
