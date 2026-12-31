import { strokePath } from "./work-shapes.js";
// buildings-frontier.webp, cell 3. A mason's plumb line hangs from
// the right eave in front of the dressed stones while the mason is away.
const eye = new Path2D("M-6 -3 Q0 -8 6 -3 L5 5 Q0 12 -5 5Z");
const cord = new Path2D("M0 0 V65");
const brass = new Path2D("M-5 64 H5 L6 70 L14 76 V83 L0 105 L-14 83 V76 L-6 70Z");
const bevel = new Path2D("M-6 70 H6 M-13 77 H13 M-13 83 H13 M-5 84 L0 102 L5 84");
const glint = new Path2D("M-10 75 L-5 71 H0 L-3 75Z M-11 79 H-5 V81 H-11Z M-10 85 H-6 L-2 97Z");
const blocks = new Path2D("M318 655 L340 650 L365 653 V677 L374 682 V716 L385 720 V746 L360 758 L308 746 V679 L318 676Z");

export function draw(ctx, t, v, w, h) {
    // A single arc, a return swing, then a pair of diminishing swings.
    // The cord is vertical and at rest at either end of each cycle.
    const phase = Math.PI * t;
    const envelope = Math.sin(phase) ** 2;
    const angle = envelope * (v === 0 ? .37 : v === 1 ? -.49 * Math.sin(2 * phase)
        : .46 * (1 - .65 * t) * Math.sin(4 * phase));
    ctx.save();
    ctx.scale(w / 402, h / 343);
    ctx.translate(0, -441);
    ctx.save();
    ctx.clip(blocks);
    ctx.translate(351, 615);
    ctx.rotate(angle);
    ctx.fillStyle = "#31192360";
    ctx.fill(brass);
    strokePath(ctx, cord, "#31192354", 4);
    ctx.restore();

    ctx.translate(343, 608);
    const ink = "#361c16";
    ctx.fillStyle = "#b65f25";
    ctx.fill(eye);
    strokePath(ctx, eye, ink, 3);
    const metal = ctx.createLinearGradient(-14, 0, 14, 0);
    metal.addColorStop(0, "#ae5121");
    metal.addColorStop(.32, "#ffe08b");
    metal.addColorStop(.61, "#ec9423");
    metal.addColorStop(1, "#8c3717");
    ctx.rotate(angle);
    strokePath(ctx, cord, ink, 5);
    strokePath(ctx, cord, "#ffd692", 2);
    ctx.fillStyle = metal;
    ctx.fill(brass);
    strokePath(ctx, brass, ink, 3.5);
    strokePath(ctx, bevel, "#7a3616", 2);
    ctx.fillStyle = "#fff8bb";
    ctx.fill(glint);
    ctx.restore();
}
