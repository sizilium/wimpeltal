"""Save a paused room, lose the acknowledgement, reload and continue building.

py -E -X utf8 Wimpeltal.Test/Web/multiplayer_saves.py publish/web OUTPUT chrome firefox
"""
from contextlib import closing
from pathlib import Path
import sqlite3
import sys
import tempfile

from playwright.sync_api import expect, sync_playwright

import harness


DIGEST = "DotNet.invokeMethod('Wimpeltal.Web','MultiplayerDigest')"
TITLE = "Zwei Mühlen am See"
PAUSE = "#mp-dock [role=status]:not(#mp-save-pending)"


def play(browser, name, url, db, out):
    errors = []

    def player(label, avatar, width, height):
        p = browser.new_page(has_touch=True, viewport=dict(width=width, height=height), locale="de")
        p.set_default_timeout(45000)
        p.on("pageerror", lambda e: errors.append(type(e).__name__))
        p.goto(url, wait_until="domcontentloaded")
        p.locator("[data-menu=profile]").tap(timeout=120000)
        p.locator("#profile-name").fill(label)
        p.locator(".avatar-picker button").nth(avatar).tap()
        p.locator("[data-sync=create]").tap()
        p.locator(".save-sync code").wait_for()
        p.locator(".game-profile .hub-close").tap()
        p.locator("#mp-open").tap()
        p.locator("#mp-create").wait_for()
        return p

    def storage(expected):
        # Fresh test accounts must have neither a solo save nor a solo resume record.
        with closing(sqlite3.connect(db)) as conn:
            assert conn.execute("SELECT count(*) FROM saves").fetchone()[0] == 0
            assert conn.execute("SELECT name,tick FROM mp_saves").fetchall() == expected
        for p in pages:
            assert p.evaluate("""async () => {
                const suffix = localStorage.getItem('wimpeltal.localProfile');
                async function empty(name, store) {
                    return new Promise((resolve,reject) => {
                        const req = indexedDB.open(suffix ? name+'.'+suffix : name);
                        req.onupgradeneeded = () => { req.transaction.abort(); resolve(true); };
                        req.onerror = () => reject(req.error);
                        req.onsuccess = () => {
                            const db = req.result;
                            const count = db.transaction(store).objectStore(store).count();
                            count.onsuccess = () => resolve(count.result === 0);
                            count.onerror = () => reject(count.error);
                            db.close();
                        };
                    });
                }
                return await empty('wimpeltal','saves') && await empty('wimpeltal-recovery','game');
            }""")

    def start():
        host.locator("#mp-share").wait_for()
        guest.locator("#mp-code").fill(host.locator("#mp-share").input_value())
        guest.locator("#mp-join").tap()
        host.locator("#mp-start").tap()
        for seat, p in enumerate(pages):
            p.locator("#mp-chat-toggle").wait_for()
            assert p.evaluate(DIGEST)["seat"] == seat

    def leave(paused=False):
        if paused:
            guest.context.set_offline(True)
            host.locator("#mp-pause-leave").tap()
        else:
            host.locator("#mp-chat-toggle").tap()
            if host.locator("#mp-leave").is_hidden():
                host.locator("#mp-more").tap()
            host.locator("#mp-leave").tap()
        host.locator("#mp-confirm").tap()
        if paused:
            host.locator("#front-menu").wait_for(timeout=2000)
            guest.context.set_offline(False)
        guest.locator("#mp-close").tap()
        for p in pages:
            p.locator("#front-menu").wait_for()
            p.locator("#mp-overlay").wait_for(state="hidden")
            assert p.evaluate(DIGEST) is None

    def finish_building():
        for p in pages:
            p.locator(PAUSE).wait_for(state="hidden")
            assert [bool(x["castle"]) for x in p.evaluate(DIGEST)["players"]] == [True, False]
        guest.locator("[data-hud=build]").tap()
        for p in pages:
            p.wait_for_function(DIGEST + ".players.every(x=>x.castle)")

    host = player("Erika", 17, 1140, 760)
    guest = player("Jörg", 8, 390, 844)
    pages = host, guest
    host.locator("#mp-create").tap()
    start()
    guest.locator("#mp-chat-toggle").tap()
    guest.locator("#mp-more").wait_for()
    assert guest.locator("#mp-actions").is_hidden()
    guest.locator("#mp-more").tap()
    guest.locator("#mp-leave").wait_for()
    assert guest.locator("#mp-save").is_hidden()
    guest.locator("#mp-close").tap()
    host.locator("[data-hud=build]").tap()
    for p in pages:
        p.wait_for_function(DIGEST + ".players[0].castle")
    guest.context.set_offline(True)
    host.locator(PAUSE).wait_for()
    host.wait_for_timeout(1000)
    frozen = host.evaluate(DIGEST)["tick"]
    host.wait_for_timeout(650)
    assert frozen == host.evaluate(DIGEST)["tick"]
    print(name, "guest offline, host paused", flush=True)

    submitted = []

    def interrupt(route):
        request = route.request
        data = request.post_data_json if request.method == "POST" else {}
        if data.get("op") == "multi" and data.get("action") == "save":
            submitted.append(data["id"])
            if len(submitted) == 1:
                # The database commit succeeds. Only the response goes missing.
                response = route.fetch()
                assert response.ok
                route.abort("failed")
                return
        route.continue_()

    host.route("**/save-sync", interrupt)
    host.locator("#mp-chat-toggle").tap()
    if host.locator("#mp-save").is_hidden():
        host.locator("#mp-more").tap()
    host.locator("#mp-save").tap()
    host.locator("#mp-save-name").fill(TITLE)
    host.locator("#mp-save-submit").tap()
    host.locator("#mp-overlay").wait_for(state="hidden")
    host.unroute("**/save-sync", interrupt)
    assert len(submitted) >= 2 and len(set(submitted)) == 1
    assert host.evaluate(DIGEST)["tick"] == frozen
    storage([(TITLE, frozen)])
    print(name, "one snapshot after lost confirmation, solo storage untouched", flush=True)

    guest.context.set_offline(False)
    for p in pages:
        p.wait_for_function(DIGEST + ".tick>" + str(frozen + 10))
    finish_building()
    leave()
    storage([(TITLE, frozen)])
    # Re-open from a fresh document. The second castle must not leak into the snapshot.
    for p in pages:
        p.reload(wait_until="domcontentloaded")
        with p.expect_response(lambda r: r.url.endswith("/save-sync") and r.request.method == "POST"
                               and r.request.post_data_json.get("action") == "saves", timeout=120000) as res:
            p.locator("#mp-open").tap(timeout=120000)
        assert len(res.value.json()["saves"]) == (1 if p == host else 0)
    assert not guest.locator("#mp-saves .mp-save-row").count()
    row = host.locator("#mp-saves .mp-save-row")
    expect(row).to_contain_text(TITLE)
    expect(row).to_contain_text("Jörg")
    host.screenshot(path=out / (name + "-mp-saves.png"), mask=[host.locator("#mp-code")])
    row.locator(".mp-load").tap()
    start()
    for p in pages:
        p.wait_for_function(DIGEST + ".tick>=" + str(frozen))
    finish_building()
    for p in pages:
        p.wait_for_function(DIGEST + ".tick>" + str((frozen // 500 + 1) * 500 + 50))
    leave(paused=True)
    storage([(TITLE, frozen)])
    host.locator("#mp-open").tap()
    row.locator(".mp-delete").tap()
    expect(host.locator("#mp-delete-name")).to_have_text(TITLE)
    host.locator("#mp-delete-confirm").tap()
    row.wait_for(state="detached")
    storage([])
    assert not errors, errors
    print(name, "guest reconnected, snapshot replayed, rebuilt and deleted", flush=True)


if __name__ == "__main__":
    target, out = map(Path, sys.argv[1:3])
    out.mkdir(exist_ok=True, parents=True)
    with sync_playwright() as pw:
        for name in sys.argv[3:] or ["chrome", "firefox"]:
            with tempfile.TemporaryDirectory() as tmp:
                db = Path(tmp) / "db"
                with harness.serve(target, sync_db=db) as url, harness.browser(pw, name) as browser:
                    play(browser, name, url, db, out)
