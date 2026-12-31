"""Two real browser seats and the local service, with the bank road as setup."""
import json
from pathlib import Path
import secrets
import sys
import tempfile
from unittest.mock import patch

from playwright.sync_api import sync_playwright
import harness
from multi_four import player, exchange, DIGEST, RULESET


def play(browser, url, out):
    errors = []
    host, guest = (player(browser, url, seat, errors) for seat in range(2))
    guest.set_viewport_size(dict(width=1080, height=740))
    original = secrets.choice
    seed = iter("2576638844855422")
    with patch.object(secrets, "choice", lambda pool: next(seed) if pool == "12345678" else original(pool)):
        exchange(host, "host", host.locator("#mp-create").tap)
    exchange(host, "configure", host.locator("#mp-coop").tap)
    guest.locator("#mp-code").fill(host.locator("#mp-share").input_value())
    exchange(guest, "join", guest.locator("#mp-join").tap)
    host.locator("#mp-start").wait_for()

    # Supply the same two legal setup orders as the service replay. The
    # bridge order itself must come through normal UI, queue and confirmation.
    sent = []
    def setup(route):
        req = route.request
        body = req.post_data_json if req.method == "POST" else {}
        if body.get("op") == "multi" and body.get("action") == "poll" and not sent:
            body.update(batchId="banks", commands=["[1,446]", "[4,575,2,1,0]"])
            sent.append("setup")
            route.continue_(post_data=json.dumps(body))
            return
        sent.extend(json.loads(cmd)[0] for cmd in body.get("commands", []))
        route.continue_()

    reply = exchange(host, "start", host.locator("#mp-start").tap)
    assert reply["ruleset"] == RULESET and reply["mapSize"] == 5
    guest.locator("#mp-chat-toggle").wait_for()
    guest.route("**/save-sync", setup)
    for p in (host, guest):
        p.wait_for_function(DIGEST + ".players[1].castle", timeout=60000)
    guest.locator("#castle-return").tap()
    guest.wait_for_timeout(1800)
    guest.screenshot(path=out / "bank.png")
    for point in [(622, 437), (615, 421), (612, 451), (610, 411), (622, 401)]:
        guest.touchscreen.tap(*point)
        guest.wait_for_timeout(450)
        if guest.locator('.bridge-marker[data-action=build][data-direction="2"]').count():
            break
    guest.screenshot(path=out / "cursor.png")
    guest.locator('.bridge-marker[data-action=build][data-direction="2"]').tap(timeout=5000)
    for p in (host, guest):
        p.wait_for_function(DIGEST + ".bridges.some(b=>b.start===705 && b.owner===1)", timeout=15000)
    assert 30 in sent
    guest.locator('.bridge-marker[data-action=demolish][data-direction="5"]').wait_for(timeout=5000)
    guest.locator('[data-hud=build][data-action-code=BuildRoad]').wait_for(timeout=5000)
    guest.locator("[data-hud=fast]").tap()
    for p in (host, guest):
        p.wait_for_function(DIGEST + ".bridges.some(b=>b.start===705 && b.progress===100)", timeout=105000)
    guest.screenshot(path=out / "built.png")
    guest.locator('.bridge-marker[data-action=demolish][data-direction="5"]').tap(timeout=5000)
    guest.wait_for_timeout(500)
    guest.locator('.bridge-marker[data-action=confirm]').tap(timeout=5000)
    for p in (host, guest):
        p.wait_for_function(DIGEST + ".bridges.every(b=>b.start!==705)", timeout=15000)
    assert sent.count(30) == 2 and not errors, (sent, errors)
    print("Both players confirmed construction, completion and demolition by guest.", flush=True)


if __name__ == "__main__":
    target, out = map(Path, sys.argv[1:3])
    out.mkdir(exist_ok=True, parents=True)
    with tempfile.TemporaryDirectory() as temp, sync_playwright() as pw:
        with harness.serve(target, sync_db=Path(temp) / "room.db") as url, harness.browser(pw, "chrome") as browser:
            play(browser, url, out)
