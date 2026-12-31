import { workArm, grip } from "./work-arm.js";
import { brushes } from "./merchant.js";

// Sixteen frames to tip the copper can, eight more to move to the next row.
// Transform both handles and the rose with the vessel. The drops then leave
// that coordinate system and fall towards the ground under their own weight.
export function Water(c, t, lean) {
    const {oval,shape,stroke,wash,ink}=brushes(c);
    const frame=Math.round(t*24), walking=frame>=16;
    const reach=walking ? 0 : Math.sin(Math.PI*frame/15);
    const tilt=.98*reach**1.6, cos=Math.cos(tilt), sin=Math.sin(tilt);
    const x=16.96+.87*reach, y=15.1-1.97*reach+(walking ? .23*Math.sin(frame*Math.PI/2) : 0);
    const at=(u,v)=>[x+u*cos-v*sin,y+u*sin+v*cos];
    const far=at(-.35,-3.34), near=at(-3.12,.08);
    const [tipX,tipY]=at(5.43,-2.24);
    if(frame>=4 && frame<=13) {
        const flow=Math.min(1,(frame-3)*.45,(14-frame)*.43);
        const ground=21.15;
        oval(23.15,ground+.1,2.37*flow,.69*flow,"#43271599");
        for(let k=-1;k<=1;k++) {
            const u=tipX-.37*k,v=tipY+.18*k;
            const end=23.21-1.48*k+.28*Math.sin(frame+k);
            const point=p=>[u+(end-u)*p,v+(ground-v)*(.28*p+.72*p*p)];
            if(frame<=11) {
                const [a,b]=point(frame===4?.35:.64+.09*Math.cos(frame+k));
                const path=`M${u} ${v}Q${(u+a)/2} ${v+.16*(b-v)} ${a} ${b}`;
                stroke(path,"#287998",.82*flow);
                stroke(path,k?"#87ddff":"#f4ffff",.5*flow);
            }
            for(let n=0;n<4;n++) {
                const p=((frame-4)*.19+n*.25+.07*k+1)%1;
                if(p>(frame-3)*.38 || p<(frame-11)*.31) continue;
                const [a,b]=point(p);
                oval(a,b,.27,.48,n%2?"#fffbe9":"#99eeff",.08,-.35);
            }
            if(frame>=6) {
                const p=((frame-6)*.36+.23*(k+1))%1;
                oval(end-.36*p,ground-3.84*p*(1-p),.31,.23,"#bcfaff");
            }
        }
    }
    workArm(c,lean,...far,true);
    c.save();
    c.translate(x,y);c.rotate(tilt);
    const copper=wash(-2.45,0,2.38,0,"#6e2d19","#db7436","#ffd184","#bf5122","#702412");
    const metal=wash(0,-2.6,0,2.2,"#fff1ab","#e39c43","#7e3923");
    const handles="M-1.93-1.2C-2.21-4.38 1.81-4.07 1.88-1.25M-1.72-1.44C-4.29-1.56-3.78 1.84-1.87 1.28";
    stroke(handles,ink,1.09);stroke(handles,metal,.53);
    shape("M1.2.34L4.88-2.47L5.14-1.89L1.92 1.55Z",metal,.46);
    stroke("M2.08.33L4.8-1.98","#fff2b0",.24);
    oval(5.05,-2.13,.58,1.05,metal,.34,-.55);
    oval(5.39,-2.34,.22,.78,"#67402b",.1,-.55);
    shape("M-2.13-1.58Q0-2.38 2.11-1.58L2.29 1.84Q.18 2.88-2.32 1.84Z",copper,.48);
    oval(0,-1.6,2.12,.52,"#593722",.31);
    stroke("M-1.94-1.42Q-.13-.77 1.97-1.45M-2.13 1.54Q.14 2.34 2.12 1.54","#ffe48d",.35);
    stroke("M-1.01-.64L-1.15 1.24","#ffe4a0",.31);
    oval(1.38,.32,.29,.29,"#ffdf89",.15);
    c.restore();
    grip(c,...far);
    workArm(c,lean,...near);
}

// Farm threshold, buildings-trades.webp cell 0 (398 × 364).
const tail = new Path2D("M-10 6 Q-24 3 -28 -12 Q-28 -17 -21 -12 Q-24 -24 -16 -17 L-6 -6 Z");
const breast = new Path2D("M-17 -6 Q-4 -4 5 -10 Q20 -15 17 2 C14 19 -12 16 -17 -6 Z");
const wing = new Path2D("M1 -6 C12 -5 6 11 -7 7 Q-16 6 -20 -5 Q-14 -2 1 -6 Z");
const tailFeathers = new Path2D("M-25 -13 Q-19 -5 -14 -2 M-18 -16 Q-16 -8 -11 -5");
const wingQuills = new Path2D("M-13 1 Q-8 4 -5 2 M-7 5 Q-2 7 0 3 M-1 3 Q4 3 5 -1");
const billSeam = new Path2D("M14 -13 L19 -11");
const feathers = new Path2D("M-14 0 Q-6 4 -3 0 M-8 4 Q-1 7 2 2");
const neck = new Path2D("M-7 0 Q-4 -5 -3 -14 C-3 -27 16 -25 15 -13 Q15 -9 10 -6 L9 3");
const comb = new Path2D("M0 -20 Q-5 -28 2 -25 Q6 -34 9 -26 Q17 -29 13 -20 Q6 -23 0 -20 Z");
const beak = new Path2D("M13 -16 L21 -11 L12 -10 Z");

// The blade sweeps low through the crop and rises on the return.
// Project a full turn around the boots. The blade points along the tangent.
export function Reap(ctx, t, variant) {
    const lean = variant % 3, span = Math.floor(variant / 3) - 1;
    const phase = Math.PI * 2 * t;
    const angle = phase - .12 * Math.sin(2 * phase);
    const s = Math.sin(angle), c = Math.cos(angle);
    const x = 13 + (9 + .35 * span) * c, y = 16.4 + (3.9 + .2 * span) * s;
    const gx = 13 + 2.55 * c, gy = 12 + 1.55 * s;
    const dx = x - gx, dy = y - gy;
    const ink = "#522716";
    function line(ax, ay, bx, by, width, color) {
        ctx.beginPath();
        ctx.moveTo(ax, ay);
        ctx.lineTo(bx, by);
        ctx.lineWidth = width;
        ctx.strokeStyle = color;
        ctx.stroke();
    }
    const fx = gx + dx * .39, fy = gy + dy * .39;
    function arm(x, y, far) {
        ctx.save();
        if (c < 0) { ctx.translate(26, 0); ctx.scale(-1, 1); }
        workArm(ctx, lean, c < 0 ? 26 - x : x, y, far);
        ctx.restore();
    }
    arm(fx, fy, true);
    line(gx - dx * .23, gy - dy * .23, x, y, 1.38, ink);
    line(gx - dx * .23, gy - dy * .23, x, y, .79, "#e49e52");
    grip(ctx, fx, fy);
    arm(gx, gy, false);

    ctx.translate(x, y);
    ctx.rotate(Math.atan2(-.47 * c, s));
    ctx.scale(.82 * Math.hypot(s, .47 * c), .82);
    ctx.beginPath();
    ctx.moveTo(.35, -.55);
    ctx.quadraticCurveTo(-3.5, 1.3, -7, -.8);
    ctx.quadraticCurveTo(-4, 2.5, .35, .85);
    ctx.closePath();
    ctx.strokeStyle = "#273442";
    ctx.lineWidth = .75;
    ctx.stroke();
    ctx.fillStyle = "#a0bfce";
    ctx.fill();
    line(-3.3, .94, -.3, .63, .4, "#f7ffff");
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 398, h / 364);
    ctx.translate(113, 327);
    const ink = "#402017";
    function paint(path, fill, stroke = ink, width = 2.6) {
        if (fill) {
            ctx.fillStyle = fill;
            ctx.fill(path);
        }
        ctx.strokeStyle = stroke;
        ctx.lineWidth = width;
        ctx.stroke(path);
    }
    function oval(x, y, rx, ry, colour) {
        ctx.fillStyle = colour;
        ctx.beginPath();
        ctx.ellipse(x, y, rx, ry, 0, 0, 2 * Math.PI);
        ctx.fill();
    }

    // Two pecks, a backward scratch or a wing stretch. All three settle
    // into the same stance, with the far foot planted throughout.
    const pulse = (centre, span) => Math.cos(Math.min(1, Math.abs(t - centre) / span) * Math.PI / 2) ** 2;
    const peck = v === 0 ? pulse(7/24, .16) + pulse(16/24, .19) : 0;
    const scratch = v === 1 ? pulse(.5, .34) : 0;
    const flap = v === 2 ? pulse(.38, .26) + .7 * pulse(.71, .18) : 0;
    const bob = Math.sin(2 * Math.PI * t);
    oval(2, 0, 25, 5, "#36150688");
    oval(20, 0, 2.5, 1.6, "#ffdf65");
    oval(26, 2, 2, 1.4, "#fff197");
    const toe = -5 - 12 * scratch;
    const lift = v === 1 ? -5 * pulse(.64, .17) : 0;
    const legs = new Path2D(`M5 -10 L6 -1 H12 M-4 -10 L${toe} ${lift} l6 1`);
    paint(legs, null, ink, 5);
    paint(legs, null, "#ffa526", 2.7);
    paint(new Path2D(`M7 -1 H11 M${toe + 2} ${lift + .3} l3 .5`), null, "#ffda74", 1.1);

    ctx.translate(0, -18 + bob * .7 + scratch * 2);
    const down = ctx.createLinearGradient(0, -9, 0, 13);
    down.addColorStop(0, "#fffef1");
    down.addColorStop(.58, "#ffe5b8");
    down.addColorStop(1, "#b87943");
    ctx.save();
    ctx.rotate(.22 * peck - .26 * scratch);
    paint(tail, down);
    paint(tailFeathers, null, "#bc824d", 1.2);
    ctx.restore();
    paint(breast, down);

    ctx.save();
    ctx.translate(9, -3);
    ctx.rotate(1.57 * peck + .52 * scratch - .22 * flap + .08 * bob);
    paint(neck, "#fff4d6");
    paint(comb, "#ed391a");
    oval(11, -7, 3.3, 4.5, "#b92514");
    paint(beak, "#ffb31c", ink, 1.8);
    paint(billSeam, null, "#a95315", 1.1);
    oval(8, -15, 2.6, 3, "#271509");
    oval(8.6, -16, .9, 1, "white");
    ctx.restore();

    ctx.rotate(1.22 * flap + .16 * peck);
    paint(wing, down, "#794021", 2);
    paint(feathers, null, "#d29453", 1.8);
    paint(wingQuills, null, "#fff1cb", 1.1);
    ctx.restore();
}
