// Run with node Wimpeltal.Test/Web/input_rules.mjs
// The real installGameInput with stand-ins for the page: a trackpad swipe must
// not race through all zoom levels, a mouse wheel keeps one step per notch, and
// Cmd on a Mac (no keyup for the letter held with it) never leaves the camera
// scrolling. Also the profile name: half an emoji must not reach the service.
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const www = join(dirname(fileURLToPath(import.meta.url)), "..", "..", "Wimpeltal.Web", "wwwroot");
const problems = [];
let checks = 0;
const equal = (got, want, label) => { checks++; if (got !== want) problems.push(`${label}: ${got}, expected ${want}`); };

class Target {
    listeners = {};
    addEventListener(type, run) { (this.listeners[type] ??= []).push(run); }
    fire(type, event) {
        event = {type, target: this, preventDefault() {}, stopImmediatePropagation() {}, getModifierState: () => false,
            shiftKey: false, ctrlKey: false, altKey: false, metaKey: false, repeat: false, ...event};
        for (const run of this.listeners[type] ?? []) run(event);
    }
}
function game() {
    const page = new Target(), stage = new Target(), canvas = new Target(), menus = new Target(), doc = new Target();
    Object.assign(canvas, {parentElement: stage, classList: {contains: () => false}, focus() {}});
    Object.assign(doc, {getElementById: () => menus, activeElement: canvas, hidden: false});
    const steps = [], keys = [], coop = [], gestures = [];
    const source = readFileSync(join(www, "browser-input.js"), "utf8").replace(/^import.*$/gm, "").replaceAll("export function", "function");
    new Function("innerWidth", "innerHeight", "targeting", "setSurvey", "dispatchSurvey", "coopKey", "window", "document", "cancelAnimationFrame",
        "requestAnimationFrame", "matchMedia", "canvas", "input", "invoke",
        source + "\ninstallGameInput(canvas,()=>[1,1],input,invoke,()=>{},()=>{},()=>{},()=>{});")(
        1280, 800, () => false, () => {}, () => {}, key => coop.push(key), page, doc, () => {}, () => 0, () => ({matches: false}), canvas,
        (type, _point, _x, step) => { if (type === 8) steps.push(step); return true; },
        (name, ...args) => { if (name === "Keyboard") keys.push(args.join());
            if (name === "TouchPan" || name === "CursorDrag" && !args.at(-1)) gestures.push(name);
            return name !== "EditingText"; });
    let time = 1000;
    return {canvas, stage, steps, keys, coop, gestures, pause: ms => time += ms,
        wheel(count, gap, event) {
            steps.length = 0;
            for (let i = 0; i < count; i++) stage.fire("wheel", {target: canvas, deltaMode: 0, timeStamp: time += gap, ...event});
            return steps.length;
        }};
}

let g = game();
equal(g.wheel(1, 500, {deltaY: -3}), 1, "first small movement answers at once");
equal(g.steps[0], 1, "scrolling up zooms in");
g.pause(1000);
equal(g.wheel(40, 8, {deltaY: -5}), 2, "a light swipe of 200 px"); // 1 at once, 1 per 100 px
g.pause(1000);
equal(g.wheel(6, 60, {deltaY: 100}), 6, "mouse notches of 100 px");
g.pause(1000);
equal(g.wheel(6, 60, {deltaY: 66.7}), 6, "mouse notches at 150 % page zoom");
g.pause(1000);
equal(g.wheel(6, 60, {deltaY: 3, deltaMode: 1}), 6, "mouse notches in lines (Firefox)");
g.pause(1000);
equal(g.wheel(4, 200, {deltaY: 4}), 4, "single slow notches on a Mac");
g.pause(1000);
equal(g.wheel(20, 16, {deltaY: -4, ctrlKey: true}), 4, "pinch on a trackpad");
g.wheel(3, 8, {deltaY: -20});
equal(g.wheel(1, 200, {deltaY: 20}) && g.steps[0], -1, "change of direction");
equal(g.wheel(5, 8, {deltaY: 0, deltaX: 9}), 0, "sideways movement");

g = game();
g.canvas.fire("keydown", {key: "d", code: "KeyD"});
equal(g.keys.at(-1), "1,0,0", "D pans");
g.canvas.fire("keydown", {key: "Meta", code: "MetaLeft", metaKey: true});
g.canvas.fire("keyup", {key: "Meta", code: "MetaLeft"});
equal(g.keys.at(-1).startsWith("0,0"), true, "camera stands after Cmd");

equal(g.coop.at(-1), 4, "Cmd clears held keys in coop too");

// Both events arrive in one task, before the pickup timer gets a turn.
for (const [gap, expected] of [[320, "CursorDrag"], [35, "TouchPan"]]) {
    const {stage, canvas, gestures} = game();
    const touch = (timeStamp, clientX) => ({target:canvas, timeStamp, touches:[{clientX,clientY:100}]});
    stage.fire("touchstart", touch(1500,100));
    stage.fire("touchmove", touch(1500 + gap,128));
    stage.fire("touchcancel", {target:canvas});
    equal(gestures.join(),expected,"delayed processing after " + gap + "ms");
}

const store = new Map();
globalThis.localStorage = {getItem: k => store.get(k) ?? null, setItem: (k, v) => store.set(k, v), removeItem: k => store.delete(k)};
globalThis.window = new EventTarget();
const names = readFileSync(join(www, "profile-sync.js"), "utf8");
const body = names.slice(names.indexOf("let localName"), names.indexOf("// Persisted IDs"))
    .replaceAll("export ", "");
const profile = new Function("nameKey", body + "\nreturn {chooseName,playerName};")("name");
profile.chooseName("Anna \u{1F3F0}".padEnd(23, "x") + "\ud83d");
equal(profile.playerName(), "Anna \u{1F3F0}".padEnd(23, "x"), "half an emoji is dropped, whole ones stay");
store.set("name", "Ina\ud83d");
equal(profile.playerName(), "Ina", "a name stored by an earlier version");

console.log(problems.length ? "FAIL\n" + problems.join("\n") : `input_rules: ${checks} checks passed`);
process.exitCode = problems.length ? 1 : 0;
