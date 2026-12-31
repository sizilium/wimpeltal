// Positions on main-castle.webp, before the game's opaque-pixel crop.
const windows = [[292, 270], [320, 270], [350, 271]];

function torch(ctx, x, y, phase, gust, flare) {
    ctx.save();
    ctx.translate(x, y);
    const flicker = Math.sin(phase * 3) + .5 * Math.sin(phase * 5);
    const lean = gust + 3 * Math.sin(phase * 2);
    const height = 30 + 4 * flicker + flare;
    const light = ctx.createRadialGradient(0, -10, 2, 0, -10, height);
    light.addColorStop(0, "#fff8a5");
    light.addColorStop(.44, "#ffad2980");
    light.addColorStop(1, "#ff770000");
    ctx.fillStyle = light;
    ctx.fillRect(-48, -58, 96, 96);

    // Iron wall bracket, brass rim and the shadow cast down the masonry.
    ctx.fillStyle = "#60311c80";
    ctx.fillRect(0, 5, 9, 23);
    ctx.fillStyle = "#361f1b";
    ctx.fillRect(-4, 3, 8, 21);
    ctx.fillStyle = "#b66e2f";
    ctx.fillRect(-2, 5, 3, 16);
    ctx.beginPath();
    ctx.moveTo(-11, 0);
    ctx.lineTo(11, 0);
    ctx.lineTo(5, 11);
    ctx.lineTo(-5, 11);
    ctx.closePath();
    ctx.fillStyle = "#372326";
    ctx.fill();
    ctx.fillStyle = "#ffc65e";
    ctx.fillRect(-8, 2, 15, 2);

    ctx.beginPath();
    ctx.moveTo(-8, 0);
    ctx.bezierCurveTo(-15, -13, lean + 1, -16, lean, -height);
    ctx.quadraticCurveTo(lean + 8, -height + 9, 6, -11);
    ctx.lineTo(10, -16);
    ctx.quadraticCurveTo(13, -7, 7, 0);
    ctx.closePath();
    ctx.lineWidth = 2;
    ctx.strokeStyle = "#bb4310";
    ctx.stroke();
    ctx.fillStyle = "#ff9216";
    ctx.fill();
    ctx.beginPath();
    ctx.moveTo(-5, 0);
    ctx.quadraticCurveTo(-6, -6, lean * .45, -height * .67);
    ctx.quadraticCurveTo(7, -9, 4, 0);
    ctx.fillStyle = "#fff8a1";
    ctx.fill();
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 507, h / 615);
    ctx.translate(-64, -10);
    const phase = t * 2 * Math.PI;
    const ease = (1 - Math.cos(phase)) / 2;
    const gust = (v === 0 ? 10 : v === 1 ? -10 : 0) * ease;
    const flare = v === 2 ? 10 * Math.sin(phase) ** 2 : 0;
    torch(ctx, 259, 269, phase, gust, flare);
    torch(ctx, 373, 277, phase + 1.4, gust, flare);

    // A light passes the arches in either direction or pauses at the centre.
    const position = v === 0 ? 4 * t - 1 : v === 1 ? 3 - 4 * t : 1;
    for (const [i, [x, y]] of windows.entries()) {
        const strength = Math.max(0, 1 - Math.abs(i - position));
        if (!strength) continue;
        ctx.save();
        ctx.globalAlpha *= v === 2 ? ease : strength;
        const glow = ctx.createLinearGradient(x, y, x, y - 30);
        glow.addColorStop(0, "#fff6ac");
        glow.addColorStop(.45, "#ffad30");
        glow.addColorStop(1, "#c35411");
        ctx.fillStyle = glow;
        ctx.beginPath();
        ctx.arc(x, y - 23, 4.6, Math.PI, 2 * Math.PI);
        ctx.lineTo(x + 4.6, y);
        ctx.lineTo(x - 4.6, y);
        ctx.fill();
        ctx.restore();
    }
    ctx.restore();
}
