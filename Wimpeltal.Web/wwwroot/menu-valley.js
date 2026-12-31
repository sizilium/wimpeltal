const river = [
        [780,1119,1141],[802,1099,1161],[822,1099,1220],[840,1087,1263],
        [852,1104,1287],[868,1072,1267],[883,1049,1300],[896,986,1310],
        [906,965,1260],[919,928,1210],[937,878,1189],[950,923,1199],
        [967,970,1249],[990,1018,1288],[1004,1045,1278],[1024,1110,1253]
    ];

// Each waypoint gives the ground under the feet and the apparent size.
// Integrate in strides, not pixels, so the downhill and distant steps have
// the same cadence. The third view follows the bend into the orchard.
const lane = [
    [60,646,.61],[156,677,.65],[268,723,.74],[330,747,.79],
    [410,776,.84],[476,799,.87],[533,815,.91],[582,823,.94],
    [622,829,.95],[666,828,.93],[740,816,.89],[832,800,.85],
    [921,785,.8],[968,775,.77],[1012,766,.76],[1059,754,.74],
    [1112,745,.72],[1160,741,.71],[1200,740,.70],[1250,741,.69],
    [1283,741,.68],[1352,733,.64],[1415,720,.59],[1454,705,.56],
    [1488,685,.52],[1510,660,.48],[1552,647,.45],[1610,639,.44]
];
let crossing = 0;
for (let i=0;i<lane.length;i++) {
    const [x,y,size] = lane[i];
    if (i) {
        const [u,v,last] = lane[i-1];
        crossing += Math.hypot(x-u,1.58*(y-v))/(34.8*(size+last)/2);
    }
    lane[i].push(crossing);
}

// Restore the actual painted boards, rails and leaves in the foreground.
// Trace the rails between their posts. Keep the gaps open for the legs.
function foreground(image) {
    const mask = document.createElement("canvas");
    mask.width=1536;mask.height=262;
    const c=mask.getContext("2d");
    c.translate(0,-600);
    c.lineCap=c.lineJoin="round";
    function stroke(width,...points) {
        c.lineWidth=width;
        c.beginPath();
        for (const [x,y] of points) c.lineTo(x,y);
        c.stroke();
    }
    c.fill(new Path2D("M0 600H151L141 650L137 699L183 698L212 711L239 732L268 748L285 801H0Z M121 600L163 600L244 661L245 647L255 644L274 648L277 681L270 697L266 763L237 747L242 683Z"));
    function fence(posts,bridge) {
        for (let i=0;i<posts.length;i++) {
            const [x,y,h,w]=posts[i];
            stroke(w,[x,y],[x,y+h]);
            if (!i) continue;
            const [u,v,k]=posts[i-1];
            stroke(bridge?3.9:2.9,[u,v+4],[x,y+4]);
            if (bridge) {
                stroke(2.2,[u,v+5],[x,y+h],[u,v+k],[x,y+5]);
            } else stroke(3,[u,v+k-5],[x,y+h-5]);
        }
    }
    fence([[157,654,18,3],[190,673,19,3],[230,695,20,3],[267,701,22,3],
        [288,709,20,3],[320,724,22,4],[361,744,23,4],[409,765,24,5],
        [452,785,23,5],[476,794,22,5],[510,806,24,5],[552,817,24,5],[597,827,24,6]]);
    fence([[988,769,16,4],[998,765,20,5],[1032,752,23,6],[1059,746,21,4],
        [1086,740,23,6],[1112,735,22,4],[1138,730,24,5],[1157,728,23,4],
        [1179,726,23,4],[1206,724,24,6],[1228,727,22,4],[1252,729,20,5],[1277,732,19,5]],true);
    // Keep the entire matte on the GPU. Reading the leaves back into a
    // software canvas would stall the first frame on some mobile browsers.
    c.fill(new Path2D(
        "M872 770L879 769L876 762L887 761L881 757L884 742L893 741L900 752L903 743L901 734"+
        "L911 729L918 735L926 728L935 732L940 745L934 752L947 755L953 762L951 768L957 777"+
        "L952 783L946 781L945 792L938 795L931 792L927 786L918 798L920 810H911L912 795L900 786"+
        "L898 793L889 796L882 789L876 790L878 782L870 781L875 775Z"+
        "M1301 758L1309 744L1317 751L1320 736L1328 733L1335 736L1340 730L1347 736L1353 733"+
        "L1359 738L1364 736L1370 743L1376 755L1375 767H1301Z"+
        "M1418 729L1446 717L1450 711L1464 708L1474 717L1477 701L1491 687L1498 691L1505 701"+
        "L1511 685L1522 677L1536 680V740H1418Z"+
        "M269 766L272 749L279 753L280 740L286 746L292 741L288 755L298 757L306 744L313 737"+
        "L318 740L314 747L321 751L314 754L324 756L333 752L332 762L326 765L329 773L277 782Z"
    ));
    c.globalCompositeOperation="source-in";
    c.drawImage(image,0,0);
    return mask;
}

// Coordinates in the original 1536 × 1024 painting. Small, independently
// clipped layers keep the horizon, masonry and mill axle stationary.
export function menuValley(stage,active) {
    const reduced = matchMedia("(prefers-reduced-motion: reduce)");
    const image = new Image();
    let walkers,near;
    const canvas = document.createElement("canvas");
    canvas.setAttribute("aria-hidden","true");
    canvas.id = "valley-life";
    // A slow device draws fewer pictures per second instead of blocking the menu.
    let ctx, frame, elapsed = 0, previous = 0, cost = 0;
    const {sin,cos,PI} = Math;
    const flowers = [
        [new Path2D("M0 719 L7 719 22 750 19 788 0 803Z"),0,803,0],
        [new Path2D("M27 754 L31 735 38 722 52 702 59 725 54 758 39 793 30 780Z"),12,793,.25],
        [new Path2D("M57 749 L71 729 89 698 96 710 94 735 83 750 68 756 60 769Z"),45,769,.52],
        [new Path2D("M98 764 L110 739 137 710 140 723 127 754 110 768Z"),88,768,.7],
        [new Path2D("M116 783 L130 764 147 752 145 771 130 797 108 810Z"),98,810,.95],
        [new Path2D("M136 792 L159 768 174 766 171 783 153 802 131 809Z"),119,809,1.3],
        [new Path2D("M135 838 L162 817 190 800 194 805 176 830 150 849 136 852Z"),133,852,1.5]
    ];
    // The painting is cropped to cover the screen. Keep the flight above
    // the valley even in portrait, leaving room for the enlarged profile.
    let sky;
    const framing = new ResizeObserver(([{contentRect:{width:w,height:h}}])=>{
        const zoom = Math.max(w/1536,h/1024);
        if (!zoom) return;
        const reach = Math.min(148,w*.115);
        const right = w - (w<=700 || h<=520 ? 108 : 160);
        const title = stage.querySelector("#title")?.getBoundingClientRect().top || h;
        const y = Math.max(21,Math.min(96,h*.073,title*.48));
        sky = {x:768+(right-reach-w/2)/zoom, y:512+(y-h/2)/zoom,
            rx:reach/zoom, ry:Math.min(y*.54,y-15)/zoom, size:Math.max(1,.82/zoom)};
    });
    const enabled = () => active() && !document.hidden && !reduced.matches;
    function update() {
        if (!enabled()) {
            cancelAnimationFrame(frame);
            previous = frame = 0;
            walkers = near = null;
            if (canvas.isConnected) {
                framing.disconnect();
                canvas.remove();
                canvas.width = canvas.height = 1;
            }
            return;
        }
        if (frame) return;
        if (!image.src) {
            // Use the exact versioned CSS URL, including offline packages.
            const url = getComputedStyle(stage).backgroundImage.match(/url\(["']?([^"')]+menu-landscape\.webp[^"')]*)/);
            if (url) image.src = url[1];
            return;
        }
        if (!image.naturalWidth) return;
        canvas.width = 1536;
        canvas.height = 1024;
        ctx = canvas.getContext("2d");
        if (!ctx) return;
        const sheet="menu-walkers.webp";
        const version=JSON.parse(document.getElementById("full-art")?.textContent || "{}")[sheet];
        walkers=new Image();
        walkers.src=sheet+(version?"?art="+version:"");
        stage.append(canvas);
        framing.observe(canvas);
        frame = requestAnimationFrame(paint);
    }
    image.onload = update;
    document.addEventListener("visibilitychange",update);
    reduced.addEventListener?.("change",update);
    update();
    return update;

    function paint(now) {
        if (!enabled()) return update();
        frame = requestAnimationFrame(paint);
        if (previous && now-previous < Math.max(49,Math.min(200,cost*4))) return;
        if (previous) elapsed += Math.min(200,now-previous)/1000;
        previous = now;
        const started = performance.now();
        ctx.clearRect(0,0,1536,1024);
        // Each cloud bank translates as a whole in the centre. The ends
        // gradually slow to zero at the edges of the clear sky.
        drift(453,119,545,94,30*sin(elapsed*.18));
        drift(940,0,596,143,21*sin(elapsed*.22+.4));
        // Branch forks and the mast stay clear of the moving leaf tips.
        leaves(407,76,376,446,145,0);
        leaves(470,61,448,512,115,.8);
        leaves(535,77,523,584,121,1.4);
        smoke(1338,417,19,30,3);
        smoke(1389,395,22,40,4);
        smoke(1439,362,64,67,10);
        smoke(1459,521,12,25,2);
        flag(250,77,110,45,4.5);
        flag(343,171,32,15,1.6);
        flag(418,220,29,14,1.5);
        wheel();
        water();
        wheat();
        stroll();
        lavender();
        wildlife();
        cost += (performance.now()-started-cost)*.2;
    }
    // Trace individual flower heads, leaving the gaps between them, the
    // basket and the sunlit rock fixed. Each stem pivots around its base.
    function lavender() {
        for (const [outline,x,y,phase] of flowers) {
            const t = elapsed * 1.65 + phase;
            const bend = .022*sin(t) + .011*sin(2.1*t);
            ctx.save();
            ctx.clip(outline);
            ctx.transform(1,0,-bend,1,bend*y,0);
            ctx.drawImage(image,x,694,64,y-694,x,694,64,y-694);
            ctx.restore();
        }
    }
    function stroll() {
        if (!walkers?.complete || !walkers.naturalWidth) return;
        near ??= foreground(image);
        const seconds=(elapsed+6)%124;
        let bit;
        function walk(row,phase,dir) {
            const distance=dir>0?phase:crossing-phase;
            if (distance<0 || distance>crossing) return;
            let i=1;
            while (lane[i][3]<distance) i++;
            const [u,v,last,begin]=lane[i-1], [endX,endY,size,end]=lane[i];
            const t=(distance-begin)/(end-begin);
            const x=u+(endX-u)*t,y=v+(endY-v)*t+dir*size*2.7;
            const s=last+(size-last)*t;
            const bearing=x<550?2:x<665?1:x<1100?0:x<1320?1:0;
            const cell=Math.floor(phase*20+.5)%20;
            const yaw=(bearing-1)*.52;
            if (row===1) bit=[x+(26*cos(yaw)-4*sin(yaw))*s,
                y+(-28+8*sin(yaw)-sin(phase*4*PI))*s];
            if (row===0 && bit) {
                const handX=x-(7*cos(yaw)+9*sin(yaw))*s;
                const handY=y-(20+2*sin(yaw))*s;
                ctx.strokeStyle="#552812";
                ctx.lineWidth=1.2*s;
                ctx.beginPath();ctx.moveTo(...bit);
                ctx.quadraticCurveTo((handX+bit[0])/2,(handY+bit[1])/2+10*s,handX,handY);
                ctx.stroke();
            }
            ctx.drawImage(walkers,cell*112,(row*3+bearing)*80,112,80,
                x-72*s,y-64*s,112*s,80*s);
            // Reflected green shade in the orchard and beneath the little
            // tree before the bridge, feathered as the traveller emerges.
            const shade=Math.max(0,1-Math.abs(906-x)/60,
                x<586 ? .62+.30*cos(x*.068)-Math.max(0,(x-470)/105) : 0);
            if (shade>0) {
                ctx.save();
                ctx.globalCompositeOperation="source-atop";
                ctx.fillStyle="rgba(22,39,44,"+(.26*shade)+")";
                ctx.fillRect(x-25*s,y-57*s,58*s,63*s);
                ctx.restore();
            }
            const l=Math.max(0,Math.floor(x-73*s)),r=Math.min(1536,Math.ceil(x+41*s));
            const top=Math.max(600,Math.floor(y-65*s));
            if (r>l) ctx.drawImage(near,l,top-600,r-l,80,l,top,r-l,80);
        }
        const trader=((seconds+18)%124)*.91;
        walk(2,((seconds+25)%124)*.95,-1);
        walk(4,((seconds+87)%124)*1.02,-1);
        walk(1,trader-1.86,1);
        walk(0,trader,1);
        walk(3,((seconds+76)%124)*.92,1);
    }
    function leaves(x,y,left,right,bottom,phase) {
        const t=elapsed*1.65-phase;
        const angle=.047*sin(t)+.019*sin(2.3*t+phase);
        ctx.save();
        ctx.translate(x,y);
        ctx.rotate(angle);
        ctx.drawImage(image,left,y,right-left,bottom-y,left-x,0,right-left,bottom-y);
        ctx.restore();
    }
    function wheat() {
        // Wind travels across the distant rows first. Follow the near ears
        // around the rocks and taper the bend to zero at the stalk bases.
        ctx.save();
        ctx.beginPath();
        ctx.moveTo(1536,728);ctx.lineTo(1395,760);ctx.lineTo(1395,789);
        ctx.lineTo(1339,808);ctx.lineTo(1350,856);ctx.lineTo(1377,856);
        ctx.lineTo(1340,916);ctx.lineTo(1340,929);ctx.lineTo(1397,885);
        ctx.lineTo(1355,941);ctx.lineTo(1305,976);ctx.lineTo(1305,1024);
        ctx.lineTo(1536,1024);ctx.closePath();ctx.clip();
        for (let y=728;y<1024;y+=2) {
            const t=elapsed*1.7-y*.026;
            const bend=Math.min(1,(1024-y)/125,(y-728)/95);
            const dx=bend*(4.3*sin(t)+1.8*sin(2.2*t+y*.033));
            const left=y<790?1390:y<930?1330:1296;
            ctx.drawImage(image,left,y,1536-left,2,left+dx,y,1536-left-Math.min(0,dx),2);
        }
        ctx.restore();
    }
    function smoke(x,y,drift,height,size) {
        // Carry the existing painted tendrils with the rising puffs. The
        // base is pinned to the chimney and the upper end fades into haze.
        const t=elapsed*1.9+x;
        for (let j=0;j<height;j++) {
            const f=j/height, centre=x+drift*f*f;
            const r=size*(.8+1.6*f);
            const dx=sin(PI*f)*sin(t-8*f)*size*.36;
            ctx.drawImage(image,centre-r,y-j,2*r,1,centre-r+dx,y-j,2*r,1);
        }
        ctx.save();
        ctx.fillStyle="#fffdf4";
        for (let i=0;i<13;i++) {
            const f=(elapsed*.21+i/13)%1;
            const r=size*(.16+f)*(.92+.18*sin(i*13));
            const px=x+drift*f*f+size*f*(.55*sin(t-8*f)+.46*cos(i*7));
            ctx.globalAlpha=.35*sin(PI*f)*(1-f);
            ctx.beginPath();ctx.ellipse(px,y-height*f,r*1.3,r,0,0,2*PI);ctx.fill();
        }
        ctx.restore();
    }
    function drift(x,y,w,h,offset) {
        ctx.save();
        ctx.beginPath();
        if (x===453) {
            // Keep the oak tip (x=578, y=115) out of the cloud layer even
            // when its source pixels drift 30 px to the right.
            ctx.moveTo(x,153); ctx.lineTo(612,122); ctx.lineTo(655,79);
            ctx.lineTo(876,79); ctx.lineTo(998,134); ctx.lineTo(998,210);
            ctx.lineTo(x,213);
        } else ctx.rect(x,y,w,h);
        ctx.clip();
        let left=x;
        for (let i=8;i<w+8;i+=8) {
            const t=Math.min(w,i);
            const right=x+t+offset*sin(Math.min(1,Math.min(t,w-t)/120)*PI/2);
            ctx.drawImage(image,x+i-8,0,t-i+8,y+h,left,0,right-left+.35,y+h);
            left=right;
        }
        ctx.restore();
    }
    function flag(x,y,w,h,amplitude) {
        ctx.save();
        // The long pennant narrows under the oak. Its upper edge is below
        // the last leaf even at maximum lift. Exclude the roof and mast too.
        ctx.beginPath();
        if (x===250) {
            ctx.moveTo(251,76); ctx.lineTo(276,77); ctx.lineTo(322,92);
            ctx.lineTo(363,102); ctx.lineTo(363,127); ctx.lineTo(290,111);
            ctx.lineTo(251,100);
        } else ctx.rect(x+1,y-1,w,h+3);
        ctx.clip();
        for (let i=0;i<w;i++) {
            const lift = amplitude*i/w*sin(i*9/w-elapsed*5.1);
            const top = x===250 ? y-4+i*.245 : y-3;
            ctx.drawImage(image,x+i,top,1,h+6,x+i,top+lift,1,h+6);
        }
        ctx.restore();
    }
    function wheel() {
        // Oblique projection of both rims. Each bucket spans the same two
        // points on the common axle, descending on the mill-race side.
        const phase=-elapsed*.56;
        function timber(x,y,u,v,width,colour) {
            ctx.strokeStyle=colour;ctx.lineWidth=width;
            ctx.beginPath();ctx.moveTo(x,y);ctx.lineTo(u,v);ctx.stroke();
        }
        function rim(x,y) {
            ctx.save();
            ctx.translate(x,y);
            ctx.transform(18,-3,0,28,0,0);
            ctx.beginPath();ctx.arc(0,0,1,0,2*PI);
            ctx.fillStyle="#180f0b";ctx.fill();
            ctx.restore();
            for (let i=0;i<24;i++) {
                const a=phase+i*PI/12, u=18*cos(a),v=28*sin(a)-3*cos(a);
                if (!(i%2)) {
                    timber(x,y,x+u,y+v,2.6,"#512c17");
                    timber(x,y-1,x+u,y+v-1,.8,"#d59652");
                }
                // The planks on the exposed half pass through sun and
                // shadow. Their end grain passes the spokes in lockstep.
                const exposure=-cos(a)-.22*sin(a);
                const light=Math.max(0,-sin(a));
                if (exposure<=0) continue;
                ctx.globalAlpha=Math.min(1,5*exposure);
                const bx=x+u-10,by=y+v-2.6;
                timber(bx,by,x+u,y+v,4.2,"#392013");
                timber(bx,by,x+u,y+v,2.5,"#75401e");
                timber(bx,by-1,x+u,y+v-1,.85,"#bc7437");
                ctx.globalAlpha*=light;
                timber(bx,by-1,x+u,y+v-1,1.6,"#ffc975");
                ctx.globalAlpha=1;
            }
            ctx.save();
            ctx.translate(x,y);
            ctx.transform(18,-3,0,28,0,0);
            ctx.beginPath();ctx.arc(0,0,.98,0,2*PI);
            ctx.lineWidth=.11;ctx.strokeStyle="#703816";ctx.stroke();
            ctx.beginPath();ctx.arc(0,0,.94,PI*.72,PI*1.67);
            ctx.lineWidth=.05;ctx.strokeStyle="#efb86f";ctx.stroke();
            ctx.restore();
        }
        ctx.save();
        // The mill sill, bank and stones in front of the axle stay put.
        ctx.beginPath();ctx.moveTo(1365,635);ctx.lineTo(1415,631);
        ctx.lineTo(1449,638);ctx.lineTo(1449,685);ctx.lineTo(1435,686);
        ctx.lineTo(1432,694);ctx.lineTo(1420,700);ctx.lineTo(1365,691);
        ctx.closePath();ctx.clip();
        rim(1398,661);
        for (let i=0;i<24;i++) {
            const a=phase+i*PI/12;
            if (cos(a)+.22*sin(a)>0) continue;
            const x=1398+18*cos(a),y=661+28*sin(a)-3*cos(a);
            timber(x,y,x+20,y+5,4,"#261b15");
            timber(x,y-1,x+20,y+4,1.3,"#8d5a34");
        }
        // Restore the sheet of water in front of the buckets.
        ctx.save();
        ctx.beginPath();ctx.moveTo(1400,634);ctx.lineTo(1411,634);
        ctx.lineTo(1397,692);ctx.lineTo(1377,694);ctx.lineTo(1382,665);
        ctx.closePath();ctx.clip();
        ctx.drawImage(image,1376,634,36,61,1376,634,36,61);
        ctx.restore();
        rim(1427,669);
        ctx.restore();
        ctx.drawImage(image,1424,665,6,8,1424,665,6,8);
    }
    // Cross sections follow the painted banks. Give the mill race, the
    // narrow crest and the eddy below the falls different flow speeds.
    function current() {
        let k=1;
        for (let y=780;y<1024;y+=2) {
            if (y>=river[k][0]) k++;
            const [ya,la,ra]=river[k-1], [yb,lb,rb]=river[k];
            const s=(y-ya)/(yb-ya);
            const left=la+(lb-la)*s, right=ra+(rb-ra)*s;
            const force=1+1.6*Math.exp(-(((y-937)/22)**2));
            const dx=force*(1.45*sin(y*.22-elapsed*4)+.62*sin(y*.57-elapsed*7));
            const dy=.83*force*sin(y*.27-elapsed*5.5);
            ctx.drawImage(image,left,y-dy,right-left,2,left+dx,y,right-left,2);
        }
        // Small crests follow the bends, vanishing at the banks.
        for (const [ax,ay,bx,by,width,n] of [
            [1200,781,1240,834,8,7],[1137,786,1140,852,22,13],
            [1170,830,1191,880,58,20],[1230,865,1090,912,68,26],
            [1120,884,966,944,61,25],[1164,900,1124,950,43,26],
            [1080,947,1214,1025,75,36],[968,943,1130,985,37,17]
        ]) {
            for (let i=0;i<n;i++) {
                const seed=i*91+ay;
                const t=(elapsed*(.28+.1*cos(seed))+i*.618)%1;
                const x=ax+(bx-ax)*t+width*sin(seed)+4*sin(11*t+seed);
                const y=ay+(by-ay)*t+2*sin(7*t+seed);
                const a=sin(PI*t)**2;
                const length=(3+9*a)*(1+.5*cos(seed));
                ctx.strokeStyle="rgba(208,255,251,"+a*(.52+.25*sin(seed+elapsed*5))+")";
                ctx.lineWidth=.8+a;
                ctx.beginPath();
                ctx.moveTo(x-length,y);
                ctx.quadraticCurveTo(x,y+2.2*sin(seed+10*t),x+length,y-1);
                ctx.stroke();
            }
        }
    }
    function water() {
        ctx.save();
        ctx.lineCap="round";
        current();
        for (const [x,y,width,fall] of [[1389,665,13,35],[1141,907,80,43],[1308,591,34,9]]) {
            for (let i=0;i<width;i+=2) {
                const p=(elapsed*(1.5+.11*(i%5))+i*.617)%1;
                const u=x+i-width/2;
                const slope=fall===43 ? 23 : 6;
                ctx.strokeStyle="rgba(210,255,255,"+(.78*sin(PI*p))+")";
                ctx.lineWidth=1.4;
                ctx.beginPath();
                ctx.moveTo(u-slope*p,y+fall*p*p);
                ctx.lineTo(u-slope*(p+.08),y+fall*(p+.08)**2);
                ctx.stroke();
                const a=(elapsed*1.8+i*.381)%1;
                ctx.fillStyle="rgba(245,255,255,"+(1-a)+")";
                ctx.beginPath();
                ctx.arc(u-slope+9*a*sin(i*31),y+fall-4*a*(1-a)*fall*(.12+.12*cos(i)),1.4-a,0,2*PI);
                ctx.fill();
            }
        }
        for (const [x,y,w,h] of [[1155,864,120,33],[1110,985,117,24],[1225,697,80,10],[1305,531,20,13]]) {
            for (let i=0;i<24;++i) {
                const p=(elapsed*.6+i*.381)%1;
                const u=x+w*.88*sin(i*81)-p*16,v=y+h*sin(i*7.7)+p*4;
                ctx.strokeStyle="rgba(216,255,246,"+(.86*sin(PI*p)**4)+")";
                ctx.beginPath();ctx.moveTo(u,v);ctx.lineTo(u+3+i%9,v-1);ctx.stroke();
            }
        }
        ctx.restore();
    }
    function butterfly(time, size, colour, light) {
        const t=time*.94;
        const flap=.56+.44*sin(23*time+sin(4*t));
        ctx.save();
        ctx.translate(sky.x+sky.rx*(.82*sin(t)+.15*sin(3.2*t)),
            sky.y+sky.ry*(.68*sin(2*t+.55)+.23*sin(5*t)+.07*flap));
        ctx.rotate(.9*cos(t)+.23*sin(4*t));
        ctx.scale(size*sky.size,size*sky.size);
        ctx.strokeStyle="#39221c";
        ctx.lineWidth=1.8;
        for (const side of [-1,1]) {
            ctx.save();
            ctx.scale(side*(.21+.79*flap)*(1+.12*side*cos(t)),1);
            ctx.fillStyle=colour;
            ctx.beginPath();ctx.moveTo(0,-2);
            ctx.bezierCurveTo(10,-16,20,-13,13,-3);
            ctx.quadraticCurveTo(11,0,8,1);
            ctx.bezierCurveTo(16,6,6,15,0,4);
            ctx.closePath();ctx.fill();ctx.stroke();
            ctx.fillStyle=light;
            ctx.beginPath();ctx.ellipse(9,-6,4,1.8,-.65,0,2*PI);ctx.fill();
            ctx.beginPath();ctx.arc(7,5,1.8,0,2*PI);ctx.fill();
            ctx.restore();
        }
        ctx.fillStyle="#302025";
        ctx.beginPath();ctx.ellipse(0,0,1.6,6,0,0,2*PI);ctx.fill();
        ctx.restore();
    }
    function wildlife() {
        ctx.save();
        ctx.strokeStyle="#233047";
        ctx.lineWidth=1.6;
        for (let i=0;i<5;i++) {
            const t=(elapsed+4-i*.55)%32;
            if (t>17) continue;
            const x=390+t*42,y=164+22*sin(.55*t+i*.7)-i*7;
            const flap=4*sin(17*t+i*2)*Math.max(0,sin(t*2+i)) - 2;
            ctx.globalAlpha=Math.min(1,t,17-t);
            ctx.beginPath();ctx.moveTo(x-6,y+flap);
            ctx.quadraticCurveTo(x-2,y-2,x,y+1);
            ctx.quadraticCurveTo(x+2,y-2,x+6,y+flap);ctx.stroke();
        }
        ctx.globalAlpha=1;
        if (sky) {
            butterfly(elapsed,1,"#ff9b23","#fff598");
            butterfly(elapsed*.86+2.6,.83,"#47bdff","#e1fbff");
        }
        for (const [x,y,r] of [[189,822,74],[479,846,51],[542,671,83]]) {
            const t=elapsed*.87+x;
            ctx.save();
            ctx.translate(x+r*sin(t)+5*sin(8*t),y+25*sin(t*2)+7*sin(t*6));
            ctx.scale(cos(t)<0?-1:1,1);
            ctx.fillStyle="#3d2413";
            ctx.beginPath();ctx.ellipse(0,0,5,3,0,0,2*PI);ctx.fill();
            ctx.fillStyle="#ffb72d";ctx.fillRect(-3,-2,2,4);ctx.fillRect(0,-2,1.5,4);
            ctx.fillStyle="#f5ffffcb";
            ctx.beginPath();ctx.ellipse(-1,-3,2,3+2*sin(48*t),-.8,0,2*PI);ctx.fill();
            ctx.restore();
        }
        ctx.restore();
    }
}
