function sconce(ctx, x, y, phase, wind, lift) {
    ctx.save();
    ctx.translate(x, y);
    const flicker = Math.sin(phase * 3) + .55 * Math.sin(phase * 5);
    const height = 22 + lift + 3 * flicker;
    const tip = wind + 3 * Math.sin(phase * 4);
    const glow = ctx.createRadialGradient(0, -8, 2, 0, -8, 31 + 3 * flicker);
    glow.addColorStop(0, "#ffd849cc");
    glow.addColorStop(1, "#ff810000");
    ctx.fillStyle = glow;
    ctx.fillRect(-36, -44, 72, 72);

    // Iron brackets bolted to the parapet, with a brass rim catching the light.
    ctx.fillStyle = "#291a19";
    ctx.fillRect(-3, 3, 6, 15);
    ctx.fillStyle = "#c3894e";
    ctx.fillRect(-1.5, 9, 2, 6);
    ctx.beginPath();
    ctx.moveTo(-9, -1);
    ctx.lineTo(9, -1);
    ctx.quadraticCurveTo(0, 18, -9, -1);
    ctx.fillStyle = "#402824";
    ctx.fill();
    ctx.fillStyle = "#e2a639";
    ctx.fillRect(-8, 0, 16, 2.5);

    ctx.beginPath();
    ctx.moveTo(-6, 0);
    ctx.bezierCurveTo(-13, -10, 1, -11, tip, -height);
    ctx.bezierCurveTo(tip + 2, -height * .6, 13, -9, 6, 0);
    ctx.closePath();
    ctx.strokeStyle = "#9b3412";
    ctx.lineWidth = 2;
    ctx.stroke();
    ctx.fillStyle = "#ff9014";
    ctx.fill();
    ctx.beginPath();
    ctx.moveTo(-4, 0);
    ctx.quadraticCurveTo(-5, -6, tip * .35, -height * .68);
    ctx.quadraticCurveTo(7, -6, 4, 0);
    ctx.fillStyle = "#fff6a5";
    ctx.fill();
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    // Flank the shield on buildings-civic, cell 1. Both turret tops carry flags.
    ctx.save();
    ctx.scale(w / 403, h / 361);
    ctx.translate(-425, -60);
    const phase = 2 * Math.PI * t;
    const gust = Math.sin(phase / 2) ** 2;
    // Left gust, upright flare, right gust. Each subsides before the next cycle.
    const wind = (v - 1) * 11 * gust;
    const lift = v === 1 ? 10 * gust : -3 * gust;
    sconce(ctx, 544, 222, phase, wind, lift);
    sconce(ctx, 633, 229, phase + 1.3, wind, lift);
    ctx.restore();
}
