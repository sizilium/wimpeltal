"""tablet_speed.py <package folder> [browser]
The iPad runtime compiles only recorded methods. New or renamed code that is missing
in the recording runs interpreted, many times slower. Play the same late game on the
iPad runtime and on the full runtime of the package: both must need about the same time.
Red: run Record-Tablet.ps1, build again."""
import gzip
import statistics
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness
from record_tablet import IPAD, LATE, STORE, WEAK

LIMITS = {"normal": 1.45, "panning": 1.45, "fast": 1.6}
CLOCK = """window.realNow=performance.now.bind(performance);window.fakeNow=null;performance.now=()=>fakeNow??realNow();
Math.random=(s=>()=>{s=s*16807%2147483647;return s/2147483647})(42);localStorage.setItem('wimpeltal.graphics','low');"""
HOLD = """()=>{const o=DotNet.invokeMethod;window.real=o.bind(DotNet);window.hold=false;
    DotNet.invokeMethod=function(a,k,...r){if(k==='Frame'){window.fa=r;if(hold)return;}return o.call(this,a,k,...r)};fakeNow=realNow()}"""
DRIVE = """([n,pan])=>{const t=realNow();for(let i=0;i<n;i++){fakeNow+=50;if(pan)real('Wimpeltal.Web','TouchPan',i<n/2?3:-3,1);
    real('Wimpeltal.Web','Frame',...fa)}return (realNow()-t)/n}"""


def measure(pw, name, url, tablet):
    options = dict(IPAD) if tablet else {k: v for k, v in IPAD.items() if k != "user_agent"}
    with harness.browser(pw, name, swiftshader=True) as browser:
        page = browser.new_page(**options)
        page.set_default_timeout(180000)
        guard = harness.Guard(page)
        page.add_init_script(CLOCK + (WEAK if tablet else "localStorage.setItem('wimpeltal.productionGuideSeen','1');"))
        page.route("**/__fixture", lambda route: route.fulfill(body=gzip.decompress(LATE.read_bytes())))
        page.goto(url + "game-config.json")
        page.evaluate(STORE)
        page.goto(url, wait_until="domcontentloaded")
        page.locator("#front-menu [data-menu=load]").click()
        page.locator('[data-slot="Late"]').wait_for()
        page.wait_for_timeout(500)
        loaded = page.evaluate("performance.getEntriesByType('resource').some(r=>r.name.includes('/_framework/tablet/'))")
        assert loaded == tablet, (loaded, tablet)
        page.evaluate(HOLD)
        page.locator('[data-slot="Late"]').click()
        page.locator("#game-hud").wait_for()
        page.wait_for_timeout(1500)
        page.evaluate("hold=true")
        page.evaluate(DRIVE, [20, False])
        result = {key: statistics.median(page.evaluate(DRIVE, [60, key == "panning"]) for _ in range(3)) for key in ("normal", "panning")}
        page.evaluate("hold=false;fakeNow=null")
        page.wait_for_timeout(300)
        page.locator("[data-hud=fast]").click()
        page.wait_for_timeout(50)
        page.evaluate("hold=true;fakeNow=realNow()+100000")
        result["fast"] = statistics.median(page.evaluate(DRIVE, [60, False]) for _ in range(3))
        guard.check("tablet" if tablet else "full")
        return result


def main():
    package, name = sys.argv[1], (sys.argv[2:] or ["chrome"])[0]
    if not (Path(package) / "_framework/tablet").is_dir():
        print("Package without an iPad runtime: nothing to compare.")
        return
    with harness.package_url(package) as url, sync_playwright() as pw:
        for _ in range(2):  # A busy computer may spoil one comparison.
            tablet, full = measure(pw, name, url, True), measure(pw, name, url, False)
            ratio = {key: tablet[key] / full[key] for key in LIMITS}
            print("ms per frame, iPad runtime", {k: round(v, 2) for k, v in tablet.items()}, "full runtime",
                {k: round(v, 2) for k, v in full.items()}, "ratio", {k: round(v, 2) for k, v in ratio.items()}, flush=True)
            slow = [key for key, limit in LIMITS.items() if ratio[key] > limit]
            if not slow:
                return
    raise SystemExit(f"The iPad runtime interprets hot code ({', '.join(slow)}). Run Record-Tablet.ps1 and build again.")


if __name__ == "__main__":
    main()
