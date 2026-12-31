"""Exercise the menu panorama in isolation, independent of title and aspect ratio."""
from pathlib import Path
import sys
import harness
from playwright.sync_api import sync_playwright


def check(browser, url, out, engine):
    page = browser.new_page(viewport={"width": 1536, "height": 1024})
    guard = harness.Guard(page)
    requests = []
    page.on("request", lambda r: requests.append(r.url) if "menu-walkers.webp" in r.url else None)
    page.route("**/walk-test.html", lambda r: r.fulfill(content_type="text/html", body="""
    <style>body{margin:0;background:url(menu-landscape.webp)}</style>
    <script type="module">
    import {menuValley} from './menu-valley.js';
    let next;
    window.requestAnimationFrame = f => { next = f; return 1 };
    window.cancelAnimationFrame = () => next = null;
    window.running = false;
    window.refresh = menuValley(document.body,()=>window.running);
    let time=100;
    window.step = (n=1) => {
        for(let i=0;i<n;++i) next(time+=50);
    };
    </script>"""))
    page.goto(url.rstrip("/")+"/walk-test.html")
    page.wait_for_function("typeof refresh==='function'", polling=50)
    assert not requests
    page.emulate_media(reduced_motion="reduce")
    page.evaluate("running=true; refresh()")
    assert not requests
    page.emulate_media(reduced_motion="no-preference")
    page.wait_for_function("!matchMedia('(prefers-reduced-motion: reduce)').matches",polling=50)
    page.evaluate("refresh()")
    page.wait_for_function("!!document.querySelector('#valley-life')", polling=50)
    page.wait_for_function("performance.getEntriesByType('resource').some(e=>e.name.includes('menu-walkers.webp'))", polling=50)
    assert len(requests)==1
    page.wait_for_function("""() => {
        step();
        const c = document.querySelector('#valley-life').getContext('2d');
        return c.getImageData(480,760,135,80).data.some((v,i)=>i%4===3 && v>150);
    }""",polling=50,timeout=5000)
    # The lavender can sway, but the sunlit rock below the apple basket stays fixed.
    assert page.evaluate("""() => {
        const c = document.querySelector('#valley-life').getContext('2d');
        const painted = (x,y,w,h) => c.getImageData(x,y,w,h).data.some((v,i)=>i%4===3 && v);
        return !painted(141,719,60,28) && painted(110,720,22,28);
    }""")
    # A full stride, the village tree, the crest of the bridge and the second pair.
    for index, frames in enumerate((0,5,5,5,5,235,214,1060)):
        page.evaluate("n=>step(n)",frames)
        page.screenshot(path=out/f"{engine}-walk-{index}.png",clip=dict(x=140,y=620,width=1340,height=245))
    page.evaluate("running=false;refresh()")
    assert not page.locator("#valley-life").count()
    guard.check("walkers")
    page.close()


if __name__=="__main__":
    out=Path(sys.argv[1])
    out.mkdir(exist_ok=True,parents=True)
    with harness.serve(harness.ROOT/"Wimpeltal.Web/wwwroot") as url,sync_playwright() as pw:
        for engine in sys.argv[2:] or ("chrome","firefox"):
            with harness.browser(pw,engine) as browser:
                check(browser,url,out,engine)
            print(engine,"walk cycle, motion preference and menu teardown passed")
