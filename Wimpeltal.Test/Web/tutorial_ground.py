"""Cold-start the tutorial before WASM has optimised the shared sprite loop.

The first upload used to put height in the material slot for part of the map.
A later pan, or opening another game first, can conceal this regression.
"""
from io import BytesIO
from pathlib import Path
import sys
import numpy as np
from PIL import Image
from playwright.sync_api import sync_playwright
import harness


def check(browser, url, folder, quality):
    page = browser.new_page(viewport=dict(width=2064, height=1261), locale="de-CH")
    guard = harness.Guard(page)
    page.add_init_script(f'localStorage.setItem("wimpeltal.graphics","{quality}")')
    try:
        page.goto(url, wait_until="domcontentloaded")
        page.locator("[data-menu=tutorial]").click(timeout=90000)
        page.locator("#tutorial-guide[data-job=Castle]").wait_for(timeout=90000)
        page.wait_for_timeout(1600)
        png = page.screenshot(path=folder / f"{quality}.png")
        # Exclude the frame and toolbar. Water, rock and sand here contain
        # neither pure black nor clipped white, even at their darkest edges.
        area = np.asarray(Image.open(BytesIO(png)).convert("RGB"))[180:1120, 100:1960]
        black = np.count_nonzero(area.max(axis=2) < 3)
        white = np.count_nonzero(area.min(axis=2) > 246)
        print(quality, "black", black, "white", white, flush=True)
        assert black < 1000 and white < 5000, (quality, black, white)
        guard.check(quality)
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], default=("chrome",)):
            folder = Path(sys.argv[2]) / name
            folder.mkdir(parents=True, exist_ok=True)
            with harness.browser(pw, name) as browser:
                for quality in ("high", "medium", "low"):
                    check(browser, url, folder, quality)
