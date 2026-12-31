"""Player marks (item 9): every player has a fixed shape besides the colour.

Realm report (and through report.js the result page): every legend button
carries one mark, every player a different one, the human (blue, slot 0) the
circle; the cursor marker on the chart repeats it; lines of slots 1-4 are
dashed; the legend's accessible name says colour and shape. Screenshots at
1x and 2x for a look at the sharpness.
Since 2.3.77 (I1) also: the new-game setup (opponent tabs and the selected
opponent), the report's opponent profiles and the Chronicle lines carry the same
fixed mark next to the colour. The result table uses the same helper
(result.js); result_flow.py reaches it.

    py -X utf8 player_marks.py <url|package folder> <screenshot folder> [chrome|firefox]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness

if len(sys.argv) < 3:
    harness.fail_usage("player_marks.py <url|package folder> <screenshot folder> [chrome|firefox]")
target, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"), reason="Chrome and Firefox")


def run(browser, name, url, scale, lang):
    context = browser.new_context(viewport={"width": 1100, "height": 800}, device_scale_factor=scale, locale=lang)
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    q = page.locator
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    q("[data-menu=new]").click()
    setup_marks = q("#touch-setup nav button[aria-pressed] .player-mark").evaluate_all(
        "m => m.map(x => x.dataset.mark)")
    assert setup_marks and setup_marks[0] == "circle" and len(set(setup_marks)) == len(setup_marks), setup_marks
    labels = q("#touch-setup nav button[aria-pressed]").evaluate_all("b => b.map(x => x.getAttribute('aria-label'))")
    assert {"en-GB": "circle", "de-CH": "Kreis", "fr-FR": "cercle"}[lang] in labels[0], labels
    if len(setup_marks) > 1:
        q("#touch-setup nav button[aria-pressed]").nth(1).click()
        chosen = q("#touch-setup header strong .player-mark").evaluate_all("m => m.map(x => x.dataset.mark)")
        assert chosen == [setup_marks[1]], (chosen, setup_marks)
    q("#touch-start").click()
    q("[data-hud=stats]").wait_for()
    page.wait_for_timeout(1500)
    q("[data-hud=stats]").click()
    q("[data-action=ShowPlayerStatistics]").click()
    report = q("[data-hub=report]:visible")
    chart = report.locator(".report-chart")
    chart.locator(".report-teams button").first.wait_for()
    teams = chart.locator(".report-teams button").evaluate_all("""buttons => buttons.map(b => ({
        marks: [...b.querySelectorAll('.player-mark')].map(m => m.dataset.mark),
        team: getComputedStyle(b).getPropertyValue('--team'),
        text: b.querySelector('span').textContent}))""")
    assert len(teams) >= 2, teams
    assert all(len(t["marks"]) == 1 for t in teams), teams
    shapes = [t["marks"][0] for t in teams]
    assert len(set(shapes)) == len(shapes), shapes
    blue = [t for t in teams if t["team"].replace(" ", "") == "rgb(0,227,227)"]
    assert blue and blue[0]["marks"] == ["circle"], teams
    words = {"en-GB": "circle", "de-CH": "Kreis", "fr-FR": "cercle"}[lang]
    assert words in blue[0]["text"], blue
    cursor = chart.locator(".report-cursor i .player-mark").evaluate_all("m => m.map(x => x.dataset.mark)")
    assert cursor == shapes, (cursor, shapes)
    dashes = chart.locator("svg path").evaluate_all("p => p.map(x => x.getAttribute('stroke-dasharray') || '')")
    assert len(dashes) == len(shapes) and len(set(dashes)) == len(dashes), dashes
    box = chart.bounding_box()
    page.screenshot(path=out / f"{name}-marks-{lang}-{scale}x.png", clip={"x": box["x"], "y": box["y"],
                    "width": box["width"], "height": box["height"]})
    assert shapes[0] == "circle" and report.locator(".realm-tabs").is_hidden()
    for index, shape in enumerate(shapes[1:], 1):
        team = chart.locator(".report-teams button").nth(index)
        team.click()
        profile = report.locator(".realm-profile:visible")
        profile.wait_for()
        marks = profile.locator(".player-mark[role=img][aria-label]").evaluate_all("m => m.map(x => x.dataset.mark)")
        assert marks == [shape], (index, marks, shape)
        report.locator(".menu-back").click()
        team.wait_for()
        assert team.evaluate("button => button === document.activeElement")
    report.locator(".menu-back").click()
    q("[data-hub=statistics] [data-endgame=chronicle]").click()
    chronicle = q("[data-hub=chronicle]:visible")
    chronicle.locator(".chronicle li").first.wait_for()
    rows = chronicle.locator(".chronicle li[style*='--team']")
    found = rows.evaluate_all("""rows => rows.map(r =>
        [...r.querySelectorAll('.player-mark[role=img][aria-label]')].map(m => m.dataset.mark))""")
    assert all(len(m) == 1 and m[0] in shapes for m in found), found
    chronicle.locator(".menu-back").click()
    q("[data-hub=statistics] [data-endgame=chronicle]:focus").wait_for()
    page.keyboard.press("Escape")
    q("#game-menus").wait_for(state="hidden")
    guard.check(f"{name} {scale}x")
    context.close()
    print(name, f"{scale}x", lang, "marks", shapes, "passed", flush=True)


with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            run(browser, name, url, 1, "en-GB")
            run(browser, name, url, 2, "de-CH")
