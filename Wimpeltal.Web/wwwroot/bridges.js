import { brushes } from "./merchant.js";

// The three passes share one local projection, even on a wrapped map.
// RenderSerf follows the same arch; only the handrail nearest the camera
// passes in front of pedestrians. There are no piles in the sailing lane.
function timbers(c, dx, dy, progress, nextLayer) {
    const { shape, oval, stroke, wash, ink } = brushes(c);
    const length = Math.abs(dx) >= 64 ? Math.abs(dx) : Math.abs(dx) * 2;
    const run = Math.abs(dx) / length, side = Math.sign(dx * dy);
    const acrossX = run === 1 ? 0 : -.866 * side, acrossY = .72 * run;
    // Match BridgeRise in RenderSerf. The first and last boards sit
    // almost flat against the bank while the centre clears the boat.
    const lift = t => {
        const s=Math.sin(Math.PI*Math.max(0,Math.min(1,t)));
        return 11*s*(.62+.38*s);
    };
    const at = (t, lateral, h = 0) => [dx*t + lateral*acrossX, dy*t + lateral*acrossY - lift(t) - h];
    const path = points => "M" + points.join("L");
    const line = (a,b) => path([a,b]);
    const strip = (a,b,u,v) => path([a,b,u,v]) + "Z";
    const planks = length / 4, start = 1/planks, end = 1-start;
    const fence = 2.4/planks, half = 6.35;
    const built = Math.min(end, Math.ceil(progress * (planks-3) / 100 + 2)/planks);
    const frame = progress === 100 ? end : Math.min(end, built + 1.6/planks);
    const rail = progress === 100 ? end : built - .85/planks;
    function bolt(x,y) {
        oval(x,y,.38,.38,"#392620");
        oval(x-.07,y-.11,.19,.16,"#fee9b1");
    }
    function beam(a,b,w) {
        const d = line(a,b);
        stroke(d,"#321e1a",w+.55);
        stroke(d,"#6b361e",w);
        c.save(); c.translate(-.08,-.22);
        stroke(d,"#b06a34",w*.62);
        c.translate(-.07,-.2);
        stroke(d,"#ffca79",w*.24);
        c.restore();
    }
    function railings(s) {
        const limit = Math.min(1-fence,rail);
        if (limit < fence) return;
        const count = length === 64 ? 4 : 6;
        const gap = (1-2*fence)/count;
        for (let i=0; i<=count; ++i) {
            const t=fence+i*gap;
            if (t>limit+.001) break;
            const u=Math.min(limit,t+gap), r=s*half;
            const [x,y]=at(t,r);
            if (u>t+.001) {
                // A lower rope underneath the solid, jointed oak handrail.
                const a=at(t,r,2.4), b=at(u,r,2.4), mid=at((t+u)*.5,r,.9);
                const rope="M"+a+"Q"+mid+" "+b;
                stroke(rope,"#573723",.96);
                stroke(rope,"#dbaf6d",.46);
                beam(at(t,r,5.1),at(u,r,5.1),1.18);
            }
            const top=y-6.15-(i===0 || i===count ? .95 : 0);
            beam([x,y+.8],[x,top],1.7);
            oval(x,top-.24,1.08,.54,"#f3c683",.36);
            oval(x-.08,top-.26,.52,.25,"#b47538");
            for (const ring of [y-4.9,y-4.25]) {
                const band="M"+(x-1.08)+" "+ring+"q1 .63 2.16 0";
                stroke(band,"#2f211e",.82);
                stroke(band,"#e7b864",.39);
            }
            bolt(x,y+.38);
        }
    }

    function landing(bank) {
        const inward=bank ? -1 : 1;
        const ground=(d,r,z=0)=>[dx*(bank+inward*d/length)+acrossX*r,
            dy*(bank+inward*d/length)+acrossY*r-z];
        // Packed earth flares under the first sleeper, then fades into the road.
        const apron=[[-10,-2.8],[-7,-4.7],[-4,-4.2],[-1,-6.8],[5,-7.3],
            [6,6.6],[1,7.3],[-3,5],[-7,4.6],[-9,2.1]];
        shape(path(apron.map(([d,r])=>ground(d,r)))+"Z",
            wash(...ground(-10,0),...ground(5,0),"#b7894d00","#b58c53a8","#c7a46a","#82603f"),0);
        for (const [d,r] of [[-5,-2],[-3,3],[-1,-3],[-6,1],[0,2]]) {
            const [x,y]=ground(d,r);
            oval(x,y,.76,.35,"#79573588");
            oval(x-.1,y-.18,.58,.23,"#ebcc8fbd");
        }
        // Low stone shoulders retain the fill, leaving the walking line open.
        for (const side of [-1,1]) {
            const footing=[[-3,5.5],[1,8.4],[5,7.1],[6,4.6],[-2,3.8]];
            shape(path(footing.map(([d,r])=>ground(d,side*r)))+"Z","#533c28a8",0);
            for (const [d,r,w,h] of [[3.8,6.2,2.55,1.67],[.6,6.8,2.14,1.46],[-2.2,5.7,1.51,.94]]) {
                const [x,y]=ground(d,side*r);
                const block=[[x-w,y],[x-.58*w,y-h],[x+.33*w,y-1.18*h],
                    [x+w,y-.4*h],[x+.83*w,y+.53*h],[x-.42*w,y+.66*h]];
                shape(path(block)+"Z",wash(x,y-h,x+.5,y+.6*h,"#d4c49e","#97876b","#665342"),.38);
                stroke(path(block.slice(0,3)),"#ead5aa",.42);
            }
        }
        // The sill overlaps the deck and disappears into the dirt at its outer edge.
        const left=at(bank+inward*1.1/planks,-6.9), right=at(bank+inward*1.1/planks,6.9);
        const a=ground(-1.6,-6.1), b=ground(-1.6,6.1);
        shape(strip(a,left,right,b),wash(...ground(-1,0),...at(bank+inward/planks,0),
            "#926039","#e2ad67","#ac6d36"),.52);
        stroke(line(ground(.1,-6),ground(.1,6)),"#f7cf8e",.48);
        for (const r of [-4.9,4.9]) bolt(...ground(-.65,r));
    }

    // Keep the bays fixed as the solid bearers replace the open frame.
    // Suspended braces leave the channel underneath clear for boats.
    function scaffold(from) {
        if (from >= end) return;
        const bays = length/16, step = (end-start)/bays;
        const edge = (t,s) => at(t,s*5.62,-1.7);
        for (let i=0; i<bays; ++i) {
            const a=start+i*step, b=a+step;
            if (b<=from) continue;
            const s=i%2 ? -1 : 1;
            const left=Math.max(a,from);
            beam(at(left,s*5.62*(1-2*(left-a)/step),-1.7),edge(b,-s),1.05);
            for (const r of [-1,1]) beam(edge(left,r),edge(b,r),1.68);
        }
        for (let i=0; i<=bays; ++i) {
            const t=start+i*step;
            if (t<from) continue;
            beam(at(t,-7),at(t,7),1.5);
            for (const s of [-1,1]) {
                const [x,y]=edge(t,s);
                beam([x,y+.6],[x,y-3.6],1.38);
                oval(x,y-3.7,.85,.43,"#ffe1a3",.32);
                stroke("M"+(x-.89)+" "+(y-2.3)+"l1.78 .32","#efbe6a",.64);
            }
        }
        // Fade all joints together, confined to the otherwise empty deck layer.
        c.save();
        c.resetTransform();
        const h=c.canvas.height/3;
        c.beginPath();
        c.rect(0,h,c.canvas.width,h);
        c.clip();
        c.globalCompositeOperation="destination-in";
        c.fillStyle="rgba(0,0,0,.68)";
        c.fillRect(0,h,c.canvas.width,h);
        c.restore();
    }

    if (progress === 0) {
        nextLayer();
        scaffold(start);
        for (const t of [0,1]) for (const s of [-1,1]) {
            const [x,y]=at(t,s*half);
            oval(x,y,1.8,.66,"#36271670");
            beam([x,y],[x,y-3.8],1.48);
            oval(x,y-3.9,.94,.46,"#ffe2a1",.32);
            stroke("M"+(x-.75)+" "+(y-2.7)+"h1.5","#ffcd48",.84);
        }
        return;
    }
    // Sun from upper left. The shadow widens just above the water and
    // remains on the water even while a boat is passing.
    for (let i=0; i<3; ++i) {
        const shadow=[];
        for (const s of [-1,1]) for (let k=0;k<=14;++k) {
            const t=start+(frame-start)*(s<0?k:14-k)/14;
            const h=lift(t), [x,y]=at(t,s*(half+.3+i*.63),-h);
            shadow.push([x+h*.52,y+h*.38+1]);
        }
        shape(path(shadow)+"Z",i ? "#10222c19" : "#101c2f78",0);
    }
    nextLayer();
    scaffold(frame);
    for (const bank of [0,1]) {
        if (bank && frame<1-2/planks) continue;
        landing(bank);
        const sign=bank ? -1 : 1;
        for (const s of [-1,1]) {
            const t=bank+sign*1.95/planks;
            const [x,y]=at(t,s*5.2);
            const base=y+lift(t)+.5;
            oval(x,base,3.8,1.34,"#132a2c65");
            // Splayed knee braces at the shore only.
            beam([x,base-.5],at(Math.min(frame,bank+sign*4.5/planks),s*5.2,-1),2.16);
            beam([x,base-.5],[x,y],2.96);
            oval(x,base-.7,1.75,.65,"#282e2d88");
            stroke("M"+(x-2.44)+" "+(base+.5)+"q2.4 .77 4.9 -.09","#bce3d6bc",.55);
        }
    }
    // Long bearers appear before the planking arrives.
    for (const r of [-5.62,5.62]) {
        const points=[];
        for (let i=0;i<=planks;++i) points.push(at(start+(frame-start)*i/planks,r,-1.7));
        const d=path(points);
        stroke(d,ink,3.05);
        stroke(d,"#83491f",2.32);
        c.save();c.translate(-.15,-.52);
        stroke(d,"#c1823c",.62);
        c.restore();
    }
    railings(-1);
    // Stagger the end grain and vary the cut of each board deterministically.
    for (let j=1; j<planks-1; ++j) {
        const i=dy>=0 ? j : planks-1-j, t=i/planks, u=(i+1)/planks;
        if (t>=built) continue;
        const r=half+.35+(i*7%5)*.11;
        const a=at(t,-r), b=at(u,-r), p=at(u,r), q=at(t,r);
        const tone=["#ce8e4a","#dfa664","#d39753","#e9ae60","#d79a5b"][i%5];
        shape(strip(a,b,p,q),wash(...a,...q,"#704125","#bc773e",tone,"#eaba76","#ae662f"),.51);
        stroke(line(at(t+.008,-r+.5),at(t+.008,r-.4)),"#ffe7a7",.38);
        for (let k=0;k<4;k++) {
            const f=t+(.22+.17*k)/planks, v=(i*17+k*7)%10-6;
            stroke(line(at(f,v),at(f+.002,v+2.7)),k%2?"#78421c80":"#fff0af77",.22);
        }
        for (const s of [-1,1]) bolt(...at((t+u)/2,s*5.2));
    }
    if (progress<100) {
        // Fresh cross-beam and exposed mortises at the advancing edge.
        const t=Math.min(built,frame-.01);
        beam(at(t,-7),at(t,7),1.83);
        for (const s of [-1,1]) {
            const [x,y]=at(t,s*5.65);
            beam([x,y],[x,y-3.1],1.48);
            oval(x,y-3.4,.91,.42,"#ffe6a4",.24);
        }
    }
    nextLayer();
    railings(1);
}

// Draw order above the ground line, shared with BridgeRaise in RenderSerf.
const DECK=10, RAIL=24, STRIP=10, MAX_STRIPS=14;

// The strips of a span as [top, height, ground], all from its first bank.
// A level span is one quad at the lower bank. Across the rows every strip sorts
// at the ground below it, so trees beside and in front of it stay in front.
export function bridgeStrips(dy) {
    const h=Math.abs(dy)+40, y=24-Math.min(0,dy);
    if (Math.abs(dy)<=16) return [[0,h,Math.max(0,dy)]];
    const n=Math.min(MAX_STRIPS,Math.ceil(h/STRIP)), strips=[];
    for (let i=0;i<n;i++) {
        const top=i*h/n, middle=top+h/n/2-y;
        // The arch lifts the wood off its ground line, by the same curve as above.
        let ground=middle;
        for (let k=0;k<8;k++) {
            const s=Math.sin(Math.PI*Math.max(0,Math.min(1,ground/dy)));
            ground=middle+11*s*(.62+.38*s);
        }
        strips.push([top,h/n,Math.max(Math.min(0,dy),Math.min(Math.max(0,dy),ground))]);
    }
    return strips;
}

// Reuse slots when a build step changes. No texture per game object or tick.
export function createBridges(texture,draw) {
    const cache=new Map(), batch=new Float32Array(16*(1+2*MAX_STRIPS));
    function sheet(dx,dy,progress) {
        const key=dx+","+dy+","+progress;
        let item=cache.get(key);
        if (item) { cache.delete(key);cache.set(key,item);return item; }
        let id=Symbol("timber bridge");
        if (cache.size>=12) {
            const old=cache.keys().next().value;
            id=cache.get(old).id;
            cache.delete(old);
        }
        const density=3, w=Math.abs(dx)+32, h=Math.abs(dy)+40;
        const x=16-Math.min(0,dx), y=24-Math.min(0,dy);
        const image=document.createElement("canvas");
        image.width=w*density; image.height=3*h*density;
        const c=image.getContext("2d");
        c.scale(density,density); c.translate(x,y);
        timbers(c,dx,dy,progress,()=>c.translate(0,h));
        texture(id,image.width,image.height,density,c.getImageData(0,0,image.width,image.height).data);
        image.width=image.height=0;
        item={id,w,h,x,y,strips:bridgeStrips(dy)};
        cache.set(key,item);
        return item;
    }
    return (zoom,height,shadows,bytes)=>{
        const data=new Float32Array(bytes.slice().buffer);
        for (let i=0;i<data.length;i+=6) {
            const {id,w,h,x,y,strips}=sheet(data[i+2],data[i+3],data[i+5]);
            const z=data[i+4], base=Math.max(0,data[i+3]);
            const quad=(k,layer,top,tall,depth)=>batch.set([data[i]-x*zoom,data[i+1]+(top-y)*zoom,
                w*zoom,tall*zoom,0,layer*h+top,0,0,w,tall,depth,0,1,1,1,1],16*k);
            quad(0,0,0,h,.037);
            const n=strips.length;
            strips.forEach(([top,tall,ground],k)=>{
                quad(1+k,1,top,tall,z+(ground-base+DECK)*.00001);
                quad(1+n+k,2,top,tall,z+(ground-base+RAIL)*.00001);
            });
            draw(id,2*n+(shadows?1:0),height,shadows?batch.subarray(0,16*(1+2*n)):batch.subarray(16,16*(1+2*n)));
        }
    };
}

// Match the gold rim, green check and dark red cross of markers.js.
export function badge(canvas, remove, confirm) {
    canvas.width=canvas.height=144;
    const c=canvas.getContext("2d");
    c.scale(4,4);
    const { shape, stroke, wash, oval, ink }=brushes(c);
    oval(18,18,16,16,wash(0,2,0,34,"#fff4af","#cc7c25","#ffde73","#b36119"),1.1);
    oval(18,18,14.4,14.4,confirm?"#953628":wash(0,4,0,31,"#588b70","#1b4a40","#132c29"),.7);
    if (confirm) {
        stroke("M10 19L16 24L26 11",ink,5);
        stroke("M10 19L16 24L26 11","#ffedb9",3.1);
        return;
    }
    for (let j=0;j<3;j++)
        stroke("M"+(9+j)+" "+(22+2.4*j)+"q2 -2 4 0t4 0t4 0t4 0",j===1?"#38b8d1":"#a8f3f5",1.24);
    for (const x of [9,15,21,27]) {
        const y=x===9 || x===27 ? 13 : 10;
        const post="M"+x+" "+y+"v9";
        stroke(post,ink,3.2);
        stroke(post,"#efb051",1.76);
        oval(x,y,.93,.58,"#fff0bf",.32);
    }
    const rail="M8 16Q18 7 28 16";
    stroke(rail,ink,2.38);
    stroke(rail,"#ffcf76",1.26);
    shape("M6 19Q18 10 30 19L29 23Q18 14 7 23Z",wash(0,15,0,22,"#ffe7a0","#e39643","#bc5728"),.98);
    stroke("M7 19Q18 11 29 19","#ffebb1",.9);
    oval(28,27,6.8,6.8,remove?"#9f382b":"#267448",1);
    oval(28,27,6,6,null,.42);
    stroke(remove?"M25.6 24.6L30.4 29.4M25.6 29.4L30.4 24.6":"M24.8 27L27 29.2L31.2 24.8",
        remove?"#ffe7c6":"#edffcf",2);
}

function preview(canvas,dx,dy) {
    const w=Math.abs(dx)+24,h=Math.abs(dy)+24;
    canvas.width=w*3;canvas.height=h*3;
    const c=canvas.getContext("2d");
    c.scale(3,3); c.translate(12-Math.min(dx,0),12-Math.min(dy,0));
    const {stroke,oval}=brushes(c);
    const n=Math.hypot(dx,dy), point=(t,r)=>[t*dx-r*dy/n,t*dy+r*dx/n];
    for (const s of [-1,1]) {
        const edge="M"+point(13/n,s*4.8)+"L"+point(1-5/n,s*4.8);
        c.setLineDash([3.2,3.2]);
        stroke(edge,"#21382eb9",2.4);
        stroke(edge,"#ffeb9e",1.1);
    }
    c.setLineDash([]);
    oval(dx,dy,5.3,2.7,"#27533488",1.56);
    stroke("M"+(dx-5.3)+" "+dy+"a5.3 2.7 0 1 1 10.6 0a5.3 2.7 0 1 1 -10.6 0","#ffdf7b",1);
}

// Use actual buttons at the far bank for keyboard and assistive activation.
// Keep the first water edge free for tracing a normal boat route.
export function createBridgeCursor(world,place,text,act,visible) {
    const pins=new Map();
    function make(from,dir,to,remove,dx,dy) {
        const button=document.createElement("button"), icon=document.createElement("canvas");
        button.className="bridge-marker";
        button.dataset.direction=dir;
        button.dataset.end=to;
        button.type="button";
        button.append(icon);
        let guide;
        if (!remove) {
            guide=document.createElement("canvas");
            guide.className="bridge-preview";
            preview(guide,dx,dy);
            world.after(guide);
        }
        world.after(button);
        let since=0, timer;
        function state(confirm) {
            button.dataset.action=confirm?"confirm":remove?"demolish":"build";
            const name=confirm?text("Abriss bestätigen","Confirm demolition"):
                remove?text("Brücke abreissen","Demolish bridge"):text("Brücke bauen","Build bridge");
            button.setAttribute("aria-label",name+" "+["→","↘","↙","←","↖","↗"][dir]);
            badge(icon,remove,confirm);
        }
        state(false);
        button.onclick=()=>{
            if (remove && !since) {
                since=performance.now();
                state(true);
                timer=setTimeout(()=>{since=0;state(false);},3800);
                return;
            }
            if (remove && performance.now()-since<350) return;
            if (remove) { clearTimeout(timer);since=0;state(false); }
            act(from,dir,to,remove);
        };
        return {button,guide,clear(){clearTimeout(timer);button.remove();guide?.remove();}};
    }
    return (from,zoom,bytes)=>{
        const data=new Float32Array(bytes.slice().buffer);
        const live=new Set();
        for (let i=0;i<data.length;i+=7) {
            const x=data[i],y=data[i+1],dx=data[i+2],dy=data[i+3];
            const dir=data[i+4],to=data[i+5],mode=data[i+6],remove=mode===1;
            const key=[from,dir,to,mode,i].join("/");
            live.add(key);
            if (dir < 0) {
                // Short approach on land, using the same projected hexes as the road order.
                if (!pins.has(key)) {
                    const path=document.createElement("canvas");
                    path.className="bridge-preview";
                    path.width=3*(Math.abs(dx)+8); path.height=3*(Math.abs(dy)+8);
                    const ctx=path.getContext("2d");
                    ctx.scale(3,3);
                    ctx.translate(4-Math.min(dx,0),4-Math.min(dy,0));
                    ctx.setLineDash([4,3]);
                    for (const [color,width] of [["#44311ecc",3],["#ffe69f",1.6]]) {
                        ctx.strokeStyle=color; ctx.lineWidth=width;
                        ctx.beginPath(); ctx.moveTo(0,0); ctx.lineTo(dx,dy); ctx.stroke();
                    }
                    world.after(path);
                    pins.set(key,{path,clear:()=>path.remove()});
                }
                const path=pins.get(key).path;
                const z=zoom*place(path,x+dx*zoom*.5,y+dy*zoom*.5,"-50%");
                path.style.width=(Math.abs(dx)+8)*z+"px";
                path.style.height=(Math.abs(dy)+8)*z+"px";
                continue;
            }
            if (!pins.has(key)) pins.set(key,make(from,dir,to,remove,dx,dy));
            const {button,guide}=pins.get(key);
            const ex=x+dx*zoom, ey=y+dy*zoom;
            const scale=place(button,ex,ey,"-50%");
            if (!scale) continue;
            const unit=zoom*scale, n=Math.hypot(dx,dy);
            const size=Math.max(matchMedia("(pointer:coarse)").matches ? 46 : 36,Math.min(54,unit*26));
            button.style.width=button.style.height=size+"px";
            // Offset to the right of the proposed span. Neither endpoint
            // nor its original flag action is swallowed by the button.
            const distance=size*.54+Math.min(10,6*unit);
            const a=-dy/n*distance, b=dx/n*distance;
            // Keep the entire hit area on-screen. In a corner both
            // perpendicular positions can be clipped, so try diagonals too.
            const pin=pins.get(key);
            if (pin.x!==ex || pin.y!==ey || pin.unit!==unit ||
                pin.width!==innerWidth || pin.height!==innerHeight) {
                const margin=(size*.5+1)/scale;
                const free=(x,y)=>!visible || (visible(x-margin,y-margin) && visible(x+margin,y+margin) &&
                    visible(x-margin,y+margin) && visible(x+margin,y-margin));
                pin.ax=a; pin.ay=b;
                // With a land road in progress the water edge cannot start a
                // boat route. Put the bridge control right on the crossing.
                const center=mode===2 && n*unit>=size*1.65 && free(ex-dx*zoom*.5,ey-dy*zoom*.5);
                if (center) { pin.ax=-dx*unit*.5; pin.ay=-dy*unit*.5; }
                for (const turns of center ? [] : [0,4,1,-1,3,-3,-2,2]) {
                    const angle=turns*Math.PI/4;
                    const u=a*Math.cos(angle)-b*Math.sin(angle), v=a*Math.sin(angle)+b*Math.cos(angle);
                    if (free(ex+u/scale,ey+v/scale)) { pin.ax=u; pin.ay=v; break; }
                }
                button.style.setProperty("--bank-angle",Math.atan2(-pin.ay,-pin.ax)+"rad");
                button.style.setProperty("--bank-distance",(center?0:distance)+"px");
                pin.x=ex; pin.y=ey; pin.unit=unit;
                pin.width=innerWidth; pin.height=innerHeight;
            }
            button.style.transform+=" translate("+pin.ax+"px,"+pin.ay+"px)";
            if (guide) {
                place(guide,x+dx*zoom*.5,y+dy*zoom*.5,"-50%");
                guide.style.width=(Math.abs(dx)+24)*unit+"px";
                guide.style.height=(Math.abs(dy)+24)*unit+"px";
            }
        }
        for (const [key,pin] of pins) if (!live.has(key)) {
            pin.clear();pins.delete(key);
        }
    };
}
