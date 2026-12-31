import { workArm } from "./work-arm.js";

// Local coordinates in buildings-trades, cell 3. The stone arch and the
// timber post on the right sit in front of the fire.
const opening = new Path2D("M167 294 Q166 258 196 256 Q218 254 237 283 L237 299 Z");
const coalBed = new Path2D("M169 294 Q202 285 235 295 L238 299 L169 299 Z");
const reflection = new Path2D("M101 314 L143 308 L192 315 L176 320 L139 317 Z");

// At .62 scale and a foot anchor of (-9,-1), (22,13) lies on
// (150,314) in the workshop painting. Keep the steel fixed there.
export function Forging(ctx, halfTurns, strike) {
    // Narrow contact shadow under the soles, inside the wider world shadow.
    ctx.fillStyle = "#351e1680";
    ctx.beginPath();
    ctx.ellipse(13, 21, 4.6, .65, 0, 0, 2 * Math.PI);
    ctx.fill();
    const glow = ctx.createRadialGradient(22, 12.4, .4, 22, 12.4, 4);
    glow.addColorStop(0, strike === 1 ? "#fff296" : "#ff9413");
    glow.addColorStop(1, "#ff490000");
    ctx.fillStyle = glow;
    ctx.fillRect(18, 8.4, 8, 8);
    ctx.fillStyle = "#ad2606";
    ctx.fillRect(18.8, 12, 6.5, 1.2);
    const steel = ctx.createLinearGradient(18.8, 12, 25.3, 12);
    steel.addColorStop(0, "#f64c0d");
    steel.addColorStop(.5, strike ? "#ffffdd" : "#fff778");
    steel.addColorStop(1, "#ff7708");
    ctx.fillStyle = steel;
    ctx.fillRect(18.8, 12, 6.5, .82);

    // Lift beside the face, keeping the poll clear of the brow.
    const angle = Math.PI * halfTurns * .6;
    // Draw the grip inwards on the upswing. The shoulder moves backwards
    // with the torso, so extending the wrist here would stretch the arm.
    const x = 17 - 1.2 * Math.sin(angle), y = 10 - 2 * Math.sin(angle);
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(-angle);
    ctx.fillStyle = "#4a2415";
    ctx.fillRect(-1, -.6, 6.7, 1.2);
    ctx.fillStyle = "#d49248";
    ctx.fillRect(-1, -.36, 6.7, .46);
    ctx.fillStyle = "#22202a";
    ctx.fillRect(3.8, -1.9, 2.4, 3.9);
    ctx.fillStyle = "#71838c";
    ctx.fillRect(4.05, -1.65, 1.9, 3.3);
    ctx.fillStyle = "#e3f0f0";
    ctx.fillRect(4.05, -1.65, 1.9, .45);
    ctx.fillStyle = "#ffac5e";
    ctx.fillRect(4, 1.48, 2, .34);
    ctx.restore();

    workArm(ctx, strike ? 2 : halfTurns > 80/180 ? -1 : halfTurns > 42/180 ? 0 : 1, x, y);
    if (strike) {
        for (const d of [-1, 1]) {
            ctx.strokeStyle = strike === 1 ? "#fff59b" : "#ff9316";
            ctx.lineWidth = .5;
            ctx.beginPath();
            ctx.moveTo(22 + d * (1 + strike), 12 - strike);
            ctx.lineTo(22 + d * (1.45 + strike), 11.6 - strike);
            ctx.moveTo(22 + d * (1 + strike * .5), 12 - strike * 1.55);
            ctx.lineTo(22 + d * (1.75 + strike * .5), 11.3 - strike * 1.65);
            ctx.stroke();
        }
    }
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 357, h / 405);
    // The bellows are inside the forge. Only the delayed heat of the coals
    // and flames reveals the single, double or sustained blast.
    const a = 2 * Math.PI * t;
    function stroke(time) {
        if (time <= 0 || time >= 1) return 0;
        const pressure = Math.sin(Math.PI * time * (v === 1 ? 2 : 1)) ** 2;
        return v === 2 ? 1 - (1 - pressure) ** 3 : pressure;
    }
    const heat = stroke((t - .08) / .92);
    const glow = ctx.createRadialGradient(205, 290, 5, 205, 290, 69);
    glow.addColorStop(0, "#ffda52");
    glow.addColorStop(.55, "#ff650492");
    glow.addColorStop(1, "#ff4c0000");
    ctx.globalAlpha = .09 + .48 * heat;
    ctx.fillStyle = glow;
    ctx.fillRect(136, 221, 138, 138);
    ctx.fillStyle = "#ffb344";
    ctx.globalAlpha = .5 * heat;
    ctx.fill(reflection);
    ctx.globalAlpha = 1;
    ctx.clip(opening);
    const flame = ctx.createLinearGradient(0, 255, 0, 296);
    flame.addColorStop(0, "#fe3a0090");
    flame.addColorStop(.46, "#ff9100");
    flame.addColorStop(.74, "#fff34a");
    flame.addColorStop(1, "#fffdd1");
    ctx.fillStyle = flame;
    for (let i = -2; i <= 2; i++) {
        const x = 203 + 10 * i, y = 294 + i;
        const height = 11 + 5 * Math.sin(4 * a + i * 2) + heat * (26 - 5 * Math.abs(i));
        const drift = 4 * Math.sin(3 * a + i) + heat * 7;
        ctx.beginPath();
        ctx.moveTo(x - 8, y);
        ctx.bezierCurveTo(x - 9, y - height * .55, x + 2, y - height * .4, x + drift, y - height);
        ctx.quadraticCurveTo(x + 10, y - height * .4, x + 7, y);
        ctx.fill();
    }
    ctx.fillStyle = "#592417";
    ctx.fill(coalBed);
    for (let i = 0; i < 7; i++) {
        const x = 174 + 9 * i, y = 296 - (i % 3) * 1.8;
        ctx.fillStyle = heat + .15 * Math.cos(a * 2 + i) > .5 ? "#ffce60" : "#a74324";
        ctx.fillRect(x, y, 4.4, 1.8);
    }
    ctx.fillStyle = "#fff8a5";
    for (let i = 0; i < 6; i++) {
        const age = (t * 2 + i / 6) % 1;
        ctx.globalAlpha = Math.sin(age * Math.PI);
        ctx.beginPath();
        ctx.ellipse(176 + i * 9 + age * 11, 291 - age * 33, 1.4, 2.5, .36, 0, Math.PI * 2);
        ctx.fill();
    }
    ctx.restore();
}
