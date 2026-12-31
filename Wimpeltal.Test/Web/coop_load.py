"""Resume a real 110 minute co-op match (330,925 ticks, 711 orders) in the page.

The replay must show its progress, stay responsive, bring no old messages back
and end in the known state. It leaves a world snapshot behind: the second visit
starts from it, continues to the same checksums and takes seconds.

py -E -X utf8 Wimpeltal.Test/Web/coop_load.py <package> <screenshot folder> [chrome] [--ipad]
"""
from contextlib import closing
from pathlib import Path
import json
import sqlite3
import sys
import tempfile
import time

from playwright.sync_api import expect, sync_playwright

import harness
from multi_four import DIGEST, exchange, player

SAVE = json.loads((Path(__file__).parents[1] / "Fixtures/Saves/coop-2.3.173.json").read_text())
# Measured with the unchanged 2.3.174 engine.
CHECKPOINT = (330000, "75608f667adb4d7d")


def plant(db, room):
    """Turn the running test room into the stored match, paused at its last tick."""
    with closing(sqlite3.connect(db)) as conn, conn:
        conn.execute("DELETE FROM events WHERE room=?", (room,))
        conn.execute("DELETE FROM digests WHERE room=?", (room,))
        conn.executemany("INSERT INTO events VALUES (?,?,?,?,?)",
                         [(room, i, *e) for i, e in enumerate(SAVE["events"], 1)])
        # Nobody has been seen for a while: the shared clock stands still at the saved tick.
        old = time.time() - 60
        conn.execute("""UPDATE rooms SET seed=?,ruleset=?,player_setup=?,humans=?,ai=?,mapSize=?,coop=1,speed=1,seq=?,bytes=?,
                        host_seen=?,guest_seen=?,third_seen=?,anchor=? WHERE room=?""",
                     (SAVE["seed"], SAVE["ruleset"], json.dumps(SAVE["setup"], separators=(",", ":")), SAVE["humans"], SAVE["ai"],
                      SAVE["mapSize"], len(SAVE["events"]), sum(len(e[2]) for e in SAVE["events"]),
                      old, old, old, old - SAVE["tick"] / 50, room))
        conn.execute("""INSERT INTO mp_restored(room,guest,third,tick,id)
                        SELECT room,guest,third,?,'old' FROM rooms WHERE room=?""", (SAVE["tick"], room))


def stored_hash(db, room, tick):
    with closing(sqlite3.connect(db)) as conn:
        for _ in range(60):
            found = conn.execute("SELECT hash FROM digests WHERE room=? AND tick=? AND seat=0", (room, tick)).fetchone()
            if found:
                return found[0]
            time.sleep(.5)
    raise AssertionError(f"no checksum for tick {tick}")


def second_visit(host, url, db, room, out, first):
    """Another seat confirms the checksum, the page stores its world, the next visit uses it."""
    mark = SAVE["tick"] // 500 * 500
    value = stored_hash(db, room, mark)
    with closing(sqlite3.connect(db)) as conn, conn:
        conn.execute("INSERT INTO digests VALUES (?,?,1,?)", (room, mark, value))
    for _ in range(60):
        with closing(sqlite3.connect(db)) as conn:
            row = conn.execute("SELECT tick,length(data) FROM worlds WHERE room=?", (room,)).fetchone()
        if row:
            break
        host.wait_for_timeout(500)
    assert row and row[0] == mark, row
    host.goto("about:blank")
    with closing(sqlite3.connect(db)) as conn, conn:
        # The other seats are present again, the clock runs on past the save.
        conn.execute("DELETE FROM digests WHERE room=?", (room,))
    host.goto(url, wait_until="domcontentloaded")
    host.locator("#mp-open").tap(timeout=120000)
    resume = host.locator("#mp-resume")
    resume.wait_for(timeout=60000)
    started = time.monotonic()
    resume.tap()
    host.wait_for_function(DIGEST + f"?.tick >= {first['tick']} && document.querySelector('#mp-loading').hidden", timeout=60000)
    seconds = time.monotonic() - started
    later = host.evaluate(DIGEST)
    assert later["tick"] == first["tick"] and later["hash"] == first["hash"], (first, later)
    host.wait_for_timeout(1500)
    host.screenshot(path=out / "second-visit.png")
    cost = host.evaluate("""() => { const t=performance.now(); DotNet.invokeMethod('Wimpeltal.Web','MultiplayerWorld');
        return performance.now()-t; }""")
    log = host.evaluate("DotNet.invokeMethod('Wimpeltal.Web','Chronicle')")
    assert log["from"] < 5 and any(e["kind"] == "castle" for e in log["entries"]), log
    print(f"second visit {seconds:.1f} s with a world of {row[1] // 1024} KB, same state, taking one {cost:.0f} ms", flush=True)
    return seconds


def run(browser, url, db, out, ipad):
    errors = []
    pages = [player(browser, url, i, errors, limited=ipad) for i in range(3)]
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
    for p in pages[1:]:
        p.close()
    host.goto("about:blank")
    time.sleep(1)
    plant(db, room)
    host.goto(url, wait_until="domcontentloaded")
    host.locator("#mp-open").tap(timeout=120000)
    host.locator("#mp-resume").tap(timeout=60000)
    bar = host.locator("#mp-loading [role=progressbar]")
    expect(bar).to_be_visible(timeout=20000)
    host.evaluate("""() => { window.gaps=[]; let last=performance.now();
        const f=()=>{const n=performance.now(); gaps.push(n-last); last=n; if(!document.querySelector('#mp-loading').hidden) requestAnimationFrame(f);}; requestAnimationFrame(f); }""")
    started, seen, shot = time.monotonic(), [], False
    while bar.is_visible():
        value = int(bar.get_attribute("aria-valuenow") or 0)
        seen.append(value)
        if value >= 30 and not shot:
            shot = True
            assert host.locator("#mp-pause-leave").is_visible()
            host.screenshot(path=out / "loading.png")
        assert time.monotonic() - started < 900, "replay never finished"
        host.wait_for_timeout(500)
    seconds = time.monotonic() - started
    state = host.evaluate(DIGEST)
    gaps = sorted(host.evaluate("gaps"))
    # The service lets the clock run on for a moment after the last seat was
    # seen. Compare the last checkpoint that the page reported during loading.
    assert SAVE["tick"] <= state["tick"] <= SAVE["tick"] + 300, state
    with closing(sqlite3.connect(db)) as conn:
        for _ in range(20):
            found = conn.execute("SELECT hash FROM digests WHERE room=? AND tick=?", (room, CHECKPOINT[0])).fetchone()
            if found:
                break
            time.sleep(.5)
    assert found == (CHECKPOINT[1],), found
    assert seen == sorted(seen) and len(set(seen)) > 5, seen
    assert gaps[int(len(gaps) * .95)] < 400, gaps[-20:]
    expect(host.locator("#mp-dock [role=status]:not(#mp-save-pending)")).to_contain_text("Pause")
    host.wait_for_timeout(1500)
    host.screenshot(path=out / "loaded.png")
    mail = host.locator("[data-hud=mail], #mail-dock").first.inner_text().split()
    count = max([int(x) for x in mail if x.isdigit()], default=0)
    assert count <= 4, f"{count} old messages came back"
    settled = host.evaluate(DIGEST)
    assert second_visit(host, url, db, room, out, settled) < seconds / 3 + 2
    assert not errors, errors
    print(f"loaded in {seconds:.0f} s, frame gap p95 {gaps[int(len(gaps) * .95)]:.0f} ms, {count} letters, final state matches", flush=True)


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    target = Path(args[1])
    target.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as pw, tempfile.TemporaryDirectory() as tmp:
        store = Path(tmp) / "db"
        with harness.serve(Path(args[0]), sync_db=store) as address, harness.browser(pw, "chrome") as chrome:
            run(chrome, address, store, target, "--ipad" in sys.argv)
