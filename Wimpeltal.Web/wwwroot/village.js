// One small, lazily painted atlas. Each cell has its ground contact at (12,21).
const cell = 24, frames = 12, density = 3, tau = Math.PI * 2;
const atlasId = Symbol("village life");
function paint(texture) {
    const canvas = document.createElement("canvas");
    canvas.width = frames * cell * density;
    canvas.height = 16 * cell * density;
    const g = canvas.getContext("2d");
    g.scale(density, density);
    g.lineJoin = g.lineCap = "round";
    const ink = "#432919", cream = "#fff1ce", gold = "#f3b95b", brown = "#9b4e22";
    function path(d, color, outline = .43) {
        const shape = new Path2D(d);
        g.fillStyle = color;
        g.fill(shape);
        if (outline) {
            g.lineWidth = outline;
            g.strokeStyle = ink;
            g.stroke(shape);
        }
    }
    function oval(x,y,rx,ry,color,outline = 0) {
        g.beginPath();
        g.ellipse(x,y,rx,ry,0,0,tau);
        g.fillStyle = color;
        g.fill();
        if (outline) { g.strokeStyle = ink; g.lineWidth = outline; g.stroke(); }
    }
    function line(d,color,width) {
        g.strokeStyle = color;
        g.lineWidth = width;
        g.stroke(new Path2D(d));
    }
    function limb(d,color,width) {
        line(d,ink,width+.5);
        line(d,color,width);
    }
    function animal(deer, phase, grazing) {
        const coat = deer ? "#ba632d" : "#c57830";
        const back = deer ? "#83411f" : "#82401c";
        const height = deer ? 6.6 : 4.2;
        const lift = grazing ? 0 : (deer ? 2.6 : .72) * (.5 - .5 * Math.cos(phase));
        const backY = -height - lift;
        function legs(side) {
            for (const front of [-1,1]) {
                const x = front * (deer ? 3.5 : 2.45);
                const angle = phase + (deer ? side * .65 : side * Math.PI) + (front < 0 ? Math.PI : 0);
                const stride = grazing ? 0 : Math.sin(angle) * (deer ? 3.3 : 1.95);
                const knee = x + stride * .42 - front * (deer ? .95 : .54);
                const hoof = x + stride + side * .65;
                const reach = -.42 - lift * .65 - (grazing ? 0 : Math.max(0,Math.cos(angle)) * (deer ? 2.8 : 1.2));
                const joint = (backY + reach) * .5;
                limb(`M${x} ${backY} L${knee} ${joint} L${hoof} ${reach}`, side ? back : coat, deer ? .65 : .83);
                oval(hoof+.18,reach,.57,.36,deer || side ? ink : cream);
            }
        }
        legs(1);
        g.save();
        g.translate(0,backY);
        g.save();
        g.translate(deer ? -4.5 : -3, -.75);
        g.rotate(.4 * Math.sin(phase));
        if (deer) path("M0 1 Q-2 0 -1.6 -2 Q-.2 -1.5 .6 0Z",cream);
        else {
            limb("M0 .8 Q-3.7 .1 -2.8 -2.7 Q-2.5 -3.7 -1.7 -3.2",coat,1.05);
            oval(-1.95,-3.2,.72,.59,cream);
        }
        g.restore();
        if (deer) {
            path("M-5.2 .2 Q-5.8 -2.9 -2.4 -2.65 Q-.2 -2.1 3.8 -2.45 L4.7 .85 Q3 2.5 -1 1.8 Q-4.7 3 -5.2 .2Z",coat);
            path("M-5 -1.8 Q-2.5 -2 .4 -1.85 Q-3 .5 -4.6 .3Z","#d98945",0);
            path("M-2 1 Q2 1.8 4 -.5 L4 1 Q1.8 2.45 -2 1.65Z",cream,0);
            for(const [x,y] of [[-3.8,-1.28],[-2.6,-1],[-1.3,-1.1],[-3,-.25],[-1.8,-.36]]) oval(x,y,.29,.23,cream);
        } else {
            path("M-3.7 .1 Q-4 -2.2 -1.5 -2 L3.4 -2.1 L3.4 1.1 Q1 2.1 -1.7 1.4 Q-3.2 2 -3.7 .1Z",coat);
            path("M-2.8 -1.4 Q-1 -2 1.8 -1.7 Q.8 .65 -1.8 .2Z","#503228",0);
        }
        g.translate(deer ? 3.45 : 2.45,-.9);
        if (deer) {
            const dip = grazing ? Math.max(0,Math.min(1, phase/1.8, (tau-phase-tau/frames)/2.4)) : 0;
            g.translate(-.85*dip, .48*dip);
            g.rotate(grazing ? (2.18 - .09*Math.sin(phase)) * dip : .18 * Math.sin(phase));
            path("M-1.7 -.9 Q-.2 -1.9 .22 -5.3 L2 -5 Q1.6 1.8 -.1 2.1",coat);
            path("M.75 -4.3 L1.9 -4.3 Q1.4 .2 .05 1.6Z",cream,0);
            g.translate(.84,-5);
            path("M-.7 -.1 Q-3 -.7 -2.4 -2.8 Q-.5 -2.4 0 -1.05 M0 -1 Q0 -3 1.35 -3.1 L1 -.7",coat);
            path("M-1 .3 Q-1.7 -1.65 .8 -1.5 L3.4 .3 Q3.25 1.7 1.25 1 L-.6 1Z",coat);
            oval(2.18,.63,1,.48,cream);
            oval(3.14,.34,.49,.4,ink);
        } else {
            g.rotate(Math.sin(phase)*.12);
            path("M-1.15 1.55 L-1 -1.65 Q.12 -3.8 2 -2.7 L2.6 -1.2 L4 -.88 Q4 .62 2.3 .82 L1.2 2.5Z",cream);
            path("M-.9 -.42 L-.9 -2 Q.35 -4.3 2.3 -2.7 L2.8 -1.25 L1.3 -.45Z",coat,.25);
            path("M-.1 -2.7 Q-2.2 -3 -2.4 -1 L-.9 .1 Q.25 -.3 -.1 -2.7Z",back);
            oval(3.8,-.82,.54,.41,ink);
            line("M-1.1 .9 L1.55 1.4","#9d271b",.78);
            oval(1.38,1.72,.37,.44,gold);
            g.translate(.8,-1.1);
        }
        oval(.99,-.48,.38,.47,"#22170f");
        oval(1,-.62,.12,.14,"#fff");
        g.restore();
        legs(0);
    }
    // Three-quarter views. Project each leg from the near or far shoulder
    // along the road, keeping the paws on the ground during the stance.
    function diagonal(deer, phase, grazing, away) {
        const coat = deer ? "#ba632d" : "#c57830", dark = deer ? "#83411f" : "#794024";
        const dy = away ? -.41 : .41, hip = deer ? 3.35 : 2.3;
        const lift = grazing ? 0 : (deer ? 2.6 : .72) * (.5 - .5 * Math.cos(phase));
        const spine = -(deer ? 6.6 : 4.2) - lift;
        const dip = grazing ? Math.max(0, Math.min(1,phase/1.8,(tau-phase-tau/frames)/2.4)) : 0;
        function legs(far) {
            const side = far ? 1 : -1;
            const spread = side * (away ? -1 : 1) * (deer ? 1.12 : .94);
            for (const front of [-1,1]) {
                const along = front * hip;
                const angle = phase + (far ? (deer ? .65 : Math.PI) : 0) + (front < 0 ? Math.PI : 0);
                const stride = grazing ? 0 : Math.sin(angle) * (deer ? 3.3 : 1.95);
                const x = .62*along + spread, y = spine + dy*along - side*.44;
                const footX = x + .62*stride, footY = dy*(along+stride) - side*.44 - .58 -
                    lift*.65 - (grazing ? 0 : Math.max(0,Math.cos(angle)) * (deer ? 2.8 : 1.2));
                const joint = stride*.42 - front*(deer ? .94 : .48);
                limb(`M${x} ${y} L${x+.62*joint} ${(y+footY)/2+dy*joint*.5} L${footX} ${footY}`,
                    far ? dark : coat, deer ? .69 : .84);
                oval(footX+.11,footY,.5,.38,deer || far ? ink : cream);
            }
        }
        function tail() {
            g.save();
            g.translate(-hip*.72,spine-dy*hip-.36);
            g.rotate(.36*Math.sin(phase));
            if (deer) {
                if (away) oval(0,.35,1.3,1.44,cream);
                path("M.2 .4Q-2 .2-1.6-2.2Q.2-1.8 .7-.2Z",cream);
            } else {
                limb("M.4 .3Q-3.7-.6-2.5-2.9Q-2-3.8-1-3.2",coat,1.05);
                oval(-1.25,-3.22,.71,.58,cream);
            }
            g.restore();
        }
        function head() {
            const neck = .62*hip, base = spine + dy*hip;
            const x = neck + (deer ? .73+dip*2.7 : 1.04);
            const y = base - (deer ? 5.32 : 2.22) + dip*(9.65+dy*3) + .28*Math.sin(phase);
            limb(`M${neck} ${base} Q${neck+.64} ${(base+y)/2-.6} ${x} ${y}`,coat,deer ? 1.95 : 2.62);
            if (!away) line(`M${neck+.38} ${base+.65} L${x+.36} ${y}`,cream,deer ? .68 : 1.48);
            if (!deer) {
                line(`M${neck-.95} ${base-.72} l2.6 .46`,"#a22316",.81);
                if (!away) oval(neck+1,base+.14,.42,.45,gold,.17);
            }
            g.save();
            g.translate(x,y);
            g.rotate(.1*Math.sin(phase)+dip*.38);
            if (deer) {
                path("M-.75-.4Q-3-.75-2.77-2.82Q-.85-2.56-.39-1 M.33-1Q.6-3.18 2.2-3L1.56-.55Z",coat);
                line("M-2.18-2.16L-.83-1.13M1.63-2.46L.98-1.2",dark,.52);
            } else oval(1.7,-.15,1,1.54,dark,.31);
            if (away) {
                oval(1.74,-.45,1.03,.86,cream,.28);
                oval(2.42,-.8,.46,.39,ink);
            }
            oval(0,0,deer ? 1.65 : 1.94,deer ? 1.55 : 1.83,coat,.4);
            oval(-.34,-.6,1.03,.76,"#df914d");
            if (!away) {
                oval(.92,1.04,deer ? 1.06 : 1.46,1.12,cream,.3);
                oval(1.49,.93,.58,.45,ink);
                for (const eye of [-.42,1.28]) {
                    oval(eye,-.13,.34,.44,"#22170f");
                    oval(eye+.05,-.28,.13,.14,"#fff");
                }
            }
            if (!deer) path("M-1.03-1.44Q-3-1.23-2.37 1.36Q-.85 1.9-1.03-1.44Z",dark);
            g.restore();
        }
        legs(true);
        if (away) head(); else tail();
        g.save();
        g.translate(0,spine);
        g.rotate(away ? -.52 : .52);
        const length = deer ? 4.58 : 3.62;
        oval(0,0,length,deer ? 2.35 : 1.98,coat,.46);
        oval(-.51,-.66,length*.72,1.08,deer ? "#da8947" : "#503228");
        if (deer) {
            for (const [x,y] of [[-2.8,-.4],[-1.85,-.95],[-1.12,-.12],[-2.2,.51]]) oval(x,y,.27,.25,cream);
            line("M-.68 1.84Q1.44 2 2.55 1.24",cream,.54);
        }
        g.restore();
        legs(false);
        if (away) tail(); else head();
    }

    function cat(t) {
        const coat = "#db802c";
        limb(`M-1 -.8 Q-5.6 .1 -5.2 -2.3 Q-5 -3 ${-4.4+.65*Math.sin(t)} ${-3.6+.6*Math.cos(t)}`,coat,.95);
        path("M-2.5 -.35 Q-4 -2 -.65 -4.5 L1.9 -4.65 L2.1 -.5Z",coat);
        path("M-.6 -3.5 Q1 -2.5 .7 -.4 L2.35 -.4 L1.94 -3.8Z", cream,0);
        for(let i=0;i<2;i++) line(`M-2.35 ${-1.55-i*.8} l1.1 .22`,brown,.42);
        oval(.6,-.42,.72,.42,cream,.23);
        oval(2.02,-.42,.68,.4,cream,.23);
        g.translate(.96,-4.9);
        g.rotate(.095*Math.sin(t));
        path("M-1.9 -2.9 L-.6 -1.68 L.95 -1.76 L2.16 -2.84 L2.16 .1 Q1.68 1.87 0 1.76 Q-2.3 1.44 -2 .1Z",coat);
        oval(.45,.86,1.22,.73,cream);
        for(const x of [-.61,1.26]) oval(x,-.05,.31,t<.4?.1:.46,ink);
        oval(.49,.55,.29,.21,brown);
        for(const side of [-1,1]) line(`M${side+.42} .76 l${side*1.7} -.2`,cream,.16);
    }
    for(let row=0;row<5;row++) for(let i=0;i<frames;i++) {
        const a=tau*i/frames;
        g.save();
        g.translate(cell*i+12,row*cell+21);
        if(row===0) animal(false,a,false);
        if(row===1) cat(a);
        if(row===2 || row===3) animal(true,a,row===3);
        if(row===4) {
            const f=i/(frames-1);
            limb(`M2 -.9 L2.5 .1 L${2.74-1.25*f} ${-.42-1.6*f}`,"#818996",.67);
            g.translate(1.72-1.25*f,-.05-f*1.16);
            g.rotate(-.58*f);
            line("M.65 -1.3 Q2.3 -1.4 1.61 -.44 L.61 -.36",gold,.34);
            path("M-.8 -1.64 L.82 -1.64 L.69 -.08 L-.79 0Z",brown,.26);
            line("M-.56 -1.4 L-.56 -.26",gold,.23);
            oval(0,-1.6,.94,.32,cream,.17);
            oval(1.04,-.37,.51,.51,"#e8a165",.2);
        }
        g.restore();
    }
    // Rows 10–12 face the viewer, 13–15 face away. The left-handed
    // versions share the same frames, as with the original profile.
    for (let row=10;row<16;row++) for (let i=0;i<frames;i++) {
        const pose = (row-10)%3;
        g.save();
        g.translate(cell*i+12,row*cell+20);
        diagonal(pose !== 0,tau*i/frames,pose === 2,row >= 13);
        g.restore();
    }
    oval(12,132,9,3,"#27170f66");
    path("M34 141 L34 126 Q36 121 38 126 L38 141Z","#ffdd7b",1.3);
    path("M60 122 Q62 130 69 132 Q62 134 60 142 Q58 134 51 132 Q58 130 60 122Z","#ffdb58",.82);
    oval(60,132,2.5,2.5,"#fff9ce");
    g.fillStyle="#263e61"; g.fillRect(74,122,20,20);
    for(let i=0;i<5;i++) {
        g.save(); g.translate(108+i*24,132); g.rotate((i-2)*.16);
        line("M0 -9 L0 9","#d2edff",1.28); g.restore();
    }
    // The colour bands feather into one another and fade at both feet.
    const rainbow=g.createRadialGradient(144,296,0,144,296,144);
    ["#9573ea","#648af0","#56cadd","#65db7b","#f7e976","#ffab58","#ff7062"].forEach((c,i)=>
        rainbow.addColorStop(.81+i*.023,c));
    rainbow.addColorStop(.78,"#9783ee00"); rainbow.addColorStop(.98,"#ff654a00");
    g.fillStyle=rainbow;g.fillRect(0,144,288,96);
    g.beginPath();g.rect(0,144,288,96);g.clip();
    g.globalCompositeOperation="destination-in";
    const fade=g.createLinearGradient(0,144,0,240);
    fade.addColorStop(0,"white"); fade.addColorStop(.6,"white"); fade.addColorStop(1,"#ffffff00");
    g.fillStyle=fade;g.fillRect(0,144,288,96);
    texture(atlasId,canvas.width,canvas.height,density,g.getImageData(0,0,canvas.width,canvas.height).data);
}

export function createVillage(texture, draw) {
    const batch = new Float32Array(640 * 16);
    let ready = false, n = 0;
    function quad(x,y,w,h,u,v,sw,sh,z,alpha) {
        if (alpha <= 0 || n >= batch.length) return;
        batch[n++]=x; batch[n++]=y; batch[n++]=w; batch[n++]=h;
        batch[n++]=u; batch[n++]=v; batch[n++]=0; batch[n++]=0;
        batch[n++]=sw; batch[n++]=sh; batch[n++]=z; batch[n++]=0;
        batch[n++]=1; batch[n++]=1; batch[n++]=1; batch[n++]=Math.min(1,alpha);
    }
    return (clock,zoom,width,height,wind,rain,bow,bowX,bowY,bowWidth,bytes) => {
        if (!ready) { paint(texture); ready=true; }
        n=0;
        const data = new Float32Array(bytes.slice().buffer);
        for (let i=0;i<data.length;i+=7) {
            const kind=data[i], x=data[i+1], y=data[i+2], t=data[i+3], side=data[i+4], z=data[i+5], a=data[i+6];
            if (kind<4) {
                const size=zoom*(kind===0 ? .89 : kind===1 ? .87 : 1);
                const row=kind===3?4:kind===2 && t<0?3:kind;
                const lift=Math.max(0,Math.min(1,t*3,(1-t)*3));
                const frame=row===3 ? Math.min(11,Math.floor((1+t/1.75)*frames+1e-5)) : kind===3 ? Math.round(lift*11) : Math.floor((kind===1?t*.36:Math.abs(t))*frames)%frames;
                if (kind!==3) {
                    const r=(kind===2?6:kind===0?4:3)*size;
                    quad(x-r,y-size*1.25,r*2,size*2.5,0,120,cell,cell,.039,a);
                }
                const view = Math.abs(side);
                const source = view <= 1 ? row : (view === 2 ? 10 : 13) + (row === 0 ? 0 : row-1);
                quad(x-12*size,y-(view <= 1 ? 21 : 20)*size,cell*size,cell*size,(frame+(side<0?1:0))*cell,
                    source*cell,side<0?-cell:cell,cell,z,kind===3?a*Math.min(1,lift*3):a);
            } else if(kind===4) {
                for(let k=-1;k<=1;k++) {
                    const h=(k?2.2:3.1)*zoom;
                    quad(x+(side*3+k*1.6)*zoom-.9*zoom,y-zoom*(21+t*2.1)-h,1.8*zoom,h,
                        24,120,cell,cell,z,Math.sin(Math.PI*t));
                }
            } else {
                for(let k=-3;k<=3;k++) {
                    const r=zoom*(k%2?2:3)*(1-.45*t);
                    quad(x+k*zoom*(1.1+2.1*t)-r,y-(11+(15-Math.abs(k)*2)*t-4*t*t)*zoom-r,
                        r*2,r*2,48,120,cell,cell,z,Math.sin(Math.PI*t)**.6);
                }
            }
        }
        if (rain>0) {
            quad(0,0,width,height,78,126,8,8,.081,rain*.13);
            const drops=Math.min(300,Math.ceil(width*height/2000));
            for(let i=0;i<drops;i++) {
                const speed=175+(i*37%140), size=7+speed*.021;
                const distance=clock*speed;
                const y=(i*173.67+distance)%(height+size)-size;
                const x=(i*317.17+wind*y*.33+width)%width;
                quad(x,y,size,size,96+cell*Math.round(2-2*wind),120,cell,cell,.082,rain*(.22+i%5*.058));
            }
        }
        if (bow>0) {
            const w=bowWidth*zoom;
            quad(bowX-w/2,bowY-w/3,w,w/3,0,144,288,96,.08,bow*.32);
        }
        if (n) draw(atlasId,n/16,height,batch.subarray(0,n));
    };
}

