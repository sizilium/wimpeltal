// What belongs to a landing and to stones that miss: the plank at the bow, the fountain
// beside the ship, goods that float where a ship went down. Rules in Landing.cs and SeaSiege.cs.
import { Mesh, M } from "./ship-model.js";
import { buildDrift } from "./ship-damage.js";

const { sin, cos, PI, max, min, hypot, asin, atan2, exp } = Math;
const clamp = (t, a = 0, b = 1) => max(a, min(b, t)), mix = (a, b, t) => a + (b - a) * t;

// Two boards with cleats, along x from 0 to 1. The cleats keep their width when it is stretched.
const LONG = 30;
function buildPlank() {
    const m = new Mesh();
    for (const y of [-1.25, 1.25]) { m.next(); m.box([LONG / 2, y, 0], [LONG / 2, 1.15, .42], M.pine); }
    for (let i = 0; i < 8; ++i) { m.next(); m.box([2.4 + 3.7 * i, 0, .7], [.42, 2.3, .34], M.oak); }
    return m.pack();
}

// The first man ashore drives a pennant into the beach. It stays until the ship is afloat again.
function buildPennant() {
    const m = new Mesh(), n = 10;
    m.next(); m.rod([[0, 0, -2], [0, 0, 23]], t => .62 - .22 * t, M.pine, 6);
    m.next(); m.ball([0, 0, 23.4], .85, M.gold, [1, 1, 1], 5);
    m.next();
    const first = m.n;
    for (let j = 0; j < 3; ++j) for (let i = 0; i <= n; ++i) m.vertex([13, 5.4, 0], [.3, 0, 22.4], i / n, j / 2, M.flag);
    for (let j = 0; j < 2; ++j) for (let i = 0; i < n; ++i) { const a = first + j * (n + 1) + i; m.face(a, a + 1, a + n + 2, a + n + 1); }
    return m.pack();
}

export function plank(r, k, { api, shape, body, mat, parts, figures, rings, time, calm, heading, team }, host) {
    const [sx, sy, sz] = r.beach.at, c = cos(heading), d = sin(heading), u = c * sx + d * sy, v = c * sy - d * sx, side = v < 0 ? -1 : 1;
    // Over the rail beside the stem, its foot on the dry beach. Ship.PlankFeet knows the same two ends.
    const s = .9, rail = shape.place(s, 17), from = mat.apply(body, [rail[0], side * rail[1], 17.4]);
    const foot = [mix(from[0], sx, 1.02), mix(from[1], sy, 1.02), sz + .5];
    const now = api.time;
    k.fell ??= now;
    if (!k.plank) { k.plank = 1; k.fell = now; k.thud = false; }
    const age = calm ? now - k.fell : 9, t = clamp(age / .62), drop = t * t, swing = t < 1 ? 1.25 * (1 - drop) : .09 * exp(-7 * (age - .62)) * Math.abs(sin(17 * (age - .62)));
    const dx = foot[0] - from[0], dy = foot[1] - from[1], dz = foot[2] - from[2], long = hypot(dx, dy, dz) || 1;
    const m = mat.turn(...from, atan2(dy, dx), asin(clamp(dz / long, -1, 1)) + swing);
    parts.push({ shape: api.shape("landing plank", buildPlank), body: m.map((q, i) => i < 3 ? q * long / LONG : q), team });
    if (t >= 1 && !k.thud) { k.thud = true; if (age < 1) host.sound?.("plank", .8, 0); }
    // The plank must lie first, then it takes a moment to run down.
    if (!r.beach.busy || t < 1) { if (t < 1) k.ashore = 0; }
    else if (!k.ashore) k.ashore = now + 2.4;
    const up = k.ashore ? calm ? clamp((now - k.ashore) / .5) : 1 : 0;
    if (up > 0) {
        const l = hypot(sx - from[0], sy - from[1]) || 1, ex = (sx - from[0]) / l, ey = (sy - from[1]) / l, rest = now - k.ashore - .5;
        const shake = calm && rest > 0 ? .13 * exp(-5 * rest) * sin(24 * rest) : 0;
        parts.push({ shape: api.shape("landing pennant", buildPennant), body: mat.turn(sx + 12 * ex - 16 * ey, sy + 12 * ey + 16 * ex, sz + 9 * (1 - up * up), 0, shake, .06), team });
        if (up >= 1 && k.driven !== k.ashore) { k.driven = k.ashore; if (rest < .5) host.sound?.("mallet", .6, 0); }
    }
    if (t < 1 || !calm) return;
    const wet = age - .62;
    if (wet < 1.1) for (let i = 0; i < 16; ++i) {
        const a = i * 2.4, q = 5 + 10 * (i * .618 % 1);
        figures.push({ at: [foot[0] + q * wet * cos(a), foot[1] + q * wet * sin(a), (9 + 9 * (i * .37 % 1)) * wet - 20 * wet * wet], column: i % 4 ? 0 : 1, row: 6, size: .5 - .3 * wet, near: 4 });
    }
    // The beach breaks the swell around the foot of the plank and the stem.
    for (let i = 0; i < 2; ++i) {
        const beat = (time * .42 + i / 2) % 1;
        rings.push({ x: r.x + mix(foot[0], from[0], .6 * i), y: r.y + .625 * mix(foot[1], from[1], .6 * i), age: beat * 1.5, heading, size: .2 + .12 * i, strength: (r.beach.busy ? .75 : .4) * (1 - beat) });
    }
}

// A stone into open water: first a crown, then a narrow column that falls back into its own rings.
export function splash(b, { figures, rings, calm, detail }) {
    const age = b.age;
    for (const [late, size, power] of [[0, .36, 1], [.35, .3, .8], [.9, .24, .55]]) if (age > late && age < late + 2.6) rings.push({ x: b.x, y: b.y, age: 1.05 * (age - late), heading: 0, size, strength: power * (1 - (age - late) / 2.6) });
    if (!calm || age > 2.3) return;
    const crown = detail ? 54 : 18, column = detail ? 70 : 22;
    for (let i = 0; i < crown; ++i) {
        const a = i * 2.39996, q = 13 + 17 * (i * .618 % 1), up = 24 + 17 * (i * .37 % 1), z = up * age - 29 * age * age;
        if (z < -1) continue;
        figures.push({ at: [(3 + q * age) * cos(a), (3 + q * age) * sin(a), z], column: i % 4 ? 0 : 1, row: 6, size: (.42 + .5 * (i * .53 % 1)) * clamp(1.25 - .7 * age), near: 3 });
    }
    const u = age - .1;
    if (u > 0) for (let i = 0; i < column; ++i) {
        const high = i / column, up = (26 + 50 * high) * (.93 + .14 * (i * .71 % 1)), z = up * u - 27 * u * u, a = i * 2.4, wide = (3.8 - 2.6 * high) * (1 + 1.7 * u) * (i * .618 % 1);
        if (z < -1) continue;
        figures.push({ at: [wide * cos(a), wide * sin(a), z], column: i % 3 ? 0 : 1, row: 6, size: (.95 - .45 * high) * clamp(1.5 - .62 * u), near: 2 + 3 * sin(a) });
    }
}

function buildCrate() {
    const m = new Mesh(), e = 2.5;
    m.next(); m.box([0, 0, .5], [e, e, 2.1], M.pine);
    for (const z of [-1.3, 2.3]) for (const s of [-1, 1]) { m.next(); m.box([0, s * e, z], [e + .25, .28, .42], M.dark); m.next(); m.box([s * e, 0, z], [.28, e + .25, .42], M.dark); }
    m.next(); m.rod([[-e, 0, 2.75], [0, .3, 3], [e, 0, 2.75]], .3, M.hemp, 5);
    return m.pack();
}
// Barrels, crates and a board or two, gently turning. In the last seconds they fill with water.
export function crate(r, { api, mat, parts, rings, time, calm, detail, team }) {
    const seed = r.id * .618 % 1, down = clamp((10 - r.left) / 10);
    for (let i = 0; i < r.count + 1; ++i) {
        const board = i === r.count, a = 2.2 * i + 6.3 * seed, far = board ? 11 : r.count > 1 ? 7 : 0, beat = time * (1.1 + .17 * i) + 9 * seed + 2 * i;
        const barrel = (r.good + i) % 3 === 1, tilt = .5 * down;
        parts.push({ shape: api.shape(board ? "drift2" : barrel ? "drift1" : "drift crate", () => board ? buildDrift(2) : barrel ? buildDrift(1) : buildCrate()), team,
            body: mat.turn(far * cos(a + .03 * time * calm), far * sin(a + .03 * time * calm), .1 + .7 * sin(beat) * calm - 7 * down * down, a + .22 * sin(.31 * beat) * calm + .05 * time * calm, .13 * sin(beat + 1) * calm + tilt, .16 * sin(.8 * beat) * calm) });
    }
    if (calm && detail && down < .9) {
        const beat = (time * .31 + seed) % 1;
        rings.push({ x: r.x, y: r.y, age: 1.3 * beat, heading: 0, size: .17, strength: .42 * (1 - beat) });
    }
}

// The order in the dock: a shore, the plank and a sword above it. back: an arrow to the ship instead.
export function landIcon(back = false) {
    const icon = document.createElement("canvas");
    icon.className = "land-icon";
    icon.width = icon.height = 144;
    icon.setAttribute("aria-hidden", "true");
    const c = icon.getContext("2d"), dark = "#341b10";
    const shape = (path, fill, line = 6) => { const p = new Path2D(path); c.lineJoin = "round"; c.lineWidth = line; c.strokeStyle = dark; c.stroke(p); c.fillStyle = fill; c.fill(p); };
    const shade = (x, y, u, v, ...stops) => { const g = c.createLinearGradient(x, y, u, v); stops.forEach((s, i) => g.addColorStop(i / (stops.length - 1), s)); return g; };
    // Sea and beach.
    shape("M6 106Q26 97 44 106T84 106L92 138H6Z", shade(0, 98, 0, 138, "#5fd0c8", "#1c6f7c"), 5);
    shape("M76 138Q86 106 138 99V138Z", shade(80, 100, 120, 138, "#ffe9ab", "#c98e44"), 5);
    // The bow.
    shape("M4 56L58 62Q62 90 42 108H4Z", shade(0, 56, 30, 108, "#c98443", "#6e3a1d"));
    shape("M3 48L64 55L62 66L3 60Z", shade(0, 48, 0, 66, "#fff1bd", "#dca845"), 5);
    c.strokeStyle = "#4b2513"; c.lineWidth = 2.5; c.stroke(new Path2D("M5 74L58 78M5 90L52 93"));
    // The plank.
    shape("M56 64L64 58L112 101L102 108Z", shade(60, 60, 104, 108, "#ffd78a", "#b56c2c"), 5);
    c.strokeStyle = "#6b3719"; c.lineWidth = 3; c.stroke(new Path2D("M69 76L77 70M81 87L89 81M93 97L101 91"));
    if (back) shape("M128 72Q122 26 78 25V8L44 35L78 62V45Q104 46 109 78Z", shade(50, 10, 120, 74, "#fff8c3", "#efa125"), 7);
    else {
        shape("M130 4L137 11L97 64L84 53Z", shade(92, 52, 136, 10, "#8fa2ae", "#ffffff"), 6);
        c.strokeStyle = "#71838e"; c.lineWidth = 2.5; c.stroke(new Path2D("M129 13L93 57"));
        shape("M73 48L102 72L97 79L68 55Z", shade(70, 50, 100, 76, "#fff1ac", "#d08b25"), 5);
        shape("M80 66L87 72L76 86L69 80Z", "#8d3b22", 5);
    }
    return icon;
}
