"""Exercise the actual Web drawing code with a simulated sequence, without loading WASM."""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


def run(browser, url):
    page = browser.new_page()
    page.goto(url + "garrison.css")
    page.set_content("<html><body></body></html>")
    page.evaluate("""async () => {
        const {createArchery,archerPortrait} = await import("./archery.js");
        const check = (condition, why) => { if(!condition) throw new Error(why); };
        const atlases=[];
        let parts=[];
        // Safari stretches a source rectangle that reaches past its picture.
        // Chrome only cuts it off, so look at the rectangles themselves.
        const outside=[], plain=CanvasRenderingContext2D.prototype.drawImage;
        CanvasRenderingContext2D.prototype.drawImage=function(image,...box) {
            const w=image.naturalWidth??image.width, h=image.naturalHeight??image.height;
            if(box.length===8 && (box[0]<-.01 || box[1]<-.01 || box[0]+box[2]>w+.01 || box[1]+box[3]>h+.01))
                outside.push([w,h,...box.slice(0,4)].join(" "));
            return plain.call(this,image,...box);
        };
        const sheets=[];
        const {sheetGrid,cropGrid}=await import('./sheet-grid.js');
        for(const [index,file] of [[16,'main-castle'],[25,'bow-galleries'],[11,'workers-directions'],[19,'workers-turn']]) {
            const image=new Image();
            image.src='./'+file+'.webp';
            await image.decode();
            sheets[index]={image,cells:[[0,0,image.width,image.height],[425,60,403,361],[950,0,180,417]]};
            if(index===11 || index===19) {
                const canvas=document.createElement("canvas");
                canvas.width=image.width;canvas.height=image.height;
                const c=canvas.getContext("2d",{willReadFrequently:true});
                c.drawImage(image,0,0);
                sheets[index].cells=cropGrid(image,...sheetGrid(index),false,(x,y,w,h)=>({
                    pixels:c.getImageData(x,y,w,h).data,stride:w,offset:0
                }));
            }
        }
        const upload=(id,w,h,d,bytes)=>{
            check(w<=2048 && h<=2048 && bytes.length===4*w*h, 'texture limits');
            if(h===502*d) {
                for(const [style,seats] of [[0,[[0,0]]],[1,[[0,0]]],[2,[[0,0],[44,6]]],[3,[[0,0],[38,2],[0,25],[42,27]]]]) {
                    for(const [x,y] of seats) {
                        const alpha=(front,dy)=>bytes[4*((244+64*front+(style===3?14:42)+y+dy)*d*w+
                            (96*style+25+x)*d)+3];
                        check(alpha(1,-8)<10 && alpha(1,-1)>220,'open firing bay above solid sill '+style);
                        if(style<2) check(alpha(0,-8)>220 && alpha(1,-31)<10,'recess and low roof '+style);
                    }
                }
            }
            atlases.push({w:w/d,h:h/d,d});
        };
        const render=(id,count,height,poses)=>{
            parts=[];
            const {w,h}=atlases.at(-1);
            for(let n=0;n<count;n++){
                const p=poses.slice(n*16,n*16+16);
                check(p.every(Number.isFinite),'finite pose');
                check(Math.min(p[4],p[4]+p[8])>=0 && Math.max(p[4],p[4]+p[8])<=w &&
                    p[5]>=0 && p[5]+p[9]<=h, 'texture bounds');
                parts.push(p);
            }
        };
        const {portraitsReady,bowFace,retainWorkerArt}=await import('./bow-portraits.js');
        await portraitsReady;
        retainWorkerArt(sheets);
        const {keepSettlers}=await import('./painted-settler.js');
        keepSettlers(sheets);
        sheets[11]=sheets[19]=null;
        const draw=createArchery(upload,render,sheets);
        // The civic painting has already been released on compact devices.
        for(const low of [true,false]) {
            for(let style=0;style<4;style++) for(let step=0;step<=24;step++) {
                const stage=Math.floor(step*100/24);
                parts=[];
                draw(1,540,low,new Float32Array([stage,300,200,.05,0,0,0,0,900,style===3?8:0,style===3?-34:0,0,0,0,0,0,style]));
                const frame=parts.filter(p=>p[5]>=372);
                if(style===3) {
                    if(step===24) {
                        check(!frame.length && parts.length===4,'both pairs of castle turrets');
                        for(const [x,y] of [[300,200],[338,202],[308,166],[350,168]]) {
                            check(parts.filter(p=>x>=p[0] && x<p[0]+p[2] && y>=p[1] && y<p[1]+p[3]).length===2,
                                'the archer stands between the two layers of a single turret');
                        }
                    } else {
                        const bay=Math.floor(step/6);
                        check(frame.length===1 && (frame[0][0]<300)===(bay%2===0) &&
                            (frame[0][1]<180)===(bay<2),'the scaffold follows the builder');
                        if(step<12)check(parts.every(p=>p[1]+p[3]<=191),'rear turrets first');
                    }
                    continue;
                }
                if(!step) {
                    check(parts.length===frame.length && new Set(frame.map(p=>p[5])).size>1,
                        'only a platform following the footprint before the first stroke');
                    continue;
                }
                if(step<4) check(frame.every(p=>p[5]>372),'partial scaffolding');
                else if(step<24) check(frame.length===(style===2?2:1) && frame[0][5]===372,'full scaffold');
                else check(!frame.length && parts.length===2 && parts[1][5]===308,'finished lookout');
                if(step===6) {
                    const walls=parts.filter(p=>p[5]<372);
                    check(walls[0][5]-244 < walls.find(p=>p[5]>=308)[5]-308,'rear wall first');
                    if(style>=2) check(walls.every(p=>p[4]-96*style<46),'first wing before second');
                }
            }
            for(let a=0;a<12;a++) for(let i=0;i<14;i++) {
                const side=a>3 && a<9?-1:1;
                const view=a<=3?a+3:a<=9?9-a:a-9;
                for(let rank=0;rank<3;rank++) {
                    const age=i<9?900:(i-9)*4;
                    draw(1,540,low,new Float32Array([-2,300,200,.05,a,i<8?i/8:-1,0xffc080,rank,age,0,0,96,0,0,0,0,0]));
                    const unit=parts.filter(p=>p[10]<.050015);
                    check(unit.length===4+(view<3?1:0)+(rank?1:0),'layers with empty quiver');
                    check(unit.every(p=>p[10]>.049),'no separate foot shadow');
                    check(Math.abs(unit[0][3]-11*.79)<.001,'field scale');
                    const hood=unit.find(p=>p[8]===side*10);
                    check(hood && hood[13]===Math.fround(192/255) && hood[14]===Math.fround(128/255),'team hood');
                    check(unit.every(p=>p===hood||p.slice(12,15).every(v=>v===1)),'neutral equipment');
                    check(unit.some(p=>p[4]===294+24*rank+(side<0?12:0) && p[5]===51+24*view),'rank tunic');
                    if(rank) check(unit.some(p=>p[8]===side*13 && p[5]===22*(rank-1)),'leather or steel');
                }
            }
            for(const a of [0,6]) for(let rank=0;rank<3;rank++) {
                const sign=a? -1 : 1;
                const fall=(age,ammo=4)=>{
                    parts=[];
                    draw(1,540,low,new Float32Array([-3,300,200,.05,a,-1,0xffc080,rank,age,0,0,0,0,ammo,0,0,0]));
                    return parts;
                };
                const body=fall(0).find(p=>p[8]===12*sign && p[9]===15);
                const atRest=fall(48), lying=atRest.find(p=>p[8]===12*sign && p[9]===15);
                const bow=atRest.find(p=>p[5]===216 && p[4]===(sign===1?192:216));
                check(lying && body && bow && (lying[0]-body[0])*sign<-11 && (bow[0]+bow[2]/2-lying[0]-lying[2]/2)*sign>24,
                    'separate backward fall and released bow');
                check(Math.abs(lying[6]-7)>1.4 && atRest.every(p=>p[7]===-201 && p[15]===1),
                    'landing rotation and solid equipment');
                check(atRest.some(p=>p[8]===10*sign && p[13]===Math.fround(192/255)), 'fallen team hood');
                check(atRest.some(p=>p[5]===438) && !fall(48,0).some(p=>p[5]===438),'only loaded quivers shed shafts');
                check(fall(77).every(p=>p[15]>.4 && p[15]<.6) && !fall(95).length,'fade all parts and expire');
            }
            const shot=(t,fire=0)=>{
                draw(1,540,low,new Float32Array([-1,300,200,.05,0,-1,0xffc080,0,t,0,0,96,0,5,fire,0,0]));
                return parts.find(p=>p[5]===438||p[5]===454);
            };
            check(!shot(11) && !shot(71),'release and impact duration');
            const start=shot(12),mid=shot(29),end=shot(44);
            check(start[0]<mid[0] && mid[0]<end[0] && mid[1]<start[1]-12 &&
                mid[1]<end[1]-12 && end[0]+8>386 && end[1]+8<193,'parabolic flight');
            check(start[5]!==end[5] && parts.some(p=>p[5]===486),'turn and wake');
            shot(45);
            check(parts.some(p=>p[5]===470) && parts.some(p=>p[4]===270),'splinters and flash');
            shot(69);
            check(parts.some(p=>p[5]===470 && p[15]<.1),'fade out');
            for(const age of [7,12,24,44,45,65]) {
                shot(age,1);
                check(parts.some(p=>p[11]===11) && parts.some(p=>p[5]===219),'ignited tip and glow');
                if(age>=24) check(parts.some(p=>p[5]===228),'embers');
                const combined=parts;
                const shotData=new Float32Array([-1,300,200,.05,0,-1,0xffc080,0,age,0,0,96,0,5,1,0,0]);
                check(draw(1,540,low,shotData,low,true),'shot above siege engine');
                const archer=parts;
                check(archer.length && archer.every(p=>p[10]<.07),'no glow before wood');
                shotData.fill(0);
                draw.arrows(540);
                check(parts.length && parts.every(p=>p[10]>.07),'no second archer above wood');
                check(JSON.stringify([...archer,...parts])===JSON.stringify(combined),'unmodified flight and impact');
                parts=[];
                draw.arrows(540);
                check(!parts.length,'no stale glow');
            }
            // The two fire arrows should remain individually readable at mid-flight.
            draw(1,540,low,new Float32Array([
                -1,300,200,.05,1,-1,0x04bcc4,0,29,0,0,76,37,5,1,0,1,1,
                -2,376,237,.05,-5,-1,0xda3321,1,29,0,0,-76,-37,4,1,0,1,1]));
            const pair=parts.filter(p=>p[5]===438 || p[5]===454);
            check(pair.length===2 && pair[0][1]>pair[1][1]+10,'separate return arc');
            draw(1,540,low,new Float32Array([
                -1,300,200,.05,1,-1,0x04bcc4,0,45,0,0,76,37,5,1,0,1,1,
                -2,376,237,.05,-5,-1,0xda3321,1,45,0,0,-76,-37,4,1,0,1,1]));
            const flashes=parts.filter(p=>p[4]===270 && p[5]===6);
            check(flashes.length===2 && flashes[0][0]+4<373 && flashes[0][1]+4>=234 &&
                flashes[1][1]+4===196,'impact in front of escort and on rail');
            const stride=phase=>{
                draw(1,540,low,new Float32Array([-2,300,200,.05,0,phase,0xffc080,0,10,0,0,96,0,5,0,0,0]));
                return parts.find(p=>p[8]===12 && p[9]===11)[4];
            };
            check(stride(0)!==stride(.375),'feet continue walking while aiming');
            // Track the painted layers, including the rear arm, during recovery.
            for(let a=0;a<12;a++) for(const kind of [-1,-2]) {
                const stance=(tick,fire,style=1)=>{
                    draw(1,540,low,new Float32Array([kind,300,200,.05,a,-1,0x04bcc4,2,tick,0,0,72,37,5,fire,0,style]));
                    const at=z=>parts.find(p=>Math.abs(p[10]-(.05+z*.000001))<.0000002);
                    const arms=at(8);
                    check((kind===-2)===!!at(1),'boots only on the road');
                    if(kind===-1 && tick>=67)check(!arms && !at(3),'resting arms behind the rail');
                    return [at(1)?.[1],at(6)[1],arms?.[1],arms && arms[4]+","+arms[5]];
                };
                const recovery=[12,16,20,25,32].map(t=>stance(t,0));
                check(new Set(recovery.map(p=>p[3])).size===5,'distinct follow-through poses');
                const base=stance(32,1), guard=stance(45,1), rested=stance(67,1);
                const lifted=recovery[0];
                check(base[0]===guard[0] && guard[1]>base[1]+1 &&
                    Math.abs((guard[2]-lifted[2])-(guard[1]-lifted[1]))<.001,'feet stay planted, arms follow cover');
                check(rested.join()===base.join(),'leave cover after fire exchange');
                if(kind===-1)for(let style=0;style<4;style++){
                    const idle=stance(900,0,style),aim=stance(11,0,style);
                    check(idle[1]>aim[1]+1 && idle[1]<192 && idle[1]>187,'peek over sill, rise to shoot');
                    check(aim[1]===lifted[1] && aim[2]===lifted[2],'steady hand at release');
                }
            }
            for(const burn of [20,12,3,1]) {
                draw(1,540,low,new Float32Array([100,300,200,.05,0,0,0,0,900,8,-34,0,0,0,0,burn,3]));
                const plume=parts.find(p=>p[11]===11);
                check(plume && plume[2]===24 && plume[13]===20-burn &&
                    parts.filter(p=>p[11]===11).length===4,'local fire on four castle turrets');
                check((parts[0][15]<1)===(burn<5),'collapse');
            }
        }
        check(atlases.length===2 && atlases[0].d===2 && atlases[1].d===4,'density change');
        const red=archerPortrait('#de4033'), blue=archerPortrait('#1285ea'), maker=bowFace(1);
        const sample=icon=>icon.getContext('2d').getImageData(0,0,128,128).data;
        const a=sample(red), b=sample(blue);
        check(a.filter((v,i)=>i%4===0 && v>b[i]+30).length>1200,'team colour');
        check(sample(maker).filter((v,i)=>i%4===3&&v>128).length>6000,'bowyer portrait');
        check(a[3]===0 && red.width===128,'portrait');
        const {createBowyers,bowyerSheet}=await import("./bowyer.js");
        const shop=await bowyerSheet();
        for (const crop of shop.cells) {
            const pixels=shop.image.getContext('2d').getImageData(...crop).data;
            check(pixels.some(x=>x>0),'bowyer artwork');
        }
        let poses;
        const workers=createBowyers((id,w,h,d,pixels)=>{
            upload(id,w,h,d,pixels);
            poses=(part)=>{
                let sum=0;
                const left=Math.min(part[4],part[4]+part[8]);
                for(let y=part[5]*d;y<(part[5]+part[9])*d;y++)
                    for(let x=left*d;x<(left+Math.abs(part[8]))*d;x++)
                        sum+=pixels[(y*w+x)*4+3];
                return sum;
            };
        },render);
        workers(1,540,true,new Float32Array([300,200,.05,-1,1,0x33c0ac,.25,0]));
        check(atlases.at(-1).h===144 && parts.every(p=>poses(p)>0),'workshop without historical couriers');
        for(const low of [true,false]) {
            for(let a=0;a<12;a++) for(let item=0;item<3;item++) for(let i=0;i<12;i++) {
                workers(1,540,low,new Float32Array([300,200,.05,a,item,0x33c0ac,i/12,i*8]));
                check(parts.length===(item?4:3),'deliveries');
                if(item) check(parts[3][5]===144 && poses(parts[3])>0,'cargo in hand');
            }
            for(const [item,finish] of [[0,0],[1,0],[1,50],[1,100],[2,0],[2,50],[2,100]]) {
                for(let i=0;i<12;i++) {
                    let male;
                    for(const a of [-1,-2]) {
                        workers(1,540,low,new Float32Array([300,200,.05,a,item,0x33c0ac,i/12,finish]));
                        check(parts.length===3 && parts.every(p=>poses(p)>0),'smith, tunic and hands');
                        check(Math.abs(parts[1][12]-.2)<.001 && parts[0][12]===1 && parts[2][12]===1,
                            'only the tunic takes the team colour');
                        if(a===-1) male=parts;
                        else check(parts[0][5]!==male[0][5] && parts[2][5]===male[2][5],
                            'assigned worker keeps their appearance');
                    }
                }
            }
        }
        check(atlases.length===5,'historical couriers and workshop density change');
        check(!outside.length,'source rectangles inside their pictures: '+outside.slice(0,4).join(' | '));
    }""")
    page.close()


if __name__ == "__main__":
    with sync_playwright() as p, harness.serve(Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot") as url:
        for name in harness.browsers(sys.argv[1:]):
            with harness.browser(p, name) as browser:
                run(browser, url)
                print(name, "archery art passed")
