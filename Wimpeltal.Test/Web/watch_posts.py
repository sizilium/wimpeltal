"""Inspect garrisons with and without the archers' galleries.

Run FullWatchRemainsOnDutyWhileLookoutIsBuilt with WIMPELTAL_FULL_WATCH
set to a path prefix. Pass package, same prefix, image folder and browsers.
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness

# Face centres in the captured crop. A hold here must still identify the
# knight, including those displaced by construction on the battlements.
FACES = {
    "Castle": [(235, 276), (269, 276), (202, 398), (258, 398), (229, 398)],
    "Fortress": [(202, 395), (228, 395), (188, 302), (319, 318)],
    "Tower": [(194, 375), (220, 382), (250, 378), (219, 434), (197, 462), (250, 469)],
    "Hut": [(189, 506), (216, 505), (240, 508)],
}
ORIGINAL = {
    "Castle": [(229, 398), (332, 368), *FACES["Castle"][2:4], (356, 340)],
    "Fortress": [(145, 364), (287, 386), *FACES["Fortress"][2:]],
}


def inspect(browser, url, prefix, output, engine):
    output.mkdir(exist_ok=True, parents=True)
    page = browser.new_page(viewport=dict(width=1160, height=900), locale="de-CH")
    guard = harness.Guard(page)
    scenes = [f"{kind}-{stage}" for kind in FACES for stage in ("base", 16, 33, 66, 91, 100)]
    crop = dict(x=355, y=48, width=450, height=688)
    page.route("**/__post/*", lambda route: route.fulfill(
        body=Path(f"{prefix}-{scenes[int(route.request.url.split('/')[-1])]}.save").read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async ([quality, count]) => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics",quality);
        const {withSaves} = await import("./storage.js");
        for(let i=0; i<count; i++) {
            const bytes = new Uint8Array(await (await fetch("__post/"+i)).arrayBuffer());
            await withSaves("readwrite", store => store.put(bytes,"Post"+i+".save"));
        }
    }""", ["low" if engine == "firefox" else "high", len(scenes)])
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    for i, scene in enumerate(scenes):
        q("#front-menu [data-menu=load]").click(timeout=90000)
        q(f'[data-hub=load] button[data-slot="Post{i}"]').click(timeout=90000)
        q("[data-hud=pause]").click()
        if q('[data-hud=sites][aria-pressed=true]').count():
            q("[data-hud=sites]").click()
        x = 23 if scene.startswith("Castle") else 29
        assert page.evaluate("""pos => DotNet.invokeMethod('Wimpeltal.Web', 'ShowCameraView', pos, 9, 10)""",
                             x + 64 * 22)
        page.wait_for_timeout(240)
        page.mouse.click(40, 505)
        page.wait_for_timeout(150)
        page.screenshot(path=output / f"{engine}-{scene}.png", clip=crop)
        kind, stage = scene.split("-")
        faces = ORIGINAL.get(kind, FACES[kind]) if stage == "base" else FACES[kind]
        hits = page.evaluate("""([points, crop]) => {
            const canvas = document.querySelector('#game'), box = canvas.getBoundingClientRect();
            const fit = getComputedStyle(canvas).objectFit === 'cover' ? Math.max : Math.min;
            const scale = fit(box.width / 960, box.height / 640);
            const left = box.left + (box.width - 960 * scale) / 2;
            const top = box.top + (box.height - 640 * scale) / 2;
            return points.map(([x,y]) => DotNet.invokeMethod('Wimpeltal.Web', 'TooltipKey',
                Math.round((crop.x + x - left) / scale), Math.round((crop.y + y - top) / scale)));
        }""", [faces, crop])
        assert all(hit.startswith("knight:") for hit in hits), (engine, scene, hits)
        guard.check(scene)
        assert page.evaluate('document.getElementById("game").getContext("webgl2").getError() === 0')
        q("[data-hud=game]").click()
        q("[data-action=ShowQuit]:visible").click()
        q("[data-action=QuitConfirm]:visible").click()
    print(engine, len(scenes), "watch posts", flush=True)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as address, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as current:
                inspect(current, address, sys.argv[2], Path(sys.argv[3]), name)
