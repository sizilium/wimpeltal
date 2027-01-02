"""Run once each with Demo.save and Ready.save from WIMPELTAL_TRIBOCK_LESSON.
Tap the build site, command the engine, inspect its route and open a field depot.
"""
import argparse
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

parser=argparse.ArgumentParser()
parser.add_argument("web")
parser.add_argument("save",type=Path)
parser.add_argument("output",type=Path)
parser.add_argument("--browser",default="chrome")
parser.add_argument("--quality",default="high")
parser.add_argument("--executable")
parser.add_argument("--cancel-trees",action="store_true",help="Cancel while the first guard is away")
parser.add_argument("--destination",action="store_true",help="Check movement with the Doppel save")
args=parser.parse_args()
out=args.output
out.mkdir(parents=True,exist_ok=True)
with harness.package_url(args.web) as url, sync_playwright() as pw:
    with harness.browser(pw,args.browser,executable_path=args.executable) as browser:
        context=browser.new_context(has_touch=True,viewport={"width":1336,"height":794},locale="de-CH")
        guard=harness.Guard(context)
        page=context.new_page()
        page.on("pageerror",lambda error:print(error,flush=True))
        page.on("console",lambda msg:print(msg.text[:400],flush=True) if msg.type in ("error","warning") else None)
        page.route("**/__fixture",lambda route:route.fulfill(body=args.save.read_bytes()))
        page.goto(url+"game-config.json")
        page.evaluate("""async quality=>{
            localStorage.setItem("wimpeltal.graphics",quality);
            localStorage.setItem("wimpeltal.productionGuideSeen","1");
            localStorage.setItem("wimpeltal.advisor","off");
            const save=new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
            const {withSaves}=await import("./storage.js");
            await withSaves("readwrite",store=>store.put(save,"SiegeArt.save"));
        }""",args.quality)
        page.goto(url+"?lang=de",wait_until="domcontentloaded")
        try:
            page.locator("#front-menu [data-menu=load]").click(timeout=48000)
            page.locator('[data-slot="SiegeArt"]').click(timeout=60000)
            page.locator("#game-hud").wait_for(timeout=25000)
            page.locator("[data-hud=pause]").click(timeout=5000)
            page.keyboard.press("Home")
            page.wait_for_timeout(360)
            page.screenshot(path=out/"Karte.png")
            def snap(name):
                page.wait_for_timeout(380)
                page.screenshot(path=out/(name+".png"))
                if dock.is_visible():
                    assert dock.evaluate("e=>e.scrollWidth<=e.clientWidth+2")
                print(name,flush=True)
            def tap(x,y):
                page.touchscreen.tap(x,y)
                page.wait_for_timeout(280)
            dock=page.locator(".siege-orders:not(.ship-orders)")
            def cmd(label):
                dock.locator('[data-tip="'+label+'"]').tap(timeout=3500)
                page.wait_for_timeout(350)
            if args.destination:
                tap(876,307)
                cmd("Bewegen")
                page.mouse.move(995,320)
                supply=page.locator(".pin-l")
                supply.wait_for(timeout=4500)
                assert page.locator(".pin-s").count()==1
                snap("Vorschau")
                page.mouse.move(555,570)
                supply.wait_for(state="detached",timeout=4500)
                tap(995,320)
                assert supply.is_visible()
                ring=page.locator(".pin-t")
                dots=page.locator(".pin-p")
                assert dots.count()>0
                planned=ring.get_attribute("style")
                cmd("Bestätigen")
                assert dock.is_visible() and dots.count()==0 and supply.count()==0
                assert ring.count()==1 and ring.get_attribute("style")==planned
                snap("Fahrziel")
                tap(555,570)
                ring.wait_for(state="detached",timeout=2000)
                assert dock.is_hidden()
                tap(876,307)
                ring.wait_for(timeout=2000)
                page.mouse.click(1000,285,button="right")
                page.wait_for_timeout(350)
                assert ring.count()==1 and ring.get_attribute("style")!=planned and dots.count()==0
                page.locator("[data-hud=fast]").tap()
                ring.wait_for(state="detached",timeout=26000)
                # The marker disappears one step before the engine stops.
                assert dock.locator('[data-tip="Anhalten"]').is_visible()
                snap("LetzterSchritt")
                dock.locator('[data-tip="Bewegen"]').wait_for(timeout=10000)
                assert not ring.count()
            elif args.save.stem=="Trees":
                tap(1053,418)
                snap("Wald")
                cmd("Bäume fällen")
                trees=page.locator(".pin-f")
                tool=dock.locator('[data-tip="Bäume fällen"]')
                confirm=dock.locator('[data-tip="Bestätigen"]')
                queued=page.locator(".pin-q")
                assert tool.get_attribute("aria-pressed")=="true" and not confirm.count()
                assert trees.count()==4
                for i in range(3):
                    box=trees.first.bounding_box()
                    tap(box["x"]+box["width"]/2,box["y"]+box["height"]/2)
                    assert trees.count()==3-i
                    assert page.locator(".pin-k").count()==1 and queued.count()==i
                    assert not confirm.count()
                snap("Markierung")
                box=queued.last.bounding_box()
                tap(box["x"]+box["width"]/2,box["y"]+box["height"]/2)
                assert queued.count()==1 and trees.count()==2
                cmd("Bäume fällen")
                assert not trees.count() and queued.count()==1
                assert tool.get_attribute("aria-pressed")=="false"
                assert dock.locator('[data-tip="Bewegen"]').is_disabled()
                stop=dock.locator(".stop-cut")
                assert stop.is_visible()
                if args.cancel_trees:
                    stop.tap()
                    stop.wait_for(state="detached",timeout=1200)
                    page.wait_for_timeout(550)
                    assert not stop.count() and not page.locator(".pin-q").count()
                    snap("Abbruch")
                page.locator("[data-hud=fast]").tap()
                for i in range(54):
                    page.wait_for_timeout(350)
                    page.screenshot(path=out/f"Wald{i:02d}.png",clip=dict(x=810,y=205,width=450,height=373))
                    if dock.locator('[data-tip="Bewegen"]:enabled').count(): break
                dock.locator('[data-tip="Bewegen"]:enabled').wait_for(timeout=45000)
                snap("FreieFahrt")
            elif args.save.stem=="Alert":
                page.locator("#mail-dock [data-hud=messages]").tap()
                warning=dock.locator(".siege-attack")
                warning.wait_for(timeout=4500)
                assert page.locator("#letter").is_visible()
                snap("Angriff")
                assert warning.is_visible() and "angegriffen" in warning.get_attribute("aria-label")
                for action in ("Bewegen","Aufstellen","Bäume fällen"):
                    button=dock.locator(f'[data-tip="{action}"]')
                    assert button.is_visible() and button.is_disabled()
                guards=dock.locator('[data-tip="Schutzritter"]')
                assert guards.count()==2 and guards.first.is_enabled() and guards.last.is_enabled()
                for width,height in [(320,568),(568,320),(390,844),(768,1024)]:
                    page.set_viewport_size({"width":width,"height":height})
                    snap("Angriff-"+str(width))
                    assert warning.is_visible()
                    if height<430: assert dock.bounding_box()["height"]<70
            elif args.save.stem.startswith("Doppel"):
                # Two crews can aim at the very same castle. A shared volley
                # costs one stone per participating engine and never asks twice.
                # Isolate stock consumption from the nearby depot's automatic deliveries.
                tap(949,379)
                cmd("Entfernen")
                cmd("Bestätigen")
                def orders(x,y):
                    tap(x,y)
                    # Tapping the selected engine again closes its bar.
                    if dock.is_hidden(): tap(x,y)
                    assert dock.is_visible()
                def fire_at_castle(right=False):
                    pins=page.locator(".pin-v" if right else ".pin-a")
                    pins.first.wait_for(timeout=3500)
                    rect=min((r.bounding_box() for r in pins.all() if r.is_visible()),
                        key=lambda r:abs(r["x"]+r["width"]/2-1120)+abs(r["y"]+r["height"]/2-440))
                    x,y=rect["x"]+rect["width"]/2,rect["y"]+rect["height"]/2
                    if right:
                        page.mouse.click(x,y,button="right")
                        page.wait_for_timeout(300)
                    else: tap(x,y)
                    # The engine stays selected after an order.
                    assert dock.is_visible()
                for y in (307,443):
                    orders(876,y)
                    assert page.locator(".pin-v").count()>=4
                    cmd("Aufstellen")
                    orders(876,y)
                    assert dock.locator('[data-tip="Bewegen"],[data-tip="Angreifen"]').count()==0
                    tap(800,510)
                page.locator("[data-hud=fast]").tap()
                orders(876,307)
                dock.locator('[data-tip="Gemeinsame Salve"]').wait_for(timeout=52000)
                page.locator("[data-hud=pause]").tap()
                if dock.is_hidden(): orders(876,307)
                snap("Batterie")
                cmd("Gemeinsame Salve")
                snap("Salve")
                fire_at_castle()
                for y in (307,443):
                    orders(876,y)
                    assert dock.is_visible() and not dock.locator('progress').count()
                    cmd("Anhalten")
                for y in (307,443):
                    orders(876,y)
                    if y==307: cmd("Angreifen")
                    fire_at_castle(right=y==443)
                page.locator("[data-hud=fast]").tap()
                orders(876,307)
                def wait_for_new_round(left):
                    page.wait_for_function("n => document.querySelectorAll('.siege-orders .siege-stock canvas:not(.absent)').length === n",arg=left,timeout=65000)
                    page.wait_for_function("() => document.querySelector('.siege-orders').dataset.key.split(',')[2] === '5'",timeout=12000)
                wait_for_new_round(5)
                page.locator("[data-hud=pause]").tap()
                if dock.is_hidden(): orders(876,307)
                snap("Doppeltreffer")
                for y in (307,443):
                    orders(876,y)
                    assert dock.locator('[data-tip="Anhalten"]').is_visible()
                page.locator("[data-hud=fast]").tap()
                if dock.is_hidden(): orders(876,307)
                wait_for_new_round(4)
                page.locator("[data-hud=pause]").tap()
                for y in (307,443):
                    orders(876,y)
                    assert dock.locator('.siege-stock canvas:not(.absent)').count()==4
                    cmd("Anhalten")
                    orders(876,y)
                    assert dock.locator('[data-tip="Angreifen"]').is_visible()
            elif args.save.stem=="Ready":
                def adjust_crew(operating=False):
                    crew=dock.locator('[data-tip="Schutzritter"]')
                    assert crew.count()==2 and crew.first.is_visible() and crew.last.is_visible()
                    assert crew.first.is_disabled()==operating
                    crew.last.tap(timeout=3500)
                    assert dock.locator(".siege-crew strong").inner_text().endswith("/3")
                    crew.first.tap(timeout=3500)
                    assert dock.locator(".siege-crew strong").inner_text()=="2"
                def recall_operator(action):
                    # Paused: the recalled guard still stands at the wagon.
                    crew=dock.locator('[data-tip="Schutzritter"]')
                    button=dock.locator(f'[data-tip="{action}"]')
                    assert button.is_visible()
                    crew.first.tap(timeout=3500)
                    assert not button.count()
                    crew.last.tap(timeout=3500)
                    assert button.is_visible()
                tap(883,345)
                snap("Wagen")
                # The wagon looks after its own watch and has called for six.
                crew=dock.locator('[data-tip="Schutzritter"]')
                while dock.locator(".siege-crew strong").inner_text()!="2": crew.first.tap(timeout=3500)
                assert dock.locator(".watch").get_attribute("aria-pressed")=="false"
                # A letter stays at its chosen edge when the orders wrap.
                for w,h in [(1336,794),(320,568),(568,320),(1336,794)]:
                    page.set_viewport_size({"width":w,"height":h})
                    page.wait_for_timeout(260)
                    assert dock.is_visible()
                    page.evaluate("""async () => {
                        const {showLetter,markLetter}=await import("./wimpeltal.js");
                        const box=document.querySelector("#letter");
                        const dock=document.querySelector(".siege-orders");
                        for (const y of [0,10000]) {
                            showLetter("Sie werden belagert! ","UnderSiege");
                            markLetter(320,y,48);
                            const r=box.getBoundingClientRect(), top=dock.getBoundingClientRect().top;
                            if (r.bottom+6>top || r.top<0 || r.height<40)
                                throw Error("Letter overlaps orders: "+JSON.stringify([r,top]));
                        }
                        showLetter("","");
                    }""")
                recall_operator("Aufstellen")
                assert dock.locator('[data-tip="Schliessen"]').count()==0
                assert dock.locator('[data-tip="Entfernen"]').count()==0
                assert dock.locator('[data-tip="Angreifen"],[data-tip="Abbauen"]').count()==0
                assert page.locator(".pin-v").count()>0
                cmd("Bewegen")
                page.mouse.move(876,464)
                page.locator(".pin-t").wait_for(timeout=3500)
                snap("Vorschau")
                # What could be hit from there is marked before the order is given.
                assert page.locator(".pin-d").count()>0 and not page.locator(".pin-v").count()
                tap(876,464)
                adjust_crew()
                locked = page.locator(".pin-t").get_attribute("style")
                page.mouse.move(823,415)
                page.wait_for_timeout(220)
                assert locked == page.locator(".pin-t").get_attribute("style")
                snap("Weg")
                assert page.locator(".pin-t").count()==1
                cmd("Schliessen")
                assert dock.locator('[data-tip="Nachladen"]').count()==0
                cmd("Bewegen")
                # Water: a note only. The next tap can name another place at once.
                tap(1039,542)
                assert "versperrt" in page.locator(".siege-note").inner_text()
                assert not dock.locator('[data-tip="Bewegen"]').count() and not page.locator(".pin-t").count()
                assert dock.locator('[data-tip="Bestätigen"]').is_disabled()
                snap("Unerreichbar")
                tap(876,464)
                page.locator(".pin-t").wait_for(timeout=3500)
                assert dock.locator('[data-tip="Bestätigen"]').is_enabled()
                cmd("Schliessen")
                cmd("Aufstellen")
                page.locator("[data-hud=fast]").tap()
                tap(883,345)
                dock.locator('[data-tip="Angreifen"]').wait_for(timeout=52000)
                page.locator("[data-hud=pause]").tap()
                if not dock.is_visible():
                    tap(883,345)
                assert dock.locator('[data-tip="Aufstellen"],[data-tip="Bewegen"]').count()==0
                snap("Stellung")
                recall_operator("Angreifen")
                cmd("Angreifen")
                adjust_crew()
                snap("Ziel")
                assert page.locator(".pin-a").count()>0
                assert dock.locator('[data-tip="Bestätigen"]').count()==0
                rect=page.locator(".pin-a").first.bounding_box()
                tap(rect['x']+rect['width']/2,rect['y']+rect['height']/2)
                assert dock.is_visible()
                adjust_crew(operating=True)
                snap("Geraet")
                assert dock.is_visible() and not dock.locator("progress").count()
                tap(876,464)
                assert dock.is_hidden()
                tap(911,394)
                # The flag of the building site became a stone depot by itself.
                snap("Vorrat")
                assert dock.locator(".siege-stock canvas").count()==6
                tap(876,464)
                assert dock.is_hidden()
                tap(883,345)
                cmd("Anhalten")
                assert dock.is_visible()
                cmd("Abbauen")
                assert dock.is_visible()
                page.locator("[data-hud=fast]").tap()
                dock.locator('[data-tip="Bewegen"]').wait_for(timeout=30000)
                page.locator("[data-hud=pause]").tap()
                if not dock.is_visible():
                    tap(883,345)
                page.mouse.click(876,464,button="right")
                assert dock.is_visible() and not dock.locator("progress").count()
                page.mouse.click(823,415,button="right")
                assert dock.is_visible() and not dock.locator("progress").count()
                for width,height in [(320,568),(568,320),(390,844),(768,1024)]:
                    page.set_viewport_size({"width":width,"height":height})
                    snap("Mobil-"+str(width))
                    assert dock.is_visible()
                    for b in dock.locator("button").all():
                        assert b.evaluate("""b=>{const r=b.getBoundingClientRect();
                        return r.left>=0 && r.top>=0 && r.right<=innerWidth && r.bottom<=innerHeight &&
                            b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))}""")
            else:
                tap(882,368)
                snap("Platz")
                page.locator("[data-hud=build]").first.tap(timeout=4000)
                page.locator('.build-tabs button').filter(has_text="Militär").tap(timeout=4000)
                snap("Auswahl")
                page.locator('[data-build=Tribock]').tap(timeout=4000)
                tap(883,358)
                # An unfinished wagon is an ordinary building site, without orders.
                site=page.get_by_role("button",name="Abreissen")
                site.wait_for(timeout=4000)
                snap("Baustelle")
                assert dock.is_hidden()
                page.keyboard.press("Escape")
                site.wait_for(state="hidden")
                snap("Geruest")
            guard.check("Tribock")
        except Exception:
            page.screenshot(path=out/"Fehler.png")
            print(guard.problems())
            raise
        finally:
            context.close()
