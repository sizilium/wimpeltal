// The iron eye on the left loading beam is part of buildings-civic, cell 5.
export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 419, h / 360);
    ctx.translate(925 - 835, 631 - 432);

    // Full descent, two short pulls, then a loose hook swinging under the beam.
    // All three movements start and finish at the same resting position.
    const a = t * Math.PI * 2;
    const ease = Math.sin(a / 2) ** 2;
    const drop = v === 0 ? 39 * ease : v === 1 ? 26 * Math.sin(a) ** 2 : 12 * ease;
    const length = 16 + drop;
    ctx.rotate((v === 2 ? .39 : .08) * Math.sin(a * 2) * ease);

    // Twin strands run around the lower sheave.
    ctx.beginPath();
    ctx.moveTo(-4, 1);
    ctx.lineTo(-6, length);
    ctx.arc(0, length, 6, Math.PI, 0, true);
    ctx.lineTo(4, 1);
    for (const [width, color] of [[5, "#321e14"], [2.7, "#d9a256"], [1, "#ffdf97"]]) {
        ctx.strokeStyle = color;
        ctx.lineWidth = width;
        ctx.stroke();
    }

    ctx.translate(0, length);
    ctx.beginPath();
    ctx.moveTo(0, 4);
    ctx.lineTo(0, 10);
    ctx.bezierCurveTo(-12, 14, 1, 29, 6, 15);
    for (const [width, color] of [[6, "#211818"], [3, "#817876"], [1.2, "#fff1c8"]]) {
        ctx.strokeStyle = color;
        ctx.lineWidth = width;
        ctx.stroke();
    }

    ctx.rotate(drop / 6);
    ctx.beginPath();
    ctx.arc(0, 0, 6, 0, Math.PI * 2);
    ctx.fillStyle = "#be732d";
    ctx.fill();
    ctx.strokeStyle = "#3a2015";
    ctx.lineWidth = 2;
    ctx.stroke();
    ctx.fillStyle = "#ffd681";
    ctx.fillRect(-1, -5, 2, 10);
    ctx.fillStyle = "#312323";
    ctx.fillRect(-2, -2, 4, 4);
    ctx.restore();
}
