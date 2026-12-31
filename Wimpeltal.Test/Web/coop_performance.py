"""Compare real WebAssembly 3v3 and 4v4 replays on a constrained tablet profile.

py -E -X utf8 Wimpeltal.Test/Web/coop_performance.py publish/web OUTPUT --throttle 4
The local seats found castles. The computer seats develop normally. This isolates
rendering and simulation from network delay. multi_coop.py tests the relay itself.
"""
import argparse
import json
import math
from pathlib import Path
import time

from playwright.sync_api import sync_playwright
import harness


def measure(browser, url, n, args, android=False):
    page = browser.contexts[0].new_page() if android else browser.new_page(has_touch=True, locale="de", viewport=dict(width=1133, height=744) if args.ipad else dict(width=1024, height=768),
                            user_agent="Mozilla/5.0 (iPad; CPU OS 17_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148" if args.ipad else "Mozilla/5.0 (Linux; Android 8.1; Tablet) AppleWebKit/537.36 Chrome/119")
    guard = harness.Guard(page)
    page.set_default_timeout(180000)
    page.add_init_script(f"window.cap={args.limit};" + """
    localStorage.setItem("wimpeltal.productionGuideSeen","1");
    localStorage.setItem("wimpeltal.graphics","auto");
    window.metrics={heap:0,rgba:0,max:0};
    const api=WebGL2RenderingContext.prototype, query=api.getParameter;
    if(cap) {
        Object.defineProperty(navigator,'deviceMemory',{value:2});
        Object.defineProperty(navigator,'hardwareConcurrency',{value:2});
        api.getParameter=function(k) {return k===this.MAX_TEXTURE_SIZE ? cap : query.call(this,k)};
    }
    const grow=WebAssembly.Memory.prototype.grow;
    WebAssembly.Memory.prototype.grow=function(...a) {
        const r=grow.apply(this,a);
        metrics.heap=Math.max(metrics.heap,this.buffer.byteLength/1048576);
        return r;
    };
    for(const key of ['texImage2D','texImage3D','texStorage3D']) {
        const fn=api[key];
        api[key]=function(...a) {
            const image=key==='texImage2D' && a.length===6;
            const w=image?a[5].width:a[3], h=image?a[5].height:a[4];
            if(cap && (w>cap || h>cap)) throw Error(key+' too large '+w+'x'+h);
            metrics.max=Math.max(metrics.max,w,h);
            if (!image && (key!=='texImage2D'||(a[6]===this.RGBA && a[7]===this.UNSIGNED_BYTE)))
                metrics.rgba+=w*h*(key==='texImage2D'?1:a[5])/262144;
            return fn.apply(this,a);
        };
    }
    """)
    try:
        start = time.monotonic()
        page.goto(url, wait_until="domcontentloaded")
        page.locator("[data-menu=new]").click()
        page.locator("#touch-start").wait_for()
        ready = time.monotonic()
        print(f"{n}v{n} menu ready in {ready-start:.1f}s",flush=True)
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0")
        state = page.evaluate("""([n,ticks,rule])=>{
            const call=window.callGame=(...a)=>DotNet.invokeMethod('Wimpeltal.Web',...a);
            const start=performance.now();
            const small=n===3 && rule>=32;
            if(!call('MultiplayerStartCoop',0,'8667715887436237',n,n,small ? 5 : n+3,Array(2*n).fill(20),
                     Array(n).fill(30),rule)) throw Error('start failed');
            const setup=performance.now()-start;
            const {sites}=call('MultiplayerDigest');
            for(const [i,site] of sites.entries()) call('MultiplayerStep',i,JSON.stringify([1,site]));
            for(let t=0;t<ticks;t+=5000)
                if(!call('MultiplayerStep',-1,String(Math.min(5000,ticks-t)))) throw Error('advance failed');
            const snap=call('MultiplayerDigest');
            // Centre the camera on the most developed AI realm.
            const target=snap.players.slice(n).sort((a,b)=>b.buildings-a.buildings)[0].flagSite;
            const rows=n===4?256:128, cols=small?128:256;
            const dy=(Math.floor(target/cols)-Math.floor(sites[0]/cols)+3*rows/2)%rows-rows/2;
            if(target>=cols*rows) throw Error('missing camera target');
            const point=[(target-sites[0]+65536+cols/2-Math.floor(dy/2))%cols,dy+rows/2];
            return {setup,hash:snap.hash,players:snap.players,tick:snap.tick,point};
        }""", [n, args.minutes*1500, args.ruleset])
        print(f"{n}v{n} opening played in {time.monotonic()-ready:.1f}s",flush=True)
        assert len(state["players"]) == n*2 and all(p["castle"] for p in state["players"]), state
        page.locator("[data-hud=map]").click()
        page.locator("#minimap").wait_for()
        assert page.evaluate("point=>callGame('VisitMapTile',...point)", state["point"])
        page.locator("[data-hud=map]").click()
        page.wait_for_timeout(800)
        page.screenshot(path=args.out / f"{n}v{n}.png")
        if args.throttle != 1:
            page.context.new_cdp_session(page).send("Emulation.setCPUThrottlingRate", {"rate":args.throttle})
        page.evaluate("""()=>{
            const original=DotNet.invokeMethod;
            DotNet.invokeMethod=function(app,key,...a) {
                const b=window.batch;
                if(key!=='Frame'||!b||b.samples.length>=b.count) return original.call(this,app,key,...a);
                const t=performance.now();
                b.start??=t;
                const target=Math.min(b.tick+200,Math.floor((t-b.start)/20));
                if(target>b.tick) {
                    const ok=original.call(this,app,'MultiplayerAdvance',JSON.stringify([[b.base+target,-1,null]]));
                    if(!ok)throw Error('clock rejected');
                    b.tick=target;
                }
                const step=performance.now()-t;
                if(b.pan) original.call(this,app,'TouchPan',b.samples.length<b.count/2?2:-2,1);
                const result=original.call(this,app,key,...a);
                const lag=Math.max(0,Math.floor((t-b.start)/20)-b.tick);
                b.samples.push({t,quality:a[0],step,lag,cost:performance.now()-t});
                return result;
            }
        }""")
        result=dict(team=n, minutes=args.minutes, rate=args.throttle, limit=args.limit,android=android,
                    menuSeconds=round(ready-start,2), setupMs=round(state["setup"]), hash=state["hash"],
                    buildings=sum(p["buildings"] for p in state["players"]),
                    people=sum(p["serfs"] for p in state["players"]))
        for name in ("stationary","pan"):
            page.evaluate("""([count,pan])=>{window.batch={count,pan,samples:[],tick:0,
                               base:callGame("MultiplayerDigest").tick}}""", [args.frames,name=="pan"])
            try:
                page.wait_for_function("batch.samples.length===batch.count",polling=250)
            except Exception:
                print(page.evaluate("({n:batch.samples.length,last:batch.samples.slice(-3)})"),flush=True)
                raise
            rows=page.evaluate("batch.samples")
            assert all(x["quality"]==0 for x in rows)
            times=[b["t"]-a["t"] for a,b in zip(rows,rows[1:])]
            def p95(values):
                return round(sorted(values)[math.ceil(.95*len(values))-1],2)
            result[name]=dict(fps=round(1000*len(times)/sum(times),2),interval95=p95(times),
                              step95=p95([r["step"] for r in rows]),cost95=p95([r["cost"] for r in rows]),
                              maxLagMs=20*max(r["lag"] for r in rows),
                              gapsOver100=sum(t>100 for t in times))
            print(n,name,result[name],flush=True)
        result.update(page.evaluate("metrics"))
        print(json.dumps(result),flush=True)
        (args.out/f"{n}v{n}.json").write_text(json.dumps(result,indent=2),encoding="utf-8")
        assert 0<result["heap"] and 0<result["rgba"] and 0<result["max"]
        if args.limit:
            assert result["max"]<=args.limit
    finally:
        guard.check(f"{n}v{n}")
        page.close()


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package")
    parser.add_argument("out",type=Path)
    parser.add_argument("--limit",type=int,default=2048,choices=[2048,4096])
    parser.add_argument("--throttle",type=int,default=4,choices=range(1,9))
    parser.add_argument("--team",type=int,choices=(3,4),help="Only measure one of the two team sizes")
    parser.add_argument("--ipad",action="store_true")
    parser.add_argument("--ruleset",type=int,default=14)
    parser.add_argument("--minutes",type=int,default=20)
    parser.add_argument("--frames",type=int,default=120)
    args=parser.parse_args()
    if args.frames < 2 or args.minutes < 1:
        parser.error("need at least two frames and one opening minute")
    args.out.mkdir(parents=True,exist_ok=True)
    with harness.package_url(args.package) as url, sync_playwright() as pw:
        for n in ((args.team,) if args.team else (3,4)):
            with harness.browser(pw,"chrome") as browser:
                measure(browser,url,n,args)
