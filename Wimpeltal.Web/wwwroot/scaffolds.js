// One timber palette and scale for the main building and its lookout.
export function scaffoldTimber(c,id) {
    const rail = "#462315";
    function stroke(x, y, xx, yy, color, size) {
        c.beginPath();
        c.moveTo(x, y);
        c.lineTo(xx, yy);
        c.strokeStyle = color;
        c.lineWidth = size;
        c.stroke();
    }
    function oval(x, y, rx, ry, fill) {
        c.beginPath();
        c.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2);
        c.fillStyle = fill;
        c.fill();
    }
    // Grain and chisel marks run along the timber. Use a repeatable pattern
    // so the frame does not change after loading or in the charred phase.
    let seed = id;
    function roll() {
        seed = Math.imul(seed, 1664525) + 1013904223 >>> 0;
        return seed / 4294967296;
    }
    function beam(x, y, xx, yy, thickness, shadow = false) {
        const length = Math.hypot(xx - x, yy - y);
        c.save();
        c.translate(x, y);
        c.rotate(Math.atan2(yy - y, xx - x));
        c.scale(1, thickness);
        c.fillStyle = shadow ? "#3c2119" : rail;
        c.fillRect(-.15, -.52, length + .3, 1.04);
        c.fillStyle = shadow ? "#804123" : "#ae5d2c";
        c.fillRect(.14, -.36, length - .28, .7);
        c.fillStyle = shadow ? "#ac6435" : "#dc8e43";
        c.fillRect(.14, -.34, length - .28, .41);
        c.fillStyle = shadow ? "#d59655" : "#ffca77";
        c.fillRect(.2, -.36, length - .4, .12);
        c.fillStyle = "#572b19a6";
        c.fillRect(.2, .18, length - .4, .16);
        for (let i = 0; i < length * .9; i++) {
            const at = roll() * (length - 1) + .25;
            c.fillStyle = i % 2 ? "#60291391" : "#ffe09875";
            c.fillRect(at, roll() * .37 - .24, Math.min(length - at - .23, .6 + roll() * 3), .09);
        }
        if (length > 9 && roll() > .35) {
            const at = length * (.25 + .45 * roll());
            oval(at, -.04, .66, .12, "#6b331f");
            oval(at, -.04, .36, .05, "#cf8041");
        }
        c.restore();
    }
    function peg(x, y) {
        oval(x, y, .54, .56, "#482117");
        oval(x, y - .1, .32, .32, "#ac8764");
        oval(x - .08, y - .21, .17, .16, "#fff3ca");
    }
    function post(x, y, foot, dim) {
        beam(x, foot, x, y, 2.48, dim);
        oval(x, y, 1.33, .61, rail);
        oval(x, y, 1.02, .38, "#ffcf86");
        oval(x, y, .55, .21, "#b26d34");
        if (dim) return;
        c.fillStyle = "#4b2a19";
        c.fillRect(x - 1.27, foot - 2.1, 2.54, 1.38);
        for (let i = 0; i < 2; i++)
            stroke(x - 1.25, foot - 1.89 + i * .63, x + 1.15, foot - 1.66 + i * .63,
                "#deb26c", .32);
    }
    return {stroke,oval,roll,beam,peg,post};
}

// The two tournament grounds share the ordinary arena's open ring.
// Their stands are taller and the entrance is closer to the centre.
export function arenaFloor(c,w,h,{stroke,oval,roll,beam},civic,tall=false) {
    // Follow the oval stands, leaving the yard and front entrance clear.
    const cx = w * .5, cy = h * (tall ? .648 : .579);
    const rx = w * .452, ry = h * (tall ? .275 : .334);
    oval(cx,cy+.35,rx+.4,ry+.45,"#54291466");
    oval(cx,cy,rx,ry,"#c89054");
    c.save();
    c.beginPath();
    c.ellipse(cx,cy,rx-.35,ry-.28,0,0,Math.PI*2);
    c.clip();
    if (civic) {
        const [x,y,width,height] = civic.cells[3];
        c.drawImage(civic.image,x+.56*width,y+.512*height,width*.14,height*.072,
            cx-rx,cy-ry,rx*2,ry*2);
    }
    c.translate(cx,cy);
    c.scale(1,ry/rx);
    const sand = c.createRadialGradient(0,0,0,0,0,rx);
    sand.addColorStop(0,"#ffe3a930");
    sand.addColorStop(.72,"#c987403a");
    sand.addColorStop(1,"#79391794");
    c.fillStyle=sand;
    c.fillRect(-rx,-rx,rx*2,rx*2);
    c.restore();
    for (let i=0;i<132;i++) {
        const a=roll()*2*Math.PI, r=Math.sqrt(roll());
        const x=cx+(rx-2)*Math.cos(a)*r, y=cy+(ry-2)*Math.sin(a)*r;
        stroke(x,y,x+.4+roll(),y,i%3 ? "#ffe1a272" : "#84532c75",.32);
    }
    // Two unfastened boards rest on the sand inside the gate.
    stroke(cx-12.4,cy+4.8,cx+2.6,cy+2.8,"#61361e9a",2.7);
    for (let i=0;i<2;i++) beam(cx-13,cy+3+i*1.45,cx+2,cy+1+i*1.45,1.34);
    return {cx,cy,rx,ry};
}

function arenaScaffold(c,w,h,timber,civic,tall=false) {
    const {cx,cy,rx,ry} = arenaFloor(c,w,h,timber,civic,tall);
    const {oval,beam,peg,post} = timber;
    const nodes = Array.from({length:17},(_,i)=>{
        const shift = tall && i>8 ? .25*Math.sin((i-8)*Math.PI/8) : 0;
        const angle=Math.PI + i*Math.PI/8 - shift;
        const back=i<=8;
        const x=cx+rx*Math.cos(angle), y=cy+ry*Math.sin(angle);
        const height = tall ? (back ? .238 : .175)*h : back ? 9.3 : 8.3;
        return {x,y,top:y-height};
    });
    for (let i=0;i<16;i++) {
        const a=nodes[i], b=nodes[i+1], rear=i<8;
        if (i!==13) oval(a.x+.72,a.y+.64,2.25,.85,"#39241566");
        if (i!==12 && i!==13) {
            beam(a.x,a.y-.5,b.x,b.y-.5,1.9,rear);
            beam(a.x,a.top+1.8,b.x,b.top+1.8,1.55,rear);
            if (tall) beam(a.x,a.top+4,b.x,b.top+4,2.4,rear);
            if(i%2) beam(a.x,a.top+2,b.x,b.y-.6,1.15,rear);
            else beam(b.x,b.top+2,a.x,a.y-.6,1.15,rear);
        }
        if (i!==13) {
            post(a.x,a.top,a.y+.7,rear);
            peg(a.x,a.top+1.6);
        }
    }
    // Leave the two central bays open for the future stone gateway.
    for (const i of [12,14]) {
        const p=nodes[i];
        post(p.x,p.top-2,p.y+.7,false);
        peg(p.x,p.top);
    }
    beam(nodes[14].x-.5,nodes[14].top-.5,nodes[12].x+.5,nodes[12].top-.5,1.8);
    // A short ladder leans onto the left-hand working platform.
    const foot = nodes[14];
    for (const dx of [-2.4,2.4]) oval(foot.x+dx+.3,foot.y+3.55,1.5,.66,"#3515068a");
    for (let i=0;i<=5;i++) {
        const x=foot.x+3-i*.48, y=foot.y-9+i*2.3;
        beam(x-2.3,y,x+2.3,y,.94);
    }
    for (const side of [-2.4,2.4]) beam(foot.x+side+3.3,foot.y-10.3,foot.x+side,foot.y+3.5,1.22);
}

// The covered campaign buildings have matching front frames. Recess
// a second timber wall behind them and join the two with working platforms.
export function landmarkScaffold(c, image, crop, cell, width, height) {
    const w=width/2, h=height/2, rows=cell-26;
    const timber=scaffoldTimber(c,cell);
    const {beam,peg}=timber;
    c.save();
    c.scale(2,2);
    if (rows===9 || rows===20) {
        arenaScaffold(c,w,h,timber,null,true);
        c.restore();
        return;
    }
    const back = x => 7+x*(w-10)/w;
    const rear = y => y*.87;
    c.drawImage(image,...crop,back(0),0,back(w)-back(0),rear(h));
    c.globalCompositeOperation="source-atop";
    c.fillStyle="#321e1888";
    c.fillRect(0,0,w,h);
    c.globalCompositeOperation="source-over";
    // Measure the occupied span on each floor of the original front.
    // This leaves the roofs of the lower wings and the gaps between spires open.
    c.drawImage(image,...crop,0,0,w,h);
    const data=c.getImageData(0,0,width,height).data;
    function floorAt(y) {
        let l=w, r=0;
        for(let x=0;x<w;x++)
            if(data[8*(Math.floor(y)*width+x)+3]>=192) {
                l=Math.min(l,x);
                r=x;
            }
        return [l,r];
    }
    for (const fraction of [.45,.71]) {
        const y=Math.floor(h*fraction), [l,r]=floorAt(y);
        if (r-l<8) continue;
        for (let s=4;s>=0;s--) {
            const t=s/4;
            const py=y+(rear(y)-y)*t;
            beam(l+(back(l)-l)*t,py,r+(back(r)-r)*t,py,(y-rear(y))/4+.4,s>1);
        }
        beam(l-.8,y+1,r+.8,y+1,1.9);
        for(const x of [l+1,r-1]) peg(x,y+1);
        if (fraction>.6) {
            const anchor=l+(r-l)*.23, foot=h-2;
            for(let i=1;i<8;i++) {
                const row=foot-i*(foot-y)/8;
                beam(anchor-4+i*.29,row,anchor+1+i*.29,row+.36,1.09);
            }
            for(const x of [anchor-4,anchor+1]) beam(x,foot,x+2.6,y-2,1.21);
        }
    }
    c.restore();
}

// The atlas contains one drawing per footprint. Coordinates below are world
// units, so the thickness of a rail stays the same on a tower and a sawmill.
export function drawScaffold(id, width, height, civic) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const c = canvas.getContext("2d", { willReadFrequently: true });
    c.scale(4, 4);
    const w = width / 4, h = height / 4;
    const mine = id === 0xb9;
    const bays = w < 35 ? 2 : w < 52 ? 3 : 4;
    const left = 2.2, right = w * .77, rear = w - 2.2 - right;
    const depth = Math.min(9.5, h * .24);
    const base = h - 3.8, top = depth + 2.8;
    const deck = top + (base - top) * .47;
    const {stroke,oval,roll,beam,peg,post}=scaffoldTimber(c,id);
    function across(x, y, step) {
        return x + (y - x) * step / bays;
    }
    if (id === 0xaf) {
        // The 80 × 61 frame starts at (2,23) in the 84 × 84 fortress.
        // Follow the round bastions and the recessed gate. Each post must
        // disappear beneath the masonry as it rises from the bottom.
        const front = [[3,47],[10,51],[18,48],[41,51],[49,56],[58,57],[64,53],[70,44],[75,37]];
        const back = [front[0],[11,40],[19,35],[33,36],[47,37],[61,38],front[front.length-1]];
        for (const line of [back, front]) {
            const dim = line === back;
            for (let i = 1; i < line.length; i++) {
                const [x,y] = line[i-1], [u,v] = line[i];
                const gate = !dim && i === 3;
                if (!gate) {
                    beam(x,y-2,u,v-2,1.52,dim);
                    beam(x,y-(i%2 ? 2 : 15),u,v-(i%2 ? 15 : 2),1.35,true);
                }
                if (i%2 && !gate) beam(x,y-15,u,v-29,1.4,true);
                for (const level of [15,29]) {
                    beam(x,y-level-1.3,u,v-level-1.3,1.55,dim);
                    beam(x,y-level,u,v-level,2.1,dim);
                }
                beam(x,y-33,u,v-33,1.2,dim);
            }
            for (const [x,y] of line) {
                post(x,y-33.5,y,dim);
                for (const level of [15,29]) peg(x,y-level);
            }
        }
        // Ladder on the near bastion, clear of the drawbridge.
        for (let i = 1; i < 8; i++) beam(50+i*.25,57-i*2,55+i*.25,57.5-i*2,1);
        for (const x of [50,55]) beam(x,57,x+2.2,40,1.25);
        return c.getImageData(0,0,width,height).data;
    }
    if (id === 0xb3) {
        // Three octagonal lifts around the watchtower. The rear stays in
        // shade, the front bay straddles the entrance at the tile centre.
        const cx=w/2, foot=h-7;
        const ring=Array.from({length:8},(_,i)=>{
            const angle=(i-1.5)*Math.PI/4;
            return [cx+Math.sin(angle)*17, Math.cos(angle)*5.3];
        });
        const levels=[foot,foot-17,foot-34,foot-49];
        for (const rear of [true,false]) {
            for (let i=0;i<8;i++) {
                const [x,y]=ring[i], [u,v]=ring[(i+1)%8];
                if ((y+v < -.01)!==rear) continue;
                const front=i===1;
                for (let j=1;j<levels.length;j++) {
                    const high=levels[j],low=levels[j-1];
                    if (!front || j>1) {
                        const reverse=(i+j)%2;
                        beam(x,(reverse?low:high)+y,u,(reverse?high:low)+v,1.23,true);
                    }
                    for (let k=2;k>=0;k--) {
                        const inset=k*.083;
                        beam(x+(cx-x)*inset,high+y*(1-inset)-k*.54,
                             u+(cx-u)*inset,high+v*(1-inset)-k*.54,1.4,rear);
                    }
                    beam(x,high+y+1,u,high+v+1,1.92,rear);
                    beam(x,high+y-4.25,u,high+v-4.25,1.07,rear);
                }
            }
            for(const [x,y] of ring) {
                if((y<0)!==rear) continue;
                post(x,levels[3]+y-4.56,foot+y,rear);
                for(const level of levels.slice(1)) {
                    peg(x,level+y+1);
                    stroke(x-.96,level+y-3.88,x+.87,level+y-4.47,"#f6cc87",.41);
                }
            }
        }
        // A ladder up the left flank, clear of the front door and flag.
        for(let i=0;i<8;i++) beam(2+i*.28,foot-2*i,6+i*.28,foot-2*i+.55,1);
        for(const x of [2,6]) beam(x,foot+1,x+2.48,foot-17,1.19);
        return c.getImageData(0,0,width,height).data;
    }
    if (id === 198) { // CustomSprites.ArenaFrameIndex, 70 × 49
        arenaScaffold(c,w,h,{stroke,oval,roll,beam,peg,post},civic);
        return c.getImageData(0,0,width,height).data;
    }
    if (id === 199 || id === 200) {
        // Same origin as the finished hut. The log shelter runs almost to
        // the ground, while the forester has an upstairs room and a nursery.
        const forest = id === 200;
        const l = forest ? 7 : 3, r = forest ? 26 : 31, apex = forest ? 18 : 17;
        const floor = h - 4, eave = forest ? 23 : floor - 1;
        const rise = forest ? 4 : 5, run = forest ? 8 : 10;
        const ridge = forest ? 7 : 5;
        const gable = (dx,dy,back) => {
            const x = apex+dx, y = ridge+dy, end = eave-(back ? rise : 0);
            beam(l+dx-1,end,x+1.25,y-1.6,1.95,back);
            beam(r+dx+1,end,x-1.25,y-1.6,1.95,back);
            const cross = y + (end-y)*.62;
            beam(x-(apex-l)*.62,cross,x+(r-apex)*.62,cross,1.65,back);
            peg(x,y);
        };
        oval("#35231555",w*.5,floor-1,w*.45,3);
        for (let i=0; i<4; ++i)
            beam(l+run*i/4,floor-rise*i/4,r+run*i/4,floor-rise*i/4,1.7,true);
        // Rear ridge slopes away more gently than the floor in this view.
        gable(run,-1,true);
        for (const x of [l,r]) beam(x,eave,x+run,eave-rise,1.9,true);
        beam(apex,ridge,apex+run,ridge-1,2.1,true);
        for (const t of [.35,.68])
            beam(apex+(r-apex)*t,ridge+(eave-ridge)*t,apex+(r-apex)*t+run,ridge+(eave-ridge)*t-1-(rise-1)*t,1.35,true);
        if (forest) {
            for (const x of [l,17]) post(x,eave-1,floor,false);
            beam(l-1,eave,r+1,eave,2.1);
            beam(17,floor,r,eave,1.45);
            post(r+run,eave-rise,floor-rise,true);
            beam(r+run,floor-rise,40,floor-4,1.5,true);
            post(r,eave-1,floor,false);
            post(40,21,floor-4,false);
            for (const y of [26,34,floor]) beam(r,y,40,y-4,1.54);
            beam(r,floor,40,30,1.35);
            beam(l,30,12,26,1.48);
            beam(12,26,17,30,1.48);
        } else {
            for (const x of [l+4,r-4]) post(x,20,floor,false);
            beam(l+4,21,r-4,21,1.8);
            beam(r-10,floor,r-4,21,1.55);
        }
        gable(0,0,false);
        const tie = h-8.8;
        beam(l,floor,r,floor,1.95);
        beam(l,tie,forest ? 28 : r,tie,2.3);
        for (const dx of [-7,-5,5,7]) peg(Math.floor(w/2)+dx,tie);
        return c.getImageData(0,0,width,height).data;
    }
    // Contact shade and the planked floor, receding up and to the right.
    for (let i = 0; i <= bays; i++)
        oval(across(left, right, i) + .35, base + 1.23, 2.2, .88, "#44221765");
    for (let i = 0; i < 6; i++) {
        const t = 1 - i / 6;
        beam(left + t * rear, base - t * depth, right + t * rear, base - t * depth, depth / 6 + .3, i < 3);
    }
    beam(left, base, right, base, 1.82);
    if (mine) {
        const cx = w * .48, cy = base - depth * .58;
        oval(cx, cy, 6.6, 2.8, "#663a24");
        oval(cx, cy, 6.21, 2.38, "#c27539");
        oval(cx, cy + .44, 5.81, 1.95, "#351f19");
        stroke(cx - 2.6, cy - 1.39, cx - 3.22, cy + 1, "#92613a", .68);
        stroke(cx + .8, cy - 1.39, cx + .18, cy + 1, "#92613a", .68);
        stroke(cx - 2.93, cy - .48, cx + .5, cy - .48, "#8d5732", .52);
    }
    for (let i = 0; i <= bays; i++) {
        const x = across(left, right, i) + rear;
        post(x, top - depth - 1.17, base - depth, true);
    }
    for (const y of [top, deck])
        beam(left + rear - 1.35, y - depth, right + rear + 1.38, y - depth, 1.97, true);
    // Corner braces, side rails and the narrow upper walkway.
    for (const x of [left, right]) {
        beam(x, base - .6, x + rear, deck - depth, 1.72, true);
        for (const y of [top, deck, base])
            beam(x, y, x + rear, y - depth, 1.85, x === right);
        post(x + rear / 2, top - depth / 2 - .7, base - depth / 2, x === right);
    }
    for (let i = 0; i <= 2; i++) {
        const shift = 2 - i;
        beam(left + shift * rear / depth, deck - shift, right + shift * rear / depth, deck - shift, 1.53);
    }
    beam(left, base, across(left, right, 1), deck, 2.05);
    if (bays >= 3) beam(right, base, across(left, right, bays - 1), deck, 2.05);
    for (let i = 0; i <= bays; i++) {
        const x = across(left, right, i);
        post(x, top - 2.35 - .6 * roll(), base + 1.36, false);
        if (i === 0 || i === bays) {
            c.fillStyle = "#59301e5c";
            c.fillRect(x - 1, deck + .7, 2, .97);
        }
    }
    for (const y of [top, deck]) {
        beam(left - 1.45, y, right + 1.56, y, y === top ? 1.78 : 2.38);
        for (let i = 0; i <= bays; i++) peg(across(left, right, i), y);
    }
    // The builder drives the lower tie at chest height. Its position is
    // measured from the foundation, independent of the number of floors.
    const tie = base - 5;
    beam(left, tie, right, tie, 2.65);
    for (const dx of [-7, -5, 5, 7]) peg(Math.floor(w / 2) + dx, tie);
    if (bays >= 3) {
        const hook = left + (right - left) / bays * .65;
        const drop = Math.min(5.7, (base - deck) * .67);
        for (const color of ["#432213", "#f2b557"]) {
            for (const dx of [-.45, .45]) {
                c.beginPath();
                c.ellipse(hook + dx, deck + drop * .43, 1.24, drop * .68, -.15, 0, 2 * Math.PI);
                c.strokeStyle = color;
                c.lineWidth = color === "#432213" ? 1.04 : .49;
                c.stroke();
            }
        }
        stroke(hook - 1.94, deck + 1.6, hook + 1.65, deck + 1.13, "#61331b", 1.21);
        stroke(hook - 1.94, deck + 1.36, hook + 1.65, deck + .9, "#ffd178", .46);
    }
    // The ladder rests against the front edge of the work platform.
    const lx = right - (right - left) / bays * .5;
    const ly = deck - 2, foot = h - .75;
    const steps = Math.round((foot - ly) / 2.47);
    for (let i = 1; i < steps; i++) {
        const x = lx - 3 * i / steps, y = ly + (foot - ly) * i / steps;
        beam(x - 2.5, y, x + 2.5, y, 1.35);
    }
    for (const x of [lx - 2.5, lx + 2.5]) {
        beam(x - 3, foot, x, ly, 1.76);
        peg(x - 6 / (foot - ly), deck);
    }
    return c.getImageData(0, 0, width, height).data;
}
