"""Moving siege markers on a stationary minimap, without a web build."""
import argparse
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

parser = argparse.ArgumentParser()
parser.add_argument("output", type=Path)
parser.add_argument("browser", nargs="?", default="chrome", choices=harness.BROWSERS)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
web = harness.ROOT / "Wimpeltal.Web/wwwroot"


def files(route):
    name = route.request.url.split("/")[-1]
    if name:
        route.fulfill(path=web / name)
    else:
        route.fulfill(content_type="text/html", body="""
        <link rel=stylesheet href="minimap.css"><div id=stage>
        <button data-hud=map></button><div id=minimap hidden style="width:240px;height:192px">
        <canvas></canvas><canvas></canvas></div></div>""")


with sync_playwright() as pw, harness.browser(pw, args.browser) as browser:
    page = browser.new_page(device_scale_factor=3)
    page.route("https://map.test/**", files)
    page.goto("https://map.test/")
    page.evaluate("""async () => {
        const {mapOverview, mapCamera, mapSiege} = await import("./minimap.js");
        const w = 64, h = 64, cells = new Uint8Array(4*w*h+6);
        cells.set([30,110,249,242,48,35]);
        for(let y=0; y<h; y++) for(let x=0; x<w; x++) {
            const i = 6 + 4*(y*w+x);
            cells.set([x<10 ? 130 : 133, x<12 ? 0 : x<43 ? 1 : 2, y===32 ? 1 : 0, 0], i);
            if (y===32 && x===32) cells[i+3]=24;
            if (y===32 && x===46) cells[i+3]=21;
            if (y===40 && x===38) cells[i+3]=11;
        }
        mapOverview(w,h,cells);
        mapCamera(true,32,32,21,14);
        const [terrain, overlay] = document.querySelectorAll('canvas');
        const ground = terrain.toDataURL();
        window.show = (...xyz) => {
            mapSiege(new Uint8Array(new Float32Array(xyz).buffer));
            if (ground !== terrain.toDataURL()) throw Error("Terrain was repainted");
        };
        window.check = (team,x,y) => {
            const {width:W,height:H} = overlay;
            const data=overlay.getContext("2d").getImageData(0,0,W,H).data;
            const px = Math.round(x*W/w), py = Math.round(y*H/h);
            for(let j=Math.max(0,py-19);j<Math.min(py+19,H);j++)
                for(let i=Math.max(0,px-19);i<Math.min(px+19,W);i++){
                    const k = 4*(j*W+i);
                    if(data[k+3]===255 && Math.abs(data[k]-cells[team*3])<2 &&
                       Math.abs(data[k+2]-cells[team*3+2])<2)return;
                }
            throw Error("Missing team "+team+" at "+x+"/"+y);
        };
        show(17,22,0,29,17,1,53,31,0,48,43,1);
        check(0,17,22); check(1,29,17); check(0,53,31); check(1,48,43);
    }""")
    panel = page.locator("#minimap")
    panel.screenshot(path=args.output / f"Tribock-{args.browser}.png")
    page.evaluate("""() => {
        show(-.25,22,0,45,-.2,1);
        check(0,0,22); check(0,64,22); check(1,45,0); check(1,13,64);
        show(63.75,22,0,13,63.8,1);
        check(0,0,22); check(0,64,22); check(1,45,0); check(1,13,64);
    }""")
    panel.screenshot(path=args.output / f"Naht-{args.browser}.png")
    page.evaluate("""() => {
        show(32,32,1); check(1,32,32);
        show();
        const c = document.querySelector("canvas+canvas");
        const data=c.getContext("2d").getImageData(0,0,c.width,c.height).data;
        for(let i=0;i<data.length;i+=4)
            if(data[i+3]===255 && (data[i]===30 || data[i]===242)) throw Error("Stale marker");
    }""")
    print("minimap siege:", args.browser, "passed")
