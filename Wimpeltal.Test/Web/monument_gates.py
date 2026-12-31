"""Inspect all 26 real landmark sprites and paths at maximum zoom.

Generate fixtures with EveryMonumentReceivesVisitorsAtItsOwnGate and
WIMPELTAL_MONUMENTS_DIR. Pass package, fixture folder and output folder.
"""
import os
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def inspect(browser, url, saves, folder, compact, missions):
    profile = "compact" if compact else "high"
    page = browser.new_page(viewport={"width": 960, "height": 640}, locale="de-CH",
                            has_touch=compact, device_scale_factor=1.5,
                            user_agent="Mozilla/5.0 (Linux; Android 8.1; Tablet) Chrome/119" if compact else None)
    guard = harness.Guard(page)
    motion = os.getenv("WIMPELTAL_MONUMENT_MOTION")
    if motion:
        # Inspect the actual façade, including the clock used by the shader.
        # The two windmills additionally need a moving rotor at the right depth.
        page.add_init_script("""{
            const gl=WebGL2RenderingContext.prototype, upload=gl.bufferData;
            window.facades=new Map();
            gl.bufferData=function(target, bytes, usage, offset, length) {
                if(target===this.ARRAY_BUFFER && bytes instanceof Uint8Array && length%64===0){
                    const words=new Float32Array(bytes.buffer,bytes.byteOffset+(offset||0),length/4);
                    for(let i=0;i<words.length;i+=16){
                        const style=words[i+11];
                        if(style>=22 && style<48) facades.set(Math.floor(style)-22,words[i+7]);
                        if(words[i+7]===-203) facades.set(-1,words[i+6]);
                    }
                }
                return upload.apply(this,arguments);
            };
        }""")
    if compact:
        page.add_init_script("""Object.defineProperty(navigator,'deviceMemory',{value:2});
            Object.defineProperty(navigator,'hardwareConcurrency',{value:2});
            const api=WebGL2RenderingContext.prototype, read=api.getParameter;
            api.getParameter=function(id){return id===this.MAX_TEXTURE_SIZE ? 2048 : read.call(this,id)};""")
    page.add_init_script("""window.rgbaMiB=0;
        const gl=WebGL2RenderingContext.prototype;
        for(const name of ["texImage2D","texImage3D","texStorage3D"]){
            const original=gl[name];
            gl[name]=function(...args){
                if(name!=="texImage2D" || args.length===9 && args[6]===this.RGBA && args[7]===this.UNSIGNED_BYTE)
                    window.rgbaMiB+=args[3]*args[4]*(name==="texImage2D" ? 1 : args[5])/262144;
                return original.apply(this,args);
            };
        }""")
    page.route("**/__landmark/*", lambda route: route.fulfill(
        body=(saves / (str(int(route.request.url.split("/")[-1])) + ".save")).read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async ([quality,missions])=>{
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics",quality);
        const {withSaves}=await import("./storage.js");
        for(const id of missions){
            const bytes=new Uint8Array(await(await fetch("__landmark/"+id)).arrayBuffer());
            await withSaves("readwrite",store=>store.put(bytes,"House"+id+".save"));
        }
    }""", ["low" if compact else "high", missions])
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    for mission in missions:
        q("#front-menu [data-menu=load]").click(timeout=90000)
        q(f'[data-hub=load] button[data-slot="House{mission}"]').click(timeout=90000)
        q("#game-hud[data-castle=true]").wait_for(timeout=60000)
        page.keyboard.press("Home")
        page.wait_for_timeout(200)
        page.mouse.move(495, 320)
        for _ in range(10):
            page.mouse.wheel(0, -300)
            page.wait_for_timeout(55)
        page.mouse.click(170, 340)
        page.mouse.move(8, 340)
        page.wait_for_timeout(200)
        page.screenshot(path=folder / f"{profile}-{mission}.png",
                        clip={"x": 568, "y": 12, "width": 390, "height": 430})
        if motion:
            parts = [mission-5, -1] if mission in (6, 18) else [mission-5]
            start = page.evaluate("ids=>ids.map(id=>facades.get(id))", parts)
            page.wait_for_timeout(380)
            page.screenshot(path=folder / f"{profile}-{mission}-later.png",
                            clip={"x": 568, "y": 12, "width": 390, "height": 430})
            later = page.evaluate("ids=>ids.map(id=>facades.get(id))", parts)
            assert all(a is not None and b is not None and a != b for a,b in zip(start,later)), (mission,start,later)
            assert not page.evaluate('document.getElementById("game").getContext("webgl2").getError()')
        guard.check()
        q("[data-hud=game]").click()
        q("[data-action=ShowQuit]:visible").click()
        q("[data-action=QuitConfirm]:visible").click()
    print(profile, page.evaluate("window.rgbaMiB"), "MiB RGBA", flush=True)
    guard.check()
    page.close()


if __name__ == "__main__":
    package, fixtures, output = sys.argv[1:4]
    selection = list(map(int, sys.argv[4:])) or list(range(5, 31))
    Path(output).mkdir(parents=True, exist_ok=True)
    with harness.package_url(package) as address, sync_playwright() as pw, harness.browser(pw, "chrome") as chrome:
        for low in (False, True):
            inspect(chrome, address, Path(fixtures), Path(output), low, selection)
