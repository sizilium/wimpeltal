"""The emergency letter fits on small phones (2.3.77, R1-Web item 11).

    py -X utf8 letter_fit.py <url|package folder> [chrome|firefox ...]

The advice of the emergency letter (Emergency_Priority + Emergency_Recovery)
grew by a sentence in every language. The letter is built here exactly as
Core's NotificationBox builds it for the web (heading line, then advice),
from the shipped Strings*.resx, in German, French and Dutch (the longest),
and shown with the page's own showLetter on a 320x568 portrait phone and at
568x320. Checks: the heading is there, no text is cut sideways, the whole
advice can be scrolled into view inside the card, the card stays on screen,
and the close button stays on screen and at least 44 px while reading the
last line. mail_hud.py uses its own short letter text; this one uses the real one.
"""
import os
import tempfile
import sys
import xml.etree.ElementTree as ET
from playwright.sync_api import sync_playwright
import harness

RESX = harness.ROOT / "Wimpeltal.Core" / "Localization"
SIZES = [(320, 568), (568, 320)]
LANGS = ["de", "fr", "nl"]


def strings(lang):
    tree = ET.parse(RESX / f"Strings.{lang}.resx")
    return {d.get("name"): d.findtext("value") for d in tree.getroot().iter("data")}


def letter_text(lang):
    s = strings(lang)
    # NotificationBox.cs: $"{view.Text}\n{Strings.Emergency_Priority} {Strings.Emergency_Recovery}"
    return s["Notification_EmergencyActive"], s["Emergency_Priority"] + " " + s["Emergency_Recovery"]


MEASURE = """async ([reason, advice]) => {
    const {showLetter} = await import("./wimpeltal.js");
    const letter = document.querySelector("#letter");
    showLetter(reason + String.fromCharCode(10) + advice, "EmergencyActive");
    await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
    const heading = letter.querySelector("strong")?.textContent;
    const sideways = letter.scrollWidth - letter.clientWidth;
    letter.scrollTop = letter.scrollHeight;
    await new Promise(r => requestAnimationFrame(r));
    const card = letter.getBoundingClientRect(), button = letter.querySelector("button").getBoundingClientRect();
    // The last text line: the end of the advice must be inside the card now.
    const range = document.createRange();
    const texts = [...letter.querySelectorAll("p, span, div")].filter(e => e.textContent.includes(advice.slice(-20)));
    let last = null;
    if (texts.length) { range.selectNodeContents(texts[texts.length - 1]); const rects = range.getClientRects(); last = rects[rects.length - 1]; }
    const result = {heading, sideways, card: [card.left, card.top, card.right, card.bottom].map(Math.round),
        button: [button.left, button.top, button.width, button.height].map(Math.round),
        lastLine: last ? [Math.round(last.top), Math.round(last.bottom)] : null,
        viewport: [innerWidth, innerHeight], scroll: [letter.scrollTop, letter.scrollHeight, letter.clientHeight]};
    return result;
}"""


def check(browser, url, name):
    failures = []
    for width, height in SIZES:
        for lang in LANGS:
            context = browser.new_context(viewport={"width": width, "height": height}, has_touch=True,
                                          is_mobile=name == "chrome", device_scale_factor=2)
            context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
            page = context.new_page()
            guard = harness.Guard(page)
            try:
                page.goto(url + f"?lang={lang}", wait_until="domcontentloaded")
                page.locator("#front-menu").wait_for(timeout=120000)
                page.locator("[data-menu=new]").tap()
                page.locator("#touch-start").tap()
                page.locator("[data-hud=game]").wait_for(timeout=60000)
                reason, advice = letter_text(lang)
                m = page.evaluate(MEASURE, [reason, advice])
                vw, vh = m["viewport"]
                problems = []
                if m["heading"] != reason: problems.append("heading")
                if m["sideways"] > 1: problems.append(f"cut sideways by {m['sideways']} px")
                l, t, r, b = m["card"]
                if l < -1 or t < -1 or r > vw + 1 or b > vh + 1: problems.append("card off screen")
                bl, bt, bw, bh = m["button"]
                if bw < 44 or bh < 44: problems.append("close button smaller than 44 px")
                if bt < t - 1 or bt + bh > b + 1 or bt < 0 or bt + bh > vh: problems.append("close button not reachable")
                if not m["lastLine"] or m["lastLine"][1] > b + 1 or m["lastLine"][0] < t - 1:
                    problems.append("end of the advice not reachable")
                if os.environ.get("WIMPELTAL_LETTER_SHOTS"):
                    page.screenshot(path=os.path.join(os.environ["WIMPELTAL_LETTER_SHOTS"], f"letter-{name}-{width}x{height}-{lang}.png"))
                page.evaluate("import('./wimpeltal.js').then(m => m.showLetter('', ''))")
                guard.check("letter")
                line = f"{name} {width}x{height} {lang}: {len(reason) + len(advice)} chars, card {m['card']}, button {m['button']}, scroll {m['scroll']}"
                print(line + (" FAILED " + ", ".join(problems) if problems else " ok"), flush=True)
                if problems:
                    page.screenshot(path=os.path.join(tempfile.gettempdir(), f"wimpeltal-letter-{name}-{width}x{height}-{lang}.png"))
                    failures.append(line)
            finally:
                context.close()
    return failures


if __name__ == "__main__":
    if len(sys.argv) < 2:
        harness.fail_usage("letter_fit.py <url|package folder> [chrome|firefox ...]")
    names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox"))
    failed = []
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                failed += check(browser, url, name)
    if failed:
        raise SystemExit(f"{len(failed)} layout(s) failed")
    print("letter fit passed", flush=True)
