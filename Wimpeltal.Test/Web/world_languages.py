"""Check the real menu, campaign, diagnostic and privacy pages on a phone."""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


def check(browser, url, out, codes):
    context = browser.new_context(viewport={"width": 360, "height": 780}, has_touch=True, locale="de-CH")
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(12000)
    q = page.locator
    page.goto(url + "game-config.json")
    page.evaluate("""() => new Promise((ok,fail) => {
        const r = indexedDB.open('wimpeltal.campaign');
        r.onupgradeneeded = () => r.result.createObjectStore('progress');
        r.onsuccess = () => {
            const tx=r.result.transaction('progress','readwrite');
            tx.objectStore('progress').put(31,'unlocked');
            tx.oncomplete=()=>{r.result.close();ok()};
        };
        r.onerror=fail;
    })""")
    for lang in codes:
        page.goto(url + "?lang=" + lang, wait_until="domcontentloaded")
        q("#front-menu").wait_for(timeout=90000)
        assert q("html").get_attribute("lang") == lang, lang
        assert q("html").get_attribute("dir") == ("rtl" if lang == "ar" else "ltr")
        assert q("#privacy-link").get_attribute("href").endswith("#" + lang)
        assert q("#boot-log").get_attribute("href").endswith("#" + lang)
        page.screenshot(path=str(out / (lang + "-menu.png")))
        q("[data-menu=new]").tap()
        goals = q(".setup-victory button")
        goals.first.wait_for()
        assert goals.count() == 2 and goals.first.get_attribute("aria-pressed") == "true"
        if lang != "en":
            assert not any("Destroy" in item.get_attribute("aria-label") for item in goals.all()), lang
        assert q(".setup-choice button").evaluate_all("""items=>items.length===8 &&
            items.every(b=>!b.textContent.trim()&&b.getAttribute('aria-label')===b.dataset.tip&&b.querySelector('canvas'))""")
        assert q(".setup-tribock:not(.setup-ships)").get_attribute("aria-pressed") == "false"
        goals.last.tap()
        assert goals.last.get_attribute("aria-pressed") == "true"
        assert goals.evaluate_all("""items => items.every(b => b.clientHeight >= 42 &&
            b.scrollWidth <= b.clientWidth + 1 && b.scrollHeight <= b.clientHeight + 1)"""), lang
        page.screenshot(path=str(out / (lang + "-goals.png")))
        q("#setup-close").tap()
        q("[data-menu=missions]").tap()
        for level, place, count in [(7, 7, 5), (1202, 13, 1), (1301, 15, 3), (15, 17, 4)]:
            q("#touch-setup .mission-list-toggle").tap()
            q(f'#touch-setup .mission-list [data-mission="{level}"]').tap()
            page.wait_for_function("n=>document.querySelector('#setup-value').textContent.includes(n+' /')",arg=place)
            goals = q("#touch-setup .mission-goals")
            goals.wait_for()
            assert goals.locator("li").count() == count, (lang, level, goals.inner_text())
            assert goals.locator("canvas").count() == count
            if lang != "en":
                assert "River bridge linked" not in goals.inner_text() and "Garrisoned riverside" not in goals.inner_text()
            goals.scroll_into_view_if_needed()
            page.screenshot(path=str(out / (lang + "-" + str(level) + ".png")))
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), lang
            guard.check(lang)
        page.goto(url + "diagnose.html#" + lang)
        assert q("html").get_attribute("lang") == lang and "?diagnose=1" in q("body").inner_text()
        page.goto(url + "privacy.html#" + lang)
        assert q("main:visible").count() == 1 and q("main:visible").get_attribute("lang") == lang
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), lang
        guard.check(lang)
        print(lang, "OK", flush=True)
    context.close()


if __name__ == "__main__":
    folder = Path(sys.argv[2])
    folder.mkdir(exist_ok=True, parents=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        with harness.browser(pw, "chrome") as browser:
            check(browser, url, folder, sys.argv[3:] or "zh hi ar de en fr it nl es pt pl sv tr".split())
