// The shipyard on the beach: slipway, shed and scaffold, the people at work, and
// the launch. Everything but the shed stands in the ship's own directions: x leads
// inland from the waterline, where the bow points, y towards the shed, and the
// hull slides down stern first. The shed stands on its own field beside the slip
// and always faces the viewer, as every house of the valley does.
import { Mesh, M, STAGE } from "./ship-model.js";
import { mat } from "./ship.js";
import { POSE, BARE, REST as IDLE, flyingGull, sittingGull } from "./ship-people.js";
import { createCards, plane } from "./sea-cards.js";

const { sin, cos, PI, max, min, abs, hypot, floor, round, exp } = Math;
const clamp = (t, a = 0, b = 1) => max(a, min(b, t));
const mix = (a, b, t) => a + (b - a) * t;
const ease = t => { t = clamp(t); return t * t * (3 - 2 * t); };
const SLOPE = .15, REST = 36, KEEL = 11.2, TILT = .625, BOW = REST + 54;
export const TILES = 22;
const slip = x => 2.4 + SLOPE * x;
const STORM = 21;

// Times of the launch in seconds.
export const LAUNCH = { bottle: 2.1, props: 2.7, cut: 4.1, plunge: 5.6, sails: 9.4, end: 14 };

// Where the keel is, second by second: it starts heavily, runs, and the water
// takes it up. At the end it has come as far as `reach` from the waterline.
const REACH = 68;
const run = (() => {
    const list = [[0, 0]], dt = 1 / 60;
    let x = 0, v = 0;
    for (let i = 0; i < 60 * (LAUNCH.end - LAUNCH.cut); ++i) {
        const wet = clamp((x - 9) / 70), push = 21 * clamp(i / 50) * (1 - clamp((x - 21) / 75));
        v += (push - v * (.62 * wet * wet + .04)) * dt;
        x += v * dt;
        list.push([x, v]);
    }
    const far = list.at(-1)[0];
    return list.map(([x, v]) => [x / far, v / far]);
})();
// The moment the stern meets deep water.
LAUNCH.plunge = LAUNCH.cut + run.findIndex(([x]) => REST - x * (REST + REACH) < 6) / 60;
LAUNCH.sails = LAUNCH.plunge + 2.6;
function slide(t, reach) {
    const [x, v] = run[floor(clamp((t - LAUNCH.cut) * 60, 0, run.length - 1))];
    return [REST - x * (REST + reach), v * (REST + reach)];
}

const KETTLE = [82, -33];
// The bare slipway over ground that rises by `rise`. It casts the shadow of the painted one.
function buildYard(rise) {
    const m = new Mesh(), ground = x => max(0, rise * x);
    for (let x = -32, i = 0; x < BOW + 1; x += 7.6, ++i) {
        const z = slip(x) - 1.5;
        m.at(.3 + .035 * i); m.next(); m.box([x, 0, z], [1.35, 10.5, .9], M.dark);
        for (const y of [-8.5, 8.5]) if (z - ground(x) > 1.4) { m.next(); m.beam([x, y * 1.12, ground(x) - .4], [x, y, z], 1, 1, M.oak, [0, 1, 0]); }
        if (z - ground(x) > 6) { m.next(); m.beam([x, -9.5, ground(x) + 1], [x, 8.5, z - 1], .6, .6, M.oak, [1, 0, 0]); }
    }
    for (const y of [-5.2, 5.2]) { m.next(); m.beam([-36, y, slip(-36)], [BOW + 1, y, slip(BOW + 1)], 1.25, .95, M.pine); }
    return m.pack();
}

// Pennants between two points of a mesh.
export function bunting(m, a, b, sag = 6) {
    const P = t => [0, 1, 2].map(i => mix(a[i], b[i], t) - (i === 2 ? 4 * sag * t * (1 - t) : 0)), n = 9;
    for (let i = 0; i < n; ++i) m.line(P(i / n), P((i + 1) / n), .22);
    for (let i = 1; i < 2 * n; ++i) {
        const p = P((i - .33) / (2 * n)), q = P((i + .33) / (2 * n));
        m.next(); const c = [(p[0] + q[0]) / 2, (p[1] + q[1]) / 2, p[2] - 4.2];
        m.quad(p, q, c, c, i % 2 ? M.team : M.cream, 2, 2);
    }
}
// The festive pennants.
function buildStand(rise) {
    const m = new Mesh(), ground = x => max(0, rise * x);
    const poles = [[BOW - 2, -25], [46, -30], [4, -27]];
    for (const [a, b] of poles) { m.next(); m.rod([[a, b, ground(a)], [a, b, ground(a) + 29]], .6, M.pine, 6); m.next(); m.ball([a, b, ground(a) + 29.6], .95, M.gold, [1, 1, 1], 4); }
    for (const i of [0, 1]) bunting(m, ...[poles[i], poles[i + 1]].map(([a, b]) => [a, b, ground(a) + 28]));
    return m.pack();
}

// The water that the stern throws up: a torn crown of sheets, open towards the
// bow, much wider than it is high.
// Water that is thrown aside: many single tongues, pointed and of different
// length, low and far out instead of high. Between them one sees the sea.
function buildCrown() {
    const m = new Mesh(), n = 34, any = k => (k * .6180339) % 1;
    m.id = 251;
    for (let i = 0; i < n; ++i) {
        const e = any(i * 3 + 1), g = any(i * 7 + 2), a = PI + ((i + .7 * any(i * 5)) / n * 2 - 1) * 2.3, long = 4 + 6 * e * e + 2 * g, high = 2 + 3 * any(i * 11 + 3), thick = .7 + 1.1 * g;
        const bend = .25 * (any(i * 13) - .5), from = 10 + 2.5 * any(i * 17);
        m.net([0, .3, .62, .85, 1].map((q, k) => [-1, 0, 1].map(side => {
            const r = from + long * q, b = a + bend * q + side * thick * [1, .9, .6, .3, 0][k] / r;
            return [r * 1.25 * cos(b), r * 1.35 * sin(b), .3 + high * 4 * q * (1 - .86 * q) * .62 + (side ? 0 : .7 * (1 - q))];
        })), STORM, (k, j) => [3 + j * .4, k * .5], true);
    }
    return m.pack();
}

const MIST = 90, steps = [.02, .05, .08, .11, .14, .17];
const HATS = [[96, 29], [70, -38], [58, -34], [45, -40], [98, -22], [18, -36]];

// ---- Who works, and who waits for boards ----
// They only work while something is really being built in. A short gap between two
// deliveries does not count. Everybody puts the tool down, walks to a place of
// rest, and comes back when the next board is there.
const crews = new Map(), GAP = 3.5, STRIDE = 12;
export const forgetYards = time => { for (const [id, s] of crews) if (time - s.seen > 30) crews.delete(id); };
function crewOf(r, time, step, calm) {
    let s = crews.get(r.id);
    if (!s || time - s.seen > 3) crews.set(r.id, s = { men: [], last: r.working ? time : -99, heat: r.working ? 1 : 0 });
    s.seen = time;
    if (r.working) s.last = time;
    s.busy = time - s.last < GAP;
    s.heat = calm ? clamp(s.heat + (s.busy ? .5 : -.25) * step) : s.busy ? 1 : 0;
    // Where the man i is and what he does there: "down" and "up" are the moments of change.
    s.send = (i, goal) => {
        const w = s.men[i] ??= { p: goal, busy: s.busy, hold: 0 };
        if (w.busy !== s.busy) { w.busy = s.busy; w.hold = calm * (.5 + .45 * i); }
        if (w.hold > 0) { w.hold -= step; return { p: w.p, doing: s.busy ? "up" : "down" }; }
        const dx = goal[0] - w.p[0], dy = goal[1] - w.p[1], l = hypot(dx, dy);
        if (l < .3 || !calm || l > 90) { w.p = goal; return { p: goal, doing: s.busy ? "work" : "rest" }; }
        const far = min(1, STRIDE * step / l);
        w.p = [w.p[0] + dx * far, w.p[1] + dy * far];
        return { p: w.p, doing: "walk", a: Math.atan2(dy, dx) };
    };
    return s;
}

// Squares of twelve round the slip, one row after the other away from the far side: is there firm ground?
const firm = (r, x, y, wide = 0, deep = 0) => !r.land || [[0, 0], [-wide, -deep], [wide, -deep], [-wide, deep], [wide, deep]].every(([a, b]) =>
    r.land[clamp(round((y + b + 42) / 12), 0, 7)] >> clamp(round((x + a + 12) / 12), 0, 10) & 1);

// ---- The scene ----
// r: id, x, y (the waterline at sea level), heading (inland), reach (from there to
// where the ship will float), rise of the ground, house: [x, y, z] on the ground
// from there, raise 0 to 1 while it is being built, staffed, team; build 0 to 1 of
// the ship or nothing, boards and steel, working: a piece is being built in right
// now, launch: seconds since the order.
export function assembleYard(r, { api, assemble, track, time, step = 0, calm }) {
    const h = r.heading, c = cos(h), d = sin(h), t = r.launch ?? -1, launching = t >= 0, team = r.team ?? 0, raise = r.raise ?? 1, reach = r.reach ?? REACH;
    const shed = r.house ?? [64 * c + 64 * d, 64 * d - 64 * c, 6], side = -d * shed[0] + c * shed[1] < 0 ? -1 : 1, along = c * shed[0] + d * shed[1];
    const rise = steps.reduce((a, b) => abs(b - (r.rise ?? .035)) < abs(a - (r.rise ?? .035)) ? b : a), ground = x => max(0, rise * x), key = "yard" + rise + " ";
    const home = mat.turn(0, 0, 0, h);
    for (let i = 4; i < 7; ++i) home[i] *= side;
    const W = ([x, y, z]) => [c * x - d * y * side, d * x + c * y * side, z], part = (key, build, more = {}) => ({ shape: api.shape(key, build), body: home, team, ...more });
    const ship = r.build != null || launching, building = launching ? 2 : r.build ?? 0, up = raise < 1 ? raise : 2;
    const parts = [part(key, () => buildYard(rise), { ghost: true, build: raise < .72 ? 0 : up })];
    // What is painted stands at W of a place; its ground hides the feet of the posts.
    const art = createCards(() => api.painted("art/sea-stages.webp")), land = (px, y) => [px, y, ground(px)];
    const put = (name, px, y, more = {}) => art.stand(name, W(land(px, y)), { base: ground(px), ...more });
    const pole = (name, a, b, wide, more = {}) => { const l = hypot(b[0] - a[0], b[1] - a[1], b[2] - a[2]); art.strip(name, W(a), W(b), wide, { crop: [0, min(1, l / 62)], cast: false, ...more }); };
    const front = c * side > .2 ? 1 : c * side < -.2 ? -1 : 0, end = d > .2 ? BOW + 1 : d < -.2 ? -36 : null;
    const deck = [W([0, 0, slip(0)]), W([50, 0, slip(50)]), W([0, 9, slip(0)])], laid = r.burning ? raise / .6 : raise < 1 ? (raise - .3) / .6 : 1, worn = r.burning && raise < .75 && api.painted("art/sea-stages.webp");
    // It is laid from the land into the water, and burns down the other way.
    if (laid > 0) art.paint("slip" + (round(h * 3 / PI) + 12) % 6 + (worn ? "x" : ""), [0, 0, 0], [plane(...deck),
        ...(front ? [plane(W([0, 10.4 * front, 0]), W([50, 10.4 * front, 0]), W([0, 10.4 * front, 9]))] : []),
        ...(end !== null ? [plane(W([end, 0, 0]), W([end, 9, 0]), W([end, 0, 9]))] : [])],
        { clip: laid < 1 ? plane(...deck, [0, 50, 0].map(at => 400 * (mix(BOW, -36, laid) - at))) : plane(W([0, 0, -.6]), W([50, 0, 50 * rise - .6]), W([0, 9, -.6])), near: -.4 });
    // The shed may stand higher or lower than the ground beside the slip (see `land` in ship-shaders.js).
    art.house("shed", [shed[0], shed[1] + 9, shed[2]], { raise, burning: r.burning, base: shed[2], near: 2.225 * (max(0, rise * (along + 9 * d)) - shed[2]) });
    // Where the far side is open water there is no room for the trestles and the kettle.
    const saws = firm(r, 30, -39, 10, 4), tar = firm(r, ...KETTLE, 8, 4);
    if (raise > .94) {
        if (saws) { put("horses", 30, -36); put("shavings", 30, -42, { cast: false, near: -2 }); }
        if (tar) put("kettle", ...KETTLE);
        if (firm(r, 62, -40, 6, 4)) put("pitch", 62, -40);
        put("coil2", BOW + 9, 3);
        for (const y of [-14, 14]) put("post", BOW + 6, y);
    }
    const figures = [], soft = [], scaffold = ship && !launching ? clamp(building * 14 + .2) * clamp((1.02 - building) * 30) : 0;
    // Scaffold along both sides, put up piece by piece and taken down before the launch.
    if (scaffold > 0) for (const s of [-1, 1]) {
        const y = s * 21.5, there = from => scaffold > from;
        for (let i = 0; i < 5; ++i) {
            const px = 3 + i * 17, top = slip(px) + 21, g = ground(px);
            if (there(.02 + .05 * i)) { pole("pole", [px, y + 4.4 * s, g], [px, y + 4.4 * s, top - 6], 1.9, { shade: .86 }); pole("pole", [px, y, g], [px, y, top], 2); }
            if (there(.3 + .05 * i)) pole("beam", [px, y - 2 * s, slip(px) + 11.8], [px, y + 5.4 * s, slip(px) + 11.8], 1.4, { shade: .8 });
            if (i < 4 && there(.45 + .05 * i)) pole("beam", [px, y + 4.7 * s, g + 1], [px + 17, y + 4.7 * s, slip(px + 17) + 11], 1.3, { shade: .86 });
        }
        if (there(.7)) {
            const a = [0, y - .9 * s, slip(0) + 13], b = [75, y - .9 * s, slip(75) + 13], e = y + (W([0, -.9 * s, 0])[1] > W([0, 4.6 * s, 0])[1] ? -.9 : 4.6) * s;
            pole("beam", [0, e, a[2] - .6], [75, e, b[2] - .6], 1.3, { crop: [0, 1], shade: .78 });
            const o = W(a), q = W(b), v = W([0, y + 4.6 * s, a[2]]);
            art.flat("walk", o, q.map((k, i) => k - o[i]), v.map((k, i) => k - o[i]), { near: .1 });
        }
        if (there(.8)) pole("pole", [0, y + 4.4 * s, slip(0) + 19], [75, y + 4.4 * s, slip(75) + 19], 1.5, { crop: [0, 1] });
        if (there(.85)) pole("ladder", [79, y + 2.4 * s, ground(79)], [73.5, y + 2.4 * s, slip(73) + 15.5], 4, { crop: [0, .95], near: .3 });
    }
    // Never with its feet in the water.
    const pile = clamp(along - 45, d < -.2 ? 26 : 14, 66), [px0, py0] = W([pile, 37, 0]);
    // Boards and steel as they really lie there.
    for (let i = 0; i < (r.boards ?? 0); ++i) art.stand("plank", [px0 + .9 * (i % 3) - .5 * (i >> 2), py0 + 3.4 * (i % 4) - 5, ground(pile) + 1.9 * (i >> 2)], { base: ground(pile), size: .96 + .03 * (i * 5 % 3), near: .4 * (i >> 2) });
    for (let i = 0; i < (r.steel ?? 0); ++i) art.stand("steel", [px0 - 5 + 3 * i, py0 + 11.5, ground(pile) + 1.3 * i], { base: ground(pile), near: .5 * i });
    if (launching) { parts.push(part(key + "stand", () => buildStand(rise))); put("stand", BOW, 15); }

    // The hull on the slip, on its way, or afloat.
    const [x, v] = launching ? slide(t, reach) : [REST, 0], wet = clamp((16 - x) / 60), t2 = t - LAUNCH.plunge;
    const swing = launching && t2 > 0 ? exp(-t2 * .55) * calm * (1 - ease((t - 12.4) / 1.5)) : 0;
    const hull = { id: r.ship ?? r.id + .5, kind: r.kind ?? "carrack", team, figurehead: r.figurehead, name: r.name, x: r.x + c * x, y: r.y + TILT * d * x, heading: h, speed: 0,
        build: building > 1 ? 2 : STAGE.keel + .005 + building * (STAGE.trim + .045 - STAGE.keel), painted: launching ? 1 : clamp((building - .86) / .12),
        set: launching ? ease((t - LAUNCH.sails) / 1.8) : 0, fill: .25 + .55 * ease((t - LAUNCH.sails - 1) / 2), hoist: launching ? ease((t - LAUNCH.plunge - 1.6) / 1.6) : building > .97 ? 1 : 0,
        afloat: wet ** 2, crew: launching, z: mix(slip(x) + KEEL - 2.4, 0, ease(wet * 1.15)) - 4.2 * swing * sin(t2 * 2.5) * wet,
        pitch: mix(Math.atan(SLOPE), 0, ease(wet)) - .11 * swing * sin(t2 * 2.3 + .5) * wet, roll: .15 * swing * sin(t2 * 2.9) * wet, launched: launching };
    const k = track(hull), s = assemble(hull, k), own = mat.turn(c * x, d * x, 0);
    if (ship) {
        for (const p of s.parts) { p.body = shift(p.body, own); parts.push(p); }
        for (const f of s.figures) figures.push({ ...f, at: [f.at[0] + own[12], f.at[1] + own[13], f.at[2]] });
        // Shaped blocks below the bilge slide with the ship.
        if (x > -34) {
            const body = mat.turn(c * x, d * x, slip(x) + KEEL - 2.4, h, Math.atan(SLOPE)), q = (...p) => mat.apply(body, p);
            for (const y of [-5.2, 5.2]) art.strip("beam", q(-32, y, -8), q(32, y, -8), 2, { shade: .62 });
            for (const e of [-26, -9, 9, 26]) for (const s of [-1, 1]) art.strip("beam", q(e, s * 11.5, -1.5), q(e, s * 5.2, -7.8), 2.4, { crop: [.1, .28], shade: .84 });
        }
    }

    // Props hold the bilge; they drop outwards one after the other.
    if (building > .25) for (let i = 0; i < 8; ++i) {
        const way = i % 2 ? 1 : -1, px = 9 + 18 * (i >> 1), fall = launching ? clamp((t - LAUNCH.props - .17 * i) / .55) ** 2 : 0, top = slip(px) + 9.5, foot = [px, way * 22.5, ground(px)];
        const lean = mix(.42, -1.5, fall) * way * side, bounce = fall >= 1 ? .06 * exp(-(t - LAUNCH.props - .17 * i - .55) * 6) * abs(sin((t - LAUNCH.props - .17 * i) * 16)) : 0;
        const from = W(foot), tilt = lean * (1 - bounce), l = top + 3 - ground(px);
        art.strip("pole", from, [from[0] + d * sin(tilt) * l, from[1] - c * sin(tilt) * l, from[2] + cos(tilt) * l], 2, { crop: [0, .4], cast: false });
    }

    // The two ropes at the bow: taut, humming, and then cut through.
    const taut = launching ? clamp((t - LAUNCH.props) / .8) : .2, cut = launching && t > LAUNCH.cut;
    if (ship) for (const y of [-14, 14]) {
        const from = [BOW + 6, y, ground(BOW + 6) + 5], to = [x + 41, y * .35, slip(x) + KEEL + 15], gone = cut ? t - LAUNCH.cut : 0;
        if (gone > 1.6 || building < .8) continue;
        const n = 9, points = [];
        for (let i = 0; i <= n; ++i) {
            const u = i / n, far = cut ? max(.12, 1 - gone * 1.9) : 1, p = [mix(from[0], to[0], u * far), mix(from[1], to[1], u * far), mix(from[2], to[2], u * far)];
            p[2] -= (1 - taut) * 20 * u * (1 - u) - .35 * taut * sin(time * 60) * sin(PI * u) * calm;
            if (cut) { p[2] = max(ground(p[0]) + .3, p[2] + 9 * u * sin(gone * 9) * exp(-gone * 2) - 14 * gone * u); p[1] += 7 * u * sin(gone * 11 + y) * exp(-gone * 1.6); }
            points.push(W(p));
        }
        figures.push({ rope: points });
    }

    // A gull sits on the ridge of the shed until the hull hits the water, and comes back after a round.
    if (raise >= 1) {
        const seat = [shed[0] - 1, shed[1] + 9, shed[2] + 43.5], whole = LAUNCH.end - LAUNCH.plunge - .5, since = launching && calm ? t - LAUNCH.plunge - .2 : 0;
        const fly = t => flyingGull(seat, [.5 * shed[0], .5 * shed[1], shed[2] + 62], t, whole);
        figures.push({ ...(fly(since) || sittingGull(seat, since > 0 && fly(whole - .01).flip)), near: 4 });
    }

    // ---- People ----
    const crew = crewOf(r, time, step, calm);
    const man = (p, a, pose, row = 0, more = {}) => figures.push({ at: W(p), ...api.look(h + a * side, pose, row), ...more });
    const on = (px, y) => [px, y, ground(px)], beat = (n, speed = 1.7) => (time * speed + n * .37) % 1 < .62 ? POSE.up : POSE.down;
    const shelf = (px, y) => [px, y, slip(px) + 13.4], hands = (r.staffed ?? true) && raise >= 1;
    if (ship && !launching && hands) {
        // Everybody has a place of work and one of rest. Before the scaffold stands both are on the ground.
        // They climb up and down between the two and are never set there all at once.
        const high = scaffold > .7;
        crew.rise = calm && crew.rise !== undefined ? clamp(crew.rise + (high ? .7 : -.7) * step) : high ? 1 : 0;
        const climbing = crew.rise > 0 && crew.rise < 1;
        const shelves = (px, y) => on(px, y).map((v, i) => mix(v, shelf(px, y)[i], crew.rise));
        const idle = (p, kind) => figures.push({ at: W(p), ...IDLE[kind] });
        const act = (i, goal, place, work, rest) => {
            const { p, doing, a } = crew.send(i, goal), q = place(...p);
            if (climbing && place === shelves) { man(q, -PI / 2 * Math.sign(p[1]), POSE.climb + (floor(crew.rise * 9) & 1)); return; }
            if (doing === "walk") man(q, a, POSE.walk + (floor(time * 6 + i) & 3));
            else if (doing === "work") work(q);
            else if (doing === "rest") rest(q);
            else man(q, -PI / 2 * Math.sign(p[1]), doing === "down" ? POSE.stoop : POSE.stand);
        };
        // A sip now and then, else the mug rests on the knee.
        const sip = i => calm && (time * .11 + i * .43) % 1 < .16 ? "drink" : "sit";
        act(0, crew.busy ? [20 + 34 * ((floor(time / 9) * .37) % 1), high ? 23.5 : 15] : [high ? 62 : 46, high ? 23.5 : 19], shelves, q => man(q, -PI / 2, beat(0)), q => idle(q, sip(0)));
        act(1, crew.busy ? [56 - 30 * ((floor(time / 11) * .41) % 1), high ? -23.5 : -15] : [high ? 12 : -2, high ? -23.5 : -17], shelves, q => man(q, PI / 2, beat(1)), q => {
            // Looks out for the goods, to one side and to the other.
            const turn = sin(time * .27);
            if (turn > .1) idle(q, "watch"); else man(q, turn < -.6 ? PI : 0, POSE.stand);
        });
        if (saws) act(2, crew.busy ? [30, -42] : [47, -38], on, q => man([q[0] + 3 * sin(time * 3.2), q[1], q[2]], PI / 2, floor(time * 3.2 / PI) % 2 ? POSE.wheel : POSE.wheel + 1), q => idle(q, sip(2)));
        if (tar) act(3, crew.busy ? [KETTLE[0] - 7, KETTLE[1] + 2] : [73, -32.5], on, q => man(q, 0, sin(time * 1.3) > 0 ? POSE.wheel : POSE.wheel + 1),
            // Strokes the dog, and both look at the sea for a while.
            q => man(q, PI, calm && sin(time * .5) > -.2 ? POSE.stoop : POSE.stand));
        // Boards are carried from the pile to the slip, as long as there are some.
        if (r.boards && crew.busy) {
            const trip = (time % 14) / 14, back = trip > .5, u = back ? 2 - 2 * trip : 2 * trip, p = [pile + 4 * u, 32 - 6 * u];
            man(on(...p), back ? PI / 2 : -PI / 2, (back ? POSE.walk : POSE.carry) + (floor(time * 6) & 3));
            if (!back) art.stand("plank", W([...p, ground(p[0]) + 6.5]), { size: .8, near: 3 });
        }
        figures.push({ at: firm(r, 68, -32, 4, 2) ? W(on(68, -32)) : [shed[0] + 11, shed[1] + 15, shed[2]], column: 6 + (sin(time * (crew.busy ? 1.7 : 4)) > .2 ? 2 : 0), row: 6, flip: c > 0 });
    } else if (!launching && hands) {
        // Nothing on the slip: one rests in the shed, one looks out to sea, the dog waits.
        figures.push({ at: [shed[0] + 2, shed[1] + 14, shed[2]], ...IDLE[calm && (time * .09) % 1 < .14 ? "drink" : "sit"] });
        if (sin(time * .21) > 0) figures.push({ at: W(on(4, 17)), ...IDLE.watch }); else man(on(4, 17), PI, POSE.stand);
        figures.push({ at: [shed[0] + 11, shed[1] + 15, shed[2]], column: sin(time * .8) > .7 ? 8 : 6, row: 6 });
    } else if (launching) {
        // Two knock the wedges out, one waits with the axe, one baptises the ship.
        for (const [i, px, y] of [[0, 3, 20], [1, 51, 20], [2, 27, -20]]) {
            const away = ease((t - LAUNCH.props - .5) / 1.2), cheer = t > LAUNCH.plunge - .5 + .3 * i, out = y < 0 ? -1 : 1;
            man(on(px + 3 * away, y + 9 * away * out), (away > 0 && away < 1 ? PI / 2 : -PI / 2) * out, t < LAUNCH.props + .5 ? beat(i, 2.1) : away < 1 ? POSE.walk + (floor(time * 7) & 3) : cheer ? merry(t, i) : POSE.stand);
        }
        man(on(BOW + 1, 23), -PI / 2, t < LAUNCH.cut - .25 ? POSE.up : t < LAUNCH.cut + .6 ? POSE.down : t > LAUNCH.plunge ? merry(t, 4) : POSE.stand);
        man([BOW, 15, ground(BOW) + 12.5], PI, t < LAUNCH.bottle - .9 ? POSE.stand : t < LAUNCH.bottle - .45 ? POSE.up : t < LAUNCH.bottle + .5 ? POSE.point : t > LAUNCH.plunge ? merry(t, 5) : POSE.stand, 0, { near: 3 });
        HATS.forEach(([px, y], i) => {
            if (!firm(r, px, y, 2, 2)) return;
            // Whoever throws a hat is bareheaded until it has been picked up again.
            const thrown = calm ? t - LAUNCH.plunge - .5 - .23 * ((i * 5) % 6) : -1, lies = [px - 5, y + (y > 0 ? 3 : -2)];
            const bare = thrown > 0 && thrown < 2.9, stoops = thrown > 2.3 && thrown < 3.1;
            man(on(px, y), stoops ? PI : PI - .5 * Math.sign(y), stoops ? POSE.stoop : t > LAUNCH.plunge - .7 + .13 * i ? merry(t, i + 6) : t > LAUNCH.cut + .5 ? POSE.point : POSE.stand, bare ? BARE : 0);
            if (!bare) return;
            const u = min(1, thrown / 1.7), z = ground(px) + 13 * (1 - u) + 1.5 + 78 * u * (1 - u);
            figures.push({ at: W([mix(px, lies[0], u), mix(y, lies[1], u), z]), column: 2, row: 6, turn: u < 1 ? u * 4 * PI : 0, near: 6 });
        });
        // The dog sits, then barks and runs along as the hull starts to move.
        const chase = ease((t - LAUNCH.cut - .3) / 2), dx = mix(62, 8, chase), moving = chase > .02 && chase < .98;
        const frame = moving && calm ? 9 + (floor(time * 9) & 1) : t > LAUNCH.bottle && t < 9.5 && (time * 2.3) % 1 < .45 ? 7 : sin(time * 9) > 0 ? 8 : 6;
        if (firm(r, 62, -28) && firm(r, dx, -28)) figures.push({ at: W([dx, -28, ground(dx)]), column: frame, row: 6, flip: c * (moving || t > LAUNCH.cut ? -1 : 1) < 0 });
        // The bottle swings on its line and breaks at the stem.
        const bow = [x + 44.5, 1.4, slip(x) + KEEL + 16], b = clamp((t - LAUNCH.bottle + .45) / .45), hand = [BOW - 2, 12, ground(BOW) + 20];
        if (t < LAUNCH.bottle) figures.push({ at: W(hand.map((q, i) => mix(q, bow[i], b * b) - (i === 2 ? 5 * sin(PI * b) : 0))), column: 4, row: 6, turn: -1.9 * b * (c < 0 ? 1 : -1), near: 6 });
        const after = t - LAUNCH.bottle;
        if (after >= 0 && after < 1.1 && calm) for (let i = 0; i < 22; ++i) {
            const a = i * 2.4, f = 9 + 8 * ((i * .618) % 1);
            figures.push({ at: W([bow[0] + cos(a) * f * after * .8, bow[1] + sin(a) * f * after, max(ground(BOW) + .4, bow[2] + (10 + 9 * ((i * .37) % 1)) * after - 34 * after * after)]), column: i % 3 ? 0 : 3, row: 6, size: i % 3 ? .22 + .2 * ((i * .7) % 1) : .9, turn: a + after * 9, near: 5 });
        }
        // Chips fly from the wedges, smoke rises from the rails.
        if (t < LAUNCH.props + .5 && calm) for (let i = 0; i < 3; ++i) {
            const q = (time * 2.1 + i * .37) % 1 - .62, [px, y] = [[3, 18], [51, 18], [27, -18]][i];
            if (q > 0) for (let k = 0; k < 3; ++k) figures.push({ at: W([px + 14 * q * sin(k * 2.2), y + 8 * q * cos(k * 3), ground(px) + 4 + 26 * q - 60 * q * q]), column: 5, row: 6, size: .6, turn: k + q * 12, near: 4 });
        }
        if (v > 3 && x > -26 && calm) for (let i = 0; i < 14; ++i) {
            const q = (time * 1.1 + i / 14) % 1, px = x + 34 - 66 * ((i * .618) % 1), y = (i % 2 ? 1 : -1) * 6.5, p = W([px + 10 * q, y * (1 + .6 * q), slip(px) + 2 + 10 * q]);
            if (px > 4) soft.push({ x: r.x + p[0], y: r.y + TILT * p[1] - p[2], foot: r.y + TILT * (p[1] + 24), size: 2 + 5.5 * q, alpha: .34 * (1 - q) * clamp(v / 20), colour: [.90, .86, .78], seed: i * .31, soft: .65 });
        }
        // The stern dives in: torn sheets of water spread, and drops fly far out.
        if (calm) for (const [born, wide, high] of [[-.22, .95, 1], [-.02, 1.1, .6]]) {
            const q = (t2 - born) / .75;
            if (q <= 0 || q >= 1) continue;
            const size = wide * mix(.66, 1.12, 1 - (1 - q) ** 2), body = mat.turn(c * (x - 28), d * (x - 28), -.6, h);
            for (let i = 0; i < 8; ++i) body[i] *= size;
            parts.push(part("crown", buildCrown, { body, wave: true, swell: high * 4.6 * q * (1 - q) ** 1.35 }));
        }
        if (t2 > -.25 && t2 < 2.4 && calm) for (let i = 0; i < 620; ++i) {
            const e = (i * .618) % 1, age = t2 + .25 - 1.1 * ((i * .381) % 1) ** 1.4, a = PI + (((i * .753) % 1) * 2 - 1) * 2.3, z = 2 + (19 + 33 * e * e) * age - 44 * age * age;
            if (age < 0 || z < 0) continue;
            const far = 15 + age * (34 + 62 * ((i * .27) % 1));
            figures.push({ at: W([x - 28 + far * cos(a), far * 1.15 * sin(a), z]), column: i % 7 ? 0 : 1, row: 6, size: (.09 + .34 * ((i * .53) % 1) ** 3) * (1 - .3 * age), turn: i, near: 3 });
        }
        // A little mist above it.
        if (calm && t2 > -.3 && t2 < 2.4) for (let i = 0; i < MIST; ++i) {
            const a = (i * .618) % 1, b = (i * .381) % 1, e = (i * .753) % 1, age = t2 + .25 - .8 * a, q = age / (.8 + .5 * e), way = i % 2 ? 1 : -1;
            if (q < 0 || q > 1) continue;
            const p = W([x - 42 + 58 * b - 9 * age, way * (13 + (12 + 22 * e) * q ** .7), 1 + (5 + 9 * e) * 4 * q * (1 - q)]), shade = .5 + .5 * ((i * .47) % 1);
            soft.push({ x: r.x + p[0], y: r.y + TILT * p[1] - p[2], foot: r.y + TILT * p[1] + 2, size: 1.6 + 2.6 * q ** .7, alpha: .7 * (1 - q * q) * clamp(q * 12),
                colour: [.80 + .18 * shade, .93 + .06 * shade, .96 + .04 * shade], turn: i * 2.4 + .5 * q, long: 1.12, seed: i * .41, soft: .28 + .3 * q });
        }
    }
    // Smoke of the tar kettle, blown aside.
    if (tar && calm && hands && ship && (launching || crew.heat > 0)) for (let i = 0; i < 9; ++i) {
        const q = (time * .16 + i / 9) % 1, p = W([...KETTLE, ground(KETTLE[0]) + 8]), sway = 3 * sin(time * .8 + i * 1.7) * q;
        soft.push({ x: r.x + p[0] - 20 * q * q + sway, y: r.y + TILT * p[1] - p[2] - 42 * q, foot: r.y + TILT * p[1] + 2, size: 2.2 + 8.5 * q, alpha: (launching ? .58 : .58 * crew.heat) * (1 - q) * clamp(q * 7), colour: [.30, .29, .32], turn: i, seed: i * .37, soft: .6 });
    }
    const rings = launching && t2 > 0 ? [0, .8, 1.7].map(a => ({ age: t2 - a, x: hull.x, y: hull.y, heading: h })).filter(a => a.age > 0 && a.age < 5) : [];
    // Everything that belongs to the yard, and the mast tops.
    const sea = launching ? -50 - reach : -44;
    const edge = [[sea, -45], [sea, 45], [BOW + 20, -45], [BOW + 20, 45]].map(([x, y]) => W([x, y, 0])).concat([[shed[0] - 30, shed[1] - 20], [shed[0] + 30, shed[1] + 22]]);
    const left = min(...edge.map(p => p[0])) - 12, right = max(...edge.map(p => p[0])) + 12, top = min(...edge.map(p => p[1])) * TILT - 112, low = max(...edge.map(p => p[1])) * TILT + 12;
    return { parts, figures, soft, team, land: [c * rise, d * rise, 0, max(0, shed[2], rise * 80)], cards: art.sheets, afloat: 1, mirror: s.parts, mirrored: ship ? hull.afloat : 0, rings, ship: hull, name: r.name, shape: s.shape, k: s.k, box: [left, top, right - left, low - top] };
}

const merry = (t, i) => (t * 2.3 + i * .37) % 1 < .5 ? POSE.cheer : i % 3 ? POSE.hail + (floor(t * 5 + i) & 1) : POSE.stand;
function shift(m, by) { const n = new Float32Array(m); n[12] += by[12]; n[13] += by[13]; return n; }
