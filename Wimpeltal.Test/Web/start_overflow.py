"""Item 8: no text runs out of its box in the start, setup and game menus.

Six languages, phone portrait 320x568, 360x640, 390x844 and small landscape
568x320, touch. Checks #touch-start (white-space: nowrap) and every button,
heading and label in #front-menu, #touch-setup and the game menu: the text
must fit its box and the box must stay inside the screen.

    py -X utf8 start_overflow.py <url|package folder> <screenshot folder> [chrome|firefox]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness

if len(sys.argv) < 3:
    harness.fail_usage("start_overflow.py <url|package folder> <screenshot folder> [chrome|firefox]")
target, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"), reason="Chrome and Firefox")
SIZES = ((320, 568), (360, 640), (390, 844), (568, 320))
LANGS = ("de", "en", "fr", "it", "es", "nl")
CUT = """root => [...document.querySelectorAll(root + ' :is(button, h1, h2, label, summary, output, a)')]
    .filter(el => el.getClientRects().length && !el.closest('[hidden]'))
    .map(el => {
        const r = el.getBoundingClientRect();
        const cut = el.scrollWidth > el.clientWidth + 1 && getComputedStyle(el).overflowX !== 'auto';
        const out = r.left < -1 || r.right > innerWidth + 1;
        return cut || out ? (el.id || el.className || el.tagName) + ' "' + el.textContent.trim().slice(0, 30) +
            '" ' + Math.round(el.scrollWidth) + '/' + Math.round(el.clientWidth) + ' x ' + Math.round(r.left) + '..' + Math.round(r.right) : '';
    }).filter(Boolean)"""


def run(browser, name, url):
    problems = []
    context = browser.new_context(viewport={"width": 390, "height": 844}, has_touch=True,
                                  is_mobile=name == "chrome")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    q = page.locator
    base = harness.diagnose(url)
    for lang in LANGS:
        page.set_viewport_size({"width": 390, "height": 844})
        page.goto(base + ("&" if "?" in base else "?") + "lang=" + lang, wait_until="domcontentloaded")
        q("#front-menu").wait_for(timeout=90000)
        assert page.evaluate("document.documentElement.lang") == lang
        for w, h in SIZES:
            page.set_viewport_size({"width": w, "height": h})
            page.wait_for_timeout(120)
            problems += [(lang, w, h, "front", p) for p in page.evaluate(CUT, "#front-menu")]
        q("[data-menu=new]").tap()
        q("#touch-start").wait_for()
        for w, h in SIZES:
            page.set_viewport_size({"width": w, "height": h})
            page.wait_for_timeout(120)
            problems += [(lang, w, h, "setup", p) for p in page.evaluate(CUT, "#touch-setup")]
            start = q("#touch-start").evaluate("b => [b.scrollWidth, b.clientWidth, b.getBoundingClientRect().right]")
            if start[0] > start[1] + 1 or start[2] > w + 1:
                problems.append((lang, w, h, "touch-start", start))
            if lang in ("fr", "nl") and (w, h) in ((320, 568), (568, 320)):
                page.screenshot(path=out / f"{name}-setup-{lang}-{w}x{h}.png")
        page.set_viewport_size({"width": 390, "height": 844})
        q("#touch-start").tap()
        q("[data-hud=game]").wait_for()
        q("[data-hud=game]").tap()
        q("[data-hub=game]").wait_for()
        for w, h in SIZES:
            page.set_viewport_size({"width": w, "height": h})
            page.wait_for_timeout(120)
            problems += [(lang, w, h, "game", p) for p in page.evaluate(CUT, "[data-hub=game]")]
            if lang == "fr" and w == 320:
                page.screenshot(path=out / f"{name}-gamemenu-{lang}-{w}x{h}.png")
        print(name, lang, "checked", flush=True)
    guard.check(name)
    context.close()
    for p in problems:
        print("  ", p)
    assert not problems, f"{len(problems)} problems"
    print(name, "start menus fit in six languages", flush=True)


with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            run(browser, name, url)
