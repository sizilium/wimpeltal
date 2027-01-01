"""The minimap repaints only changed rows. Compare it with a fresh picture, without a web build."""
import sys
from playwright.sync_api import sync_playwright
import harness

web = harness.ROOT / "Wimpeltal.Web/wwwroot"


def files(route):
    name = route.request.url.split("/")[-1].split("?")[0]
    if name:
        route.fulfill(path=web / name)
    else:
        route.fulfill(content_type="text/html", body="""
        <link rel=stylesheet href="minimap.css"><div id=stage>
        <button data-hud=map></button><div id=minimap style="width:320px;height:256px">
        <canvas></canvas><canvas></canvas></div></div>""")


with sync_playwright() as pw:
    for name in harness.browsers(sys.argv[1:], supported=("chrome", "firefox", "webkit")):
        with harness.browser(pw, name) as browser:
            page = browser.new_page(device_scale_factor=2)
            page.route("https://map.test/**", files)
            page.goto("https://map.test/")
            page.evaluate("""async () => {
                const kept = await import("./minimap.js?kept"), canvas = document.querySelector("canvas");
                const panel = document.getElementById("minimap");
                let seed = 7;
                const random = n => (seed = seed * 16807 % 2147483647) % n;
                let round = 0;
                for (const [w,h,island] of [[64,64,false],[96,160,true],[128,64,false]]) {
                    const first = 9, cells = new Uint8Array(4*w*h+first);
                    cells.set([30,110,249,242,48,35,40,200,60]);
                    for (let i=0; i<w*h; i++) cells.set([random(256), i%w<w/3 ? 0 : 1+random(3), random(5) ? 0 : random(64), random(9) ? 0 : 254], first+4*i);
                    // Every second round happens while the map is hidden, one changes only the colours.
                    for (let step=0; step<14; step++) {
                        const rows = [0, h-1, random(h), random(h)];
                        for (let n=0; step && step!==9 && n<1+step; n++) {
                            const i = first + 4*(rows[random(4)]*w + [0,w-1,random(w)][random(3)]);
                            cells[i+1+random(3)] = [1+random(3), random(64), [24,10,21,254,255,0][random(6)]][random(3)];
                            if (cells[i+1]>3) cells[i+1]=0;
                        }
                        if (step===9) cells[4] ^= 99;
                        if (step%4===2) { panel.hidden = true; kept.mapOverview(w,h,cells,island); panel.hidden = false; continue; }
                        kept.mapOverview(w,h,cells,island);
                        if (step%4===3) cells[first] ^= 1, kept.mapOverview(w,h,cells,island);
                        const quick = canvas.toDataURL();
                        const fresh = await import("./minimap.js?"+ ++round);
                        fresh.mapOverview(w,h,cells,island);
                        if (quick !== canvas.toDataURL()) throw Error("Map differs: "+w+"x"+h+" step "+step);
                    }
                }
            }""")
            print(name, "minimap refresh passed")
