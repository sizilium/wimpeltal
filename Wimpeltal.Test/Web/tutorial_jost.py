"""Play the introduction by touch. Observe actual Web Audio playback, including completion.

    py -E -X utf8 tutorial_jost.py <package> <screenshots> [chrome firefox]
"""
import sys
from pathlib import Path
from urllib.parse import urlsplit

from playwright.sync_api import sync_playwright
import harness
from advisor import OBSERVE, quit_game, settings


def target(page, keys, radius=0):
    # As in mobile_smoke, require the centre and the neighbouring points to
    # resolve to the same build command in the live settlement.
    point = page.evaluate("""([keys,start]) => {
        const scale = Math.max(innerWidth/960, innerHeight/640);
        for(let r=start;r<200;r+=8) for(let a=0;a<6.28;a+=.17) {
            const x=Math.round(480+r*Math.cos(a)), y=Math.round(320+r*Math.sin(a));
            const px=Math.round(innerWidth/2+(x-480)*scale), py=Math.round(innerHeight/2+(y-320)*scale);
            if (px<25 || px>innerWidth-25 || py<85 || py>innerHeight-130) continue;
            const at=(dx,dy)=>DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',x+dx,y+dy);
            const key=at(0,0);
            if (keys.includes(key) && [at(-3,0),at(3,0),at(0,-3),at(0,3)].every(k=>k===key)) return [px,py];
        }
    }""", [keys, radius])
    assert point, keys
    return point


def play(page, out):
    q = page.locator
    guide = q("#tutorial-guide")
    header = guide.locator("button")
    build = q("[data-hud=build]")
    sites = q("[data-hud=sites]")

    def heard(key):
        page.wait_for_function("key=>voices.some(v=>v.file===key)", arg=key)

    def shot(name):
        page.screenshot(path=out / (name + ".png"), scale="css")

    heard("welcome")
    assert "Wähle einen Burgplatz" in guide.inner_text()
    assert header.inner_text().startswith("1/5")
    assert header.bounding_box()["height"] >= 44
    guide.locator("img").tap()
    assert q("#guide-body").is_hidden()
    header.tap()
    q("[data-hud=fast]").tap()
    q("[data-hud=fast][aria-pressed=true]").wait_for()
    page.touchscreen.tap(*target(page, ["BuildCastle"]))
    q("[data-action-code=BuildCastle].lesson-target").wait_for()
    for w, h in ((320, 568), (568, 320), (744, 1133), (1180, 820), (390, 844)):
        page.set_viewport_size(dict(width=w, height=h))
        page.wait_for_timeout(300)
        shot(f"castle-{w}")
        assert guide.evaluate("""g => {
            const box = g.getBoundingClientRect();
            const bars = document.querySelector('#founding-deposits').getBoundingClientRect();
            return g.scrollWidth<=g.clientWidth+1 && !g.contains(document.elementFromPoint(innerWidth/2,innerHeight/2))
                && (!bars.width || bars.top>=box.bottom || bars.left>=box.right);
        }"""), (w, h)
    heard("tutorial/castle")
    q("[data-hud=play][aria-pressed=true]").wait_for(timeout=5000)
    ring = q("#minimap i.tutorial")
    ring.wait_for(state="attached")
    assert ring.evaluate("el=>getComputedStyle(el).animationIterationCount==='infinite'")
    assert page.evaluate("localStorage.getItem('wimpeltal.jost.welcome')") == "1"
    if build.get_attribute("data-action-code") != "BuildCastle":
        page.touchscreen.tap(*target(page, ["BuildCastle"]))
        q("[data-action-code=BuildCastle].lesson-target").wait_for()
    build.tap()
    q("#tutorial-guide[data-job=Lumberjack]").wait_for()
    ring.wait_for(state="detached")
    flag = target(page, ["Flag"])
    for job, radius, sizes in (
        ("Lumberjack", 70, ["BuildSmall"]),
        ("Sawmill", 92, ["BuildLarge"]),
        ("Stonecutter", 92, ["BuildSmall", "BuildLarge"]),
        ("Hut", 115, ["BuildSmall", "BuildLarge"]),
    ):
        heard("tutorial/" + job.lower())
        assert guide.get_attribute("data-job") == job
        if sites.get_attribute("aria-pressed") != "true":
            sites.tap()
            q("[data-hud=sites][aria-pressed=true]").wait_for()
        page.touchscreen.tap(*target(page, sizes, radius))
        page.wait_for_timeout(650)
        if not q("[data-hub=construction]").is_visible():
            build.tap()
        q("[data-hub=construction] .lesson-target:visible").first.wait_for()
        if job == "Sawmill":
            # Force a tab hint even if the large site opens on Production.
            q(".build-tabs [data-choices~=TrainingArena]").tap()
            tab = q(".build-tabs .lesson-target[data-choices~=Sawmill]")
            tab.wait_for()
            shot("build-tab")
            assert tab.evaluate("""button => {
                const range = document.createRange();
                range.selectNodeContents(button);
                const label = range.getBoundingClientRect(), box = button.getBoundingClientRect();
                const arrow = getComputedStyle(button, '::before');
                const top = box.top + button.clientTop + parseFloat(arrow.top);
                const centre = box.left + button.clientLeft + parseFloat(arrow.left) +
                    parseFloat(arrow.marginLeft) + parseFloat(arrow.width) / 2;
                return Math.abs(centre - label.left - label.width / 2) < 1 &&
                    top + parseFloat(arrow.height) < label.top &&
                    top - 5 > document.querySelector('#build-title').getBoundingClientRect().bottom;
            }""")
        if not q(f"[data-build={job}]:visible").count():
            q(".build-tabs .lesson-target").tap()
        q(f"[data-build={job}].lesson-target").tap()
        q("[data-action-code=BuildRoad].lesson-target").wait_for()
        if job == "Lumberjack":
            heard("tutorial/road")
            shot("road")
        build.tap()
        q("[data-action-code=BuildRoadStarred]").wait_for()
        page.touchscreen.tap(*flag)
    q("#chain-tip img").wait_for()
    heard("tutorial/chains")
    assert q("[data-chain=Sawmill][aria-pressed=true]").is_visible() and guide.is_hidden()
    shot("chains")
    assert "Holzfäller" in q("#chain-tip").inner_text()
    assert not page.evaluate("voices.some(v=>v.file==='tutorial/outlook')")
    q("[data-chain=Sawmill]").tap()
    assert not q("[data-chain].quiet, [data-chain][aria-pressed=true]").count()
    assert q("#chain-tip").inner_text() == (
        "Aus Korn wird Brot für die Bergleute. Aus ihrem Erz wird später Stahl für deine Schmiede.")
    heard("tutorial/outlook")
    assert page.evaluate("voices.find(v=>v.file==='tutorial/chains').ended")
    page.set_viewport_size(dict(width=320, height=568))
    page.wait_for_timeout(300)
    assert q("#guide-heading").evaluate("n=>n.clientHeight<=parseFloat(getComputedStyle(n).lineHeight)+1")
    shot("outlook")
    page.set_viewport_size(dict(width=390, height=844))
    # Selecting another branch and resetting the zoom must not play it twice.
    q("[data-chain=Farm]").tap()
    q("#production-guide nav button").nth(1).tap()
    assert not q("[data-chain].quiet").count()
    page.wait_for_function("voices.every(v=>v.ended)")
    page.wait_for_timeout(500)
    q("#production-guide footer>button").tap()
    guide.wait_for()
    assert header.inner_text().startswith("5/5")
    heard("tutorial/farewell")
    shot("done")
    page.wait_for_function("voices.every(v=>v.ended)")
    voices = page.evaluate("voices")
    assert [v["file"] for v in voices] == ["welcome"] + [
        "tutorial/" + key for key in ("castle", "lumberjack", "road", "sawmill", "stonecutter", "hut", "chains", "outlook", "farewell")]
    assert all(v["elapsed"] >= v["duration"] - .1 for v in voices), voices
    assert not q("#advisor:visible").count()
    print(out.name, "Touch, all roads, ten full voice lines including the network overview and farewell", flush=True)

    def preference():
        return page.evaluate("localStorage.getItem('wimpeltal.settings.advisor')")

    # Tutorial and free play both default to on, without writing an explicit choice.
    assert preference() is None
    quit_game(page)
    for expected in (2, 3):
        q("[data-menu=tutorial]").tap()
        guide.locator("img").wait_for()
        page.wait_for_function("n=>voices.filter(v=>v.file==='tutorial/castle').length===n", arg=expected)
        assert page.evaluate("voices.filter(v=>v.file==='welcome').length") == 1
        quit_game(page)
        assert not guide.locator("img").count()
    q("[data-menu=new]").tap()
    q("#touch-start:enabled").tap()
    q("[data-hud=game]").wait_for()
    settings(page, True)
    assert guide.is_hidden() and preference() is None
    print(out.name, "Two restarts, one welcome and unchanged free-play default", flush=True)


def check(browser, url, out, locale, disabled=False):
    page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale=locale)
    page.set_default_timeout(16000)
    guard = harness.Guard(page)
    assets = []
    page.on("request", lambda r: assets.append(urlsplit(r.url).path) if "/advisor" in r.url else None)
    page.add_init_script(OBSERVE.replace("([^/?]+)", "([^?]+)"))
    page.add_init_script("localStorage.setItem('wimpeltal.settings.lastMission','{\"value\":12,\"rev\":0}')")
    if disabled:
        page.add_init_script("localStorage.setItem('wimpeltal.settings.advisor','{\"value\":false,\"rev\":0}')")
    try:
        if not disabled and locale == "de-CH":
            # An undecodable response is not a heard line. Only the current goal may retry.
            page.route("**/tutorial/castle.mp3", lambda r: r.fulfill(body=b"broken", content_type="audio/mpeg"), times=1)
        page.goto(url, wait_until="domcontentloaded")
        page.locator("#front-menu [data-menu=tutorial]").tap(timeout=90000)
        page.locator("#tutorial-guide[data-job=Castle]").wait_for(timeout=90000)
        if disabled or locale == "tr-TR":
            page.touchscreen.tap(*target(page, ["BuildCastle"]))
            page.locator("[data-action-code=BuildCastle].lesson-target").wait_for()
            assert not page.locator("#tutorial-guide img").count()
            assert not [a for a in assets if not a.endswith((".js", ".css"))], assets
            print(out.name, locale, "without Jost", flush=True)
            if disabled:
                q = page.locator
                for enabled in (True, False, True, False):
                    q("[data-hud=game]").tap()
                    q("[data-action=ShowOptions]").tap()
                    toggle = q("#advisor-enabled")
                    assert toggle.is_checked() != enabled
                    toggle.tap()
                    q(".game-options .hub-close").tap()
                    q("#tutorial-guide").wait_for()
                    assert q("#tutorial-guide img").count() == int(enabled)
                quit_game(page)
                q("[data-menu=tutorial]").tap()
                q("#tutorial-guide").wait_for()
                assert not q("#tutorial-guide img").count()
                print(out.name, "Explicit off preserved across restart", flush=True)
        else:
            play(page, out)
            assert sum(a.endswith("/tutorial/castle.mp3") for a in assets) == 4, assets
        guard.check(out.name)
    except Exception:
        page.screenshot(path=out / "failure.png")
        print(out.name, guard.problems(), page.evaluate("voices"), assets, flush=True)
        raise
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            out = Path(sys.argv[2]) / name
            out.mkdir(parents=True, exist_ok=True)
            with harness.browser(pw, name) as browser:
                check(browser, url, out, "de-CH")
                check(browser, url, out, "de-CH", disabled=True)
                check(browser, url, out, "tr-TR")
