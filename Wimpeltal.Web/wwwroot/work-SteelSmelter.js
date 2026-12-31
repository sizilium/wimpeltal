// buildings-trades.webp, cell 5. The back wall of the arch is above the
// crucible. Keep the painted iron lip visible in front of the molten pool.
const pours = [
    [[.06, .69, 1]],
    [[.04, .25, .9], [.44, .69, .8]],
    [[.08, .18, .5], [.31, .63, 1.25], [.68, .73, .35]]
];
const fall = .09;
const collarLight = new Path2D("M115 265 Q119 260 126 260");
const moltenEdge = new Path2D("M92 316 Q113 321 141 319 M144 319 L152 317");

function flow(time, variant) {
    for (const [start, end, strength] of pours[variant]) {
        if (time > start && time < end)
            return strength * Math.min(1, (time - start) * 24, (end - time) * 16);
    }
    return 0;
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 355, h / 413);
    const phase = 2 * Math.PI * t;
    const impact = flow(t - fall, v);
    const heat = .5 * impact + .3 * flow(t - fall - .05, v) + .2 * flow(t - fall - .12, v);
    const glow = ctx.createRadialGradient(123, 306, 4, 123, 306, 82);
    glow.addColorStop(0, "#fff775");
    glow.addColorStop(.55, "#ff7400a6");
    glow.addColorStop(1, "#ff4c0000");
    ctx.globalAlpha = .16 + .52 * heat + .07 * Math.sin(5 * phase);
    ctx.fillStyle = glow;
    ctx.fillRect(41, 224, 164, 164);

    function oval(x, y, rx, ry, colour) {
        ctx.fillStyle = colour;
        ctx.beginPath();
        ctx.ellipse(x, y, rx, ry, -.025, 0, Math.PI * 2);
        ctx.fill();
    }
    ctx.globalAlpha = 1;
    const tap = ctx.createLinearGradient(125, 259, 125, 277);
    tap.addColorStop(0, "#45120d");
    tap.addColorStop(.55, "#a12c0a");
    tap.addColorStop(1, "#ffaf33");
    oval(125, 268, 12, 9, tap);
    ctx.strokeStyle = "#ec9c58";
    ctx.lineWidth = 1.3;
    ctx.stroke(collarLight);
    oval(125, 267, 8, 6, "#590e05");
    oval(125, 270, 7, 2, "#ff700b");
    oval(122, 270, 2 + 2.2 * flow(t, v), .85, "#ffcd72");
    ctx.globalAlpha = .2 + .6 * heat;
    oval(124, 316, 36, 7, "#ffba16");
    oval(124, 316, 19 + 5 * Math.sin(5 * phase), 4, "#fff97a");
    ctx.strokeStyle = "#ffd572";
    ctx.lineWidth = 1.55;
    ctx.stroke(moltenEdge);
    ctx.globalAlpha = 1;

    // Sample the tap at the time each part of the stream left the opening.
    // The tail accelerates down into the pot even after the tap is closed.
    ctx.lineCap = "round";
    for (const [colour, width] of [["#fb5100", 17], ["#ffcd13", 13], ["#ffffcb", 7]]) {
        ctx.strokeStyle = colour;
        for (let i = 0; i < 12; i++) {
            const age = (i + .5) / 12;
            const rate = flow(t - fall * age, v);
            if (!rate) continue;
            ctx.lineWidth = width * rate * (1 - .38 * age);
            ctx.beginPath();
            for (let j = i; j <= i + 1; j++) {
                const u = j / 12;
                ctx.lineTo(125 - 2 * u + u * Math.sin(4 * phase - 3 * u), 269 + 47 * u * u);
            }
            ctx.stroke();
        }
    }
    if (impact) {
        oval(123, 316, 12 * impact, 3.6 * impact, "#ffffcb");
        ctx.strokeStyle = "#fff1a6";
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        ctx.ellipse(123, 316, 16 + 5 * impact, 3 + 1.5 * impact, 0, .1, 2.65);
        ctx.stroke();
    }

    // Short arcs of incandescent droplets start on impact, inside the rim.
    for (let i = 0; i < 10; i++) {
        const age = (t * 6 + i * .618) % 1;
        const power = flow(t - fall - age / 6, v);
        if (!power) continue;
        const x = 123 + (i % 2 ? 1 : -1) * age * (16 + i % 5 * 4);
        const y = 316 - (65 + i % 7 * 14) * power * age * (1 - age);
        ctx.globalAlpha = Math.min(1, 3 * (1 - age));
        oval(x, y, 2, 3, "#ff7209");
        oval(x, y, 1.25, 2, "#fffaa1");
    }
    ctx.restore();
}
