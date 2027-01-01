"""Exercise real canvas artwork in a blank browser, independent of save data."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

root = Path(__file__).resolve().parents[2] / "Wimpeltal.Web" / "wwwroot"
with harness.package_url(str(root)) as url, sync_playwright() as p:
    for name in ("chrome", "firefox"):
        with harness.browser(p, name) as browser:
            page = browser.new_page()
            page.goto(url.rstrip("/") + "/work-arm.js")
            page.evaluate("""async () => {
                const {cargoPixels} = await import("./cargo.js");
                // Compare the horizontal projection without the carrier's arm.
                // Keep both ends in place while making cut boards wider than a log.
                const measure = good => {
                    const pixels = cargoPixels(good,-2,0,96,80);
                    let left=96,right=0,top=80,bottom=0;
                    for (let i=0;i<96*80;i++) if (pixels[4*i+3]>80) {
                        left=Math.min(left,i%96); right=Math.max(right,i%96);
                        top=Math.min(top,Math.floor(i/96)); bottom=Math.max(bottom,Math.floor(i/96));
                    }
                    return [right-left+1,bottom-top+1];
                };
                const logSize=measure(6), boardsSize=measure(7);
                if (boardsSize[1]<logSize[1]+3 || Math.abs(logSize[0]-boardsSize[0])>4)
                    throw Error("Plank and log proportions "+[boardsSize,logSize]);
                for (const good of [6,7,11]) {
                    const bounds=[];
                    for(let axis=0;axis<6;axis++){
                        const pixels=cargoPixels(good,-2-axis,0,96,80);
                        let left=96,right=0,top=80,bottom=0;
                        for(let y=0;y<80;y++) for(let x=0;x<96;x++)
                            if(pixels[4*(96*y+x)+3]>80){
                                left=Math.min(left,x);right=Math.max(right,x);
                                top=Math.min(top,y);bottom=Math.max(bottom,y);
                            }
                        if(left>=right || top>=bottom || left===0 || right===95 || top===0 || bottom===79)
                            throw Error("Empty or clipped skiff load "+good+"/"+axis+" "+[left,right,top,bottom]);
                        bounds.push(right-left-(bottom-top));
                    }
                    if(bounds[0]<=0 || bounds[3]>=0) throw Error("Load did not turn");
                }
                const {createVillage} = await import("./village.js");
                let uploads = 0, quads;
                const village = createVillage((id,w,h,d,pixels) => {
                    uploads++;
                    if (pixels.length !== w*h*4) throw Error("Incomplete village atlas");
                    for (const row of [0,1,2,3,4,10,11,12,13,14,15]) for (let frame=0;frame<12;frame++) {
                        let painted = 0;
                        for (let y=row*24*d;y<(row+1)*24*d;y++)
                            for (let x=frame*24*d;x<(frame+1)*24*d;x++)
                                if (pixels[(y*w+x)*4+3]) {
                                    if (row >= 10 && (x%(24*d) === 0 || y%(24*d) === 0 ||
                                        x%(24*d) === 24*d-1 || y%(24*d) === 24*d-1))
                                        throw Error("Clipped animal "+row+"/"+frame);
                                    painted++;
                                }
                        if (!painted) throw Error("Blank village pose "+row+"/"+frame);
                    }
                }, (id,count,height,data) => {
                    if (count*16 !== data.length || !data.every(Number.isFinite))
                        throw Error("Invalid village sprite batch");
                    quads = data.slice();
                });
                for (const aspect of [[390,844],[844,390],[1920,1080]]) {
                    const weather = () => village(125,1,...aspect,-.5,1,0,0,0,0,new Uint8Array());
                    weather();
                    const before = quads.slice();
                    weather();
                    if (before.length<32 || !before.every((v,i)=>v===quads[i]))
                        throw Error("Rain moves when paused");
                }
                for (const side of [-3,-2,-1,1,2,3]) for (let i=0;i<12;i++) {
                    const t = (i+.5)/12;
                    const poses = [0,1,2,3,4,5].flatMap(k=>[k,100,100,k===2?(t-1)*1.75:t,k===0||k===2?side:Math.sign(side),.05,1]);
                    village(10,3,960,640,.5,0,0,0,0,0,new Uint8Array(new Float32Array(poses).buffer));
                    if (quads.length!==17*16 || quads[5*16+4] !== (i+(side<0?1:0))*24)
                        throw Error("Missing encounter or skipped deer pose");
                    const row = Math.abs(side) === 1 ? 0 : Math.abs(side) === 2 ? 10 : 13;
                    if (quads[16+5] !== row*24 || quads[5*16+5] !== (row ? row+2 : 3)*24 ||
                        quads[16+8] !== Math.sign(side)*24) throw Error("Wrong dog or deer direction");
                }
                for (const [x,y,zoom] of [[300,180,1],[400,120,1],[520,140,2]]) {
                    village(125,zoom,900,600,0,0,1,x,y,360,new Uint8Array());
                    if(quads[0]+quads[2]/2!==x || quads[1]+quads[3]!==y || quads[2]!==360*zoom)
                        throw Error("Rainbow lost its world anchor");
                }
                if (uploads!==1) throw Error("Repeated village atlas upload");
                const {knightWardrobe,wardrobeRows} = await import("./knight-kit.js");
                const {landmarkMotion} = await import("./landmarks.js");
                const {rockMix} = await import("./massif.js");
                const {workshopPixels} = await import("./workshops.js");
                const sites = ("Baker Butcher Castle CoalMine Farm Fisher Forester Fortress GoldMine " +
                    "GoldSmelter IronMine Lumberjack Mill PigFarm Residence Sawmill SteelSmelter Stock " +
                    "StoneMine Stonecutter TrainingArena WeaponSmith").split(" ");
                for (const site of sites) {
                    let drawn = false;
                    for (const v of [0,1,2]) for (const frame of [0,6,12,18,23]) {
                        const a=workshopPixels(site,56,54,frame,24,v);
                        if (a.length > 4) drawn = true;
                    }
                    if (!drawn) throw Error("Missing building motion "+site);
                }
                // The gate is a single foreground sprite. No spectator pixels may
                // be baked into it or gate pixels into a cheering frame.
                const arena=await import("./work-TrainingArena.js");
                const stage=document.createElement("canvas");
                stage.width=400;stage.height=375;
                const ac=stage.getContext("2d");
                ac.fillStyle="#754216";ac.fillRect(0,0,400,375);
                arena.captureGate(stage,[0,0]);
                const people=workshopPixels("TrainingArena",70,49,10,24,2);
                const arch=workshopPixels("ArenaGate",70,49,0,1,0);
                if(!arch.length || arch[1]<19 || people[1]+people[3]>22)
                    throw Error("Spectators and gate must have separate depths");
                // Vacant houses retain the painted facade at world and icon scales.
                const {cottage,vacantHouse}=await import("./work-Residence.js");
                const civic=new Image();
                civic.src="./buildings-civic.webp";
                await civic.decode();
                const homes=document.createElement("canvas");
                homes.width=homes.height=1254;
                cottage(homes.getContext("2d"),civic,[33,802,380,1254]);
                for (const [w,h] of [[347,414],[152,184],[76,92]]) {
                    const house=document.createElement("canvas");
                    house.width=w; house.height=h;
                    const ctx=house.getContext("2d",{willReadFrequently:true});
                    ctx.drawImage(homes,33,802,347,414,0,0,w,h);
                    const before=ctx.getImageData(0,0,w,h).data;
                    vacantHouse(ctx,0,0,w,h);
                    const after=ctx.getImageData(0,0,w,h).data;
                    let changed=0;
                    for(let i=0;i<before.length;i++) if(before[i]!==after[i]) {
                        const y=Math.floor(i/(4*w))*414/h;
                        if(y<160 || y>216) throw Error("Vacancy changed roof or facade at "+[w,y,i,before[i],after[i]]);
                        changed++;
                    }
                    if(!changed) throw Error("Missing vacant shutters");
                }
                // Infeed and outfeed must both be empty in the base art.
                const mill=await import("./work-Sawmill.js");
                const plate=new Image();
                plate.src="./buildings-trades.webp";
                await plate.decode();
                // The oven is left of the bakery entrance. The animation
                // must never spill onto the full-height swinging leaf.
                const bakery=await import("./work-Baker.js");
                const sample=document.createElement("canvas");
                sample.width=390; sample.height=312;
                const oven=sample.getContext("2d",{willReadFrequently:true});
                for (const variant of [0,1,2]) for (const t of [0,.25,.5,.75]) {
                    oven.clearRect(0,0,390,312);
                    bakery.draw(oven,t,variant,390,312);
                    if (oven.getImageData(59,216,1,1).data[3]<96 ||
                        oven.getImageData(128,134,74,153).data.some((v,i)=>i%4===3 && v>0))
                        throw Error("Bakery fire outside the oven or over the entrance");
                }
                const bed=document.createElement("canvas");
                bed.width=560; bed.height=272;
                const bedCtx=bed.getContext("2d");
                bedCtx.drawImage(plate,358,501,532,246,0,0,560,272);
                mill.clearBed(bedCtx,[0,0,560,272]);
                const occupied=(x,y)=>bedCtx.getImageData(x,y,1,1).data[3]>128;
                if(occupied(125,187)||occupied(430,152)||!occupied(88,186))
                    throw Error("Sawmill idle bed or post");
                for (const v of [0,1,2]) {
                    for (const t of [.1,.78]) {
                        bedCtx.clearRect(0,0,560,272);
                        mill.draw(bedCtx,t,v,560,272);
                        if(occupied(125,187)!==(t<.5)||occupied(430,152)!==(t>.5))
                            throw Error("Sawmill feed "+v+" at "+t);
                    }
                }
                // A single stone travels on the trolley. The landing must be
                // clear until the load arrives and empty again on the next lap.
                for (let variant=0;variant<3;variant++) {
                    const landing=frame=>{
                        const a=workshopPixels("StoneMine",52,54,frame,24,variant);
                        let pale=0;
                        for(let i=4;i<a.length;i+=4) {
                            const n=(i-4)/4;
                            const x=(a[0]*4+n%(4*a[2]))*2;
                            const y=(a[1]*4+Math.floor(n/(4*a[2])))*2;
                            if(x>=164 && x<210 && y>362 && y<410 &&
                                a[i]>140 && a[i+1]>160 && a[i+2]>190 && a[i+3]>170) pale++;
                        }
                        return pale;
                    };
                    if(landing(9)>10 || landing(16)>10 || landing(23)<60 || landing(0)<60)
                        throw Error("Stone delivery overlaps a previous load "+variant);
                }
                // The upright copper can stays in both hands on the walk.
                // The spray starts at the rose and reaches the furrow only
                // after the can tips. The last drops land before the step.
                for(let frame=0;frame<24;frame++) {
                    const lean=frame>=4 && frame<=11 ? 2 : frame>=2 && frame<=13 ? 1 : 0;
                    const a=workshopPixels("Water",26,23,frame,24,lean);
                    let copper=0,water=0,ground=0;
                    for(let i=4;i<a.length;i+=4) {
                        if(a[i+3]<100) continue;
                        const pixel=(i-4)/4;
                        const x=a[0]+(pixel%(4*a[2]))/4;
                        const y=a[1]+Math.floor(pixel/(4*a[2]))/4;
                        if(x>=25.75 || y>=22.75) throw Error("Clipped watering pose "+frame);
                        if(x>16 && a[i+2]>140 && a[i+2]>a[i]+60) copper++;
                        if(x>20 && a[i]>140 && a[i]>a[i+2]+30) {
                            water++;
                            if(y>=20) ground++;
                        }
                    }
                    if(copper<60 || (water>0)!==(frame>=4 && frame<=13) ||
                        (frame>=6 && frame<=11 && !ground)) throw Error("Watering "+[frame,copper,water,ground]);
                }
                // Track the steel, independently of the hands and the shaft.
                for (let variant=0;variant<3;variant++) {
                    const path=[];
                    for(let frame=0;frame<24;frame++) {
                        const a=workshopPixels("Reap",26,23,frame,24,variant*3);
                        let x=0,y=0,n=0;
                        for(let i=4;i<a.length;i+=4) {
                            if(a[i+3]<160 || a[i]<170 || a[i]-a[i+2]<20) continue;
                            const pixel=(i-4)/4;
                            x+=a[0]+(pixel%(4*a[2]))/4;
                            y+=a[1]+Math.floor(pixel/(4*a[2]))/4;
                            n++;
                        }
                        if(!n) throw Error("Missing blade at "+frame);
                        path.push([x/n,y/n]);
                    }
                    if(path[0][0]<20 || path[12][0]>6 || path[6][1]<19 || path[18][1]>14)
                        throw Error("Incomplete harvest turn");
                    path.forEach(([x,y],i)=>{
                        const [u,v]=path[(i+1)%24];
                        if(Math.hypot(x-u,y-v)>4.5) throw Error("Blade jumped at "+i);
                    });
                }
                const gl = document.createElement("canvas").getContext("webgl2");
                const source = await (await fetch("./wimpeltal.js")).text();
                const program = gl.createProgram();
                for (const [name,kind] of [["vertex",gl.VERTEX_SHADER],["fragment",gl.FRAGMENT_SHADER]]) {
                    const shader = gl.createShader(kind);
                    gl.shaderSource(shader,source.split("const "+name+" = `")[1].split("`")[0]
                        .replace("${wardrobeRows}",wardrobeRows).replace("${landmarkMotion}",landmarkMotion).replace("${rockMix}",rockMix));
                    gl.compileShader(shader);
                    if (!gl.getShaderParameter(shader,gl.COMPILE_STATUS))
                        throw Error(gl.getShaderInfoLog(shader));
                    gl.attachShader(program,shader);
                }
                gl.linkProgram(program);
                if (!gl.getProgramParameter(program,gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
                for (const scale of [2,4]) {
                    const c = knightWardrobe(scale);
                    if (wardrobeRows < 25 || c.height !== wardrobeRows*18*scale) throw Error("Missing team variants");
                    const ctx = c.getContext("2d");
                    for (const rank of [2,3,4]) for (let view=0; view<12; view++) {
                        const crop = team => ctx.getImageData(view*16*scale,
                            (team*5+rank)*18*scale,16*scale,5*scale).data;
                        const red = crop(1);
                        if (!crop(0).some((v,i)=>i%4===2 && v>red[i]+30))
                            throw Error("Missing turquoise plume "+rank+"/"+view);
                        const palettes = new Set(Array.from({length:8},(_,t)=>crop(t).join(',')));
                        if (palettes.size !== 8) throw Error("Shared plume "+rank+"/"+view);
                    }
                }
                for (let v=0;v<3;v++) for (let frame=0;frame<8;frame++) {
                    const poses = ["GoldPour","SteelPour"].map(key => workshopPixels(key,26,23,frame,8,v));
                    for (const a of poses)
                        if (a.length < 100 || a[0]+a[2] > 26 || a[1]+a[3] > 23)
                            throw Error("Invalid smelting pose");
                    if (poses[0].length === poses[1].length && poses[0].every((n,i)=>n===poses[1][i]))
                        throw Error("Identical tools");
                }
                const {prepareWorkplace} = await import("./workplace.js");
                const {cropGrid} = await import("./sheet-grid.js");
                const host = document.createElement("div");
                document.body.append(host);
                const sheets = [];
                for (const [id,name] of [[0,"buildings-civic"],[14,"professions-alternate"],[15,"professions"]]) {
                    const image = new Image();
                    image.src = name+".webp";
                    await image.decode();
                    const c = document.createElement("canvas");
                    c.width=image.width; c.height=image.height;
                    const ctx=c.getContext("2d",{willReadFrequently:true});
                    ctx.drawImage(image,0,0);
                    const n=id?5:3;
                    const cells=cropGrid(image,n,n,false,(x,y,w,h)=>({
                        pixels:ctx.getImageData(x,y,w,h).data, stride:w, offset:0
                    }));
                    sheets[id]={image,cells};
                }
                for (const portrait of [1,-1]) for (const size of [96,192]) {
                    sheets.iconSize=size;
                    function render(status) {
                        prepareWorkplace("workplace",host,sheets,t=>t,method=>method==="SelectedMonument" ? null : [1,25,portrait,status]);
                        const icon=host.querySelector(".workplace-art canvas:last-child");
                        return icon.getContext("2d").getImageData(0,0,size,size).data;
                    }
                    const beginner=render(1), advanced=render(2);
                    let gold=0;
                    for(let i=0;i<advanced.length;i+=4)
                        if(advanced[i+1]-beginner[i+1]>40 && advanced[i]>190) gold++;
                    if(gold<40) throw Error("Missing headband");
                    if(!render(1).every((v,i)=>v===beginner[i])) throw Error("Leaking headband");
                }
            }""")
            print(name, "trade artwork passed")
