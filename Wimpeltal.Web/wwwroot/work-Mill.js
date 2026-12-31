// Match the 48 × 60 box in mill.js. The chute sits against the shaded wall,
// beyond the swept radius of the sails and clear of the miller's doorway.
const chute = new Path2D("M32.2 44.2 L35.3 43.6 L38.5 46.4 L38.4 47.7 L35.2 48.1 L32.2 45.8 Z");
const canvasBag = new Path2D("M34.4 51.7 Q35 52.6 34 54 Q32.1 57.7 35.1 58 Q39 58.6 40.1 57 Q40.7 55.9 39.3 53.6 Q38.6 52.7 39.1 51.6 Z");

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 48, h / 60);
    ctx.translate(1, .5);
    function oval(x, y, rx, ry, color) {
        ctx.fillStyle = color;
        ctx.beginPath();
        ctx.ellipse(x, y, rx, ry, 0, 0, 2 * Math.PI);
        ctx.fill();
    }

    oval(37.6, 57.5, 4.4, 1.1, "#2d1e2099");
    ctx.strokeStyle = "#452619";
    ctx.lineWidth = .42;
    ctx.fillStyle = "#80421f";
    ctx.fill(chute);
    ctx.stroke(chute);
    ctx.fillStyle = "#d19149";
    ctx.beginPath();
    ctx.moveTo(32.4, 44.3);
    ctx.lineTo(35.2, 43.8);
    ctx.lineTo(38.3, 46.5);
    ctx.lineTo(35.3, 46.9);
    ctx.fill();
    oval(36.8, 47.5, 1.35, .45, "#351b16");

    const linen = ctx.createLinearGradient(33.5, 54, 39.8, 56);
    linen.addColorStop(0, "#bc803e");
    linen.addColorStop(.3, "#ffe59a");
    linen.addColorStop(.68, "#da9a54");
    linen.addColorStop(1, "#8a4f2f");
    ctx.fillStyle = linen;
    ctx.fill(canvasBag);
    ctx.stroke(canvasBag);
    ctx.strokeStyle = "#ad4628";
    ctx.lineWidth = .55;
    ctx.beginPath();
    ctx.moveTo(36, 52.6);
    ctx.quadraticCurveTo(35, 55, 35.7, 57.8);
    ctx.stroke();
    oval(36.8, 51.9, 2.9, 1.24, "#6b3b21");
    oval(36.8, 51.7, 2.7, 1.08, "#ffda89");
    oval(36.8, 51.7, 2.25, .77, "#72452c");

    // A long pour, two short surges, then a lighter trickle. Let each
    // release reach the sack before starting the next cycle.
    const discharge = time => Math.sin((v === 1 ? 2 : 1) * Math.PI * time / .77) ** (v === 2 ? 6 : 2);
    const pulse = t < .22 ? 0 : discharge(Math.min(.77, t - .22));
    oval(36.8, 51.8, 1.92, .48 + pulse * .38, "#fff3ce");
    const amount = v === 2 ? 8 : 14;
    for (let i = 0; i < amount; ++i) {
        const start = .77 * i / amount;
        const age = (t - start) / .22;
        if (age < 0 || age > 1) continue;
        const flow = discharge(start);
        if (flow < .04) continue;
        const x = 36.8 + .24 * Math.sin(i * 4) * age;
        const y = 47.6 + 4.1 * age ** 1.6;
        oval(x, y, .21 + .49 * flow, .34 + age * .5, i % 2 ? "#fffbe4" : "#ffe6ae");
    }

    // Flour dust lifts off the rim, only after the first grains land.
    for (let i = 0; i < 5; i++) {
        const age = (t - .28 - i * .085) / .38;
        if (age < 0 || age > 1) continue;
        const side = (i + v) % 2 ? 1 : -1;
        ctx.globalAlpha = .54 * Math.sin(age * Math.PI) * discharge(.06 + i * .085);
        oval(36.8 + side * (.8 + 2.7 * age), 51.5 - age * (2 + i * .26),
            .35 + age, .3 + .7 * age, "#fff8dd");
    }
    ctx.restore();
}
