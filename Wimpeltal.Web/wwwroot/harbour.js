// The harbour: a storehouse on the shore, a jetty with its crane, and on the jetty
// every good that really lies there. Nothing appears out of thin air: goods hang on
// the crane, lie in a stack or are carried by somebody.
// The jetty stands in the directions of the ship at the berth: u towards its bow,
// v from the ship to the land. The storehouse always faces the viewer.
import { Mesh, M } from "./ship-model.js";
import { mat } from "./ship.js";
import { POSE, CREW, PLAIN, REST, carrierCell, knightCell, flyingGull, sittingGull } from "./ship-people.js";
import { createCards, plane } from "./sea-cards.js";
import { ART } from "./sea-art.js";

const { sin, cos, PI, max, min, abs, hypot, floor, ceil, round, atan2, acos } = Math;
const clamp = (t, a = 0, b = 1) => max(a, min(b, t));
const mix = (a, b, t) => a + (b - a) * t;
const ease = t => { t = clamp(t); return t * t * (3 - 2 * t); };
const TILT = .625, DECK = 7, FRONT = 21, BACK = 50, LEFT = -48, RIGHT = 48;
const CRANE = [14, 27], PIVOT = DECK + 21, JIB = 27, SHORE = [14, 41], GATE = [14, BACK - 1];
// Where a ship breaks into the jetty: along the edge between the bollards, clear of stacks and people.
const BREAKS = [[-32.5, -15.5], [28, 38.5]], PILES = Array.from({ length: 7 }, (_, i) => -45 + 14.8 * i);
// Places for the goods: three rows on both sides of the lane to the crane.
const TOWER = [-13, -9], FLOOR = 53;
const PLACES = [-16, -22, 31, -28, 37, -34, 43, -40].flatMap(u => [46, 40, 34].map(v => [u, v])), LAYER = 4.8;


// ---- What never moves ----
// The flag of the realm on the gable of the storehouse.
function buildFlag() {
    const m = new Mesh();
    m.next(); m.rod([[0, 0, 0], [0, 0, 15]], .5, M.pine, 6); m.next(); m.ball([0, 0, 15.4], .9, M.gold, [1, 1, 1], 4);
    m.next(); const n = 12, first = m.n;
    for (let j = 0; j < 3; ++j) for (let i = 0; i <= n; ++i) m.vertex([12, 5.6, 0], [.6, 0, 12], i / n, j / 2, M.flag);
    for (let j = 0; j < 2; ++j) for (let i = 0; i < n; ++i) { const a = first + j * (n + 1) + i; m.face(a, a + 1, a + n + 2, a + n + 1); }
    return m.pack();
}

// The bare jetty. Painted it is a picture, this solid casts its shadow.
function buildQuay() {
    const m = new Mesh(), middle = (FRONT + BACK) / 2, deep = (BACK - FRONT) / 2;
    for (const u of PILES) for (const v of [FRONT + 1.6, middle, BACK - 2]) { m.next(); m.rod([[u, v, -5], [u, v, DECK - .8]], 1.35, M.dark, 7); }
    m.next(); m.box([0, middle, DECK - .6], [RIGHT, deep + .6, .7], M.pine);
    return m.pack();
}

// The way from the jetty to the storehouse, over water and beach.
function buildWay(length, rise) {
    const m = new Mesh(), z = x => DECK - .3 + rise * ease(x / length);
    for (const y of [-4.4, 4.4]) for (let i = 0; i < 4; ++i) { const a = length * i / 4, b = length * (i + 1) / 4; m.at(.55 + .05 * i); m.next(); m.beam([a, y, z(a) - .9], [b, y, z(b) - .9], .6, .6, M.oak); }
    for (let i = 0; i < length / 13; ++i) for (const y of [-4.4, 4.4]) { const x = 4 + 13 * i; m.at(.5 + .03 * i); m.next(); m.rod([[x, y, x < length * .5 ? -4 : z(x) - 5], [x, y, z(x) - .5]], .9, M.dark, 6); }
    for (let i = 0; i < length / 2.7; ++i) { const x = 1.3 + 2.7 * i; m.at(.7 + .2 * x / length); m.next(); m.box([x, .4 * sin(i * 2.3), z(x)], [1.22, 5.3, .42], M.pine, undefined, .1); }
    // A rope along one side.
    m.at(.92); for (let i = 0; i <= 2; ++i) { const x = 3 + (length - 6) * i / 2; m.next(); m.rod([[x, -5.4, z(x)], [x, -5.4, z(x) + 5.4]], .45, M.oak, 5); if (i) { const a = 3 + (length - 6) * (i - 1) / 2; m.line([a, -5.4, z(a) + 5], [x, -5.4, z(x) + 5], .3, M.hemp, 1); } }
    return m.pack();
}

// Two who meet on a narrow way pass close beside each other: each steps to his right in time, and back into the middle.
const MEET = 17;
function makeRoom(people, wide, step) {
    for (const { w, at, to } of people) {
        const a = atan2(to[1] - at[1], to[0] - at[0]);
        const meets = people.some(o => o.w !== w && hypot(o.at[0] - at[0], o.at[1] - at[1]) < MEET && cos(atan2(o.to[1] - o.at[1], o.to[0] - o.at[0]) - a) < .2);
        const goal = meets ? [-wide * sin(a), wide * cos(a)] : [0, 0], off = w.off ??= [0, 0], gap = hypot(goal[0] - off[0], goal[1] - off[1]), part = gap > 0 ? min(1, 9 * step / gap) : 0;
        w.off = off.map((v, i) => v + (goal[i] - v) * part);
    }
}
const beside = (at, off) => [at[0] + off[0], at[1] + off[1], at[2]];

// Planks from a to b, `wide` across, with the thickness of their edge.
function board(art, a, b, wide) {
    const dx = b[0] - a[0], dy = b[1] - a[1], l = hypot(dx, dy) || 1, n = [-dy / l * wide / 2, dx / l * wide / 2], d = b.map((v, i) => v - a[i]), f = n[1] < 0 ? -1 : 1, part = [.02, min(1, .02 + l / 46)];
    art.strip("beam", [a[0] + f * n[0], a[1] + f * n[1], a[2] - .5], [b[0] + f * n[0], b[1] + f * n[1], b[2] - .5], 1.2, { crop: part, shade: .8 });
    art.flat("bridge", [a[0] - n[0], a[1] - n[1], a[2]], d, [2 * n[0], 2 * n[1], 0], { crop: part, near: .3 });
}

// ---- What moves ----
const places = new Map();
const SPEED = 10;       // of somebody walking, in units per second: a little slower than on the roads

function open(id, stock) {
    const s = { stacks: PLACES.map(() => []), walkers: [], crane: 0, luff: 0, hook: DECK + 15, wheel: 0, lift: -1, seen: 0, gulls: [0, 0], looks: [false, true], left: -99, tick: -9 };
    stock.forEach((n, good) => { for (let i = 0; i < n; ++i) put(s, good); });
    places.set(id, s);
    return s;
}
// Where the man at the crane stands. The crane itself reaches these piles, all others are carried over.
const HAND = [SHORE[0] - 4, SHORE[1] - 1, DECK];
const NEAR = PLACES.map((q, i) => i).filter(i => PLACES[i][0] > 20 && hypot(PLACES[i][0] - CRANE[0], PLACES[i][1] - CRANE[1]) < 26.5), close = i => NEAR.includes(i);
const before = i => [PLACES[i][0], PLACES[i][1] - 3.5, DECK];
// Between the rows of goods: along his row, over at the end of the goods, along the other row.
function route(a, b) {
    const u = max(a[0], b[0]) < -10 ? -11 : min(a[0], b[0]) > 26 ? 26 : HAND[0];
    return [a, [u, a[1], DECK], [u, b[1], DECK], b];
}
const length = way => way.reduce((n, q, i) => i ? n + hypot(q[0] - way[i - 1][0], q[1] - way[i - 1][1]) : 0, 0);
// The place on the way after so many units, and where it leads next.
function along(way, far) {
    for (let i = 0; i + 1 < way.length; ++i) {
        const l = hypot(way[i + 1][0] - way[i][0], way[i + 1][1] - way[i][1]);
        if (far < l) return { at: way[i].map((q, k) => mix(q, way[i + 1][k], far / l)), to: way[i + 1] };
        far -= l;
    }
    return { at: way.at(-1) };
}
// The next free place for a good: beside its like, never on top of another kind if possible. near: 1 at the crane, -1 away from it.
function spot(s, good, near = 0) {
    let best = -1, most = -1e9;
    s.stacks.forEach((stack, i) => {
        if (near && close(i) !== near > 0) return;
        const held = s.kept?.place === i ? 1 : 0, high = stack.length + held;
        if (high > 2 && near < 1) return;
        const like = PLACES.reduce((n, [u, v], j) => n + (j !== i && abs(u - PLACES[i][0]) < 7 && abs(v - PLACES[i][1]) < 7 && s.stacks[j].includes(good) ? 1 : 0), 0);
        const score = (high > 2 ? -200 * high : high === 2 ? -50 : 0) + (high === 1 ? stack[0] === good ? 20 : -14 : 0) + 5 * like + (close(i) ? 8 : 0) - .3 * i;
        if (score > most) { most = score; best = i; }
    });
    return max(near > 0 ? NEAR[0] : 0, best);
}
const spotAt = (s, i, high = s.stacks[i].length) => [...PLACES[i], DECK + LAYER * high];
function put(s, good, i = spot(s, good)) { s.stacks[i].push(good); return i; }
// The pile with a good, the topmost piece first.
function find(s, good, near = 0) {
    let best = -1, top = -1;
    s.stacks.forEach((stack, i) => {
        if (near && close(i) !== near > 0) return;
        const at = stack.lastIndexOf(good), score = (at >= 0 && at === stack.length - 1 ? 10 : 0) + stack.length;
        if (at >= 0 && score > top) { top = score; best = i; }
    });
    return best;
}
function take(s, good, i = find(s, good)) {
    const at = i < 0 ? -1 : s.stacks[i].lastIndexOf(good);
    if (at < 0) return null;
    s.stacks[i].splice(at, 1);
    return spotAt(s, i, at);
}
// For the crane. What lies too far away trades places with a piece within reach.
function hoist(s, good) {
    let i = find(s, good, 1);
    if (i < 0) {
        const far = find(s, good, -1);
        i = NEAR.reduce((a, b) => s.stacks[b].length > s.stacks[a].length ? b : a);
        if (far >= 0) {
            const pile = s.stacks[far], at = pile.lastIndexOf(good), other = s.stacks[i].pop();
            if (other === undefined) pile.splice(at, 1); else pile[at] = other;
        } else s.stacks[i].pop();
        s.stacks[i].push(good);
    }
    return take(s, good, i);
}
const counted = new Uint8Array(64);
function tally(s) {
    counted.fill(0);
    for (const stack of s.stacks) for (const good of stack) ++counted[good];
    return counted;
}

// r: id, x, y (the berth at sea level), heading of the ship there, house [x, y, z] on
// the ground from there, team, raise, staffed, stock by good, ship: number of the
// docked ship, settlers aboard, lift: good at the crane, way 0 to 1, aboard.
export function assembleHarbour(r, { api, time, step, calm }) {
    const h = r.heading, c = cos(h), d = sin(h), team = r.team ?? 0, raise = r.raise ?? 1, done = raise >= 1, up = done ? 2 : raise, house = r.house;
    const side = -d * house[0] + c * house[1] < 0 ? -1 : 1, W = ([u, v, z]) => [c * u - d * v * side, d * u + c * v * side, z];
    const home = mat.turn(0, 0, 0, h);
    for (let i = 4; i < 7; ++i) home[i] *= side;
    const parts = [], figures = [], soft = [], part = (key, build, more = {}) => { const p = { shape: api.shape(key, build), body: home, team, ...more }; parts.push(p); return p; };
    const place = (p, turn = 0) => mat.turn(...W(p), h + turn * side);
    const art = createCards(() => api.painted("art/sea-stages.webp")), shown = (from, to = from + .12) => done ? 1 : clamp((raise - from) / (to - from));
    // Somewhere between two places of the jetty.
    const between = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t), good = n => "good" + (ART["good" + n] ? n : 30);
    const hurt = done ? min(2, r.damage ?? 0) : 0, mend = hurt ? r.mend ?? 0 : 0, worn = (hurt || r.burning) && !!api.painted("art/sea-stages.webp");
    art.house("store", [house[0], house[1] + 11, house[2]], { raise, burning: r.burning, hurt: hurt > 1 && mend < .9 ? 1 : 0, base: house[2] });
    if (done && !r.burning) part("flag", buildFlag, { body: mat.turn(house[0] - 1.6, house[1] + 11, house[2] + 45.5), wave: true, wind: [.93, .36, .75] });
    // The lookout behind the storehouse. Somebody stands on it as long as knights keep guard inside,
    // in the armour of the best of them, and looks along the coast or out to sea.
    const tower = [house[0] + TOWER[0], house[1] + 11 + TOWER[1], house[2]], built = r.burning ? raise : done ? 1 : clamp((raise - .55) / .4);
    if (built > 0) {
        art.stand("tower", tower, { base: house[2], shown: built, warm: r.burning ? 2 : 0 });
        if (done && !r.burning && r.guard) {
            art.stand("parapet", tower, { near: 3, base: house[2], cast: false });
            const turn = calm * floor(time / 7 + r.id) % 4, gaze = [.5, 1.1, .5, 2.2][turn] * PI / 1.4, { row: view, flip } = api.look(gaze, POSE.stand);
            figures.push({ at: [tower[0] + 2 * calm * sin(floor(time / 7 + r.id) * 2.4), tower[1], tower[2] + FLOOR], near: 1.6, flip, ...knightCell(view, r.guard - 1, 0) });
        }
    }
    const laid = r.burning ? raise / .6 : done ? 1 : (raise - .55) / .4;
    const quay = laid > .5 ? part("quay", buildQuay, { ghost: true }) : null;
    // Piles first, then the beams on them, then the planks from one end to the other.
    if (!done && !r.burning) PILES.forEach((u, i) => {
        if (raise > .08 + .04 * i) for (const v of [BACK - 2, FRONT + 1.6]) { const [x, y] = W([u, v, 0]); art.flat("pile", [x - 1.35, y, DECK - 1], [2.7, 0, 0], [0, 0, -DECK - 3], { crop: [0, 1, 0, .71], near: -1.5 }); }
        if (raise > .32 + .03 * i) art.strip("beam", W([u, FRONT, DECK - .8]), W([u, BACK, DECK - .8]), 1.9, { crop: [.1, .6], near: -1 });
    });
    if (!done && !r.burning && raise > .5) for (const v of [FRONT + .5, BACK - .5]) art.strip("beam", W([LEFT, v, DECK - .6]), W([RIGHT, v, DECK - .6]), 1.9, { near: -.9 });
    if (laid > 0) {
        // Its surfaces: the planks, and whichever edges face the viewer.
        const edges = [[[LEFT, FRONT - .9], [RIGHT, FRONT - .9], [0, -1]], [[LEFT, BACK + .6], [RIGHT, BACK + .6], [0, 1]], [[LEFT, FRONT], [LEFT, BACK], [-1, 0]], [[RIGHT, FRONT], [RIGHT, BACK], [1, 0]]];
        const deck = [W([0, FRONT, DECK]), W([9, FRONT, DECK]), W([0, BACK, DECK])], name = "quay" + (round(h * 3 / PI) + 12) % 6;
        const planes = [plane(...deck), ...edges.filter(([, , [a, b]]) => W([a, b, 0])[1] > .2).map(([a, b]) => plane(W([...a, 0]), W([...b, 0]), W([...a, 9])))];
        // Only what lies before (1) or behind (-1) a line across the jetty.
        const until = (u, way) => plane(...deck, [0, 9, 0].map(at => 400 * way * (at - u)));
        if (laid < 1) art.paint(name + (worn ? "x" : ""), [0, 0, 0], planes, { near: -.4, clip: until(mix(LEFT - 3, RIGHT + 3, laid), 1) });
        else if (hurt === 1 && worn) { art.paint(name + "x", [0, 0, 0], planes, { near: -.4, clip: until(6, 1) }); art.paint(name, [0, 0, 0], planes, { near: -.4, clip: until(6, -1) }); }
        else art.paint(name + (worn && (hurt || raise < .9) ? "x" : ""), [0, 0, 0], planes, { near: -.4 });
    }
    // The way ends at the wall of the storehouse.
    const hu = c * house[0] + d * house[1], hv = (-d * house[0] + c * house[1]) * side, long = hypot(hu - GATE[0], hv - GATE[1]) || 1, reach = max(14, round((long - 17) / 3) * 3), slope = round(max(-5, house[2] + 1 - DECK) / 2) * 2;
    const turn = atan2(hv - GATE[1], hu - GATE[0]), door = [GATE[0] + reach * cos(turn), GATE[1] + reach * sin(turn), DECK + slope];
    const on = (x, y, z = 0) => W([GATE[0] + x * cos(turn) - y * sin(turn), GATE[1] + x * sin(turn) + y * cos(turn), DECK - .3 + slope * ease(x / reach) + z]);
    part(`way${reach} ${slope}`, () => buildWay(reach, slope), { body: place([...GATE, 0], turn), build: up, ghost: true });
    const near = on(0, 1)[1] > on(0, -1)[1] ? 1 : -1, way = shown(.55, .9);
    if (way > 0) for (let i = 0, n = ceil(reach / 13); i <= n; ++i) for (const y of [-near, near]) {
        // Posts as long as the water is deep, short ones on the land.
        const x = min(reach - 2, 3 + 13 * i), q = on(x, 4.3 * y, -.6), tall = x < reach * .5 ? q[2] + 4 : 5.5;
        art.flat("pile", [q[0] - 1.35, q[1], q[2]], [2.7, 0, 0], [0, 0, -tall], { crop: [0, 1, 0, min(1, tall / 14)], near: -.5 });
    }
    for (let i = 0, n = max(2, ceil(reach / 12)); i < n * way; ++i) {
        const a = reach * i / n, b = reach * (i + 1) / n, p = on(a, 5.2 * side), q = on(b, 5.2 * side), o = on(a, -5.2 * side), from = floor((a + b) / 124), part = [max(0, a / 62 - from), min(1, b / 62 - from)], edge = [on(a, 5.3 * near, -.7), on(b, 5.3 * near, -.7)];
        // On land the planks lie behind the flag of the house and the carriers waiting there.
        const back = -26 * ease(1.4 * b / reach);
        art.strip("beam", ...edge, 1.9, { crop: part, shade: .8, near: back });
        art.flat("bridge", o, [q[0] - p[0], q[1] - p[1], q[2] - p[2]], [p[0] - o[0], p[1] - o[1], p[2] - o[2]], { crop: part, near: back });
    }
    if (way === 1) for (let i = 0; i <= 2; ++i) {
        // A rope along the side away from the viewer.
        const x = 3 + (reach - 6) * i / 2, before = 3 + (reach - 6) * (i - 1) / 2, y = -near * 5;
        art.strip("beam", on(x, y, 0), on(x, y, 6), 1.3, { crop: [.3, .42] });
        if (i) for (let j = 0; j < 4; ++j) { const at = t => on(mix(before, x, t), y, 5.2 - 6 * t * (1 - t)); art.strip("rope", at(j / 4), at((j + 1) / 4), .9, { crop: [0, .2] }); }
    }
    // After a heavy blow the crane is snapped off, until the carpenter has set up a new one.
    const wreck = hurt > 1 && worn && mend < .6, fresh = hurt > 1 && !wreck ? .3 : 0;
    if (wreck) { art.stand("stump", W([...CRANE, DECK])); art.stand("fallen", W([1, 32, DECK]), { near: .5 }); }
    else if (raise > .9) art.stand("mast", W([...CRANE, DECK]), { shown: shown(.9, 1), warm: fresh });
    if (raise > .87) {
        for (const u of [-41, -9, 41]) art.stand("bollard", W([u, FRONT + 3, DECK]));
        art.stand("coil", W([-3, FRONT + 7, DECK]), { near: .4 });
        art.strip("ladder", W([24.2, FRONT - 1.5, DECK + 2.4]), W([24.2, FRONT - 1.5, -4]), 4.4, { crop: [0, .42] });
        const light = W([RIGHT - 2.2, BACK - 3, DECK]), flame = 1 + .07 * calm * (sin(time * 7.3) + sin(time * 11.9));
        art.stand("lantern", light);
        if (done && !r.burning) for (const [size, alpha] of [[13, .22], [5, .42]]) soft.push({ x: r.x + light[0] - 4.6, y: r.y + TILT * light[1] - light[2] - 13.2, foot: r.y + TILT * max(0, light[1]) + 3, size: size * flame, alpha, colour: [1, .74, .34], glow: true, soft: 1 });
        art.stand("rack", W(abs(d) < .3 ? [LEFT + 8, 31, DECK] : [LEFT + 2.5, 40, DECK]), { size: abs(d) < .3 ? .6 : .8 });
    }

    let s = places.get(r.id);
    const stock = r.stock ?? new Array(32).fill(0);
    if (!s || time - s.seen > 3) s = open(r.id, stock.map((n, g) => n - (r.lift === g && r.aboard ? 1 : 0)));
    s.seen = time;
    const landing = !done && r.ship && r.shore ? r.lift ?? -1 : -1, lift = done && r.ship ? r.lift ?? -1 : -1, p = lift < 0 ? 0 : r.way ?? 0;

    // ---- A new good at the crane ----
    if (lift !== s.lift || lift >= 0 && (s.aboard !== r.aboard || p < s.way - .2)) {
        if (s.lift >= 0) { if (!s.aboard && s.kept) { put(s, s.lift, s.kept.place); } s.tick = time; }
        s.kept = null;
        if (lift >= 0) {
            if (r.aboard) s.from = hoist(s, lift);
            else { s.kept = { place: spot(s, lift, 1) }; s.from = spotAt(s, s.kept.place); }
        }
    }
    s.lift = lift; s.aboard = r.aboard; s.way = p;
    if (r.ship !== s.ship) { if (s.ship && !r.ship) s.left = time; s.docked = time; s.ship = r.ship; s.settlers = r.settlers; s.knights = r.knights; s.rank = r.rank; }

    const man = (at, a, pose, row = 0, more = {}) => figures.push({ at: W(at), ...api.look(h + a * side, pose, row), ...more });
    const carry = (what, at, a, lowered = 0) => art.stand(good(what), W([at[0] + 3.4 * cos(a), at[1] + 3.4 * sin(a), at[2] + 5.4 - lowered]), { size: .8, near: 1.4 });
    // On foot like everybody on the roads, in step with the way behind him. rank: a knight.
    const walk = (at, to, good, way, rank = -1) => {
        const a = atan2(to[1] - at[1], to[0] - at[0]), { row: view, flip } = api.look(h + a * side, POSE.walk);
        figures.push({ at: W(at), flip, ...(rank < 0 ? carrierCell(view, good >= 0, way) : knightCell(view, rank, way)) });
        if (good >= 0) carry(good, at, a);
    };

    // ---- Landing on a free shore: everything goes over planks to the site ----
    if (!done && r.ship && r.shore && (raise < .35 || landing >= 0 || r.founder >= 0 || s.porters?.length)) {
        const local = ([x, y, z]) => [c * x + d * y, (-d * x + c * y) * side, z], shore = local(r.shore), site = local(house), from = [clamp(shore[0], -12, 22), 14.5, 11];
        const a = atan2(shore[1] - from[1], shore[0] - from[0]), long = max(12, round(hypot(shore[0] - from[0], shore[1] - from[1]) / 6) * 6);
        const out = calm ? ease((time - (s.docked ?? -9)) / 1.6) : 1, foot = [from[0] + long * out * cos(a), from[1] + long * out * sin(a), mix(from[2], shore[2] + 1, out)];
        const pitch = atan2(shore[2] + 1 - from[2], long);
        board(art, W([foot[0] - long * cos(pitch) * cos(a), foot[1] - long * cos(pitch) * sin(a), foot[2] - long * sin(pitch)]), W(foot), 7);
        for (let i = 1; out === 1 && i * 15 < long - 6; ++i) {
            const t = i * 15 / long, tall = round(mix(from[2], shore[2], t));
            const top = between(from, foot, t), b = s => [top[0] - s * sin(a), top[1] + s * cos(a), top[2]];
            for (const s of [-1, 1]) art.strip("beam", W([...b(3 * s).slice(0, 2), top[2] - .6]), W([...b(4.2 * s).slice(0, 2), top[2] - tall - 2]), 1.3, { crop: [0, .3], near: -.6 });
        }
        // Two stakes in the sand hold the ship.
        for (const [e, u] of [[-1, -28], [1, 38]]) {
            const at = [shore[0] - e * 13 * sin(a) + 4 * cos(a), shore[1] + e * 13 * cos(a) + 4 * sin(a), shore[2]], near = (at[0] - shore[0]) * e < 0 ? [10 - u, 13, 14] : [u, 13, 14];
            art.stand("post", W(at), { size: .62 });
            if (out === 1) figures.push({ rope: Array.from({ length: 7 }, (_, i) => { const t = i / 6; return W([mix(at[0], near[0], t), mix(at[1], near[1], t), mix(at[2] + 3.4, near[2], t) - (8 + sin(time)) * t * (1 - t)]); }) });
        }
        s.porters ??= [];
        if (landing >= 0 && (landing !== s.landing || (r.way ?? 0) < s.landed - .2) && calm && s.porters.length < 5) s.porters.push({ good: landing, go: 0 });
        s.landing = landing; s.landed = r.way ?? 0;
        const near = atan2(shore[1] - site[1], shore[0] - site[0]), way = [[from[0], 4, 6.5], from, [...foot.slice(0, 2), shore[2] + 1.2], [site[0] + 15 * cos(near), site[1] + 15 * sin(near), site[2]]];
        const people = [];
        for (const w of s.porters) {
            w.go += step * SPEED;
            const path = w.home ? way.slice().reverse() : way;
            let left = w.go, i = 0, l = 0;
            for (; i < 3; ++i) { l = hypot(path[i + 1][0] - path[i][0], path[i + 1][1] - path[i][1]); if (left < l) break; left -= l; }
            if (i > 2) { if (w.home) w.done = true; else { w.home = true; w.go = 0; } continue; }
            people.push({ w, at: [0, 1, 2].map(k => mix(path[i][k], path[i + 1][k], left / l)), to: path[i + 1], good: w.home ? -1 : w.good, way: w.go });
        }
        s.porters = s.porters.filter(w => !w.done);
        // The knight and then the builder come over the same plank.
        if (r.founder >= 0) {
            const path = [...way.slice(0, 3), shore], far = length(path) * min(.999, r.founder), { at, to } = along(path, far);
            if (to) people.push({ w: s.founder ??= {}, at, to, good: -1, way: far, rank: r.who });
        }
        makeRoom(people, 3, step);
        for (const { w, at, to, good, way, rank } of people) walk(beside(at, w.off), beside(to, w.off), good, way, rank);
    }

    // ---- What the carriers of the island bring and fetch goes on foot ----
    // Everybody comes out of the storehouse and goes back into it: over the way, then straight
    // across the jetty and along between the rows of goods.
    const flat = ([x, y, z]) => [c * x + d * y, (-d * x + c * y) * side, z], ahead = W(door)[1] > house[1] + 11;
    const inland = [flat(ahead ? [house[0], house[1] + 12, house[2]] : [mix(W(door)[0], house[0], .6), mix(W(door)[1], house[1], .6), house[2]]),
        ...[1, .75, .5, .25, 0].map(q => flat(on(reach * q, 0, .3)))];
    const lane = ([u, v]) => { const row = v > 42 ? 43 : 37; return [...inland, [GATE[0], row, DECK], [u, row, DECK]]; };
    // One after the other through the door and over the plank, never on each other's heels.
    const queue = gate => { const at = max(time, s[gate] ?? 0); s[gate] = at + 1.4; return at - time; };
    // At the crane they keep a store of what it needs, and room when it unloads.
    const moving = s.walkers.filter(w => w.goal >= 0).length;
    if (done && lift >= 0 && calm && step && moving < 2 && time > (s.moved ?? 0)) {
        const room = NEAR.reduce((n, i) => n + 3 - s.stacks[i].length, 0) - moving;
        const from = r.aboard ? room > 1 ? s.stacks.findIndex((stack, i) => !close(i) && stack.length && find(s, stack.at(-1), 1) < 0) : -1 : room < 7 ? NEAR.find(i => s.stacks[i].length > 1) ?? -1 : -1;
        if (from >= 0) {
            const what = s.stacks[from].at(-1), goal = spot(s, what, r.aboard ? 1 : -1);
            s.walkers.push({ good: what, place: from, goal, path: [...inland, [GATE[0], before(from)[1], DECK], before(from)], go: 0, wait: queue("house") });
            s.moved = time + 3;
        }
    }
    const lying = tally(s);
    for (let good = 0; good < 32; ++good) {
        const want = stock[good] - (lift === good && r.aboard ? 1 : 0), sent = s.walkers.filter(w => w.good === good && !w.back);
        const due = want - lying[good] - sent.reduce((n, w) => n + (w.put ? 1 : w.goal >= 0 ? 0 : -1), 0), many = s.walkers.length > 5 || !calm || !step;
        for (let more = due; more > 0; --more) {
            if (many) put(s, good);
            else s.walkers.push({ good, put: true, go: 0, wait: queue("house") });
        }
        for (let less = -due; less > 0; --less) {
            if (many) { take(s, good); continue; }
            const place = s.stacks.findLastIndex(stack => stack.includes(good));
            if (place >= 0) s.walkers.push({ good, place, path: lane(PLACES[place]), go: 0, wait: queue("house") });
        }
    }
    // Settlers go over the plank, one after the other.
    const plank = [-9, FRONT - 1, DECK], deck = [-9, 12, DECK - 1];
    if (done && r.ship && s.settlers !== r.settlers && calm && s.walkers.length < 9) {
        const into = r.settlers > s.settlers, path = [...lane([-9, 46]), plank, deck];
        s.walkers.push({ settler: true, into, back: true, path: into ? path : path.reverse(), go: 0, wait: queue(into ? "house" : "plank") });
        s.settlers += into ? 1 : -1;
    }
    // The knights as well, each in the armour of his rank.
    if (done && r.ship && s.knights !== r.knights) {
        const into = r.knights > s.knights, path = [...lane([-9, 46]), plank, deck];
        // One after the other. Who finds no room on the jetty yet comes as soon as there is some.
        if (!calm) s.knights = r.knights;
        else if (s.walkers.length < 9) {
            s.walkers.push({ rank: into ? r.rank : s.rank, into, back: true, path: into ? path : path.reverse(), go: 0, wait: queue(into ? "house" : "plank") });
            s.knights += into ? 1 : -1;
        }
    }
    s.rank = r.rank;
    s.ship = done && calm ? r.ship : 0; s.side = r.turned ? -side : side; s.aboard = [r.knights, r.settlers];
    // The ship has left: who is still on the jetty goes home.
    if (!r.ship) for (const w of s.walkers) if (w.into) {
        const all = length(w.path), dry = all - length([w.path.at(-3), plank, deck]);
        w.into = false;
        if (w.go > dry) w.done = true;
        else { w.path = w.path.slice().reverse(); w.go = all - w.go; }
    }

    const people = [];
    for (const w of s.walkers) {
        if (w.done) continue;
        if (w.wait > 0) { w.wait -= step; continue; }
        if (!w.path) { w.place = spot(s, w.good); w.path = lane(PLACES[w.place]); }
        w.go += step * SPEED;
        let left = w.go, i = 0, l = 0;
        for (; i + 1 < w.path.length; ++i) { const a = w.path[i], b = w.path[i + 1]; l = hypot(b[0] - a[0], b[1] - a[1]); if (left < l) break; left -= l; }
        if (i + 1 >= w.path.length) {
            if (w.back) { w.done = true; continue; }
            // Sets the good down or takes one up, and goes home.
            if (w.put) put(s, w.good, s.stacks[w.place].length > 2 ? undefined : w.place);
            else { const stack = s.stacks[w.place], at = stack.lastIndexOf(w.good); w.load = !!(at >= 0 ? stack.splice(at, 1) : take(s, w.good)); }
            if (w.goal >= 0) {
                // From the far pile to the crane or the other way round, and then home.
                if (w.load && !w.put) { w.put = true; w.path = route(before(w.place), before(w.goal)); w.place = w.goal; }
                else { w.back = true; w.load = false; w.path = [before(w.place), [GATE[0], before(w.place)[1], DECK], ...inland.slice().reverse()]; }
                w.go = 0;
                continue;
            }
            w.back = true; w.go = 0; w.path = w.path.slice().reverse();
            continue;
        }
        const a = w.path[i], b = w.path[i + 1], t = left / l;
        people.push({ w, at: [0, 1, 2].map(k => mix(a[k], b[k], t)), to: b, good: !w.settler && !(w.rank >= 0) && (w.back ? w.load : w.put) ? w.good : -1 });
    }
    makeRoom(people, 3.5, step);
    for (const { w, at, to, good } of people) walk(beside(at, w.off), beside(to, w.off), good, w.go, w.rank);
    s.walkers = s.walkers.filter(w => !w.done);

    // ---- The crane ----
    // Share of the way from the land (0) to the ship (1), height of the hook.
    let swing = .18, hook = PIVOT - 4, load = -1;
    const over = lift >= 0 ? s.from : s.over ?? [...SHORE, DECK], aim = [atan2(over[1] - CRANE[1], over[0] - CRANE[0]), hypot(over[0] - CRANE[0], over[1] - CRANE[1])];
    s.over = over; s.turn = calm && s.turn ? s.turn.map((q, i) => q + clamp(aim[i] - q, -[1.8, 14][i] * step, [1.8, 14][i] * step)) : aim;
    const high = PIVOT + 1, low = min(high - 2, over[2] + 9.5), hold = 15.5, leg = (a, b) => ease((p - a) / (b - a));
    if (lift >= 0) {
        const lies = W([over[0], over[1], over[2] + .2]);
        if (r.aboard) {
            swing = leg(.36, .6) * (1 - leg(.8, 1));
            hook = p < .6 ? mix(mix(high, low, leg(.06, .22)), high, leg(.27, .42)) : mix(high, mix(hold, high, leg(.74, .85)), leg(.58, .72));
            if (p > .26 && p < .74) load = lift;
            else if (p < .5) art.stand(good(lift), lies, { near: .2 });
        } else {
            swing = p < .5 ? leg(0, .14) * (1 - leg(.34, .56)) : 1 - leg(.34, .56);
            hook = p < .36 ? mix(mix(high, hold, leg(.08, .2)), high, leg(.24, .37)) : mix(high, mix(low, high, leg(.68, .8)), leg(.52, .65));
            if (p > .22 && p < .67) load = lift;
            else if (p > .5) art.stand(good(lift), lies, { near: .2 });
        }
    }
    const rate = calm ? 5 * step : 1;
    s.crane += clamp(swing - s.crane, -rate, rate); s.hook += clamp(hook - s.hook, -60 * step - (calm ? 0 : 99), 60 * step + (calm ? 0 : 99));
    const phi = mix(s.turn[0], -PI / 2 + (r.turned ? .3 : 0), s.crane), arm = mix(s.turn[1], 24, s.crane), lean = acos(min(.985, arm / JIB));
    const tip = [CRANE[0] + arm * cos(phi), CRANE[1] + arm * sin(phi), PIVOT + JIB * sin(lean) + 1], wheel = [CRANE[0] - 11.5, CRANE[1] + 1, DECK + 8.6];
    if (wreck) {
        art.stand("broken", W([wheel[0] - 1, wheel[1], DECK]));
        // Whoever walked in the wheel stands beside it and looks up.
        if (r.staffed) man([wheel[0] - 3, wheel[1] + 9, DECK], -PI / 2, sin(time * .7) > 0 ? POSE.point : POSE.stand, PLAIN);
    } else if (up > .93) {
        const reachOut = t => W([CRANE[0] + t * cos(lean) * cos(phi), CRANE[1] + t * cos(lean) * sin(phi), PIVOT + t * sin(lean) + .6]);
        art.strip("jib", reachOut(-6), reachOut(JIB + 1.5), 4.1, { near: 1.5, warm: fresh });
        // From the winch to the pulley at the tip.
        art.strip("rope", W([CRANE[0] - 9, CRANE[1] + 1, DECK + 15.5]), reachOut(-3), .9, { crop: [0, .2] });
        // The load swings a little behind the jib.
        const drag = calm * clamp((swing - s.crane) * 3, -1, 1) + .25 * calm * sin(time * 2.3), at = [tip[0] + drag * sin(phi) * 1.6, tip[1] - drag * cos(phi) * 1.6, s.hook];
        figures.push({ rope: [W(tip), W([mix(tip[0], at[0], .5), mix(tip[1], at[1], .5), mix(tip[2], at[2], .5)]), W([at[0], at[1], at[2] + 1.6])] });
        art.stand("hook", W([at[0], at[1], at[2] + 3.4]), { near: 2 });
        if (load >= 0) { art.stand("pallet", W([at[0], at[1], at[2] - 9.2]), { near: 1 }); art.stand(good(load), W([at[0], at[1], at[2] - 8.2]), { size: .8, near: 1.6 }); }
        // Whoever walks in the wheel lifts the good. Going down it turns backwards.
        const pull = (s.hook - (s.before ?? s.hook)) + 9 * (s.crane - (s.last ?? s.crane));
        s.before = s.hook; s.last = s.crane; s.wheel += .16 * pull;
        const R = 7.7, rim = (a, y, r = R) => W([wheel[0] + r * cos(a), wheel[1] + y, wheel[2] + r * sin(a)]), turned = s.wheel, face = (y, shade) => {
            const o = rim(turned + .75 * PI, y, R * 1.4142), p = rim(turned + .25 * PI, y, R * 1.4142), q = rim(turned + 1.25 * PI, y, R * 1.4142);
            art.flat("wheel", o, p.map((v, i) => v - o[i]), q.map((v, i) => v - o[i]), { shade, warm: fresh });
        };
        for (const y of [-3.4, 3.4]) art.strip("beam", W([wheel[0], wheel[1] + y, DECK + 9.6]), W([wheel[0], wheel[1] + y, DECK]), 1.9, { crop: [.5, .66], shade: .9 });
        art.strip("beam", W([wheel[0], wheel[1] - 3.6, wheel[2]]), W([wheel[0], wheel[1] + 3.6, wheel[2]]), 1.6, { crop: [.3, .44], shade: .8 });
        const back = W([0, 1, 0])[1] > 0 ? -1 : 1;
        face(2.4 * back, .74);
        for (let i = 0; i < 16; ++i) { const a = turned + PI * i / 8; art.strip("beam", rim(a, -2.4, R - .9), rim(a, 2.4, R - .9), 1.7, { crop: [.06 + .01 * i, .16 + .01 * i], shade: sin(a) * back > 0 ? .78 : .92 }); }
        face(-2.4 * back, 1);
        if (r.staffed) {
            // He treads the wheel in step with it.
            const a = pull < 0 ? PI : 0, { row: view } = api.look(h + a * side, POSE.walk);
            man([wheel[0], wheel[1], DECK + 1.6], a, POSE.stand, PLAIN, { near: .2, ...(abs(pull) > .01 ? carrierCell(view, false, abs(s.wheel) * R) : {}) });
        }
    }

    // ---- The stacks, as they really lie there ----
    if (done) s.stacks.forEach((stack, i) => stack.forEach((what, j) => art.stand(good(what), W([PLACES[i][0] + .5 * sin(i * 3 + j), PLACES[i][1] + .5 * cos(i * 5 + j), DECK + .2 + LAYER * j]), { near: .2 * j })));

    // New boards where the old ones broke. They stay lighter than the rest.
    const boards = ([a, b], t) => {
        const u = mix(a - 1.5, b + 1.5, clamp(t)), o = W([a - 1.5, FRONT - .8, DECK + .1]), p = W([u, FRONT - .8, DECK + .1]), q = W([a - 1.5, FRONT + 11.5, DECK + .1]), side = (v, i) => v - o[i];
        if (t <= 0) return;
        art.flat("bridge", o, p.map(side), q.map(side), { crop: [.02, .02 + (u - a + 1.5) / 62], near: .5, warm: .5 });
        art.strip("beam", W([a - 1.5, FRONT - 1, DECK - .7]), W([u, FRONT - 1, DECK - .7]), 1.7, { near: .6, warm: .4, crop: [0, .3] });
    };

    // ---- Broken by a ship ----
    if (hurt) {
        for (let i = 0; i < 1 + 2 * hurt; ++i) {
            const [u, v] = [[-57, 12], [55, 8], [-61, 30], [59, 27], [-55, -7]][i];
            art.stand("adrift", W([u + 1.5 * sin(time * .4 + i), v + sin(time * .5 + 2 * i), .6 * sin(time * 1.5 + 2 * i)]), { size: .8, flip: !!(i & 1), cast: false });
        }
        s.patched = 0;
        if (mend > 0) {
            const second = hurt > 1 && mend > .62, zone = BREAKS[second ? 1 : 0], t = hurt > 1 ? second ? (mend - .62) / .38 : mend / .62 : mend;
            if (second) boards(BREAKS[0], 1);
            boards(zone, t);
            const u = mix(zone[0], zone[1], clamp(t)), beat = calm && floor(time * 3.4) & 1;
            // Without boards and steel the carpenter waits for them.
            if (r.mending ?? true) s.mendedAt = time;
            const busy = time - (s.mendedAt ?? -99) < 3.5;
            if (busy) man([u - 1.5, FRONT + 9.4, DECK], -PI / 2, beat ? POSE.up : POSE.down);
            else figures.push({ at: W([u - 1.5, FRONT + 9.4, DECK]), ...REST[calm && (time * .11) % 1 < .16 ? "drink" : "sit"] });
            if (beat && busy) for (let i = 0; i < 3; ++i) { const q = time * 3.4 % 1; figures.push({ at: W([u + (i - 1) * 3 * q, FRONT + 5 - 2 * q, DECK + 1 + 9 * q * (1 - q)]), column: 5, row: 6, size: .7, turn: i + 5 * q, near: 3 }); }
            // Boards that are still to be laid lie ready.
            if (mend < .9) art.stand("boards", W([-7, 42, DECK]), { size: .9 });
        }
        s.mended = hurt;
    } else if (s.mended) { s.patched = s.mended; s.mended = 0; }
    if (done) for (const zone of BREAKS.slice(0, s.patched ?? 0)) boards(zone, 1);

    // ---- People who belong to the jetty ----
    if (done && r.staffed) {
        // The man at the crane shows where the hook has to go.
        if (!wreck) man(HAND, 0, lift >= 0 && (r.aboard ? p < .26 : p > .5 && p < .68) ? POSE.point : POSE.stand, PLAIN);
        // The harbour master ticks every good off.
        // He steps aside where the lantern would hide his face.
        const hidden = abs(W([26, 38, 0])[0] - W([RIGHT - 2.2, BACK - 3, 0])[0]) < 4;
        const master = [26, hidden ? 29 : 38, DECK], tick = time - s.tick < .5;
        man(master, PI, tick ? POSE.point : lift >= 0 ? POSE.wheel : POSE.stand, CREW);
        figures.push({ at: W([master[0] - 2.6, master[1], DECK + 5]), column: 19, row: 6, near: 2 });
        // Two children wave after every ship.
        const gone = time - s.left < 9, come = time - s.docked < 5 && r.ship;
        for (const i of [0, 1]) {
            const wave = (gone || come) && calm, hop = wave ? 1.6 * abs(sin(time * 5 + 2 * i)) : 0;
            man([40 + 5 * i, 27.5 + 1.5 * i, DECK + hop], -PI / 2 + .5 * (i - .5), wave ? POSE.hail + (floor(time * 5 + i) & 1) : sin(time * .6 + 3 * i) > .8 ? POSE.point : POSE.stand, PLAIN, { size: .7 });
        }
        // A cat keeps an eye on the fish.
        const fish = s.stacks.findIndex(stack => stack.includes(0)), cat = fish >= 0 ? [PLACES[fish][0] + 1, PLACES[fish][1] - 5.5] : [-44, 27];
        s.cat ??= cat; const away = hypot(cat[0] - s.cat[0], cat[1] - s.cat[1]), stride = min(away, 9 * step);
        if (away > .3) s.cat = s.cat.map((q, i) => q + (cat[i] - q) * stride / away);
        figures.push({ at: W([...s.cat, DECK]), column: away > .3 ? 17 : sin(time * .5) > .5 ? 16 : 15, row: 6, flip: (away > .3 ? c * (cat[0] - s.cat[0]) : c) < 0, near: 2 });
        // Gulls on the bollards take off when somebody comes near, and return.
        const busy = s.walkers.concat();
        [-41, 41].forEach((u, i) => {
            const near = time - s.docked < 1.5 || time - s.left < 1 || i && gone || busy.some(w => w.path?.length && abs((w.path.at(-1)[0]) - u) < 4 && w.go > 20);
            if (near && !s.gulls[i]) s.gulls[i] = time;
            const t = s.gulls[i] ? time - s.gulls[i] - .7 * i : 0, seat = W([u, FRONT + 3, DECK + 4.4]);
            if (t > 11) s.gulls[i] = 0;
            const flight = calm && flyingGull(seat, W([.3 * u, FRONT - 9, DECK + 42 + 5 * i]), t, 11, i ? 1 : -1);
            if (flight) s.looks[i] = flight.flip;
            figures.push(flight || sittingGull(seat, s.looks[i]));
        });
    }

    // ---- The ship lies fast ----
    if (r.ship && done) {
        board(art, W([-9, FRONT + 2.2, DECK + .3]), W([-9, 10.2, DECK + 1.8]), 7.5);
        const ends = r.turned ? [[-38, 8, 17], [9, 14, 11], [41, 11, 15]] : [[-41, 11, 15], [-28, 14, 13], [38, 8, 17]];
        for (const [a, b] of [-41, -9, 41].map((u, i) => [[u, FRONT + 3, DECK + 3.4], ends[i]]))
            figures.push({ rope: Array.from({ length: 7 }, (_, i) => { const t = i / 6; return W([mix(a[0], b[0], t), mix(a[1], b[1], t), mix(a[2], b[2], t) - (7 + .8 * sin(time * 1.1)) * t * (1 - t)]); }) });
    }
    const edge = [[LEFT - 4, 0], [LEFT - 4, BACK + 4], [RIGHT + 4, 0], [RIGHT + 4, BACK + 4]].map(([u, v]) => W([u, v, 0])).concat([[house[0] - 29, house[1] - 22], [house[0] + 36, house[1] + 26]]);
    const left = min(...edge.map(q => q[0])) - 8, right = max(...edge.map(q => q[0])) + 8, top = min(...edge.map(q => q[1])) * TILT - 66 - max(0, house[2]), bottom = max(...edge.map(q => q[1])) * TILT + 10;
    // The shore rises from half way to the house.
    const far = hypot(house[0], house[1]) || 1, slopeUp = house[2] / max(6, far / 2 - 24);
    return { parts, figures, soft, team, land: [house[0] / far * slopeUp, house[1] / far * slopeUp, far / 2 * slopeUp, max(0, house[2])], cards: art.sheets, afloat: 1, mirror: quay ? [quay] : [], mirrored: 1, name: "", box: [left, top, right - left, bottom - top] };
}
// Who counts as aboard already but is still on his way over the jetty, and the side on which the ship lies.
export function boarding(ship) {
    for (const s of places.values()) if (s.ship === ship) {
        const on = s.walkers.filter(w => w.into && !w.done);
        return { side: s.side, knights: on.filter(w => w.rank >= 0).length + max(0, s.aboard[0] - s.knights), settlers: on.filter(w => w.settler).length + max(0, s.aboard[1] - s.settlers) };
    }
}
export function forgetHarbours(time) { for (const [id, s] of places) if (time - s.seen > 30) places.delete(id); }
