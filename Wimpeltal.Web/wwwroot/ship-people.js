// The people on a ship and in the yard: the painted settlers of the valley with
// their arms free for work. Every pose is painted once per realm into a sheet.
import { operator, shield } from "./siege-people.js";
import { scale } from "./painted-settler.js";
import { grip } from "./work-arm.js";

const { sin, cos, PI, abs } = Math;
export const CELL = 22, FOOT = [11, 19];
export const COLUMNS = 20, ROWS = 17;
const bearings = [0, PI / 2, -PI / 2];   // to the right, to the viewer, away

// Hands are map units from the feet, in the direction of the face for the side view.
const both = (x, y, w = 2.2) => [[x, y], [x, y], w];
export const POSE = { stand: 0, walk: 1, wheel: 5, hail: 7, cheer: 9, up: 10, down: 11, point: 12, climb: 13, stoop: 15, carry: 16 };
// Rows of the shipwrights, of the crew, and of somebody whose hat is in the air.
export const CREW = 3, BARE = 7;
// Below them everybody who only walks, as on the roads: eight steps, one round of them on nine units of the way.
const STEPS = 8, STRIDE = 9, KNIGHTS = 3 * 2 * STEPS;
const stepCell = n => ({ column: n % COLUMNS, row: 8 + Math.floor(n / COLUMNS) });
const stepOf = way => Math.floor(way * STEPS / STRIDE) & (STEPS - 1);
export const carrierCell = (view, loaded, way) => stepCell((2 * view + (loaded ? 1 : 0)) * STEPS + stepOf(way));
export const knightCell = (view, rank, way) => stepCell(KNIGHTS + (5 * view + rank) * STEPS + stepOf(way));
// Carriers who do not walk: three views of each side by side, in the last places of the sheet.
const AT_EASE = [POSE.stand, POSE.point, POSE.hail, POSE.hail + 1];
export const PLAIN = -1;
export const plainCell = (pose, view) => stepCell(KNIGHTS + 15 * STEPS + 3 * Math.max(0, AT_EASE.indexOf(pose)) + view);
// Where a boot is after a part of the round: on the ground it moves back with the way, then it swings forward.
function boot(part, view) {
    const t = part % 1, swing = (t - .54) / .46;
    const on = t < .54 ? STRIDE * (.27 - t) : -STRIDE * .27 * cos(PI * swing), lift = t < .54 ? 0 : 1.1 * sin(PI * swing);
    return view ? [0, ((view === 1 ? .55 : -.55) * on * .7 - lift) / scale] : [on / scale * .8, -lift / scale];
}
// Bareheaded is only who cheers, stoops for the hat or stands: three views of each side by side.
const WITHOUT_HAT = [POSE.stand, POSE.hail, POSE.hail + 1, POSE.cheer, POSE.stoop];
export const bareCell = (pose, view) => ({ column: 3 * Math.max(0, WITHOUT_HAT.indexOf(pose)) + view, row: BARE });
// Who rests faces the viewer.
export const REST = { sit: { column: 16, row: 7 }, drink: { column: 17, row: 7 }, lean: { column: 18, row: 7 }, watch: { column: 19, row: 7 } };

function hands(pose, view) {
    const side = view === 0, k = side ? 1 : 0;
    switch (pose) {
        case 0: return [[side ? -1.3 : -3.3, -3.4], [side ? 2.1 : 3.3, -3.6]];
        case 5: return [[3.9 * k - 1.9 * !side, -8.2], [3.9 * k + 1.9 * !side, -5.9]];
        case 6: return [[3.9 * k - 1.9 * !side, -6.1], [3.9 * k + 1.9 * !side, -8]];
        case 7: return [[side ? -1 : -3, -3.5], [side ? 3.1 : 4.2, -11.2]];
        case 8: return [[side ? -1 : -3, -3.5], [side ? 1.2 : 2.2, -11.8]];
        case 9: return [[side ? -1.6 : -3.6, -11.3], [side ? 2.4 : 3.6, -11.5]];
        case 10: return [[1.5, -11], [2.4, -10.2]];
        case 11: return [[3.7, -5.2], [4.3, -5.9]];
        case 12: return [[side ? -1 : -3, -3.5], [side ? 4.5 : 4.6, -7.9]];
        case 13: return [[2.1 - 3.6 * !side, -11.2], [2.6 - .5 * !side, -7.4]];
        case 14: return [[2.1 - 3.6 * !side, -7.4], [2.6 - .5 * !side, -11.2]];
        case 15: return [[3.4, -2.7], [3, -3]];
        case 16: case 17: case 18: case 19: return [[3.5 * k - 2.3 * !side, -6.9], [3.9 * k + 2.3 * !side, -6.5]];
        default: { // walking
            const g = sin(pose * PI / 2);
            return [[(side ? -.4 : -3) + 1.5 * g * k, -3.7], [(side ? 1 : 3) - 1.5 * g * k, -3.7]];
        }
    }
}

function hammer(c, x, y, angle) {
    c.save(); c.translate(x, y); c.rotate(angle);
    c.lineCap = "round";
    for (const [colour, w] of [["#3b2018", 1.15], ["#b87033", .62]]) { c.beginPath(); c.moveTo(-.9, 0); c.lineTo(4, 0); c.strokeStyle = colour; c.lineWidth = w; c.stroke(); }
    c.fillStyle = "#2a2023"; c.fillRect(3, -1.75, 2.3, 3.5);
    c.fillStyle = "#8f98a3"; c.fillRect(3.3, -1.45, 1.7, 2.9);
    c.fillStyle = "#e2e8ea"; c.fillRect(3.3, -1.45, .6, 2.9);
    c.restore();
}

// Knitted cap of a sailor, over the head of the figure.
function cap(c, view, x, y, colour) {
    c.save(); c.translate(x, y);
    const g = c.createLinearGradient(-2, -2, 2, 1.5);
    g.addColorStop(0, colour[0]); g.addColorStop(.55, colour[1]); g.addColorStop(1, colour[2]);
    c.beginPath();
    c.moveTo(-2.25, .75); c.quadraticCurveTo(-2.4, -1.9, 0, -2.25); c.quadraticCurveTo(2.4, -2, 2.25, .75); c.closePath();
    c.fillStyle = g; c.fill(); c.strokeStyle = "#141c28"; c.lineWidth = .38; c.stroke();
    // Ribs of the wool and a rolled edge. No bobble and nothing white: that was Father Christmas.
    c.strokeStyle = colour[2]; c.lineWidth = .2;
    for (const rib of [-1.1, 0, 1.1]) { c.beginPath(); c.moveTo(rib * .35, -2); c.quadraticCurveTo(rib * 1.15, -1, rib * 1.1, .6); c.stroke(); }
    c.beginPath(); c.moveTo(-2.3, .6); c.quadraticCurveTo(0, 1.15, 2.3, .6);
    c.strokeStyle = "#141c28"; c.lineWidth = 1.45; c.stroke(); c.strokeStyle = colour[3]; c.lineWidth = .9; c.stroke();
    c.restore();
}
const caps = [["#5b7fae", "#2f4f7c", "#1a2c49", "#456a9b"], ["#6d8290", "#40525f", "#242f38", "#5a707e"], ["#4f6fa0", "#27436d", "#15253f", "#3b5f92"]];

// Shipwrights at rest: seated with a mug, drinking, arms crossed, a hand above the eyes.
function resting(c, team, name) {
    const seated = name === "sit" || name === "drink", front = PI / 2, edge = "#2f1a14";
    if (!seated) {
        operator(c, [0, 0], front, 0, team, 0, name === "lean" ? [[1.5, -6.6], [-1.5, -6.2]] : [[-3.3, -3.4], [1.9, -12.1]], 0, true);
        return;
    }
    // A block of wood to sit on, the hips sunk onto it.
    c.lineWidth = .4; c.strokeStyle = edge; c.lineJoin = "round";
    const g = c.createLinearGradient(-4, 0, 4, 0);
    g.addColorStop(0, "#d99a52"); g.addColorStop(.6, "#a9672f"); g.addColorStop(1, "#6d3d1d");
    c.beginPath(); c.rect(-3.9, -3.9, 7.8, 3.6); c.fillStyle = g; c.fill(); c.stroke();
    operator(c, [0, -1.2], front, 0, team, 0, name === "drink" ? [[-2.9, -4.9], [1.1, -9.1]] : [[-2.9, -4.9], [2.7, -5.1]], 1.25, true);
    // Knees towards the viewer, boots on the ground.
    for (const s of [-1, 1]) {
        const k = c.createLinearGradient(0, -5, 0, 0);
        k.addColorStop(0, "#a8714a"); k.addColorStop(.45, "#754528"); k.addColorStop(1, "#4a2917");
        c.beginPath(); c.moveTo(s * .25, -3.9); c.quadraticCurveTo(s * .5, -5, s * 1.9, -4.7); c.quadraticCurveTo(s * 2.9, -4.3, s * 2.5, -1); c.lineTo(s * .7, -1); c.closePath(); c.fillStyle = k; c.fill(); c.stroke();
        c.beginPath(); c.ellipse(s * 1.75, -.55, 1.35, .85, 0, 0, 7); c.fillStyle = "#4b2a19"; c.fill(); c.stroke();
    }
    c.save(); c.translate(...(name === "drink" ? [.9, -10.2] : [2.5, -6]));
    if (name === "drink") c.rotate(-.5);
    c.fillStyle = "#e0a860"; c.beginPath(); c.rect(-.9, -1, 1.8, 2.1); c.fill(); c.stroke();
    c.fillStyle = "#fff6dc"; c.fillRect(-.8, -1.15, 1.6, .5);
    c.beginPath(); c.arc(1.15, 0, .55, -1.4, 1.4); c.stroke();
    c.restore();
}

// Rows 0 to 2: shipwrights by view. Rows 3 to 5: sailors. Row 6: small things. Row 7: without a hat, and at rest. Then carriers and knights.
export function paintPeople(team, density) {
    const canvas = document.createElement("canvas");
    canvas.width = COLUMNS * CELL * density; canvas.height = ROWS * CELL * density;
    const c = canvas.getContext("2d", { willReadFrequently: true });
    c.imageSmoothingQuality = "high";
    const cell = (i, j, paint) => {
        c.save(); c.scale(density, density); c.translate(i * CELL, j * CELL);
        c.beginPath(); c.rect(0, 0, CELL, CELL); c.clip(); c.translate(...FOOT); paint(); c.restore();
    };
    for (const row of [0, CREW, BARE]) for (let view = 0; view < 3; ++view) for (const pose of row === BARE ? WITHOUT_HAT : Array(COLUMNS).keys()) cell(row === BARE ? bareCell(pose, view).column : pose, row === BARE ? BARE : view + row, () => {
        const crew = row === CREW, step = pose >= POSE.carry ? pose - POSE.carry + 1 : pose;
        const gait = step > 0 && step < 5 ? sin((step - 1) * PI / 2 + .4) : pose === 13 ? .8 : pose === 14 ? -.8 : 0;
        const bend = pose === 15 ? 1 : pose === 11 ? .45 : pose === 10 ? -.1 : 0;
        const h = hands(pose, view);
        operator(c, [0, 0], bearings[view], 0, team, gait, h, bend, row === BARE ? "bare" : true);
        if (pose === 10 || pose === 11) hammer(c, (h[0][0] + h[1][0]) / 2, (h[0][1] + h[1][1]) / 2, pose === 10 ? -2.1 : .25);
        if (crew && pose !== 9) cap(c, view, (2.22 * bend * (view ? 0 : 1) + (view ? 0 : .35)) * scale, (-18.9 + 2.15 * bend) * scale + .1, caps[team % 3]);
    });

    // The porters of a harbour: they walk and carry like those on the roads, under the cap of the crew.
    const sailorCap = (view, up = 0) => cap(c, view, (view ? 0 : .35) * scale, -18.9 * scale + .1 + up, caps[team % 3]);
    for (let view = 0; view < 3; ++view) for (const pose of AT_EASE) {
        const { column, row } = plainCell(pose, view);
        cell(column, row, () => {
            operator(c, [0, 0], bearings[view], 0, team, 0, hands(pose, view), 0, true);
            sailorCap(view);
        });
    }
    for (let view = 0; view < 3; ++view) for (let step = 0; step < STEPS; ++step) {
        const way = (step + .01) * STRIDE / STEPS, part = way / STRIDE, boots = [boot(part, view), boot(part + .5, view)], swing = 1.5 * cos(2 * PI * part) * (view ? 0 : 1);
        for (const loaded of [0, 1]) {
            const { column, row } = carrierCell(view, loaded, way), h = loaded ? hands(POSE.carry, view) : [[(view ? -3 : -.4) - swing, -3.7], [(view ? 3 : 1) + swing, -3.7]];
            cell(column, row, () => {
                const up = -.25 * abs(sin(2 * PI * part));
                operator(c, [0, up], bearings[view], 0, team, 0, h, 0, true, false, boots);
                sailorCap(view, up);
            });
        }
        for (let rank = 0; rank < 5; ++rank) {
            const { column, row } = knightCell(view, rank, way);
            cell(column, row, () => operator(c, [0, -.25 * abs(sin(2 * PI * part))], bearings[view], rank, team, 0, null, 0, false, false, boots));
        }
    }
    for (const [name, { column, row }] of Object.entries(REST)) cell(column, row, () => resting(c, team, name));

    // Small things: drop, splash, cap in the air, shard, bottle, chip, dog (4), gull (3), flag bundle.
    const blob = (r, light, edge) => { const g = c.createRadialGradient(-r * .3, -4 - r * .3, 0, 0, -4, r); g.addColorStop(0, light); g.addColorStop(1, edge); c.fillStyle = g; c.beginPath(); c.arc(0, -4, r, 0, 7); c.fill(); };
    cell(0, 6, () => blob(3.4, "#ffffff", "#bfe3e6"));
    cell(1, 6, () => { for (const [x, y, r] of [[0, 0, 3], [-3, 1, 1.9], [3, 1.3, 2], [1, -3, 1.7], [-2, -2.6, 1.2]]) { c.save(); c.translate(x, y); blob(r, "#ffffff", "#c9e8e9"); c.restore(); } });
    cell(2, 6, () => { c.translate(0, -4); 
        // A straw hat with its ribbon, as the shipwrights wear it.
        c.strokeStyle = "#4a2a14"; c.lineWidth = .4;
        c.beginPath(); c.ellipse(0, .9, 3.9, 1.25, 0, 0, 7); c.fillStyle = "#d99a2e"; c.fill(); c.stroke();
        const g = c.createLinearGradient(-2, -2, 2, 1); g.addColorStop(0, "#ffe391"); g.addColorStop(.6, "#eeb23f"); g.addColorStop(1, "#a86a1f");
        c.beginPath(); c.moveTo(-2.2, .8); c.quadraticCurveTo(-2.1, -2.1, 0, -2.2); c.quadraticCurveTo(2.1, -2.1, 2.2, .8); c.closePath(); c.fillStyle = g; c.fill(); c.stroke();
        c.beginPath(); c.moveTo(-2.1, .3); c.quadraticCurveTo(0, .9, 2.1, .3); c.strokeStyle = "#7a3d1c"; c.lineWidth = .7; c.stroke();
    });
    cell(3, 6, () => { c.translate(0, -4); c.fillStyle = "#2c5e33"; c.strokeStyle = "#12301c"; c.lineWidth = .3; c.beginPath(); c.moveTo(-1, .8); c.lineTo(.2, -1); c.lineTo(1, .5); c.closePath(); c.fill(); c.stroke(); c.fillStyle = "#b9f0a8"; c.fillRect(-.2, -.4, .4, .7); });
    cell(4, 6, () => {
        c.translate(0, -4); c.lineWidth = .4; c.strokeStyle = "#16301c";
        const g = c.createLinearGradient(-1.3, 0, 1.3, 0); g.addColorStop(0, "#8fd07a"); g.addColorStop(.4, "#3c8a45"); g.addColorStop(1, "#17472a"); c.fillStyle = g;
        c.beginPath(); c.moveTo(-1.3, 3); c.lineTo(-1.3, -.6); c.quadraticCurveTo(-1.2, -1.6, -.5, -2); c.lineTo(-.5, -3.6); c.lineTo(.5, -3.6); c.lineTo(.5, -2); c.quadraticCurveTo(1.2, -1.6, 1.3, -.6); c.lineTo(1.3, 3); c.closePath(); c.fill(); c.stroke();
        c.fillStyle = "#f4ead0"; c.fillRect(-1.1, .2, 2.2, 1.5); c.fillStyle = "#c98a3c"; c.fillRect(-.45, -4.2, .9, .8);
    });
    cell(5, 6, () => { c.translate(0, -4); // A splinter of a plank, torn at both ends.
        const g = c.createLinearGradient(0, -.7, 0, .7); g.addColorStop(0, "#f3c98a"); g.addColorStop(.55, "#b97a3c"); g.addColorStop(1, "#6b3d1d");
        c.rotate(.5); c.fillStyle = g; c.strokeStyle = "#3a2015"; c.lineWidth = .26; c.lineJoin = "round";
        c.beginPath(); c.moveTo(-2.1, .1); c.lineTo(-1.1, -.15); c.lineTo(-1.5, -.45); c.lineTo(.6, -.5); c.lineTo(2.2, -.2); c.lineTo(1.1, .05); c.lineTo(1.6, .35); c.lineTo(-.9, .4); c.closePath(); c.fill(); c.stroke(); });
    for (let i = 0; i < 5; ++i) cell(6 + i, 6, () => dog(c, i));
    for (let i = 0; i < 3; ++i) cell(11 + i, 6, () => gull(c, i));
    cell(14, 6, () => { const g = c.createLinearGradient(0, -12, 0, 2); g.addColorStop(0, "#f0cf94"); g.addColorStop(.5, "#a9763f"); g.addColorStop(1, "#4d2f19"); c.fillStyle = g; c.fillRect(-11, -12, 22, 16); });
    for (let i = 0; i < 4; ++i) cell(15 + i, 6, () => i < 2 ? cat(c, i) : i === 2 ? cat(c, 2) : gull(c, 3));
    // The tally board of the harbour master.
    cell(19, 6, () => { c.fillStyle = "#8a5526"; c.strokeStyle = "#3a2015"; c.lineWidth = .4; c.fillRect(-1.7, -3.4, 3.4, 4); c.strokeRect(-1.7, -3.4, 3.4, 4); c.fillStyle = "#fff3d2"; c.fillRect(-1.25, -2.9, 2.5, 3.1); c.strokeStyle = "#7d6a54"; c.lineWidth = .28; for (let y = -2.3; y < 0; y += .75) { c.beginPath(); c.moveTo(-.9, y); c.lineTo(.9, y); c.stroke(); } });
    return canvas;
}

// A grey tabby: sitting, washing, walking.
function cat(c, frame) {
    const edge = "#2c2726", light = "#d9d2c6", mid = "#9b928a", dark = "#5b5350";
    c.lineCap = c.lineJoin = "round";
    const fur = path => { const g = c.createLinearGradient(-2, -6, 2, 0); g.addColorStop(0, light); g.addColorStop(.5, mid); g.addColorStop(1, dark); c.fillStyle = g; c.fill(path); c.strokeStyle = edge; c.lineWidth = .38; c.stroke(path); };
    const tail = (...p) => { for (const [s, w] of [[edge, 1.25], [mid, .65]]) { c.beginPath(); c.moveTo(p[0], p[1]); c.quadraticCurveTo(p[2], p[3], p[4], p[5]); c.strokeStyle = s; c.lineWidth = w; c.stroke(); } };
    if (frame === 2) {
        tail(-2.5, -2.6, -4.5, -3, -4.2, -5.6);
        for (const [x, u] of [[-2, -.9], [-1.3, .7], [1.3, -.7], [2, .9]]) for (const [s, w] of [[edge, 1.1], [dark, .55]]) { c.beginPath(); c.moveTo(x, -1.9); c.lineTo(x + u, -.15); c.strokeStyle = s; c.lineWidth = w; c.stroke(); }
        fur(new Path2D("M-2.9-2.8Q-2.6-4 0-3.8Q2.3-4 2.7-3Q2.7-1.7 1-1.6Q-1-1.3-2.4-1.6Q-3-2-2.9-2.8Z"));
    } else { tail(-1.6, -.6, -4, -.4, -3.7, -2.1); fur(new Path2D("M-2.1-.2Q-2.6-2.6-.4-4Q1.1-4.8 1.6-3.6Q2-1.6 1.1-.2Z")); }
    c.save(); c.translate(frame === 2 ? 2.9 : 1, frame === 2 ? -4.2 : -4.9 + .6 * frame); c.rotate(frame === 1 ? .5 : 0);
    fur(new Path2D("M-1.5.2Q-1.6-.8-1.3-2.2L-.5-1.4L.5-1.4L1.3-2.2Q1.6-.8 1.5.2Q.9 1.3 0 1.3Q-.9 1.3-1.5.2Z"));
    c.fillStyle = "#2b4a1f"; c.beginPath(); c.arc(-.55, -.15, .26, 0, 7); c.arc(.6, -.15, .26, 0, 7); c.fill();
    c.fillStyle = "#c56b62"; c.fillRect(-.15, .35, .35, .25);
    c.strokeStyle = dark; c.lineWidth = .25; c.beginPath(); c.moveTo(0, -1.3); c.lineTo(0, -.7); c.stroke();
    c.restore();
}

// A shaggy yard dog: sitting, barking, tail left and right, two strides.
function dog(c, frame) {
    const run = frame > 2, bark = frame === 1, edge = "#3a2015";
    c.lineCap = c.lineJoin = "round";
    const fur = (path, light, mid, dark, y0, y1) => { const g = c.createLinearGradient(-2, y0, 2, y1); g.addColorStop(0, light); g.addColorStop(.5, mid); g.addColorStop(1, dark); c.fillStyle = g; c.fill(path); c.strokeStyle = edge; c.lineWidth = .42; c.stroke(path); };
    const shade = c.createRadialGradient(0, 0, 0, 0, 0, 4.4); shade.addColorStop(0, "#1d100da0"); shade.addColorStop(1, "#1d100d00");
    c.save(); c.scale(1, .35); c.fillStyle = shade; c.fillRect(-5, -5, 10, 10); c.restore();
    const leg = (x, u) => { for (const [s, w] of [[edge, 1.5], ["#b8783e", .85]]) { c.beginPath(); c.moveTo(x, -2.6); c.lineTo(x + u, -.25); c.strokeStyle = s; c.lineWidth = w; c.stroke(); } };
    const wag = frame === 2 ? 1 : -1;
    for (const [s, w] of [[edge, 1.5], ["#e3a862", .85]]) { c.beginPath(); c.moveTo(run ? -3.3 : -2.3, run ? -3.6 : -1.4); c.quadraticCurveTo(-5, -4, -4.7 + .7 * wag, -6); c.strokeStyle = s; c.lineWidth = w; c.stroke(); }
    if (run) { const g = frame === 3 ? 1.5 : -.9; leg(-2.5, -g); leg(-1.7, g); leg(1.8, g); leg(2.6, -g); fur(new Path2D("M-3.7-4Q-3.4-5.4 0-5.2Q3-5.3 3.5-4Q3.5-2.3 1.6-2.1Q-1 -1.8-3-2.2Q-3.9-2.8-3.7-4Z"), "#f0bd78", "#c98745", "#7d4a25", -5, -2); }
    else { leg(1.4, .2); fur(new Path2D("M-2.9-.2Q-3.6-3 -.6-4.7Q1.6-5.8 2.3-4.6Q2.9-2.5 1.2-.2Z"), "#f0bd78", "#c98745", "#7d4a25", -5, 0); leg(.5, .5); }
    c.save(); c.translate(run ? 3.6 : 1.9, run ? -5.6 : -5.9); c.rotate(bark ? -.45 : 0);
    fur(new Path2D("M-1.8-.6Q-1.5-2 .2-1.9Q1.3-1.8 1.6-.8L3.2-.3Q3.5.3 2.8.6L1 .9Q-1 1.5-1.8-.6Z"), "#f4c887", "#cf8d4a", "#8a5229", -2, 1);
    if (bark) { c.fillStyle = "#b53a35"; c.beginPath(); c.moveTo(1, .8); c.lineTo(3, 1.5); c.lineTo(1.2, 1.9); c.closePath(); c.fill(); c.strokeStyle = edge; c.lineWidth = .32; c.stroke(); }
    c.fillStyle = "#6b3b20"; c.beginPath(); c.ellipse(-.9, -.5, .75, 1.35, .35, 0, 7); c.fill(); c.strokeStyle = edge; c.lineWidth = .3; c.stroke();
    c.fillStyle = "#1c0f0c"; c.beginPath(); c.arc(.75, -.85, .28, 0, 7); c.arc(3.1, -.1, .38, 0, 7); c.fill();
    c.restore();
}

function gull(c, frame) {
    c.lineJoin = "round";
    if (frame === 3) {
        // On its feet, wings folded.
        c.strokeStyle = "#e08a22"; c.lineWidth = .4; for (const x of [-.4, .4]) { c.beginPath(); c.moveTo(x, -1.2); c.lineTo(x, 0); c.stroke(); }
        c.fillStyle = "#fbfdfb"; c.strokeStyle = "#46555f"; c.lineWidth = .35;
        c.beginPath(); c.moveTo(-3, -1.6); c.quadraticCurveTo(-1, -3.4, .6, -3.1); c.quadraticCurveTo(.5, -4.9, 1.5, -4.9); c.quadraticCurveTo(2.5, -4.8, 2.2, -3.6); c.quadraticCurveTo(2, -1.1, .2, -1.1); c.quadraticCurveTo(-1.4, -1, -3, -1.6); c.fill(); c.stroke();
        c.fillStyle = "#a9bac2"; c.beginPath(); c.moveTo(-3.2, -1.7); c.quadraticCurveTo(-.8, -3.2, .7, -2.5); c.quadraticCurveTo(-.3, -1.3, -3.2, -1.7); c.fill(); c.stroke();
        c.fillStyle = "#f0a22e"; c.fillRect(2.3, -4.3, 1.1, .5); c.fillStyle = "#1c1a1c"; c.beginPath(); c.arc(1.6, -4.3, .22, 0, 7); c.fill();
        return;
    }
    c.translate(0, -6);
    const lift = [-3, .2, 2.4][frame];
    for (const s of [-1, 1]) {
        c.beginPath(); c.moveTo(0, -.6); c.quadraticCurveTo(s * 2.4, lift * .9 - 1, s * 5.6, lift); c.quadraticCurveTo(s * 2.6, lift * .6 + .8, 0, .8); c.closePath();
        c.fillStyle = s < 0 ? "#ffffff" : "#cfdbe0"; c.fill(); c.strokeStyle = "#46555f"; c.lineWidth = .35; c.stroke();
        c.fillStyle = "#3b444c"; c.beginPath(); c.arc(s * 5.2, lift, .5, 0, 7); c.fill();
    }
    c.beginPath(); c.ellipse(0, .2, 2, .9, 0, 0, 7); c.fillStyle = "#fbfdfb"; c.fill(); c.stroke();
    c.fillStyle = "#f0a22e"; c.fillRect(1.8, 0, .9, .5);
}
