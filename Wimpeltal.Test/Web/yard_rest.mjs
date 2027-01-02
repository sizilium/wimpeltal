// The shipwrights work only while something is being built in. Without boards they
// put the tool down, walk to a place of rest and sit. State against motion.
//   node yard_rest.mjs
import assert from "node:assert/strict";

const { assembleYard, forgetYards } = await import("../../Wimpeltal.Web/wwwroot/shipyard.js");
const { POSE, REST } = await import("../../Wimpeltal.Web/wwwroot/ship-people.js");

const api = { shape: key => ({ key }), look: (a, column, row) => ({ column, row }), painted: () => null }, STEP = 1 / 30, WRIGHTS = 4;
const assemble = () => ({ parts: [], figures: [], soft: [], rings: [], shape: {} }), track = () => ({});
const tools = [POSE.up, POSE.down, POSE.wheel, POSE.wheel + 1], rests = Object.values(REST).map(r => r.column + 50 * r.row);
const works = f => f.row < 6 && tools.includes(f.column), resting = f => rests.includes(f.column + 50 * f.row);

let time = 100, id = 0;
function yard(more = {}) {
    const r = { id: ++id, x: 0, y: 0, heading: 1.1, team: 0, raise: 1, staffed: true, name: "Iris", ship: 3, build: .5, boards: 2, steel: 0, working: false, ...more };
    const look = (calm, step) => assembleYard(r, { api, assemble, track, time, step, calm });
    let last = null;
    return { r, look,
        // Runs for some seconds; nobody ever jumps from place to place.
        run(seconds, check, calm = 1) {
            let s;
            for (let t = 0; t < seconds; t += STEP) {
                time += STEP;
                s = look(calm, STEP);
                const men = s.figures.slice(0, WRIGHTS);
                if (last) men.forEach((f, i) => { const way = Math.hypot(f.at[0] - last[i].at[0], f.at[1] - last[i].at[1]); assert.ok(way < 3.5, `man ${i} jumps ${way.toFixed(1)}`); });
                last = men;
                check?.(men, s);
            }
            return s;
        } };
}
const smoke = s => s.soft.length;

// No material: nobody holds a tool and no smoke rises from the kettle.
const idle = yard({ boards: 0 });
let rested = 0;
idle.run(20, (men, s) => { assert.ok(!men.some(works), "works without boards"); assert.equal(smoke(s), 0); rested = Math.max(rested, men.filter(resting).length); });
assert.ok(rested >= 2, `only ${rested} rest`);

// Material comes: everybody gets up, walks over and works.
idle.r.working = true; idle.r.boards = 3;
idle.run(12);
let busy = 0;
const s = idle.run(6, men => { assert.ok(!men.some(resting), "rests beside fresh boards"); busy = Math.max(busy, men.filter(works).length); });
assert.ok(busy >= 3, `only ${busy} work`);
assert.ok(smoke(s) > 0, "the kettle is cold");

// A short gap between two deliveries changes nothing.
for (let i = 0; i < 5; ++i) {
    idle.r.working = false; idle.run(2, men => assert.ok(!men.some(resting), "sits down for two seconds"));
    idle.r.working = true; idle.run(1, men => assert.ok(!men.some(resting)));
}

// Material runs out: they finish, and after the way to their seats they rest again.
idle.r.working = false; idle.r.boards = 0;
idle.run(14);
idle.run(8, men => { assert.ok(!men.some(works), "still works"); assert.ok(men.some(resting)); });

// The match is paused: the same moment gives the same picture.
assert.deepEqual(idle.look(1, 0).figures, idle.look(1, 0).figures);

// No order, or nobody in the house: no work. Less motion: at once in the new state.
const empty = yard({ build: undefined, ship: undefined });
assert.ok(!empty.look(1, STEP).figures.some(works));
assert.equal(yard({ staffed: false, working: true }).look(1, STEP).figures.filter(works).length, 0);
const still = yard({ working: true });
assert.ok(still.look(0, STEP).figures.some(works));
time += 10; still.r.working = false;
assert.ok(!still.look(0, STEP).figures.some(works) && still.look(0, STEP).figures.some(resting));
time += 100; forgetYards(time);
// The carpenter at a broken jetty: he hammers with boards, sits down without them, and gets up again.
{
    const { assembleHarbour } = await import("../../Wimpeltal.Web/wwwroot/harbour.js");
    const r = { id: 900, x: 0, y: 0, heading: 1.1, team: 0, raise: 1, staffed: true, house: [-90, 10, 12], shore: [-50, 5, 4], ship: 0, lift: -1, way: 0, damage: 1, mend: .4, mending: true, stock: new Array(32).fill(0) };
    const hammers = f => f.row === 0 && (f.column === POSE.up || f.column === POSE.down);
    const run = seconds => { let s; for (let t = 0; t < seconds; t += STEP) { time += STEP; s = assembleHarbour(r, { api, time, step: STEP, calm: 1 }); } return s.figures; };
    assert.ok(run(2).some(hammers), "the carpenter does not work");
    r.mending = false;
    assert.ok(run(2).some(hammers), "sits down in a short gap");
    const waits = run(4); assert.ok(!waits.some(hammers) && waits.some(resting), "the carpenter works without boards");
    r.mending = true;
    assert.ok(run(1).some(hammers), "the carpenter stays seated");
    r.damage = 0; r.mend = 0;
    assert.ok(!run(1).some(f => hammers(f) || resting(f)), "the carpenter stays after the repair");
}

console.log("yard_rest: ok");
