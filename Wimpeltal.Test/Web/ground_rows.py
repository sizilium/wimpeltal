"""Sample the real ground masks and tap through saved mail in a fresh browser profile."""
import base64
from io import BytesIO
from pathlib import Path
import sys
import numpy as np
from PIL import Image
from playwright.sync_api import sync_playwright
import harness


def check_rows(png):
    rgb = np.asarray(Image.open(BytesIO(png)).convert("RGB"), dtype=int)
    middle = rgb[1:-1].sum(axis=2)
    adjacent = np.minimum(rgb[:-2].sum(axis=2), rgb[2:].sum(axis=2))
    dark = (middle < 95) & (adjacent > middle + 95)
    # A single dark horizontal row with lit neighbours across 100 pixels.
    runs = np.cumsum(dark, axis=1)
    return int((runs[:, 100:] - runs[:, :-100]).max())


def play(browser, name, url, data, out):
    page = browser.new_page(has_touch=True, viewport={"width": 1151, "height": 767}, locale="de-CH")
    guard = harness.Guard(page)
    q = page.locator
    page.goto(url, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    page.evaluate("""async encoded => {
        const {withSaves} = await import("./storage.js");
        const bytes = Uint8Array.from(atob(encoded), c => c.charCodeAt(0));
        await withSaves("readwrite", store => store.put(bytes, "Shore.save"));
    }""", base64.b64encode(data).decode())
    harness.reload(page)
    q("#front-menu").wait_for(timeout=90000)
    q("[data-menu=load]").tap()
    q('[data-hub=load] button[data-slot="Shore"]').tap()
    q('[data-hud=pause]').tap()
    print(name, q("#version").text_content(), flush=True)
    mail = q("[data-hud=messages]")
    mail.wait_for(timeout=6000)
    box = mail.bounding_box()
    for count in (2,1,0):
        page.touchscreen.tap(box["x"]+box["width"]/2,box["y"]+box["height"]/2)
        q(f"[data-hud=messages][data-count='{count}']").wait_for(timeout=2500)
        assert mail.bounding_box() == box
        assert mail.is_disabled() == (count == 0)
    q("#letter button").tap()
    mail.wait_for(state="hidden")
    q("[data-hud=map]").tap()
    q("#minimap").wait_for()
    row = 33 if b"state.ferry_peer" in data else 32
    assert page.evaluate("row=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',38,row)",row)
    page.wait_for_timeout(350)
    q("[data-hud=map]").tap()
    page.mouse.move(575,383)
    scores = []
    for i in range(12):
        if i: page.mouse.wheel(0,-120)
        page.wait_for_timeout(180)
        png = page.screenshot()
        score = check_rows(png)
        if i in (0,5,11) or score >= 90:
            (out/f"{name}-{i}.png").write_bytes(png)
        scores.append(score)
    print(name, scores, flush=True)
    assert max(scores) < 90
    guard.check(name)


if __name__ == "__main__":
    package, fixture, folder = sys.argv[1:4]
    out = Path(folder)
    out.mkdir(parents=True, exist_ok=True)
    # Use the test-generated fortress, never a visitor's live save.
    data = Path(fixture).read_bytes().replace(b"[player 0]", b"[player 0]\n  messages = 10,0,0,11,0,0,10,0,0", 1)
    with harness.package_url(package) as url, sync_playwright() as p:
        for name in sys.argv[4:] or ("chrome","firefox"):
            with harness.browser(p,name) as browser:
                play(browser,name,url,data,out)
