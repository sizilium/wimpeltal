"""The castle separates its tower guard and reserve. Settlers counts both.

Generate the save with WIMPELTAL_ARCHERY_SAVE in ArcherySalvosNeverStackAndReloadSurvivesSave.
Alternatively use WIMPELTAL_BOW_RESERVE in BowReserveCastleShowsWatchAndReserveSeparately.
Usage: castle_portraits.py <package> <save> <screenshots> [chrome firefox]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def check(browser, url, name, save, out):
    mixed = b"bow.reserve = 3,3,0" in save.read_bytes()
    watch, reserve = (4, 3) if mixed else (2, 0)
    page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale="de-CH")
    guard = harness.Guard(page)
    page.route("**/__castle", lambda route: route.fulfill(body=save.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        const {withSaves} = await import("./storage.js");
        const bytes = new Uint8Array(await (await fetch("__castle")).arrayBuffer());
        await withSaves("readwrite", store => store.put(bytes,"Castle.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q('[data-hub=load] button[data-slot="Castle"]').tap(timeout=90000)
    q("[data-hud=pause]").tap()
    q("[data-hud=pause][aria-pressed=true]").wait_for()
    q("[data-hud=map]").tap()
    q("#minimap").wait_for()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',32,32)")
    page.wait_for_timeout(350)
    q("[data-hud=map]").tap()
    q("#minimap").wait_for(state="hidden")
    page.touchscreen.tap(195, 400)
    panel = q(".stocks:visible")
    archers = panel.locator(".castle-army + .realm-archers")
    archers.wait_for()
    assert panel.locator(".castle-overview h3").all_text_contents() == ["Ritter vor Ort", "Bogenschützen in Reserve"]
    assert panel.locator(".castle-overview h3 :is(strong,small)").count() == 0
    assert archers.locator("strong").all_text_contents() == [str(reserve), "0", "0"]
    assert panel.locator(".bow-post > strong").text_content() == f"Turmwache {watch} / 4"
    assert panel.locator(".bow-roster > div").count() == watch
    assert panel.locator(".stock-groups button[data-good] strong").first.inner_text().isdigit()
    present = panel.locator(".guard-present").inner_text()
    assert present == ("3 / 99" if mixed else "1 / 99")
    target = panel.locator(".guard-target")
    wanted = int(target.inner_text())
    page.set_viewport_size(dict(width=320, height=568))
    panel.locator(".bow-info").tap()
    q("#game-hint:visible").wait_for(timeout=2500)
    panel.locator("[data-action=IncreaseCastleKnights]").tap()
    page.wait_for_function("n => +document.querySelector('.guard-target').value === n", arg=wanted + 1)
    assert panel.locator(".guard-present").inner_text() == present
    panel.locator("[data-action=DecreaseCastleKnights]").tap()
    page.wait_for_function("n => +document.querySelector('.guard-target').value === n", arg=wanted)
    portraits = "nodes => nodes.map(n => n.toDataURL())"
    faces = archers.locator("canvas").evaluate_all(portraits)
    assert len(set(faces)) == 3
    for w, h in ((390, 844), (320, 568), (568, 320), (768, 1024), (1024, 768), (1280, 800)):
        page.set_viewport_size(dict(width=w, height=h))
        page.wait_for_timeout(200)
        page.screenshot(path=out / f"{name}-castle-{w}.png")
        assert panel.evaluate("p => p.scrollWidth <= p.clientWidth + 1")
        left = panel.locator(".castle-guard").bounding_box()
        right = panel.locator(".bow-post").bounding_box()
        assert abs(left["y"] - right["y"]) < 1 and left["x"] + left["width"] <= right["x"], (w, left, right)
        for section in (".castle-guard", ".bow-post"):
            assert panel.locator(section).evaluate("""p => {
                const bounds = p.getBoundingClientRect();
                return [...p.querySelectorAll("button,canvas,b,output")].every(el => {
                    const r = el.getBoundingClientRect();
                    return !r.width || (r.left >= bounds.left && r.right <= bounds.right &&
                        (!el.matches("button") || (r.width >= 44 && r.height >= 44)));
                });
            }"""), (name, w, section)
        assert panel.locator(".guard-occupancy").evaluate_all(
            "counts => counts.length === 2 && counts.every(c => c.getClientRects().length === 1)")
        assert panel.locator(".bow-roster b").evaluate_all("""labels => {
            const ranges = labels.map(label => {
                const range = document.createRange();
                range.selectNodeContents(label);
                return range.getBoundingClientRect();
            });
            return ranges.every((r,i) => !i || r.top >= ranges[i-1].bottom || r.left >= ranges[i-1].right+2);
        }"""), (name, w, "arrow counts touch")
        assert panel.locator(".castle-overview section div").evaluate_all(
            "rows => rows.every(r => r.scrollWidth <= r.clientWidth + 1)")
        rows = panel.locator(".stock-groups section:first-child button").evaluate_all("""buttons =>
            buttons.filter(b => b.getBoundingClientRect().bottom <= b.closest(".stocks").getBoundingClientRect().bottom).length""")
        assert rows > 0, (name, w, "no raw materials visible")
        print(name, w, "raw materials visible", rows, flush=True)
    panel.locator(".hub-close").tap()
    q("[data-hud=stats]").tap()
    q("[data-action=ShowSettlerStats]").tap()
    people = q("[data-hub=people]:visible .realm-archers")
    people.wait_for()
    assert people.locator("strong").all_text_contents() == [str(watch + reserve), str(watch + reserve), "0", "0"]
    assert people.locator("canvas").evaluate_all(portraits) == faces
    page.screenshot(path=out / f"{name}-settlers.png")
    guard.check("castle portraits")


if __name__ == "__main__":
    folder = Path(sys.argv[3])
    folder.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as address, sync_playwright() as pw:
        for engine in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, engine) as current:
                check(current, address, engine, Path(sys.argv[2]), folder)
