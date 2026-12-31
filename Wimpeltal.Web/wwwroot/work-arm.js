// Profile in the 26 × 23 worker cell. The sleeve moves with the same
// row shear as Art.Lean. Only the wrist follows the tool.
export function workArm(ctx, lean, x, y, far = false) {
    const sx = (far ? 15.1 : 11.35) + Math.round(lean * 1.1) / 2;
    const sy = (far ? 10.55 : 10.95) + Math.abs(lean) * .25;
    const dx = x - sx, dy = y - sy;
    const distance = Math.max(.1, Math.hypot(dx, dy));
    // Project two links into the picture plane. Short reaches turn the
    // elbow towards the camera instead of folding it across the tunic.
    const bend = Math.min(2.35, Math.sqrt(Math.max(0, 3.55 ** 2 - distance ** 2 / 4)));
    const folded = far ? Math.max(0, Math.min(1, (3 - distance) / 1.2)) : 0;
    const ex = sx + (dx * .47 - dy / distance * bend) * (1 - folded) + 1.45 * folded;
    const ey = sy + (dy * .47 + dx / distance * bend) * (1 - folded) + 1.6 * folded;
    const edge = "#55291e";
    function link(ax, ay, bx, by, start, end, light, mid, shade) {
        const len = Math.hypot(bx - ax, by - ay);
        ctx.save();
        ctx.translate(ax, ay);
        ctx.rotate(Math.atan2(by - ay, bx - ax));
        const skin = ctx.createLinearGradient(0, -start, 0, start);
        skin.addColorStop(0, light);
        skin.addColorStop(.42, mid);
        skin.addColorStop(1, shade);
        ctx.fillStyle = skin;
        ctx.beginPath();
        ctx.moveTo(0, -start);
        ctx.lineTo(len, -end);
        ctx.arc(len, 0, end, -Math.PI / 2, Math.PI / 2);
        ctx.lineTo(0, start);
        ctx.arc(0, 0, start, Math.PI / 2, Math.PI * 1.5);
        ctx.fill();
        ctx.restore();
    }
    ctx.save();
    // Leave the woven cuff in front of the upper arm.
    ctx.beginPath();
    ctx.moveTo(0, sy + .85);
    ctx.quadraticCurveTo(sx, sy - .65, sx + 1.35, sy - .23);
    ctx.lineTo(sx + 1.35, 0);
    ctx.lineTo(26, 0);
    ctx.lineTo(26, 23);
    ctx.lineTo(0, 23);
    ctx.clip();
    const size = far ? .88 : 1;
    link(sx, sy, ex, ey, 1.28 * size, 1.14 * size, edge, edge, edge);
    link(ex, ey, x, y, 1.16 * size, .87 * size, edge, edge, edge);
    link(sx, sy, ex, ey, .98 * size, .83 * size, "#e69a60", "#c97543", "#8a4226");
    link(ex, ey, x, y, .85 * size, .59 * size, far ? "#e6995e" : "#ffd091",
        far ? "#c66b39" : "#ed995c", "#a5512f");
    ctx.restore();
    if (!far) grip(ctx, x, y);
}

export function grip(ctx, x, y) {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(-.42);
    ctx.fillStyle = "#ea9351";
    ctx.strokeStyle = "#532919";
    ctx.lineWidth = .29;
    ctx.beginPath();
    ctx.ellipse(0, 0, .96, .91, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.beginPath();
    ctx.ellipse(-.22, -.43, .64, .33, .16, 0, Math.PI * 2);
    ctx.fillStyle = "#ffca89";
    ctx.fill();
    ctx.restore();
}
