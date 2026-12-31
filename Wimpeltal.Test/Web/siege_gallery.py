"""Export the actual web paintings, their untrimmed local origins and reference grids."""
import argparse
import base64
import json
import re
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

root = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("web")
parser.add_argument("output",type=Path)
args = parser.parse_args()
out = args.output
out.mkdir(parents=True,exist_ok=True)

def read(name):
    return (root / name).read_text(encoding="utf-8-sig")

def section(text,start,end):
    return text.split(start,1)[1].split(end,1)[0]

# The frame IDs and the campaign trades are ordered by the game, not by atlas rows.
types = re.findall(r"\b[A-Za-z]+\b",section(read("Wimpeltal.Core/Building.cs"),"None = 0,","}"))
assert len(types)==30
keys = [x.strip().replace("CustomSprites.","") for x in section(
    read("Wimpeltal.Core/Render/RenderBuilding.cs"),"MapBuildingSprite = new uint[]","};").split("{")[1].split(",")][1:]
assets = read("Wimpeltal.Web/WebAssets.World.cs")
paint = section(read("Wimpeltal.Web/WebAssets.Painting.cs"),"var painting = id switch","};")
paint = paint.replace("(int)CustomSprites.","")
sheet = {name:(int(a),int(b)) for name,a,b in re.findall(r"(\w+) => \((\d+), (\d+)\)",paint)}
sheet.update({"0xb2":(16,0),"0xbc":(17,0)})
sizes = {}
for names,w,h in re.findall(r"((?:\w+ or )*\w+) => \((\d+), (\d+)\)",section(
        assets,"var (w, h) = id switch","};").replace("(int)CustomSprites.","")):
    for name in names.split(" or "):
        sizes[name]=(int(w),int(h))
sizes["0xbc"]=(48,60)
origins={"0xb2":(26,107)}
for key,name in [("ResidenceIndex","Residence"),("ArenaIndex","Arena")]:
    w,h,x,y=map(int,re.search(r"new Art\((\d+), (\d+), -(\d+), -(\d+)\)",assets.split("static Art "+name+"(")[1]).groups())
    sizes[key]=(w,h)
    origins[key]=(x,y)
facades=[]
for index,(name,key) in enumerate(zip(types,keys),1):
    if name in ("ToolMaker","Boatbuilder"):continue # disabled by Building.IsAvailable
    w,h=sizes[key]
    x,y=origins.get(key,(w//2,h-7))
    s,cell=sheet[key]
    facades.append(dict(kind=index,name=name,id=key,sheet=s,cell=cell,w=w,h=h,x=x,y=y,landmark=-1))
    if name=="Residence":
        facades.append(dict(facades[-1],name="ResidenceOccupied",cell=6,id="ResidenceOccupiedIndex"))
trades = dict(re.findall(r"new\((\d+), Works\.(\w+),",read("Wimpeltal.Core/CampaignProject.cs")))
for level,width,height in re.findall(r"(\d+)\s+=> new\((\d+), (\d+),",read("Wimpeltal.Core/Render/MonumentFacade.cs")):
    w,h,n=int(width),int(height),int(level)-5
    name=trades[level]
    facades.append(dict(kind=types.index(name)+1,name=name,id=5400+n,sheet=22,cell=n,w=w,h=h,
                         x=w//2,y=h-7,landmark=n))
assert len(facades)==55
sources={index:path for index,path in enumerate(json.loads(section(
    read("Wimpeltal.Web/wwwroot/sheet-grid.js"),"const sheetNames = ",";")))}
sources.update({23:"merchant.js",24:"bowyer.webp"})
for f in facades:
    f["asset"]=sources[f["sheet"]]
    f["file"]=("M%02d"%f["landmark"] if f["landmark"]>=0 else "%02d"%f["kind"])+"-"+f["name"]+".png"
(out/"Fassaden.json").write_text(json.dumps(facades,indent=2),encoding="utf-8")
(out/"Index.html").write_text("""<!DOCTYPE html><html lang="de"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Wimpeltal · Gebäudekoordinaten</title>
<style>
body{background:#25302a;color:#fff3cb;font:14px system-ui;margin:0}
header{position:sticky;top:0;z-index:1;background:#1d231f;padding:12px;font-size:16px}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(352px,1fr));gap:4px}
figure{margin:0;background:#344232;text-align:center;display:grid;align-items:end;gap:16px;padding:0 0 16px}
figcaption{align-self:start;background:#2a392e;padding:8px}div{position:relative;margin:auto;cursor:crosshair}
img{display:block}i,b{position:absolute;background:#78eadd99;pointer-events:none}i{width:1px;height:100%;top:0}
b{height:1px;width:100%;left:0}output{font:15px monospace;color:#a4f9ff;margin-left:1em}
button{margin-right:.5em}small{display:block;color:#cedbb9}
</style>
<header><button>Alle</button><button>Gebäude</button><button>Sonderbauten</button><output>Punkt im Bild wählen</output></header>
<main></main><script>
const entries=ENTRIES;
const main=document.querySelector("main"),out=document.querySelector("output");
let locked=false;
for(const f of entries){
    const tile=document.createElement("figure");
    tile.dataset.special=f.landmark>=0;
    tile.innerHTML='<figcaption>'+(f.landmark>=0?'M'+f.landmark+' · ':'')+f.kind+' '+f.name+
        ' · '+f.w+'×'+f.h+'<small>'+f.asset+' · '+f.cell+'</small></figcaption>'+
        '<div><img draggable="false" src="'+f.file+'"><i></i><b></b></div>';
    const el=tile.querySelector('div'),x=el.querySelector('i'),y=el.querySelector('b');
    const zero=()=>{x.style.left=f.x*4+'px';y.style.top=f.y*4+'px'};
    zero();
    function move(e){
        const r=el.getBoundingClientRect(),dx=Math.round((e.clientX-r.left)/4)-f.x,dy=Math.round((e.clientY-r.top)/4)-f.y;
        x.style.left=(dx+f.x)*4+'px';y.style.top=(dy+f.y)*4+'px';
        out.textContent=tile.querySelector('figcaption').firstChild.nodeValue+'  ('+dx+', '+dy+')';
    }
    el.onpointermove=e=>{if(!locked)move(e)};
    el.onpointerleave=()=>{if(!locked)zero()};
    el.onclick=e=>{locked=!locked;move(e)};
    main.appendChild(tile);
}
document.querySelectorAll("button").forEach((button,j)=>button.onclick=()=>{
    locked=false;
    for(const tile of main.children)tile.style.display=!j||tile.dataset.special===String(j===2)?'':'none';
});
</script></html>""".replace("ENTRIES",json.dumps(facades)),encoding="utf-8")

with harness.package_url(args.web) as url, sync_playwright() as pw:
    with harness.browser(pw,"chrome",executable_path=None) as browser:
        page=browser.new_page(viewport={"width":1024,"height":768},locale="de-CH")
        page.goto(url+"game-config.json")
        page.evaluate("localStorage.setItem('wimpeltal.graphics','high')")
        page.goto(url+"?lang=de",wait_until="domcontentloaded")
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length>0",timeout=90000)
        pixels=page.evaluate("""async entries=>{
            const {paintedSprite,millPixels}=await import('./wimpeltal.js');
            window.gallery=entries;
            return entries.map(f=>{
                const w=f.w*4,h=f.h*4, c=document.createElement("canvas");c.width=w;c.height=h;
                const p=f.sheet===17?millPixels(w,h,0):paintedSprite(f.sheet,f.cell,w,h,false);
                if(p.length!==w*h*4)throw Error(f.name+' '+p.length);
                const data=new ImageData(w,h);
                for(let i=0;i<p.length;i+=4){
                    data.data[i]=p[i+2];data.data[i+1]=p[i+1];data.data[i+2]=p[i];data.data[i+3]=p[i+3];
                }
                c.getContext("2d").putImageData(data,0,0);f.sprite=c;
                return c.toDataURL().split(",")[1];
            })
        }""",facades)
        for f,data in zip(facades,pixels):
            (out/f["file"]).write_bytes(base64.b64decode(data))
        for special in [False,True]:
            for grid in [False,True]:
                data=page.evaluate("""([special,grid])=>{
                    const list=gallery.filter(f=>(f.landmark>=0)===special);
                    const c=document.createElement("canvas"),w=368,h=special?430:482;
                    c.width=w*6;c.height=Math.ceil(list.length/6)*h;
                    const g=c.getContext("2d");
                    g.fillStyle="#344232";g.fillRect(0,0,c.width,c.height);
                    for(const [n,f] of list.entries()) {
                        g.save();g.translate((n%6)*w,Math.floor(n/6)*h);
                        g.fillStyle="#28342b";g.fillRect(1,1,w-2,35);
                        g.fillStyle="#fff7e2";g.font="bold 17px Arial";
                        g.fillText((special?'M'+f.landmark+' / ':'')+f.kind+' '+f.name,10,24);
                        g.font="15px monospace";g.textAlign="right";
                        g.fillText(f.w+'×'+f.h+'  '+f.x+','+f.y,w-9,24);
                        g.translate((w-f.sprite.width)/2, h-8-f.sprite.height);
                        g.drawImage(f.sprite,0,0);
                        if(grid){
                            g.translate(f.x*4,f.y*4);g.font="12px monospace";g.textAlign="center";
                            for(let i=-100;i<100;i+=5){
                                g.strokeStyle=i===0?"#54f9ff":(i%10?"#f4ffea36":"#f4ffea88");
                                g.beginPath();
                                if(i>=-f.x&&i<=f.w-f.x){
                                    g.moveTo(i*4,-f.y*4);g.lineTo(i*4,(f.h-f.y)*4);
                                    if(i%10===0){g.fillStyle="#ffffff";g.fillText(i,i*4,(f.h-f.y)*4+4)}
                                }
                                if(i>=-f.y&&i<=f.h-f.y){
                                    g.moveTo(-f.x*4,i*4);g.lineTo((f.w-f.x)*4,i*4);
                                    if(i%10===0){g.fillStyle="#ffffff";g.fillText(i,-f.x*4-11,i*4+4)}
                                }
                                g.stroke();
                            }
                        }
                        g.restore();
                    }
                    return c.toDataURL().split(",")[1]
                }""",[special,grid])
                name=("Sonderbauten" if special else "Gebaeude")+("-Raster" if grid else "")
                (out/(name+".png")).write_bytes(base64.b64decode(data))
        print(len(facades),"sprites and 4 overview panels",flush=True)
