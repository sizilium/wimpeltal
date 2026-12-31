"""Prove that joining the stylesheets into styles.css keeps the cascade unchanged.

    py -X utf8 css_bundle.py <package folder> <out folder> [chrome]

Makes a copy of the package with the 14 <link> sheets joined in link order
(the same rule as Publish-Web.ps1: refuse @import/@charset/@namespace and
unbalanced braces or comments), serves both copies and compares, in Chrome,
the computed style of every element and a screenshot for these states:
main menu desktop, options dialog, game HUD with the production guide closed,
settlement hub and food distribution dialog, the same on a phone (390x844). A package that is already
bundled is compared against itself and reported as such.
Animations and transitions are frozen in both copies before each comparison.
"""
import hashlib
import re
import shutil
import sys
import tempfile
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness

URL = re.compile(r'url\("[^"]*/')
LINK = re.compile(r'(?m)^[ \t]*<link rel="stylesheet" href="([a-zA-Z0-9_-]+\.css)(?:\?v=[0-9A-Fa-f]+)?">\r?\n')


def bundle(src: Path, dst: Path):
    shutil.copytree(src, dst)
    index = dst / "index.html"
    html = index.read_text(encoding="utf8")
    links = list(LINK.finditer(html))
    if len(links) < 2:
        return 0
    parts = []
    for link in links:
        sheet = link.group(1)
        text = (dst / sheet).read_text(encoding="utf8").lstrip("﻿")
        assert not re.search(r"@(import|charset|namespace)\b", text), sheet
        plain = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
        assert "/*" not in plain and plain.count("{") == plain.count("}"), sheet
        parts.append(f"/* {sheet} */\n" + text.rstrip() + "\n")
    joined = "".join(parts).encode("utf8")
    (dst / "styles.css").write_bytes(joined)
    digest = hashlib.sha256(joined).hexdigest()[:16].upper()
    indent = re.match(r"[ \t]*", links[0].group(0)).group(0)
    for i in range(len(links) - 1, -1, -1):
        link = links[i]
        replacement = f'{indent}<link rel="stylesheet" href="styles.css?v={digest}">\n' if i == 0 else ""
        html = html[:link.start()] + replacement + html[link.end():]
        for suffix in ("", ".br", ".gz"):
            (dst / (link.group(1) + suffix)).unlink(missing_ok=True)
    index.write_text(html, encoding="utf8", newline="")
    return len(links)


FREEZE = """() => {
    const style = document.createElement('style');
    style.textContent = '*,*::before,*::after{animation-play-state:paused!important;transition:none!important;caret-color:transparent!important}';
    document.head.append(style);
    for (const a of document.getAnimations()) { try { a.pause(); a.currentTime = 0; } catch {} }
}"""
SNAPSHOT = """() => {
    const out = [];
    const walk = (el, path) => {
        const cs = getComputedStyle(el);
        const row = {};
        for (let i = 0; i < cs.length; i++) row[cs[i]] = cs.getPropertyValue(cs[i]);
        for (const pseudo of ['::before', '::after']) {
            const p = getComputedStyle(el, pseudo);
            if (p.content && p.content !== 'none' && p.content !== 'normal')
                for (let i = 0; i < p.length; i++) row[pseudo + p[i]] = p.getPropertyValue(p[i]);
        }
        out.push([path, row]);
        // The joined copy has one <link rel=stylesheet> instead of 14: leave them out of the walk.
        [...el.children].filter(c => !c.matches('link[rel=stylesheet]'))
            .forEach((c, i) => walk(c, path + '>' + c.tagName.toLowerCase() + (c.id ? '#' + c.id : '') + ':' + i));
    };
    walk(document.documentElement, 'html');
    return out;
}"""


def states(page, phone):
    q = page.locator
    page.wait_for_selector("#front-menu:visible", timeout=90000)
    yield "menu"
    if not phone:
        q("#front-menu [data-menu=options]").click()
        page.wait_for_selector("[data-hub=options]:visible, .options:visible", timeout=15000)
        yield "options"
        page.keyboard.press("Escape")
        page.wait_for_selector("#front-menu:visible")
    q("#front-menu [data-menu=missions]").click()
    if phone:
        q("#touch-start").tap()
    else:
        q("#touch-start").click()
    q("#production-guide").wait_for(state="visible")
    yield "guide"
    q("#production-guide footer > button").click()
    q("#game-hud").wait_for(state="visible")
    yield "hud"
    press = (lambda target: target.tap()) if phone else (lambda target: target.click())
    press(q("[data-hud=stats]"))
    page.wait_for_selector("#game-menus:visible", timeout=15000)
    yield "settlement"
    press(q("#game-menus [data-action=ShowFoodDistribution]:visible").first)
    page.wait_for_selector("[data-hub=rations]:visible", timeout=15000)
    yield "distribution"


def capture(pw, url, phone, out, tag):
    with harness.browser(pw, "chrome") as browser:
        size = {"width": 390, "height": 844} if phone else {"width": 1280, "height": 800}
        page = browser.new_page(viewport=size, has_touch=phone, locale="de-CH", reduced_motion="reduce")
        page.add_init_script("localStorage.setItem('wimpeltal.productionGuideSeen','0')")
        watch = harness.Guard(page)
        page.goto(url)
        result = {}
        for state in states(page, phone):
            page.evaluate("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))")
            page.evaluate(FREEZE)
            sheets = page.evaluate("[...document.styleSheets].map(s => (s.href || 'inline').split('/').pop().split('?')[0])")
            shot = out / f"{tag}-{'phone' if phone else 'desk'}-{state}.png"
            page.screenshot(path=shot, mask=[page.locator("canvas")])
            result[state] = (page.evaluate(SNAPSHOT), shot, sheets)
        watch.check(tag)
        return result


def main():
    if len(sys.argv) not in (3, 4):
        harness.fail_usage("css_bundle.py <package folder> <out folder> [chrome]")
    harness.browsers(sys.argv[3:], supported=("chrome",),
                     reason="computed-style comparison is a cascade check; one engine is enough")
    package, out = Path(sys.argv[1]), Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="wimpeltal-css-") as tmp:
        joined = Path(tmp) / "bundled"
        count = bundle(package, joined)
        print("sheets joined", count, flush=True)
        if not count:
            print("package already bundled; nothing to compare", flush=True)
            sys.exit(harness.SKIP)
        failures = 0
        with sync_playwright() as pw, harness.package_url(str(package)) as a, harness.package_url(str(joined)) as b:
            for phone in (False, True):
                left = capture(pw, a, phone, out, "sheets")
                right = capture(pw, b, phone, out, "bundle")
                for state in left:
                    (sa, shot_a, sheets_a), (sb, shot_b, sheets_b) = left[state], right[state]
                    assert "styles.css" in sheets_b and "styles.css" not in sheets_a, (sheets_a, sheets_b)
                    paths_a, paths_b = [p for p, _ in sa], [p for p, _ in sb]
                    diffs = []
                    if paths_a != paths_b:
                        diffs.append(("dom differs", len(paths_a), len(paths_b),
                                      sorted(set(paths_a) ^ set(paths_b))[:6]))
                    else:
                        for (path, ra), (_, rb) in zip(sa, sb):
                            for key in ra.keys() | rb.keys():
                                va, vb = ra.get(key), rb.get(key)
                                # url() values carry the sheet's base URL; same folder, so compare the file name.
                                if va != vb and URL.sub('url("', str(va)) != URL.sub('url("', str(vb)):
                                    diffs.append((path, key, va, vb))
                    same_pixels = shot_a.read_bytes() == shot_b.read_bytes()
                    label = f"{'phone' if phone else 'desktop'} {state}"
                    print(label, "elements", len(sa), "style differences", len(diffs),
                          "screenshot", "identical" if same_pixels else "differs", flush=True)
                    for d in diffs[:12]:
                        print("   ", d, flush=True)
                    failures += bool(diffs)
        assert not failures, f"{failures} states differ"
        print("css bundle cascade identical", flush=True)


if __name__ == "__main__":
    main()
