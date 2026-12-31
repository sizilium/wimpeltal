// Coordinates within the 406 × 409 butcher's shop in buildings-trades, cell 7.
// While working, clear the centre bay and leave stock hanging on either side.
const back = new Path2D("M98 246 H214 V310 L219 318 H98 Z");
const link = new Path2D("M0 10 Q-5 28 -1 46");
const stitching = new Path2D("M0 0 L1.5 2 M0 5 L1.5 7");
function sausage(ctx, i, swing) {
    ctx.save();
    ctx.translate(109 + i * 14, 245);
    // Shear around the rail so both ends of each loop remain tied.
    ctx.transform(1, 0, swing, 1 - .5 * swing * swing, 0, 0);
    ctx.strokeStyle = "#e0b078";
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(0, 0);
    ctx.lineTo(0, 10);
    ctx.stroke();
    ctx.strokeStyle = "#755033";
    ctx.lineWidth = 1.35;
    ctx.stroke(stitching);
    ctx.fillStyle = "#ffe2a2";
    ctx.fillRect(-1.45, 7.5, 2.9, 2.5);
    const width = 12;
    for (const [color, size, offset] of [
        ["#260f0a90", width + 4, 3], ["#350f09", width + 2, 0],
        ["#8f2014", width, 0], ["#df4525", width * .73, -1],
        ["#ff9360", width * .26, -2]
    ]) {
        ctx.save();
        ctx.translate(offset, offset);
        ctx.strokeStyle = color;
        ctx.lineWidth = size;
        if (size < 4) ctx.setLineDash([4, 7, 2, 8]);
        ctx.stroke(link);
        ctx.restore();
    }
    ctx.restore();
}

function valance(ctx, phase, strength) {
    // A travelling fold lifts the centre of each scallop between fixed seams.
    const seams = [44, 72, 101, 129, 157, 184, 211];
    for (let i = 0; i < seams.length - 1; i++) {
        const x = seams[i], end = seams[i + 1];
        const lift = strength * (1 + Math.sin(phase - i * .9));
        const cloth = ctx.createLinearGradient(x, 194, x + lift, 221);
        cloth.addColorStop(0, i % 2 ? "#ff7951" : "#fff6d8");
        cloth.addColorStop(.65, i % 2 ? "#ca3522" : "#f5d6a4");
        cloth.addColorStop(1, i % 2 ? "#92221b" : "#c69562");
        ctx.fillStyle = cloth;
        ctx.beginPath();
        ctx.moveTo(x, 194);
        ctx.lineTo(end, 195);
        ctx.lineTo(end, 211);
        ctx.bezierCurveTo(end - 5, 221 + lift, x + 5, 221 + lift, x, 211);
        ctx.closePath();
        ctx.strokeStyle = "#522313";
        ctx.lineWidth = 2;
        ctx.stroke();
        ctx.fill();
        ctx.beginPath();
        ctx.moveTo(x + 2, 210);
        ctx.bezierCurveTo(x + 7, 218 + lift, end - 6, 218 + lift, end - 2, 210);
        ctx.lineWidth = 1.5;
        ctx.strokeStyle = "#fff5bcb5";
        ctx.stroke();
        ctx.strokeStyle = i % 2 ? "#7b3021b0" : "#a27a4c9e";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(x + 1.5, 198);
        ctx.quadraticCurveTo(x + 4.5 + lift * .3, 205, x + 2.6, 212);
        ctx.stroke();
    }
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 406, h / 409);
    const phase = 2 * Math.PI * t;
    const strength = Math.sin(phase / 2) ** 2;
    valance(ctx, v === 1 ? -phase : phase, strength * (v === 2 ? 4 : 2.5));

    const recess = ctx.createLinearGradient(98, 246, 112, 318);
    recess.addColorStop(0, "#1c0d08");
    recess.addColorStop(.65, "#40200f");
    recess.addColorStop(1, "#58311b");
    ctx.fillStyle = recess;
    ctx.fill(back);
    ctx.fillStyle = "#1e0c0880";
    for (const x of [111, 134, 157, 180, 203]) ctx.fillRect(x, 246, 2, 70);
    for (let i = 0; i < 2; i++)
        sausage(ctx, i, strength * .11 * Math.sin((v + 1) * phase - i * .65));

    // Replace the idle cleaver with the chopping block under the moving hand.
    ctx.fillStyle = "#44200f";
    ctx.fill(new Path2D("M143 330 L162 313 L247 320 L240 336 L222 345 L143 340 Z"));
    ctx.fillStyle = "#9b5229";
    ctx.fill(new Path2D("M146 329 L222 331 L221 342 L146 337 Z"));
    ctx.fillStyle = "#e9a85b";
    ctx.fill(new Path2D("M145 329 L161 315 L237 320 L221 334 Z"));
    ctx.strokeStyle = "#854222";
    ctx.lineWidth = 1.6;
    ctx.stroke(new Path2D("M149 333 L220 338 M156 326 L170 319 M213 323 L203 331"));
    ctx.fillStyle = "#9e3322";
    ctx.fill(new Path2D("M161 326 Q174 308 209 322 L205 331 L164 330 Z"));
    ctx.fillStyle = "#ed7451";
    ctx.fill(new Path2D("M162 324 Q176 310 208 321 L202 327 L163 327 Z"));
    ctx.strokeStyle = "#ffddb0";
    ctx.lineWidth = 2;
    ctx.stroke(new Path2D("M166 324 Q177 315 193 320 M190 321 L185 326 M202 322 L199 326"));
    ctx.restore();
}
