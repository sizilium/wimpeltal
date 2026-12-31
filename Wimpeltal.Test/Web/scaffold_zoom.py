"""Verify the physical resolution of the sawmill frame and neighbouring buildings at mobile zoom."""
import base64
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness

# Inspect one real draw batch. The size of the whole atlas alone says nothing
# about how many texels are actually available to an individual building.
PROBE = """
{
    const api = WebGL2RenderingContext.prototype;
    const allocate = api.texImage2D, draw = api.drawArraysInstanced, sizes = new WeakMap();
    api.texImage2D = function(...args) {
        if (args.length >= 9 && args[0] === this.TEXTURE_2D)
            sizes.set(this.getParameter(this.TEXTURE_BINDING_2D), [args[3],args[4]]);
        return allocate.apply(this,args);
    };
    api.drawArraysInstanced = function(mode,first,n,count) {
        const p = window.siteProbe;
        if (p && !p.frame && n === 4 && count && this.canvas.id === 'game') {
            const tex = this.getParameter(this.TEXTURE_BINDING_2D);
            const size = sizes.get(tex);
            const buffer = this.getVertexAttrib(0, this.VERTEX_ATTRIB_ARRAY_BUFFER_BINDING);
            if (size && buffer && size[0] >= 512) {
                const old = this.getParameter(this.COPY_READ_BUFFER_BINDING);
                const d = new Float32Array(16 * count);
                this.bindBuffer(this.COPY_READ_BUFFER, buffer);
                try { this.getBufferSubData(this.COPY_READ_BUFFER, 0, d); }
                finally { this.bindBuffer(this.COPY_READ_BUFFER, old); }
                const program = this.getParameter(this.CURRENT_PROGRAM);
                for (let i = 0; i < d.length; i += 16) {
                    const key = d[i+8] + 'x' + d[i+9];
                    const kind = {'66x32':'frame', '70x34':'mill', '68x109':'castle'}[key];
                    if (!kind || ![1,5,17].includes(d[i+11])) continue;
                    const logical = this.getUniform(program, this.getUniformLocation(program,'atlasSize'));
                    const density = size[0]/logical[0];
                    const scale = density*({1:1,5:2,17:4}[d[i+11]]);
                    p[kind] = {scale, size, x:d[i+4]*density, y:d[i+5]*density, rect:Array.from(d.slice(i,i+4))};
                    if (kind !== 'frame') continue;
                    const previous = this.getParameter(this.READ_FRAMEBUFFER_BINDING);
                    const fb = this.createFramebuffer();
                    this.bindFramebuffer(this.READ_FRAMEBUFFER,fb);
                    this.framebufferTexture2D(this.READ_FRAMEBUFFER,this.COLOR_ATTACHMENT0,this.TEXTURE_2D,tex,0);
                    const w=66*scale, h=32*scale, pixels = new Uint8Array(w*h*4);
                    this.readPixels(p.frame.x,p.frame.y,w,h,this.RGBA,this.UNSIGNED_BYTE,pixels);
                    this.bindFramebuffer(this.READ_FRAMEBUFFER,previous);
                    this.deleteFramebuffer(fb);
                    const canvas=document.createElement('canvas');
                    canvas.width=w;canvas.height=h;
                    const ctx = canvas.getContext('2d');
                    for (let j=0;j<pixels.length;j+=4) {
                        if (!pixels[j+3]) continue;
                        for (let k=0;k<3;k++) pixels[j+k]=Math.min(255, Math.round(pixels[j+k]*255/pixels[j+3]));
                    }
                    ctx.putImageData(new ImageData(new Uint8ClampedArray(pixels.buffer),w,h),0,0);
                    const zoom=document.createElement('canvas');
                    zoom.width=330;zoom.height=160;
                    zoom.getContext('2d').drawImage(canvas,0,0,330,160);
                    window.preview=zoom.toDataURL();
                }
            }
        }
        return draw.call(this,mode,first,n,count);
    };
}
"""

def check(browser, url, name, quality, out):
    page = browser.new_page(viewport=dict(width=844,height=390),has_touch=True,device_scale_factor=2,
        user_agent="Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Version/18.0 Mobile/15E148 Safari/604.1")
    page.set_default_timeout(18000)
    page.add_init_script(PROBE)
    page.add_init_script(f"""localStorage.setItem("wimpeltal.graphics", "{quality}");
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        Object.defineProperty(navigator,'maxTouchPoints',{{value:5}});""")
    q = page.locator
    page.goto(url,wait_until='domcontentloaded')
    q('#front-menu [data-menu=missions]').tap(timeout=90000)
    q('#touch-start').tap()
    q('#game-hud').wait_for()
    assert page.evaluate("window.wimpeltalDevice.mobile")
    def site(key):
        x,y=page.evaluate("""key => {
            for(let r=0;r<125;r+=4)
                for(let a=0;a<6.28;a+=r?4/r:7) {
                    const x=Math.round(480+r*Math.cos(a)),y=Math.round((key==='BuildLarge'?368:290)+r*Math.sin(a));
                    if(DotNet.invokeMethod("Wimpeltal.Web","TooltipKey",x,y)===key) {
                        const c=document.querySelector('#game'),b=c.getBoundingClientRect();
                        const k=(getComputedStyle(c).objectFit==='cover'?Math.max:Math.min)(b.width/960,b.height/640);
                        return [b.x+b.width/2+(x-480)*k,b.y+b.height/2+(y-320)*k];
                    }
                }
        }""",key)
        page.touchscreen.tap(x,y)
        page.wait_for_timeout(400)
        if not q('[data-hub=construction]').is_visible() and (key!='BuildCastle' or q('#game-hud').get_attribute('data-castle')!='true'):
            q('[data-hud=build]').tap()
    tag=f"{name}-{quality}"
    try:
        site('BuildCastle')
        q('#game-hud[data-castle=true]').wait_for()
        if q('[data-hud=sites]').get_attribute('aria-pressed')!='true':
            q('[data-hud=sites]').tap()
        q('[data-hud=sites][aria-pressed=true]').wait_for()
        page.evaluate("window.siteProbe={}")
        site('BuildLarge')
        if not q('[data-build=Sawmill]').is_visible():
            q('.build-tabs button').nth(1).tap()
        q('[data-build=Sawmill]').tap()
        page.wait_for_function('siteProbe.frame && window.preview')
        result=page.evaluate("siteProbe")
        print(tag,result,flush=True)
        (out/f"{tag}.png").write_bytes(base64.b64decode(page.evaluate("preview.split(',')[1]")))
        assert result['frame']['scale']==(2 if quality=='low' else 4), result
        assert result['mill']['scale']==result['castle']['scale']==(4 if quality=='high' else 2), result
    except Exception:
        page.screenshot(path=out/f"{tag}-failure.png")
        raise
    finally:
        page.close()

if __name__=='__main__':
    folder, out = map(Path,sys.argv[1:3])
    out.mkdir(exist_ok=True,parents=True)
    with harness.serve(folder) as url,sync_playwright() as pw:
        for name in sys.argv[3:] or ['chrome','firefox']:
            with harness.browser(pw,name) as browser:
                for quality in ['medium','low','high']:
                    check(browser,url,name,quality,out)
                # Compare the pixels as well as the advertised slot scale.
                images = [(out / f"{name}-{q}.png").read_bytes() for q in ("low", "medium", "high")]
                assert images[0] != images[1] == images[2], name
