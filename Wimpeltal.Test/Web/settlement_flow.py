"""Combined settlement hub, five menu items and keyboard return paths.

    py -X utf8 settlement_flow.py <web package> <screenshots> chrome firefox
"""
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness


def check(browser, url, name, out):
    page = browser.new_page(viewport={"width": 1280, "height": 800}, locale="de-CH", has_touch=name == "chrome")
    page.set_default_timeout(20000)
    guard = harness.Guard(page)
    q = page.locator
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=120000)
    q("[data-menu=new]").click()
    q("#touch-start").click()
    q("#production-guide footer > button").click(timeout=90000)
    q("[data-hud=stats]").wait_for()
    assert q("[data-hud=settlement]").count() == 0
    assert q("[data-hud=stats]").get_attribute("aria-label") == "Siedlung"
    hub = q("[data-hub=statistics]:visible")
    q("#game").press("5")
    q("[data-hub=knights]:visible").wait_for()
    page.keyboard.press("Escape")
    q("[data-hub=knights]").wait_for(state="hidden")
    for key in ("4",):
        q("#game").press(key)
        hub.wait_for()
        assert hub.locator("h2").inner_text() == "Siedlung"
        assert hub.locator(".hub-cards button:visible").count() == 6
        assert not q("[data-action=ShowResourceStats],[data-action=ShowFoodProductionCycle],[data-hub=food]").count()
        page.keyboard.press("Escape")
        hub.wait_for(state="hidden")

    q("[data-hud=stats]").click()
    hub.wait_for()
    cards = hub.locator("h3 + .hub-cards button")
    assert cards.all_inner_texts() == ["Siedler", "Lagebericht", "Chronik"]
    assert cards.evaluate_all("b=>b.every(x=>x.offsetTop===b[0].offsetTop && Math.abs(x.offsetWidth-b[0].offsetWidth)<=1)")
    hub.screenshot(path=out / f"{name}-settlement.png")
    actions = [("ShowFoodDistribution", "rations"), ("ShowTransportPriorities", "transport"),
               ("ShowSettlerStats", "people"),
               ("ShowPlayerStatistics", "report")]
    for action, menu in actions:
        button = hub.locator(f"[data-action={action}]")
        button.click()
        panel = q(f"[data-hub={menu}]:visible")
        panel.wait_for()
        if menu == "report":
            # Only the course over time. Strength and morale are compared in the military menu.
            assert not panel.locator(".report-army, .report-note").count()
            rival = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles').rivals[0]")
            panel.locator(".report-teams button").nth(rival["slot"]).click()
            assert panel.locator(".realm-profile h3").inner_text().strip() == rival["name"]
            panel.locator(".menu-back").click()
            assert panel.locator(".report-chart").is_visible()
        if menu in ("rations", "transport"):
            assert panel.locator("#distribution-hint").is_hidden()
            help_button = panel.locator(".info-mark")
            help_button.click()
            assert q("#game-hint:visible").inner_text() == help_button.get_attribute("data-tip")
        panel.locator(".menu-back").click()
        page.wait_for_function("key=>document.activeElement?.dataset.action === key", arg=action)
    hub.locator("[data-endgame=chronicle]").click()
    q("[data-hub=chronicle] .menu-back").click()
    hub.locator("[data-endgame=chronicle]:focus").wait_for()
    page.set_viewport_size({"width": 390, "height": 844})
    hub.screenshot(path=out / f"{name}-settlement-phone.png")
    hub.locator(".hub-close").click()
    q("#game-menus").wait_for(state="hidden")
    page.set_viewport_size({"width": 1280, "height": 800})
    q("[data-hud=military]").click()
    panel = q("[data-hub=knights]:visible")
    assert panel.locator("[data-page]").first.get_attribute("data-page") == "recruit"
    assert panel.locator("[data-page=recruit]").get_attribute("aria-pressed") == "true"
    assert panel.locator(".kit-knight b").text_content() == panel.locator(".army-ranks b").first.text_content()
    bounds = panel.bounding_box()
    panel.locator("[data-page=troops]").click()
    assert panel.bounding_box() == bounds
    room = panel.locator(".army-room")
    assert room.get_attribute("aria-label") == "Belegte Plätze"
    assert room.inner_text().strip() == room.locator("b").inner_text()
    assert panel.locator(".army-stats").evaluate("""stats => {
        const [size, morale, gold, beer, room] = [...stats.children].map(c => c.getBoundingClientRect());
        const aligned = (a,b) => Math.abs(a-b) < .5;
        return room.top > gold.bottom && room.top > beer.bottom &&
            aligned(room.left, Math.min(gold.left, beer.left)) && aligned(room.right, Math.max(gold.right, beer.right)) &&
            [size, morale].every(r => aligned(r.top, gold.top) && aligned(r.bottom, room.bottom));
    }""")
    rows = panel.locator(".army-compare tbody tr")
    rows.first.wait_for()
    assert rows.count() == panel.evaluate("() => DotNet.invokeMethod('Wimpeltal.Web','RealmReportValues').names.length")
    for text in rows.locator("td:nth-child(2)").all_inner_texts():
        assert text.strip().isdigit(), text
    assert "%" not in panel.inner_text()
    assert rows.locator("td:last-child .gauge-needle").count() == rows.count()
    assert panel.locator(".army-morale .gauge-needle").count() == 1
    panel.screenshot(path=out / f"{name}-military.png")
    rivals = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')")
    assert rows.locator("button.army-face").count() == len(rivals["rivals"]) > 0
    assert not rows.locator(f'button[data-realm="{rivals["self"]["slot"]}"]').count()
    for rival in rivals["rivals"]:
        face = rows.locator(f'button[data-realm="{rival["slot"]}"]')
        face.press("Enter")
        profile = panel.locator(".realm-profile")
        assert profile.locator("h3").inner_text().strip() == rival["name"]
        assert profile.locator(".realm-meter").count() == (3 if rival["human"] else 5)
        panel.locator(".menu-back").click()
        assert face.evaluate("b=>b===document.activeElement")
    if name == "chrome":
        for width, height in [(390, 844), (568, 320)]:
            page.set_viewport_size(dict(width=width, height=height))
            face.scroll_into_view_if_needed()
            troops = panel.locator('[data-sheet=troops]')
            before = troops.evaluate("s=>s.scrollTop")
            face.locator("canvas").tap()
            profile.wait_for()
            assert profile.evaluate("p=>p.scrollWidth<=p.clientWidth+1")
            panel.screenshot(path=out / f"{name}-rival-{width}.png")
            panel.locator(".menu-back").tap()
            after = troops.evaluate("s=>s.inert ? -1 : s.scrollTop")
            assert after >= 0 and abs(after - before) < 2, (width, before, after)
            assert face.evaluate("b=>b===document.activeElement")
        page.set_viewport_size(dict(width=1280, height=800))
    # Recruiting by hand while the automatic is off.
    panel.locator("[data-page=recruit]").click()
    assert panel.bounding_box() == bounds
    # Free play has knight recruitment even before the first bowyer.
    assert panel.locator(".bow-recruitment").is_hidden()
    assert panel.locator(".knight-recruitment").is_visible()
    pace = page.locator(".recruit-pace:visible")
    assert pace.input_value() == "1" and pace.get_attribute("aria-valuetext") == "Wenig"
    pace.press("Home")
    assert page.locator(".recruit-steps .on").count() == 1 and pace.input_value() == "0"
    page.locator("[data-recruit='3']").wait_for()
    pace.press("End")
    panel.screenshot(path=out / f"{name}-recruit.png")
    panel.locator("[data-page=guard]").click()
    assert panel.bounding_box() == bounds
    info = panel.locator(".swap-heading .info-mark")
    assert info.get_attribute("data-tip") not in panel.inner_text()
    info.click()
    q("#game-hint").wait_for()
    assert q("#game-hint").inner_text() == info.get_attribute("data-tip")
    # Every zone changes its knights on its own.
    swaps = page.locator(".knight-swap:visible button")
    assert swaps.count() == 3
    swaps.first.click()
    page.locator(".knight-swap button:disabled").first.wait_for()
    assert page.locator(".knight-swap button:disabled").count() == 1
    panel.locator(".hub-close").click()
    guard.check(name)
    page.close()
    print(name, "single hub, two shortcuts, five return paths passed", flush=True)


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], default=("chrome", "firefox")):
            with harness.browser(pw, name) as browser:
                check(browser, url, name, out)
