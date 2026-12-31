"""Check patrol, food rations and the six settlement buttons on a phone.

The fortress save
comes from the C# suite (MilitaryPatrolTests.FortressShowsAtMostFourDistinctSentries
with WIMPELTAL_FORTRESS_SAVE); Test-Web.ps1 exports it on demand.

    py -X utf8 phone_actions.py <url|package> <screenshot folder> <chrome|firefox> <Fortress.save>
Set WIMPELTAL_TEST_LANGUAGE (de, en, it, fr, es, nl) for the language; default de.
"""
import base64
import os
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness

if len(sys.argv) != 5:
    harness.fail_usage(__doc__.strip().splitlines()[-2].strip())
url, out, name, fixture = sys.argv[1], Path(sys.argv[2]), sys.argv[3], Path(sys.argv[4])
out.mkdir(parents=True, exist_ok=True)
LANG = os.environ.get("WIMPELTAL_TEST_LANGUAGE", "de")
LOCALES = {"de": "de-CH", "en": "en-GB", "it": "it-IT", "fr": "fr-FR", "es": "es-ES", "nl": "nl-NL"}
if LANG not in LOCALES:
    harness.fail_usage(f"WIMPELTAL_TEST_LANGUAGE={LANG!r}")
[name] = harness.browsers([name], supported=("chrome", "firefox"),
                          reason="phone gestures are not wired for WebKit in this test")


def touch_sized(locator):
    """Every visible button and slider of the dialog is at least 44 CSS px high and wide."""
    return locator.evaluate("""panel => [...panel.querySelectorAll('button, input')]
        .filter(el => el.getClientRects().length && getComputedStyle(el).visibility !== 'hidden')
        .filter(el => {
            const r = el.getBoundingClientRect();
            return el.type === 'range' ? r.height < 44 : (r.width < 44 || r.height < 44);
        }).map(el => (el.dataset.action || el.type || el.tagName) + ' ' +
            Math.round(el.getBoundingClientRect().width) + 'x' + Math.round(el.getBoundingClientRect().height))""")


def run(browser):
    page = browser.new_page(has_touch=True, viewport={"width": 390, "height": 844},
                            device_scale_factor=2, locale=LOCALES[LANG])
    page.set_default_timeout(15000)
    guard = harness.Guard(page)
    q = page.locator
    hud = lambda key: q(f"[data-hud={key}]")
    small = {}

    def snap(label):
        page.wait_for_timeout(250)
        page.screenshot(path=out / f"{name}-{LANG}-{label}.png", scale="css")
        overflow = page.evaluate("""() => [...document.querySelectorAll('.game-menu:not([hidden]), .hub-cards, #game-hud')]
            .filter(n => n.clientWidth > 0 && n.scrollWidth > n.clientWidth + 3).map(n => n.className || n.id)""")
        assert not overflow, (label, overflow)

    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    page.evaluate("""async encoded => {
        const {withSaves} = await import("./storage.js");
        const bytes = Uint8Array.from(atob(encoded), c => c.charCodeAt(0));
        await withSaves("readwrite", store => store.put(bytes, "Fortress.save"));
    }""", base64.b64encode(fixture.read_bytes()).decode())
    harness.reload(page)
    q("#front-menu").wait_for(timeout=90000)
    q("#front-menu [data-menu=load]").tap()
    q('[data-hub=load] button[data-slot="Fortress"]').tap()
    hud("pause").wait_for()
    hud("pause").tap()

    # 1. SendPatrol from the fortress garrison (allowed there, never at the castle).
    hud("map").tap()
    q("#minimap").wait_for()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',38,32)")
    page.wait_for_timeout(350)
    hud("map").tap()
    page.mouse.move(195, 422)
    for _ in range(10):
        page.mouse.wheel(0, -120)
        page.wait_for_timeout(85)
    page.touchscreen.tap(195, 380)
    post = q(".defenders:visible")
    post.wait_for()
    before = post.locator(".roster canvas").count()
    assert before == 8, before
    assert post.locator("#roster-title .guard-occupancy").inner_text() == "8 / 12"
    patrol = post.locator("[data-action=SendPatrol]")
    assert patrol.is_visible(), "fortress with eight knights offers no patrol"
    snap("patrol")
    small["defenders"] = touch_sized(post)
    patrol.tap()
    page.wait_for_timeout(300)
    if post.is_visible():
        post.locator(".hub-close").tap()
    q("#game-menus").wait_for(state="hidden")
    # The core sends the patrol at once; the garrison roster shrinks as they leave.
    hud("play").tap()
    page.wait_for_timeout(2500)
    page.touchscreen.tap(195, 380)
    post.wait_for()
    page.wait_for_function("n => document.querySelectorAll('.defenders:not([hidden]) .roster canvas').length < n",
                           arg=before, timeout=30000)
    after = post.locator(".roster canvas").count()
    assert post.evaluate("""p => p.querySelector('#roster-title .guard-occupancy').textContent ===
        p.querySelectorAll('.roster > span:not(.arena-away)').length + " / 12" """)
    print(name, LANG, "patrol sent: garrison", before, "->", after, flush=True)
    q(".defenders:visible .hub-close").tap()
    q("#game-menus").wait_for(state="hidden")
    hud("pause").tap()

    # 2. Food rations for the four mines: a slider changes the core value.
    hud("stats").tap()
    q("[data-hub=statistics]:visible [data-action=ShowFoodDistribution]").tap()
    rations = q("[data-hub=rations]:visible")
    rations.wait_for()
    sliders = rations.locator("input[type=range]")
    assert sliders.count() == 6, sliders.count()  # four mines, inn, military
    assert rations.locator("#distribution-hint").is_hidden()
    help_button = rations.locator("header .info-mark")
    help_button.tap()
    assert q("#game-hint:visible").inner_text() == help_button.get_attribute("data-tip")
    values = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','rations')")
    assert len(values) == 6 and values[4:] == [100, 40], values
    target = 10 if values[0] > 50 else 90
    sliders.first.fill(str(target))
    page.wait_for_function("v => DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','rations')[0] !== v",
                           arg=values[0])
    sliders.last.fill("70")
    page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','rations')[5] === 70")
    snap("rations")
    small["rations"] = touch_sized(rations)
    for w, h in ((320, 568), (568, 320)):
        page.set_viewport_size({"width": w, "height": h})
        snap(f"rations-{w}")
    page.set_viewport_size({"width": 390, "height": 844})
    rations.locator(".hub-close").tap()
    q("#game-menus").wait_for(state="hidden")

    hud("stats").tap()
    panel = q("[data-hub=statistics]:visible")
    panel.wait_for()
    assert panel.locator(".hub-cards button:visible").count() == 6
    for w, h in ((390, 844), (320, 568), (568, 320)):
        page.set_viewport_size({"width": w, "height": h})
        snap(f"settlement-{w}")
        assert panel.evaluate("p => { const r = p.getBoundingClientRect(); return r.left >= 0 && r.right <= innerWidth + 1 && r.top >= 0; }"), (w, h)
    page.set_viewport_size({"width": 390, "height": 844})
    small["settlement"] = touch_sized(panel)
    panel.locator(".hub-close").tap()
    q("#game-menus").wait_for(state="hidden")
    undersized = {k: v for k, v in small.items() if v}
    print(name, LANG, "touch targets under 44 px:", undersized or "none", flush=True)
    guard.check(name)
    page.close()
    print(name, LANG, "patrol, rations and settlement passed", flush=True)


with harness.package_url(url) as url, sync_playwright() as pw:
    with harness.browser(pw, name) as browser:
        run(browser)
