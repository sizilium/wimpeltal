"""Benchmark the published WASM module and marker layout with disposable saves.

py -E -X utf8 advisor_cost.py <package> <advisor fixtures> <json>
"""
import json
from pathlib import Path
import sys
import harness
from advisor import prepare, quit_game, wait_for_tip
from playwright.sync_api import sync_playwright


def run(page, url, scenes):
    slots = ["Bewachung", "Boot", "Weg", "Traeger"]
    prepare(page, url, scenes, slots)
    page.evaluate("localStorage.setItem('wimpeltal.settings.advisor',JSON.stringify({value:true,rev:0,dirty:true}))")
    result = {}
    q = page.locator
    for name in slots:
        q("[data-menu=load]").tap()
        q(f'[data-hub=load] button[data-slot="{name}"]').tap(timeout=90000)
        q("#game-hud[data-castle=true]").wait_for(timeout=90000)
        page.wait_for_timeout(450)
        measurement = page.evaluate("""() => {
            const invoke = k => DotNet.invokeMethod('Wimpeltal.Web',k);
            const data = {};
            for (const k of ["AdvisorSites", "AdvisorHints"]) {
                const times = [];
                for (let i=0;i<35;i++) {
                    const start = performance.now(), list = invoke(k);
                    if (i>=5) times.push(performance.now()-start);
                    if (i===0 && k==="AdvisorHints") data.keys=list.map(x=>x.split(",")[0]);
                }
                times.sort((a,b)=>a-b);
                data[k]=[times[15],times[28],times[29]].map(x=>+x.toFixed(3));
            }
            return data;
        }""")
        print(name, measurement, flush=True)
        wait_for_tip(page)
        measurement.update(page.evaluate("""async() => {
            const el = HTMLCanvasElement.prototype, read = el.getBoundingClientRect;
            let layouts = 0, frames = 0, calls = 0;
            const orig = DotNet.invokeMethod;
            DotNet.invokeMethod = function(...a){
                if(a[1]==="AdvisorProgress") calls++;
                return orig.apply(this,a);
            };
            el.getBoundingClientRect = function() { layouts++;return read.call(this); };
            const since = performance.now();
            while(performance.now()-since<2400){
                await new Promise(resolve=>requestAnimationFrame(resolve));
                frames++;
            }
            el.getBoundingClientRect=read;
            DotNet.invokeMethod=orig;
            return {frames,layouts,calls,tip:document.querySelector("#advisor")?.dataset.key};
        }"""))
        result[name] = measurement
        print(name, measurement, flush=True)
        quit_game(page)
    return result


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw, harness.browser(pw, "chrome") as browser:
        p = browser.new_page(viewport=dict(width=390, height=844), locale="de-CH", has_touch=True)
        p.set_default_timeout(60000)
        Path(sys.argv[3]).write_text(json.dumps(run(p, url, Path(sys.argv[2])), indent=2))
