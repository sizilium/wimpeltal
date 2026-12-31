"""Run with a web package, WIMPELTAL_FISHER_SAVE from FishAtTheSecondMissionLake and an output folder."""
from pathlib import Path
import re
import sys

from playwright.sync_api import sync_playwright
import harness


def run(browser, url, save, folder):
    folder.mkdir(parents=True, exist_ok=True)
    # Expire the two genuine catches a few seconds apart, with the menu open.
    data = save.read_bytes()
    now = int(re.search(rb"game_time = (\d+)", data)[1])
    data, changed = re.subn(rb"fisher\.times = \d+,\d+", f"fisher.times = {now-290},{now-284}".encode(), data)
    assert changed == 1
    page = browser.new_page(viewport={"width": 960, "height": 640}, locale="de-CH")
    guard = harness.Guard(page)
    page.route("**/__fixture", lambda route: route.fulfill(body=data))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics","low");
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(save,"Fisher.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").click(timeout=90000)
    q('[data-slot="Fisher"]').click(timeout=90000)
    q("[data-hud=pause]").click()
    assert page.evaluate("() => DotNet.invokeMethod('Wimpeltal.Web', 'ShowCameraView', 318, 10, 10)")
    page.wait_for_timeout(450)
    q("[data-hud=play]").click()
    page.mouse.dblclick(480, 282)
    page.wait_for_timeout(500)

    dial = q(".catch-gauge")
    angles = []
    for count in (2, 1, 0):
        q(f".catch-gauge[data-count='{count}']").wait_for(timeout=25000)
        page.wait_for_timeout(600)
        assert dial.get_attribute("aria-label").endswith(f" · {count}")
        angle = dial.locator(".gauge-needle").evaluate("""el => {
            const matrix = new DOMMatrix(getComputedStyle(el).transform);
            return Math.atan2(matrix.b, matrix.a) * 180 / Math.PI;
        }""")
        angles.append(round(angle))
        q("[data-hub=workplace]").screenshot(path=folder / f"Fischer-{count}.png")
        if count == 2:
            page.set_viewport_size({"width": 320, "height": 568})

    print("2, 1, 0", angles, flush=True)
    assert 36 < angles[1] < angles[0] - 10 and angles[2] < -36, angles
    guard.check("fisher catches")
    page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                run(browser, url, Path(sys.argv[2]), Path(sys.argv[3]) / name)
