// The passengers of a ship: every knight in the armour of his rank, every archer and settler,
// spread over the decks. So everybody sees from afar what an enemy ship carries.
import { POSE, aboardCell, knightCell, carrierCell } from "./ship-people.js";

const { hypot, sin, atan2, floor, min, max } = Math, SETTLER = 6, ARCHER = 5, PACE = 9;
// The same as in buildCargo: barrels and crates take their room first.
const CARGO = [[0, -6.6], [0, 6.6], [5.2, 7.8], [5.2, -7.8], [16.6, 1.9], [20.5, -2.1], [25.4, 6.4], [25.4, -6.4]];
const layouts = new Map();

// Places on the decks, each as far as possible from those already taken.
function layout(shape, cargo) {
    const key = shape.kind.stern + " " + cargo;
    if (layouts.has(key)) return layouts.get(key);
    const { z, aft, fore } = shape.deck, mast = shape.kind.masts[0].x, free = [];
    for (let i = 0; i < 6; ++i) for (let j = 0; j < 4; ++j) {
        const n = 4 * i + j, x = aft[1] + 5 + 6.6 * i + 1.7 * sin(n * 2.4) + (j & 1 ? 1.6 : 0), y = -9 + 6 * j + 1.2 * sin(n * 4.1);
        if (x > fore[0] - 3 || hypot(x - mast, y) < 4 || CARGO.slice(0, cargo).some(([u, v]) => hypot(aft[1] + 4.2 + u - x, v - y) < 4.6)) continue;
        free.push([x, y, z]);
    }
    for (const [x, y] of [[-4, -8], [-4.5, 7.5]]) free.push([aft[1] + x, y, aft[2]]);
    for (const [x, y] of [[4, -5], [4.5, 5], [9.5, 0]]) free.push([fore[0] + x, y, fore[2]]);
    const order = [free.splice(min(5, free.length - 1), 1)[0]];
    while (free.length) {
        let best = 0, far = -1;
        free.forEach((p, i) => { const d = min(...order.map(q => hypot(p[0] - q[0], p[1] - q[1]))); if (d > far) { far = d; best = i; } });
        order.push(free.splice(best, 1)[0]);
    }
    layouts.set(key, order);
    return order;
}

export function deckCrowd(r, k, { shape, api, time, step, calm, figures, at, landing }) {
    const want = [...r.troops ?? [0, 0, 0, 0, 0, 0], r.settlers ?? 0];
    // Who still walks over the jetty is not on deck yet.
    for (let n = landing?.knights ?? 0, rank = 4; n > 0 && rank >= 0; --rank) { const few = min(n, want[rank]); want[rank] -= few; n -= few; }
    want[SETTLER] = max(0, want[SETTLER] - (landing?.settlers ?? 0));
    const first = !k.folk, folk = k.folk ??= [], spots = layout(shape, r.cargo || 0);
    for (let kind = 0; kind < want.length; ++kind) {
        let more = want[kind] - folk.filter(f => f.kind === kind).length;
        for (; more < 0; ++more) folk.splice(folk.findLastIndex(f => f.kind === kind), 1);
        for (; more > 0; --more) {
            let spot = 0;
            while (folk.some(f => f.spot === spot)) ++spot;
            folk.push({ kind, spot, way: first || !calm || !landing ? Infinity : 0, seed: (k.seed * 97 + spot * .37) % 1 });
        }
    }
    for (const f of folk) {
        const goal = spots[f.spot % spots.length], { aft, z } = shape.deck, side = landing?.side ?? 1;
        let here = goal, a = 0, walking = false;
        // From the plank to his place, over the stairs to the deck astern. The deck at the bow has none.
        if (f.way < 999 && (goal[2] === z || goal[2] === aft[2])) {
            const gate = [-9, 10.5 * side, z], path = goal[2] === aft[2] ? [gate, [aft[1] + 8, 7.2 * side, z], [aft[1] + .5, 7.2 * side, aft[2]], goal] : [gate, goal];
            f.way += step * PACE;
            let left = f.way, i = 0, l = 0;
            for (; i + 1 < path.length; ++i) { l = hypot(path[i + 1][0] - path[i][0], path[i + 1][1] - path[i][1]); if (left < l) break; left -= l; }
            if (i + 1 < path.length) {
                walking = true;
                here = path[i].map((v, n) => v + (path[i + 1][n] - v) * left / l);
                a = atan2(path[i + 1][1] - path[i][1], path[i + 1][0] - path[i][0]);
            } else f.way = Infinity;
        }
        // On the voyage they look ahead and over the rail, and turn their heads now and then.
        const turn = calm * floor(time / 9 + f.seed * 7), gaze = 1.5 * sin(turn * 2.3 + f.seed * 40);
        const { row: view, flip } = api.look(r.heading + (walking ? a : gaze), walking ? POSE.walk : POSE.stand);
        const cell = f.kind === SETTLER ? walking ? carrierCell(view, false, f.way) : { column: POSE.stand, row: view }
            : walking && f.kind < ARCHER ? knightCell(view, f.kind, f.way) : aboardCell(view, f.kind);
        figures.push({ at: at(here), flip, ...cell, near: 1.6 });
    }
}
