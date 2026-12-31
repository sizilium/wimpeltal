"""Capture an actual WIMPELTAL_SIEGE_ART save at game zoom and max zoom."""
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
parser.add_argument("--sequence",action="store_true")
args=parser.parse_args()
out=args.output
out.mkdir(parents=True,exist_ok=True)
with harness.package_url(args.web) as url, sync_playwright() as pw:
    with harness.browser(pw,args.browser,executable_path=args.executable) as browser:
        context=browser.new_context(viewport={"width":1336,"height":794},locale="de-CH")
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
            if args.save.stem=="MauerBrand":
                page.get_by_text("Weiter zusehen",exact=True).first.click(timeout=25000)
            page.locator("#game-hud").wait_for(timeout=25000)
            page.locator("[data-hud=pause]").click(timeout=5000)
            page.keyboard.press("Home")
            page.wait_for_timeout(360)
            page.screenshot(path=out/"Karte.png")
            page.mouse.move(810,400)
            for _ in range(7):
                page.mouse.wheel(0,-110)
                page.wait_for_timeout(130)
            if args.save.stem.startswith("Mauer"):
                page.screenshot(path=out/"Hauptburg.png",clip={"x":530,"y":0,"width":360,"height":472})
            if args.sequence or args.save.stem in ("Schaden","Treffer","Brand") or args.save.stem.startswith("Mauer"):
                page.mouse.move(1070,420)
                page.mouse.down(button="right")
                page.mouse.move(630,420,steps=12)
                page.mouse.up(button="right")
            page.wait_for_timeout(300)
            page.screenshot(path=out/"Nah.png")
            if args.save.stem.startswith("Mauer"):
                page.screenshot(path=out/"Burg.png",clip={"x":884,"y":138,"width":374,"height":420})
            if args.sequence:
                page.locator("[data-hud=play]").click()
                for i in range(60):
                    page.screenshot(path=out/f"Lauf-{i:02}.png",clip={"x":125,"y":65,"width":1080,"height":580})
            guard.check("Tribock")
        except Exception:
            page.screenshot(path=out/"Fehler.png")
            print(guard.problems())
            raise
        finally:
            context.close()
