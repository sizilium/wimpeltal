// The solid shape of a ship, in map units: x towards the bow, y to starboard,
// z up from the waterline. Built once per kind and drawn by ship.js.
const { sin, cos, PI, max, min, abs, hypot, atan2 } = Math;
const mix = (a, b, t) => a + (b - a) * t;
const clamp = (t, a = 0, b = 1) => max(a, min(b, t));
const ease = t => { t = clamp(t); return t * t * (3 - 2 * t); };
const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]], sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const times = (a, k) => [a[0] * k, a[1] * k, a[2] * k];
const unit = a => { const l = hypot(...a) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };

// What a surface is made of, see the painting in ship-shaders.js.
export const M = { oak: 0, pine: 1, dark: 2, team: 3, cream: 4, sail: 5, rope: 6, gold: 7, iron: 8, inside: 9, glass: 10,
    flag: 11, tar: 12, bundle: 13, stone: 14, sack: 15, leaf: 16, ember: 17, shaving: 18, window: 19, hemp: 20, name: 23 };
// Parts that move on their own. The hull itself is 0.
export const BONE = { hull: 0, main: 1, fore: 2, rudder: 3, wheel: 4, stay: 5, sprit: 6, yard: 7 };
export const STRIDE = 13;

export class Mesh {
    constructor() { this.v = []; this.i = []; this.n = 0; this.id = 1; this.bone = 0; this.stage = 0; this.paint = 0; }
    // Every solid gets its own number, and with it its own ink line.
    next() { this.id = this.id % 190 + 1; return this; }
    at(stage, bone = this.bone) { this.stage = stage; this.bone = bone; return this; }
    vertex(p, n, u, v, mat) {
        this.v.push(p[0], p[1], p[2], n[0], n[1], n[2], u, v, mat, this.id, this.bone, this.stage, this.paint);
        return this.n++;
    }
    face(a, b, c, d) { this.i.push(a, b, c, a, c, d); }
    // A net of points; the normal follows from the neighbours unless given.
    net(rows, mat, uv, flip = false, normals = null) {
        const h = rows.length, w = rows[0].length, first = this.n;
        for (let j = 0; j < h; ++j) for (let i = 0; i < w; ++i) {
            const du = sub(rows[j][min(w - 1, i + 1)], rows[j][max(0, i - 1)]);
            const dv = sub(rows[min(h - 1, j + 1)][i], rows[max(0, j - 1)][i]);
            let n = normals ? normals[j][i] : unit(cross(du, dv));
            if (flip) n = times(n, -1);
            this.vertex(rows[j][i], n, ...uv(i, j), mat);
        }
        for (let j = 0; j + 1 < h; ++j) for (let i = 0; i + 1 < w; ++i) {
            const a = first + j * w + i;
            this.face(a, a + 1, a + w + 1, a + w);
        }
    }
    quad(a, b, c, d, mat, u = 1, v = 1, flip = false) {
        this.net([[a, b], [d, c]], mat, (i, j) => [i * u, j * v], flip);
    }
    // A beam between corners: half widths along the two given directions.
    box(c, half, mat, axes = [[1, 0, 0], [0, 1, 0], [0, 0, 1]], grain = .4) {
        const P = (x, y, z) => add(c, add(times(axes[0], x * half[0]), add(times(axes[1], y * half[1]), times(axes[2], z * half[2]))));
        for (let k = 0; k < 3; ++k) for (const s of [-1, 1]) {
            const a = (k + 1) % 3, b = (k + 2) % 3, n = times(axes[k], s), long = half[a] >= half[b];
            const corner = (i, j) => { const q = [0, 0, 0]; q[k] = s; q[a] = i; q[b] = j; return P(...q); };
            const f = [[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([i, j]) => this.vertex(corner(i, j), n,
                (long ? i * half[a] : j * half[b]) + c[0] * 1.7 + c[1] * 2.3, .5 + grain * (long ? j : i), mat));
            s > 0 ? this.face(...f) : this.face(f[3], f[2], f[1], f[0]);
        }
    }
    beam(a, b, w, h, mat, up = [0, 0, 1]) {
        const x = unit(sub(b, a)), y = unit(cross(up, x)), z = cross(x, y);
        this.box(times(add(a, b), .5), [hypot(...sub(b, a)) / 2, w, h], mat, [x, y, z]);
    }
    // A round pole, tapering, or along a bent line.
    rod(points, radius, mat, sides = 7, caps = true) {
        const r = i => typeof radius === "function" ? radius(i / (points.length - 1)) : radius;
        const rows = [], normals = [];
        let length = 0, side = null;
        const lengths = points.map((p, i) => length += i ? hypot(...sub(p, points[i - 1])) : 0);
        points.forEach((p, i) => {
            const t = unit(sub(points[min(points.length - 1, i + 1)], points[max(0, i - 1)]));
            side = unit(cross(side ? cross(t, side) : abs(t[2]) > .9 ? [0, 1, 0] : [0, 0, 1], t));
            const other = cross(t, side), row = [], n = [];
            for (let k = 0; k <= sides; ++k) {
                const a = 2 * PI * k / sides, d = add(times(side, cos(a)), times(other, sin(a)));
                row.push(add(p, times(d, r(i)))); n.push(d);
            }
            rows.push(row); normals.push(n);
        });
        this.net(rows, mat, (i, j) => [lengths[j], i / sides * max(1, Math.round(2.2 * r(0)))], true, normals.map(r => r.map(n => times(n, -1))));
        if (caps) for (const end of [0, points.length - 1]) {
            const n = unit(sub(points[end], points[end ? end - 1 : 1])), middle = this.vertex(points[end], n, 0, .5, mat);
            const ring = rows[end].map(p => this.vertex(p, n, 2, .5, mat));
            for (let k = 0; k < sides; ++k) this.i.push(middle, ring[k], ring[k + 1]);
        }
    }
    line(a, b, r, mat = M.rope, sag = 0) {
        // Ropes are too thin for an ink line of their own.
        const own = this.id; this.id = 198;
        const n = sag ? 7 : 2;
        this.rod(Array.from({ length: n }, (_, i) => { const t = i / (n - 1), p = add(a, times(sub(b, a), t)); p[2] -= sag * 4 * t * (1 - t); return p; }), r, mat, 4, false);
        this.id = own;
    }
    // Turned on an axis: [height, radius] pairs from below.
    lathe(c, profile, mat, sides = 10, axis = [0, 0, 1]) {
        const side = unit(cross(abs(axis[2]) > .9 ? [0, 1, 0] : [0, 0, 1], axis)), other = cross(axis, side);
        const rows = profile.map(([h, r]) => Array.from({ length: sides + 1 }, (_, k) => {
            const a = 2 * PI * k / sides;
            return add(add(c, times(axis, h)), add(times(side, r * cos(a)), times(other, r * sin(a))));
        }));
        this.net(rows, mat, (i, j) => [profile[j][0] + .5 * j, i / sides * 8], false);
        const [h, r] = profile.at(-1);
        if (r > .05) {
            const top = add(c, times(axis, h)), m = this.vertex(top, axis, 0, .5, mat);
            const ring = rows.at(-1).map((p, i) => this.vertex(p, axis, 2 * cos(2 * PI * i / sides), 2 * sin(2 * PI * i / sides), mat));
            for (let k = 0; k < sides; ++k) this.i.push(m, ring[k], ring[k + 1]);
        }
    }
    ball(c, r, mat, squash = [1, 1, 1], n = 6) {
        const rows = [], normals = [];
        for (let j = 0; j <= n; ++j) {
            const t = PI * j / n - PI / 2, row = [], ns = [];
            for (let k = 0; k <= 2 * n; ++k) {
                const a = PI * k / n, d = [cos(t) * cos(a), cos(t) * sin(a), sin(t)];
                row.push(add(c, [d[0] * r * squash[0], d[1] * r * squash[1], d[2] * r * squash[2]])); ns.push(d);
            }
            rows.push(row); normals.push(ns);
        }
        this.net(rows, mat, (i, j) => [i, j], false, normals);
    }
    pack() {
        const v = new Float32Array(this.v), i = this.n > 65535 ? new Uint32Array(this.i) : new Uint16Array(this.i);
        return { vertices: v, indices: i, wide: this.n > 65535, count: i.length };
    }
}

// Order of building: keel, ribs, planks from below, deck, castles, masts, rigging, paint.
export const STAGE = { keel: .02, rib: .10, plank: .30, deck: .58, castle: .68, mast: .80, rig: .90, trim: .94 };

// The transport ship: two masts and castles at both ends. More kinds only need a line here.
export const KINDS = {
    carrack: { stern: -40, sternRake: -5, bow: 28, bowRake: 19, beam: 17, transom: .60, full: 3.5, bilge: 2.6,
        keel: -8, waist: 10.5, aft: 21, fore: 12.5, planks: 10, deck: 5.5, sheerAft: .46, castleAft: [-44, -16, 20], castleFore: [25, 44, 18.5], poop: true,
        masts: [{ x: 4, height: 88, radius: 1.85, yard: 68, span: 23.5, drop: 43, bone: BONE.main, top: 77 },
            { x: -25, height: 65, radius: 1.3, yard: 55, span: 14, drop: 25, bone: BONE.fore, lateen: false }] }
};

// Points of the hull: s from stern to bow, t from keel to rail.
export function hull(k) {
    const sheer = s => k.waist + k.aft * max(0, (k.sheerAft - s) / k.sheerAft) ** 2 + k.fore * max(0, (s - .52) / .48) ** 2;
    const bottom = s => k.keel + 6 * max(0, (s - .72) / .28) ** 2.4 + 3 * max(0, (.16 - s) / .16) ** 2;
    const point = (s, t, side = 1, out = 0) => {
        const z = mix(bottom(s), sheer(s), t), u = clamp((z - k.keel) / (sheer(1) - k.keel));
        const x0 = k.stern + k.sternRake * u, x1 = k.bow + k.bowRake * u ** .72;
        const aft = mix(k.transom * (.25 + .75 * ease(t * 1.7)), 1, ease(s / .42));
        const fine = mix(1.7, k.full, ease(t * 1.15));
        const bow = s < .42 ? 1 : max(0, 1 - ((s - .42) / .58) ** fine) ** .74;
        const section = sin(min(1, t * 1.45 + .03) * PI / 2) ** (1.9 / k.bilge * 1.05) * (1 - .09 * max(0, t - .62) / .38);
        return [mix(x0, x1, s), side * (k.beam * aft * bow * section + out), z];
    };
    return { sheer, bottom, point };
}

export function buildShip(name, { detail = 1, figurehead = 0 } = {}) {
    const k = KINDS[name], m = new Mesh(), { sheer, point } = hull(k);
    const S = detail ? 30 : 18, at = (s, t, side, out) => point(s, t, side, out);
    const station = i => 1 - (1 - i / S) ** 1.25; // closer together at the bow
    const along = Array.from({ length: S + 1 }, (_, i) => station(i));
    const lengths = along.map(s => 74 * s);

    // Ribs, seen while the ship is being built and behind the rail.
    m.paint = 0;
    for (let i = 0; i <= 11; ++i) {
        const s = .045 + i * .081;
        m.next().at(STAGE.rib + i * .016);
        for (const side of [-1, 1]) {
            const bend = Array.from({ length: 9 }, (_, j) => at(s, j / 8 * .985, side, -.95));
            m.rod(bend, .85, M.pine, 4);
        }
    }

    // Planks: each one laps over the one below it.
    const P = k.planks;
    for (let p = 0; p < P; ++p) {
        const from = p / P, to = (p + 1) / P, painted = p >= P - 2;
        for (const side of [-1, 1]) {
            m.at(STAGE.plank + (p + (side > 0 ? .5 : 0)) / P * .26);
            m.id = 20 + (p === P - 1 ? 1 : 0) + (side > 0 ? 0 : 3);
            m.paint = p === P - 1 ? 1 : p === P - 2 ? 2 : 0;
            const rows = [[], []];
            for (const s of along) {
                rows[0].push(at(s, max(0, from - .012), side, .62));
                rows[1].push(at(s, to, side, .12));
            }
            m.net(rows, p < 2 ? M.dark : M.oak, (i, j) => [lengths[i] + 31 * p, p + j * .999 + .0005], side > 0);
        }
    }
    m.paint = 0;
    // The inner side above the deck.
    for (const side of [-1, 1]) {
        m.at(STAGE.plank + .25); m.id = 30;
        const rows = [0, .5, 1].map(j => along.map(s => {
            const top = sheer(s), low = max(k.deck - 1, k.keel), z = mix(min(low, top - 1), top, j), b = k.keel + (point(s, 0)[2] - k.keel);
            return at(s, clamp((z - b) / (top - b)), side, -.75);
        }));
        m.net(rows, M.inside, (i, j) => [lengths[i], j * 3], side < 0);
    }

    // Keel, stem and stern post.
    m.next().at(STAGE.keel);
    const spine = [];
    for (let i = 0; i <= 10; ++i) spine.push(add(at(i / 10, 0, 1), [0, 0, -.5]).map((v, a) => a === 1 ? 0 : v));
    m.rod(spine, 1.25, M.dark, 4);
    m.next().at(STAGE.keel + .03);
    const stem = Array.from({ length: 9 }, (_, i) => { const q = at(1, i / 8, 1); return [q[0] + .8, 0, q[2]]; });
    const head = stem.at(-1);
    stem.push([head[0] + 1.6, 0, head[2] + 3.4]);
    m.rod(stem, t => 1.5 - .25 * t, M.dark, 6);
    m.next().at(STAGE.keel + .05);
    m.rod(Array.from({ length: 5 }, (_, i) => { const q = at(0, i / 4, 1); return [q[0] - .7, 0, q[2]]; }), 1.25, M.dark, 6);

    // Flat stern with its boards.
    m.next().at(STAGE.plank + .24);
    const T = 8, back = [];
    for (let j = 0; j <= T; ++j) { const q = at(0, j / T, 1); back.push([-1, -.5, 0, .5, 1].map(u => [q[0] - .1, u * q[1], q[2]])); }
    m.net(back, M.oak, (i, j) => [i * 5, j], false);

    // Heavy rubbing strakes and the rail.
    for (const [t, r, mat, stage] of [[.50, .78, M.dark, .54], [1, .95, M.dark, .57], [(P - 2) / P, .5, M.gold, STAGE.trim]]) for (const side of [-1, 1]) {
        m.next().at(stage);
        m.rod(along.map(s => at(s, t, side, .45)), r, mat, 5);
    }

    // Deck boards, lengthwise.
    const floor = (x0, x1, z, stage, inset = .9, rise = 0) => {
        m.next().at(stage);
        const n = 14, rows = [[], []], count = 9;
        const lines = [];
        for (let j = 0; j <= count; ++j) {
            const row = [];
            for (let i = 0; i <= n; ++i) {
                const x = mix(x0, x1, i / n), h = z + rise * i / n;
                row.push([x, mix(-1, 1, j / count) * max(.2, widthAt(x, h) - inset), h]);
            }
            lines.push(row);
        }
        m.net(lines, M.pine, (i, j) => [i * 3 + j * 11, j], false);
        // Front edge of a raised deck.
        return rows;
    };
    // Half the width of the hull at a place.
    function widthAt(x, z) {
        let lo = 0, hi = 1;
        for (let i = 0; i < 18; ++i) { const s = (lo + hi) / 2; (place(s, z)[0] < x ? lo = s : hi = s); }
        return place((lo + hi) / 2, z)[1];
    }
    function place(s, z) { const b = point(s, 0)[2], top = sheer(s); return at(s, clamp((z - b) / (top - b)), 1); }
    floor(k.castleAft[1] - 2, k.castleFore[0] + 3, k.deck, STAGE.deck);

    // Castles: raised decks with a rail of posts, and boards across their front.
    const wall = (x, z0, z1, stage, door) => {
        const w0 = widthAt(x, z0) - .7, w1 = widthAt(x, z1) - .5;
        m.next().at(stage);
        m.net([[-1, -.34, .34, 1].map(u => [x, u * w0, z0]), [-1, -.34, .34, 1].map(u => [x, u * w1, z1])], M.oak, (i, j) => [j * 8, i * 2], false);
        if (door) { m.next(); m.box([x + door * .25, 0, z0 + 3.9], [.3, 2.5, 3.9], M.dark); m.next(); m.box([x + door * .5, 1.5, z0 + 3.8], [.25, .4, .4], M.gold); }
    };
    const rail = (points, height, stage, step = 4) => {
        m.next().at(stage);
        m.rod(points.map(p => add(p, [0, 0, height])), .62, M.dark, 5);
        for (let i = 0; i + 1 < points.length; ++i) {
            const n = max(1, Math.round(hypot(...sub(points[i + 1], points[i])) / step));
            for (let j = 0; j < n + (i + 2 === points.length ? 1 : 0); ++j) {
                const q = add(points[i], times(sub(points[i + 1], points[i]), j / n));
                m.box([q[0], q[1], q[2] + height / 2], [.42, .42, height / 2], M.oak);
            }
        }
    };
    const castle = ([x0, x1, z], height, stage, open) => {
        floor(x0, x1, z, stage, -.4);
        const edge = side => Array.from({ length: 6 }, (_, i) => { const x = mix(x0 + .4, x1 - .4, i / 5); return [x, side * max(.3, widthAt(x, z) + .1), z]; });
        const a = edge(-1), b = edge(1);
        if (open > 0) { rail([...a].reverse().concat(b), height, stage + .03); rail([a.at(-1), b.at(-1)], height, stage + .04); }
        else { rail(a.concat([...b].reverse()), height, stage + .03); rail([a[0], b[0]], height, stage + .04); }
        // Painted board below the rail.
        for (const line of [a, b]) {
            m.next().at(stage + .02); m.paint = 1;
            m.net([line.map(p => add(p, [0, sign(p[1]) * .35, -2.6])), line.map(p => add(p, [0, sign(p[1]) * .35, .5]))], M.oak, (i, j) => [i * 4, j], line === b);
            m.paint = 0;
        }
    };
    const sign = v => v < 0 ? -1 : 1;
    castle(k.castleAft, 5.2, STAGE.castle, 1);
    castle(k.castleFore, 4.6, STAGE.castle + .05, -1);
    wall(k.castleAft[1], k.deck, k.castleAft[2], STAGE.castle + .02, 1);
    wall(k.castleFore[0], k.deck, k.castleFore[2], STAGE.castle + .07, -1);
    if (k.poop) {
        const [x0, , z] = k.castleAft, poop = [x0 - 2, x0 + 11, z + 8];
        castle(poop, 4.4, STAGE.castle + .08, 1);
        wall(poop[1], z, poop[2], STAGE.castle + .09, 1);
        for (const side of [-1, 1]) {
            m.next().at(STAGE.castle + .085);
            const low = [0, .5, 1].map(u => { const x = mix(x0, poop[1], u); return [x, side * (widthAt(x, z) + .15), z]; });
            m.net([low, low.map(p => [p[0] - (p[0] === x0 ? 2 : 0), p[1] * 1.02, poop[2]])], M.oak, (i, j) => [i * 6, j * 3], side > 0);
        }
    }
    // Stairs to the stern castle.
    for (const side of [-1, 1]) {
        m.next().at(STAGE.castle + .1);
        for (let i = 0; i < 5; ++i) m.box([k.castleAft[1] + 1.2 + i * 1.5, side * 7.2, k.castleAft[2] - 2.6 - i * 2.6], [.9, 1.7, .4], M.pine);
    }

    // Stern: windows with warm light, name board, shields of the realm.
    const sternX = z => place(0, z)[0] - .5, top = sheer(0);
    for (const y of [-3.4, 3.4]) {
        m.next().at(STAGE.trim); m.box([sternX(top - 9) - .1, y, top - 9.4], [.3, 2.1, 2.3], M.gold);
        m.next(); m.box([sternX(top - 9) - .35, y, top - 9.4], [.3, 1.5, 1.7], M.window);
    }
    m.next(); m.box([sternX(top - 4.6) - 1.7, 0, top - 4.6], [.3, 6.4, 1.6], M.cream);
    { const x = sternX(top - 4.6) - 2.06, a = top - 3.15, b = top - 5.95; m.quad([x, -6, a], [x, 6, a], [x, 6, b], [x, -6, b], M.name); }
    // Rudder with its iron bands.
    m.next().at(STAGE.trim - .02, BONE.rudder);
    m.box([-1.9, 0, 1.2], [1.9, .6, 9], M.dark);
    for (const z of [0, 8]) { m.next(); m.box([-1.2, 0, z], [2, .85, .55], M.iron); }
    m.bone = 0;
    for (const side of [-1, 1]) for (let i = 0; i < 4; ++i) {
        const x = mix(k.castleAft[0] + 4, k.castleAft[1] - 3, i / 3), z = k.castleAft[2] + 2.4, y = widthAt(x, k.castleAft[2]) + .9;
        m.next().at(STAGE.trim + .01);
        m.lathe([x, side * y, z], [[0, 2.5], [.35, 2.35], [.6, 1.2]], i % 2 ? M.cream : M.team, 9, [0, side, 0]);
        m.next(); m.lathe([x, side * (y + .55), z], [[0, .85], [.45, .6]], M.gold, 7, [0, side, 0]);
    }
    // Hatch in the waist, with its grating.
    m.next().at(STAGE.deck + .05); m.box([13, 0, k.deck + .5], [5, 4.2, .6], M.dark);
    m.next(); m.box([13, 0, k.deck + .75], [4.2, 3.4, .5], M.inside);
    for (let i = -2; i <= 2; ++i) m.box([13 + i * 1.7, 0, k.deck + 1.2], [.35, 3.4, .25], M.pine);

    // Anchors at the bow, coils of rope.
    for (const side of [-1, 1]) {
        const x = k.castleFore[0] + 7, z = sheer(.84) - 5.5, y = side * (widthAt(x, z) + 1.5);
        m.next().at(STAGE.trim);
        m.rod([[x, y, z + 4.5], [x + .6, y, z - 3.6]], .55, M.iron, 5);
        m.rod([[x - 2.9, y, z - 1.5], [x - 1.5, y, z - 3.4], [x + .6, y, z - 4], [x + 2.5, y, z - 3.1], [x + 3.5, y, z - .9]], t => .35 + .5 * sin(PI * t), M.iron, 5);
        m.next(); m.rod([[x, y - 1.9, z + 3.6], [x, y + 1.9, z + 3.6]], .6, M.dark, 5);
        m.next(); m.rod([[x - 3, y - side * 2.4, z + 6.5], [x - 1, y + side * .6, z + 6.8]], .7, M.dark, 5);
        m.line([x - 1, y + side * .3, z + 6.6], [x, y, z + 4.6], .3);
        for (const [cx, cy] of [[k.castleAft[1] + 3, 11.4], [19.5, 8.6]]) {
            m.next().at(STAGE.trim + .01);
            for (const [r, h] of [[2, .4], [1.55, 1.1]]) m.rod(Array.from({ length: 11 }, (_, i) => [cx + r * cos(PI * i / 5), side * cy + r * sin(PI * i / 5), k.deck + h]), .5, M.hemp, 5, false);
        }
    }

    // Masts, yards, sails and rigging.
    const sails = [];
    k.masts.forEach((mast, index) => {
        const foot = mast.x < k.castleAft[1] ? k.castleAft[2] : k.deck, peak = [mast.x - 1, 0, mast.height];
        m.next().at(STAGE.mast + index * .03, 0);
        m.rod([[mast.x, 0, foot - 2], [mast.x - .5, 0, mast.height * .5], peak], t => mast.radius * (1 - .45 * t), M.pine, 8);
        m.next(); m.lathe([mast.x, 0, foot], [[0, mast.radius + 1.3], [1.1, mast.radius + .9]], M.dark, 8);
        for (const z of [.3, .5]) { m.next(); m.lathe([mast.x - .5 * z * 2, 0, mast.height * z], [[0, mast.radius * .95], [.9, mast.radius * .95]], M.rope, 8); }
        if (mast.top) {
            // Lookout: a tub of staves with hoops.
            const c = [mast.x - .9, 0, mast.top - 4.5];
            m.next().at(STAGE.mast + .05); m.lathe(c, [[0, 1.4], [1.2, 3.5], [5, 4.3]], M.oak, 12);
            m.next(); m.lathe(add(c, [0, 0, 4.5]), [[0, 4.5], [1, 4.6], [1.1, 3.6]], M.dark, 12);
            m.next(); m.lathe(add(c, [0, 0, 1.4]), [[0, 3.75], [.6, 3.9]], M.iron, 12);
        }
        m.next().at(STAGE.mast + .06); m.ball(add(peak, [0, 0, .8]), 1.2, M.gold, [1, 1, 1], 4);

        // The yard turns about the mast, its own place is the origin.
        m.at(STAGE.mast + .07, mast.bone).next();
        m.rod([[2, -mast.span - 1.5, 0], [2.3, 0, .5], [2, mast.span + 1.5, 0]], t => .5 + .75 * sin(PI * t), M.pine, 7);
        m.next().at(STAGE.rig + .03);
        const gx = detail ? 16 : 8, gz = detail ? 14 : 7, first = m.n;
        for (let j = 0; j <= gz; ++j) for (let i = 0; i <= gx; ++i) {
            const u = i / gx * 2 - 1, v = j / gz;
            m.vertex([mast.span, mast.drop, 0], [u, v, 0], u, v, M.sail);
        }
        for (let j = 0; j < gz; ++j) for (let i = 0; i < gx; ++i) { const a = first + j * (gx + 1) + i; m.face(a, a + 1, a + gx + 2, a + gx + 1); }
        m.next();
        m.rod(Array.from({ length: 15 }, (_, i) => [3, (i / 7 - 1) * mast.span * .96, -1.2]), t => 1.25 + .35 * abs(sin(t * 21)), M.bundle, 7);
        m.bone = 0;
        sails.push({ x: mast.x - .6, z: mast.yard, span: mast.span, drop: mast.drop, bone: mast.bone });

        // Shrouds with rungs on both sides, stays fore and aft.
        m.at(STAGE.rig);
        const high = [mast.x - .8, 0, mast.height * .84];
        for (const side of [-1, 1]) {
            m.next();
            const feet = [-7, -3.4, .2].map(dx => {
                const x = mast.x + dx - 1, z = mast.x < k.castleAft[1] ? k.castleAft[2] + .5 : sheer(.5);
                return [x, side * (widthAt(x, z) + .7), z];
            });
            for (const f of feet) { m.line(f, high, .27); m.box(add(f, [0, 0, .7]), [.6, .45, .8], M.dark); }
            for (let i = 1; i < (detail ? 13 : 7); ++i) {
                const t = i / (detail ? 14 : 8), a = add(feet[0], times(sub(high, feet[0]), t)), b = add(feet[2], times(sub(high, feet[2]), t));
                m.line(a, b, .17);
            }
        }
    });
    const main = k.masts[0], sprit = [head[0] + 13, 0, head[2] + 10];
    m.next().at(STAGE.mast + .04); m.rod([[head[0] - 7, 0, head[2] - 1], [head[0] + 2, 0, head[2] + 2.6]], t => 1.15 - .1 * t, M.pine, 7);
    m.next().at(STAGE.mast + .04, BONE.sprit); m.rod([[head[0] + 2, 0, head[2] + 2.6], sprit], t => 1.05 - .35 * t, M.pine, 7);
    m.next().at(STAGE.rig + .02, BONE.stay);
    m.line([main.x - .6, 0, main.height * .86], sprit, .27);
    m.bone = 0;
    m.line([main.x - .6, 0, main.height * .7], [head[0] - 2, 0, head[2] + 1], .24);
    if (k.masts[1]) m.line([k.masts[1].x - .6, 0, k.masts[1].height * .86], [main.x - .4, 0, 30], .22);
    else for (const s of [-1, 1]) m.line([main.x - .8, 0, main.height * .86], [k.castleAft[0] + 1, s * 7, k.castleAft[2] + 5], .22);

    // The steering wheel stands before the helmsman.
    const wheel = [k.castleAft[1] - 6.5, 0, k.castleAft[2]];
    m.next().at(STAGE.trim); m.box(add(wheel, [0, 0, 2]), [.6, .8, 2.2], M.dark);
    m.at(STAGE.trim, BONE.wheel).next();
    const ring = Array.from({ length: 13 }, (_, i) => [0, 2.7 * cos(PI * i / 6), 2.7 * sin(PI * i / 6)]);
    m.rod(ring, .38, M.oak, 5, false);
    for (let i = 0; i < 4; ++i) { const a = PI * i / 4; m.rod([[0, -3.7 * cos(a), -3.7 * sin(a)], [0, 3.7 * cos(a), 3.7 * sin(a)]], .24, M.pine, 4); }
    m.ball([0, 0, 0], .75, M.gold, [1, 1, 1], 4);
    m.bone = 0;

    // Stern lantern on its curved iron.
    const deckAft = k.poop ? k.castleAft[2] + 8 : k.castleAft[2], lx = (k.poop ? k.castleAft[0] - 2 : k.castleAft[0]) - 1;
    const lantern = [lx - 2.6, 0, deckAft + 9];
    m.next().at(STAGE.trim); m.rod([[lx + .8, 0, deckAft + 3], [lx - .6, 0, deckAft + 6], [lx - 2.6, 0, deckAft + 7]], .42, M.iron, 5);
    m.next(); m.lathe(lantern, [[-2, 1.1], [-1.5, 1.9]], M.iron, 8);
    m.next(); m.lathe(lantern, [[-1.5, 1.6], [1.6, 1.9]], M.glass, 8);
    m.next(); m.lathe(lantern, [[1.6, 2.3], [2.5, 1.5], [3.5, .5], [4.1, .05]], M.gold, 8);

    // Pennants: position of the hoist in the normal, length and height in uv space.
    const flags = [[[main.x - 1, 0, main.height - .5], 19, 5.5]];
    if (k.masts[1]) flags.push([[k.masts[1].x - .8, 0, k.masts[1].height - .5], 12, 4]);
    for (const [base, length, height] of flags) {
        m.next().at(STAGE.trim + .02);
        const n = detail ? 14 : 8, first = m.n;
        for (let j = 0; j < 3; ++j) for (let i = 0; i <= n; ++i) m.vertex([length, height, 0], base, i / n, j / 2, M.flag);
        for (let j = 0; j < 2; ++j) for (let i = 0; i < n; ++i) { const a = first + j * (n + 1) + i; m.face(a, a + 1, a + n + 2, a + n + 1); }
    }

    // A gilded beast below the bowsprit: swan, dragon or stag.
    m.next().at(STAGE.trim + .02);
    const f = add(head, [1.5, 0, -2]), G = M.gold;
    if (figurehead % 3 === 0) {
        m.rod([f, add(f, [4, 0, .5]), add(f, [6.6, 0, 3.4]), add(f, [6, 0, 6.6]), add(f, [7.6, 0, 8.2])], t => 1.9 - 1.1 * t, M.cream, 7);
        m.next(); m.ball(add(f, [7.9, 0, 8.4]), 1.35, M.cream, [1.2, .9, .9], 5);
        m.next(); m.rod([add(f, [8.8, 0, 8.3]), add(f, [11.4, 0, 7.3])], t => .75 - .6 * t, G, 5);
        for (const s of [-1, 1]) { m.next(); m.rod([add(f, [3, s * 1.4, .6]), add(f, [-1, s * 2.6, 2.4]), add(f, [-5, s * 3.2, 4.6])], t => 1.5 * (1 - .8 * t), M.cream, 5); }
    } else if (figurehead % 3 === 1) {
        m.rod([f, add(f, [4, 0, 1]), add(f, [6, 0, 4]), add(f, [6.4, 0, 7]), add(f, [8.6, 0, 8.6])], t => 2 - .8 * t, G, 7);
        m.next(); m.rod([add(f, [7.6, 0, 8.8]), add(f, [12.6, 0, 7.4])], t => 1.6 - .8 * t, G, 6);
        m.next(); m.rod([add(f, [8, 0, 7]), add(f, [11.8, 0, 5.6])], .5, M.team, 5);
        for (const s of [-1, 1]) { m.next(); m.rod([add(f, [7.4, s * .9, 9.6]), add(f, [5, s * 1.7, 12.2])], t => .6 * (1 - .7 * t), G, 4); }
    } else {
        m.rod([f, add(f, [3.4, 0, 1]), add(f, [5.4, 0, 4.4]), add(f, [6.6, 0, 6.6])], t => 2 - .7 * t, M.oak, 7);
        m.next(); m.rod([add(f, [6, 0, 7.2]), add(f, [10.2, 0, 5.8])], t => 1.45 - .7 * t, M.oak, 6);
        for (const s of [-1, 1]) {
            m.next(); m.rod([add(f, [6, s * .8, 8.2]), add(f, [4.4, s * 3, 10.8]), add(f, [5.2, s * 3.6, 13.6])], .42, G, 4);
            m.rod([add(f, [4.7, s * 2.6, 10.4]), add(f, [7, s * 3.2, 12])], .36, G, 4);
        }
    }

    // Outline of the hull on the water, for shadow, foam and wake.
    const outline = along.map(s => place(s, .6)).map(p => [p[0], p[1]]);
    return { ...m.pack(), place, sails, outline, wheel, lantern, head, kind: k,
        helm: [wheel[0] - 3.4, 0, k.castleAft[2]], lookout: [main.x - .9, 0, main.top - 3.6], shroud: { foot: [main.x - 4.4, k.beam - .2, k.waist + 1], top: [main.x - 1.6, 1.6, main.top - 8] },
        deck: { z: k.deck, aft: k.castleAft, fore: k.castleFore }, rudder: [k.stern + k.sternRake * .35 - 1, 0, 0] };
}
