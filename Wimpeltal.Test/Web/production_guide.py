"""Production chains before launch and in the running world, on either side of mission 6."""
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness


def check(browser, url, out, name, mission):
    page = browser.new_page(viewport={"width": 1366, "height": 800}, has_touch=True, locale="de-CH")
    page.set_default_timeout(30000)
    guard = harness.Guard(page)
    q = page.locator
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    if mission:
        # Both tests have the same frontier. Only the chosen mission should matter.
        page.evaluate("""() => new Promise((resolve,reject) => {
            const db = indexedDB.open("wimpeltal.campaign");
            db.onupgradeneeded = () => db.result.createObjectStore("progress");
            db.onsuccess = () => {
                const tx = db.result.transaction("progress","readwrite");
                tx.objectStore("progress").put(6,"unlocked");
                tx.oncomplete = () => { db.result.close(); resolve(); };
                tx.onabort = reject;
            };
        })""")
        q("[data-menu=missions]").tap()
        q(".mission-list-toggle").tap()
        q(".mission-list button").nth(mission-1).tap()
        assert f"{mission} / " in q("#setup-value").inner_text()
    else:
        q("[data-menu=new]").tap()
    q("#touch-start").tap()
    guide = q("#production-guide")
    bows = not mission or mission >= 6
    for stage in ("start", "settlement"):
        guide.wait_for(timeout=90000)
        assert not guide.locator("#chain-tip, footer small").count()
        assert guide.locator("[data-chain=Bowyer]").count() == int(bows)
        assert guide.locator("[data-chain=archers]").count() == int(bows)
        assert guide.locator("svg > path").count() == (34 if bows else 30)
        guide.screenshot(path=out / f"{name}-{mission}-{stage}.png")
        if bows:
            workshop = guide.locator("[data-chain=Bowyer]")
            assert workshop.locator("i canvas").count() == 2
            workshop.tap()
            lit = set(guide.locator("[data-chain]:not(.quiet)").evaluate_all("bs=>bs.map(b=>b.dataset.chain)"))
            assert {"Lumberjack","SteelSmelter","Bowyer","archers","garrison"} <= lit
            assert not {"Sawmill","WeaponSmith","knights"} & lit
            guide.locator("nav button").nth(1).tap()
        if stage == "start":
            guide.locator("footer > button").tap()
            q("[data-hud=stats]").tap()
            page.set_viewport_size({"width":390, "height":844})
            q("[data-hub=statistics] .guide-link").tap()
        else:
            guide.locator("header .menu-back").tap()
    guard.check(f"{name} mission {mission}")
    page.close()
    print(name, mission or "free", "OK", flush=True)


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            with harness.browser(pw, name) as browser:
                for mission in (5, 6, 0):
                    check(browser, url, out, name, mission)
