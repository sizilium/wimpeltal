"""Review paintFracture against the untrimmed 4x web paintings from siege_gallery.py."""
import argparse
import base64
import json
import re
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

root=Path(__file__).resolve().parents[2]
web=root/"Wimpeltal.Web/wwwroot"
parser=argparse.ArgumentParser()
parser.add_argument("gallery",type=Path)
parser.add_argument("output",type=Path)
args=parser.parse_args()
out=args.output
out.mkdir(parents=True,exist_ok=True)
entries=json.loads((args.gallery/"Fassaden.json").read_text(encoding="utf8"))
source=(web.parent/"BrowserSiegeArt.cs").read_text(encoding="utf-8-sig")
def cuts(name):
    group=source.split(name+" =")[1].split("];")[0]
    return [list(map(int,xyz)) for xyz in re.findall(r"\(\s*(-?\d+),\s*(-?\d+),\s*(\d+)\)",group)]
wall=cuts("wallCuts")
unique=cuts("monumentCuts")
assert len(wall)==31 and len(unique)==26 and len(entries)==55
for f in entries:
    f["cut"]=unique[f["landmark"]] if f["landmark"]>=0 else wall[f["kind"]]
    f["stages"]={24:5,22:3,21:2,11:2}.get(f["kind"],1)
def files(route):
    name=route.request.url.split("/")[-1]
    if not name:route.fulfill(body="<canvas></canvas>",content_type="text/html")
    elif name.endswith(".png"):route.fulfill(path=args.gallery/name)
    else:route.fulfill(path=web/name)
with sync_playwright() as pw:
    with harness.browser(pw,"chrome",executable_path=None) as browser:
        page=browser.new_page()
        page.route("https://art.test/**",files)
        page.goto("https://art.test/")
        stats=page.evaluate("""async entries=>{
            const {paintFracture}=await import("./siege-art.js");
            const stats=[];
            window.samples=entries;
            for(const f of entries) {
                const image=new Image();image.src=f.file;await image.decode();
                const W=image.width,H=image.height;
                if(W!==4*f.w||H!==4*f.h)throw Error(f.name);
                f.images=[image];
                const base=document.createElement("canvas");base.width=W;base.height=H;
                const g=base.getContext("2d",{willReadFrequently:true});g.drawImage(image,0,0);
                const original=g.getImageData(0,0,W,H).data;
                for(let stage=1;stage<=f.stages;stage++){
                    const canvas=document.createElement("canvas");canvas.width=W;canvas.height=H;
                    const c=canvas.getContext("2d",{willReadFrequently:true});
                    c.drawImage(image,0,0);c.globalCompositeOperation="source-atop";
                    c.setTransform(4,0,0,4,4*f.x,4*f.y);
                    paintFracture(c,f.kind,f.landmark,stage,...f.cut);
                    const data=c.getImageData(0,0,W,H).data;
                    let changes=0,leaks=0,painted=0;
                    for(let i=0;i<data.length;i+=4){
                        if(original[i+3]===0&&data[i+3])leaks++;
                        if(original[i+3]>127){
                            painted++;
                            if(Math.abs(data[i]-original[i])+Math.abs(data[i+1]-original[i+1])+Math.abs(data[i+2]-original[i+2])>60)changes++;
                        }
                    }
                    if(leaks||!changes)throw Error(f.name+" "+stage+" "+changes+" "+leaks);
                    stats.push({name:f.file,stage,painted,changes,leaks});
                    f.images.push(canvas);
                }
            }
            return stats;
        }""",entries)
        (out/"Vergleich.json").write_text(json.dumps(stats,indent=2),encoding="utf8")
        for name,mode,factor in [("Gebaeude","normal",4),("Sonderbauten","special",4),("Stufen","stages",4),
                                  ("Kontrolle","all",2),("Karte","all",1)]:
            data=page.evaluate("""([mode,s])=>{
                const stages=mode==="stages";
                const list=stages?samples.filter(f=>f.stages>1).sort((a,b)=>b.stages-a.stages):
                    samples.filter(f=>mode==="all"||(f.landmark>=0)===(mode==="special"));
                const columns=stages?6:mode==="all"?8:6,cell=90*s+6;
                const rows=stages?list.map(f=>f.images.map((_,n)=>[f,n])):[];
                if(!stages)for(let n=0;n<list.length;n+=columns)rows.push(list.slice(n,n+columns).map(f=>[f,1]));
                const heights=rows.map(row=>Math.max(...row.map(([f])=>f.h))*s+34);
                const canvas=document.createElement("canvas");canvas.width=cell*columns;
                canvas.height=heights.reduce((t,h)=>t+h,0);
                const c=canvas.getContext("2d");c.fillStyle="#283f29";c.fillRect(0,0,canvas.width,canvas.height);
                let y=0;
                for(const [j,row] of rows.entries()) {
                    for(const [i,[f,n]] of row.entries()){
                        const x=i*cell,h=heights[j];
                        c.fillStyle="#516d3e";c.fillRect(x+1,y+1,cell-2,h-2);
                        c.fillStyle="#273927";c.fillRect(x+1,y+1,cell-2,23);
                        c.fillStyle="#fff0c9";c.font=(s===1?11:15)+"px Arial";
                        const id=f.landmark>=0?"M"+f.landmark:f.kind;
                        c.fillText(id+" "+(s===1?f.name.slice(0,8):f.name)+(stages?" · "+n:""),x+5,y+17);
                        c.drawImage(f.images[n],x+(cell-f.w*s)/2,y+h-5-f.h*s,f.w*s,f.h*s);
                    }
                    y+=heights[j];
                }
                return canvas.toDataURL().split(",")[1];
            }""",[mode,factor])
            (out/(name+".png")).write_bytes(base64.b64decode(data))
        print(len(stats),"non-empty damage stages, no leaks")
