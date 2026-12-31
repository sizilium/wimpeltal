import { workArm, grip } from "./work-arm.js";

// The D grip, lower hand and blade use a single rigid axis. The worker
// drives the shovel into the soil, then levers up and casts the earth.
export function Shovel(ctx, t, variant) {
    const i = Math.round(t * 8), spread = variant - 1;
    const lean = [0,1,2,3,3,2,1,0][i];
    const x = [14.8,15.6,16.2,16.7,16.1,15.3,15,14.8][i];
    const y = [9.4,9.1,10.1,11.35,12.1,11.1,10,9.4][i];
    const a = [.51,.36,.27,.18,.52,.87,.78,.51][i] + (i===5 ? spread * .09 : 0);
    const s = Math.sin(a), c = Math.cos(a);
    const hx = x + 4.15*s, hy = y + 4.15*c;
    workArm(ctx, lean, x, y, true);
    ctx.save();
    ctx.translate(x,y);
    ctx.rotate(-a);
    function paint(d, fill, stroke = "#492b1d") {
        const p = new Path2D(d);
        ctx.fillStyle = fill;
        ctx.fill(p);
        ctx.strokeStyle = stroke;
        ctx.lineWidth = .28;
        ctx.stroke(p);
    }
    paint("M-.41 1 L-.4 8 H.4 L.41 1Z","#cb833a");
    ctx.fillStyle = "#ffcb74";
    ctx.fillRect(-.28,1.5,.23,5.6);
    paint("M-1.28 -.25 H1.28 Q1.2 2 0 2 Q-1.2 2 -1.28 -.25Z M-.72 .22 Q0 2.6 .72 .22Z","#ad6a32");
    paint("M-.46 6.55 H.46 V7.44 H1.6 L1.45 9.4 Q.95 10.1 0 10.4 Q-1 10.1 -1.45 9.4 L-1.6 7.44 H-.46Z","#87969b","#273440");
    paint("M-1.42 7.6 L-.87 7.6 L-.55 9.6 L-1.17 9.2Z","#e2eeee","#c9d9da");
    if (i === 4 || i === 5)
        paint("M-.9 8 Q-.7 7 0 7.5 Q1.8 6.7 1.75 8.7 Q1.3 9.5 -.6 9.3Z","#986139");
    ctx.restore();
    grip(ctx,x,y);
    workArm(ctx,lean,hx,hy);
    if (i === 6 || i === 7) {
        for (let n=0;n<6;n++) {
            ctx.beginPath();
            ctx.ellipse(21 + n*.68, (i===6 ? 15.5 + spread*.6 : 20.6) + Math.sin(n*2)*.62,
                .43, .32, n, 0, 2*Math.PI);
            ctx.fillStyle = n%2 ? "#794124" : "#c7884b";
            ctx.fill();
        }
    }
}

// Both hands follow the same pole. The bread symbol matches the mine's food stock.
export function FoodSign(ctx, t, variant, width, height) {
    const i = Math.round(t * 8), walking = variant === 1;
    const lean = !walking && i >= 3 && i <= 5 ? 1 : 0;
    const lift = walking ? [.57,.61,.66,.61,.57,.61,.66,.61][i]
        : [.57,.62,.78,.96,1,.94,.74,.57][i];
    // Keep the placard above the helmet and the pole in both hands.
    ctx.save();
    ctx.translate(0,height-23);
    const a = -.045 - lift * .028;
    const s = Math.sin(a), c = Math.cos(a);
    const x = 18.18 + .22 * lift, y = 12.35 - 3.08 * lift;
    workArm(ctx, lean, x, y, true);
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(a);
    function paint(d, fill, border = "#44261c", width = .33) {
        const path = new Path2D(d);
        ctx.fillStyle = fill;
        ctx.fill(path);
        if (border) {
            ctx.lineWidth = width;
            ctx.strokeStyle = border;
            ctx.stroke(path);
        }
    }
    paint("M-.56 -13 H.56 V5.2 L-.52 5.3Z", "#a36331", "#371a10", .45);
    ctx.fillStyle = "#ffcf81";
    ctx.fillRect(-.32,-10,.32,15);
    // An off-centre grip leaves the eyes clear below the sign.
    ctx.translate(-3,-16.25);
    ctx.rotate(.125);
    ctx.scale(1.86,1.9);
    const wood = ctx.createLinearGradient(0,-2.95,0,3.15);
    wood.addColorStop(0,"#ffdf95");
    wood.addColorStop(.24,"#b76c36");
    wood.addColorStop(.78,"#eeae58");
    wood.addColorStop(1,"#713517");
    paint("M-4.58 -2.45 L-4.1 -2.93 H4.12 L4.6 -2.46 V2.56 L4.09 3.1 H-4 L-4.58 2.6Z",wood,"#371e18",.46);
    paint("M-4 -2.31 H4 V2.28 H-4Z","#132b27","#5b331e",.22);
    for (const u of [-4.25,4.25]) {
        ctx.fillStyle = "#4c2b21";
        ctx.fillRect(u-.2,-.18,.4,.48);
        ctx.fillStyle = "#ffe49a";
        ctx.fillRect(u-.2,-.22,.28,.2);
    }
    // A golden loaf, with deep cuts that survive reduction at map zoom.
    ctx.rotate(-.21);
    ctx.scale(1.05,1.12);
    const crust = ctx.createLinearGradient(0,-1.62,0,1.66);
    crust.addColorStop(0,"#fff4af");
    crust.addColorStop(.45,"#ffa631");
    crust.addColorStop(1,"#ac3f13");
    paint("M-3.34 .18 Q-3.03 -1.6 -.24 -1.58 Q2.75 -1.68 3.33 -.17 Q3.8 1.48 .4 1.52 Q-3.5 1.72 -3.34 .18Z",
        crust,"#ffea9b",.25);
    for (const u of [-1.76,-.31,1.14]) {
        ctx.save();
        ctx.translate(u,0);
        paint("M-.44 -1.24 Q.17 -1.4 .52 .28 Q-.3 -.16 -.44 -1.24Z","#923813",null);
        ctx.restore();
    }
    ctx.restore();
    grip(ctx,x,y);
    workArm(ctx,lean,x-3.5*s,y+3.5*c);
    ctx.restore();
}
