import { fillEllipse } from "./work-shapes.js";
// buildings-frontier.webp, cell 0. The open tub on the jetty has a
// 25 × 6 inner rim. Keep the near edge in front of the catch.
const body = new Path2D("M13 0 Q9 -7 1 -6 Q-5 -6 -10 -1.6 L-17 -5 L-15 0 L-17 5 L-10 1.6 Q4 12 13 0Z");
const dorsal = new Path2D("M3 -5 Q-3 -10 -7 -8 L-5 -4Z");
const fin = new Path2D("M3 1 Q0 6 -5 4 L0 0Z");
const gill = new Path2D("M5 -4 Q2 0 5 3");
const rays = new Path2D("M-16 -3 L-12 -1 M-16 3 L-12 1 M-5 -7 L-4 -5");
const scaleMarks = new Path2D("M-5 -1 q2 1.7 0 3 M-1 -1.5 q2 1.7 0 3 M2 -2 q2 1.7 0 3");
const shine = new Path2D("M-6 0 Q-3 -2 1 -2 M-2 2 L0 2");
const ink = "#192439";

function fish(ctx) {
    const scales = ctx.createLinearGradient(0, -6, 0, 6);
    scales.addColorStop(0, "#2f568b");
    scales.addColorStop(.42, "#71b7ce");
    scales.addColorStop(.75, "#fff3d7");
    scales.addColorStop(1, "#c99d81");
    ctx.strokeStyle = ink;
    ctx.lineWidth = 2.4;
    ctx.fillStyle = "#577aa4";
    ctx.fill(dorsal);
    ctx.stroke(dorsal);
    ctx.fillStyle = scales;
    ctx.fill(body);
    ctx.stroke(body);
    ctx.lineWidth = .85;
    ctx.strokeStyle = "#284963";
    ctx.stroke(rays);
    ctx.strokeStyle = "#28577695";
    ctx.stroke(scaleMarks);
    ctx.strokeStyle = ink;
    ctx.lineWidth = 1.3;
    ctx.fillStyle = "#668cb0";
    ctx.fill(fin);
    ctx.stroke(fin);
    ctx.stroke(gill);
    ctx.strokeStyle = "#efffff";
    ctx.stroke(shine);
    fillEllipse(ctx, 8, -1, 2, 2, ink);
    fillEllipse(ctx, 8.5, -1.5, .8, .8, "white");
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 413, h / 397);
    ctx.translate(168, 249);
    fillEllipse(ctx, 0, 0, 12, 3, "#16475b");
    fillEllipse(ctx, 0, .6, 10.5, 2, "#4795a7");
    fillEllipse(ctx, -3, .9, 5.5, .55, "#c0ede192");
    ctx.beginPath();
    ctx.moveTo(-12, 0);
    ctx.bezierCurveTo(-12, 4, 12, 4, 12, 0);
    ctx.lineTo(35, 0);
    ctx.lineTo(35, -55);
    ctx.lineTo(-35, -55);
    ctx.lineTo(-35, 0);
    ctx.clip();

    // A short head-first leap, a pair of gulps and a tail slap.
    const u = Math.min(1, t / .75);
    const arc = 4 * u * (1 - u);
    ctx.save();
    if (v === 0) {
        ctx.translate(12 * u - 6, 20 - 45 * arc);
        ctx.rotate(Math.atan2(172 * (u * 2 - 1), 24));
    } else if (v === 1) {
        ctx.translate(2 * Math.sin(2 * Math.PI * u), 18 - 19 * Math.sin(2 * Math.PI * u) ** 2);
        ctx.rotate(-1.45 + .35 * Math.sin(2 * Math.PI * u));
    } else {
        ctx.translate(0, 20 - 22 * arc);
        ctx.rotate(Math.PI / 2 + .68 * arc * Math.sin(6 * Math.PI * u));
    }
    fish(ctx);
    ctx.restore();

    const splash = (t - (v === 1 ? .58 : .64)) / (v === 1 ? .42 : .36);
    if (splash > 0 && splash < 1) {
        const height = 4 * splash * (1 - splash);
        for (const i of [-2, -1, 1, 2]) {
            const x = i * (2 + 9 * splash);
            const y = -height * (v === 1 ? 9 : 21) * (1.4 - Math.abs(i) * .35 + i * .08);
            fillEllipse(ctx, x, y, 2 * height, 3.2 * height, "#398ab5");
            fillEllipse(ctx, x - .3, y - .6, 1.3 * height, 2 * height, "#d8ffff");
        }
    }
    fillEllipse(ctx, 0, 1.5, 8 + 2 * arc, .9, "#a2ecf5");
    if (splash > 0 && splash < 1) {
        ctx.globalAlpha = Math.sin(Math.PI * splash) * .75;
        fillEllipse(ctx, -5 - 4 * splash, 1.4, 1.8, .58, "#f2ffed");
        fillEllipse(ctx, 5 + 3 * splash, 1.7, 1.2, .48, "#f2ffed");
    }
    ctx.restore();
}
