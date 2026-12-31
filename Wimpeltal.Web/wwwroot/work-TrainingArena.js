// Front bench of the roofed stand, in buildings-civic.webp coordinates.
// The four seats stay fixed as the spectators follow the duel below them.
const seats = [
    [131, 568, "#497778", "#9d552f"],
    [185, 560, "#ae6338", "#e4c295"],
    [230, 560, "#4d6692", "#593520"],
    [283, 568, "#78813e", "#c77c32"]
];

function spectator(ctx, shirt, hair, lean, lift, clap) {
    const ink = "#301c18";
    function oval(x, y, rx, ry, color) {
        ctx.beginPath();
        ctx.ellipse(x, y, rx, ry, 0, 0, 2 * Math.PI);
        ctx.fillStyle = color;
        ctx.fill();
    }

    oval(1, 9, 17, 5, "#25130ec0");
    for (const side of [-1, 1]) {
        oval(side * 6, 6, 5, 10, ink);
        oval(side * 6 + 1, 11, 4, 4, "#814b2c");
    }
    ctx.rotate(lean);
    oval(0, -5, 13, 12, ink);
    oval(0, -6, 11, 10, shirt);
    oval(1, -16, 11, 12, ink);
    oval(2, -15, 9, 10, "#bd7141");
    oval(4, -14, 7, 7, "#f3b66f");
    oval(0, -21, 10, 6, hair);
    oval(-6, -17, 4, 6, hair);
    oval(-2, -23, 5, 2, "#ffe4a54f");
    for (const side of [-1, 1]) {
        oval(4 + side * 3.5, -14, 1.3, 1.8, ink);
        const reach = side === 1 ? lift : 0;
        const x = side * (10 - 6 * clap + 7 * reach);
        const y = 1 - 22 * reach - 9 * clap;
        ctx.beginPath();
        ctx.moveTo(side * 9, -8);
        ctx.lineTo(side * (13 + 5 * reach - 4 * clap), -2 - 10 * reach);
        ctx.lineTo(x, y);
        ctx.strokeStyle = ink;
        ctx.lineWidth = 10;
        ctx.stroke();
        ctx.strokeStyle = shirt;
        ctx.lineWidth = 6;
        ctx.stroke();
        oval(x, y, 4, 4, "#efad68");
    }
}

// Keep just the repainted gate, independent of the source sheet lifetime.
let gate;
export function captureGate(sheet, [left, top]) {
    gate = document.createElement("canvas");
    gate.width = 120;
    gate.height = 147;
    const c = gate.getContext("2d");
    c.translate(-97, -157);
    c.clip(new Path2D("M97 304V178L101 163L115 165L116 177L154 157L163 159L192 182L194 176L217 177L216 190L212 194V304Z"));
    c.drawImage(sheet, -left, -top);
}

export function ArenaGate(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 400, h / 375);
    if (gate) ctx.drawImage(gate, 97, 157);
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 400, h / 375);
    ctx.translate(-6, -424);
    seats.forEach(([x, y, shirt, hair], i) => {
        // Stagger the response, returning to the seated pose at each cut.
        const u = Math.max(0, Math.min(1, (t - i * .065) / .8));
        const a = Math.PI * u;
        const pulse = Math.sin(a) ** 2;
        const facing = i < 2 ? 1 : -1;
        const follow = v === 0 ? facing * .32 * Math.sin(2 * a) : .13 * pulse;
        const cheer = v === 1 ? pulse : 0;
        const applause = v === 2 ? Math.sin(3 * a) ** 2 : 0;
        ctx.save();
        ctx.translate(x, y);
        ctx.scale(facing, 1.14);
        spectator(ctx, shirt, hair, follow, cheer, applause);
        ctx.restore();
    });
    ctx.restore();
}
