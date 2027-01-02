// What BrowserShips.cs tells about ships, yards and harbours, made ready for ship.js.
// Order of the numbers as there.
const { atan2, hypot } = Math;
const TILT = .625, PHASE = { building: 0, launching: 1, anchored: 2, sailing: 3, docked: 4, sinking: 5 };
// Names that read well in every language. A ship keeps hers for life.
const NAMES = ["Aurora", "Stella", "Albatros", "Esperanza", "Nautilus", "Marina", "Orion", "Fortuna", "Triton", "Galatea", "Luna", "Argo",
    "Kalypso", "Vega", "Bonaventura", "Selene", "Meridian", "Iris", "Corona", "Tethys", "Delfin", "Sirena", "Leonora", "Vesta"];
// The ship somebody has tapped, 0 for none: ship-ui.js chooses, ship.js marks it.
export const chosen = { ship: 0 };
export const shipName = id => NAMES[(id * 7 + 3) % NAMES.length];

export function readRecords(f) {
    const ships = [], yards = [], harbours = [], blows = [], crates = [], byId = new Map();
    for (let i = 0; i < f.length; i += f[i + 1]) {
        const r = f.subarray(i + 2, i + f[i + 1]);
        if (f[i] === 1) {
            const [id, team, x, y, heading, speed, phase, loaded, settlers, knights, rank, founder, who, a, b, c, mend, sunk, set, k0, k1, k2, k3, k4, bows, beach, sx, sy, sz] = r;
            const ship = { id, team, x, y, heading, speed: speed * 26 / 31, kind: "carrack", figurehead: id % 3, name: shipName(id), crew: true, settlers, knights, rank, founder, who,
                // Twelve places, eight pieces in the picture of the hold.
                cargo: loaded && Math.max(1, Math.round(loaded * 8 / 12)), set,
                // Aground, 2 while men go over the plank: the beach from the middle of the ship.
                troops: [k0, k1, k2, k3, k4, bows],
                beach: beach ? { busy: beach > 1, at: [sx, sy, sz] } : undefined,
                // 0 bow, 1 port, 2 starboard, 3 stern, the oldest first.
                wounds: [a, b, c].filter(w => w > 0).map(w => w - 1), mend, sunk: phase === PHASE.sinking ? Math.max(sunk, .0001) : 0 };
            ships.push(ship);
            byId.set(id, ship);
            continue;
        }
        if (f[i] === 4) {
            const [id, age, x, y, level, ship, other] = r;
            blows.push({ id, age, x, y, level, ship, other });
            continue;
        }
        if (f[i] === 5) {
            const [id, x, y, good, count, left] = r;
            crates.push({ id, x, y, good, count, left });
            continue;
        }
        const [id, team, x, y, hx, hy, hz, raise, staffed, dx, dy] = r, heading = atan2(dy, dx);
        if (f[i] === 2) {
            const [height, ship, work, boards, steel, launch, working] = r.subarray(11), step = hypot(dx, dy);
            yards.push({ id, team, x: x + 2 * dx, y: y + 2 * dy * TILT, heading, reach: 2 * step, rise: height / (3 * step), house: [hx - 2 * dx, hy - 2 * dy, hz],
                raise, staffed: !!(staffed & 1), burning: staffed > 3, ship: ship || undefined, figurehead: ship % 3, name: shipName(ship), build: ship ? work / 100 : undefined, boards, steel, working: !!working, land: Array.from(r.subarray(18, 26)),
                launch: launch >= 0 ? launch * 14 : undefined });
        } else {
            const [sx, sy, sz, ship, lift, way, aboard, damage, mend, guard] = r.subarray(11), stock = new Array(32).fill(0);
            for (let j = 21; j < r.length; j += 2) stock[r[j]] = r[j + 1];
            harbours.push({ id, team, x, y, heading, house: [hx, hy, hz], shore: [sx, sy, sz], raise, staffed: !!(staffed & 1), mending: !!(staffed & 2), burning: staffed > 3, ship, lift, way, aboard: !!aboard, damage, mend, guard, stock });
        }
    }
    for (const h of harbours) {
        const ship = byId.get(h.ship);
        h.settlers = ship?.settlers ?? 0;
        h.knights = ship?.knights ?? 0;
        h.rank = ship?.rank ?? 0;
        h.founder = ship?.founder ?? -1;
        h.who = ship?.who ?? -1;
        // A ship lies with either side at the jetty. The jetty does not care, its ropes do.
        h.turned = !!ship && Math.cos(ship.heading - h.heading) < 0;
    }
    return { ships, yards, harbours, blows, crates };
}

// Where a yard or a harbour needs clear water: middle and half the width.
export function seaPlots(f) {
    const plots = [];
    for (let i = 0; i < f.length; i += f[i + 1]) {
        if (f[i] !== 2 && f[i] !== 3) continue;
        const [x, y] = f.subarray(i + 4, i + 6), [dx, dy] = f.subarray(i + 11, i + 13), k = f[i] === 2 ? .6 : .5;
        plots.push(Math.round(x + k * dx), Math.round(y + k * dy * TILT), f[i] === 2 ? 92 : 84);
    }
    return plots;
}
