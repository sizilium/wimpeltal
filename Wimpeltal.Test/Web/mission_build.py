"""Build the guild bakery named in the five-minute campaign letter by touch.

    Set WIMPELTAL_LESSON_DIR for NewPrinciplesArriveByLetterAfterFiveMinutes.
    python -X utf8 mission_build.py <web folder> <lesson saves> <screenshots> [chrome firefox]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness
from advisor import prepare


def check(browser, url, saves, out):
    out.mkdir(exist_ok=True, parents=True)
    page = browser.new_page(viewport=dict(width=960, height=640), locale="de-CH", has_touch=True)
    page.set_default_timeout(12000)
    guard = harness.Guard(page)
    q = page.locator
    try:
        prepare(page, url, saves, ("Lesson3",))
        q("[data-menu=load]").tap()
        q('[data-hub=load] button[data-slot="Lesson3"]').tap(timeout=90000)
        letter = q("#letter.mission-lesson")
        letter.wait_for(timeout=90000)
        assert "Zunftbäckerei" in letter.inner_text() and "Wohnhaus" in letter.inner_text()
        page.screenshot(path=out / "lesson.png")
        letter.locator("button").tap()
        if q("[data-hud=sites]").get_attribute("aria-pressed") != "true":
            q("[data-hud=sites]").tap()
        q("[data-hud=sites][aria-pressed=true]").wait_for()
        point = page.evaluate("""() => {
            const large = (x,y) => DotNet.invokeMethod("Wimpeltal.Web","TooltipKey",x,y)==="BuildLarge";
            for (let r=40;r<235;r+=8) for (let a=0;a<6.28;a+=.12) {
                const x=480+Math.round(r*Math.cos(a)), y=320+Math.round(r*Math.sin(a));
                if (large(x,y) && large(x-4,y) && large(x+4,y) && large(x,y-4) && large(x,y+4)) return [x,y];
            }
        }""")
        assert point
        page.touchscreen.tap(*point)
        page.wait_for_timeout(400)
        if not q(".construction").is_visible():
            q("[data-hud=build]").tap()
        q('.build-tabs button[data-choices~="Baker"]').tap()
        bakery = q('.build-grid button[data-build="Baker"]')
        assert bakery.inner_text() == "Zunftbäckerei"
        assert bakery.get_attribute("data-action") == "Build:Baker"
        page.set_viewport_size(dict(width=320, height=568))
        bakery.scroll_into_view_if_needed()
        page.screenshot(path=out / "construction.png")
        assert bakery.evaluate("b=>b.scrollWidth <= b.clientWidth + 1")
        page.set_viewport_size(dict(width=960, height=640))
        bakery.tap()
        q("#game-menus").wait_for(state="hidden")
        page.touchscreen.tap(*point)
        heading = q("[data-hub=workplace] h2")
        heading.wait_for()
        assert heading.inner_text() == "Zunftbäckerei"
        page.screenshot(path=out / "workplace.png")
        guard.check(out.name)
        print(out.name, "guild bakery OK")
    except Exception:
        page.screenshot(path=out / "failure.png")
        print(out.name, guard.problems(), flush=True)
        raise
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                check(browser, url, Path(sys.argv[2]), Path(sys.argv[3]) / name)
