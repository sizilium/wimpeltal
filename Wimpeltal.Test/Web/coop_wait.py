"""Three devices load the same match, one of them slowly.

The shared clock must stand still until the slowest is ready. The others say
that they wait, then all three run on together with the same checksum.

py -E -X utf8 Wimpeltal.Test/Web/coop_wait.py <package> <screenshot folder> [chrome]
"""
from contextlib import closing
from pathlib import Path
import sqlite3
import sys
import tempfile
import time

from playwright.sync_api import expect, sync_playwright

import harness
from multi_four import DIGEST, exchange, host_action, player

SAVED = 12000
HIDDEN = "document.querySelector('#mp-loading').hidden"


def room_state(db):
    with closing(sqlite3.connect(db)) as conn:
        anchor, loading, *seen = conn.execute("SELECT anchor,loading,host_seen,guest_seen,third_seen FROM rooms").fetchone()
    return round((max(seen) - anchor) * 50), loading


def run(browser, url, db, out):
    errors = []
    pages = [player(browser, url, i, errors) for i in range(3)]
    host = pages[0]
    exchange(host, "host", host.locator("#mp-create").tap)
    exchange(host, "configure", host.locator("#mp-coop").tap)
    exchange(host, "configure", lambda: host.locator("#mp-humans").select_option("3"))
    for p in pages[1:]:
        p.locator("#mp-code").fill(host.locator("#mp-share").input_value())
        exchange(p, "join", p.locator("#mp-join").tap)
    expect(host.locator("#mp-players bdi")).to_have_count(3, timeout=10000)
    room = exchange(host, "start", host.locator("#mp-start").tap)["room"]
    host.wait_for_function(DIGEST + "?.tick > 20")
    for p in pages:
        p.goto("about:blank")
    time.sleep(1)
    with closing(sqlite3.connect(db)) as conn, conn:
        conn.execute("DELETE FROM digests WHERE room=?", (room,))
        old = time.time() - 60
        conn.execute("UPDATE rooms SET host_seen=?,guest_seen=?,third_seen=?,anchor=? WHERE room=?",
                     (old, old, old, old - SAVED / 50, room))
    for p in pages:
        p.goto(url, wait_until="domcontentloaded")
        p.locator("#mp-open").tap(timeout=120000)
        p.locator("#mp-resume").wait_for(timeout=60000)
    slow = pages[2]
    slow.context.new_cdp_session(slow).send("Emulation.setCPUThrottlingRate", {"rate": 6})
    for p in pages:
        p.locator("#mp-resume").tap()
        p.wait_for_function(f"!{HIDDEN}", timeout=60000)
    held, waited, shot = None, 0, False
    deadline = time.monotonic() + 400
    while not slow.evaluate(HIDDEN):
        assert time.monotonic() < deadline, "the slow device never finished"
        done = [p.evaluate(HIDDEN) for p in pages[:2]]
        tick, mask = room_state(db)
        if mask & 4 and all(done):
            held = tick if held is None else held
            assert tick == held, (tick, held, "the clock ran on while a device was loading")
            waited += 1
            if waited == 3 and not shot:
                shot = True
                expect(host.locator("#mp-dock [role=status]:not(#mp-save-pending)")).to_contain_text("laden noch")
                host.screenshot(path=out / "waiting.png")
        host.wait_for_timeout(300)
    assert waited >= 4, f"the slow device was not slower ({waited})"
    assert held - SAVED < 750, (held, "the clock ran on before the devices reported")
    slow.wait_for_timeout(500)
    for p in pages:
        p.wait_for_function(DIGEST + f"?.tick > {held + 100}", timeout=60000)
        expect(p.locator("#mp-dock [role=status]:not(#mp-save-pending)")).to_have_text("", timeout=15000)
    assert room_state(db)[1] == 0
    with closing(sqlite3.connect(db)) as conn:
        for _ in range(60):
            rows = conn.execute("SELECT count(DISTINCT hash),count(*) FROM digests WHERE room=? GROUP BY tick HAVING count(*)=3", (room,)).fetchall()
            if rows:
                break
            time.sleep(.5)
    assert rows and all(r[0] == 1 for r in rows), rows
    # A save takes the state of the match along, so that it loads at once.
    host_action(host, "#mp-save")
    host.locator("#mp-save-name").fill("Warten")
    exchange(host, "save", host.locator("#mp-save-submit").tap)
    for _ in range(60):
        with closing(sqlite3.connect(db)) as conn:
            saved = conn.execute("SELECT s.tick,w.tick FROM mp_saves s LEFT JOIN mp_worlds w ON w.host=s.host AND w.id=s.id").fetchall()
        if saved and saved[0][1]:
            break
        time.sleep(.5)
    assert len(saved) == 1 and saved[0][1] and 0 <= saved[0][0] - saved[0][1] <= 1000, saved
    assert not errors, errors
    print(f"save at {saved[0][0]} with its world of {saved[0][1]}", flush=True)
    print(f"clock held at {held} while the slow device was loading, all three went on in step", flush=True)


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    target = Path(args[1])
    target.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as pw, tempfile.TemporaryDirectory() as tmp:
        store = Path(tmp) / "db"
        with harness.serve(Path(args[0]), sync_db=store) as address, harness.browser(pw, "chrome") as chrome:
            run(chrome, address, store, target)
