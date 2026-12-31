"""Run a 3v3 game and stall only one guest while the shared clock is accelerated."""
from pathlib import Path
from contextlib import closing
import sqlite3
import sys
import tempfile
from playwright.sync_api import expect, sync_playwright
import harness
from multi_four import player, exchange, DIGEST


def play(browser, url, db):
    errors = []
    pages = [player(browser, url, i, errors, limited=i == 1) for i in range(3)]
    host, guest, third = pages
    exchange(host, "host", host.locator("#mp-create").tap)
    exchange(host, "configure", host.locator("#mp-coop").tap)
    exchange(host, "configure", lambda: host.locator("#mp-humans").select_option("4"))
    for p in (guest, third):
        p.locator("#mp-code").fill(host.locator("#mp-share").input_value())
        exchange(p, "join", p.locator("#mp-join").tap)
    expect(guest.locator("#mp-performance")).to_be_visible()
    assert "4 gegen 4" in guest.locator("#mp-performance").inner_text()
    expect(host.locator("#mp-players bdi")).to_have_count(3,timeout=10000)
    exchange(host, "configure", lambda: host.locator("#mp-humans").select_option("3"))
    expect(guest.locator("#mp-performance")).to_be_hidden()
    room = exchange(host, "start", host.locator("#mp-start").tap)["room"]

    def speed(button):
        for p in pages:
            expect(p.locator(f"[data-hud={button}]")).to_have_attribute("aria-pressed", "true", timeout=25000)

    speed("play")
    host.locator("[data-hud=fast]").tap()
    speed("fast")
    start = host.evaluate(DIGEST)["tick"]
    host.wait_for_function(DIGEST + ".tick >= " + str(start + 210))
    speed("fast")
    guest.evaluate("() => {const end=performance.now()+820; while(performance.now()<end) {}}")
    speed("play")
    print("Guest overload stopped fast forward for all three clients", flush=True)
    guest.wait_for_timeout(2400)
    third.locator("[data-hud=fast]").tap()
    speed("fast")
    checkpoint = (host.evaluate(DIGEST)["tick"] // 500 + 1)*500
    for p in pages:
        p.wait_for_function(DIGEST + ".tick > " + str(checkpoint+100))
    speed("fast")
    with closing(sqlite3.connect(db)) as conn:
        counts = conn.execute("SELECT count(*),count(distinct hash) FROM digests WHERE room=? AND tick=?",
                              (room,checkpoint)).fetchone()
        assert counts == (3,1), (counts,checkpoint)
    assert not errors, errors
    print("4v4 warning, 3v3 recovery, restart and digest passed", flush=True)


if __name__ == "__main__":
    with sync_playwright() as pw, tempfile.TemporaryDirectory() as tmp:
        db = Path(tmp)/"db"
        with harness.serve(Path(sys.argv[1]), sync_db=db) as url, harness.browser(pw,"chrome") as browser:
            play(browser, url, db)
