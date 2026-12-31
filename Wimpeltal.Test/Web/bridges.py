"""Use the web package and a folder from WIMPELTAL_BRIDGE_SCENES. Add --advice for Jost only."""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


def check_advice(page, folder):
    q = page.locator
    tap = page.touchscreen.tap
    bank = (622, 437)
    away = (802, 483)
    place = q('.bridge-marker[data-action=build][data-direction="2"]')
    remove = q('.bridge-marker[data-action=demolish][data-direction="2"]')

    def invoke(method, *args):
        return page.evaluate("args => DotNet.invokeMethod('Wimpeltal.Web', ...args)", [method, *args])

    def read():
        return invoke("BridgeAdvice")

    # Returning the map to its original position must not count as a tap.
    page.mouse.move(*bank)
    page.mouse.down(button="right")
    page.mouse.move(656, 463)
    page.mouse.move(*bank)
    page.mouse.up(button="right")
    tap(*bank)
    place.wait_for(timeout=5000)
    tap(*away)
    page.mouse.click(*bank)
    assert not read()
    tap(*away)
    tap(*bank)
    tap(*away)
    assert read() == "bridgePlan,2772"
    assert not invoke("VisitAdvice", "bridgePlan", 2773, -1, 0, -1)
    page.evaluate("window.bridgeDelay=36000")
    q('#advisor[data-key=bridgePlan]').wait_for(timeout=9000)
    page.screenshot(path=str(folder / "Brueckenhinweis.png"))
    q('[data-advisor=show]').tap()
    q('#advisor-arrow').wait_for(timeout=4000)
    place.wait_for(timeout=4000)
    page.screenshot(path=str(folder / "Brueckenpfeil.png"))
    # Two directions are legal here. Building either answers the question.
    place.tap()
    q('.bridge-marker[data-action=demolish][data-direction="5"]').wait_for(timeout=4000)
    q("#advisor-arrow").wait_for(state="hidden", timeout=2500)
    assert q("#advisor").is_hidden()
    page.screenshot(path=str(folder / "NachBrueckenauftrag.png"))
    assert not read()
    assert not invoke("VisitAdvice", "bridgePlan", 2772, -1, 0, -1)
    for listening in (False, True):
        invoke("AdvisorListening", listening)
        assert not read()
        for _ in range(3):
            tap(*away)
            tap(540, 370)  # centered by the advisor
        assert read() == ("bridgeWait,2772" if listening else "")
    q("[data-hud=fast]").click()
    previous = "bridgeWait"
    for key in ("bridgeOne", "bridgeWork", ""):
        assert invoke("PointAdvice", previous, 2772, -1, 0, -1)
        assert invoke("AdvisorProgress") == 0
        page.wait_for_function("key => DotNet.invokeMethod('Wimpeltal.Web','BridgeAdvice') === key",
                               arg=f"{key},2772" if key else "", polling=200, timeout=30000)
        assert invoke("AdvisorProgress") == 1
        assert not invoke("VisitAdvice", previous, 2772, -1, 0, -1)
        previous = key
    print("Bridge advice, pointer, delivery stages and stale checks passed.")


def run(browser, url, folder, shore=False, draft=False, advice=False):
    context = browser.new_context(viewport={"width": 1080, "height": 740}, has_touch=True, locale="de-CH")
    guard = harness.Guard(context)
    page = context.new_page()
    page.route("**/__fixture", lambda route: route.fulfill(body=(folder / ("shore.save" if shore else "bank.save")).read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics","high");
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(save,"Bridge.save"));
    }""")
    if advice:
        page.unroute("**/__fixture")
        page.evaluate("localStorage.setItem('wimpeltal.jost.welcome','1')")
        page.evaluate("""localStorage.setItem("wimpeltal.settings.advisor", JSON.stringify({value:true,rev:1,dirty:false}))""")
        # Skip only the initial real-time waiting period. The simulation and
        # the 12-second window for taps keep their original monotonic clocks.
        page.add_init_script("window.bridgeDelay=0; const now=Date.now.bind(Date); Date.now=()=>now()+bridgeDelay")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").click(timeout=90000)
    q('[data-slot="Bridge"]').click(timeout=90000)
    q("#game-hud").wait_for()
    page.keyboard.press("Home")
    # Wait until the initial castle reveal has finished.
    page.wait_for_function("""() => {
        const t = document.querySelector('#game-hud time').textContent.split(':').map(Number);
        return t[1]*60 + t[2] >= 12;
    }""", timeout=35000)
    if advice:
        check_advice(page, folder)
        guard.check("bridge advice")
        context.close()
        return
    if draft:
        page.touchscreen.tap(540, 385)
        q('[data-hud=build][data-action-code=BuildRoad]').tap(timeout=4000)
        q('[data-hud=build][data-action-code=BuildRoadStarred]').wait_for(timeout=4000)
        page.touchscreen.tap(567, 425)
        page.wait_for_timeout(300)
    page.touchscreen.tap(622, 437)
    place = q('.bridge-marker[data-action=build][data-direction="2"]')
    remove = q('.bridge-marker[data-action=demolish][data-direction="2"]')
    place.wait_for(timeout=7000)
    assert place.get_attribute("aria-label").startswith("Brücke bauen")

    def capture(name):
        page.screenshot(path=str(folder / f"{name}.png"))
        guard.check(name)

    capture("Ufer" if shore else "Baucursor")
    page.set_viewport_size({"width": 390, "height": 844})
    page.wait_for_timeout(800)
    rect = place.bounding_box()
    assert rect and 0 <= rect["x"] <= 390 - rect["width"] and 0 <= rect["y"] <= 844 - rect["height"]
    assert rect["width"] >= 44 and rect["height"] >= 44
    capture("WegMobil" if draft else "UferMobil" if shore else "Mobil")
    # WebSound.Accepted is the same 320 ms cue as a completed road.
    page.evaluate("""() => {
        window.roadCues = 0;
        const start = AudioBufferSourceNode.prototype.start;
        AudioBufferSourceNode.prototype.start = function(...args) {
            if (this.buffer?.sampleRate === 32000 && this.buffer.length === 10240) ++window.roadCues;
            return start.apply(this, args);
        };
    }""")
    place.tap()
    # A crossing is confirmed at the opposite bank, even before the builder arrives.
    q('.bridge-marker[data-action=demolish][data-direction="5"]').wait_for(timeout=7000)
    action = "BuildRoadStarred" if draft else "BuildRoad"
    q(f'[data-hud=build][data-action-code={action}]').wait_for(timeout=4000)
    assert page.evaluate("window.roadCues") == 1
    if not shore:
        capture("FahneAmGegenufer")
    if shore:
        capture("WegAmGegenufer" if draft else "UferMitZufahrt")
        if draft:
            # Extend the active road one step inland without selecting the far flag again.
            page.touchscreen.tap(195, 615)
            q('.bridge-marker[data-action=demolish][data-direction="5"]').wait_for(state="hidden", timeout=4000)
            q('[data-hud=build][data-action-code=BuildRoadStarred]').wait_for(timeout=4000)
            capture("WegFortgesetzt")
        context.close()
        return
    page.set_viewport_size({"width": 1080, "height": 740})
    page.wait_for_timeout(600)
    page.mouse.click(802, 483)
    page.wait_for_timeout(250)
    capture("Bestaetigt")
    q("[data-hud=fast]").click()

    def advance(second):
        page.wait_for_function("""s => {
            const t = document.querySelector('#game-hud time').textContent.split(':').map(Number);
            return t[0]*3600 + t[1]*60 + t[2] >= s;
        }""", arg=second, timeout=60000)

    advance(82)
    capture("Brueckenbau")
    advance(210)
    q("[data-hud=play]").click()
    capture("Bruecke")
    page.mouse.click(622, 437)
    remove.click(timeout=6000)
    page.wait_for_timeout(450)
    q('.bridge-marker[data-action=confirm]').click()
    place.wait_for(timeout=6000)
    assert page.evaluate("window.roadCues") == 1
    capture("NachAbriss")
    context.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        with harness.browser(pw, "chrome") as browser:
            folder = Path(sys.argv[2])
            advice = "--advice" in sys.argv[3:]
            run(browser, url, folder, advice=advice)
            if not advice and (folder / "shore.save").exists():
                run(browser, url, folder, shore=True)
                run(browser, url, folder, shore=True, draft=True)
