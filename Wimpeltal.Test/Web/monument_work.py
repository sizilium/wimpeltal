"""Look at every landmark in use: staff, guests, duels, garrisons and archers.

Generate the saves with EveryMonumentIsStaffedAndWorks and
WIMPELTAL_MONUMENT_WORK. Pass package, save folder, output folder, graphics
level (low, medium, high), then optional save names. Writes three moments of
each landmark and one contact sheet. WIMPELTAL_MONUMENT_ZOOM = wheel steps.
"""
import os
import sys
from pathlib import Path

from PIL import Image, ImageDraw
from playwright.sync_api import sync_playwright
import harness

MOMENTS = 3


def shoot(browser, url, saves, folder, quality, names):
    zoom = int(os.getenv("WIMPELTAL_MONUMENT_ZOOM", "10"))
    page = browser.new_page(viewport=dict(width=960, height=640), locale="de-CH", device_scale_factor=3)
    guard = harness.Guard(page)
    page.route("**/__work/*", lambda route: route.fulfill(
        body=(saves / (route.request.url.split("/")[-1] + ".save")).read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async ([quality, names]) => {
        localStorage.setItem("wimpeltal.productionGuideSeen", "1");
        localStorage.setItem("wimpeltal.advisor", "off");
        localStorage.setItem("wimpeltal.graphics", quality);
        const {withSaves} = await import("./storage.js");
        for (const name of names) {
            const bytes = new Uint8Array(await (await fetch("__work/" + name)).arrayBuffer());
            await withSaves("readwrite", store => store.put(bytes, "W" + name + ".save"));
        }
    }""", [quality, names])
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    rows = []
    for name in names:
        q("#front-menu [data-menu=load]").click(timeout=90000)
        q(f'[data-hub=load] button[data-slot="W{name}"]').click(timeout=90000)
        # A lesson of the mission can be open and covers the controls.
        ready = q("#game-hud[data-castle=true]")
        for _ in range(80):
            if ready.is_visible():
                break
            page.wait_for_timeout(500)
            close = q('button[aria-label="Schliessen"]:visible')
            if close.count():
                close.first.click()
        ready.wait_for(timeout=5000)
        arena = name in ("14", "25")
        assert page.evaluate("x => DotNet.invokeMethod('Wimpeltal.Web', 'ShowCameraView', x + 64 * 23, x, 23)", 34 if arena else 30)
        page.wait_for_timeout(300)
        page.mouse.move(480, 320)
        for _ in range(zoom):
            page.mouse.wheel(0, -300)
            page.wait_for_timeout(50)
        if q("[data-hud=sites][aria-pressed=true]").count():
            q("[data-hud=sites]").click()
        page.mouse.click(60, 180)
        page.mouse.move(8, 340)
        page.wait_for_timeout(300)
        row = []
        for i in range(MOMENTS):
            path = folder / f"{quality}-{name}-{i}.png"
            page.screenshot(path=path, clip=dict(x=302, y=170, width=260, height=280))
            row.append(path)
            page.wait_for_timeout(900)
        rows.append((name, row))
        guard.check(name)
        assert not page.evaluate('document.getElementById("game").getContext("webgl2").getError()')
        q("[data-hud=game]").click()
        q("[data-action=ShowQuit]:visible").click()
        q("[data-action=QuitConfirm]:visible").click()
        print(quality, name, flush=True)
    page.close()
    w, h, across = 390, 420, 2
    sheet = Image.new("RGB", (w * MOMENTS * across, h * ((len(rows) + across - 1) // across)))
    pen = ImageDraw.Draw(sheet)
    for n, (name, row) in enumerate(rows):
        for i, path in enumerate(row):
            at = (w * (MOMENTS * (n % across) + i), h * (n // across))
            sheet.paste(Image.open(path).convert("RGB").resize((w, h)), at)
            pen.text((at[0] + 6, at[1] + 4), name, fill="white", stroke_width=2, stroke_fill="black")
    sheet.save(folder / f"{quality}-sheet.png")


if __name__ == "__main__":
    package, saves, output, quality = sys.argv[1:5]
    names = sys.argv[5:] or [str(i) for i in range(5, 31)]
    Path(output).mkdir(parents=True, exist_ok=True)
    with harness.package_url(package) as address, sync_playwright() as pw, harness.browser(pw, "chrome") as chrome:
        shoot(chrome, address, Path(saves), Path(output), quality, names)
