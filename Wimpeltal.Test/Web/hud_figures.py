"""Survey hammer and sword with shield keep their team colours across avatar changes. E.g.

    py -X utf8 hud_figures.py <url|package folder> <output folder> [chrome|firefox ...]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness

# Crystal and steel hammer, then enamel and sword blade.
PROBE = """boxes => Object.fromEntries(Object.entries(boxes).map(([key, areas]) => {
    const c = document.querySelector(`#game-hud [data-hud=${key}] canvas`), x = c.getContext("2d");
    return [key, areas.map(([l, t, w, h]) => {
        const d = x.getImageData(l*c.width, t*c.height, w*c.width, h*c.height).data, sum = [0, 0, 0];
        for (let i = 0; i < d.length; i++) if (i % 4 < 3) sum[i % 4] += d[i];
        return sum.map(v => v * 4 / d.length);
    })];
}))"""
AREAS = dict(survey=[(.54, .49, .05, .05), (.34, .19, .05, .05)],
             military=[(.32, .37, .07, .05), (.52, .43, .05, .05)])
COLOURS = dict(blue=(0, 227, 227), red=(207, 99, 99), yellow=(239, 239, 143))
# The engine draws the bar only when something changed. Paused, the test may call it alone.
PAINT = """async team => (await import("./wimpeltal.js")).renderHud(
    ["BuildInactive","DestroyInactive","Map","Stats","Military"],0,60,false,true,0,false,true,false,8,team)"""


def shape(colour):
    top = max(colour) or 1
    return [v / top for v in colour]


def check(browser, url, name, out):
    context = browser.new_context(viewport=dict(width=1024, height=768), device_scale_factor=2, locale="de-CH")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    guard = harness.Guard(context)
    page = context.new_page()
    page.goto(url, wait_until="domcontentloaded")
    page.locator("#front-menu [data-menu=missions]").click(timeout=120000)
    page.locator("#touch-start").click()
    page.locator("[data-hud=military] canvas").wait_for(timeout=90000)
    # The clock only stops once the castle stands.
    spot = page.evaluate("""()=>{
        const scale=Math.max(innerWidth/960,innerHeight/640);
        for(let r=0;r<230;r+=8) for(let a=0;a<6.28;a+=.17){
            const x=Math.round(480+r*Math.cos(a)), y=Math.round(320+r*Math.sin(a));
            if([[0,0],[-3,0],[3,0],[0,-3],[0,3]].every(([u,v])=>DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',x+u,y+v)==='BuildCastle'))
                return [innerWidth/2+(x-480)*scale,innerHeight/2+(y-320)*scale];
        }
    }""")
    assert spot
    page.mouse.click(*spot)
    page.wait_for_timeout(650)
    if page.locator("#game-hud").get_attribute("data-castle") == "false":
        page.locator("[data-hud=build]").click()
    page.locator("#game-hud[data-castle=true]").wait_for()
    page.locator("[data-hud=pause]").click()
    page.wait_for_timeout(1500)
    # The engine itself names the colour of the realm: the first seat is blue.
    assert page.locator("[data-hud=military]").get_attribute("data-look") == str(0x00e3e3)
    other = context.new_page()
    other.goto(url + "LICENSE.txt")
    steel = {}
    colours = {}
    for avatar in (3, 0):
        other.evaluate("v => localStorage.setItem('wimpeltal.avatar', v)", str(avatar))
        for colour, rgb in COLOURS.items():
            page.evaluate(PAINT, rgb[0] << 16 | rgb[1] << 8 | rgb[2])
            seen = page.evaluate(PROBE, AREAS)
            for key, (accent, metal) in seen.items():
                off = max(abs(a - b) for a, b in zip(shape(accent), shape(rgb)))
                assert off < .3, (name, avatar, colour, key, accent)
                assert max(metal)>80 and max(abs(a-b) for a,b in zip(steel.setdefault(key, metal), metal)) < 1, (key, metal)
                assert max(abs(a-b) for a,b in zip(colours.setdefault((key, colour), accent), accent)) < 1
            page.locator("#game-hud").screenshot(path=out / f"{name}-{avatar}-{colour}.png")
    assert steel["survey"] != steel["military"]
    for key, label in (("survey", "Geologen entsenden"), ("military", "Militär")):
        button = page.locator(f"#game-hud [data-hud={key}]")
        assert button.get_attribute("aria-label") == label
        assert button.locator("canvas").count() == 1 and button.locator("span").count() == 1
    survey = page.locator("#game-hud [data-hud=survey]")
    survey.click()
    assert survey.get_attribute("aria-pressed") == "true"
    guard.check(name)
    context.close()
    print(name, "emblems keep their colours across avatar changes", flush=True)


if len(sys.argv) < 3:
    harness.fail_usage("hud_figures.py <url|package folder> <output folder> [chrome|firefox ...]")
target, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
with sync_playwright() as pw, harness.package_url(target) as url:
    for name in harness.browsers(sys.argv[3:]):
        with harness.browser(pw, name) as browser:
            check(browser, url, name, out)
