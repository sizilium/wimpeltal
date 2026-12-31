// Mid-turn views follow the six road directions in the atlas. The screen
// angle is foreshortened by the same slope as the painted walking views.
const turnAngle = Math.atan(Math.tan(.88) / 3);
const halfTurns = [
    // Facing, depth, projected axis, load centre and sleeve relative to the crown.
    [ 1, 1,  turnAngle, -3.15, -3.85],
    [ 1, 1,  Math.PI / 2, -3.55, -4.45],
    [-1, 1, -turnAngle,  3.15,  3.85],
    [-1,-1,  turnAngle, -2.65, -3.5],
    [ 1,-1, -Math.PI / 2,  3.55, 4.45],
    [ 1,-1, -turnAngle,  2.65,  3.5]
];

// Draw each projection once, when the atlas is built. Coordinates are in
// worker units, relative to the crown. The same solid also rests at flags.
export function cargoPixels(good, direction, lift, width, height) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const c = canvas.getContext("2d");
    if (good === 25) drawShield(c, direction, width, height);
    else drawBeam(c, good, direction, lift, width, height);
    const pixels = c.getImageData(0,0,width,height).data;
    for (let p=0;p<pixels.length;p+=4) {
        const red = pixels[p]; pixels[p] = pixels[p+2]; pixels[p+2] = red;
    }
    return new Uint8Array(pixels.buffer);
}

// A convex bronze shield with two panels meeting on a raised spine.
// Project the hand, rim and grip in the same coordinate system as the carrier.
function drawShield(c, direction, width, height) {
    const ground = direction < 0;
    const heading = ground ? 3 : direction % 6 * 2 + (direction >= 6 ? 1 : 0);
    const angle = heading * Math.PI / 6;
    const x = Math.cos(angle), z = Math.sin(angle);
    const rear = heading > 6;
    const side = x < -.01 ? -1 : 1;
    const cx = ground ? 0 : x * 5.5, cy = ground ? 0 : 12.1 + z * 1.15;
    c.setTransform(4,0,0,4,width/2,ground ? height/2 : 0);
    c.lineJoin = c.lineCap = "round";
    const ink = "#492716";
    function stroke(points, color, size) {
        c.beginPath();
        for (const p of points) c.lineTo(...p);
        c.strokeStyle = color; c.lineWidth = size; c.stroke();
    }
    function hand() {
        if (ground) return;
        const cuff = [side * (Math.abs(z) < .01 ? -1.25 : rear ? 4.1 : -4.1), 10.9];
        const wrist = [cx - 1.15*x, cy - .4*z];
        const elbow = [cuff[0] + (wrist[0]-cuff[0])*.36, 13.55 + z*.7];
        stroke([cuff,elbow,wrist], "#562e1c", 2.55);
        stroke([cuff,elbow], "#cf7746", 1.8);
        stroke([elbow,wrist], "#f0a062", 1.62);
        stroke([wrist,[wrist[0],wrist[1]-.7]], ink, 2.25);
        stroke([wrist,[wrist[0],wrist[1]-.7]], "#ffc48a", 1.52);
    }
    if (!rear) hand();
    // The curved rim recedes from the ridge even in the edge-on views.
    const project = (u,v,d) => [cx + z*u + x*d, cy + v + .28*(z*d-x*u)];
    const rim = [[0,-4.85],[1.9,-4.22],[3.87,-3.86],[3.72,-1.35],[3.3,.65],[2.55,2.35],[1.42,3.75],[0,4.98]];
    const order = x > 0 ? [1,-1] : [-1,1];
    for (const s of order) {
        const path = rim.map(([u,v]) => project(u*s,v,.65-.36*u));
        c.beginPath();
        for (const p of path) c.lineTo(...p);
        c.closePath();
        const metal = c.createLinearGradient(cx-3.6,cy-4,cx+3.6,cy+4);
        const tones = rear ? ["#975626","#58311d","#804221"] : s < 0
            ? ["#fff092","#e78a2e","#873c14"] : ["#e5963c","#7b3713","#c56a1e"];
        tones.forEach((color,i) => metal.addColorStop(i/2,color));
        c.fillStyle = metal; c.fill();
        stroke(path,ink,1.03);
        stroke(path,"#d98a39",.54);
        stroke(path.slice(0,3),"#ffe496",.28);
        for (const [u,v] of rim.slice(1,-1)) {
            const [px,py] = project(u*s,v,.65-.36*u);
            stroke([[px,py],[px,py+.04]], ink, .4);
            stroke([[px,py-.07],[px,py]], "#ffdc85", .18);
        }
    }
    stroke([project(0,-4.68,.65),project(0,4.68,.65)], rear ? ink : "#ffc05a",.33);
    if (rear) {
        stroke([project(0,-2,0),project(0,-1,-1.15),project(0,1,-1.15),project(0,2,0)],ink,1.06);
        stroke([project(0,-1,-1.15),project(0,1,-1.15)],"#d99450",.52);
        hand();
    }
}

// The last bucked piece and the first frame of the lift share the
// exact projection. The landscape context already sits at the stump.
export function drawCutLog(c) {
    c.save();
    c.scale(.62, .62);
    c.translate(0,-19);
    drawBeam(c, 6, 12, 0, 0, 0, true);
    c.restore();
}

// The siege crew uses the same timber and shoulder projections as a logger.
// Let the painter place the mailed arms before the log covers them.
export function siegeLog(c, direction, lift, atFlag, carrier) {
    c.save();
    c.scale(.62,.62);
    c.translate(0,-19);
    drawBeam(c,6,direction,lift,0,92,true,carrier,atFlag);
    c.restore();
}

function drawBeam(c, good, direction, lift, width, height, onForestFloor = false, carrier = null, atFlag = false) {
    const fromTree = direction === 12 || !!carrier;
    if (direction === 12) direction = 0;
    const ground = direction < 0;
    const steel = good === 11, log = good === 6, gold = good === 14;
    const length = gold ? 10 : steel ? 18.25 : 21.75;
    const turn = halfTurns[direction - 6];
    const axial = direction === 7 || direction === 10;
    const facing = turn?.[0] ?? ([1,1,-1,-1,-1,1][direction] || 1);
    const depth = turn?.[1] ?? ([0,1,1,0,-1,-1][direction] || 0);
    const t = lift * lift * (3 - 2 * lift);
    const axis = turn?.[2] ?? depth * facing * .88;
    // -1 is a ground pile. -2..-7 lie along the skiff's six projected axes.
    const boat = direction <= -2;
    const heading = (-direction-2)*Math.PI/6;
    const angle = boat ? Math.atan2(.67*Math.sin(heading),Math.cos(heading))
        : fromTree && !atFlag ? t * axis : -.46 + t * (axis + .46);
    const dx = Math.cos(angle), dy = Math.sin(angle);
    const projection = boat ? Math.hypot(Math.cos(heading),.61*Math.sin(heading))
        : 1 - .29 * Math.abs(dy) - (axial ? .18 * t : 0);
    const half = length * .5 * projection;
    const ink = steel ? "#253041" : "#452218";
    const shoulder = turn?.[3] ?? facing * (depth ? -4.2 * depth : -1.35);
    const start = fromTree ? 7.5 : axial ? 0 : facing * (turn ? 2 : 3.2);
    const cx = start + t * (shoulder - start);
    const cy = 15 + (fromTree ? 1.4 * (1-t) : 0) - t * (depth === 0 ? 6.3 : axial ? 7.25 : turn ? 6.8 : 6.35);
    if (carrier) carrier(cx,cy,dx,dy,t);
    if (!onForestFloor) c.setTransform(4,0,0,4,width/2,0);
    if (ground) {
        const scale = Math.min(1, width / (4 * (length + 2)), height / 60);
        c.setTransform(4*scale,0,0,4*scale,width/2,height/2);
    } else c.translate(cx,cy);
    c.lineCap = c.lineJoin = "round";
    function line(points, color, size) {
        c.beginPath();
        c.moveTo(...points[0]);
        for (const p of points.slice(1)) c.lineTo(...p);
        c.strokeStyle = color;
        c.lineWidth = size;
        c.stroke();
    }
    function oval(x,y,rx,ry,fill,edge,size=.4) {
        c.beginPath();
        c.ellipse(x,y,rx,ry,0,0,Math.PI*2);
        c.fillStyle = fill;
        c.fill();
        if (edge) { c.strokeStyle = edge; c.lineWidth = size; c.stroke(); }
    }
    c.save();
    if (axial) {
        // The high end passes behind the cheek and hat. Clip only the load,
        // leaving the fingers in front of the underside.
        const side = Math.sign(shoulder);
        c.beginPath();
        c.moveTo(side*2.4-cx,-cy);
        c.quadraticCurveTo(side*4-cx,1.35-cy,side*3.55-cx,4.5-cy);
        c.quadraticCurveTo(side*3.5-cx,7.8-cy,-cx,8.1-cy);
        c.lineTo(-side*16-cx,8.1-cy);
        c.lineTo(-side*16-cx,height/4-cy);
        c.lineTo(side*16-cx,height/4-cy);
        c.lineTo(side*16-cx,-cy);
        c.closePath();
        c.clip();
    }
    c.rotate(angle);
    // Local positive X points towards the nearer, visible end.
    if (dy < 0) c.scale(-1,1);
    const rim = .32 + Math.abs(dy) * 1.2;
    if (log) {
        const bark = c.createLinearGradient(0,-2.3,0,2.3);
        ["#542b20","#df9951","#97512c","#66341e","#391e17"].forEach((s,i)=>bark.addColorStop(i/4,s));
        oval(-half,0,rim,2.14,bark,ink);
        c.fillStyle = bark;
        c.fillRect(-half,-2.14,2*half,4.28);
        for (const y of [-2.14,2.14]) line([[-half,y],[half,y]],ink,.51);
        for (const [x,y,len] of [[-.96,-.9,.51],[-.65,.6,.85],[.18,-1.2,.72],[.31,1,.5],[-.13,-.3,.35]]) {
            line([[x*half,y],[(x+len*.4)*half,y+.15],[(x+len)*half,y-.06]],y<0?"#f7bc69":"#4c2517",.24);
        }
        oval(-half*.45,-.2,.86,.44,"#663218","#c38046",.23);
        oval(half,0,rim,2.14,"#ffce7b",ink,.48);
        oval(half,0,rim*.59,1.32,"#e6a653","#99501f",.23);
        oval(half,.15,rim*.23,.46,"#a85b2f");
    } else {
        function beam(y,h,top,side,end,glint) {
            const bevel = steel || gold ? .35 : .1;
            const polygon = (points,fill) => {
                c.beginPath();
                for (const p of points) c.lineTo(...p);
                c.closePath();
                c.fillStyle = fill;
                c.fill();
                c.strokeStyle = ink; c.lineWidth = .4; c.stroke();
            };
            // A broad planed face and square end distinguish the pair of
            // boards from a round log, without moving the wrist or either tip.
            const face = steel || gold ? 1 : 1.58;
            const a = -half, b = half, r = rim*1.45;
            polygon([[a,y],[b-r,y],[b-r,y+h],[a,y+h]],side);
            polygon([[b-r,y],[b,y-face],[b,y+h-face],[b-r,y+h]],end);
            polygon([[a,y],[a+r+bevel,y-face],[b,y-face],[b-r,y]],top);
            line([[a+.3,y+.1],[b-r-.1,y+.1]],glint,.29);
            if (steel || gold) {
                for (const x of [-.67,.12,.26]) line([[b*x,y+h-.3],[b*x+1,y+.34]],glint,.36);
            } else {
                line([[a+.5,y+.75],[-1,y+.55],[b-r-1,y+.84]],"#753919",.18);
                oval(-2,y+.6,.78,.24,"#8e471e");
            }
        }
        if (steel) beam(-.85,2.65,"#effbff","#8299b2","#495974","#d1f4ff");
        else if (gold) beam(-.85,2.65,"#fff793","#ec9910","#ad5b0e","#ffe259");
        else {
            beam(.36,1.76,"#e6a454","#af5b26","#733416","#ffcb7c");
            beam(-1.72,1.88,"#ffda87","#da8740","#97421e","#ffe8ac");
        }
    }
    c.restore();
    if (!ground && !onForestFloor) {
        // A bent elbow rises with the wrist. The palm follows the underside,
        // fingers curl over the edge slightly ahead of the shoulder.
        const root = [(turn?.[4] ?? shoulder)-cx,(turn ? 11.05 : 10.15)-cy];
        let reach = facing * (1.3 + (depth < 0 ? .65 : 2.1)*t) * projection;
        if (fromTree) reach -= 5.6 * (1-t); // grasp near the cut end
        const grip = turn ? .48 + .78*t : 1.26;
        if (turn) {
            // Slide the grip along the solid towards the sleeve at pickup
            // instead of stretching the arm to reach the far end.
            const along = dx*root[0] + dy*(root[1]-.5);
            const across = -dy*root[0] + dx*(root[1]-.5) - grip;
            const span = Math.sqrt(Math.max(0, 6.9**2 - across**2));
            reach = Math.max(along-span,Math.min(along+span,reach));
        }
        const hx = dx*reach - dy*grip, hy = dy*reach + dx*grip;
        const bend = axial ? Math.sign(shoulder)*1.55 : facing*(.3+t);
        const elbow = [(root[0]+hx)*.5 + bend, Math.max(root[1]+(depth < 0 ? .45 : 1.35),hy-2.85)+.4*t];
        const hand = [hx,hy+.5];
        line([root,elbow,hand],"#51271b",2.74);
        line([root,elbow],"#bf7045",1.87);
        line([elbow,hand],"#e5995f",1.9);
        line([[elbow[0]-.25,elbow[1]],[hx-.25,hy]],"#ffc183",.62);
        c.translate(hx,hy);
        c.rotate(angle);
        oval(0,0,1.32,1.04,"#f8af72","#602e1d",.45);
        for (const x of [-.7,0,.7]) {
            line([[x,0],[x-.1,-.76]],"#974321",.8);
            line([[x,-.14],[x-.1,-.79]],"#ffd192",.51);
        }
    }
}
