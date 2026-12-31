// Five walking directions and three stationary sniffing poses. Translation
// belongs to the pen so the atlas cannot move a pig through its neighbour.
export function draw(ctx, t) {
    const frame = Math.floor(t * 128);
    const view = frame >> 4;
    const resting = view >= 5;
    const angle = (frame % 16) * Math.PI / 8;
    const facing = resting ? view - 6 : view * .5 - 1;
    const side = Math.abs(facing);
    const gait = resting ? 0 : angle;
    const dip = Math.max(0, Math.sin(3 * angle - .9)) ** 2;
    const sniff = (resting ? 1 : .12) * dip * (.82 + .18 * Math.cos(11 * angle));
    const sway = .35 * Math.sin(angle) - .48 * Math.abs(Math.sin(gait));
    const ink = "#60291f";
    ctx.scale(.25, .25);
    // Neighbouring sprite rectangles share four atlas pixels. Leave them
    // clear, even when both tails swing out towards the same edge.
    ctx.translate(22, 0);
    ctx.scale(.9, .93);


    function oval(x, y, rx, ry, fill, stroke, width = 1.1) {
        ctx.beginPath();
        ctx.ellipse(x, y, rx, ry, 0, 0, 2 * Math.PI);
        ctx.fillStyle = fill;
        ctx.fill();
        if (stroke) {
            ctx.strokeStyle = stroke;
            ctx.lineWidth = width;
            ctx.stroke();
        }
    }
    function skin(x, y, radius) {
        const light = ctx.createRadialGradient(x - 2, y - 4, 1, x, y, radius);
        light.addColorStop(0, "#ffdeaf");
        light.addColorStop(.46, "#ffac87");
        light.addColorStop(.81, "#da7356");
        light.addColorStop(1, "#a44633");
        return light;
    }

    oval(.3, 27, 9 + 3 * side, 2.8, "#5126125c");
    oval(0, 26.9, 7 + 2 * side, 1.7, "#341d1140");
    function leg(front, flank) {
        const step = gait + (front === flank ? 0 : Math.PI);
        const lift = Math.max(0, Math.sin(step));
        const x = front * 6.2 * facing + flank * (4.5 - 3 * side);
        const y = 26.4 + front * (1.8 - side) - flank * facing * .9 - lift * 1.9;
        const foot = x + facing * 1.3 * Math.cos(step);
        ctx.beginPath();
        ctx.moveTo(x - 2.2, 16);
        ctx.quadraticCurveTo(x - 2.6, 21, foot - 1.35, y);
        ctx.lineTo(foot + 1.4, y);
        ctx.lineTo(x + 2.6, 16);
        ctx.fillStyle = front < 0 ? "#bd6245" : "#ed9674";
        ctx.fill();
        ctx.strokeStyle = ink;
        ctx.lineWidth = 1.1;
        ctx.stroke();
        oval(foot + .32 * facing, y, 1.8, 1, "#542319");
    }
    for (const front of [-1, 1])
        for (const flank of [-1, 1]) leg(front, flank);

    // The curled tail projects behind the rump and disappears on the turn.
    ctx.save();
    ctx.translate(-10 * facing, 11 + sway);
    ctx.scale(-facing, 1);
    ctx.rotate(.39 * Math.sin(2 * angle));
    const curl = new Path2D("M0 2 C5 1 6 -5 3 -4 C0 -2 4 2 6 -2");
    ctx.lineWidth = 2.3;
    ctx.strokeStyle = ink;
    ctx.stroke(curl);
    ctx.lineWidth = 1;
    ctx.strokeStyle = "#ffb688";
    ctx.stroke(curl);
    ctx.restore();
    const back = 13.8 + sway;
    oval(-1.6 * facing, back, 8 + 3.5 * side, 8.8, skin(-2 * facing, back, 10), ink, 1.35);
    oval(-3 * facing, back - 5.1, 3.8, .85, "#ffe4b5ac");
    oval(-4 * facing, back + 3.6, 4.4, 1.05, "#af543a63");

    ctx.translate(8.2 * facing, back + 2 + 4.7 * sniff);
    ctx.rotate(facing * (.06 + .34 * sniff));
    oval(0, 0, 7.5, 7, skin(0, 0, 8), ink);
    for (const sign of [-1, 1]) {
        ctx.save();
        ctx.scale(sign, 1);
        // The far ear foreshortens, but both bases stay on the skull.
        const far = Math.max(0, sign * facing);
        ctx.translate(4.2 - far * 1.4, -4.6);
        ctx.scale(1 - .44 * far, 1 - .18 * far);
        ctx.rotate(.10 * Math.sin(angle + sign) + .12 * sniff);
        const ear = new Path2D("M-1.8 .4 Q-1.5 -3.2 1.3 -2.8 Q4 -2.5 4.1 1.4 Q2.8 3.3 1.1 2 Z");
        ctx.fillStyle = "#ffa481";
        ctx.fill(ear);
        ctx.strokeStyle = ink;
        ctx.lineWidth = 1.1;
        ctx.stroke(ear);
        ctx.fillStyle = "#ad4234";
        ctx.fill(new Path2D("M-.7 -.2 Q.8 -2.5 3.4 1.5 Q2.4 2.3 1 1.4 Z"));
        ctx.restore();
        const eye = 3.5 * sign + 2.6 * facing;
        const open = Math.min(1, .2 + 14 * Math.abs(Math.sin(2 * angle - .9)));
        oval(eye, .45, 1.2, 1.45 * open, "#321511");
        if (open > .7) oval(eye - .28, -.05, .49, .49, "#fff4d4");
    }
    const nose = 4.9 * facing;
    oval(nose, 4.3, 4.6, 3.25, "#ff9370", ink, 1.15);
    oval(nose - .7, 2.7, 2.7, .65, "#ffd3a2");
    for (const sign of [-1, 1]) {
        oval(nose + 1.85 * sign, 4.7, .83, 1.22, "#622621");
        oval(nose + 1.85 * sign, 5.6, .56, .23, "#ffbb91");
    }
}
