"""Same animated landscape from the title through the pre-game dialogs."""
import sys
import tempfile
from pathlib import Path
from io import BytesIO
from PIL import Image
from playwright.sync_api import sync_playwright
import harness


def check_motion(canvas, name, layout):
    # Sample the painting before CSS cropping, including on narrow phones.
    # Stay clear of the spray at the wheel and the birds below the branch.
    # The clear sky beyond the oak must stay outside the moving cloud mask.
    # At peak rightward drift this strip used to show a detached leaf tip.
    assert canvas.evaluate("""c => {
        const sky=c.getContext('2d').getImageData(588,99,23,10).data;
        return !sky.some((v,i)=>i%4===3 && v>0);
    }"""), (name, layout, "moving layer over sky beside oak")
    changes = canvas.evaluate("""async c=>{
        const ctx=c.getContext("2d");
        const areas={
            axle:[1424,667,5,4], spokes:[1414,654,10,13],
            paddles:[1399,659,9,17], rear:[1370,650,8,25],
            smoke:[1430,310,70,50], leaves:[528,83,45,22],
            wheat:[1380,810,120,40], ears:[1390,868,100,70]
        };
        const samples=Object.entries(areas).map(([key,rect])=>
            [key,rect,ctx.getImageData(...rect).data]);
        const changes={};
        for (let i=0;i<10;i++) {
            await new Promise(resolve=>setTimeout(resolve,80));
            for (const [key,rect,initial] of samples) {
                const pixels=ctx.getImageData(...rect).data;
                let diff=changes[key]||0;
                for (let j=0;j<pixels.length;j++)
                    diff=Math.max(diff,Math.abs(pixels[j]-initial[j]));
                changes[key]=diff;
            }
        }
        return changes;
    }""")
    # Repeated readback in Chrome can change colour rounding by one level.
    assert changes.pop("axle") <= 1, (name, layout, "mill axle moved")
    still = [key for key, delta in changes.items() if delta < 8]
    assert not still, (name, layout, "missing motion", still, changes)


def check(browser, name, url, out, touch):
    layout = "phone" if touch else "desktop"
    size = dict(width=390, height=844) if touch else dict(width=1366, height=768)
    page = browser.new_page(viewport=size, has_touch=touch, locale="de-CH")
    page.set_default_timeout(30000)
    guard = harness.Guard(page)

    unexpected = []
    def missing(response):
        if response.status != 404:
            return
        if response.url.endswith("/save-sync") and response.request.method == "POST":
            data = response.request.post_data_json
            if data.get("action") == "poll" and data.get("peek"):
                return
        unexpected.append(response.url.split("?")[0])
    page.on("response", missing)
    q = page.locator
    page.add_init_script("localStorage.setItem('wimpeltal.graphics','high')")
    page.goto(url, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=100000)
    life = q("#valley-life")
    life.wait_for()
    original = life.element_handle()

    def tap(selector):
        el = q(selector)
        el.tap() if touch else el.click()

    baseline = None

    def snapshot(label):
        nonlocal baseline
        shot = page.screenshot(path=out / f"{name}-{layout}-{label}.png")
        # Sample the stationary castle on desktop, a thin sky strip on phones.
        # The tall legal panels and their shadow cover that strip.
        if touch and label in ("license", "privacy"):
            return
        image = Image.open(BytesIO(shot))
        area = (8, 4, 60, 13) if touch else (106, 214, 210, 318)
        sample = image.crop(area).tobytes()
        if baseline is None:
            baseline = sample
        # Compositors may round a tile boundary by one channel level.
        assert max(abs(a-b) for a,b in zip(sample,baseline)) <= 1, (name, layout, label, "lighting or crop changed")

    def continuous(label):
        assert original.evaluate("c=>c.isConnected && c===document.querySelector('#valley-life')"), label
        assert life.is_visible(), label
        assert life.bounding_box() == q("#stage").bounding_box(), label
        page.wait_for_function("""c=>{
            const s=c.getContext('2d').getImageData(740,155,24,12).data.join(',');
            if (!window.lastCloud) window.lastCloud=s;
            return s !== window.lastCloud;
        }""",arg=original,timeout=8000)
        page.evaluate("window.lastCloud=null")
        assert not unexpected, unexpected
        guard.check(label)

    continuous("front")
    check_motion(original, name, layout)
    snapshot("front")
    links = {"license": "#front-menu a[href*=LICENSE]", "privacy": "#privacy-link"}
    for menu, modal, close in [
        ("load", ".save-slots", ".save-slots .hub-close"),
        ("missions", "#touch-setup", "#setup-close"),
        ("new", "#touch-setup", "#setup-close"),
        ("options", ".game-options", ".game-options .hub-close"),
        ("profile", ".game-profile", ".game-profile .hub-close"),
        ("license", "#license-panel", "#license-panel .hub-close"),
        ("privacy", "#privacy-panel", "#privacy-panel .menu-back"),
    ]:
        tap(links.get(menu, f"#front-menu [data-menu={menu}]"))
        q(modal).wait_for()
        if menu in links:
            assert q("#front-menu").is_hidden()
            assert q(modal).evaluate("e=>getComputedStyle(e,'::backdrop').backgroundColor==='rgba(0, 0, 0, 0)'")
        if menu == "privacy":
            q("#privacy-panel article[lang=de] h3").first.wait_for()
            for lang in ("en", "fr", "it", "es", "nl", "de"):
                tap(f"#privacy-panel nav button[lang={lang}]")
                assert q(f"#privacy-panel article[lang={lang}] h3").count() >= 8
                assert q("#privacy-panel .legal-copy").evaluate("e=>e.scrollWidth<=e.clientWidth")
                assert q("#privacy-panel article a[href^=mailto]").count() == 2
        snapshot(menu)
        continuous(menu)
        if modal.startswith("."):
            assert q("#game-menus").evaluate("e=>getComputedStyle(e).backgroundColor==='rgba(0, 0, 0, 0)'")
        if menu == "missions":
            tap("#touch-setup .mission-list-toggle")
            continuous("mission list")
            tap("#touch-setup .mission-list button:nth-child(2)")
            continuous("mission detail")
        if menu == "profile":
            tap("[data-sync=create]")
            q(".save-sync code").wait_for()
            continuous("device code")
        tap(close)
        q("#front-menu").wait_for()
        continuous("after "+menu)
    # The room lookup returns 404 when this new profile has no active game.
    guard.expect("Failed to load resource:.*404")
    tap("#mp-open")
    q("#mp-create").wait_for()
    continuous("multiplayer")
    snapshot("multiplayer")
    tap("#mp-create")
    q("#mp-lobby").wait_for()
    continuous("lobby")
    assert q("#front-menu").is_hidden()
    tap("#mp-close")
    q("#front-menu").wait_for()
    continuous("after lobby")
    page.emulate_media(reduced_motion="reduce")
    life.wait_for(state="detached")
    page.emulate_media(reduced_motion="no-preference")
    life.wait_for()
    tap("#front-menu [data-menu=new]")
    tap("#touch-start")
    q("#production-guide").wait_for()
    continuous("production guide")
    assert q("#touch-setup").is_hidden()
    tap("#production-guide header button")
    q("#game-hud").wait_for(timeout=60000)
    life.wait_for(state="detached")
    tap("[data-hud=game]")
    q("[data-hub=game]:visible").wait_for()
    assert not life.count()
    assert q("#game-menus").evaluate("e=>getComputedStyle(e).backgroundColor!=='rgba(0, 0, 0, 0)'")
    guard.check("game")
    page.context.close()
    print(name,layout,"continuous menu, reduced motion and gameplay passed",flush=True)


if __name__ == "__main__":
    target, out = map(Path,sys.argv[1:3])
    out.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp, harness.serve(target,sync_db=Path(tmp)/"db") as url, sync_playwright() as pw:
        for name in sys.argv[3:] or ("chrome","firefox"):
            with harness.browser(pw,name) as browser:
                for touch in (False,True):
                    check(browser,name,url,out,touch)
