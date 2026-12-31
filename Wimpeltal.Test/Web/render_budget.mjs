// Run with node Wimpeltal.Test/Web/render_budget.mjs
import assert from "node:assert/strict";
import { RenderBudget, rasterSize } from "../../Wimpeltal.Web/wwwroot/render-budget.js";

// Slightly early callbacks must not turn 33 ms into alternating 50/16 ms.
for (const hz of [60, 120]) {
    const budget = new RenderBudget(true, undefined, 6, 16384);
    const drawn = [];
    for (let i = 0; i < hz * 3; i++)
        if (budget.due(100 + i * 1000 / hz + Math.sin(i) * 1.2, false)) drawn.push(i);
    assert.deepEqual(drawn, Array.from({length:90}, (_, i) => i * hz / 30));
}

for (const hz of [60, 90, 120, 144]) {
    const desktop = new RenderBudget(false, 8, 16, 16384);
    const mobile = new RenderBudget(true, 8, 8, 8192);
    const limited = new RenderBudget(true, undefined, 4, 4096);
    const oldLaptop = new RenderBudget(false, 2, 2, 4096);
    assert.equal(oldLaptop.quality, 0);
    assert.equal(oldLaptop.weak, true);
    function rate(profile, menu = false) {
        let frames = 0;
        profile.reset();
        for (let i = 0; i < 10 * hz; i++)
            if (profile.due(100 + i * 1000 / hz, menu)) frames++;
        return frames / 10;
    }
    assert.equal(rate(desktop), hz);
    assert.equal(rate(oldLaptop), 20);
    oldLaptop.choose("high");
    assert.equal(rate(oldLaptop), 20);
    assert.equal(rate(oldLaptop, true), 15);
    desktop.choose("low");
    assert.equal(rate(desktop), 30);
    assert.equal(desktop.weak, false);
    assert.equal(rate(mobile), 30);
    assert.equal(rate(limited), 20);
    for (const [fast, cost, expected] of [[true, 10, 20], [true, 38, 15], [false, 38, 20]]) {
        limited.reset();
        let frames = 0;
        for (let i = 0; i < 10 * hz; i++) {
            const now = 100 + i * 1000 / hz;
            limited.frameCost(now, cost, fast);
            if (limited.due(now, false)) frames++;
        }
        assert.equal(frames / 10, expected);
    }
    assert.equal(rate(mobile, true), 15);
    mobile.choose("low");
    assert.equal(rate(mobile), 20);
    assert.equal(mobile.weak, false);
    limited.choose("high");
    assert.equal(limited.weak, true);
}

for (const cores of [2, 4, 6, 8, undefined]) {
    const phone = new RenderBudget(true, undefined, cores, 16384);
    assert.equal(phone.quality, 1);
    assert.equal(phone.weak, false);
    for (let t = 1; t < 20000; t += 34) phone.observe(t, true);
    assert.equal(phone.quality, 1);
    assert.equal(phone.weak, false);
}
for (const interval of [53, 1200, 1751]) {
    const budget = new RenderBudget(true, 8, 8, 8192);
    budget.observe(1, true);
    budget.observe(6000, true);
    assert.equal(budget.quality, 2);
    for (let t = 6000 + interval; t < 30000; t += interval) budget.observe(t, true);
    assert.equal(budget.quality, 0);
    assert.equal(budget.weak, true);
}
for (const [width, height] of [[390,844],[844,390],[320,568]]) {
    const scale = Math.max(width / 960, height / 640);
    for (const quality of [0,1,2]) {
        const r = rasterSize(960,640,{width,height},scale,3,4,true,quality);
        assert.ok(Math.abs(r.width - width * r.height / height) < 5);
        assert.equal(r.width + 2*r.left, r.fullWidth);
        assert.equal(r.height + 2*r.top, r.fullHeight);
        assert.ok(r.width * r.height < 2000000);
    }
}
// The crop follows the layout, not the device class (2.3.77, I1): a PC
// (desktop density steps) whose canvas covers a portrait box renders only the
// visible part; without cover nothing is trimmed.
{
    const scale = Math.max(390 / 960, 844 / 640);
    const pc = rasterSize(960,640,{width:390,height:844},scale,2,4,false,1,true);
    assert.ok(pc.left > 0 && Math.abs(pc.width - 390 * pc.height / 844) < 5, JSON.stringify(pc));
    const plain = rasterSize(960,640,{width:390,height:844},scale,2,4,false,1,false);
    assert.equal(plain.left, 0);
}
// A PC that hides its core count (Firefox fingerprint protection reports
// two cores and no browser but Chromium reports RAM) is not weak by that
// alone. It starts balanced and only sustained slow frames step it down.
{
    const hidden = new RenderBudget(false, undefined, 2, 16384);
    assert.equal(hidden.weak, false);
    assert.equal(hidden.quality, 1);
    for (let t = 1; t < 20000; t += 7) hidden.observe(t, true);
    assert.equal(hidden.quality, 1);
    for (let t = 20000; t < 40000; t += 60) hidden.observe(t, true);
    assert.equal(hidden.quality, 0);
    assert.equal(hidden.weak, true);
    // A PC that reports both RAM and two cores stays weak, a strong PC stays high
    // and never observes frame times.
    assert.equal(new RenderBudget(false, 4, 2, 16384).weak, true);
    const strong = new RenderBudget(false, undefined, 16, 16384);
    assert.equal(strong.quality, 2);
    for (let t = 1; t < 40000; t += 60) strong.observe(t, true);
    assert.equal(strong.quality, 2);
    assert.equal(new RenderBudget(false, 8, 16, 16384).quality, 2);
}
console.log("Frame caps, fallback, hidden core counts and mobile crops passed");
