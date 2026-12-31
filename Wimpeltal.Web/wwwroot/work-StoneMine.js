import { smoothstep, segment, fillEllipse } from "./work-shapes.js";
// The quarry's winch and masonry trolley, buildings-frontier.webp, crop 7.
const ink = "#38211b";
const tau = 2 * Math.PI;
const portal = new Path2D("M158 257 H322 L329 326 L359 343 V428 H158Z");

function fill(ctx, d, color, width = 0) {
    const path = new Path2D(d);
    ctx.fillStyle = color;
    ctx.fill(path);
    if (width) {
        ctx.lineWidth = width;
        ctx.strokeStyle = ink;
        ctx.stroke(path);
    }
}

function winch(ctx, travel) {
    // The rope winds on the horizontal drum behind the A-frame.
    ctx.save();
    ctx.translate(136, 293);
    ctx.transform(1, .075, 0, 1, 0, 0);
    const rope = ctx.createLinearGradient(0, -15, 0, 15);
    rope.addColorStop(0, "#6b3820");
    rope.addColorStop(.24, "#ffe2a3");
    rope.addColorStop(.5, "#a66132");
    rope.addColorStop(1, "#301e1b");
    ctx.fillStyle = rope;
    ctx.fillRect(-14, -14, 28, 28);
    ctx.beginPath();
    ctx.rect(-14, -14, 28, 28);
    ctx.clip();
    for (let x = -19 + (travel * 9) % 5; x < 21; x += 5) {
        segment(ctx, x + 2, -14, x - 2, 14, "#4a271b", 2);
        segment(ctx, x + 3, -13, x + 2, -5, "#ffe6be", 1.4);
    }
    ctx.restore();

    ctx.save();
    ctx.translate(184, 293);
    ctx.transform(.72, -.13, 0, 1, 0, 0);
    fillEllipse(ctx, -4, 0, 22, 22, ink);
    fillEllipse(ctx, -3, 0, 20, 20, "#7a3c1c");
    fillEllipse(ctx, 0, 0, 22, 22, ink);
    fillEllipse(ctx, 0, 0, 20, 20, "#da873e");
    fillEllipse(ctx, 0, 0, 16, 16, "#47251a");
    ctx.rotate(4.1 * travel);
    for (let i = 0; i < 5; ++i) {
        segment(ctx, 0, 0, 0, -16, i ? "#b6682f" : "#eeae59", 5);
        segment(ctx, -1, -4, -1, -17, "#ffd587", 1.6);
        fillEllipse(ctx, 0, -18, 1.6, 1.6, ink);
        ctx.rotate(tau / 5);
    }
    fillEllipse(ctx, 0, 0, 7, 7, ink);
    fillEllipse(ctx, 0, 0, 4.5, 4.5, "#f6b451");
    fillEllipse(ctx, 0, 0, 2, 2, "#774024");
    fillEllipse(ctx, 0, -18, 4, 4, ink);
    fillEllipse(ctx, 0, -18, 2.8, 2.8, "#ffcb79");
    ctx.restore();
}

// Rebuild the parts of the shaft, post and track behind the stationary load.
function track(ctx) {
    fill(ctx, "M221 362 L225 316 L271 299 L336 297 L349 351 L349 363 L296 388 L265 394 L213 381Z", "#563724");
    fill(ctx, "M225 316 L263 295 L325 294 L326 333 L222 363Z", "#28191a");
    fill(ctx, "M222 355 L226 308 L242 296 L259 299 L258 340Z", "#534239");
    fill(ctx, "M222 349 L228 307 L242 293 L242 331Z", "#776154");
    fill(ctx, "M223 337 L228 307 L241 296 L230 320Z", "#a18569");
    for (const [x,y,s] of [[330,348,11],[310,357,8],[318,370,10],[340,359,11],[302,375,10],[309,365,5]]) {
        fillEllipse(ctx, x, y, s, s * .77, "#755039");
        fillEllipse(ctx, x - 2, y - 2, s * .71, s * .51, "#a17a54");
        segment(ctx, x - s * .55, y - 2, x, y - s * .5, "#cb9b6b", 1.9);
    }
    segment(ctx, 247, 299, 247, 341, ink, 9);
    segment(ctx, 245, 299, 245, 341, "#a76836", 3);
    fill(ctx, "M328 275 L341 275 L345 352 L331 353Z", "#b46c37");
    segment(ctx, 328, 275, 331, 352, ink, 2);
    segment(ctx, 330, 277, 333, 347, "#f6b76a", 3);
    segment(ctx, 343, 283, 345, 350, ink, 3);
    segment(ctx, 338, 302, 339, 333, "#7b4026", 2);
    for (let i = 0; i < 7; ++i) {
        const x = 220 + 8.4 * i, y = 380 - 9 * i;
        const end = x + 77 - 6 * i;
        segment(ctx, x, y, end, y + 10, ink, 10 - .7 * i);
        segment(ctx, x, y - 2, end, y + 8, "#93532c", 6 - .5 * i);
        segment(ctx, x + 3, y - 4, end - 2, y + 6, "#d8944f", 2);
    }
    for (const [x, y, X, Y] of [[218,380,277,318],[268,392,308,324]]) {
        segment(ctx, x, y, X, Y, ink, 9);
        segment(ctx, x, y - 2, X, Y - 2, "#a26437", 6);
        segment(ctx, x, y - 4, X, Y - 4, "#ffda92", 2.5);
    }
    const shade = ctx.createLinearGradient(0, 280, 0, 360);
    shade.addColorStop(0, "#1d101200");
    shade.addColorStop(.22, "#211410");
    shade.addColorStop(1, "#1d101200");
    fill(ctx, "M251 289 L279 288 L326 280 V346 L242 360Z", shade);
}

function block(ctx, x, y, width, height) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(width / 60, height / 45);
    fill(ctx, "M-30 -2 L-28 -44 L-8 -53 L28 -49 L30 -7 L9 3Z", "#968578", 2.5);
    fill(ctx, "M-30 -2 L-28 -44 L11 -41 L9 3Z", "#e5ccae", 1.6);
    fill(ctx, "M-28 -44 L-8 -53 L28 -49 L11 -41Z", "#fff8e9", 1.6);
    fill(ctx, "M11 -40 L27 -47 L20 -26 L12 -18Z", "#b1a296");
    fill(ctx, "M-28 -43 L-8 -41 L-17 -25 L-28 -16Z", "#fff2df");
    fill(ctx, "M-11 -9 L8 -34 L8 1 L-3 0Z", "#c9b7ab");
    fill(ctx, "M-26 -7 L-20 -18 L-14 -25 L-14 -19Z", "#c5a78b");
    segment(ctx, -26, -42, 7, -39, "#fff9ef", 2);
    fill(ctx, "M-13 -5 L-8 -15 L-2 -17 L-10 -6Z", "#ffebcf");
    fill(ctx, "M13 -12 L21 -32 L25 -30 L16 -11Z", "#756861");
    segment(ctx, -2, -39, -5, -31, "#ae9079", 1.7);
    segment(ctx, -5, -31, -11, -27, "#ae9079", 1.5);
    ctx.restore();
}

function trolley(ctx, depth, load, tip, slide) {
    ctx.save();
    ctx.translate(252 + depth * 40, 384 - depth * 59);
    const scale = 1 - depth * .49;
    ctx.scale(scale, scale);
    ctx.globalAlpha *= 1 - smoothstep((depth - .58) / .42);
    fillEllipse(ctx, 4, -8, 48, 14, "#220f0db5");
    fill(ctx, "M-36 -24 L28 -17 L49 -41 L49 -31 L27 -8 L-36 -15Z", "#92512d", 2.5);
    for (const [x, y] of [[-24,-17],[22,-7],[36,-29]]) {
        fillEllipse(ctx, x, y, 8, 11, ink);
        fillEllipse(ctx, x, y, 6, 9, "#ab6536");
        fillEllipse(ctx, x, y, 4, 6, "#4f2a20");
        fillEllipse(ctx, x + 4 * Math.cos(depth * 7), y + 7 * Math.sin(depth * 7), 1.6, 2, "#ffe7a3");
    }
    ctx.translate(-34, -21);
    ctx.rotate(-.38 * tip);
    ctx.translate(34, 21);
    fill(ctx, "M-41 -27 L-14 -54 L54 -47 L27 -19Z", "#df9650", 3);
    for (let i = 0; i < 3; ++i) {
        segment(ctx, -35 + i * 7, -33 - i * 7, 32 + i * 7, -26 - i * 7, "#864929", 2);
        segment(ctx, -24 + i * 7, -35 - i * 7, 5 + i * 7, -32 - i * 7, "#f8bd77", 1.8);
        fillEllipse(ctx, 31 + i * 7, -31 - i * 7, 2, 1.5, ink);
    }
    segment(ctx, -39, -26, 25, -19, "#ffe197", 3);
    if (load) {
        // Leave the tray at its hinge and settle on the lift at (187,402).
        // Unwind the tilt about that same hinge so a returning tray cannot
        // lift the stone back up. The lift takes over at the cycle boundary.
        ctx.translate(-34, -21);
        ctx.rotate(.38 * tip * slide);
        block(ctx, 31 - 62 * slide, -6 + 45 * slide * slide, 54, 43);
    }
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    const frame = t * 24;
    // A light load runs straight through. The second pauses at the entrance,
    // the third takes longer to load and needs a second nudge at the tip.
    const hold = v === 1 ? Math.max(0, Math.min(2, frame - 12)) : 0;
    const depart = v === 2 ? 10 : 8;
    const depth = smoothstep(frame / 7) - smoothstep((frame - depart - hold) / 8);
    const unload = frame - (v ? 18 : 16);
    let tip = smoothstep(unload / 2) * smoothstep((5 - unload) / 2);
    if (v === 2 && unload > 0 && unload < 3) tip *= 1 - .48 * Math.sin(unload * Math.PI / 3);
    ctx.save();
    ctx.scale(w / 416, h / 432);
    winch(ctx, depth);
    track(ctx);
    // Timbered receiving shaft beside the rails, driven by the winch.
    fill(ctx, "M149 404 L171 367 L236 376 L215 416 L150 411Z", "#874f2d", 3);
    for (let i = 0; i < 5; ++i) {
        segment(ctx, 152 + i*5, 403 - i*8, 215 + i*5, 410 - i*8, "#db985a", 2);
    }
    fill(ctx, "M157 401 L168 381 L225 385 L214 410 L157 407Z", "#251615", 3);
    segment(ctx, 158, 403, 168, 381, "#e6ae69", 3);
    segment(ctx, 168, 381, 168, 297, ink, 4);
    segment(ctx, 169, 381, 169, 297, "#eaba72", 1.6);
    ctx.clip(portal);
    const drop = 64 * (smoothstep((frame - 1) / 7) - smoothstep((frame - 8) / 7));
    ctx.save();
    ctx.clip(new Path2D("M157 401 L168 381 L225 385 L214 410 L157 407Z"));
    ctx.translate(0, drop);
    fill(ctx, "M158 401 L168 382 L223 386 L212 405Z", "#b5763d", 2);
    for (let i = 0; i < 3; ++i)
        segment(ctx, 165-i*3, 387+i*5, 220-i*3, 391+i*5, "#663719", 2);
    ctx.restore();
    trolley(ctx, depth, frame >= depart, tip, smoothstep(unload / 5));
    if (frame < 8) {
        ctx.save();
        ctx.clip(new Path2D("M158 330 H222 V408 L158 403Z"));
        block(ctx, 187, 402 + drop, 54, 43);
        ctx.restore();
    }
    segment(ctx, 157, 405, 215, 409, ink, 8);
    segment(ctx, 157, 403, 215, 407, "#ce884b", 3);
    ctx.restore();
}
