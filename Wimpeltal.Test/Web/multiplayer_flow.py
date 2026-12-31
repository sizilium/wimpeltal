"""Two isolated players against the real Python service and WebAssembly game."""
import sys
import tempfile
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

target, out = map(Path, sys.argv[1:3])
out.mkdir(exist_ok=True, parents=True)
digest = "DotNet.invokeMethod('Wimpeltal.Web','MultiplayerDigest')"

def play(browser, name, url):
    pages = []
    errors = []
    def player(label, avatar, width, height):
        page = browser.new_page(has_touch=True, viewport=dict(width=width,height=height),locale="de")
        pages.append(page)
        page.on("pageerror", lambda err: errors.append(err.message[:100]))
        page.set_default_timeout(45000)
        page.goto(url,wait_until="domcontentloaded")
        q = page.locator
        q("#front-menu").wait_for(timeout=120000)
        assert q("#mp-open").is_hidden()
        q("[data-menu=profile]").tap()
        q("#profile-name").fill(label)
        q(".avatar-picker button").nth(avatar).tap()
        q("[data-sync=create]").tap()
        q(".save-sync code").wait_for()
        q(".game-profile .hub-close").tap()
        q("#mp-open").tap()
        q("#mp-create").wait_for()
        return page

    try:
        a = player("Ina",17,1140,760)
        b = player("Milo",8,390,844)
        a.locator("#mp-create").tap()
        a.locator("#mp-share").wait_for()
        b.locator("#mp-code").fill(a.locator("#mp-share").input_value())
        b.locator("#mp-join").tap()
        a.locator("#mp-start").tap()
        for p,peer in [(a,"Milo"),(b,"Ina")]:
            p.locator("#mp-chat-toggle").wait_for()
            assert peer in p.locator("#mp-chat-toggle").text_content()
            p.locator("#mp-chat-toggle canvas").wait_for()
            p.locator("[data-hud=build]").tap()
        for p in pages:
            p.wait_for_function(digest+".players.every(x=>x.castle)")
        print(name,"both castles",flush=True)
        # Lose the first valid message's acknowledgement after committing.
        # Polling should confirm the same message and clear only its own draft.
        lost = []
        def drop_chat(route):
            body = route.request.post_data_json
            if body and body.get("action") == "chat" and body.get("text","").startswith("Hallo") and not lost:
                assert route.fetch().ok
                lost.append(True)
                route.abort()
            else:
                route.continue_()
        a.route("**/save-sync", drop_chat)
        for p,msg in [(a,"Hallo <b>Welt</b>"),(b,"Grüsse 🍻")]:
            p.locator("#mp-chat-toggle").tap()
            if p == a:
                p.locator("#mp-input").fill("test\u202etest")
                p.locator("#mp-send").tap()
                p.locator("#mp-status").wait_for()
                assert p.evaluate(digest) is not None
            p.locator("#mp-input").fill(msg)
            p.locator("#mp-send").tap()
            p.locator("#mp-log p").filter(has_text=msg).wait_for()
            p.wait_for_function("!document.querySelector('#mp-input').value", timeout=3000)
        a.unroute("**/save-sync", drop_chat)
        assert lost
        for p in pages:
            p.wait_for_function("document.querySelectorAll('#mp-log p').length===2")
            assert not p.locator("#mp-log b").count()
            p.locator("#mp-close").tap()
            p.wait_for_function(digest+".tick>520")
        print(name,"chat and checkpoint",flush=True)
        # Network loss must stop both timelines without losing the match.
        b.context.set_offline(True)
        a.locator("#mp-dock [role=status]:not(#mp-save-pending)").wait_for()
        for p in pages:
            leave = p.get_by_role("button", name="Partie verlassen", exact=True)
            leave.wait_for()
            assert leave.bounding_box()["height"] >= 44
            leave.tap()
            p.locator("#mp-question").wait_for()
            p.locator("#mp-close").tap()
            p.locator("#mp-overlay").wait_for(state="hidden")
        b.screenshot(path=out/(name+"-disconnect.png"))
        a.wait_for_timeout(1000)
        frozen = a.evaluate(digest)["tick"]
        a.wait_for_timeout(600)
        assert a.evaluate(digest)["tick"] == frozen
        b.context.set_offline(False)
        a.wait_for_function(digest+".tick>"+str(frozen+10))
        b.wait_for_function(digest+".tick>"+str(frozen+10))
        for p in pages:
            p.locator("#mp-pause-leave").wait_for(state="hidden")
        print(name,"network pause and resume",flush=True)
        # With no route to the server the guest must still be able to
        # quit locally. The unacknowledged match can then be resumed.
        b.context.set_offline(True)
        b.locator("#mp-pause-leave").tap()
        b.locator("#mp-confirm").tap()
        b.locator("#front-menu").wait_for(timeout=2000)
        assert b.locator("#mp-overlay").is_hidden()
        assert b.evaluate(digest) is None
        b.context.set_offline(False)
        b.locator("#mp-open").tap()
        b.locator("#mp-resume").tap()
        b.wait_for_function(digest+"?.tick>"+str(frozen+10))
        print(name,"offline exit and explicit rejoin",flush=True)
        b.reload(wait_until="domcontentloaded")
        b.locator("#mp-open").tap(timeout=120000)
        b.locator("#mp-resume").tap()
        b.wait_for_function(digest+"?.players.every(x=>x.castle)")
        b.locator("#mp-chat-toggle").tap()
        b.locator("#mp-log p").nth(1).wait_for()
        b.set_viewport_size(dict(width=844,height=390))
        b.wait_for_function("innerWidth>innerHeight")
        assert b.locator("#mp-portrait").bounding_box()["height"] < 50
        b.screenshot(path=out/(name+"-chat.png"))
        b.wait_for_function(digest+".tick>1020")
        assert a.evaluate(digest)["players"][1]["castle"]
        b.locator("#mp-more").tap()
        b.locator("#mp-leave").tap()
        b.locator("#mp-confirm").tap()
        # The other player gets an end-of-match notice in the lobby.
        a.locator("#mp-status").filter(has_text="Die Partie wurde beendet.").wait_for()
        a.locator("#mp-close").tap()
        for p in pages:
            p.locator("#mp-overlay").wait_for(state="hidden")
            p.locator("#front-menu").wait_for()
            assert p.evaluate(digest) is None
        # A failed leave during loss of connectivity must still release the local UI.
        b.locator("#mp-open").tap()
        b.locator("#mp-create").tap()
        b.locator("#mp-share").wait_for()
        b.context.set_offline(True)
        b.locator("#mp-leave").tap()
        b.locator("#mp-status").wait_for()
        b.locator("#mp-close").tap()
        b.locator("#front-menu").wait_for()
        b.context.set_offline(False)
        b.locator("#mp-open").tap()
        b.locator("#mp-share").wait_for()
        b.locator("#mp-leave").tap()
        b.locator("#mp-overlay").wait_for(state="hidden")
        assert not errors, errors
        print(name,"replay and leave passed",flush=True)
    except Exception:
        for i,p in enumerate(pages):
            print(i,errors,p.locator("#mp-status").all_text_contents(),p.evaluate("typeof DotNet==='undefined'?null:"+digest),flush=True)
            p.screenshot(path=out/(name+str(i)+"-failure.png"))
        raise

with tempfile.TemporaryDirectory() as tmp, harness.serve(target,sync_db=Path(tmp)/"db") as url, sync_playwright() as pw:
    for name in sys.argv[3:] or ["chrome","firefox"]:
        with harness.browser(pw,name) as browser:
            play(browser,name,url)
