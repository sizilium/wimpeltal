// buildings-trades.webp, cell 8. The painted crucible rim is centred at (166,267).
const tau = Math.PI * 2;
const channels = [-1, 0, 1];
const outletBevel = new Path2D("M-7 -.8 Q-6 -7 0 -7 Q5.8 -7 7 -.8");
const poolGlint = new Path2D("M-12 0 Q-6 2 1 1 M5 1 L11 0");

function discharge(t, side, variant) {
    // A central pour, two alternating side pours, then a short three-way rush.
    if (variant === 0 && side !== 0 || variant === 1 && side === 0) return 0;
    const peak = variant === 1 ? .4 + side * .18 : .41 + Math.abs(side) * .08;
    const duration = variant === 0 ? .36 : variant === 1 ? .2 : .25;
    const u = Math.abs(t - peak) / duration;
    return u >= 1 ? 0 : Math.sin(Math.PI * .5 * (1 - u * u)) * (side ? .72 : 1);
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 409, h / 432);
    ctx.translate(166, 267);
    ctx.lineCap = "round";
    const phase = tau * t;
    const fall = .105;
    const heat = Math.min(1, channels.reduce((sum, s) => sum + discharge(t - fall, s, v), 0));
    const halo = ctx.createRadialGradient(0, -8, 5, 0, -8, 68);
    halo.addColorStop(0, "#fff980");
    halo.addColorStop(.5, "#ff9000a6");
    halo.addColorStop(1, "#ff500000");
    ctx.fillStyle = halo;
    ctx.globalAlpha = .18 + .55 * heat + .06 * Math.sin(phase * 4);
    ctx.fillRect(-68, -76, 136, 136);
    ctx.globalAlpha = 1;

    // The outlets follow the curve of the brick recess, behind the pot.
    for (const side of channels) {
        ctx.save();
        ctx.translate(side * 31, side ? -25 : -38);
        ctx.rotate(side * .45);
        ctx.fillStyle = "#421811";
        ctx.strokeStyle = "#c6621d";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(0, 0, 7, Math.PI, tau);
        ctx.lineTo(7, 3);
        ctx.lineTo(-7, 3);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
        ctx.strokeStyle = "#de934a";
        ctx.lineWidth = 1.1;
        ctx.stroke(outletBevel);
        ctx.globalAlpha = .42 + .58 * discharge(t, side, v);
        ctx.fillStyle = "#ff941a";
        ctx.fillRect(-5, 0, 10, 2);
        ctx.restore();
    }

    // Draw each strand at its own travel time so the last drops reach the pool.
    for (const side of channels) {
        ctx.globalAlpha = 1;
        const x = u => side * (31 - 19 * u);
        const y = u => (side ? 25 : 38) * (u * u - 1);
        for (const [colour, width] of [["#ef6005", 13], ["#ffce13", 10], ["#fffed1", 5]]) {
            ctx.strokeStyle = colour;
            for (let i = 0; i < 10; i++) {
                const u = i / 10;
                const flow = discharge(t - (u + .05) * fall, side, v);
                if (!flow) continue;
                ctx.lineWidth = width * flow * (1 - .26 * u);
                ctx.beginPath();
                ctx.moveTo(x(u), y(u));
                ctx.lineTo(x(u + .1), y(u + .1));
                ctx.stroke();
            }
        }
        for (let i = 0; i < 3; i++) {
            const age = (t * 5 + i / 3) % 1;
            const power = discharge(t - fall - age / 5, side, v);
            if (!power) continue;
            ctx.globalAlpha = power * (1 - age);
            ctx.strokeStyle = "#ffffbd";
            ctx.lineWidth = 2.5;
            ctx.beginPath();
            ctx.ellipse(x(1), 0, 2 + age * 13, 1 + age * 3.7, 0, 0, tau);
            ctx.stroke();
        }
    }

    ctx.globalAlpha = heat * .88;
    ctx.lineWidth = 1.6;
    ctx.strokeStyle = "#fff2a1";
    ctx.stroke(poolGlint);

    // Reflections travel along the bevels of the two upper ingots.
    ctx.globalAlpha = heat;
    ctx.strokeStyle = "#ffffdc";
    ctx.lineWidth = 3;
    for (const [x, y] of [[-56, 49], [9, 56]]) {
        const offset = 15 * (1 - Math.cos(phase)) / 2;
        ctx.beginPath();
        ctx.moveTo(x + offset, y - offset * .38);
        ctx.lineTo(x + offset + 8, y - offset * .38 - 3);
        ctx.stroke();
    }
    ctx.restore();
}
