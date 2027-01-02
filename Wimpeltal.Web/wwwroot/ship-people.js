// The people on a ship and in the yard: the painted settlers of the valley with
// their arms free for work. Every pose is painted once per realm into a sheet.
import { operator, shield } from "./siege-people.js";
import { scale } from "./painted-settler.js";
import { grip } from "./work-arm.js";

const { sin, cos, PI, abs } = Math;
export const CELL = 22, FOOT = [11, 19];
export const COLUMNS = 20, ROWS = 18;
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
// Passengers on deck: three views of each rank, then of the archers, in the last row.
export const aboardCell = (view, kind) => ({ column: 3 * kind + view, row: ROWS - 1 });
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

// Head scarf of a sailor, tied like a pirate's: tight over the skull, a fold above the eyes,
// a knot with two ends. view 0 to the right (knot behind), 1 to the viewer (beside the ear), 2 away.
function scarf(c, view, x, y) {
    const [light, mid, dark, edge] = ["#e8594a", "#c22f2b", "#7d1719", "#2c0d10"];
    c.save(); c.translate(x, y); c.lineJoin = c.lineCap = "round";
    const fill = (path, width = .36) => { c.fill(path); c.strokeStyle = edge; c.lineWidth = width; c.stroke(path); };
    const ends = () => {
        const [kx, ky] = view === 2 ? [0, .9] : view === 1 ? [-2.35, .55] : [-2.35, .7];
        c.fillStyle = mid;
        fill(new Path2D(view === 2 ? "M-.2.9Q-1.6 2-1.7 4.3L-.5 3.7Q-.1 2.3.3 1.1Z" : `M${kx} ${ky}Q-4 1.1-4.7 3L-3.3 3.1Q-2.6 2-2 1Z`));
        c.fillStyle = dark;
        fill(new Path2D(view === 2 ? "M.1.9Q1.3 1.9 1.1 3.7L.2 3.1Q0 2-.3 1.1Z" : `M${kx} ${ky}Q-3.1 2.2-3 4.1L-1.9 3.4Q-1.9 2-1.9 1Z`));
        c.fillStyle = light; const knot = new Path2D(); knot.ellipse(kx, ky, .8, .62, .3, 0, 7); fill(knot);
    };
    if (view < 2) ends();
    const g = c.createLinearGradient(-2, -2.2, 2, 1.4);
    g.addColorStop(0, light); g.addColorStop(.5, mid); g.addColorStop(1, dark);
    c.fillStyle = g;
    fill(new Path2D(view === 2 ? "M-2.35.9Q-2.6-2.2 0-2.3Q2.6-2.2 2.35.9Q0 1.9-2.35.9Z" : "M-2.4.95Q-2.6-2.2 0-2.3Q2.6-2.2 2.4.6Q0 .15-2.4.95Z"));
    // White dots, and the fold above the eyes.
    c.fillStyle = "#fff1e0";
    for (const [u, v] of [[-1.35, -.75], [-.1, -1.55], [1.2, -.85], [.05, -.35]]) { c.beginPath(); c.arc(u, v, .25, 0, 7); c.fill(); }
    if (view < 2) { c.beginPath(); c.moveTo(-2.3, .6); c.quadraticCurveTo(0, -.2, 2.3, .25); c.strokeStyle = dark; c.lineWidth = .28; c.stroke(); }
    else ends();
    c.restore();
}

// An archer on a voyage: a green hood, and the tall bow beside him.
function bowman(c, view) {
    const edge = "#16240f", y = -18.9 * scale, x = (view ? 0 : .35) * scale, hand = view === 2 ? -3.9 : view ? 3.9 : 3.3;
    c.save(); c.lineJoin = c.lineCap = "round";
    const g = c.createLinearGradient(-2.6, -2.6, 2.4, 2); g.addColorStop(0, "#8fbf52"); g.addColorStop(.5, "#4f8433"); g.addColorStop(1, "#274a1e");
    c.fillStyle = g; c.strokeStyle = edge; c.lineWidth = .36;
    const hood = new Path2D(view === 2 ? "M-2.7 2.4Q-3-2.5 0-3Q3-2.5 2.7 2.4Q0 3.5-2.7 2.4Z" : view ? "M-2.8 2.5Q-3.2-2.6 0-3Q3.2-2.6 2.8 2.5L1.9 1.9Q2.1-.9 0-1Q-2.1-.9-1.9 1.9Z" : "M-2.9 2.5Q-4-1.9-.4-3Q2.2-3 2.5-.6Q.2-1 .1 1.9Z");
    c.save(); c.translate(x, y); c.fill(hood); c.stroke(hood); c.restore();
    const bow = new Path2D(`M${hand - .5}-14.6Q${hand + 2.9}-7.4 ${hand - .5}-.3`);
    for (const [colour, w] of [["#2c170d", 1.05], ["#c98a3e", .6]]) { c.strokeStyle = colour; c.lineWidth = w; c.stroke(bow); }
    c.beginPath(); c.moveTo(hand - .5, -14.6); c.lineTo(hand - .5, -.3); c.strokeStyle = "#f2e6c8"; c.lineWidth = .2; c.stroke();
    c.restore();
}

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
        if (crew && pose !== 9) scarf(c, view, (2.22 * bend * (view ? 0 : 1) + (view ? 0 : .35)) * scale, (-18.9 + 2.15 * bend) * scale + .1);
    });

    // The porters of a harbour: they walk and carry like those on the roads, under the scarf of the crew.
    const sailorScarf = (view, up = 0) => scarf(c, view, (view ? 0 : .35) * scale, -18.9 * scale + .1 + up);
    for (let view = 0; view < 3; ++view) for (const pose of AT_EASE) {
        const { column, row } = plainCell(pose, view);
        cell(column, row, () => {
            operator(c, [0, 0], bearings[view], 0, team, 0, hands(pose, view), 0, true);
            sailorScarf(view);
        });
    }
    for (let view = 0; view < 3; ++view) for (let step = 0; step < STEPS; ++step) {
        const way = (step + .01) * STRIDE / STEPS, part = way / STRIDE, boots = [boot(part, view), boot(part + .5, view)], swing = 1.5 * cos(2 * PI * part) * (view ? 0 : 1);
        for (const loaded of [0, 1]) {
            const { column, row } = carrierCell(view, loaded, way), h = loaded ? hands(POSE.carry, view) : [[(view ? -3 : -.4) - swing, -3.7], [(view ? 3 : 1) + swing, -3.7]];
            cell(column, row, () => {
                const up = -.25 * abs(sin(2 * PI * part));
                operator(c, [0, up], bearings[view], 0, team, 0, h, 0, true, false, boots);
                sailorScarf(view, up);
            });
        }
        for (let rank = 0; rank < 5; ++rank) {
            const { column, row } = knightCell(view, rank, way);
            cell(column, row, () => operator(c, [0, -.25 * abs(sin(2 * PI * part))], bearings[view], rank, team, 0, null, 0, false, false, boots));
        }
    }
    for (let view = 0; view < 3; ++view) for (let kind = 0; kind < 6; ++kind) cell(aboardCell(view, kind).column, ROWS - 1, () => {
        if (kind < 5) return operator(c, [0, 0], bearings[view], kind, team, 0, null);
        operator(c, [0, 0], bearings[view], 0, team, 0, hands(POSE.stand, view), 0, true);
        bowman(c, view);
    });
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
    GULL_CELLS.forEach(([i, j], frame) => cell(i, j, () => gull(c, frame)));
    cell(14, 6, () => { const g = c.createLinearGradient(0, -12, 0, 2); g.addColorStop(0, "#f0cf94"); g.addColorStop(.5, "#a9763f"); g.addColorStop(1, "#4d2f19"); c.fillStyle = g; c.fillRect(-11, -12, 22, 16); });
    for (let i = 0; i < 4; ++i) cell(15 + i, 6, () => i < 3 ? cat(c, i) : gull(c, -1));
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

// Gulls. The sheet has little room: four places of a wing beat from the side, and gliding
// towards the viewer and away. Everything between is turned on the screen.
const GULL = .62, GULL_CELLS = [[13, 6], [12, 6], [11, 6], [15, 7], [18, ROWS - 1], [19, ROWS - 1]], BEAT = [0, 1, 2, 1, 0, 3];
// How far the inner and the outer wing are raised.
const WINGS = [[.3, -.1], [.42, .1], [1, .76], [-.25, -.65], [.3, -.1], [.3, -.1]];
const soft = t => { t = Math.min(1, Math.max(0, t)); return t * t * (3 - 2 * t); };
export const sittingGull = (at, flip) => ({ at, column: 18, row: 6, size: GULL, near: 3, flip });
// A round over the water: up from its seat, around the middle, and back. null while it sits.
// seat and middle in map units, way 1 or -1, whole in seconds.
export function flyingGull(seat, middle, t, whole, way = 1, wide = 30) {
    if (!(t > 0 && t < whole)) return null;
    const place = t => {
        const a = way * (3 * PI * t / whole + .3) + (way > 0 ? PI : 0), out = soft(t / 2.4) * soft((whole - t) / 2.6), up = soft(t / 2) * soft((whole - t) / 3.4);
        const goal = [middle[0] + wide * cos(a), middle[1] + .8 * wide * sin(a), middle[2] + 2.5 * sin(1.7 * a)];
        return goal.map((q, i) => seat[i] + (i === 2 ? 2.4 : 0) + (q - seat[i]) * (i === 2 ? up : out));
    };
    const course = t => { const q = place(Math.min(whole, t + .06)), o = place(Math.max(0, t - .06)); return q.map((v, i) => v - o[i]); };
    const p = place(t), [x, y, z] = course(t);
    // It works its way up, glides, beats its wings a few times, and brakes before it sits down.
    // Once it brakes it no longer turns round.
    const brake = soft((t - whole + .9) / .6), beat = t * (t < 2.4 || brake ? 3.3 : 2.7), works = t < 2.4 || brake > 0 || Math.floor(beat) % 5 < 2;
    const rise = z - .625 * y, flip = (t > whole - 1 ? course(whole - 1)[0] : x) < 0, side = brake > 0 || t < .5 || abs(x) > .8 * abs(y);
    const frame = side ? works ? BEAT[Math.floor(beat * 6) % 6] : 0 : y > 0 ? 4 : 5;
    const lean = side ? Math.max(-.6, Math.min(.6, Math.atan2(rise, abs(x)))) * (1 - brake) + .45 * brake : Math.atan2(x, abs(rise)) * (y > 0 ? 1 : -1);
    if (works && side) p[2] -= .35 * sin(2 * PI * beat);
    const [column, row] = GULL_CELLS[frame];
    return { at: [p[0], p[1], p[2] - 8 * GULL], column, row, size: GULL, near: 3, flip: side && flip, turn: side && flip ? -lean : lean };
}

// Painted larger than it is, so that it stays sharp. frame as in GULL_CELLS, -1 sits.
function gull(c, frame) {
    const edge = "#566571", grey = ["#dbe5ea", "#b7c7d1", "#95a8b5"], tip = "#2a2f37";
    c.lineJoin = c.lineCap = "round"; c.lineWidth = .5; c.strokeStyle = edge;
    const paint = (path, fill, line = true) => { c.fillStyle = fill; c.fill(path); if (line) c.stroke(path); };
    const slope = (x0, y0, x1, y1, ...list) => { const g = c.createLinearGradient(x0, y0, x1, y1); list.forEach((q, i) => g.addColorStop(i / (list.length - 1), q)); return g; };
    if (frame < 0) {
        // On its feet, wings folded.
        c.scale(.84, .84);
        for (const x of [-.5, .7]) for (const [q, w] of [[edge, .95], ["#f0a24a", .5]]) { c.beginPath(); c.moveTo(x, -2.4); c.lineTo(x + .1, -.3); c.lineTo(x + .9, -.2); c.strokeStyle = q; c.lineWidth = w; c.stroke(); }
        c.strokeStyle = edge; c.lineWidth = .5;
        paint(new Path2D("M-4.6-3.7L-7.4-2.5L-4-2.5Z"), tip);
        paint(new Path2D("M-5.2-3.1Q-3.4-5.4-.6-5.9Q1.3-6.3 1.6-7.5Q1.7-9.5 3.4-9.5Q5.2-9.4 5.1-7.6Q5-6.4 4.5-5.2Q3.9-2.3.6-2Q-2.2-1.8-5.2-3.1Z"), slope(-1, -9, 2, -2, "#ffffff", "#f6f9f8", "#b9c9d0"));
        paint(new Path2D("M-5.4-3Q-3-5.6.3-5.7Q2.5-5.3 2-4.2Q.2-2.5-5.4-3Z"), slope(-2, -6, 0, -2.5, ...grey));
        c.beginPath(); c.moveTo(-3.4, -3.2); c.quadraticCurveTo(-.4, -3.2, 1.3, -4.2); c.strokeStyle = "#f4f8f9"; c.lineWidth = .38; c.stroke();
        c.strokeStyle = edge; c.lineWidth = .36;
        paint(new Path2D("M4.9-8.2L7.2-7.5Q7.3-6.9 6.7-6.9L4.9-7.1Z"), "#f6b32f");
        c.fillStyle = "#1c1a1c"; c.beginPath(); c.arc(3.9, -8.1, .36, 0, 7); c.fill();
        return;
    }
    c.translate(0, -8); c.scale(.9, .9); c.lineWidth = .36;
    // Forward, to its right, up: seen from above at the slant of the map.
    const face = frame === 4 ? PI / 2 : frame === 5 ? -PI / 2 : 0, see = ([f, s, u]) => [f * cos(face) - s * sin(face), .625 * (f * sin(face) + s * cos(face)) - u];
    const [inner, outer] = WINGS[frame];
    const line = (list, close = true) => { const p = new Path2D(); list.forEach((q, i) => p[i ? "lineTo" : "moveTo"](...see(q))); if (close) p.closePath(); return p; };
    const wing = s => {
        // From the shoulder over the wrist to the tip; f forward, l along the wing.
        const at = (f, l) => { const a = Math.min(l, 4.4), b = Math.max(0, l - 4.4); return [f, s * (.5 + a * cos(inner) + b * cos(outer)), .5 + a * sin(inner) + b * sin(outer)]; };
        const front = [[1.7, 0], [2.1, 1.5], [2.5, 3], [2.65, 4.2], [2.4, 5.2], [1.8, 6.3], [.8, 7.7], [-.4, 9], [-1.7, 10]], rear = [[-2.1, 9.7], [-2, 8.6], [-1.6, 7], [-1.15, 5.4], [-1, 4.4], [-1.2, 3], [-1.6, 1.5], [-1.7, 0]];
        const part = list => line(list.map(q => at(...q))), a = see(at(0, 1)), b = see(at(1, 1)), e = see(at(0, 2));
        const top = s * ((b[0] - a[0]) * (e[1] - a[1]) - (b[1] - a[1]) * (e[0] - a[0])) > 0;
        const p = see(at(1, 0)), q = see(at(0, 10));
        paint(part([...front, ...rear]), top ? slope(...p, ...q, ...grey) : slope(...p, ...q, "#ffffff", "#e3ebee", "#b4c2ca"));
        c.save(); c.clip(part([...front, ...rear]));
        if (top) { c.strokeStyle = "#ffffff"; c.lineWidth = 1.3; c.stroke(line(rear.map(q => at(...q)), false)); }
        paint(part([[1.6, 6.9], [-.2, 11], [-3, 11], [-2.4, 7.9]]), tip, false);
        paint(part([[-.6, 9.1], [-1.1, 9.6], [-1.9, 9.3], [-1.3, 8.8]]), "#f4f8f9", false);
        c.restore(); c.strokeStyle = edge; c.lineWidth = .36; c.stroke(part([...front, ...rear]));
    };
    const body = (from = 0) => {
        if (!from) paint(line([[-2.4, -.5, 0], [-5.2, -1.5, .1], [-5.5, 0, .1], [-5.2, 1.5, .1], [-2.4, .5, 0]]), "#ffffff");
        const round = [[-3, .7, 0], [-1.8, 1.15, 0], [-.4, 1.5, 0], [1, 1.5, .1], [2.3, 1.25, .3], [3.5, 1.35, .5]];
        for (const grown of [.3, -.06]) {
            c.fillStyle = grown > 0 ? edge : slope(-1, -2, .8, 1.8, "#ffffff", "#f8fbfa", "#a9bcc6");
            c.beginPath();
            for (let i = from; i + 1 < round.length; ++i) for (let j = 0; j < 5; ++j) {
                const [f, r, u] = round[i].map((v, k) => v + (round[i + 1][k] - v) * j / 4), [x, y] = see([f, 0, u]);
                c.moveTo(x, y); c.arc(x, y, r + grown, 0, 7);
            }
            c.fill();
        }
        c.lineWidth = .32; if (frame !== 5) paint(line([[4.3, -.5, .7], [6.5, 0, .1], [4.3, .5, .2]]), "#f6b32f");
        c.fillStyle = "#1c1a1c";
        for (const s of frame === 5 ? [] : face ? [-1, 1] : [1]) { const [x, y] = see([3.7, s * (face ? 1 : .75), 1]); c.beginPath(); c.arc(x, y, .3, 0, 7); c.fill(); }
    };
    if (face) { body(); wing(-1); wing(1); } else { wing(-1); body(); wing(1); }
    // The grey back joins the wings, the head lies over it.
    const [x, y] = see([.1, 0, face ? .6 : 1]); c.fillStyle = grey[0]; c.beginPath(); c.ellipse(x, y, face ? 1.5 : 1.75, face ? 1.25 : .62, 0, 0, 7); c.fill();
    if (face) body(4);
}
