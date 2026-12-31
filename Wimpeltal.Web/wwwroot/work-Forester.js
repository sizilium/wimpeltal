// Firewood stack in buildings-frontier.webp, cell 8. The forester
// plants trees outside the lodge, so keep the doorway clear.
const tail = new Path2D("M-6 -6 C-29 -5 -41 -23 -36 -41 C-32 -57 -14 -55 -12 -44 Q-10 -35 -19 -33 L-17 -37 Q-27 -41 -25 -30 Q-23 -20 -8 -17 Z");
const tuft = new Path2D("M-34 -26 Q-39 -45 -26 -49 Q-15 -50 -15 -41 Q-22 -48 -29 -40 L-28 -43 Q-34 -37 -34 -26");
const body = new Path2D("M-13 -7 Q-16 -24 4 -30 L12 -27 Q22 -10 7 -4 L-5 -3 Z");
const bib = new Path2D("M7 -25 Q18 -25 14 -12 Q11 -6 3 -6 Q8 -14 7 -25");
const leg = new Path2D("M-9 -2 C-21 -5 -13 -21 -4 -17 Q5 -15 0 -5 Q10 -6 9 -1 Q-2 1 -9 -2 Z");
const ears = new Path2D("M-6 -4 Q-11 -10 -8 -18 L-1 -10 Q-1 -15 3 -17 L6 -6 Z");
const head = new Path2D("M-9 -1 C-9 -13 6 -13 10 -5 L15 0 Q15 7 2 8 Q-9 8 -9 -1 Z");
const cheek = new Path2D("M-4 2 Q3 5 13 0 Q12 7 2 7 Z");
const nut = new Path2D("M-5 -2 Q-6 4 0 7 Q6 5 5 -2 Z");
const cap = new Path2D("M-6 -2 Q-5 -9 3 -6 L6 -2 Q2 0 -6 -2 Z");

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 424, h / 435);
    ctx.translate(198, 351);
    const ink = "#48200f";
    function paint(path, colour, width = 2.4) {
        ctx.fillStyle = colour;
        ctx.fill(path);
        if (width) {
            ctx.strokeStyle = ink;
            ctx.lineWidth = width;
            ctx.stroke(path);
        }
    }
    function oval(x, y, rx, ry, colour) {
        ctx.beginPath();
        ctx.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2);
        ctx.fillStyle = colour;
        ctx.fill();
    }

    // All three actions return to the same seated pose between cycles.
    const pulse = (at, span) => Math.cos(Math.min(1, Math.abs(t - at) / span) * Math.PI / 2) ** 2;
    const bite = v === 0 ? pulse(.25, .16) + pulse(.55, .16) + pulse(.8, .13) : 0;
    const listen = v === 1 ? pulse(.46, .42) : 0;
    const tuck = v === 2 ? pulse(.56, .36) : 0;
    const twitch = pulse(.31, .19) - pulse(.67, .21);
    oval(0, 0, 23, 4, "#34120580");

    ctx.save();
    ctx.translate(-8, -10);
    ctx.rotate(-.32 * listen + .22 * tuck + .15 * twitch);
    ctx.translate(8, 10);
    const fur = ctx.createLinearGradient(-30, -51, -20, -10);
    fur.addColorStop(0, "#ffac43");
    fur.addColorStop(.5, "#db5013");
    fur.addColorStop(1, "#802510");
    paint(tail, fur);
    paint(tuft, "#ffd574", 0);
    ctx.restore();

    // The haunch and foot stay planted as the spine stretches and bends.
    ctx.save();
    ctx.translate(-5, -9);
    ctx.rotate(-.33 * listen + .44 * tuck + .07 * bite);
    ctx.scale(1, 1 + .29 * listen);
    ctx.translate(5, 9);
    paint(body, "#cf4915");
    paint(bib, "#ffe8ab", 0);
    ctx.translate(10, -30);
    ctx.scale(1, 1 / (1 + .29 * listen));
    ctx.rotate(-.27 * listen + .24 * bite);
    paint(ears, "#a63211", 2);
    paint(head, "#f77a1d");
    paint(cheek, "#fff1bf", 0);
    oval(14, 0, 2.6, 2.2, "#301708");
    oval(4, -3, 3.2, 3.5, "#2a130b");
    oval(4.8, -4.2, 1.2, 1.2, "white");
    ctx.restore();
    paint(leg, "#e15a12");
    oval(-7, -13, 4, 1.7, "#ffac47");

    const x = 19 + 5 * tuck - 4 * listen;
    const y = -14 - 4 * bite - 8 * listen + 5 * tuck;
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(.3 * twitch);
    paint(nut, "#ffc757", 2);
    paint(cap, "#915724", 2);
    ctx.restore();
    ctx.beginPath();
    ctx.moveTo(4, -17 - 6 * listen + 4 * tuck);
    ctx.quadraticCurveTo(7, y + 5, x - 4, y + 2);
    ctx.strokeStyle = ink;
    ctx.lineWidth = 8;
    ctx.stroke();
    ctx.strokeStyle = "#f58a2a";
    ctx.lineWidth = 4;
    ctx.stroke();
    ctx.restore();
}
