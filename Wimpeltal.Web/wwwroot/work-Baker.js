// Coordinates follow the 390 × 312 crop of buildings-trades, cell 2.
const emberBed = new Path2D("M67 209 Q106 201 133 212 L131 218 L69 216 Z");
const hearth = new Path2D("M59 221 Q60 172 94 172 Q132 172 139 216 L129 224 Z");

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 390, h / 312);
    // Map the flame and loaves onto the small arch above the stacked wood.
    ctx.save();
    ctx.translate(61, 229);
    ctx.scale(.64, .70);
    ctx.translate(-100, -224);
    const a = t * 2 * Math.PI;
    // A draught travels across the coals, splits or flares in the middle.
    // All three return to the same bed of embers at the cycle boundary.
    const pulse = Math.sin(a / 2) ** 2;
    const light = pulse * (.8 + .2 * Math.sin(a * 4));
    const glow = ctx.createRadialGradient(104, 208, 6, 104, 208, 53);
    glow.addColorStop(0, "#ffda57");
    glow.addColorStop(.55, "#ff6c0a75");
    glow.addColorStop(1, "#ff420000");
    ctx.fillStyle = glow;
    ctx.globalAlpha = .23 + .65 * light;
    ctx.fillRect(51, 155, 106, 106);
    ctx.globalAlpha = 1;

    ctx.save();
    ctx.clip(hearth);
    const fire = ctx.createLinearGradient(0, 176, 0, 211);
    fire.addColorStop(0, "#f537058a");
    fire.addColorStop(.44, "#ff6c00");
    fire.addColorStop(.77, "#ffdf20");
    fire.addColorStop(1, "#fff9a6");
    ctx.fillStyle = fire;
    for (let i = -3; i <= 3; i++) {
        const x = 105 + 8 * i;
        const plume = v === 0 ? 1 - Math.abs(i - 2.5 * Math.sin(a)) / 5.5
            : v === 1 ? Math.abs(i) / 3 : 1 - Math.abs(i) / 3;
        const height = 12 + 7 * Math.sin(3 * a + i * 2) + 23 * pulse * plume;
        const bend = 5 * Math.cos(2 * a + i);
        ctx.beginPath();
        ctx.moveTo(x - 7, 211);
        ctx.bezierCurveTo(x - 9, 201, x + bend, 210 - height * .6, x - bend, 210 - height);
        ctx.quadraticCurveTo(x + 9, 201, x + 6, 211);
        ctx.fill();
    }

    ctx.fillStyle = "#612411";
    ctx.fill(emberBed);
    ctx.lineWidth = 2.2;
    for (let i = 0; i < 7; i++) {
        const x = 71 + 9 * i, y = 211 + (i % 3) * 2;
        ctx.strokeStyle = light + .16 * Math.cos(a * 2 + i) > .52 ? "#ffd06b" : "#d66a2d";
        ctx.beginPath();
        ctx.moveTo(x, y);
        ctx.lineTo(x + 3, y - 1);
        ctx.stroke();
    }

    // Keep both loaves seated on the near edge of the brick floor.
    for (const [x, y] of [[86, 218], [114, 220]]) {
        // The bread blocks the light along its contact with the brick.
        ctx.fillStyle = "#411507b5";
        ctx.beginPath();
        ctx.ellipse(x + 1, y - .2, 14, 2.4, 0, 0, Math.PI * 2);
        ctx.fill();
        const crust = ctx.createLinearGradient(0, y - 16, 0, y);
        crust.addColorStop(0, "#fff39b");
        crust.addColorStop(.38, "#f49b29");
        crust.addColorStop(1, "#903208");
        ctx.fillStyle = crust;
        ctx.strokeStyle = "#572006";
        ctx.lineWidth = 1.8;
        ctx.beginPath();
        ctx.ellipse(x, y - 6, 13, 7 + light, -.12, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
        ctx.fillStyle = "#ffe3a580";
        ctx.beginPath();
        ctx.ellipse(x - 4, y - 8, 5, 1.3, -.16, 0, Math.PI * 2);
        ctx.fill();
        ctx.strokeStyle = "#ffe98d";
        for (let j = -1; j <= 1; j++) {
            ctx.beginPath();
            ctx.moveTo(x - 3 + 6 * j, y - 11 + j * j);
            ctx.quadraticCurveTo(x + 6 * j, y - 11, x + 2 + 6 * j, y - 6);
            ctx.stroke();
        }
    }
    ctx.restore();

    ctx.restore();

    // Short wisps from the hot bread stay beneath the yellow awning.
    for (let i = 0; i < 2; i++) {
        const age = (t + i / 2) % 1;
        const x = 260 + 32 * i, y = 209 + 2 * i - 7 * age;
        const drift = 5 * Math.sin(a + 2 * i);
        ctx.globalAlpha = .68 * Math.sin(age * Math.PI);
        ctx.strokeStyle = "#fff5d9";
        ctx.lineWidth = 1.8 + age;
        ctx.beginPath();
        ctx.moveTo(x, y);
        ctx.bezierCurveTo(x + drift, y - 3, x - drift, y - 7, x + drift, y - 10);
        ctx.stroke();
    }
    ctx.restore();
}
