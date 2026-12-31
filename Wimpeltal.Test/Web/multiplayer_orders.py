"""Panels with sliders and lists in a shared game, against the real service.

A long slider movement must not run into the service's limit for orders (the
match froze for everybody), and a list keeps the chosen order on screen until
the relay has confirmed it.  py multiplayer_orders.py <package> <out> [chrome firefox]
"""
import sys
import tempfile
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

target, out = map(Path, sys.argv[1:3])
out.mkdir(exist_ok=True, parents=True)
digest = "DotNet.invokeMethod('Wimpeltal.Web','MultiplayerDigest')"

def play(browser, name, url):
    refused, errors, pages = [], [], []
    def player(label):
        page = browser.new_page(has_touch=True, viewport=dict(width=1140,height=760), locale="de")
        pages.append(page)
        page.on("pageerror", lambda e: errors.append(e.message[:100]))
        page.on("response", lambda r: refused.append(r.status) if "save-sync" in r.url and r.status == 429 else None)
        page.set_default_timeout(45000)
        page.goto(url, wait_until="domcontentloaded")
        q = page.locator
        q("#front-menu").wait_for(timeout=120000)
        q("[data-menu=profile]").tap()
        q("#profile-name").fill(label)
        q("[data-sync=create]").tap()
        q(".save-sync code").wait_for()
        q(".game-profile .hub-close").tap()
        q("#mp-open").tap()
        q("#mp-create").wait_for()
        return page
    try:
        a, b = player("Ina"), player("Milo")
        a.locator("#mp-create").tap()
        a.locator("#mp-share").wait_for()
        b.locator("#mp-code").fill(a.locator("#mp-share").input_value())
        b.locator("#mp-join").tap()
        a.locator("#mp-start").tap()
        for p in pages:
            p.locator("#mp-chat-toggle").wait_for()
            p.locator("[data-hud=build]").tap()
        for p in pages:
            p.wait_for_function(digest+".players.every(x=>x.castle)")

        # Eight seconds of slider movement, a different value every 40 ms.
        a.locator("[data-hud=stats]").first.tap()
        a.locator("[data-action=ShowFoodDistribution]:visible").tap()
        a.locator(".priority-controls input").first.wait_for()
        start = b.evaluate(digest)["tick"]
        a.evaluate("""()=>new Promise(done=>{
            const range=document.querySelector(".priority-controls input"); let n=0;
            const timer=setInterval(()=>{
                range.value=n%101; range.dispatchEvent(new Event("input",{bubbles:true}));
                if (++n===200) { clearInterval(timer); done(); }
            },40);
        })""")
        a.wait_for_timeout(1500)
        passed = b.evaluate(digest)["tick"] - start
        assert not refused, (name,"orders refused",len(refused))
        assert passed > 350, (name,"match stood still",passed)
        read = "DotNet.invokeMethod('Wimpeltal.Web','DistributionValues',document.querySelector('.game-menu:not([hidden])').dataset.hub)"
        value = a.locator(".priority-controls input").first.input_value()
        a.wait_for_function("v=>"+read+"[0]===Number(v)", arg=value, timeout=8000)

        # Two quick steps move a good two places, on screen at once and in the game.
        a.locator(".game-menu:visible .hub-close").tap()
        a.locator("[data-hud=stats]").first.tap()
        a.locator("[data-action=ShowTransportPriorities]:visible").tap()
        rows = "[...document.querySelectorAll('.priority-order > li')].map(x=>x.dataset.good)"
        a.locator(".priority-order > li").first.wait_for()
        before = a.evaluate(rows)
        assert len(before) == 19 and before[3:5] == ["28","29"], before
        shown = a.evaluate("()=>{const up=()=>document.querySelector('.priority-order > li[data-good=\""+before[4]+"\"] .priority-up').click(); up(); up(); return "+rows+"}")
        want = [*before[:2], before[4], before[2], before[3], *before[5:]]
        assert shown == want, (name,"list jumped back",before[:6],shown[:6])
        a.wait_for_timeout(1500)
        assert a.evaluate(rows) == want
        ranks = a.evaluate(read)
        assert sorted(map(int,want), key=lambda i:-ranks[i]) == [int(i) for i in want]
        a.screenshot(path=out/(name+"-orders.png"))
        for p in pages:
            p.wait_for_function(digest+".tick>1050")
        # Both simulations still agree (a mismatch would end the match).
        a.wait_for_timeout(1000)
        assert all(p.evaluate(digest) for p in pages) and not errors, errors
        print(name,"slider and list in a shared game passed",flush=True)
    except Exception:
        for i,p in enumerate(pages): p.screenshot(path=out/(name+str(i)+"-failure.png"))
        raise

with tempfile.TemporaryDirectory() as tmp, harness.serve(target,sync_db=Path(tmp)/"db") as url, sync_playwright() as pw:
    for name in sys.argv[3:] or ["chrome","firefox"]:
        with harness.browser(pw,name) as browser:
            play(browser,name,url)
