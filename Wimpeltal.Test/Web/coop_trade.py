"""Build two posts, follow the carriers, repeat a mixed load and stop in transit.

py -E -X utf8 Wimpeltal.Test/Web/coop_trade.py publish/web OUTPUT chrome firefox
Optional WIMPELTAL_TRADE_LANGS=1 redraws the open panel in all ten languages.
WIMPELTAL_TRADE_LEGACY=1 checks the immediate departure under rule 11 instead.
WIMPELTAL_TRADE_POSTS=1 checks the numbering of two posts in each realm.
WIMPELTAL_TRADE_PREORDER=1 reserves a batch before the first beer is in stock.
"""
import base64
import json
import os
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def play(browser, name, url, out):
    page = browser.new_page(has_touch=True, viewport={"width": 390, "height": 844}, locale="de")
    page.add_init_script("localStorage.setItem('wimpeltal.productionGuideSeen','1')")
    page.set_default_timeout(30000)
    guard = harness.Guard(page)
    q = page.locator

    def call(method, *args):
        return page.evaluate("args => DotNet.invokeMethod('Wimpeltal.Web', ...args)", [method, *args])

    def order(seat, command):
        assert call("MultiplayerStep", seat, json.dumps(command))

    def merchant():
        return call("MerchantView", 3)

    def confirm(command):
        order(0, command)
        page.evaluate("detail=>window.dispatchEvent(new CustomEvent('wimpeltal-shipment',{detail}))", command)

    def queued(command):
        assert list(map(json.loads, call("MultiplayerDrain"))) == [command]

    def halt(state):
        stop.tap()
        queued([28,3,383])
        assert stop.is_disabled() and merchant() == state
        confirm([28,3,383])
        assert not merchant()["order"] and merchant()["trips"] == state["trips"]
        assert stop.is_hidden() and send.is_visible() == (state["free"] > 0)

    def advance_until(check, step=50, limit=15000):
        for _ in range(limit // step):
            order(-1, step)
            state = merchant()
            if check(state):
                return state
        raise AssertionError(state)

    def shot(key):
        page.screenshot(path=out / f"{name}-{key}.png")

    def sizes(label, controls):
        for width, height in [(390,844), (667,320), (320,568), (1024,720)]:
            page.set_viewport_size(dict(width=width, height=height))
            page.wait_for_timeout(250)
            panel = q(".workplace:visible")
            assert panel.evaluate("el => el.scrollWidth <= el.clientWidth+1")
            for control in controls:
                # Firefox's subpixel screen coordinates can differ by 43.999985
                # even with a computed 44px CSS height.
                assert control.is_visible() and control.evaluate("el => el.offsetHeight >= 44")
                assert control.evaluate("el => el.scrollWidth <= el.clientWidth+1")
            shot(f"{label}-{width}")

    def languages(label, controls):
        if not os.getenv("WIMPELTAL_TRADE_LANGS"):
            return
        page.set_viewport_size(dict(width=320, height=568))
        for lang in ("en", "it", "fr", "es", "nl", "pt", "pl", "tr", "sv", "de"):
            page.evaluate("""async lang => {
                (await import('./language.js')).localize(lang);
                (await import('./wimpeltal.js')).showGameMenu('workplace',0,29);
            }""", lang)
            panel = q(".workplace:visible")
            assert panel.evaluate("el => el.scrollWidth <= el.clientWidth+1")
            for control in controls:
                assert control.is_visible() and control.inner_text().strip()
                assert control.evaluate("el => el.scrollWidth <= el.clientWidth+1")
            shot(f"{label}-{lang}")

    try:
        page.goto(url, wait_until="domcontentloaded")
        q("[data-menu=new]").tap(timeout=120000)
        q("#touch-start").wait_for()
        page.wait_for_function("() => performance.getEntriesByName('wimpeltal-world').length > 0", timeout=90000)
        legacy = bool(os.getenv("WIMPELTAL_TRADE_LEGACY"))
        multiple = not legacy and bool(os.getenv("WIMPELTAL_TRADE_POSTS"))
        preorder = bool(os.getenv("WIMPELTAL_TRADE_PREORDER"))
        assert call("MultiplayerStartCoop", 0, "8667715887436237", 2, 2, 5, [20]*4, [30]*2, 33 if multiple or preorder else 11 if legacy else 13)
        assert call("MultiplayerDigest")["sites"] == [126, 2567]
        # Same legal opening as CoopTradeTests. All costs and building work
        # go through the regular simulation before the shop can open.
        order(0, [1, 126])
        order(1, [1, 2567])
        order(0, [2, 383, 29])
        order(0, [4, 255, 0, 1, 2])
        order(1, [2, 2697, 29])
        order(1, [4, 2696, 0, 1, 0])
        if preorder:
            order(0, [2,16379,27])
            order(0, [4,255,0,3,4,3])
        if multiple:
            order(0, [2,124,29])
            order(0, [4,255,0,3,3])
            order(1, [2,2565,29])
            order(1, [4,2696,0,3,3])
        for _ in range(3):
            order(-1, 5000)
        q("[data-hud=map]").tap()
        q("#minimap").wait_for()
        assert call("VisitMapTile", 64, 66)
        page.wait_for_timeout(300)
        q("[data-hud=map]").tap()
        page.wait_for_timeout(200)
        shot("post")
        page.touchscreen.tap(195, 408)
        send = q(".trade-send")
        repeat = q(".trade-repeat")
        stop = q(".trade-stop")
        send.wait_for(timeout=5000)
        assert "undefined" not in q(".trade-targets").inner_text()
        plank = q(".trade-stock [data-good='7']")
        stone = q(".trade-stock [data-good='9']")
        if preorder:
            beer = q(".trade-stock [data-good='26']")
            state = advance_until(lambda s: s["limit"][26] > 0, step=100, limit=30000)
            assert state["stock"][26] == 0 and state["limit"][26] == 2, state
            beer.tap()
            beer.tap()
            assert send.is_enabled() and beer.is_disabled() and repeat.is_disabled()
            shot("preorder")
            send.tap()
            command = [26,3,383,4,2697,26,26]
            queued(command)
            confirm(command)
            state = advance_until(lambda s: s["trips"], step=100)
            assert state["trips"][0]["goods"] == [26,26]
            print(name, "two beers reserved at zero and dispatched", flush=True)
            return
        if legacy:
            assert repeat.is_hidden() and stop.is_hidden()
            assert call("RepeatShipment", 3, 4, 2697, [7]) == "Invalid"
            plank.tap()
            send.tap()
            command = [26,3,383,4,2697,7]
            queued(command)
            confirm(command)
            assert not merchant()["order"] and merchant()["trips"][0]["goods"] == [7]
            assert send.is_hidden() and merchant()["free"] == 0
            q(".trade-trip").wait_for()
            shot("legacy")
            print(name, "rule 11, immediate departure", flush=True)
            return
        assert repeat.is_visible() and repeat.is_disabled() and send.is_disabled()
        assert merchant()["connected"] and not merchant()["order"] and merchant()["free"] == 1
        if multiple:
            assert q("#workplace-title").inner_text() == "Händler"
            assert merchant()["targets"] == [{"seat":1}]
            targets = q(".trade-targets button")
            assert targets.count() == 1
            dest = call("MerchantDestination",3,1)
            assert dest == [6,2565], dest
            shot("partner")
            targets.first.tap()
            stone.tap()
            repeat.tap()
            command = [27,3,383,*dest,9]
            queued(command)
            confirm(command)
            assert merchant()["order"]["target"] == dest[0]
            assert "· " not in q(".trade-heading span").inner_text()
            shot("delivery")
            advance_until(lambda s: s["trips"])
            q(".trade-trip").wait_for()
            assert "· " not in q(".trade-route").inner_text()
            shot("trip")
            print(name, "two shops per realm, correct target", flush=True)
            return
        languages("buttons", [send, repeat])
        for good in [7, 7, 12, 10, 3, 11]:
            q(f".trade-stock [data-good='{good}']").tap()
        assert plank.is_disabled() and stone.is_disabled()
        q(".trade-pack button").first.tap()
        assert stone.is_enabled()
        stone.tap()
        assert q(".trade-pack canvas").count() == 6
        assert send.is_enabled() and repeat.is_enabled()
        sizes("pack", [plank, send, repeat])
        before = merchant()
        repeat.tap()
        assert send.is_disabled() and repeat.is_disabled()
        command = [27,3,383,4,2697,7,12,10,3,11,9]
        queued(command)
        # No change to the shared economy until the order is confirmed.
        page.evaluate("window.dispatchEvent(new CustomEvent('wimpeltal-shipment',{detail:[28,3,383]}))")
        assert send.is_disabled() and repeat.is_disabled()
        assert merchant() == before
        confirm(command)
        stop.wait_for()
        state = merchant()
        assert not state["trips"] and state["order"]["repeat"]
        assert state["order"]["goods"] == command[5:]
        assert 2 not in state["order"]["state"]
        assert send.is_hidden() and repeat.is_hidden()
        state = advance_until(lambda s: 1 in s["order"]["state"] and 2 in s["order"]["state"])
        assert not state["trips"]
        q(".trade-delivery [data-state='1']").first.wait_for()
        q(".trade-delivery [data-state='2']").first.wait_for()
        assert q(".trade-delivery [data-state]").evaluate_all(
            "slots=>slots.map(s=>Number(s.dataset.state))") == state["order"]["state"]
        languages("progress", [stop, q(".trade-count")])
        sizes("delivery", [stop])
        state = advance_until(lambda s: s["trips"])
        q(".trade-trip").wait_for()
        assert state["trips"][0]["goods"] == command[5:] and state["order"]["repeat"]
        assert stop.is_enabled() and q(".trade-delivery").is_visible()
        shot("trip")
        halt(state)
        assert state["free"] == 0 and send.is_hidden()
        assert call("SendShipment", 3, 4, 2697, [7]) == "Busy" and not call("MultiplayerDrain")
        # The partner has time to prepare a return load for this same donkey.
        first = state["trips"][0]["id"]
        order(1, [26,4,2697,3,383,9])
        state = advance_until(lambda s: any(t["backhaul"] for t in s["trips"]), step=100)
        trip, = state["trips"]
        assert trip["id"] == first and trip["own"] and trip["incoming"] and not trip["returning"]
        assert trip["goods"] == [9] and not state["order"]
        q(".trade-route small").wait_for()
        assert state["free"] == 0 and send.is_hidden()
        shot("backhaul")
        state = advance_until(lambda s: not s["trips"], step=100)
        assert state["stock"][9] == before["stock"][9]
        send.wait_for()
        # Reverse the roles. A visitor carrying our goods is still visible
        # after it has left, but our own donkey must remain available.
        order(1, [26,4,2697,3,383,7])
        state = advance_until(lambda s: s["trips"])
        visitor, = state["trips"]
        assert not visitor["own"] and visitor["incoming"]
        stone.tap()
        send.tap()
        returning = [26,3,383,4,2697,9]
        queued(returning)
        confirm(returning)
        state = advance_until(lambda s: any(t["backhaul"] for t in s["trips"]), step=100)
        trip, = state["trips"]
        assert trip["id"] == visitor["id"] and not trip["incoming"] and not trip["own"]
        assert trip["goods"] == [9] and not state["order"]
        q(".trade-route small").wait_for()
        send.wait_for()
        assert state["free"] == 1 and plank.is_enabled() and stop.is_hidden()
        shot("visitor")
        sizes("parallel", [stone, send, repeat])
        advance_until(lambda s: not s["trips"], step=100)
        # The first journey must not hide the goods already arriving for
        # the next. A new caravan ID proves a second trip was dispatched.
        plank.tap()
        repeat.tap()
        recurring = [27,3,383,4,2697,7]
        queued(recurring)
        confirm(recurring)
        state = advance_until(lambda s: s["trips"])
        first = state["trips"][0]["id"]
        state = advance_until(lambda s: s["trips"] and 1 in s["order"]["state"])
        q(".trade-delivery [data-state='1']").wait_for()
        q(".trade-trip").first.wait_for()
        shot("next")
        state = advance_until(lambda s: any(t["id"] != first for t in s["trips"]), step=100)
        assert state["order"]["repeat"] and len(state["trips"]) == 1 and state["trips"][0]["own"]
        assert any(t["id"] != first and t["goods"] == [7] for t in state["trips"])
        assert not call("MultiplayerDrain")
        for trip in state["trips"]:
            q(f".trade-trip[data-trip='{trip['id']}']").wait_for()
        assert q(".trade-delivery").is_visible()
        shot("second")
        halt(state)
        state = advance_until(lambda s: not s["trips"], step=100)
        assert not state["order"]
        send.wait_for()
        assert q(".trade-pack canvas").count() == 0
        # Remove the only road while editing a one-off shipment. The same load
        # must become usable once the route to the castle is restored.
        plank.tap()
        assert send.is_enabled()
        order(0, [7,256])
        assert not merchant()["connected"]
        q(".trade-error").wait_for()
        assert send.is_disabled() and repeat.is_disabled() and stone.is_disabled()
        assert call("SendShipment", 3, 4, 2697, [7]) == "Disconnected"
        assert not call("MultiplayerDrain")
        shot("disconnected")
        order(0, [4,255,0,1,2])
        assert merchant()["connected"]
        q(".trade-send:enabled").wait_for()
        assert q(".trade-error").is_hidden()
        for good in command[6:]:
            q(f".trade-stock [data-good='{good}']").tap()
        send.press("Enter")
        once = [26, *command[1:]]
        queued(once)
        confirm(once)
        assert not merchant()["order"]["repeat"] and not merchant()["trips"]
        state = advance_until(lambda s: s["trips"], step=10 if os.getenv("WIMPELTAL_TRADE_CLIP") else 50)
        assert not state["order"] and state["trips"][0]["goods"] == command[5:]
        q(".trade-trip").wait_for()
        assert stop.is_hidden()
        q(".workplace:visible .hub-close").tap()
        assert call("TouchZoom",512,360,512,360,2.3) is not False
        page.wait_for_timeout(400)
        if os.getenv("WIMPELTAL_TRADE_CLIP") and name == "chrome":
            # Record the actual game canvas every two simulation ticks.
            # Drawing to a second canvas must happen before WebGL clears it.
            page.evaluate("""()=>{
                const orig=DotNet.invokeMethod,game=document.getElementById('game');
                const rect=game.getBoundingClientRect();
                const x=game.width/rect.width,y=game.height/rect.height;
                const c=document.createElement('canvas');
                c.width=552;c.height=362;
                const g=c.getContext('2d');
                let last=-1e3;
                window.framesTaken=[];
                DotNet.invokeMethod=function(app,method,...args) {
                    if(method!=='Frame'||performance.now()-last<34)
                        return orig.call(this,app,method,...args);
                    last=performance.now();
                    orig.call(this,app,'MultiplayerStep',-1,'2');
                    const result=orig.call(this,app,method,...args);
                    g.drawImage(game,342*x,206*y,c.width*x,c.height*y,0,0,c.width,c.height);
                    framesTaken.push(c.toDataURL().split(',')[1]);
                    if(framesTaken.length===130) DotNet.invokeMethod=orig;
                    return result;
                };
            }""")
            page.wait_for_function("framesTaken.length===130")
            for i, image in enumerate(page.evaluate("framesTaken")):
                (out / f"trip-{i:03}.png").write_bytes(base64.b64decode(image))
        else:
            for n in range(5):
                order(-1, 52)
                page.wait_for_timeout(120)
                shot(f"caravan-{n}")
        for _ in range(3):
            order(-1, 5000)
        print(name, "built, supplied, repeated, stopped", call("MultiplayerDigest")["hash"],flush=True)
    except Exception:
        shot("failure")
        raise
    finally:
        guard.check(name)
        page.close()


if __name__ == "__main__":
    target, out = map(Path, sys.argv[1:3])
    out.mkdir(parents=True,exist_ok=True)
    with sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            with harness.serve(target) as url, harness.browser(pw,name) as browser:
                play(browser, name, url, out)
