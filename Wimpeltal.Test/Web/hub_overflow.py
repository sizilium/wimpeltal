"""Game hubs on the smallest phones in every language (2.3.77, I1).

    py -X utf8 hub_overflow.py <url|package folder> [chrome|firefox|webkit ...]

At 320x568 (portrait) and 568x320 (landscape) the game and combined settlement
hubs must not overflow sideways, no card label may be cut, and the
close button must be fully on screen, at least 44 px and not covered.
WIMPELTAL_HUB_LANGUAGES limits the languages (default: all ten).
A phone user agent is used: the device class decides the phone layout.
"""
import os
import sys
from playwright.sync_api import sync_playwright
import harness

args = sys.argv[1:]
if not args:
    harness.fail_usage("hub_overflow.py <url|package folder> [chrome|firefox|webkit ...]")
target = args.pop(0)
names = harness.browsers(args, default=("chrome",), supported=harness.BROWSERS)
LANGS = os.environ.get("WIMPELTAL_HUB_LANGUAGES", "de,en,fr,it,es,nl,pl,pt,tr,sv").split(",")
PHONE = ("Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) "
         "Chrome/131.0 Mobile Safari/537.36")
VIEWS = ((320, 568), (568, 320))

MEASURE = """hub => {
    const box = hub.getBoundingClientRect();
    const close = hub.querySelector(".hub-close");
    const c = close.getBoundingClientRect();
    const top = document.elementFromPoint(c.x + c.width / 2, c.y + c.height / 2);
    const cut = [...hub.querySelectorAll(".hub-cards button")].filter(b => !b.hidden && b.offsetParent)
        .map(b => b.querySelector("span") || b)
        .filter(s => s.scrollWidth > s.clientWidth + 1 || s.getBoundingClientRect().right > innerWidth + .5)
        .map(s => s.textContent.trim());
    return {
        sideways: document.documentElement.scrollWidth > innerWidth || hub.scrollWidth > hub.clientWidth + 1 ||
            box.left < -.5 || box.right > innerWidth + .5,
        cut, title: hub.querySelector("h2")?.textContent,
        close: [c.x, c.y, c.width, c.height],
        closeOnScreen: c.left >= 0 && c.top >= 0 && c.right <= innerWidth + .5 && c.bottom <= innerHeight + .5,
        closeFree: top === close || close.contains(top),
        reachable: hub.scrollHeight <= hub.clientHeight + 1 || getComputedStyle(hub).overflowY !== "visible" ||
            [...hub.querySelectorAll("*")].some(e => e.scrollHeight > e.clientHeight + 1 &&
                /auto|scroll/.test(getComputedStyle(e).overflowY)),
    };
}"""

failures = []
with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            for lang in LANGS:
                context = browser.new_context(has_touch=True, viewport={"width": 320, "height": 568},
                                              device_scale_factor=2, user_agent=PHONE)
                try:
                    page = context.new_page()
                    page.set_default_timeout(20000)
                    watch = harness.Guard(page)
                    page.goto(url + ("&" if "?" in url else "?") + "lang=" + lang, wait_until="domcontentloaded")
                    page.locator("#front-menu").wait_for(timeout=120000)
                    page.locator("[data-menu=new]").tap()
                    page.locator("#touch-start").tap()
                    page.locator("#production-guide header button").tap()
                    page.locator("[data-hud=game]").wait_for()
                    for width, height in VIEWS:
                        page.set_viewport_size({"width": width, "height": height})
                        page.wait_for_timeout(400)
                        for key in ("game", "stats"):
                            page.locator(f"[data-hud={key}]").tap()
                            hub = page.locator(".game-menu:not([hidden])").first
                            hub.wait_for()
                            page.wait_for_timeout(250)
                            m = hub.evaluate(MEASURE)
                            label = f"{name} {lang} {width}x{height} {key}"
                            ok = (not m["sideways"] and not m["cut"] and m["closeOnScreen"] and m["closeFree"]
                                  and m["close"][2] >= 44 and m["close"][3] >= 44 and m["reachable"])
                            print(label, "ok" if ok else "FAILED", m, flush=True)
                            if not ok:
                                failures.append(label)
                                page.screenshot(path=os.path.join(os.environ.get("TEMP", "."),
                                                                  f"hub-{name}-{lang}-{width}x{height}-{key}.png"))
                            hub.locator(".hub-close").tap()
                            hub.wait_for(state="hidden")
                    watch.check(f"{name} {lang}")
                finally:
                    context.close()
assert not failures, failures
print("hubs fit", len(LANGS), "languages", flush=True)
