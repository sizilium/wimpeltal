// What a blow leaves behind: holes and splinters where it struck, torn canvas, a
// broken yard, smoke, the pump, the sinking, and afterwards the patches of the carpenter.
// Shots and collisions look alike, see ShipDamage.cs. Places as in ship-model.js.
import { Mesh, M, BONE } from "./ship-model.js";
import { POSE, CREW } from "./ship-people.js";

const { sin, cos, PI, max, min, abs, hypot, floor, exp, atan2 } = Math;
const clamp = (t, a = 0, b = 1) => max(a, min(b, t)), mix = (a, b, t) => a + (b - a) * t;
const ease = t => { t = clamp(t); return t * t * (3 - 2 * t); };
const TILT = .625, BOW = 0, PORT = 1, STERN = 3;

// Every wound has a place of its own: the n-th on the same side lies beside the first.
export function spots(wounds) {
    const count = [0, 0, 0, 0];
    return wounds.map(side => ({ side, n: count[side]++ % 3 }));
}
const key = ({ side, n }) => side + "." + n;
function spotOf(shape, { side, n }) {
    if (side === STERN) return { p: [shape.place(0, 7)[0] - .2, [3.4, -4.2, 0][n], [5.4, 6.5, 9][n]], out: [-1, 0, 0], along: [0, 1, 0], size: 4.6 };
    const s = side === BOW ? [.86, .84, .9][n] : [.52, .33, .68][n], port = side === BOW ? n === 1 : side === PORT, k = port ? -1 : 1;
    const z = side === BOW ? [6.2, 7, 11][n] : [4.6, 5.6, 5][n], a = shape.place(s - .05, z), b = shape.place(s + .05, z), p = shape.place(s, z), l = hypot(b[0] - a[0], b[1] - a[1]) || 1;
    return { p: [p[0], k * p[1], z], out: [(a[1] - b[1]) / l, k * (b[0] - a[0]) / l, 0], along: [(b[0] - a[0]) / l, k * (b[1] - a[1]) / l, 0], size: side === BOW ? 4.9 : 5.3, s, k };
}
const surface = (shape, spot, u, w) => {
    if (spot.s === undefined) return [spot.p[0], spot.p[1] + u, spot.p[2] + w];
    const q = shape.place(clamp(spot.s + u / 74, .02, .985), spot.p[2] + w);
    return [q[0], spot.k * q[1], spot.p[2] + w];
};
const off = (p, d, k) => p.map((v, i) => v + d[i] * k);

// Ends of broken boards that stand out around the hole, one hangs on its last nail.
function buildSplinters(shape, spot) {
    const m = new Mesh(), { out, size } = spot, seed = n => abs(sin(n * 12.9898 + spot.p[0] * 3.1)) * 43758.5453 % 1;
    // Boards lie fore and aft, so they break to the left and right of the hole.
    for (let i = 0; i < 9; ++i) {
        const left = i & 1 ? -1 : 1, h = mix(-.86, .9, i / 8) * size, wide = Math.sqrt(max(.1, 1 - (h / size) ** 2)) * size * 1.5, long = 1.4 + 3.6 * seed(i), lift = .7 + 2 * seed(i + 20);
        const from = off(surface(shape, spot, left * (wide + 1.2), h), out, .35), to = off(surface(shape, spot, left * (wide - long), h + 1.6 * (seed(i + 40) - .5)), out, lift);
        m.next(); m.rod([from, [0, 1, 2].map(k => mix(from[k], to[k], .6) + out[k] * .2), to], t => .86 * (1 - .88 * t * t), i % 3 ? M.shaving : M.pine, 4, false);
    }
    const a = off(surface(shape, spot, size * .9, size * .95), out, .8), b = off(surface(shape, spot, size * 2.1, -size * .5), out, 1.9);
    m.next(); m.beam(a, b, .3, 1.05, M.oak, out);
    return m.pack();
}
// What is left of the yard's end: it swings on its lift.
function buildStump() {
    const m = new Mesh();
    m.next(); m.rod([[0, 0, 0], [0, 0, -15]], t => .95 - .2 * t, M.pine, 7);
    for (let i = 0; i < 4; ++i) { m.next(); m.rod([[.4 * cos(i * 1.6), .4 * sin(i * 1.6), -.3], [.8 * cos(i * 1.6), .8 * sin(i * 1.6), 2.2 + i % 3]], t => .34 * (1 - .9 * t), M.shaving, 3, false); }
    return m.pack();
}
// New boards over the hole, one after the other, each with its nails.
function buildPatch(shape, spot) {
    const m = new Mesh(), { out, size } = spot, board = (a, b, stage, width) => {
        m.at(stage); m.next();
        const points = [0, .25, .5, .75, 1].map(t => off(surface(shape, spot, mix(a[0], b[0], t), mix(a[1], b[1], t)), out, 1.25));
        const rows = [-1, 1].map(s => points.map(p => [p[0], p[1], p[2] + s * width]));
        m.net(rows, M.shaving, (i, j) => [i * 3.4 + stage * 40, j * .9 + .05], spot.k !== -1 && spot.s !== undefined);
        m.net([rows[1], points.map(p => off([p[0], p[1], p[2] + width], out, -1))], M.pine, (i, j) => [i * 3, j], spot.k !== -1 && spot.s !== undefined);
        for (const t of [0, 4]) for (const s of [-.45, .45]) { m.next(); m.ball(off([points[t][0], points[t][1], points[t][2] + s * width], out, .2), .36, M.iron, [1, 1, 1], 3); }
    };
    const w = size * 1.42;
    board([-w, -size * .78], [w * .95, -size * .72], .12, 1.5);
    board([-w * .94, -size * .08], [w, 0], .36, 1.5);
    board([-w, size * .62], [w * .97, size * .66], .6, 1.5);
    board([-w * .62, -size * .95], [-w * .5, size * .95], .84, 1.1);
    return m.pack();
}
function buildPump() {
    const m = new Mesh();
    m.next(); m.lathe([0, 0, 0], [[0, 1.5], [4.4, 1.25]], M.oak, 9);
    for (const h of [.6, 3.5]) { m.next(); m.lathe([0, 0, h], [[0, 1.6], [.5, 1.6]], M.iron, 9); }
    m.next(); m.rod([[0, .4, 3.4], [0, 3, 3.2], [0, 4.2, 2.4]], .55, M.dark, 6);
    m.next(); m.box([0, 0, 5.6], [.5, .5, 1.5], M.dark);
    return m.pack();
}
function buildLever() { const m = new Mesh(); m.next(); m.rod([[-5, 0, 0], [5, 0, 0]], .48, M.pine, 6); for (const s of [-1, 1]) { m.next(); m.rod([[5 * s, -1.4, 0], [5 * s, 1.4, 0]], .36, M.dark, 5); } return m.pack(); }

// The ship's boat, low and round, with two thwarts.
function buildBoat() {
    const m = new Mesh(), at = (s, t, side) => { const w = sin(PI * (.06 + .88 * s)) ** .6; return [mix(-10, 11, s), side * 4.3 * w * sin(min(1, .25 + t) * PI / 2), mix(-1.2, 2.6 + 1.9 * (2 * s - 1) ** 2, t)]; };
    for (const side of [-1, 1]) for (let j = 0; j < 3; ++j) {
        m.next(); m.net([j / 3, (j + 1) / 3 + .02].map(t => Array.from({ length: 11 }, (_, i) => at(i / 10, t, side))), j > 1 ? M.cream : M.oak, (i, k) => [i * 2.1, j + k], side > 0);
        m.next(); m.net([j / 3, (j + 1) / 3].map(t => Array.from({ length: 11 }, (_, i) => off(at(i / 10, t, side), [0, -side * .5, 0], 1))), M.inside, (i, k) => [i * 2.1, j + k], side < 0);
        if (j === 2) { m.next(); m.rod(Array.from({ length: 11 }, (_, i) => at(i / 10, 1, side)), .42, M.dark, 5); }
    }
    for (const x of [-4, 3]) { m.next(); m.box([x, 0, 1.4], [1, 3.7, .35], M.pine); }
    return m.pack();
}
function buildOar() { const m = new Mesh(); m.next(); m.rod([[0, -1, .8], [0, 9, -1.4]], .28, M.pine, 5); m.next(); m.box([0, 10.3, -1.7], [.75, 1.7, .2], M.cream); return m.pack(); }
export function buildDrift(kind) {
    const m = new Mesh();
    if (kind === 0) { m.next(); m.box([0, 0, .3], [6.5, 1.3, .4], M.pine); m.next(); m.rod([[6, .5, .4], [8.4, .9, .6]], t => .7 - .6 * t, M.shaving, 4); }
    else if (kind === 1) { m.next(); m.lathe([-2.6, 0, .6], [[0, 1.8], [1.3, 2.3], [2.6, 2.45], [3.9, 2.3], [5.2, 1.8]], M.oak, 10, [1, 0, 0]); for (const h of [1, 4]) { m.next(); m.lathe([-2.6 + h, 0, .6], [[0, 2.4], [.6, 2.45]], M.iron, 10, [1, 0, 0]); } }
    else { m.next(); m.box([0, 0, .2], [3.2, 1.2, .35], M.oak); m.next(); m.box([1.5, 1.9, .3], [4.4, .6, .3], M.shaving, [[cos(.5), sin(.5), 0], [-sin(.5), cos(.5), 0], [0, 0, 1]]); }
    return m.pack();
}

// Remembers what was patched, as long as the ship is in this match.
export function watchWounds(k, r, time) {
    const now = spots(r.wounds ?? []), names = now.map(key);
    k.patches ??= [];
    k.level ??= now.length;
    for (const old of k.wounds ?? []) if (!names.includes(key(old)) && !k.patches.some(p => key(p) === key(old))) k.patches.push(old);
    k.patches = k.patches.filter(p => !names.includes(key(p)));
    k.wounds = now;
    return now;
}

// The lean of a damaged hull and its going down: { pitch, roll, z }.
export function listing(k, r, step, time) {
    const wounds = k.wounds ?? [], level = wounds.length, last = wounds.at(-1)?.side, port = last === PORT || last === BOW && wounds.at(-1).n === 1 ? 1 : -1;
    const want = level > 1 ? [last === BOW ? -.05 : last === STERN ? .05 : 0, port * (last === 1 || last === 2 ? .15 : .09), -2.7] : level ? [0, .035 * port, -.7] : [0, 0, 0];
    k.list ??= [0, 0, 0];
    want.forEach((v, i) => k.list[i] += (v - k.list[i]) * (step ? min(1, step * .8) : k.listed ? 0 : 1));
    k.listed = true;
    let [pitch, roll, z] = k.list;
    const q = r.sunk ?? 0;
    if (q > 0) {
        const nose = last === STERN ? 1 : -1;
        roll += port * .34 * ease(q / .4);
        pitch += nose * (.16 * ease(q / .35) + .42 * ease((q - .3) / .5));
        z -= 7 * ease(q / .4) + 112 * clamp((q - .3) / .62) ** 1.7;
    }
    // Thrown about by a blow.
    if (k.jolt) {
        const t = time - k.jolt.time, a = k.jolt.force * exp(-2.6 * t);
        if (t > 3 || t < 0) k.jolt = null;
        else { pitch += a * .10 * sin(11 * t) * k.jolt.dir[0]; roll += a * .16 * sin(9 * t) * k.jolt.dir[1]; z += a * 1.6 * sin(13 * t); }
    }
    return { pitch, roll, z };
}

// Parts, men and smoke that belong to the damage. at: from the ship to the scene.
export function damage(r, k, { api, shape, body, mat, parts, figures, soft, time, calm, level: detail, shipParts, team, heading }) {
    const wounds = k.wounds ?? [], ship = parts[0], holes = [], q = r.sunk ?? 0, kind = (r.kind ?? "carrack") + " ";
    const at = p => mat.apply(body, p), shapeAt = (name, w, build) => api.shape("hurt " + name + kind + key(w), () => build(shape, spotOf(shape, w)));
    for (const w of wounds) {
        const s = spotOf(shape, w);
        holes.push(...s.p, s.size);
        parts.push({ shape: shapeAt("split", w, buildSplinters), body, team });
    }
    ship.holes = holes;
    const mending = r.mend > 0 && wounds.length ? wounds.at(-1) : null;
    for (const w of k.patches ?? []) parts.push({ shape: shapeAt("patch", w, buildPatch), body, team });
    if (mending) {
        // The carpenter on a plank that hangs over the side.
        const s = spotOf(shape, mending), beat = floor(time * 3.4) & 1, beside = mending.side === STERN ? 6.5 : mending.n === 1 ? -9.5 : 9.5, q = off(s.p, s.along, beside), edge = s.s === undefined ? q : surface(shape, s, beside, 0), seat = off([edge[0], edge[1], s.p[2] - 2.2], s.out, 3.6);
        parts.push({ shape: shapeAt("patch", mending, buildPatch), body, team, build: r.mend });
        parts.push({ shape: api.shape("stage plank", () => { const m = new Mesh(); m.next(); m.box([0, 0, -.5], [5.5, 1.5, .4], M.pine); return m.pack(); }), body: mat.mul(body, mat.turn(...seat, Math.atan2(s.along[1], s.along[0]))), team });
        for (const u of [-4.8, 4.8]) { const a = off(seat, s.along, u); figures.push({ rope: [at(a), at([a[0] - s.out[0] * 2.5, a[1] - s.out[1] * 2.5, shape.kind.waist + 2])] }); }
        // He leans over to the hole, which stays in view.
        const face = heading + Math.atan2(-s.along[1] - .7 * s.out[1], -s.along[0] - .7 * s.out[0]);
        figures.push({ at: at(seat), ...api.look(face, calm && beat ? POSE.up : POSE.down, 0), near: 4 });
        if (beat && calm && detail) for (let i = 0; i < 3; ++i) { const t = (time * 3.4) % 1; figures.push({ at: at([s.p[0] + (i - 1) * 3 * t, s.p[1] + s.out[1] * (2 + 3 * t), s.p[2] + 3 - 7 * t * t]), column: 5, row: 6, size: .8, turn: i + 5 * t, near: 5 }); }
    }
    if (wounds.length > 1) {
        const mast = shape.kind.masts[0], top = [mast.x + 1.5, -9, mast.height * .86 - 6];
        figures.push({ rope: [at([mast.x, 0, mast.height * .88]), at(top)] });
        parts.push({ shape: api.shape("stump", buildStump), body: mat.mul(body, mat.turn(...top, 0, .14 * sin(time * 1.1) * calm, .22 + .1 * sin(time * 1.5) * calm)), team });
    }
    if (wounds.length > 1 || q) {
        const waist = shape.deck.z, side = (k.list?.[1] ?? 0) > 0 ? 1 : -1;
        if (q < .22 && !mending) {
            // Two men at the pump, and the water goes over the side.
            const stroke = calm ? sin(time * 5.2) : .4, pump = [14, -side * 8.6, waist + .6];
            parts.push({ shape: api.shape("pump", buildPump), body: mat.mul(body, mat.turn(...pump, side < 0 ? 0 : PI)), team });
            parts.push({ shape: api.shape("lever", buildLever), body: mat.mul(body, mat.turn(pump[0], pump[1], pump[2] + 6.6, 0, .32 * stroke)), team });
            for (const s of [-1, 1]) figures.push({ at: at([pump[0] + 6.4 * s, pump[1], waist]), ...api.look(heading + (s > 0 ? PI : 0), POSE.wheel + (s * stroke > 0 ? 1 : 0), CREW), near: 2 });
            // The spout throws with every stroke.
            // One clear jet that tears towards the end, and a few drops beside it.
            if (calm) for (let i = 0, n = detail ? 30 : 12; i < n; ++i) {
                const t = (time * 1.1 + i / n) % 1, thrown = .72 + .28 * sin((time - t / 1.1) * 5.2), loose = (i * .618 % 1 - .5) * 2.2 * t * t;
                const p = at([pump[0] + loose, -side * (12.2 + (9 + 7 * thrown) * t), waist + 4.4 + 5 * thrown * t - 19 * t * t]), y = r.y + TILT * p[1];
                soft.push({ x: r.x + p[0], y: y - p[2], foot: y + 14, size: .75 + 1.1 * t, alpha: (.34 + .4 * thrown) * clamp(t * 12) * (1 - .6 * t), colour: [.74, .93, .98], turn: i * 1.9, seed: i * .37, soft: .35 + .3 * t });
                if (i % 5 === 0) figures.push({ at: [p[0] + 1.6 * loose, p[1], p[2] + .6], column: 0, row: 6, size: .07 + .05 * t, near: 3 });
            }
        }
        // Smoke from the waist. It thins out as the ship goes down.
        const many = detail ? 22 : 9, strong = (mending ? 1 - ease(r.mend / .3) : 1) * (q ? 1.25 : 1) * (1 - ease((q - .5) / .2));
        if (strong > .02) for (let i = 0; i < many; ++i) {
            const t = calm ? (time * .15 + i / many) % 1 : (i + .5) / many, p = at([-9 + 3 * sin(i * 2.4), 3 * cos(i * 4.1), waist + 3]), drift = 46 * t * t + (3 + 7 * t) * sin(time * .5 + i * 2.1);
            soft.push({ x: r.x + p[0] + drift, y: r.y + TILT * p[1] - p[2] - 104 * t ** .9, foot: r.y + TILT * p[1] + 14, size: 3.4 + 13 * t ** .8, alpha: .9 * strong * clamp(t * 9) * (1 - t) ** .8,
                colour: [.24 + .36 * t, .225 + .35 * t, .235 + .35 * t], turn: i * 1.9 + .5 * t, seed: i * .37, soft: .58 + .25 * t });
        }
        if (strong > .02 && calm && detail) for (let i = 0; i < 4; ++i) { const t = (time * .8 + i / 4) % 1, p = at([-4 + 3 * sin(i * 5 + floor(time * .8 + i / 4)), 3 * cos(i * 2), waist + 2 + 15 * t]); figures.push({ at: p, column: 5, row: 6, size: .55 * (1 - t), turn: 9 * t, near: 5 }); }
    }
}

// Going down: the boat rows away, things float up, the water boils.
export function sinking(r, k, { api, mat, parts, figures, rings, time, calm, heading, team, detail }) {
    const q = r.sunk ?? 0;
    if (!q) return;
    const c = cos(heading), d = sin(heading), W = ([x, y, z]) => [c * x - d * y, d * x + c * y, z], seconds = 15 * q, way = (k.list?.[1] ?? 0) > 0 ? -1 : 1;
    const row = clamp((q - .12) / .88), far = 20 + 92 * row, pull = calm ? sin(time * 3.1) : 0, boat = [-10 + 16 * row, way * far, .5 * sin(time * 1.7)], course = heading + way * (PI / 2 - .2);
    if (q > .1) {
        const shift = .5 * max(0, pull), body = mat.turn(...W(boat), course, .05 * pull, .05 * sin(time * 1.9));
        parts.push({ shape: api.shape("boat", buildBoat), body, team });
        for (const s of [-1, 1]) parts.push({ shape: api.shape("oar", buildOar), body: mat.mul(body, mat.turn(-1 + shift, s * 3.4, 2.4, s < 0 ? PI + .5 * pull : -.5 * pull, 0, .1 + .12 * cos(time * 3.1))), team });
        for (const [x, pose] of [[-4, POSE.wheel + (pull > 0 ? 1 : 0)], [3, POSE.wheel + (pull > 0 ? 1 : 0)], [8, POSE.point]]) figures.push({ at: mat.apply(body, [x, 0, -1.4]), ...api.look(course + (x > 6 ? PI : 0), pose, CREW), near: -.6 });
        if (calm && detail) for (let i = 0; i < 4; ++i) { const t = (time * .49 + i / 4) % 1; figures.push({ at: mat.apply(body, [-9 - 12 * t, (i & 1 ? 1 : -1) * (8 - t), -.4]), column: 1, row: 6, size: .45 * (1 - t) }); }
    }
    // Boards, barrels and a hat that nobody fetched.
    for (let i = 0; i < 8; ++i) {
        const t = clamp((q - .25 - .045 * i) / .12), a = i * 2.4 + 1, l = 12 + 5.2 * i + 9 * q;
        if (t <= 0) continue;
        const fade = clamp((1 - q) / .06 + .15 * i, 0, 1), p = [l * cos(a), .8 * l * sin(a) + way * 4, mix(-7, .2, ease(t)) + .5 * sin(time * 1.6 + i) - 4 * (1 - min(1, fade))];
        if (i === 5) figures.push({ at: W([p[0], p[1], p[2] + 1]), column: 2, row: 6, size: .9, turn: .25 * sin(time + i) });
        else parts.push({ shape: api.shape("drift" + i % 3, () => buildDrift(i % 3)), body: mat.turn(...W(p), a + .12 * time, .1 * sin(time * 1.3 + i), .12 * sin(time * 1.7 + i)), team });
    }
    if (q > .3) for (let i = 0; i < 4; ++i) { const age = (seconds * .8 + i * .75) % 3; rings.push({ x: r.x + 5 * sin(i * 3), y: r.y + 3 * cos(i * 5), age: age * .55, heading, size: .5, strength: .8 * (1 - age / 3) }); }
    if (calm) for (let i = 0, n = detail ? 42 : 12; i < n; ++i) {
        // Air and water from every hatch.
        const t = (time * 1.5 + i * .618) % 1, a = i * 2.4, l = (5 + 15 * (i * .37 % 1)) * (.6 + q), boil = ease((q - .25) / .2) * (1 - ease((q - .9) / .1));
        figures.push({ at: W([1.35 * l * cos(a), .62 * l * sin(a), (6 + 9 * (i * .71 % 1)) * 4 * t * (1 - t) * boil]), column: i % 3 ? 0 : 1, row: 6, size: (.26 + .34 * (i * .53 % 1)) * boil * (1 - .5 * t) + .01, near: 2 });
    }
}

// Splinters and spray in the moment of a blow. b: x, y on the map, level, age in seconds.
export function burst(b, age, { r, shape, figures, soft, rings, calm, detail }, wound) {
    const level = b.level, life = level ? 2 : 1.1;
    if (rings && age < 2.4) rings.push({ x: b.x, y: b.y, age: age * (level ? .8 : .55), heading: 0, size: .28 + .12 * level, strength: (.5 + .35 * level) * (1 - age / 2.4) });
    if (age > life || !calm) return;
    // Water and wood fly off beside the hull, at the waterline below the hole.
    const c = cos(r.heading), d = sin(r.heading), x = b.x - r.x, y = (b.y - r.y) / TILT, hole = level && wound ? spotOf(shape, wound) : null;
    const along = hole ? hole.p[0] : clamp(c * x + d * y, -37, 37), beside = hole ? hole.p[1] : c * y - d * x, end = abs(along) > 33;
    const s = beside < 0 ? -1 : 1, out = end ? atan2(d * along, c * along) : atan2(c * s, -d * s), from = end ? [along * 1.08, clamp(beside, -7, 7)] : [along, max(abs(beside) + 1, 11) * s];
    const at = [c * from[0] - d * from[1], d * from[0] + c * from[1]], drops = detail ? 22 + 16 * level : 7 + 5 * level, chips = level * (detail ? 15 : 7), mist = detail ? 16 + 6 * level : 8;
    const fling = (i, a, v, up, pull) => [at[0] + v * age * cos(a), at[1] + v * age * sin(a), up * age - pull * age * age];
    // A torn sheet of spray that falls back, and single drops around it.
    for (let i = 0; i < mist; ++i) {
        const a = out + (i * .618 % 1 - .5) * 2.6, t = age / 1.05, p = fling(i, a, 4 + 15 * (i * .37 % 1), 8 + 30 * (i * .71 % 1) * (1 + .15 * level), 30);
        if (t < 1 && p[2] > -2) soft.push({ x: r.x + p[0], y: r.y + TILT * p[1] - p[2], foot: r.y + TILT * p[1] + 4, size: (1.7 + 2.2 * (i * .53 % 1)) * (1 + 1.5 * t), alpha: .62 * clamp(t * 9) * (1 - t) ** 1.1,
            colour: [.84, .96, 1], turn: i * 1.9, seed: i * .37, soft: .5 + .3 * t });
    }
    for (let i = 0; i < drops; ++i) {
        const a = out + (i * .618 % 1 - .5) * 2.8, p = fling(i, a, 7 + 19 * (i * .37 % 1), 12 + 27 * (i * .71 % 1), 30);
        if (p[2] > -.5) figures.push({ at: p, column: 0, row: 6, size: (.08 + .15 * (i * .53 % 1) ** 2) * clamp(1.4 - .8 * age), near: 1.5 });
    }
    for (let i = 0; i < chips; ++i) {
        const a = out + (i * .618 % 1 - .5) * 2.7, v = 8 + 19 * (i * .29 % 1), up = 9 + 17 * (i * .47 % 1), z = max(.2, 2.5 + up * age - 22 * age * age);
        figures.push({ at: [at[0] + v * min(age, 1.4) * cos(a), at[1] + v * min(age, 1.4) * sin(a), z], column: 5, row: 6, size: (.8 + 1.2 * (i * .71 % 1)) * clamp((life - age) * 2), turn: i + (z > .3 ? 9 * age * (i & 1 ? 1 : -1) : 0), near: 1.5 });
    }
}
