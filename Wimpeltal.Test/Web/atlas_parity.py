"""Compare complete RGBA atlases on a normal driver and the 2048 Android path.

Usage: py -E -X utf8 atlas_parity.py <baseline> <candidate> <output> chrome firefox
Use two copies of the same package for an isolated paging regression test.
"""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness

# Read textures back in logical order. Copy the interior of each page to
# its original coordinates. Then check each overlap against its neighbour.
PROBE = r"""
(() => {
    const limit = LIMIT;
    Object.defineProperties(navigator, {
        platform: {value:"Linux armv8l"}, deviceMemory:{value:2},
        hardwareConcurrency:{value:4}, maxTouchPoints:{value:5}
    });
    localStorage.setItem("wimpeltal.graphics", "low");
    localStorage.setItem("wimpeltal.productionGuideSeen","1");
    const gl = WebGL2RenderingContext.prototype, get=gl.getParameter, sheets=[];
    gl.getParameter=function(k){return k===this.MAX_TEXTURE_SIZE ? limit : get.call(this,k)};
    for (const op of ["texImage2D","texStorage3D","texImage3D"]) {
        const send=gl[op];
        gl[op]=function(...a) {
            const array=op!=="texImage2D";
            if (this.canvas.id==="game" && (array || a.length>=9)) {
                const handle=get.call(this,array?this.TEXTURE_BINDING_2D_ARRAY:this.TEXTURE_BINDING_2D);
                const [w,h]=a.slice(3,5);
                if (w>limit || h>limit) throw Error("oversized atlas");
                sheets.push({handle,w,h,array,n:array?a[5]:1});
            }
            return send.apply(this,a);
        }
    }
    window.readAtlases=async()=>{
        const g=document.getElementById("game").getContext("webgl2");
        const fb=g.createFramebuffer(), previous=get.call(g,g.READ_FRAMEBUFFER_BINDING);
        const info=[];
        for(const {handle,w,h,array,n} of sheets.slice()) {
            // Infer the original, possibly odd dimensions from the direct
            // upload on the reference device, never from the page offsets.
            const full=n===1?[w,h]:window.referenceSize;
            const [width,height]=full, result=new Uint8Array(width*height*4);
            const cols=n===1?1:Math.ceil(width/(limit-2));
            const rows=n===1?1:Math.ceil(height/(limit-2));
            const sw=Math.ceil(width/cols), sh=Math.ceil(height/rows);
            const pad=n===1?0:1;
            if(cols*rows!==n||w!==sw+2*pad||h!==sh+2*pad)throw Error("bad page dimensions");
            g.bindFramebuffer(g.READ_FRAMEBUFFER,fb);
            const pixels=new Uint8Array(w*h*4), edges=[];
            for(let layer=0;layer<n;layer++) {
                if(array)g.framebufferTextureLayer(g.READ_FRAMEBUFFER,g.COLOR_ATTACHMENT0,handle,0,layer);
                else g.framebufferTexture2D(g.READ_FRAMEBUFFER,g.COLOR_ATTACHMENT0,g.TEXTURE_2D,handle,0);
                g.readPixels(0,0,w,h,g.RGBA,g.UNSIGNED_BYTE,pixels);
                const x=layer%cols*sw,y=Math.floor(layer/cols)*sh;
                if(!pad)result.set(pixels);
                else for(let j=0;j<h;j++){
                    const gy=y+j-pad;
                    if(gy<0||gy>=height)continue;
                    const k=4*(j*w+pad);
                    if(j>0&&j<h-1)
                        result.set(pixels.subarray(k,k+4*Math.min(sw,width-x)),4*(gy*width+x));
                    for(let i=0;i<w;i+=(j===0||j===h-1?1:w-1)){
                        const gx=x+i-pad;
                        if(gx<0||gx>=width)continue;
                        const p=4*(j*w+i);
                        edges.push([4*(gy*width+gx),pixels.slice(p,p+4)]);
                    }
                }
            }
            g.bindFramebuffer(g.READ_FRAMEBUFFER,previous);
            if(g.getError()!==g.NO_ERROR)throw Error("readback error");
            for(const [start,px] of edges)
                if(px.some((channel,i)=>channel!==result[start+i]))throw Error("filter edge mismatch");
            const hash=new Uint8Array(await crypto.subtle.digest("SHA-256",result));
            info.push([width,height,Array.from(hash).join(".")]);
        }
        g.deleteFramebuffer(fb);
        return info.sort((a,b)=>a[0]-b[0]||a[1]-b[1]||a[2].localeCompare(b[2]));
    };
})();
"""

def check(browser, name, folder, out, reference=None):
    cap = 2048 if reference else 4096
    with harness.serve(folder) as url:
        page = browser.new_page(viewport={"width":1024,"height":768}, has_touch=True,
            device_scale_factor=1, locale="de-CH",
            user_agent="Mozilla/5.0 (Linux; Android 8.1; Tablet) AppleWebKit/537.36 Chrome/119")
        page.add_init_script(PROBE.replace("LIMIT",str(cap)))
        watch = harness.Guard(page)
        page.set_default_timeout(50000)
        q = page.locator
        tag = f"{name}-{cap}"
        try:
            page.goto(url, wait_until="domcontentloaded")
            q("#front-menu:visible").wait_for(timeout=120000)
            if reference:
                large = [r[:2] for r in reference if max(r[:2])>cap]
                assert len(large)==1, large
                page.evaluate("s=>window.referenceSize=s",large[0])
            result = page.evaluate("readAtlases()")
            print(tag,[(r[0],r[1]) for r in result],flush=True)
            assert len(result)>=10
            q("[data-menu=missions]").tap()
            q("#touch-start").tap()
            q("#game-hud").wait_for()
            def tap_site(key):
                x,y=page.evaluate("""key=>{
                    for(let r=0;r<125;r+=4)for(let a=0;a<6.28;a+=r?4/r:7){
                        const x=Math.round(480+r*Math.cos(a)),y=Math.round((key==='BuildLarge'?368:290)+r*Math.sin(a));
                        if(DotNet.invokeMethod("Wimpeltal.Web","TooltipKey",x,y)===key){
                            const canvas=document.querySelector('#game'),b=canvas.getBoundingClientRect();
                            const scale=(getComputedStyle(canvas).objectFit==='cover'?Math.max:Math.min)(b.width/960,b.height/640);
                            return [b.x+b.width/2+(x-480)*scale,b.y+b.height/2+(y-320)*scale];
                        }
                    }
                }""",key)
                page.touchscreen.tap(x,y)
                page.wait_for_timeout(500)
                if not q('[data-hub=construction]').is_visible() and (key!='BuildCastle' or q('#game-hud').get_attribute('data-castle')!='true'):
                    q('[data-hud=build]').tap()
            tap_site("BuildCastle")
            q("#game-hud[data-castle=true]").wait_for()
            if q("[data-hud=sites]").get_attribute("aria-pressed")!="true":
                q("[data-hud=sites]").tap()
            tap_site("BuildLarge")
            if not q("[data-build=Sawmill]").is_visible():
                q(".build-tabs button").nth(1).tap()
            q("[data-build=Sawmill]").tap()
            page.wait_for_timeout(2200)
            page.screenshot(path=out/f"{tag}.png")
            assert page.evaluate("document.querySelector('#game').getContext('webgl2').getError()===0")
            watch.check(tag)
            return result
        except Exception:
            page.screenshot(path=out/f"{tag}-error.png")
            print(watch.errors,watch.console[-4:])
            raise
        finally:
            page.close()

if __name__=="__main__":
    base,candidate,output=map(Path,sys.argv[1:4])
    output.mkdir(parents=True,exist_ok=True)
    with sync_playwright() as pw:
        for name in sys.argv[4:] or ("chrome","firefox"):
            with harness.browser(pw,name) as browser:
                a=check(browser,name,base,output)
                b=check(browser,name,candidate,output,a)
                assert a==b,[(i[:2],j[:2]) for i,j in zip(a,b) if i!=j]
                print(name,"all atlases identical",flush=True)

