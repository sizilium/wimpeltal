"""Hold a world sheet in flight while interacting with the real phone UI."""
import sys
from playwright.sync_api import sync_playwright
import harness

with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw, harness.browser(pw, "chrome") as browser:
    page = browser.new_page(viewport={"width":390, "height":844}, is_mobile=True,
                            has_touch=True, locale="de-CH", service_workers="block")
    page.set_default_timeout(60000)
    guard = harness.Guard(page)
    held, requests = [], []
    page.route("**/workers-directions.webp*", lambda route: held.append(route))
    page.on("request", lambda r: requests.append(r.url))
    page.add_init_script("localStorage.setItem('wimpeltal.graphics','low')")
    q = page.locator
    for mode in ("new", "missions", "queued"):
        page.goto(url + "?lang=de", wait_until="domcontentloaded")
        q(".loading-mill").wait_for()
        q("[data-menu=new]").tap()
        duration = page.evaluate("""() => performance.getEntriesByName('wimpeltal-menu')[0].startTime -
            performance.getEntriesByName('wimpeltal-intro')[0].startTime""")
        assert duration >= 5990, duration
        assert "Mittel" in q("#setup-value").text_content()
        assert q(".setup-tribock:not(.setup-ships)").get_attribute("aria-pressed") == "false"
        q("#setup-more").tap()
        q(".setup-victory button").last.tap()
        q("#setup-close").tap()
        q("[data-menu=missions]" if mode == "missions" else "[data-menu=new]").tap()
        q("#setup-more").tap()
        if mode != "missions":
            assert q(".setup-rivers [aria-pressed=true]").get_attribute("aria-label") == "Wenige"
            assert q(".setup-victory [aria-pressed=true]").get_attribute("aria-label") == "Hauptburg vernichten"
            q(".setup-victory button").last.tap()
            q(".setup-rivers button").last.tap()
            assert q(".setup-tribock:not(.setup-ships)").get_attribute("aria-pressed") == "false"
            q(".setup-tribock:not(.setup-ships)").tap()
            assert q(".setup-tribock:not(.setup-ships)").get_attribute("aria-pressed") == "true"
            q(".player-settings nav button").nth(1).tap()
            assert q("#setup-character").input_value() == "0"
            assert q(".setup-character label + #setup-character").count() == 1
            assert q(".setup-character label").inner_text() == "Charakter"
            assert q("#setup-character option").all_text_contents() == [
                "Allgemein", "Friedlich", "Goldgierig", "Wehrhaft", "Expansiv", "Fischfan",
                "Wachsam", "Räuberisch", "Zerstörerisch", "Angriffslustig", "Nachtragend", "Tribock-Fan"]
            players = lambda: page.evaluate("DotNet.invokeMethod('Wimpeltal.Web', 'SetupPlayers')")
            q("#setup-character").select_option("20")
            assert players()[1]["character"] == 20
            q(".setup-tribock:not(.setup-ships)").tap()
            assert q("#setup-character option[value='20']").count() == 0
            assert q("#setup-character").input_value() == "0" and players()[1]["character"] == 0
            q(".setup-tribock:not(.setup-ships)").tap()
            assert q("#setup-character").input_value() == "0"
            original = players()[1]
            q("#setup-next").tap()
            changed = players()[1]
            assert original["portrait"] != changed["portrait"] and changed["character"] == 0
            assert changed["name"] in q(".player-settings header strong").inner_text()
            q("#setup-character").select_option("5")
            assert players()[1]["portrait"] == changed["portrait"]
            q("#setup-next").tap()
            selected = players()
            assert selected[1]["portrait"] != changed["portrait"]
            assert selected[0]["rivers"] == 2 and selected[1]["character"] == 5 and selected[0]["victory"] == 1
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')[0].tribock") is True
            assert q(".setup-victory [aria-pressed=true]").get_attribute("aria-label") == "Alle Militärgebäude vernichten"
        else:
            assert not q(".setup-rivers, .setup-victory, #setup-character").count()
            assert "2 /" in q("#setup-value").text_content()
            q("#setup-less").tap()
        assert page.evaluate("document.getElementById('stage').classList.contains('preparing-world')")
        assert not any("captions-" in u for u in requests)
        read = "() => DotNet.invokeMethod('Wimpeltal.Web', 'SetupPlayers')"
        before = page.evaluate(read), q("#setup-value").text_content()
        if mode != "new":
            q("#touch-start").tap()
            q("#touch-start[aria-busy=true]").wait_for()
        assert len(held) == 1
        held.pop().continue_()
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0")
        if mode != "queued":
            after = page.evaluate(read), q("#setup-value").text_content()
            assert after == before, (before,after)
        if mode == "new":
            q(".setup-victory button").first.tap()
            assert page.evaluate(read)[0]["victory"] == 0
        if mode == "queued":
            q("#touch-setup").wait_for(state="hidden")
            page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')?.victory === 1")
        if mode == "missions":
            q("#production-guide").wait_for()
            q("#production-guide header button").first.tap()
            q("#touch-setup").wait_for(state="hidden")
        guard.check(mode)
        print(mode, "OK, intro", round(duration), "ms", flush=True)
