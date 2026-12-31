import { arenaFloor, scaffoldTimber } from "./scaffolds.js";
import { drawMill } from "./mill.js";

// Construction time in a ground plan seen from the same angle as the paintings.
// Each plan is made once at atlas load. A sample is the section through the site
// along one view ray: when the far face appears, its elevation and when
// it is hidden again by the finished exterior. Times are local to the frame or
// masonry phase. The founding castle has one continuous phase of its own.
const clamp = t => Math.max(0, Math.min(1, t));
const rise = (y, foot, head) => clamp((foot - y) / (foot - head));
const sq = x => x * x;
const byte = t => Math.max(1, Math.min(254, Math.round(255 * t)));

// Front corner, gable, eaves, recession of the far end, relative to each crop.
const houses = {
    0xa7: [.48,.36,.48,.33], // pier
    0xa8: [.74,.38,.89,.16], // log shelter
    0xae: [.65,.51,.34,.23], // boatyard
    0xa9: [.70,.35,.52,.21], // stone yard
    0xaa: [.65,.43,.58,.21], // nursery
    0xc0: [.78,.27,.54,.22], // warehouse
    0x9a: [.58,.29,.62,.22], // barn
    0xa2: [.74,.39,.42,.13], // oven
    0x9d: [.73,.59,.56,.14], // smithy
    0x9c: [.71,.75,.41,.13], // butcher
    0xa0: [.28,.13,.43,.24], // log bed
    0x99: [.75,.46,.39,.19], // old toolmaker
    194: [.72,.39,.38,.15],  // residence
    201: [.69,.34,.43,.19],  // brewery
    202: [.68,.41,.46,.18],  // tavern
    203: [.61,.64,.41,.21],  // trader
    205: [.71,.65,.44,.17]   // bowyer
};
// Corner, roof ridge, eaves and courtyard depth, measured on each landmark.
// The last field describes what stands behind the main entrance.
const landmarks = [
    [.70,.39,.39,.20,"hall"],     // granary
    [.69,.43,.32,.17,"mill"],     // crown mill
    [.73,.42,.46,.17,"inn"],
    [.69,.38,.48,.21,"forge"],
    [.72,.47,.29,.12,"tower"],
    [.73,.44,.38,.22,"keep"],
    [.67,.33,.43,.24,"saw"],
    [.73,.45,.39,.19,"keep"],
    [.68,.40,.42,.17,"cloister"],
    [.67,.43,.38,.27,"ring"],
    [.68,.40,.45,.19,"forge"],
    [.68,.40,.37,.22,"hall"],     // fish market
    [.70,.48,.55,.27,"garden"],
    [.66,.41,.38,.19,"mill"],     // observatory
    [.72,.38,.42,.18,"forge"],
    [.75,.45,.34,.12,"tower"],
    [.68,.39,.43,.22,"farm"],
    [.71,.41,.40,.18,"library"],
    [.68,.39,.41,.17,"forge"],
    [.65,.36,.41,.21,"cloister"],
    [.70,.42,.40,.25,"ring"],
    [.72,.40,.43,.19,"inn"],
    [.73,.43,.38,.20,"keep"],
    [.68,.39,.46,.22,"belfry"],
    [.69,.41,.39,.18,"mint"],
    [.73,.43,.37,.21,"palace"]
];
const shafts = [
    [.68,.75,.49], [.43,.61,.24], [.63,.80,.20], [.40,.625,.18]
];
const hall = [.78,.46,.42,.18];

// Only the faces fully occluded in the finished paintings need extra art.
// The open parts of a truss look through to the scaffold at its usual depth.
function elevation(id, w, h, millSource, civic) {
    const canvas = document.createElement("canvas");
    canvas.width = 2*w;
    canvas.height = 2*h;
    const c = canvas.getContext("2d", {willReadFrequently:true});
    c.scale(2,2);
    const {stroke, roll, beam, peg, post} = scaffoldTimber(c,id);
    function shape(points, fill, ink, size=.5) {
        c.beginPath();
        c.moveTo(...points[0]);
        for (let i=1;i<points.length;i++) c.lineTo(...points[i]);
        c.closePath();
        c.fillStyle=fill;
        c.fill();
        if (ink) {
            c.lineWidth=size;
            c.strokeStyle=ink;
            c.stroke();
        }
    }
    const dark = "#402821";
    function courtyard(points) {
        c.save();
        shape(points,"#77543f",dark);
        c.clip();
        for (let y=points[0][1]-8;y<h;y+=2) {
            for (let x=-(y%4);x<w;x+=4) {
                const color = ["#99765a","#ac8461","#94745d","#8c6b56"][Math.floor(roll()*4)];
                shape([[x,y],[x+3.8,y],[x+2.6,y+1.8],[x-1.2,y+1.8]],color);
                stroke(x,y,x+3.8,y,"#dcbe88",.26);
            }
        }
        c.restore();
    }
    // Project individual limestone courses onto a plane or round bastion.
    function wall(left, right, head, foot, round=false) {
        const mid=(left+right)*.5, radius=(right-left)*.5;
        const p = (t,y) => [mid+radius*(round?Math.sin(t*Math.PI*.5):t),
            y+(round?2.45*Math.cos(t*Math.PI*.5):t*.74)];
        const courses=Math.ceil((foot-head)/2.58);
        const length=round?Math.PI*radius:2*radius;
        const stoneWidth=2/Math.ceil(length/4.7);
        const outline=[p(-1,head),p(1,head),p(1,foot),p(0,foot+2.5),p(-1,foot)];
        shape(outline,"#64493b",dark,1);
        for (let row=0; row<courses; row++) {
            const y = head + 2.58*row;
            for (let at=-1-(row%2)*stoneWidth*.5; at<.999; at+=stoneWidth) {
                const a=Math.max(-1,at), b=Math.min(1,at+stoneWidth);
                const top=p(a,y), end=p(b,y), tip=p(a,y+2.58);
                shape([top,end,p(b,y+2.58),tip],
                    ["#ac9782","#c3ad92","#b7a08a","#ab927b","#baa28b"][Math.floor(roll()*5)],"#725546",.29);
                stroke(top[0],top[1]+.28,end[0],end[1]+.28,"#f8deb4",.36);
                for (let i=0;i<4;i++) {
                    const [x0,y0]=p(a+(b-a)*roll(),y+.55+roll()*1.7);
                    stroke(x0,y0,x0+.37,y0-.13,i%2?"#7d644d7d":"#fff6ce81",.25);
                }
            }
        }
        const shade=c.createLinearGradient(left,0,right,0);
        shade.addColorStop(0,round?"#321a1566":"#321a1599");
        shade.addColorStop(.31,"#ffe2ab12");
        shade.addColorStop(.67,"#321a153f");
        shade.addColorStop(1,"#25130dc7");
        shape(outline,shade);
        for (const t of round?[-.33,.4]:[-.65,-.27,.1,.48]) {
            const [x,y]=p(t,head+7.5);
            stroke(x,y+.66,x,y+5.25,"#ecd5ac",1.58);
            stroke(x,y,x,y+4.8,"#3d2922",1.3);
            stroke(x-.2,y+.3,x-.2,y+4.2,"#120e0f",.52);
        }
        for (const t of [-1,1]) stroke(...p(t,head),...p(t,foot),dark,.82);
    }
    // Each unfinished volume is a floor with supports at a second depth.
    // The final sprite itself supplies the front and masks the silhouette.
    function rafters(left, right, base, peak, shift, drop, apex) {
        for (const t of [0,.5,1]) {
            const dx=shift*t, dy=drop*t;
            beam(left-dx,base+dy,apex-dx,peak+dy,1.56,t<1);
            beam(right-dx,base+dy,apex-dx,peak+dy,1.56,t<1);
            beam(left-dx,base+dy,right-dx,base+dy,1.64,t<1);
            post(apex-dx,peak+dy,base+dy,true);
            peg(apex-dx,base+dy);
        }
        beam(apex,peak,apex-shift,peak+drop,1.4);
    }
    function shaft([mouth, hoist, top]) {
        const opening=w*mouth, centre=w*hoist;
        // Tapering timber sets, threshold sleepers and a lift frame.
        shape([[opening-10,h],[opening-6,.47*h],[opening+8,.47*h],[opening+11,h]],"#25140e");
        for (let i=0;i<4;i++) {
            const x=opening+(3-i)*1.5, span=4+i*1.6, y=h*(.51+i*.055);
            const foot=h*(.74+i*.075);
            beam(x-span,foot,x-span+1,y,1.7,true);
            beam(x+span,foot,x+span-1,y,1.7,true);
            beam(x-span-1,y,x+span+1,y,2,i<3);
            beam(x-span,foot,x+span,foot,1.6,true);
        }
        for (const d of [-1,1]) beam(opening+4+d*2,h*.75,opening+d*5,h-1,1.2);
        for (const d of [-1,1]) beam(centre+d*w*.14,h*.61,centre+d*w*.075,h*top,1.7,true);
        beam(centre-w*.14,h*.54,centre+w*.075,h*top,1.4,true);
        beam(centre-w*.10,h*top,centre+w*.1,h*top,1.6);
    }
    function ring() {
        // The scaffold already has sand. Raise the back of the grandstand,
        // with each bench a little closer to the arena floor.
        for (let i=0;i<4;i++) {
            let prev;
            for (let a=0;a<=12;a++) {
                const phi=Math.PI*a/12;
                const x=w*(.5+(.47-i*.034)*Math.cos(phi));
                const y=h*(.61+.022*i-(.29-.028*i)*Math.sin(phi));
                if (!i) post(x,y,h*(.78-.14*Math.sin(phi)),true);
                if (prev) beam(...prev,x,y,2.1,i===0);
                prev=[x,y];
            }
        }
    }
    function landmark([corner, ridge, eaves, depth, kind]) {
        if (kind==="ring") return ring();
        const dx=w*(1-corner)*.64, dy=h*depth, end=kind==="keep" ? w*.89 : w-3;
        const left=dx+2, foot=h-dy-2, top=h*(eaves-.48*depth);
        // The beacon has a narrow shaft above its splayed stone footing.
        if (id===5415) {
            wall(w*.35,w*.65,top,foot+3,true);
            for (let i=0;i<4;i++) post(w*(.36+i*.093),top-4,top+3,true);
            beam(w*.34,top-4,w*.66,top-4,1.8);
            return;
        }
        courtyard([[left,foot-2],[end,foot-1],[end-dx,h-2],[2,h-3]]);
        if (kind==="mill" || kind==="tower") {
            wall(w*.22,w*.84,top,foot+3,true);
            for (let i=0;i<5;i++) post(w*(.25+i*.14),top-4,top+3,true);
            beam(w*.2,top-4,w*.85,top-4,1.8);
            return;
        }
        const timber = ["saw","inn","farm"].includes(kind);
        if (!timber) wall(left,end,top,foot);
        if (kind==="keep" || kind==="palace" || kind==="mint") {
            for (const x of [left+.09*w,end-.11*w])
                wall(x-w*.10,x+w*.10,top-4,foot+3,true);
        }
        if (kind==="belfry" || kind==="forge") {
            const chimney=kind==="belfry" ? .41 : .69;
            wall((chimney-.085)*w,(chimney+.085)*w,.20*h,foot);
            beam(left,foot-.26*h,end,foot-.26*h,2,true);
        }
        for(let i=0;i<=4;i++) {
            const x=left+(end-left)*i/4;
            if (timber || i%2===0) post(x,top,foot,true);
            if (i && timber) beam(x,foot,x-(end-left)/4,top,1.55,true);
            beam(x,top,x-dx,top+dy*.70,1.48,true);
        }
        beam(left,top,end,top,2.1,true);
        // Long sheds carry a continuous purlin. A cloister leaves its court open.
        if (kind==="garden" || kind==="cloister") {
            for (const x of [left,end-.21*w])
                rafters(x,x+.21*w,top,top-.16*h,dx,dy*.6,x+.105*w);
        } else rafters(left,end,top,.09*h,dx,dy*.56,w*ridge+dx*.7);
    }
    if (id===198) {
        arenaFloor(c,w,h,scaffoldTimber(c,id),civic);
    } else if (id>=5400) {
        landmark(landmarks[id-5400]);
    } else if (id>=0xa3 && id<=0xa6) {
        shaft(shafts[id-0xa3]);
    } else if (id===197) {
        ring();
    } else if (id===0x9b) {
        const y=.42*h;
        for (const x of [.12,.34,.56,.78]) post(w*x,y,h*.71,true);
        for (let i=0;i<3;i++) beam(w*.09,y+i*3,w*.83,y+i*3,1.8,true);
        rafters(.18*w,.8*w,y,.12*h,w*.09,h*.1,.45*w);
    } else if (id===0x9f || id===0xa1) {
        courtyard([[7,.66*h],[w-3,.70*h],[w-11,h-3],[1,h-4]]);
        wall(.2*w,.92*w,.41*h,.73*h);
        for (const x of id===0xa1 ? [.19,.76] : [.72])
            wall((x-.10)*w,(x+.10)*w,.18*h,.77*h,true);
        rafters(.18*w,.84*w,.44*h,.21*h,.1*w,.10*h,.41*w);
    } else if (id===0x98) {
        courtyard([[8,51],[73,50],[73,69],[55,79],[12,73]]);
        wall(11,76,25,55);
        for (let x=12; x<74; x+=6) {
            const y=24.9+(x-43)*.023;
            shape([[x,y],[x,y-3],[x+3.8,y-3],[x+3.8,y]],"#bca389",dark,.48);
            stroke(x,y-2.7,x+3.5,y-2.7,"#ffdfae",.52);
        }
        for (const [x,y] of [[29,9],[69,14]]) {
            wall(x-9,x+9,y,55,true);
            stroke(x-9,y+6,x+9,y+6,"#29190d60",1.35);
        }
        // The back wall carries the purlins until the tiles are laid.
        for (let x=37;x<59;x+=7) {
            beam(x,25,x+6,15,1.42,true);
            beam(x+6,15,x+11,25,1.25,true);
        }
        beam(37,25,69,25,1.82);
        beam(42,15,65,15,1.63);
        for (const x of [38,46,54,62]) peg(x,25);
    } else if (id===0xb2) {
        // The founding castle has no separate frame sprite. Project the paving,
        // two returns of the curtain and the keep onto its actual 68 × 109 plot.
        courtyard([[2,91],[18,82],[64,84],[66,93],[51,108],[0,106]]);
        function courses(ax,ay,bx,by,height,shade) {
            const at=(t,z)=>[ax+(bx-ax)*t,ay+(by-ay)*t-z];
            const count=Math.ceil(Math.hypot(bx-ax,(by-ay)*.65)/3.7);
            const face=[at(0,0),at(1,0),at(1,height),at(0,height)];
            shape(face,"#5d4940",dark,.68);
            for(let j=0;j<height/2;j++){
                const z=j*2;
                for(let i=0;i<count+(j%2);i++){
                    const l=Math.max(0,(i-(j%2)*.5)/count),r=Math.min(1,(i+1-(j%2)*.5)/count);
                    const a=at(l,z+1.91),b=at(r,z+1.91);
                    shape([a,b,at(r,z+.06),at(l,z+.06)],
                        ["#b6a48b","#978876","#c0af95","#ab9982","#ac9e8d"][Math.floor(roll()*5)],"#725e4d",.19);
                    stroke(...a,...b,"#f8e6bf",.32);
                    const [p,q]=at(l+(r-l)*roll(),z+.8);
                    stroke(p,q,p+.4,q+.08,"#5d433f6b",.26);
                }
            }
            const light=c.createLinearGradient(ax,ay-height,ax,ay);
            light.addColorStop(0,shade?"#160d1255":"#ffdfaa09");
            light.addColorStop(1,shade?"#180f15b0":"#321a156a");
            shape(face,light);
            stroke(...at(0,height),...at(1,height),"#f5dab0",.64);
        }
        courses(16,90,64,90,38,true);
        courses(2,104,16,90,38,false);
        courses(49,104,64,90,38,true);
        courses(23,90,45,90,62,false);
        courses(45,90,55,84,62,true);
        const passage=c.createLinearGradient(0,89,0,105);
        passage.addColorStop(0,"#1f1314e6");
        passage.addColorStop(.7,"#3d251980");
        passage.addColorStop(1,"#4c2b190a");
        shape([[19,89],[39,89],[36,106],[20,106]],passage);

        for(const x of [26,33,40,49]) {
            const y=x===49?32:36;
            stroke(x,y,x,y+5,"#f8dfaf",2.5);
            stroke(x-.3,y-.3,x-.3,y+4.4,"#332221",1.94);
        }
        // A stepped timber walk reaches the keep at the back. A clear span
        // over the gate leaves the way through to the paved court open.
        for(const x of [7,17,39,49]){
            post(x,60,101,true);
            beam(x,78,x+(x<28?6:-6),70,1.52,true);
            beam(x,83,x+10,73,1.12,true);
        }
        for(const y of [63,78]) {
            for(let j=3;j>=0;j--) beam(7+j*1.6,y-j*1.52,49+j*1.6,y-j*1.52,1.52,j>0);
            beam(7,y,49,y,1.86);
            for(const x of [7,17,39,49]) peg(x,y);
        }
        for(const x of [7,39]) beam(x,97,x+10,80,1.54);
        for(let i=0;i<8;i++) beam(9+i*.42,102-i*3,14+i*.42,102-i*3,1.08);
        for(const x of [9,14]) beam(x,103,x+3.45,79,1.31);
        // Arch centring. The keystone closes above the two springers.
        for(const x of [20,36]) beam(x,104,x,85,1.73);
        for(let j=0;j<12;j++){
            const t=j*Math.PI/12,u=t+Math.PI/12;
            const a=[28-8*Math.cos(t),86-8*Math.sin(t)];
            beam(...a,28-8*Math.cos(u),86-8*Math.sin(u),1.46);
            if(j%3===0) beam(28,86,...a,1.14);
        }
        beam(19,86,37,86,1.48);
        // The hall and the two conical roofs have independent trusses.
        for (const x of [17,27]) {
            beam(x,62,x+6,50,1.6);
            beam(x+6,50,x+13,62,1.6);
            beam(x+6,50,x+6,62,1.14,true);
        }
        beam(17,62,40,62,1.58);
        function hip(l,r,base,peak,apex,depth) {
            for (const f of [.28,.78]) beam(l+(r-l)*f,base-depth,apex,peak,1.3,true);
            beam(l+(r-l)*.28,base-depth,r,base-depth,1.4,true);
            for(const f of [0,.28,.59,1]) {
                const px=l+(r-l)*f,py=base-(f===1?depth:0);
                beam(px,py,apex,peak,1.44,f===1);
                peg(px,py);
            }
            beam(l,base,r-(r-l)*.28,base,1.8);
            beam(r-(r-l)*.28,base,r,base-depth,1.54,true);
            beam(l+(apex-l)*.42,base-(base-peak)*.42,r-(r-apex)*.42,base-(base+depth-peak)*.42,1.04);
        }
        // A curved wooden sill follows the lip of the stone drum. The
        // rafters remain seated even where the parapet dips in front.
        for (let i=0;i<3;i++) {
            const y=54.4+i*1.52;
            beam(1.7,y,9.6,y+1.32,1.87,i>0);
            beam(9.6,y+1.32,18.9,y,1.87,i>0);
        }
        hip(3,18,55,33,10.5,2);
        // The near roof overlaps the stone keep. Store its ribs separately
        // in the empty sky at top left, for the third depth along these rays.
        hip(2,17,25,3,9.5,2);
        hip(21,56,28,2,39,6);
    } else if (id===0x9e || id===0xab) {
        const watch = id===0x9e;
        wall(w*.16,w*.84,watch?29:22,h-10,true);
        for (let x=6;x<w-3;x+=7) post(x,watch?21:15,watch?32:25,true);
        beam(4,watch?21:15,w-5,watch?21:15,1.75,true);
    } else if (id!==0xbc) {
        const [corner, peak, eaves, depth]=houses[id]||hall;
        const shift=w*(1-corner)*.64;
        const left=2+shift, right=w-3, apex=w*peak;
        const base=h*(1-depth)-3;
        const deck=h*(eaves-.54*depth);
        // Recessed floor, far uprights and floor joists. There is no
        // front infill behind the painted doors, bays or open log shelter.
        for(let i=0;i<5;i++)
            beam(left-shift*i/5,base+depth*h*i/5,right-shift*i/5,base+depth*h*i/5,depth*h/5+.42,true);
        // The lean-tos and riverside sheds are open. Enclose the other
        // workshops with dark planks or limewashed infill behind the studs.
        const open = [0xa7,0xa8,0xae,0xa9,0xa0].includes(id);
        if (!open) {
            const timber = [0x9a,0xaa,0xc0,205].includes(id);
            if ([194,201,202,0xa2].includes(id)) wall(left,right,deck,base);
            else {
                shape([[left,deck],[right,deck],[right,base],[left,base]],timber ? "#8f552e" : "#c99b66",dark);
                for (let y=deck+2;y<base;y+=2.2)
                    stroke(left,y,right,y,timber ? "#512a1c" : "#a77a4c",.46);
            }
            shape([[left,deck],[left,base],[2,base+depth*h],[2,eaves*h]],"#603922",dark);
            for(let y=deck+2;y<base;y+=2.4) {
                stroke(left,y,2,y+depth*h,"#321a11",.56);
                stroke(left,y+.52,2,y+depth*h+.52,"#a76d43",.45);
            }
            const shade=c.createLinearGradient(0,deck,0,base);
            shade.addColorStop(0,"#3216051f");
            shade.addColorStop(1,"#1a0c02a8");
            c.fillStyle=shade;
            c.fillRect(left,deck,right-left,base-deck);
        }
        const bays=w<48?3:4;
        for (let i=0;i<=bays;i++) {
            const x=left+(right-left)*i/bays;
            post(x,deck,base,true);
            if (i) beam(x,base-1,x-(right-left)/bays,deck+1,1.44,true);
        }
        beam(left-1,deck,right+1,deck,2.1,true);
        for (const end of [left,right]) beam(end,deck,end-shift,eaves*h,1.62,true);
        // The near sill and king posts carry the rafters until the
        // painted facade closes the room. Keep the centre bay accessible.
        if (!open || [0xa7,0xa9,0xa0].includes(id)) {
            const lintel=eaves*h;
            const sill=base+depth*h;
            const limit=right-shift;
            for (const x of open ? [2,limit] : [2,limit*.32,limit*.7,limit]) {
                post(x,lintel,sill,false);
                beam(x,lintel+Math.min(5,(sill-lintel)*.46),x+(x<limit*.5?4:-4),lintel,1.36);
                peg(x,lintel);
            }
            beam(2,lintel,limit,lintel,1.66);
            beam(2,sill,limit,sill,2.14);
            beam(limit,sill,right,base,1.86,true);
        }
        const front=apex<w*.5 ? 2 : w*.34;
        const end=apex<w*.5 ? corner*w : w-2;
        for (const t of [1,.5,0]) {
            const dx=shift*t, dy=h*depth*t*.54;
            const top=5+3*(1-t), seat=eaves*h-dy;
            beam(front+dx,seat,apex+dx,top,1.7,t>0);
            beam(end+dx,seat,apex+dx,top,1.7,t>0);
            beam(front+dx,seat,end+dx,seat,1.8,t>0);
            beam(apex+dx,top,apex+dx,seat,1.17,t>0);
            peg(apex+dx,top);
        }
        beam(apex,8,apex+shift,5,1.4);
    }
    const art=id===0xbc ? drawMill(millSource,2*w,2*h,null) : c.getImageData(0,0,2*w,2*h).data;
    canvas.width=canvas.height=0;
    for (let i=0;i<art.length;i+=4) {
        const red=art[i];
        art[i]=art[i+2];
        art[i+2]=red;
    }
    return art;
}

export function constructionPlan(id, w, h, scaffold, millSource, compact = false, civic) {
    const round = id === 0x9e || id === 0xab;
    // The front rail grows over the sand. Its unbuilt pixels must reveal
    // the same floor as the complete scaffold, never the underlying meadow.
    const section = !scaffold || id === 198;
    // These open workshops and landmarks have gaps in the finished
    // facade where the temporary roof supports should still be visible.
    const freestanding = [0xa7,0xa9,0xa0].includes(id) ||
        [8,12,19,20,21,22,26,28,30].includes(id-5400+5);
    // Compact devices store the back walls at native map resolution,
    // alongside the timing mask. Supersample before compositing thin beams.
    const native = section && compact && !round && id!==0x98 && id!==0xb2 && id!==0xbc;
    const data = new Uint8Array(4 * w * h * (native ? 2 : section ? 6 : 1));
    if (section) {
        const art=elevation(id,w,h,millSource,civic);
        if (!native) data.set(art, 8*w*h);
        else {
            const stride=8*w;
            for (let row=0; row<h; ++row) for (let col=0; col<w; ++col) {
                const from=row*stride*2+8*col, to=row*stride+4*(w+col);
                const a=art[from+3], b=art[from+7], c=art[from+stride+3], d=art[from+stride+7];
                const sum=a+b+c+d;
                if (!sum) continue;
                for(let k=0;k<3;k++) {
                    const p=from+k;
                    data[to+k]=Math.round((a*art[p]+b*art[p+4]+c*art[p+stride]+d*art[p+stride+4])/sum);
                }
                data[to+3]=Math.round(sum/4);
            }
        }
    }
    const [corner, peak, eaves, depth, kind] = landmarks[id-5400] || houses[id] || hall;
    const monument = id >= 5400;
    const cell = (id - 5400) % 26;
    let x, y, u, v, inner;

    // Chamfered masonry in staggered courses. The far towers have their
    // own cylindrical return below the part visible on the final painting.
    function stone(when, along, up) {
        const row = Math.floor(up / 2.8);
        const s = along + (row & 1) * 2.7;
        const block = Math.floor(s / 5.4);
        const variation = ((row * 29 + block * 53) & 7) * .014;
        inner = when + variation * .16;
    }

    function fortress() {
        // 84 × 84. First the paved yard, rear curtain and two round keeps.
        // The painted crenels at the back remain visible above the new roof.
        const left = x < 42;
        const back = (x - (left ? 29 : 69)) / 10;
        const near = (x - (left ? 12 : 57)) / 11;
        const rim = (left ? 2 : 6) + 2.2 * (1 - sq(back));
        const base = (left ? 75 : 81) - 4.5 * sq(near);
        if (y > 56) stone(.028 + (y-56)*.002, x+.35*y, .55*y);
        else if (y > 27) {
            const wall = 55 + .1*(x-26) - y;
            stone(.049 + Math.max(0,wall)*.010, x, wall);
        } else inner = .335 + (27-y)*.019;
        if (Math.abs(back) < 1 && y < 58) {
            const up = 55 - 3.6 * sq(back) - y;
            const step = .056 + (left ? 0 : .026) + .34 * rise(y, 55, rim);
            stone(step, 12 * Math.asin(back), up);
            if (y < (left ? 14 : 19) || (left ? x < 25 && y < 19 : x > 69 && y < 32))
                return step;
        }
        // Right curtain recedes towards the shaded tower. Both courses and
        // parapet follow that oblique wall. The bridge rests on the sill.
        if (x >= 67 && y > 16) {
            const d = clamp((x-67)/14);
            return .062 + .052*(1-d) + .46*rise(y, 74-15*d, 34-15*d);
        }
        if (y > 66 && x > 15 && x < 45 && x > 19 - (y-66)*.42)
            return .04 + .067*rise(y,84,66);
        const head = (left ? 19 : 26) - 3.5*sq(near);
        if (Math.abs(near) < 1 && y >= head) {
            const level = base-y;
            return (left ? .048 : .070) + .56 * rise(y,base,head) +
                .02*near + .004*(Math.floor((x+3*(Math.floor(level/3)&1))/5)%4);
        }
        if (y >= 31) {
            const arch = Math.abs(x-34);
            const gap = Math.max(0, 1 - arch/12);
            return .106 + .44*rise(y,75,31) + .07*gap*clamp((y-28)/15) + .011*Math.floor((x-23)/6);
        }
        const slope = x < 53 ? .003*(x-25) : .008*(69-x);
        return .65 + .22*rise(y,32,12) + slope + .06*rise(y,13,7);
    }

    function castle() {
        // Walls grow along the two projected ground axes. Back courses are
        // continuous under the gate, turret shafts and all three timber roofs.
        const side=clamp((x-51)/15);
        const turn=clamp((x-44)/11);
        const second=x>28;
        const axis=second ? 46.5 : 10.5;
        const radius=(x-axis)/8.6;
        const lip=Math.sqrt(Math.max(0,1-sq(radius)));
        const crown=(second ? 57 : 56.45)+1.55*lip;
        const floor=107-14*side;
        const course=(base,y,across)=>{
            const row=Math.floor((base-y)*.5);
            const block=Math.floor((across+(row&1)*1.95)/3.9);
            return row+((row*11+block*7)&7)*.059;
        };
        // Rear curtain and walkways run up first. The taller keep continues
        // on the same datum, including behind the right-hand conical roof.
        const rear=90+clamp((16-x)/14)*14;
        // The two corners take the load before the middle bays. Advancing
        // the joints by whole block positions keeps the masonry interlocked.
        const bay=Math.floor(x/4);
        const lead=.017*clamp((Math.abs(bay-8)-1)/5)+.004*(bay%3);
        inner=y>=rear ? .012+.052*rise(y,rear,floor)+.008*(1-u)
            : .079+.0152*course(rear,y,x)+.018*(1-u)-lead;
        if(y<56 && x>=22 && x<58)
            inner=.372+.015*course(56,y,x)-.009*turn-lead*.28;
        const eave=29-6*turn;
        if(y<eave && x>=20 && x<=57) {
            inner=.645+.098*rise(y,eave,2)-.018*turn;
            return .773+.012*Math.floor((eave-y)/1.94)+.024*rise(y,eave,0)+.024*(1-turn);
        }
        // Only the triangular area above each drum belongs to the cone.
        // On the right the stone side of the keep is visible on both sides.
        const point=second ? 34 : 32;
        const cone=Math.abs(radius)<1.07*clamp((y-point+2)/20)+.08;
        if (y<crown && ((x<20 && y>=28) || (cone && y>point-2))) {
            const start=second ? .648 : .599;
            if(!second) inner=start+.082*rise(y,crown,point);
            return start+.131+.013*Math.floor((crown-y)/2.04)+.011*radius;
        }
        if(y<49 && x>=20 && x<=57) {
            // The projecting corbels sit outside the return wall. Attach
            // them only when their stone supports are already in place.
            const built=.43+.017*course(51-turn*6,y,x)+.018*(1-turn);
            return x<23 || x>55 ? Math.max(built,.61) : built;
        }
        if(Math.abs(radius)<1 && y>=crown) {
            const delay=second ? .038 : 0;
            return .082+delay+.0185*course(106+lip*3.1,y,x)+.006*radius;
        }
        if(x>51) return .088-.028*side+.0198*course(floor,y,x-y*.24);
        if(y<63) return .593+.018*Math.floor((63-y)/2.3)+.027*clamp((x-17)/22);
        const dist=Math.abs(x-28);
        const arch=86-Math.sqrt(Math.max(0,100-dist*dist));
        if(dist<10 && y>arch) {
            // Keep the passage open while the masons work on the arch.
            if(y>85 && dist<7.5) return .435+.057*rise(y,107,85);
            return .347+.091*(1-dist/10)+.043*rise(y,86,75);
        }
        return .108+.021*course(107,y,x)+.017*(1-u);
    }

    function frame() {
        // Preserve the anchored chest-height tie from the very first blow.
        // Back posts and diagonal struts start at their own ground contact.
        if (id === 198) {
            inner = .69;
            const dx=(u-.5)/.45, dy=(v-.58)/.34;
            const edge = Math.sqrt(Math.max(0,1-sq(dx)));
            // The first blow lays the entire oval. Raise posts from their
            // own feet on the rear and front halves of the timber ring.
            if (dy < -edge) return .768 + .17*rise(dy,-edge,-edge-.56) + .029*Math.abs(dx);
            // The lintel projects into the oval. Never reveal its centre
            // with the floor before the two gateposts have reached it.
            if (dy > 0) return .771 + .18*rise(dy,edge,edge-.54) + .028*(1-dx);
            return .69;
        }
        const tie = 11;
        if (h-y <= tie) return (h-y) / h;
        const rear = id === 0xaf || id === 0xb3
            ? Math.abs(2*u-1) : clamp((u-.54)*2.35);
        const z = rise(y,h-tie,0);
        const lift = .19*(.5-rear) + .038*Math.sin(u*11);
        return (tie + (h-tie)*(z + 4*z*(1-z)*lift)) / h;
    }

    function house() {
        const far = clamp((u-corner)/(1-corner));
        const foot = 1 - depth*far - .066*Math.abs(u-corner);
        const eave = eaves - .54*far*depth + .065*(u-.5);
        const bay = Math.floor(u*5);
        const course = Math.floor(y / 3);
        const joint = ((bay*3+course) % 4) * .008;
        const pitch = Math.abs(u-peak);
        inner = .013 + .456*rise(v,1-depth,.08) + .028*(1-u);
        // Fittings come after their footings, doors with the complete lintel.
        const sill=rise(v,.99,.47);
        if (v>.94 && id!==0xa7) return .14+.04*u;
        switch (id) {
            case 0xa7: if (u>.36 && v>.36 && v<.79) return .71; break; // net
            case 0xa8: if (v>.60 && u>.25 && u<.74) return .58; break; // stack
            case 0xaa: if (u>.54 && v>.54) return .60; break; // nursery
            case 0xc0: if (v>.55 && u<.78) return (u<.36 ? .40 : .57)+.04*sill; break; // open bays
            case 0x9a: if (v>.54 && u>.19 && u<.89) return u>.60 ? .64 : .43+.06*sill; break;
            case 0xa2: if (v>.55 && u>.29) return u>.60 ? .65 : .47; break; // bread stall
            case 0x9c: if (v>.46 && u<.73) return v>.71 ? .43 : .65; break; // meat counter
            case 0xa0: if (u>.41 && u<.75 && v>.39) return .68; break;
            case 0x9d: if (v>.53 && u<.72) return .57; break; // anvil
            case 194: if (v>.57 && u>.14 && u<.68) return .51; break;
            case 201: if (v>.43) return u<.36 ? .39 : u>.65 ? .68 : .54; break;
            case 202: if (v>.5 && u<.75) return u<.28 ? .38 : u>.54 ? .48 : .58; break;
            case 203: // Fit the whole round vent with the gable.
                if (Math.hypot((u-.36)*w,(v-.32)*h)<4.4) return .79;
                if (v>.45) return u<.45 ? .67 : u>.64 ? .54 : .45; break;
            case 205: // Bowyer's sign above the doorway.
                if (Math.hypot((u-.535)*w,(v-.397)*h)<6.4) return .78;
                if (v>.46 && u>.42) return u>.72 ? .69 : .49; break;
        }
        if (v >= eave) {
            const lift = rise(v,foot,eave);
            return .045 + .51*lift - .13*far*lift +
                .08*clamp(1-pitch*4) + .018*(bay%3) + joint;
        }
        const r = rise(v,eave,.06);
        const roof = .565 + .29*r + .12*clamp(1-pitch*2) - .05*far + joint;
        // The pier's temporary ridge sits above the blue tiles. Remove
        // it as the last course closes, before it detaches from the roof.
        return id===0xa7 ? Math.min(.82,roof) : roof;
    }

    function tower() {
        const bend = sq(2*u-1);
        const cornice = (id===0x9e ? .26 : .4) - .06*bend;
        const level = rise(v,.99, cornice);
        inner = .015 + .625*level + .070*bend;
        if (v >= cornice)
            return .094 + .655*level - .097*bend + .035*u;
        return .71 + .255*rise(v,cornice,0) + .045*(u-.5);
    }

    function arena() {
        const dx = (u-.5)*2;
        inner = .017 + .32*rise(v,.75,.22) + .04*sq(dx);
        const curve = Math.sqrt(Math.max(0,1-sq(dx)));
        const high = monument ? .55 : .59;
        const back = high - .14*curve;
        const front = high + .145*curve;
        // Seat the front masonry on the same step as the new sand.
        // Otherwise the old oval shows through between the two rims.
        if (!monument && v>=back) return .15;
        // The arch projects well into the sand, ahead of the front seats.
        // Lay its sill and piers before fitting the raised tiled gable.
        const gate = Math.abs(u - (monument ? .44 : .39));
        const ridge = monument ? .57 : .414;
        if (gate < (monument ? .13 : .15) && v > ridge + .69*gate)
            return .041 + .324*rise(v,1,ridge) - .025*clamp(gate/.12);
        if (v < back) return .29 + .61*rise(v,back,0) + .055*dx;
        if (v < front)
            return .04 + .09*rise(v,front,back);
        return .11 + .59*rise(v,1-.22*(1-curve),front) + .081*curve + .035*dx;
    }

    function mill() {
        // The rotor is painted onto the resting mill. Fit the arms outwards
        // from their hub only after the rear tower and the shaft are in place.
        const r = Math.hypot((x-21.55)/.89,y-26.35);
        inner = .035 + .69*rise(v,.98,.05) - .078*sq((x-28)/15) + .035*u;
        return .78 + .20*clamp(r/21);
    }

    function mine() {
        // Tunnel and rails in front of stepped rock, then the shaft house.
        const [mouth,tower] = shafts[id-0xa3];
        inner = .015 + .35*rise(v,.88,.14) + .04*Math.abs(u-mouth);
        const near = clamp(1-Math.abs(u-mouth)*4.3);
        const face = Math.floor(u*9) % 4;
        // Keep the tunnel mouth open while the two jambs go up.
        if (v>.48 && near>0) {
            if (near>.42 && v>.56) return .55;
            return .18 + .40*rise(v,.97,.48) + .048*near;
        }
        if (id!==0xa3 && v < .45 && Math.abs(u-tower)<.25)
            return .43 + .48*rise(v,.45,0) + .15*(u-tower);
        return .032 + .455*rise(v,.91,.17) + .033*face + .047*u;
    }

    // Centre and half-span of the entrance bay, crown of the doorway and
    // upper edge of the carved panel. The jambs are wider than the moving
    // leaves. A crest, sign or portcullis is installed as a single piece.
    const fronts = [
        [.385,.155,.57,.17], [.36,.13,.67,.39], [.36,.135,.63,.36],
        [.37,.15,.57,.30], [.47,.09,.75,.32], [.47,.145,.66,.29],
        [.46,.10,.73,.45], [.47,.09,.62,.27], [.25,.12,.64,.26],
        [.43,.14,.67,.55], [.37,.14,.62,.31], [.34,.16,.63,.32],
        [.41,.13,.63,.48], [.36,.12,.70,.43], [.36,.13,.68,.40],
        [.48,.09,.75,.46], [.47,.12,.70,.41], [.45,.135,.61,.22],
        [.38,.135,.60,.26], [.37,.125,.64,.39], [.44,.125,.67,.53],
        [.43,.15,.65,.38], [.45,.125,.64,.37], [.365,.14,.63,.23],
        [.42,.14,.62,.20], [.37,.155,.57,.31]
    ][cell];
    function finishLandmark(time) {
        const [centre,span,crown,crest] = fronts;
        const bay = Math.abs(u-centre)/span;
        const mission = cell+5;
        if (kind==="ring") {
            // Sand and the gate projecting over it must meet at one edge.
            const curve = Math.sqrt(Math.max(0,1-sq(2*u-1)));
            if (v>.55-.14*curve) {
                inner=1;
                if (bay<1.09 && v>crest+.035*bay) return .24;
                if (v>.51+.145*curve) return .43;
                return .24;
            }
            return time;
        }
        // The near gate closes after the side walls. Keep the floor and
        // rear wall visible through its entire opening until then.
        if (bay<1 && v>crown+.055*sq(bay)) return .46;
        if (bay<1.06 && v>crest+.03*sq(bay))
            return mission===28 ? .83 : .68;
        // Delay fittings attached to the lateral wings. Match the silhouette
        // of the wing, not a common horizontal slice through the painting.
        switch (mission) {
            case 5:  // Hoist and sacks
                if (u>.65 && v>.36) return .48;
                if (v>.45) return .47;
                break;
            case 6:  // Bags of flour and shed
                if (u>.49 && v>.52) return .50;
                if (v<.23) return .9;
                break;
            case 7:  // Hanging sign
                if (u<.22 && v>.41) return .66;
                break;
            case 8: case 15: case 19: case 23: case 28:
                // Fit the furnace, wheel and bell only after their supports.
                if (mission===23 && u>.54 && v>.81) return .69;
                if (u>(mission===28 ? .58 : .65)) return Math.max(.69,time);
                if (v>.39) return .48;
                if (mission===23 && v<.31) return .91;
                break;
            case 9: case 20:
                if (v<(mission===9 ? .20 : .445)) return .92;
                break;
            case 10: case 12: case 27: case 30:
                if (v>.39 && v<.84 && u>.13 && u<.81) return .47;
                break;
            case 11:
                if (u>.66) return Math.max(.47,time);
                if (u<.54 && v>.39 && v<.72) return .67;
                break;
            case 13: case 24:
                if (u>centre+span && v>.53) return .53;
                break;
            case 16:
                if (u>.63 && v>.38) return .48;
                if (v>.46) return .47;
                break;
            case 17:
                if (u>.7) return Math.max(.46,time);
                if (u>.25 && u<.78 && v<.42) return .88;
                break;
            case 18: // Telescope and dome
                if (u<.75 && v<.43) return .84;
                break;
            case 21:
                if (u>.59) return Math.max(.47,time);
                break;
            case 22:
                if (u>.28 && u<.63 && v<.31) return .81;
                break;
            case 26:
                if (v>.59) return .51;
                if (v<.29) return .86;
                break;
            case 29:
                if (v>.53) return .46;
                break;
        }
        return Math.max(.22,time);
    }

    function stage() {
        if (scaffold) return frame();
        if (id === 0x98) return fortress();
        if (id === 0xb2) return castle();
        if (round) return tower();
        if (id === 197) return arena();
        if (id === 0xbc) return mill();
        if (id >= 0xa3 && id <= 0xa6) return mine();
        if (id === 0x9b) { // pig pen, shelter at the far end
            inner = .018 + .38*rise(v,.76,.14) + .03*u;
            if (v<.35) return .16 + .69*rise(v,.35,0) + .115*u;
            if (v>.78) return .41 + .31*rise(v,1,.78) + .21*u;
            return .105; // Lay the pen floor all the way to its timber rails.
        }
        if (id === 0x9f || id === 0xa1) { // chimney stacks behind the furnace
            inner = .018 + .39*rise(v,.77,.17) + .052*(1-u);
            if (v>.54 && u<.73) {
                if (v>.91) return .17;
                if (u<.10 || u>.64) return .26+.25*rise(v,.92,.54);
                return v>.74 ? .49 : .63;
            }
            if (v < .56 && (id===0xa1 ? u>.68 || u<.24 : u>.55))
                return .20 + .56*rise(v,.56,.02) + .075*u;
            return .06 + .78*rise(v,1,.15) + .17*(1-sq(2*u-1)) - .13*u;
        }
        if (monument) {
            if (kind==="ring") return finishLandmark(arena());
            const side = clamp((u-corner)/(1-corner));
            const arch = clamp(1-Math.abs(u-peak)*4);
            const curve = sq(2*u-1);
            const course = Math.floor(y / 2.8);
            const stagger = .009*(Math.floor((x+2.5*(course&1))/5)%4);
            const base = .97-depth*side-.06*curve;
            const parapet = eaves-.58*depth*side+.035*(u-.5);
            // The rear parapet is visible before closing the gate arch.
            inner = .018 + .395*rise(v,1-depth,.09) + .04*(1-u) + stagger;
            if (kind==="tower" || kind==="mill") {
                const level=rise(v,.98-.09*curve,eaves-.046*curve);
                return finishLandmark(v>=eaves-.046*curve ? .16+.56*level-.094*curve+stagger :
                    .69+.26*rise(v,eaves,0) - .045*curve);
            }
            if (v<parapet) return finishLandmark(.66+.225*rise(v,parapet,.03)+.084*arch-.085*side+stagger);
            const wing = (kind==="keep" || kind==="palace") && (u<.31 || u>.58) ? -.066 : 0;
            return finishLandmark(.115+.51*rise(v,base,parapet)+.112*arch+wing-.103*side+stagger);
        }
        return house();
    }

    for (let row = 0; row < h; row++) {
        y = row + .5;
        v = y / h;
        let i = row * w * (section ? 8 : 4);
        for (let col = 0; col < w; col++) {
            x = col + .5;
            u = x / w;
            inner = 1;
            const outer = byte(stage());
            // BGRA. Fully opaque data survives atlas premultiplication.
            data[i++] = freestanding ? (native ? 72 : 144) :
                native ? 95 : section ? (round ? 175 : id===0xb2 ? 232 : 255) : 0;
            data[i++] = Math.min(outer, byte(inner));
            data[i++] = outer;
            data[i++] = 255;
        }
    }
    return data;
}
