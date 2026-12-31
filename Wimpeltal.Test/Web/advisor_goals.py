"""Jost points to the actual campaign goals, once and only if still needed.

    python -X utf8 advisor_goals.py <web folder> <screenshots> [chrome firefox]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness
from advisor import advance, advisor_action, found_castle, mission, prepare, quit_game, reachable, settings, snapshot


def check(browser, url, out):
    out.mkdir(exist_ok=True, parents=True)
    page = browser.new_page(viewport=dict(width=390, height=844), locale="de-CH", has_touch=True)
    page.set_default_timeout(12000)
    guard = harness.Guard(page)
    q = page.locator
    stats = q("[data-hud=stats]")
    report = q("[data-action=ShowPlayerStatistics]")
    card = q("#advisor[data-key=missionGoals]")
    pending = "DotNet.invokeMethod('Wimpeltal.Web','MissionReminder',false)"

    def arrow(button):
        reachable(button)
        assert button.evaluate("""e => e.matches('.lesson-target.jost-target') &&
            getComputedStyle(e,'::before').backgroundImage.includes('svg')""")
        assert q(".jost-target").count() == 1

    def open_report():
        report.tap()
        q("[data-hub=report] .realm-objective").first.wait_for()
        assert not page.evaluate(pending)
        assert card.is_hidden() and q(".jost-target").count() == 0
        q("[data-hub=report] .menu-back").tap()
        q("[data-hub=statistics] .hub-close").tap()
        q("#game-menus").wait_for(state="hidden")

    try:
        page.add_init_script("localStorage.setItem('wimpeltal.graphics','low')")
        prepare(page, url, out, ())
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length", timeout=120000)
        for level in range(1, 7):
            mission(page, level)
            found_castle(page)
            assert bool(page.evaluate(pending)) == (level <= 5)
            if level in (2, 3):
                if level == 3:
                    settings(page, True, False)
                stats.tap()
                open_report()
                if level == 3:
                    settings(page, False, True)
            advance(page, 305)
            if level in (1, 4, 5):
                card.wait_for()
                assert "Lagebericht" in card.inner_text() and not page.evaluate(pending)
                reachable(card.locator("[data-advisor=close]"))
                arrow(stats)
                if level == 1:
                    for width, height in ((320, 568), (568, 320), (768, 1024), (1280, 800), (390, 844)):
                        snapshot(page, out, "goal", width, height)
                        reachable(card.locator("[data-advisor=close]"))
                        arrow(stats)
                    stats.tap()
                    q("[data-action=ShowPlayerStatistics].jost-target").wait_for()
                    for width, height in ((320, 568), (568, 320), (1280, 800), (390, 844)):
                        page.set_viewport_size(dict(width=width, height=height))
                        page.wait_for_timeout(350)
                        arrow(report)
                        page.screenshot(path=out / f"report-{width}.png")
                    open_report()
                    page.keyboard.press("4")
                    report.wait_for()
                    assert q(".jost-target").count() == 0
                    q("[data-hub=statistics] .hub-close").tap()
                elif level == 4:
                    card.locator("[data-advisor=close]").tap()
                else:
                    advance(page, 50)
                assert card.is_hidden() and q(".jost-target").count() == 0
                advance(page, 305)
            assert card.is_hidden(), level
            guard.check(f"mission {level}")
            quit_game(page)
        print(out.name, "mission goals OK")
    except Exception:
        page.screenshot(path=out / "failure.png")
        print(out.name, guard.problems(), page.evaluate("voices"), flush=True)
        raise
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            with harness.browser(pw, name) as browser:
                check(browser, url, Path(sys.argv[2]) / name)
