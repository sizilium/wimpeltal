"""Real menu, paired mobile player, sync backup display, animation and tutorial."""
import base64
import gzip
from pathlib import Path
import sys
import tempfile
from playwright.sync_api import sync_playwright, expect
import harness

target, out = map(Path,sys.argv[1:3])
out.mkdir(parents=True,exist_ok=True)
expect.set_options(timeout=20000)

def check(browser,name,url):
    a = browser.new_page(viewport=dict(width=1200,height=800),locale="de")
    a.set_default_timeout(30000)
    a.on("pageerror",lambda e: print(name,str(e)[:130],flush=True))
    a.goto(url+"LICENSE.txt")
    data = gzip.decompress((harness.ROOT/"Wimpeltal.Test/Fixtures/Saves/format-3.save.gz").read_bytes())
    a.evaluate("""async data=>{
        const {withSaves}=await import('./storage.js');
        await withSaves('readwrite',s=>s.add(Uint8Array.from(atob(data),c=>c.charCodeAt(0)),'Resume (0011223344556677).save'));
        localStorage.setItem('wimpeltal.graphics','high');
    }""",base64.b64encode(data).decode())
    a.goto(url,wait_until="domcontentloaded")
    q = a.locator
    q("#front-menu").wait_for(timeout=120000)
    life = q("#valley-life")
    # The early menu precedes both the portrait and the animated canvas.
    life.wait_for(timeout=120000)
    a.wait_for_timeout(500)
    a.screenshot(path=out/(name+"-valley.png"))
    profile = q("#front-menu > [data-menu=profile]")
    portrait = profile.locator("canvas")
    button, face = profile.bounding_box(), portrait.bounding_box()
    profile.hover()
    a.wait_for_timeout(600)
    zoom = portrait.bounding_box()
    assert profile.bounding_box() == button
    assert zoom["width"] > 1.8 * face["width"]
    assert zoom["y"] > 0 and zoom["x"] + zoom["width"] < 1200
    assert q("#game-hint").is_hidden()
    a.screenshot(path=out/(name+"-portrait.png"))
    a.mouse.move(20, 200)
    def stamp():
        return life.evaluate("""c=>{
            const ctx=c.getContext('2d');
            // Above the tip at x=363. The independently swaying branch
            // starts near x=376 and can move a few pixels to its left.
            const oak=ctx.getImageData(337,63,32,26).data;
            if(oak.some((v,i)=>i%4===3 && v)) throw Error('leaf inside flag layer');
            return [[1409,643],[286,93],[740,155],[1120,855],[1120,968]].map(([x,y])=>
                ctx.getImageData(x,y,26,20).data.join(','));
        }""")
    first = stamp()
    a.wait_for_timeout(800)
    for region,before,after in zip(("mill","flag","cloud","current","foam"),first,stamp()):
        assert before != after, region
    a.emulate_media(reduced_motion="reduce")
    expect(life).to_have_count(0)
    a.emulate_media(reduced_motion="no-preference")
    life.wait_for()
    q("[data-menu=load]").click()
    expect(q(".slot-main b").first).to_have_text("Sicherung beim Geräteabgleich")
    assert "00112233" not in q(".slot-list:visible").inner_text()
    q(".save-slots:visible .hub-close").click()
    print(name,"motion and backup label passed",flush=True)
    q("[data-menu=options]").click()
    q("#game-graphics").select_option("medium")
    q("#game-music-volume").fill("25")
    q("#game-volume").fill("65")
    q("#game-messages").select_option("0")
    q(".audio-channel input[type=checkbox]").first.uncheck()
    q(".game-options details > summary").first.click()
    q(".game-options details input[type=checkbox]").first.check()
    q("#game-language").click()
    q("#language-list [value=fr]").click()
    expect(q("html")).to_have_attribute("lang","fr")
    q(".game-options .hub-close").click()
    # The painting also moves on the medium level, only "low" keeps it still.
    life.wait_for()
    still = stamp()
    def butterflies():
        return life.evaluate("""c=>{
            const data=c.getContext('2d').getImageData(860,0,500,164).data;
            const pixels=[[],[]];
            for(let i=0;i<data.length;i+=4){
                if(data[i+3]!==255) continue;
                const rgb=(data[i]<<16)|(data[i+1]<<8)|data[i+2];
                if(rgb===0xff9b23) pixels[0].push(i);
                if(rgb===0x47bdff) pixels[1].push(i);
            }
            return pixels;
        }""")
    wings = butterflies()
    a.wait_for_timeout(1500)
    assert stamp() != still, "medium"
    for before, after in zip(wings, butterflies()):
        assert before != after, "butterfly standing still or missing"
    q("[data-menu=options]").click()
    q("#game-graphics").select_option("low")
    q(".game-options .hub-close").click()
    expect(life).to_have_count(0)
    q("[data-menu=options]").click()
    q("#game-graphics").select_option("medium")
    q(".game-options .hub-close").click()
    q("[data-menu=profile]").click()
    q("[data-sync=create]").click()
    pin = q(".save-sync code").inner_text()
    b = browser.new_page(viewport=dict(width=390,height=844),has_touch=True,locale="de")
    b.goto(url,wait_until="domcontentloaded")
    r = b.locator
    r("#front-menu").wait_for(timeout=120000)
    r("[data-menu=profile]").tap()
    r(".save-sync input").first.fill(pin)
    r("[data-sync=join]").tap()
    expect(r("html")).to_have_attribute("lang","fr")
    for reload in [False,True]:
        if reload:
            b.reload(wait_until="domcontentloaded")
            r("#front-menu").wait_for(timeout=120000)
        else:
            r(".game-profile .hub-close").tap()
        r("[data-menu=options]").tap()
        for selector,value in [("game-graphics","medium"),("game-music-volume","25"),("game-volume","65"),
                               ("game-messages","0"),("game-language","fr")]:
            if selector == "game-language":
                expect(r("#"+selector)).to_have_attribute("value",value)
            else:
                expect(r("#"+selector)).to_have_value(value)
        expect(r(".audio-channel input[type=checkbox]").first).not_to_be_checked()
        expect(r(".game-options details input[type=checkbox]").first).to_be_checked()
        r(".game-options .hub-close").tap()
    print(name,"profile controls and restart passed",flush=True)
    r("[data-menu=tutorial]").tap()
    r("#tutorial-guide[data-job=Castle]").wait_for()
    assert not r("#founding-deposits").is_visible()
    b.screenshot(path=out/(name+"-choose.png"))
    b.touchscreen.tap(195,422)
    r("[data-hud=build].lesson-target[data-action-code=BuildCastle]").wait_for()
    print(name,"tutorial passed",flush=True)

with sync_playwright() as pw:
    for name in sys.argv[3:] or ["chrome","firefox"]:
        with tempfile.TemporaryDirectory() as tmp, harness.serve(target,sync_db=Path(tmp)/"db") as url, harness.browser(pw,name) as browser:
            check(browser,name,url)
