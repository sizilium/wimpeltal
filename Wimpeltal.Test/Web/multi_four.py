"""Exercise four seats with two to four humans and individual lobby settings.

py -E -X utf8 Wimpeltal.Test/Web/multi_four.py publish/web OUTPUT chrome firefox
Set WIMPELTAL_TEST_HUMANS to 2, 3 or 4 to run just one match per browser.
"""

from contextlib import closing
import os
from pathlib import Path
import re
import sqlite3
import sys
import tempfile
import time

from playwright.sync_api import expect, sync_playwright

import harness
from keyboard_viewport import IPHONE, check_keyboard

# The newest rules come from the service, so a new rule number needs no edit here.
RULESET = int(re.search(r"(?m)^RULESET = (\d+)", (Path(__file__).parents[2] / "Hosting/rooms.py").read_text(encoding="utf8"))[1])


DIGEST = "DotNet.invokeMethod('Wimpeltal.Web','MultiplayerDigest')"
PAUSE = "#mp-dock [role=status]:not(#mp-save-pending)"
NAMES = ("Alva", "Jörg", "Frida", "Lukas")
SIZES = ((1120, 720), (390, 844), (568, 320), (360, 720))


def exchange(page, action, perform):
    def matches(response):
        req = response.request
        if req.method != "POST" or not response.url.endswith("/save-sync"):
            return False
        data = req.post_data_json
        return data.get("op") == "multi" and data.get("action") == action

    with page.expect_response(matches) as pending:
        perform()
    response = pending.value
    assert response.ok, (action, response.status)
    return response.json()


def open_player(browser, url, seat, errors, *, limited=False):
    width, height = SIZES[seat]
    p = browser.new_page(has_touch=True, viewport=dict(width=width, height=height), locale="de",
                         user_agent=IPHONE if seat == 1 else None)
    if limited:
        p.add_init_script("""Object.defineProperty(navigator,'hardwareConcurrency',{value:2});
            Object.defineProperty(navigator,'deviceMemory',{value:2})""")
    if seat == 1:
        p.add_init_script("Object.defineProperty(navigator,'standalone',{value:true})")
    p.set_default_timeout(60000)
    p.on("pageerror", lambda err: errors.append((seat, type(err).__name__)))
    # The shared lobby fixture also runs on WebKit builds without Web Audio.
    p.add_init_script("""if (window.OscillatorNode) {
        window.chatTones = 0;
        const start = OscillatorNode.prototype.start;
        OscillatorNode.prototype.start = function(...args) {
            if (Math.abs(this.frequency.value - 587.33) < .01) window.chatTones++;
            return start.apply(this, args);
        };
    }""")
    p.goto(url, wait_until="domcontentloaded")
    return p


def enter_lobby(p, seat):
    q = p.locator
    q("[data-menu=profile]").tap(timeout=120000)
    q("#profile-name").fill(NAMES[seat])
    q(".avatar-picker button").nth(3 + seat).tap()
    q("[data-sync=create]").tap()
    q(".save-sync code").wait_for()
    q(".game-profile .hub-close").tap()
    q("#mp-open").tap()
    q("#mp-create").wait_for()
    return p


def player(browser, url, seat, errors, *, limited=False):
    return enter_lobby(open_player(browser, url, seat, errors, limited=limited), seat)


CAMERA = "window.DotNet.invokeMethod('Wimpeltal.Web','CameraView')"


def chat(pages, out, label):
    # Send to the last human seat, then send a public message from each
    # bystander. Verify the actual service replies as well as the chat display.
    last = len(pages) - 1
    private = "Vertraulich am Fluss"
    for p in pages:
        assert p.locator("#mp-chat-toggle").evaluate("""chat =>
            chat.getBoundingClientRect().right + 4 <= document.querySelector('#mail-dock').getBoundingClientRect().left""")
        p.locator("#mp-chat-toggle").tap()
        p.locator("#mp-recipient").wait_for()
        assert p.locator("#mp-recipient").input_value() == ""
        assert p.locator("#mp-recipient option").count() == len(pages)

    def send(seat, text, to=None):
        p = pages[seat]
        if to is not None:
            p.locator("#mp-recipient").select_option(str(to))
        p.locator("#mp-input").fill(text)
        reply = exchange(p, "chat", p.locator("#mp-send").tap)
        p.locator("#mp-log").get_by_text(text, exact=False).first.wait_for()
        return reply["chat"]

    pages[1].locator("#mp-input").fill("Test")
    check_keyboard(pages[1], "#mp-input", late_pan=True)
    check_keyboard(pages[2], "#mp-input", late_pan=True)
    assert pages[1].locator("#mp-input").input_value() == "Test"
    pages[1].locator("#mp-input").fill("")
    def tones():
        return [p.evaluate("window.chatTones") for p in pages]
    before = tones()
    send(0, private, last)
    pages[last].locator("#mp-log").get_by_text(private, exact=False).first.wait_for()
    before[last] += 1
    assert tones() == before, (tones(), before)
    for seat in range(1, last):
        public = f"Nachricht von {NAMES[seat]}"
        reply = send(seat, public)
        assert all(msg["text"] != private for msg in reply)
        assert any(msg["text"] == public for msg in reply)
        for p in pages:
            p.locator("#mp-log").get_by_text(public, exact=False).first.wait_for()
        before = [count + (index != seat) for index,count in enumerate(before)]
        assert tones() == before, (tones(), before)
    # A part of the map: the others see the same place, also on another screen shape.
    pages[0].evaluate("window.DotNet.invokeMethod('Wimpeltal.Web','ShowCameraView',900,12,16)")
    pages[0].locator("#mp-input").fill("Entwurf")
    pages[0].locator("#mp-recipient").select_option("")
    exchange(pages[0], "chat", pages[0].locator("#mp-place").tap)
    assert pages[0].locator("#mp-input").input_value() == "Entwurf"
    pages[0].locator("#mp-input").fill("")
    shared = pages[0].evaluate(CAMERA)
    here = shared[0]
    # Square maps since rule 72 (MapGeometry.SquareSizes). Positions count row by row.
    columns = {3: 48, 4: 64, 5: 96, 6: 144, 7: 192}[pages[0].evaluate(DIGEST)["mapSize"]]

    def near(a, b):
        row_a, col_a = divmod(a, columns)
        row_b, col_b = divmod(b, columns)
        return abs(col_a - col_b) <= 1 and abs(row_a - row_b) <= 1

    assert near(here, 900), shared
    before = [count + (index != 0) for index,count in enumerate(before)]
    for p in pages:
        p.locator(".mp-jump").wait_for()
    # Close the keyboard, or the dialog stays moved up above it.
    pages[1].locator("#mp-input").blur()
    pages[1].screenshot(path=out / (label + "-place.png"))
    pages[1].locator(".mp-jump").tap()
    pages[1].locator("#mp-overlay").wait_for(state="hidden")
    seen = pages[1].evaluate(CAMERA)
    # A narrow screen shows as much around the place as it can.
    pages[1].evaluate(f"window.DotNet.invokeMethod('Wimpeltal.Web','ShowCameraView',{here},250,250)")
    widest = pages[1].evaluate(CAMERA)
    # Changing zoom and sharing a view again must not discard the sub-tile
    # scroll remainder. On a slope that used to move the centre by two rows.
    assert seen[0] == here == widest[0], (seen, shared, widest)
    assert seen[1:] == widest[1:] or seen[1] >= shared[1] - 1 and seen[2] >= shared[2] - 1, (seen, shared, widest)
    pages[1].locator("#mp-chat-toggle").tap()
    print(label, "shared map view", shared, seen, flush=True)
    for seat, p in enumerate(pages):
        assert (private in p.locator("#mp-log").inner_text()) == (seat in (0, last))
        if seat in (0,last):
            p.screenshot(path=out / f"{label}-chat-{seat}.png")
            assert p.locator("#mp-panel").evaluate("d=>d.scrollWidth<=d.clientWidth+1")
        p.locator("#mp-close").tap()


def host_action(host, button):
    host.locator("#mp-chat-toggle").tap()
    if host.locator(button).is_hidden():
        host.locator("#mp-more").tap()
    host.locator(button).tap()


def settings(page, config, *, edit=False):
    """Select every seat, including other humans, on a touch device."""
    humans = config["humans"]
    count = humans + config["ai"]
    slots = page.locator("#mp-players button")
    expect(slots).to_have_count(count, timeout=15000)
    expect(page.locator("#mp-coop")).to_have_attribute("aria-pressed", str(config["coop"]).lower())
    if not edit:
        for selector in ("#mp-classic", "#mp-coop", "#mp-ai", "#mp-map", "#mp-humans"):
            expect(page.locator(selector)).to_be_disabled()
        expect(page.locator("#mp-rules button:disabled")).to_have_count(8)
    if "rivers" in config:
        for group in ("island", "rivers", "victory"):
            tile = page.locator(f"#mp-rules .setup-{group} button").nth(config[group])
            # The choice that is already set sends nothing.
            if edit and tile.get_attribute("aria-pressed") != "true":
                exchange(page, "configure", tile.tap)
            expect(tile).to_have_attribute("aria-pressed", "true")
        machine = page.locator("#mp-rules .setup-tribock")
        if edit:
            exchange(page, "configure", machine.tap)
        expect(machine).to_have_attribute("aria-pressed", "true")
    if config["coop"]:
        expect(page.locator("#mp-ai")).to_be_disabled()
        marks = page.locator("#mp-players .player-mark")
        expect(marks).to_have_count(count)
        assert marks.evaluate_all("items=>items.map(x=>Number(x.dataset.slot))") == list(range(count))
        if humans == 4:
            expect(slots.last).to_contain_text("Aldaba")
            expect(page.locator("#mp-map")).to_be_disabled()
        if humans == 3:
            expect(slots.last).to_contain_text("König Rolph VII.")
            if edit:
                expect(page.locator("#mp-map")).to_be_enabled()
    supplies = page.locator("#mp-supplies")
    skill = page.locator("#mp-skill")

    def slider(control, key, index, value):
        expect(control).to_be_visible()
        if edit:
            expect(control).to_be_enabled()
            if float(control.input_value()) != value:
                # The midpoint is an exact touch target on the phone, independent
                # of the thumb width. Supplies still use individual units.
                if key == "skills":
                    expect(control).to_have_attribute("step", "5")
                change = control.tap if key == "skills" and value == 50 else lambda: control.fill(f"{value:g}")
                reply = exchange(page, "configure", change)
                assert reply[key][index] == config[key][index], (key, index, reply[key])
        else:
            expect(control).to_be_disabled()
        expect(control).to_have_value(f"{value:g}")
        assert control.locator("..").locator("b").evaluate("""n=>{
            const range=document.createRange(); range.selectNodeContents(n);
            return range.getClientRects().length===1 && n.scrollWidth<=n.clientWidth+1;
        }""")

    for seat in range(count):
        button = slots.nth(seat)
        button.tap()
        expect(button).to_have_attribute("aria-pressed", "true")
        expect(page.locator('#mp-players button[aria-pressed="true"]')).to_have_count(1)
        slider(supplies, "supplies", seat, 10 + config["supplies"][seat])
        if seat >= humans:
            idx = seat - humans
            slider(skill, "skills", idx, 2.5 * config["skills"][idx])
            if "characters" in config:
                character = page.locator("#mp-character")
                face = page.locator("#mp-next")
                if edit:
                    exchange(page, "configure", lambda: character.select_option(str(config["characters"][idx])))
                    if idx == 0:
                        exchange(page, "configure", face.tap)
                else:
                    expect(character).to_be_disabled()
                    expect(face).to_be_disabled()
                expect(character).to_have_value(str(config["characters"][idx]))
        else:
            expect(skill).to_be_hidden()
            expect(page.locator("#mp-character")).to_be_hidden()
        expect(button).to_have_attribute("aria-pressed", "true")


def play(browser, label, url, db, humans, size, out, *, coop=False):
    errors = []
    # Load the runtimes concurrently in independent contexts. Keep profile
    # creation, joins and game inputs in the original deterministic order.
    pages = [open_player(browser, url, i, errors) for i in range(humans)]
    for seat, page in enumerate(pages):
        enter_lobby(page, seat)
    host = pages[0]
    ai = humans if coop else 4 - humans
    config = {"humans": humans, "ai": ai, "mapSize": size, "coop": coop,
              "supplies": [26, 34, 22, 29, 38, 12, 16, 31][:humans+ai],
              "skills": [20, 34, 40, 12][:ai] if ai != 1 else [28]}
    if humans == 2:
        config.update(island=0 if coop else 1, rivers=2 if coop else 0, victory=1, tribock=True, characters=[20,3], faces=[6,5])

    def start(restored=False):
        host.locator("#mp-share").wait_for()
        if humans == 2 or coop:
            host.set_viewport_size(dict(width=390, height=844))
        settings(host, config, edit=not restored)
        host.screenshot(path=out / f"{label}-settings-{'locked' if restored else 'edit'}.png",
                        mask=[host.locator("#mp-share")])
        if humans == 2 or coop:
            host.set_viewport_size(dict(width=SIZES[0][0], height=SIZES[0][1]))
        code = host.locator("#mp-share").input_value()
        # Restored reservations must survive a different arrival order.
        guests = list(range(1, humans))
        for seat in (reversed(guests) if restored else guests):
            p = pages[seat]
            p.locator("#mp-code").fill(code)
            if not restored and seat <= 2:
                check_keyboard(p, "#mp-code")
                assert p.locator("#mp-code").input_value() == code
            joined = exchange(p, "join", p.locator("#mp-join").tap)
            assert joined["seat"] == seat
            assert all(joined[key] == value for key, value in config.items())
        host.locator("#mp-start").wait_for()
        if humans == 4 and not restored:
            expect(host.locator("#mp-coop")).to_be_enabled()
        settings(pages[1], config)
        print(label, "individual supply and skill controls", "restored" if restored else "new", flush=True)
        if not restored:
            for seat,p in enumerate(pages):
                p.screenshot(path=out / f"{label}-lobby-{seat}.png",mask=[p.locator("#mp-share")])
                assert p.locator("#mp-panel").evaluate("d=>d.scrollWidth<=d.clientWidth+1")
        reply = exchange(host, "start", host.locator("#mp-start").tap)
        assert reply["ruleset"] == RULESET
        assert all(reply[key] == value for key, value in config.items())
        for seat, p in enumerate(pages):
            p.locator("#mp-chat-toggle").wait_for()
            p.locator(PAUSE).wait_for(state="hidden")
            state = p.evaluate(DIGEST)
            assert state["seat"] == seat and len(state["players"]) == humans + ai
            assert all(state[key] == value for key, value in config.items())
            assert [player["ai"] for player in state["players"]] == [False] * humans + [True] * ai
            assert p.evaluate("document.documentElement.classList.contains('coop')") == coop
        return reply["room"]

    def checkpoint(room, minimum):
        # Compare hashes at equal ticks, never snapshots from different frames.
        # The AI deliberately waits until 50 + 10 * seat seconds before choosing a site.
        for p in pages:
            p.wait_for_function(DIGEST + "?.players.every(x=>x.castle)", polling=500,timeout=180000)
        floor = max(minimum, host.evaluate(DIGEST)["tick"])
        boundary = (floor // 500 + 1) * 500
        for p in pages:
            p.wait_for_function(DIGEST + "?.tick > " + str(boundary + 100), polling=300)
        # A device reports its hash with one of its next requests: on a busy PC that
        # can come after it has moved on. A different hash never passes.
        for _ in range(40):
            with closing(sqlite3.connect(db)) as conn:
                counts = conn.execute(
                    "SELECT count(*),count(distinct hash) FROM digests WHERE room=? AND tick=?",
                    (room, boundary),
                ).fetchone()
            if counts[0] >= humans or counts[1] > 1:
                break
            host.wait_for_timeout(250)
        assert counts == (humans, 1), (boundary, counts)

    exchange(host, "host", host.locator("#mp-create").tap)
    expect(host.locator("#mp-classic")).to_have_attribute("aria-pressed","true")
    if coop:
        reply = exchange(host, "configure", host.locator("#mp-coop").tap)
        assert reply["coop"] and (reply["humans"], reply["ai"], reply["mapSize"]) == (2, 2, 5)
        expect(host.locator("#mp-ai")).to_be_disabled()
        assert host.locator("#mp-humans option").all_text_contents() == ["2", "3", "4"]
    for field, value in [("humans", humans), ("ai", config["ai"]), ("map", size)]:
        control = host.locator("#mp-" + field)
        control.wait_for()
        if field == "map":
            options = ["Klein", "Mittel", "Gross", "Sehr gross", "Riesig"]
            if coop:
                options = options[-1:] if humans == 4 else options[2:]
            assert control.locator("option").all_text_contents() == options
        if control.input_value() != str(value):
            exchange(host, "configure", lambda: control.select_option(str(value)))
    room = start()
    # Nobody gains time while the castles are being placed.
    for p in pages:
        expect(p.locator("[data-hud=pause]")).to_be_disabled()
    host.locator("#game").focus()
    for key in ("p", "Space"):
        host.keyboard.press(key)
    before = host.evaluate(DIGEST)["tick"]
    host.wait_for_function(DIGEST + ".tick >= " + str(before + 50), timeout=15000)
    for p in pages:
        p.locator("[data-hud=build]").tap()
    for p in pages:
        expect(p.locator("[data-hud=pause]")).to_be_enabled(timeout=20000)
    if coop:
        for p in pages:
            expect(p.locator("[data-hud=pause]")).to_be_visible()
            expect(p.locator("[data-hud=play]")).to_have_attribute("aria-pressed", "true")
        pages[1].locator("[data-hud=fast]").tap()
        for p in pages:
            expect(p.locator("[data-hud=fast]")).to_have_attribute("aria-pressed", "true", timeout=15000)
        before = host.evaluate(DIGEST)["tick"]
        host.wait_for_function(DIGEST + ".tick >= " + str(before + 200), timeout=15000)
        host.locator("[data-hud=play]").tap()
        for p in pages:
            expect(p.locator("[data-hud=play]")).to_have_attribute("aria-pressed", "true", timeout=15000)
        host.locator("#game").focus()
        host.keyboard.down("Tab")
        expect(pages[1].locator("[data-hud=fast]")).to_have_attribute("aria-pressed", "true", timeout=15000)
        host.keyboard.up("Tab")
        expect(pages[1].locator("[data-hud=play]")).to_have_attribute("aria-pressed", "true", timeout=15000)
        print(label, "shared fast-forward and held Tab passed", flush=True)
    else:
        expect(host.locator("[data-hud=fast]")).to_be_hidden()
    pages[1].locator("[data-hud=pause]").tap()
    for p in pages:
        expect(p.locator("[data-hud=pause]")).to_have_attribute("aria-pressed", "true", timeout=15000)
        expect(p.locator(PAUSE)).to_have_text("Pause")
    host.wait_for_timeout(900)
    still = [p.evaluate(DIGEST)["tick"] for p in pages]
    host.wait_for_timeout(700)
    assert still == [p.evaluate(DIGEST)["tick"] for p in pages] and len(set(still)) == 1, still
    pages[1].screenshot(path=out / (label + "-paused.png"))
    host.locator("[data-hud=play]").tap()
    for p in pages:
        expect(p.locator("[data-hud=play]")).to_have_attribute("aria-pressed", "true", timeout=15000)
        p.wait_for_function(DIGEST + ".tick > " + str(still[0]))
    print(label, "pause by one and play by another passed", flush=True)
    checkpoint(room, 0)
    if humans > 2:
        chat(pages,out,label)
        phone = pages[1]
        for key in ("sites", "map"):
            button = phone.locator(f"[data-hud={key}]")
            old = button.get_attribute("aria-pressed")
            button.tap()
            expect(button).not_to_have_attribute("aria-pressed", old)
            button.tap()
            expect(button).to_have_attribute("aria-pressed", old)
    else:
        host.locator("#mp-chat-toggle").tap()
        assert host.locator("#mp-recipient").is_hidden()
        host.locator("#mp-input").fill("Zweierchat")
        host.locator("#mp-send").tap()
        host.locator("#mp-log p").wait_for()
        host.locator("#mp-close").tap()
    print(label, "castles, checkpoint and chat passed", flush=True)
    pages[-1].context.set_offline(True)
    for p in pages[:-1]:
        p.locator(PAUSE).wait_for()
    host.wait_for_timeout(1300)
    frozen = host.evaluate(DIGEST)["tick"]
    host.wait_for_timeout(750)
    assert all(p.evaluate(DIGEST)["tick"] == frozen for p in pages[:-1])
    host_action(host, "#mp-save")
    host.locator("#mp-save-name").fill("Gemeinsame Sache" if coop else "Vier Burgen")
    check_keyboard(host, "#mp-save-name")
    host.locator("#mp-save-submit").tap()
    host.locator("#mp-overlay").wait_for(state="hidden")
    pages[-1].context.set_offline(False)
    for p in pages:
        p.wait_for_function(DIGEST + "?.tick > " + str(frozen + 20))
    print(label, "last seat offline, paused save and reconnect passed", flush=True)
    host_action(host, "#mp-leave")
    host.locator("#mp-confirm").tap()
    for p in pages:
        if p != host:
            p.locator("#mp-close").tap()
        p.locator("#front-menu").wait_for()
        assert not p.evaluate("document.documentElement.classList.contains('coop')")
        p.locator("#mp-open").tap()
        p.locator("#mp-create").wait_for()
    if coop:
        expect(host.locator("#mp-saves .mp-load small")).to_contain_text("Koop")
    host.locator("#mp-saves .mp-load").tap()
    restored = start(restored=True)
    assert room != restored
    checkpoint(restored, frozen)
    for p in pages:
        assert not p.locator("#mp-log p").count()
    pages[-1].screenshot(path=out / (label + "-resumed.png"))
    assert not errors, errors
    print(label, "restored original seats, parameters, castles and matching hashes", flush=True)


class MatchDirectory(tempfile.TemporaryDirectory):
    def cleanup(self):
        # The last tab can still be completing a save-sync request after the
        # listener has closed. Only retry Windows' transient sharing violation.
        deadline = time.monotonic() + 5
        while True:
            try:
                return super().cleanup()
            except PermissionError as error:
                if getattr(error, "winerror", None) != 32 or time.monotonic() >= deadline:
                    raise
                time.sleep(0.1)


def run_matches(sizes, *, coop=False):
    target, out = map(Path, sys.argv[1:3])
    selected = os.environ.get("WIMPELTAL_TEST_HUMANS")
    if selected is not None:
        if selected not in ("2", "3", "4"):
            harness.fail_usage("WIMPELTAL_TEST_HUMANS must be 2, 3 or 4")
        sizes = {int(selected): sizes[int(selected)]}
    out.mkdir(exist_ok=True, parents=True)
    with sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            for humans, size in sizes.items():
                label = f"{name}-coop-{humans}" if coop else f"{name}-{humans}p"
                with MatchDirectory() as tmp:
                    db = Path(tmp) / "db"
                    with harness.serve(target, sync_db=db) as url, harness.browser(pw, name) as browser:
                        play(browser, label, url, db, humans, size, out, coop=coop)


if __name__ == "__main__":
    run_matches({4: 4, 3: 5, 2: 3})
