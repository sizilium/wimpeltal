import { fillEllipse } from "./work-shapes.js";
// buildings-trades.webp, cell 4. Coordinates relative to the 70 × 34 painting.
// Atlas bounds [3, 11, 65, 17]. The posts and the rail in front of the
// blade are part of the painting, so only paint inside their openings.
const turn = 2 * Math.PI;
const ink = "#3a2019";
const bladeOpening = new Path2D("M34.9 14H45.3V20.83L34.9 22.13Z");

function band(ctx, top, bottom, ...colors) {
    const paint = ctx.createLinearGradient(0, top, 0, bottom);
    colors.forEach((color, i) => paint.addColorStop(i / (colors.length - 1), color));
    return paint;
}

function drive(ctx, angle) {
    ctx.save();
    ctx.translate(45.05, 13.85);
    ctx.scale(.87, 1);
    fillEllipse(ctx, 0, 0, 2.46, 2.46, ink);
    fillEllipse(ctx, 0, 0, 2.29, 2.29, band(ctx, -2, 2, "#ffe7a4", "#a26a3f", "#65402b"));
    fillEllipse(ctx, 0, 0, 1.87, 1.87, "#302221");
    ctx.strokeStyle = "#ffdb9eb0";
    ctx.lineWidth = .2;
    ctx.beginPath();
    ctx.arc(0, 0, 2.14, 3.6, 5.05);
    ctx.stroke();
    ctx.rotate(angle);
    for (let i = 0; i < 6; ++i) {
        ctx.rotate(turn / 6);
        ctx.fillStyle = "#ad7240";
        ctx.fillRect(-.21, 0, .42, 1.95);
        ctx.fillStyle = "#f9bf75";
        ctx.fillRect(-.2, .6, .13, 1.26);
    }
    fillEllipse(ctx, 0, 0, .72, .72, "#583521");
    fillEllipse(ctx, 0, 0, .5, .5, "#ffc574");
    fillEllipse(ctx, .08, .03, .25, .25, ink);
    ctx.restore();
}

function blade(ctx, angle) {
    ctx.save();
    ctx.clip(bladeOpening);
    ctx.translate(40.2, 20.25);
    ctx.scale(.96, 1);
    // The lamp reflection stays fixed on the steel as the teeth turn.
    const steel = ctx.createConicGradient(-.74, 0, 0);
    ["#735d54", "#ebd8bb", "#a27f68", "#665557", "#fbf7df", "#937466",
        "#c6ac98", "#fffdf1", "#907877", "#735d54"].forEach((c, i) => steel.addColorStop(i / 9, c));
    ctx.rotate(angle);
    ctx.beginPath();
    for (let i = 0; i < 24; i++) {
        ctx.rotate(turn / 24);
        ctx.lineTo(4.58, -.61);
        ctx.lineTo(5.15, .08);
        ctx.lineTo(4.58, .21);
    }
    ctx.closePath();
    ctx.lineWidth = .28;
    ctx.strokeStyle = ink;
    ctx.stroke();
    ctx.fillStyle = "#f9f0da";
    ctx.fill();
    fillEllipse(ctx, 0, 0, 4.53, 4.53, "#7a6460");
    ctx.rotate(-angle);
    fillEllipse(ctx, 0, 0, 4.34, 4.34, steel);
    ctx.rotate(angle);
    ctx.lineWidth = .14;
    for (let i = 0; i < 6; i++) {
        ctx.strokeStyle = i % 2 ? "#694f4c66" : "#ffffff99";
        ctx.beginPath();
        ctx.arc(0, 0, 1.7 + .43 * i, i * 2, i * 2 + 1.52);
        ctx.stroke();
    }
    fillEllipse(ctx, 0, 0, 1.27, 1.27, "#302221");
    fillEllipse(ctx, 0, 0, 1.03, 1.03, "#997159");
    fillEllipse(ctx, 0, 0, .72, .72, "#423537");
    fillEllipse(ctx, -.27, -.1, .31, .31, "#f8d89b");
    fillEllipse(ctx, .31, .23, .18, .15, "#a98362");
    ctx.restore();
}

// Remove the painted through-log once, keeping the three front posts,
// blade and table lip. The empty mill is also the resting production frame.
export function clearBed(ctx, [x,y,r,b]) {
    ctx.save();
    ctx.translate(x,y);
    ctx.scale((r-x)/70,(b-y)/34);
    ctx.transform(1,-.104,0,1,0,25.16);
    ctx.clip(new Path2D("M0 -4H9.7V3.1H6V4H0Z M12.1 -4H32.65V3H12.1Z M44.8 -3.85H57.9V2.75H44.8Z M60 -3.85H67.4V2.7H60Z"));
    ctx.clearRect(0,-4,68,8);
    for (const post of [2.55,23.1,29.8,50.9,67]) {
        ctx.fillStyle = "#392216";
        ctx.fillRect(post,-4,2.15,8);
        ctx.fillStyle = band(ctx, -4, 4, "#80502f", "#ad703b", "#6f412b");
        ctx.fillRect(post+.26,-4,1.13,8);
        ctx.fillStyle = "#f1b76588";
        ctx.fillRect(post+.29,-4,.16,8);
    }
    ctx.fillStyle = "#42281b";
    ctx.fillRect(4,1.35,64,2.7);
    ctx.fillStyle = "#995e34";
    ctx.fillRect(4,1.6,64,.95);
    ctx.fillStyle = "#e8ab63";
    ctx.fillRect(4,1.6,64,.2);
    for (let x=6;x<68;x+=4) {
        ctx.fillStyle = "#492e20";
        ctx.fillRect(x,1.55,.32,1.3);
    }
    ctx.restore();
}

function logs(ctx, distance, v) {
    ctx.save();
    // One trailing cut face travels with the bark, behind both uprights.
    ctx.transform(1, -.104, 0, .86, 0, 25.56);
    ctx.clip(new Path2D("M0 -4H9.65V3.5H0Z M12.15 -4H32.5V3.5H12.15Z M35.1 -4H39V.7H35.1Z"));
    const seam = 5.4 + distance * .94;
    ctx.fillStyle = band(ctx, -3, 3, "#7a351e", "#f2ad5c", "#ba6430", "#7d3a20", "#361d18");
    ctx.fillRect(seam, -3, 36, 6);
    ctx.save();
    ctx.beginPath();
    ctx.rect(seam,-3,36,6);
    ctx.clip();
    for (let row = 0; row < 12; row++) {
        const y = row * .46 - 2.54;
        const offset = (seam + row * 1.75) % 6;
        for (let x = offset - 4; x < 33; x += 6) {
            ctx.fillStyle = row < 6 ? "#ffe1a59c" : "#ef9c5d66";
            ctx.beginPath();
            ctx.moveTo(x, y);
            ctx.lineTo(x + 2, y - .23);
            ctx.lineTo(x + 3, y - .12);
            ctx.lineTo(x + 5, y - .3);
            ctx.lineTo(x + 2.4, y + .08);
            ctx.fill();
            ctx.fillStyle = "#481f1780";
            ctx.fillRect(x + 2.2, y + .1, 1.5 + Math.sin(row + v), .15);
        }
    }
    for (const x of [seam - 8 - v, seam + 6, seam + 17 + v]) {
        fillEllipse(ctx, x, -.5, 1.65, .68, "#df8945");
        fillEllipse(ctx, x, -.5, 1.25, .48, "#7f391f");
        fillEllipse(ctx, x - .15, -.55, .53, .26, "#461f16");
        ctx.strokeStyle = "#f9b97099";
        ctx.lineWidth = .17;
        ctx.beginPath();
        ctx.ellipse(x, -.53, 1.43, .55, 0, 3.5, 5.5);
        ctx.stroke();
    }
    ctx.restore();
    for (const [radius, color] of [[3.14, ink],[2.92,"#f7b76b"],[2.43,"#bb6936"],
        [2.28,"#efac5e"],[1.55,"#be7037"],[1.4,"#f1b664"],[.46,"#9a4d23"]])
        fillEllipse(ctx, seam, 0, radius*.64, radius, color);
    ctx.restore();
}

function boards(ctx, distance, v) {
    const length = Math.min(21, distance - 4);
    if (length <= 0) return;
    ctx.save();
    ctx.transform(1, -.107, 0, .86, 44.35, 20.38);
    ctx.clip(new Path2D("M0 -3.95H13.42V2.1H0Z M15.83 -3.95H22.91V2.1H15.83Z"));
    const count = v === 1 ? 3 : 2;
    const thickness = 4.45 / count;
    for (let i = 0; i < count; i++) {
        const end = length - i * (v === 2 ? 2.6 : .7);
        if (end <= .2) break;
        const y = 1.96 - i * thickness;
        ctx.fillStyle = ink;
        ctx.fillRect(0, y - thickness, end, thickness);
        ctx.fillStyle = band(ctx, y - thickness, y, "#ffdb89", "#e39441", "#ad572b");
        ctx.fillRect(0, y - thickness + .1, end - .16, thickness - .34);
        ctx.fillStyle = "#bb682b";
        ctx.fillRect(end - .74, y - thickness + .09, .56, thickness - .34);
        ctx.fillStyle = "#ffdb8a";
        ctx.fillRect(end - .74, y - thickness + .09, .21, thickness - .34);
        ctx.fillStyle = "#9e502999";
        ctx.fillRect(Math.max(0, end - 13), y - .69, Math.max(0, Math.min(8, end - 5)), .15);
        ctx.fillStyle = "#ffe4a681";
        ctx.fillRect(Math.max(0, end - 9), y - .51, Math.max(0, Math.min(4, end - 5)), .13);
        fillEllipse(ctx, end - 5 - i * 2, y - .65, .72, .26, "#a85429");
        ctx.beginPath();
        ctx.moveTo(0, y - thickness);
        ctx.lineTo(end, y - thickness);
        ctx.lineTo(end - 1.1, y - thickness - 1.28);
        ctx.lineTo(0, y - thickness - 1.28);
        ctx.fillStyle = band(ctx, y - thickness - 1.28, y - thickness, "#b86329", "#f5b759", "#fff0ab");
        ctx.fill();
    }
    ctx.restore();
}

function sawdust(ctx, t, v) {
    // Each shaving follows its own arc, starting on the exposed cutting edge.
    for (let i = 0; i < 13; i++) {
        const life = .094 + (i % 4) * .014;
        const age = (t / life + i * .618) % 1;
        const born = t - age * life;
        if (born < .035 || born > .88) continue;
        const x = 36.05 - (2 + (i * 5 + v) % 7) * age;
        const y = 18.16 - (9 + i % 6) * age * (1 - age) + 5 * age * age;
        ctx.save();
        ctx.translate(x, y);
        ctx.rotate(i + age * turn);
        ctx.globalAlpha *= 1 - age * age;
        ctx.fillStyle = i % 3 ? "#ffe7a1" : "#f0a541";
        ctx.fillRect(-.41, -.14, .56 + i % 3 * .22, .32);
        ctx.restore();
    }
}

export function draw(ctx, t, v, w, h) {
    const pace = v === 0 ? t : v === 1 ? t + .046 * Math.sin(3 * turn * t)
        : t - .068 * Math.sin(2 * turn * t);
    const distance = 35 * pace;
    const angle = -turn * (5 + v) * (t - .075 * Math.sin(turn * t));
    ctx.save();
    ctx.scale(w / 70, h / 34);
    ctx.save();
    ctx.globalAlpha *= Math.min(1,t*35);
    logs(ctx, distance, v);
    ctx.restore();
    ctx.save();
    ctx.globalAlpha *= Math.min(1,(1-t)*15);
    boards(ctx, distance, v);
    ctx.restore();
    drive(ctx, angle * .38);
    blade(ctx, angle);
    sawdust(ctx, t, v);
    ctx.restore();
}
