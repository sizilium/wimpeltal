"""Use the festival.save from CampaignRiverTests with WIMPELTAL_BRIDGE_SCENES."""
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness


def check(browser, url, folder, name, important=False):
    # Castle (1,1), its flag (2,2), and a discovery on an odd map row (9,4).
    data = (folder / "festival.save").read_bytes().replace(
        b"[player 0]", b"[player 0]\n  messages = 10,65,0,1,130,1,12,265,0,17,0,0", 1)
    if important:
        data = data.replace(b"12,265,0,17,0,0", b"12,265,0,3,265,1,17,0,0", 1)
    page = browser.new_page(viewport={"width": 1080, "height": 740}, has_touch=True, locale="de-CH")
    guard = harness.Guard(page)
    page.route("**/__fixture", lambda route: route.fulfill(body=data))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        const bytes = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(bytes,"Festival.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    if important:
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0", timeout=90000)
        q("#front-menu [data-menu=options]").tap(timeout=90000)
        q("#game-messages").select_option("0")
        q(".game-options:visible header button").last.tap()
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q('[data-slot="Festival"]').tap(timeout=90000)
    if not important:
        q("#letter.mission-lesson button").tap(timeout=90000)
    q("#game-hud").wait_for()
    q("[data-hud=pause]").tap()
    if not q("#minimap").is_visible():
        q("[data-hud=map]").tap()
    q("#minimap").wait_for()
    rings = q("#minimap i")
    mail = q("[data-hud=messages]")

    def pulse(x=.5, y=.5, count=1, alarm=False):
        rings.first.wait_for(timeout=2000)
        assert rings.count() == 1
        props = rings.evaluate("""ring => {
            const map = ring.parentElement.querySelector("canvas").getBoundingClientRect();
            const box = ring.getBoundingClientRect();
            return [(box.left + box.width/2 - map.left)/map.width,
                (box.top + box.height/2 - map.top)/map.height,
                ring.getAnimations()[0].effect.getTiming().iterations,ring.classList.contains("alarm")];
        }""")
        assert abs(props[0]-x) < .001 and abs(props[1]-y) < .001 and props[2:] == [count,alarm], props

    if important:
        # Only the attack, capture and save reminder remain.
        q('[data-hud=messages][data-count="3"]').wait_for(timeout=5000)
        mail.tap()
        pulse(alarm=True)
        page.screenshot(path=folder / f"{name}-attack.png")
        rings.wait_for(state="detached", timeout=2500)
        mail.tap()
        pulse(38.5/64, 35/64)
        assert "erobert" in q("#letter").inner_text()
        page.screenshot(path=folder / f"{name}-capture.png")
        guard.check(name)
        page.close()
        print(name, "important attack and victory mail OK", flush=True)
        return

    # An advisor hint must not replace or hide an alarm at the same spot.
    # Following a carrier moves the existing ring, without adding more pulses.
    page.evaluate("""async () => {
        const {mapBlink,mapAdvice} = await import("./wimpeltal.js");
        mapBlink(-1,-1,false);
        mapAdvice(.25,.75,false);
    }""")
    pulse(.25,.75,count=float("inf"))
    assert page.evaluate("""async () => {
        const {mapBlink,mapAdvice} = await import("./wimpeltal.js");
        const ring = document.querySelector("#minimap i.advice");
        mapBlink(.25,.75,true);
        const alarm = document.querySelector("#minimap i.alarm");
        if (!ring.isConnected || !alarm || getComputedStyle(alarm).zIndex !== "1") return false;
        mapAdvice(.5,.5,true);
        if (!ring.isConnected || ring.style.left !== "50%" || ring.style.top !== "50%") return false;
        mapAdvice(-1,-1,false);
        return !ring.isConnected && alarm.isConnected;
    }""")
    pulse(.25,.75,count=5,alarm=True)
    page.evaluate("async () => (await import('./wimpeltal.js')).mapBlink(-1,-1,false)")

    # Opening the message should replace an arrival pulse still in progress.
    page.evaluate("""async () => {
        const {mapBlink} = await import("./wimpeltal.js");
        mapBlink(.5,.5,false);
    }""")
    pulse(count=5)
    mail.tap()
    pulse()
    rings.wait_for(state="detached", timeout=2500)
    q("#letter p").click(timeout=1500)
    pulse()
    mail.tap()
    pulse(alarm=True)
    page.screenshot(path=folder / f"{name}-festival.png")
    rings.wait_for(state="detached", timeout=2500)
    page.emulate_media(reduced_motion="reduce")
    mail.tap()
    pulse(38.5/64, 35/64)
    rings.wait_for(state="detached", timeout=2500)
    q("#letter button").tap()
    assert not rings.count()
    mail.tap()
    q("#letter").wait_for()
    assert not rings.count()
    guard.check(name)
    page.close()
    print(name, "minimap and message pulses OK", flush=True)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], default=("chrome", "firefox")):
            with harness.browser(pw, name) as browser:
                check(browser, url, Path(sys.argv[2]), name)
                check(browser, url, Path(sys.argv[2]), name, important=True)
