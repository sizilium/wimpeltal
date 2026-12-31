"""Read a real AI letter and inspect the author in the running game.

python -X utf8 Wimpeltal.Test/Web/letter_profile.py <package> <screenshots> chrome
"""
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness


def check(browser, url, out, name):
    page = browser.new_page(has_touch=True, viewport=dict(width=390, height=844), locale="de-CH")
    page.add_init_script("""localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.settings.messages", JSON.stringify({value:3,rev:1}));""")
    q = page.locator
    guard = harness.Guard(page)

    def call(method, *args):
        return page.evaluate("args => DotNet.invokeMethod('Wimpeltal.Web', ...args)", [method, *args])

    try:
        page.goto(url + "?lang=de", wait_until="domcontentloaded")
        q("[data-menu=new]").tap(timeout=120000)
        q("#touch-start").wait_for()
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0", timeout=90000)
        # The viewer sits between two other seats. The sender's slot
        # (two) differs from his index in the list of rivals (one).
        assert call("MultiplayerStartPlayers", 1, "8667715887436237", 2, 1, 3, [20]*3, [28], 55)
        for seat, site in enumerate(call("MultiplayerDigest")["sites"]):
            assert call("MultiplayerStep", seat, f"[1,{site}]")
        for ticks in (5000, 5000, 5000, 5000, 2600):
            assert call("MultiplayerStep", -1, str(ticks))
        sender = next(r for r in call("RivalProfiles")["rivals"] if not r["human"])
        print(name, sender["name"], sender["slot"], flush=True)
        mail = q("[data-hud=messages]")
        face = q("#letter button.letter-winner")
        for _ in range(12):
            mail.tap(timeout=6000)
            if face.is_visible():
                break
        assert face.get_attribute("aria-label",timeout=3000) == sender["name"]
        assert face.get_attribute("aria-haspopup") == "dialog"
        letter = q("#letter")
        text = letter.inner_text()
        panel = q("dialog.letter-profile[open]")
        for width,height in ((320,568),(568,320),(1024,700)):
            page.set_viewport_size(dict(width=width,height=height))
            box = face.bounding_box()
            assert min(box["width"],box["height"])>=44, box
            assert letter.evaluate("e=>e.scrollWidth<=e.clientWidth+1")
            page.screenshot(path=out/f"{name}-{width}-letter.png")
            if width == 1024:
                face.click()
            else:
                face.tap()
            panel.wait_for(timeout=3000)
            assert panel.locator(".realm-profile h3").inner_text() == sender["name"]
            assert panel.locator(".realm-meter").count()==5
            assert panel.locator(".realm-profile").evaluate("e=>e.scrollWidth<=e.clientWidth+1")
            assert letter.evaluate("e=>e.getAnimations()[0].playState==='paused'")
            page.screenshot(path=out/f"{name}-{width}-profile.png")
            if width==320:
                panel.locator(".menu-back").tap()
            elif width==568:
                panel.locator(".realm-profile").evaluate("e=>e.scrollTop=e.scrollHeight")
                panel.locator(".hub-close").tap()
            else:
                page.keyboard.press("Escape")
            panel.wait_for(state="detached",timeout=3000)
            assert letter.inner_text()==text and letter.is_visible()
        face.press("Enter")
        panel.wait_for(timeout=3000)
        page.keyboard.press("Tab")
        panel.wait_for(state="detached",timeout=3000)
        assert letter.is_visible()
        letter.locator("button:last-child").tap()
        letter.wait_for(state="hidden",timeout=3000)
        guard.check(name)
        print(name,"sender, profile, back, close, Escape, Tab ok",flush=True)
    except Exception:
        print(guard.problems(),flush=True)
        page.screenshot(path=out/f"{name}-error.png")
        raise
    finally:
        page.close()


if __name__ == "__main__":
    path = Path(sys.argv[2])
    path.mkdir(parents=True,exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:],default=("chrome",)):
            with harness.browser(pw,name) as browser:
                check(browser,url,path,name)
