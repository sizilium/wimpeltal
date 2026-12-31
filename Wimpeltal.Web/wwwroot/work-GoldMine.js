import { smoothstep, segment } from "./work-shapes.js";
// buildings-frontier.webp, cell 5. All anchors are in the 440 × 428 crop.
const ink = "#301912";
const turn = 2 * Math.PI;
const windingHouse = new Path2D("M233 55 L279 48 L286 101 L233 108Z");
const portal = new Path2D("M52 304 H245 L249 366 L212 405 L147 428 H52Z");

function paint(ctx, shape, color, width = 0) {
    ctx.fillStyle = color;
    ctx.fill(shape);
    if (width) {
        ctx.strokeStyle = ink;
        ctx.lineWidth = width;
        ctx.stroke(shape);
    }
}

function inkedEllipse(ctx, x, y, rx, ry, color, width = 0) {
    const path = new Path2D();
    path.ellipse(x, y, rx, ry, 0, 0, turn);
    paint(ctx, path, color, width);
}

function windingWheel(ctx, angle) {
    ctx.save();
    ctx.clip(windingHouse);
    ctx.translate(260, 85);
    ctx.transform(.89, -.12, 0, 1, 0, 0);
    const oak = ctx.createLinearGradient(-12, -23, 12, 20);
    oak.addColorStop(0, "#ffe098");
    oak.addColorStop(.54, "#d88636");
    oak.addColorStop(1, "#87431e");
    inkedEllipse(ctx, 0, 0, 27, 27, oak, 3);
    inkedEllipse(ctx, 0, 0, 21, 21, "#25140e", 2);
    ctx.rotate(angle);
    for (let i = 0; i < 6; i++) {
        segment(ctx, 0, -4, 0, -20, "#a55826", 6);
        segment(ctx, -1, -5, -1, -20, i ? "#edab4b" : "#ffea9c", 3);
        inkedEllipse(ctx, 0, -24, 1.6, 1.6, i ? "#743b1e" : "#fff7c9");
        ctx.rotate(turn / 6);
    }
    inkedEllipse(ctx, 0, 0, 7, 7, "#efa345", 2);
    inkedEllipse(ctx, 0, 0, 3.5, 3.5, ink);
    inkedEllipse(ctx, -1, -1, 1.5, 1.5, "#ffe8b2");
    ctx.restore();
}

// Continue the props and sleepers behind the wagon painted on the source.
function track(ctx) {
    paint(ctx, new Path2D("M107 352 L141 324 L169 324 L196 342 L186 385 L120 405 L101 386Z"), "#2a170e");
    paint(ctx, new Path2D("M106 329 L124 331 L112 381 L94 379Z"), "#7e401d", 2);
    segment(ctx, 112, 330, 101, 375, "#bc682a", 11);
    segment(ctx, 108, 330, 98, 374, "#e09342", 2);
    segment(ctx, 114, 336, 110, 353, "#91451c", 2);
    inkedEllipse(ctx, 108, 346, 2, 2, ink);
    paint(ctx, new Path2D("M156 326 L172 327 L161 372 L146 373Z"), "#562913", 2);
    segment(ctx, 161, 326, 150, 372, "#955123", 6);
    segment(ctx, 159, 326, 149, 366, "#b3702a", 1.7);
    segment(ctx, 178, 345, 171, 367, "#492516", 5);
    paint(ctx, new Path2D("M98 383 L186 346 L208 364 L163 406 L122 405 L98 394Z"), "#603b21");
    for (let i = 0; i < 6; i++) {
        const x = 92 + i * 21, y = 407 - i * 9;
        const end = x + 61 - 5 * i;
        segment(ctx, x, y, end, y + 8, ink, 13 - i);
        segment(ctx, x, y - 2, end, y + 6, "#91532c", 8 - i);
        segment(ctx, x, y - 5, end, y + 3, "#d79854", 2);
    }
    for (const [x, y, endY] of [[82,419,346], [139,418,360]]) {
        segment(ctx, x, y, 247, endY, ink, 9);
        segment(ctx, x, y - 1, 247, endY - 1, "#995738", 5);
        segment(ctx, x, y - 3, 247, endY - 3, "#ffd898", 2.4);
    }
}

const lump = new Path2D("M-10 1 L-5 -6 L1 -8 L9 -4 L10 3 L4 7 L-6 6Z");
const light = new Path2D("M-9 1 L-5 -5 L1 -7 L8 -4 L2 0 L-1 4Z");
function ore(ctx, x, y, size) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(size, size);
    paint(ctx, lump, "#c5630e", 1.4);
    paint(ctx, light, "#ffbe20");
    segment(ctx, -5, -3, 0, -6, "#fff9a3", 3.5);
    ctx.restore();
}

function wheel(ctx, x, y, angle) {
    inkedEllipse(ctx, x, y, 9, 12, "#c68b68", 3);
    inkedEllipse(ctx, x + 1, y, 7, 10, "#392323");
    inkedEllipse(ctx, x + 1, y, 3, 4, "#a76539");
    inkedEllipse(ctx, x + 1 + 5 * Math.cos(angle), y + 7 * Math.sin(angle), 1.7, 2, "#f2c395");
}

const load = [[-24,-52],[-9,-54],[7,-58],[23,-59],[35,-60],
    [-15,-61],[0,-64],[16,-67],[3,-73]];
const tub = new Path2D("M-44 -50 L7 -47 L48 -60 L40 -30 L3 -15 L-37 -19Z");
const lip = new Path2D("M-44 -50 L7 -47 L48 -60 L-2 -65Z");
function wagon(ctx, depth, tip, empty, variant) {
    ctx.save();
    ctx.translate(145 + 87 * depth, 403 - 49 * depth);
    const scale = 1 - .51 * depth;
    ctx.scale(scale, scale);
    ctx.globalAlpha *= 1 - smoothstep((depth - .55) / .45);
    inkedEllipse(ctx, 3, -7, 44, 11, "#180d0ccc");
    wheel(ctx, -30, -14, 8 * depth);
    paint(ctx, new Path2D("M-39 -22 L5 -18 L39 -32 V-23 L4 -9 L-36 -12Z"), "#8d4825", 3);
    wheel(ctx, 36, -21, 8 * depth);
    wheel(ctx, 13, -9, 8 * depth);
    ctx.translate(-37, -19);
    ctx.rotate(-.6 * tip);
    ctx.translate(37, 19);
    paint(ctx, lip, "#351c14", 4);
    segment(ctx, -42, -50, -3, -64, "#ffc87f", 3);
    segment(ctx, -2, -64, 46, -60, "#bb713a", 3);
    ctx.save();
    ctx.clip(new Path2D("M-44 -50 L7 -47 L48 -60 V-90 H-44Z"));
    for (let i = 0; i < load.length - variant; i++) {
        const [x, y] = load[i];
        ore(ctx, x - 7 * tip, y + 40 * empty, 1 + (i % 3) * .12);
    }
    ctx.restore();
    const wood = ctx.createLinearGradient(0, -50, 0, -17);
    wood.addColorStop(0, "#9d4720");
    wood.addColorStop(.36, "#d47d35");
    wood.addColorStop(1, "#8d4119");
    paint(ctx, tub, wood, 3);
    paint(ctx, new Path2D("M7 -47 L48 -60 L40 -30 L3 -15Z"), "#5b301e", 2);
    segment(ctx, -39, -35, 4, -32, "#67331b", 2);
    segment(ctx, 6, -32, 44, -45, ink, 2);
    segment(ctx, 31, -53, 26, -26, "#8d583a", 4);
    segment(ctx, -38, -47, -32, -20, "#6e3820", 6);
    segment(ctx, 2, -45, -1, -17, "#6e3820", 6);
    segment(ctx, -42, -50, 7, -47, "#ffcc80", 3);
    segment(ctx, 7, -47, 46, -59, "#c99569", 3);
    for (const [x,y] of [[-38,-45],[-32,-23],[2,-43],[-1,-21],[31,-50],[27,-30]]) {
        inkedEllipse(ctx, x, y, 2.6, 2.6, ink);
        inkedEllipse(ctx, x - .6, y - .6, 1.4, 1.4, "#ffdb9e");
    }
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    // Direct run, a double tip, or a short stop at the tunnel mouth.
    const frame = t * 24;
    const pause = v === 2 ? Math.min(2, Math.max(0, frame - 4)) : 0;
    const unload = frame - (v === 2 ? 10 : 8);
    const depth = 1 - smoothstep((frame - pause) / 8) + smoothstep((unload - 7) / (v === 2 ? 7 : 9));
    const tip = smoothstep(unload / 2) * smoothstep((7 - unload) / 2)
        * (v === 1 ? 1 - .5 * smoothstep(unload - 2) * smoothstep(5 - unload) : 1);
    ctx.save();
    ctx.scale(w / 440, h / 428);
    windingWheel(ctx, 3.2 * (1 - depth));
    track(ctx);
    ctx.clip(portal);
    for (let i = 0; i < 4; i++) ore(ctx, 65 + 9 * i, 395 - 3 * i, .9);
    wagon(ctx, depth, tip, smoothstep((unload - 1) / 3), v);
    for (let i = 0; i < 5 - v; i++) {
        const fall = (unload - 1 - .5 * i) / 3;
        if (fall > 0 && fall < 1)
            ore(ctx, 90 - (25 - i * 8) * fall, 354 + (41 - 3 * i) * fall * fall, .93);
    }
    ctx.restore();
}
