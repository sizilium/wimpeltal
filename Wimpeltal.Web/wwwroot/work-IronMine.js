import { smoothstep } from "./work-shapes.js";
// Iron mine, frontier sheet cell 6. The winding house sits above the
// inclined track. Its front rail passes in front of the flywheel.
const opening = new Path2D("M282 56 L315 52 V86 L282 102Z");
const spoke = new Path2D("M-2 1 L-3 -16 H3 L2 1Z");
const bell = new Path2D("M-3 4 Q-8 5 -8 13 L-11 17 Q0 21 11 17 L8 13 Q8 5 3 4Z");
const shine = new Path2D("M-2 6 Q-6 7 -6 13 L-8 16 L-4 16 Q-4 9 -2 6Z");
const ink = "#31191a";

function paint(ctx, path, fill, width = 0) {
    ctx.fillStyle = fill;
    ctx.fill(path);
    if (width) {
        ctx.lineWidth = width;
        ctx.strokeStyle = ink;
        ctx.stroke(path);
    }
}

function circle(ctx, x, y, radius, color) {
    ctx.beginPath();
    ctx.arc(x, y, radius, 0, Math.PI * 2);
    ctx.fillStyle = color;
    ctx.fill();
}

function flywheel(ctx, angle) {
    ctx.save();
    ctx.clip(opening);
    ctx.translate(299, 78);
    ctx.scale(.74, 1);
    circle(ctx, 0, 0, 21, ink);
    const rim = ctx.createLinearGradient(-10, -15, 10, 15);
    rim.addColorStop(0, "#ffdab1");
    rim.addColorStop(.4, "#ba7352");
    rim.addColorStop(1, "#73402e");
    circle(ctx, 0, 0, 19, rim);
    circle(ctx, 0, 0, 15, "#25171c");
    ctx.rotate(angle);
    for (let i = 0; i < 5; i++) {
        paint(ctx, spoke, i === 0 ? "#ffcf78" : "#b66638");
        circle(ctx, 0, -17, 1.5, i === 0 ? "#fff1b1" : "#63382d");
        ctx.rotate(2 * Math.PI / 5);
    }
    circle(ctx, 0, 0, 6, ink);
    circle(ctx, 0, 0, 4, "#ed9f55");
    ctx.restore();
}

function signalBell(ctx, swing) {
    ctx.save();
    ctx.translate(363, 48);
    circle(ctx, 0, 0, 4, ink);
    ctx.rotate(swing);
    ctx.fillStyle = ink;
    ctx.fillRect(-2, 0, 4, 6);
    circle(ctx, -10 * swing, 20, 3.6, ink);
    circle(ctx, -10 * swing, 20, 2, "#e49745");
    const brass = ctx.createLinearGradient(-8, 0, 8, 0);
    brass.addColorStop(0, "#b86626");
    brass.addColorStop(.38, "#ffcc5d");
    brass.addColorStop(1, "#8b391b");
    paint(ctx, bell, brass, 2.5);
    paint(ctx, shine, "#fff2a8");
    ctx.restore();
}

// The lower track runs behind the right jamb, out to the red scree.
const portal = new Path2D("M90 250 H294 V409 H90Z");
const chassis = new Path2D("M-39 -24 L11 -19 L56 -40 V-30 L12 -9 L-39 -14Z");
const inside = new Path2D("M-53 -60 L-2 -75 L60 -71 L5 -54Z");
const front = new Path2D("M-53 -60 L5 -54 L9 -18 L-40 -23Z");
const side = new Path2D("M5 -54 L60 -71 L53 -39 L9 -18Z");
const bands = new Path2D("M-45 -59 L-35 -23 H-30 L-39 -59Z M-6 -54 L-1 -19 H4 L0 -54Z M23 -59 L22 -25 L27 -27 L29 -61Z M48 -67 L43 -35 L48 -37 L54 -69Z");
const lip = new Path2D("M-53 -60 L5 -54 L60 -71 V-65 L6 -48 L-51 -54Z");
const planks = new Path2D("M-46 -39 L7 -34 L56 -52 M-31 -31 L-22 -30 M-16 -45 L-7 -44 M32 -48 L41 -51");
const rim = new Path2D("M-52 -60 L5 -54 L58 -70");
const backRim = new Path2D("M-50 -60 L-2 -75 L58 -71");
const stone = new Path2D("M-11 0 L-6 -8 L2 -10 L11 -4 L9 5 L-5 8Z");
const glint = new Path2D("M-10 0 L-6 -7 L2 -9 L7 -5 L-2 -3 L-5 4Z");
const load = [[-33,-62],[-13,-61],[8,-62],[26,-68],[42,-71],[-19,-72],[0,-74],[19,-77],[2,-84]];

function ore(ctx, x, y, i) {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(i * 1.7);
    paint(ctx, stone, i % 2 ? "#86372c" : "#a64a32", 2);
    paint(ctx, glint, i % 2 ? "#df7350" : "#ffa167");
    circle(ctx, -4, -5, 1.8, "#ffd7a5");
    ctx.restore();
}

function wheel(ctx, x, y, angle) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(.76, 1);
    circle(ctx, 0, 0, 12, ink);
    circle(ctx, 0, 0, 10, "#d48964");
    circle(ctx, 0, 0, 8, "#3b2023");
    circle(ctx, 0, 0, 3, "#ba6850");
    ctx.rotate(angle);
    circle(ctx, 0, -7, 1.8, "#ffd5a6");
    ctx.restore();
}

function wagon(ctx, depth, tilt, emptied, count) {
    ctx.save();
    ctx.clip(portal);
    ctx.translate(205 + 97 * depth, 399 - 46 * depth);
    const scale = 1 - .49 * depth;
    ctx.scale(scale, scale);
    ctx.globalAlpha *= 1 - smoothstep((depth - .49) / .51);
    ctx.beginPath();
    ctx.ellipse(4, -9, 51, 11, -.16, 0, 2 * Math.PI);
    ctx.fillStyle = "#1a0b12ac";
    ctx.fill();
    wheel(ctx, -26, -12, 9 * depth);
    paint(ctx, chassis, "#723922", 3);
    wheel(ctx, 51, -28, 9 * depth);
    wheel(ctx, 22, -11, 9 * depth);

    ctx.translate(-40, -23);
    ctx.rotate(-.56 * tilt);
    ctx.translate(40, 23);
    paint(ctx, inside, "#35191c", 3);
    ctx.strokeStyle = "#b36b53";
    ctx.lineWidth = 2.6;
    ctx.stroke(backRim);
    for (let i = 0; i < count; i++) {
        const [x, y] = load[i];
        if (emptied < 1) ore(ctx, x - emptied * (x + 38), y + emptied * (-41 - y), i);
    }
    const oak = ctx.createLinearGradient(-43, -61, -22, -20);
    oak.addColorStop(0, "#ffb079");
    oak.addColorStop(.55, "#c25836");
    oak.addColorStop(1, "#8a3725");
    paint(ctx, front, oak, 3);
    paint(ctx, side, "#6a3127", 3);
    ctx.strokeStyle = "#51211c";
    ctx.lineWidth = 1.8;
    ctx.stroke(planks);
    paint(ctx, bands, "#854d45", 1.6);
    paint(ctx, lip, "#d38360", 2.2);
    ctx.strokeStyle = "#ffba86";
    ctx.stroke(rim);
    for (const x of [-41,-3,26,50]) {
        const y = x < 0 ? -51 + .1 * x : -49 - .31 * x;
        circle(ctx, x, y, 2.4, ink);
        circle(ctx, x - .6, y - .6, 1.2, "#ffdfb4");
    }
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    // A single tip, a second shake for stuck ore, or a stop under the lantern.
    const frame = 24 * t;
    const pause = v === 2 ? Math.max(0, Math.min(2, frame - 4)) : 0;
    const unload = frame - (v === 2 ? 11 : 9);
    const depth = 1 - smoothstep((frame - pause) / 9) + smoothstep((unload - 6) / (v === 2 ? 7 : 9));
    const tilt = smoothstep(unload / 2) * smoothstep((6 - unload) / 2)
        * (v === 1 ? 1 - .42 * Math.sin(unload * Math.PI / 2) ** 2 : 1);
    const swing = frame < 4 * (v + 1) ? .62 * Math.sin(frame * Math.PI / 2) : 0;
    ctx.save();
    ctx.lineJoin = "round";
    ctx.scale(w / 408, h / 433);
    flywheel(ctx, 4.8 * (1 - depth));
    signalBell(ctx, swing);
    wagon(ctx, depth, tilt, smoothstep((unload - 1) / 3), load.length - v);
    for (let i = 0; i < 5 - v; ++i) {
        const fall = smoothstep((unload - 1 - .34 * i) / 3);
        if (fall > 0 && fall < 1)
            ore(ctx, 141 - (31 - 7 * i) * fall, 353 + (35 - 3 * i) * fall ** 2, i + fall);
    }
    ctx.restore();
}
