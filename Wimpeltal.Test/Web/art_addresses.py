"""Every art sheet is requested once, at an address that changes with its content (2.3.77, I1).

    py -X utf8 art_addresses.py <url|package folder> [chrome|firefox|webkit ...]

A package built by Publish-Web.ps1 carries the manifests "full-art" (full-size
sheets, ?art=<hash>) and "compact-art" (compact/<sheet>?v=<hash>). Then every
.webp request must carry the hash of exactly the bytes it gets, and no sheet
may be fetched twice (title windmill, menu backgrounds and the game share one
address). A plain developer publish has no "full-art": the hand-counted
?art=25/38/75 addresses must still load the menu and a game.
"""
import hashlib
import re
import sys
from urllib.parse import urlparse, parse_qs
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

args = sys.argv[1:]
if not args:
    harness.fail_usage("art_addresses.py <url|package folder> [chrome|firefox|webkit ...]")
target = args.pop(0)
names = harness.browsers(args, default=("chrome", "firefox", "webkit"), supported=harness.BROWSERS)
folder = Path(target) if Path(target).is_dir() else None
if folder and (folder / "wwwroot").is_dir():
    folder = folder / "wwwroot"


def check(page, label):
    full = page.evaluate("JSON.parse(document.getElementById('full-art')?.textContent || 'null')")
    compact = page.evaluate("JSON.parse(document.getElementById('compact-art')?.textContent || 'null')")
    sheets = page.evaluate("""() => performance.getEntriesByType("resource").map(r => r.name)
        .filter(n => new URL(n).pathname.endsWith(".webp"))""")
    paths = [urlparse(u).path for u in sheets]
    twice = sorted({p for p in paths if paths.count(p) > 1})
    addresses = sorted({urlparse(u).path.split("/")[-1] + "?" + urlparse(u).query for u in sheets})
    assert not twice, (label, "sheet fetched at two addresses", twice, addresses)
    assert len(sheets) >= 10, (label, sheets)
    if full is None:
        print(label, "developer build: no full-art manifest,", len(sheets), "sheets", flush=True)
        return len(sheets)
    for u in sheets:
        parts = urlparse(u)
        name = parts.path.split("/")[-1]
        small = "/compact/" in parts.path
        query = parse_qs(parts.query)
        if small:
            assert compact and query.get("v") == [compact[name]], (label, u)
        else:
            assert query.get("art") == [full[name]], (label, "missing content hash", u)
        if folder:
            data = (folder / ("compact" if small else "") / name).read_bytes()
            actual = hashlib.sha256(data).hexdigest().upper()[:16]
            assert actual == (compact[name] if small else full[name]), (label, name, "hash does not match")
    print(label, len(sheets), "sheets, each once with its content hash", flush=True)
    return len(sheets)


with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            for view, touch in (((1280, 800), False), ((390, 844), True)):
                context = browser.new_context(viewport={"width": view[0], "height": view[1]}, has_touch=touch,
                                              device_scale_factor=2 if touch else 1)
                try:
                    page = context.new_page()
                    watch = harness.Guard(page)
                    page.goto(url, wait_until="domcontentloaded")
                    page.locator("#front-menu").wait_for(timeout=120000)
                    page.wait_for_timeout(1500)
                    check(page, f"{name} {view[0]}x{view[1]} menu")
                    watch.check(f"{name} {view}")
                finally:
                    context.close()
