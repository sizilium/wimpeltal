import { smoothstep, segment } from "./work-shapes.js";
// buildings-frontier.webp, cell 4. Coordinates follow the 405 × 418 crop.
const ink = "#241718";
const tau = 2 * Math.PI;
const wheelOpening = new Path2D("M202 43 L246 41 L248 85 L203 91Z");
const route = new Path2D("M12 273 H227 V343 L220 363 L152 409 H12Z");

function paint(ctx, path, color, width = 0) {
    ctx.fillStyle = color;
    ctx.fill(path);
    if (width) {
        ctx.strokeStyle = ink;
        ctx.lineWidth = width;
        ctx.stroke(path);
    }
}

function inkedEllipse(ctx, x, y, rx, ry, color, width = 0) {
    const path = new Path2D();
    path.ellipse(x, y, rx, ry, 0, 0, tau);
    paint(ctx, path, color, width);
}

function drum(ctx, angle) {
    ctx.save();
    ctx.clip(wheelOpening);
    ctx.translate(228, 74);
    ctx.transform(.81, -.15, 0, 1, 0, 0);
    inkedEllipse(ctx, 0, 0, 31, 31, "#210e11", 2);
    const oak = ctx.createLinearGradient(-16, -18, 18, 16);
    oak.addColorStop(0, "#ff9460");
    oak.addColorStop(.5, "#c54a2c");
    oak.addColorStop(1, "#6f251d");
    inkedEllipse(ctx, 0, 0, 29, 29, oak);
    inkedEllipse(ctx, 0, 0, 23, 23, "#230e11", 2);
    ctx.rotate(angle);
    for (let i = 0; i < 6; ++i) {
        segment(ctx, 0, 0, 0, -24, "#9e3924", 6);
        segment(ctx, -1.5, -4, -1.5, -22, "#f98751", 2);
        inkedEllipse(ctx, 0, -26, 1.6, 1.6, i ? "#6c2619" : "#ffe0a6");
        ctx.rotate(tau / 6);
    }
    inkedEllipse(ctx, 0, 0, 8, 8, "#db643b", 3);
    inkedEllipse(ctx, 0, 0, 4, 4, "#3e2323");
    inkedEllipse(ctx, -1, -2, 1.8, 1.8, "#ffca86");
    ctx.restore();
}

// Restore the rock face, prop and track hidden behind the painted wagon.
function track(ctx) {
    paint(ctx, new Path2D("M47 337 L91 310 L128 301 L164 328 V381 L128 403 L62 396Z"), "#392725");
    paint(ctx, new Path2D("M115 296 L130 295 L130 369 L113 375Z"), "#291815");
    paint(ctx, new Path2D("M94 298 L111 297 L112 371 L89 376Z"), "#9e412c", 3);
    segment(ctx, 97, 297, 93, 362, "#fa8b60", 3);
    segment(ctx, 106, 323, 104, 357, "#62281e", 2);
    inkedEllipse(ctx, 103, 315, 2.8, 3.5, ink);
    paint(ctx, new Path2D("M41 355 L64 326 L84 315 L103 333 L98 363 L70 388 L43 385Z"), "#423b41", 3);
    paint(ctx, new Path2D("M42 353 L65 325 L84 316 L96 327 L69 338 L54 364Z"), "#777383");
    paint(ctx, new Path2D("M69 338 L96 327 L90 343 L57 373Z"), "#5a5461");
    segment(ctx, 64, 328, 81, 319, "#bcb4b7", 3);
    paint(ctx, new Path2D("M47 397 L208 331 L226 337 L111 414 L48 406Z"), "#65452e");
    for (let i = 0; i < 8; ++i) {
        const p = i / 8;
        const x = 52 + 155 * p, y = 400 - 67 * p;
        const end = x + 61 - 39 * p;
        segment(ctx, x, y, end, y + 8, "#301b15", 11 - 5 * p);
        segment(ctx, x, y - 2, end, y + 6, "#b27542", 6 - 3 * p);
        segment(ctx, x + 8, y - 4, end - 7, y + 2, "#efb66d", 2);
    }
    // Keep the round rail cap clear of the last row in the 188 px atlas.
    for (const [x, y, ex, ey] of [[50,405,208,333],[105,411,224,339]]) {
        segment(ctx, x, y, ex, ey, ink, 8);
        segment(ctx, x, y - 1, ex, ey - 1, "#985b3e", 5);
        segment(ctx, x, y - 3, ex, ey - 3, "#ffd389", 2.5);
    }
}

const lump = new Path2D("M-9 0 L-6 -6 L1 -9 L8 -5 L10 2 L5 6 L-5 6Z");
const facet = new Path2D("M-8 0 L-5 -5 L1 -8 L6 -5 L-2 -3Z");
function coal(ctx, x, y, size) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(size, size);
    paint(ctx, lump, "#282430", 2);
    paint(ctx, facet, "#888594");
    segment(ctx, -4, -5, 0, -7, "#d0c6c0", 1.6);
    ctx.restore();
}

function wheel(ctx, x, y, angle) {
    inkedEllipse(ctx, x, y, 10, 14, "#b06a4a", 3);
    inkedEllipse(ctx, x, y, 7, 11, "#281b22");
    inkedEllipse(ctx, x, y, 3, 5, "#875444");
    inkedEllipse(ctx, x + 5 * Math.cos(angle), y + 8 * Math.sin(angle), 1.6, 2, "#edb28a");
}

const load = [[-31,-62],[-11,-62],[8,-63],[27,-67],[-19,-72],[0,-75],[17,-74],[-5,-84]];
function cart(ctx, depth, tip, emptied, variant) {
    ctx.save();
    ctx.translate(105 + depth * 93, 398 - depth * 47);
    const scale = 1 - .49 * depth;
    ctx.scale(scale, scale);
    ctx.globalAlpha *= 1 - smoothstep((depth - .55) / .45);
    inkedEllipse(ctx, 0, -11, 51, 13, "#180d14a9");
    wheel(ctx, -29, -16, depth * 8);
    paint(ctx, new Path2D("M-46 -29 L5 -22 L48 -39 L45 -26 L1 -10 L-43 -15Z"), "#633723", 3);
    wheel(ctx, 41, -25, depth * 8);
    wheel(ctx, 17, -12, depth * 8);
    ctx.translate(-41, -23);
    ctx.rotate(-.52 * tip);
    ctx.translate(41, 23);
    paint(ctx, new Path2D("M-53 -59 L-3 -74 L52 -67 L4 -52Z"), "#301d20", 4);
    segment(ctx, -48, -59, -3, -72, "#f5aa70", 3);
    ctx.save();
    ctx.clip(new Path2D("M-52 -56 L4 -50 L51 -64 V-100 H-52Z"));
    for (let i = 0; i < load.length - variant; ++i) {
        const [x, y] = load[i];
        coal(ctx, x - 10 * tip, y + emptied * 38, 1 + .15 * (i % 3));
    }
    ctx.restore();
    const iron = ctx.createLinearGradient(-50, -60, 2, -15);
    iron.addColorStop(0, "#f5b38b");
    iron.addColorStop(.42, "#996253");
    iron.addColorStop(1, "#5e4544");
    paint(ctx, new Path2D("M-53 -59 L4 -53 L1 -20 L-45 -24Z"), iron, 3);
    paint(ctx, new Path2D("M4 -53 L52 -67 L46 -36 L1 -20Z"), "#563537", 3);
    segment(ctx, 22, -54, 19, -30, "#30191b", 4);
    segment(ctx, 38, -59, 34, -36, "#30191b", 4);
    segment(ctx, -50, -49, 1, -44, "#593231", 3);
    segment(ctx, -51, -58, 4, -52, "#ffcf99", 3);
    segment(ctx, 4, -52, 50, -65, "#cc8761", 3);
    for (const [x, y] of [[-45,-53],[-40,-29],[-3,-49],[-5,-26],[43,-59],[11,-49]]) {
        inkedEllipse(ctx, x, y, 2.6, 2.6, ink);
        inkedEllipse(ctx, x - .5, y - .7, 1.2, 1.2, "#ffcf9c");
    }
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    // Full load, a second shake to clear the bin, or a stop at the portal.
    const frame = t * 24;
    const arrival = v === 2 ? 11 : 8;
    const pause = v === 2 ? Math.max(0, Math.min(3, frame - 4)) : 0;
    const unload = frame - arrival;
    const depth = 1 - smoothstep((frame - pause) / 8) + smoothstep((unload - 6) / (18 - arrival));
    const tip = smoothstep(unload / 2) * smoothstep((6 - unload) / 2)
        * (v === 1 ? 1 - .45 * Math.sin(Math.PI * unload / 2) ** 2 : 1);
    const emptied = smoothstep((unload - 1) / 3);
    ctx.save();
    ctx.scale(w / 405, h / 418);
    drum(ctx, (1 - depth) * 3.9);
    track(ctx);
    ctx.clip(route);
    for (let i = 0; i < 5; ++i) coal(ctx, 21 + i * 7, 385 - i * 4, .94 - .06 * i);
    cart(ctx, depth, tip, emptied, v);
    for (let i = 0; i < 5 - v; ++i) {
        const fall = smoothstep((unload - 1 - i * .38) / 3);
        if (fall > 0 && fall < 1) coal(ctx, 47 - (26 - i * 7) * fall,
            347 + (38 - i * 4) * fall * fall, .94 - .06 * i);
    }
    ctx.restore();
}
