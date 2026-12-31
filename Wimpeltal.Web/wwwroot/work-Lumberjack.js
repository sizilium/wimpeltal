import { strokePath } from "./work-shapes.js";
// Atlas coordinates of the crossbeam and chopping block in
// buildings-frontier.webp, cell 1. The woodcutter works out in the forest.
const hook = new Path2D("M0 0V8 C-10 10 -10 18 -8 20 M0 8 Q9 10 8 20");
const cap = new Path2D("M-14 21 L-6 14 H6 L14 21 V24 H-14 Z");
const glass = new Path2D("M-11 24 H11 L9 43 H-9 Z");
const base = new Path2D("M-11 43 H11 L12 47 Q0 50 -12 47 Z");
const trim = new Path2D("M-12 21 L-5 16 H2 M-9 45 H5");
const ribs = new Path2D("M5 24 L4 43 M-7 24 L-6 43");
const glassShine = new Path2D("M-8 26 L-7 34 M-4 26 L-3.7 29");
const wick = new Path2D("M-.5 41 L.5 38");
const blade = new Path2D("M534 278 L546 273 Q548 284 557 291 L542 296 Z");

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 396, h / 298);
    ctx.translate(-415, -60);
    const phase = 2 * Math.PI * t;
    const breeze = Math.sin(phase * .5) ** 2;
    // A long sway, a gust from the other side, or two shorter oscillations.
    // Both the pivot and the flame settle between variations.
    const angle = breeze * (v === 0 ? .41 : v === 1 ? -.47 : .36 * Math.sin(phase * 2));
    const light = .72 + breeze * (.13 + .15 * Math.sin(phase * 4 + v));

    ctx.save();
    ctx.translate(570, 198);
    ctx.rotate(angle);
    const glow = ctx.createRadialGradient(0, 34, 5, 0, 34, 67);
    glow.addColorStop(0, "#ffdc69");
    glow.addColorStop(.35, "#ff981552");
    glow.addColorStop(1, "#ff760000");
    ctx.globalAlpha = light;
    ctx.fillStyle = glow;
    ctx.fillRect(-67, -33, 134, 134);
    ctx.globalAlpha = 1;

    const ink = "#351910";
    strokePath(ctx, hook, ink, 5);
    strokePath(ctx, hook, "#dba258", 2);
    for (const part of [cap, base]) {
        const copper = ctx.createLinearGradient(-13, 0, 13, 0);
        copper.addColorStop(0, "#773a1c");
        copper.addColorStop(.4, "#d18842");
        copper.addColorStop(1, "#713518");
        ctx.fillStyle = copper;
        ctx.fill(part);
        strokePath(ctx, part, ink, 3);
    }
    strokePath(ctx, trim, "#ffce70", 2);
    const pane = ctx.createLinearGradient(0, 24, 0, 43);
    pane.addColorStop(0, "#873f18");
    pane.addColorStop(.65, "#ff9912");
    pane.addColorStop(1, "#ffd065");
    ctx.fillStyle = pane;
    ctx.fill(glass);
    strokePath(ctx, glass, ink, 3);
    ctx.beginPath();
    ctx.moveTo(-5, 40);
    ctx.quadraticCurveTo(-7, 36, -angle * 9, 41 - light * 16);
    ctx.quadraticCurveTo(8, 35, 4, 40);
    ctx.fillStyle = "#fffbc5";
    ctx.fill();
    strokePath(ctx, wick, "#8c4220", 1.5);
    strokePath(ctx, ribs, "#934315", 2);
    strokePath(ctx, glassShine, "#ffe0a281", 1.2);
    ctx.restore();

    // Cast the moving reflection onto the existing axe without moving it.
    ctx.clip(blade);
    ctx.globalAlpha = light * .85;
    const x = 545 + 30 * angle;
    const sheen = ctx.createLinearGradient(x - 8, 286, x + 8, 281);
    sheen.addColorStop(0, "#ffe79300");
    sheen.addColorStop(.5, "#fffbd8");
    sheen.addColorStop(1, "#ffe79300");
    ctx.fillStyle = sheen;
    ctx.fillRect(534, 273, 24, 24);
    ctx.restore();
}
