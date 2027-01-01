// The surf of an island. Three waves and a low rumble are rendered once, on
// the first look at the sea. After that only their clips are played: no filter
// and no timer, and nothing at all away from the sea. Same bus as the landscape.
export const rate = 24000;
const PERIOD = 7.5;      // seconds from wave to wave, as in sea-shaders.js
const LEVEL = { coast: .20, open: .055 };

function random(seed) {
    return () => ((seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296);
}
const ramp = (from, to, t) => { const s = Math.max(0, Math.min(1, (t - from) / (to - from))); return s * s * (3 - 2 * s); };

// One wave, left and right: it swells, breaks, runs up and draws back.
export function wavePCM(variant) {
    const draw = random(9173 + 611 * variant), length = Math.round((8.2 + .6 * variant) * rate);
    const top = 2.5 + .35 * variant, hard = [1, .8, .6][variant % 3], side = variant & 1 ? -1 : 1;
    const out = [new Float32Array(length), new Float32Array(length)];
    const a = [0, 0], b = [0, 0], c = [0, 0], d = [0, 0], high = [0, 0];
    let bubbles = 0, lump = 0, slow = 0;
    for (let i = 0; i < length; ++i) {
        const t = i / rate, after = t - top;
        // The water is never even: two slow wanderings of its strength.
        slow += .0009 * ((2 * draw() - 1) * 24 - slow);
        lump += .004 * ((2 * draw() - 1) * 9 - lump);
        const uneven = Math.max(.3, 1 + .30 * slow + .22 * lump);
        const swell = ramp(0, top, t) ** 2 * (1 - ramp(top, top + 2.2, t));
        const crash = after < 0 ? ramp(-.35, 0, after) : Math.exp(-after * 1.15);
        const run = ramp(-.1, .9, after) * (1 - ramp(1.2, 3.6, after));
        const back = ramp(1.3, 2.9, after) * (1 - ramp(3.2, 5.4, after));
        // Fine bubbles burst while the water draws back.
        bubbles = draw() > .9986 ? .5 + .5 * draw() : bubbles * .975;
        // The rush opens up as the wave breaks, and darkens again.
        const bright = .05 + .05 * swell + .17 * hard * crash + .07 * run;
        const both = 2 * draw() - 1, end = Math.min(1, t / .5, (length - 1 - i) / (.8 * rate));
        for (let s = 0; s < 2; ++s) {
            const n = .45 * both + .8 * (2 * draw() - 1);
            a[s] += .022 * (n - a[s]);
            b[s] += bright * (n - b[s]); c[s] += bright * (b[s] - c[s]);
            d[s] += .62 * (n - d[s]); high[s] += .30 * (d[s] - high[s]);
            const across = 1 + side * (s ? 1 : -1) * .35 * Math.max(-1, Math.min(1, after / 2.5));
            const deep = 1.5 * a[s] * (.9 * swell + .8 * hard * crash);
            const rush = (c[s] - .5 * a[s]) * (.5 * swell + .95 * hard * crash + .5 * run + .22 * back);
            const fizz = (d[s] - high[s]) * (.035 * crash * hard + .05 * run + .045 * back + .16 * bubbles * (back + .4 * run));
            out[s][i] = end * across * uneven * (deep + rush + fizz);
        }
    }
    return out;
}

// The open sea far out: deep and quiet, and without a seam.
export function rumblePCM() {
    const draw = random(40127), length = 13 * rate, fade = 2 * rate, out = [];
    for (let s = 0; s < 2; ++s) {
        const raw = new Float32Array(length + fade), wave = new Float32Array(length);
        let a = 0, b = 0, c = 0, sway = 0;
        for (let i = -rate; i < raw.length; ++i) {
            const n = 2 * draw() - 1;
            a += .030 * (n - a); b += .030 * (a - b); c += .0035 * (b - c);
            sway += .0004 * ((2 * draw() - 1) * 30 - sway);
            if (i >= 0) raw[i] = 3.4 * (b - c) * Math.max(.35, 1 + .5 * sway);
        }
        for (let i = 0; i < length; ++i) {
            const s = i < fade ? i / fade * Math.PI / 2 : Math.PI / 2;
            wave[i] = raw[i] * Math.sin(s) + (i < fade ? raw[length + i] * Math.cos(s) : 0);
        }
        out.push(wave);
    }
    return out;
}

const clips = new WeakMap();
let scene;

function createSurf(audio, output) {
    if (!clips.has(audio)) clips.set(audio, []);
    const ready = clips.get(audio), playing = new Set();
    const mix = audio.createGain(), open = audio.createGain(), coast = audio.createGain();
    open.gain.value = coast.gain.value = 0;
    open.connect(mix);
    coast.connect(mix);
    mix.connect(output);
    let next = 0, last = -1, rumble, quiet = 0;

    function play(pcm, target, loop) {
        const source = audio.createBufferSource();
        source.buffer = pcm;
        source.loop = loop;
        source.connect(target);
        playing.add(source);
        source.onended = () => { playing.delete(source); source.disconnect(); target.disconnect(); };
        return source;
    }
    return {
        // False once the sea is out of earshot.
        set(sea, shore, pan) {
            const now = audio.currentTime;
            // One clip per call, so that no single picture waits for all of them.
            if (ready.length < 4) {
                const pcm = ready.length ? wavePCM(ready.length - 1) : rumblePCM();
                const buffer = audio.createBuffer(2, pcm[0].length, rate);
                pcm.forEach((values, s) => buffer.getChannelData(s).set(values));
                ready.push(buffer);
            }
            if (!rumble) {
                const level = audio.createGain();
                level.connect(open);
                rumble = play(ready[0], level, true);
                rumble.start(now, Math.random() * ready[0].duration);
                next = now + .3;
            }
            open.gain.setTargetAtTime(LEVEL.open * sea, now, .7);
            coast.gain.setTargetAtTime(LEVEL.coast * shore, now, .7);
            if (ready.length === 4 && now >= next) {
                // Never the same wave twice in a row, each of its own strength,
                // pace and way across the picture.
                last = (last + 1 + Math.floor(2 * Math.random())) % 3;
                const level = audio.createGain(), side = audio.createStereoPanner(), wave = play(ready[1 + last], level, false);
                level.gain.value = .5 + .5 * Math.random();
                wave.playbackRate.value = .86 + .26 * Math.random();
                level.connect(side).connect(coast);
                const from = .75 * pan + .5 * (Math.random() - .5), clip = v => Math.max(-.8, Math.min(.8, v));
                side.pan.setValueAtTime(clip(from), now);
                side.pan.linearRampToValueAtTime(clip(from + .5 * (Math.random() - .5)), now + 8);
                wave.start(now);
                next = now + PERIOD * (.5 + .75 * Math.random());
            }
            if (sea > 0 || shore > 0) quiet = now;
            return now - quiet < 6;
        },
        stop() {
            const now = audio.currentTime;
            mix.gain.setTargetAtTime(0, now, .009);
            for (const source of playing) source.stop(now + .055);
            rumble.addEventListener("ended", () => mix.disconnect());
        }
    };
}

// sea: open water in view, shore: surf in view, both 0 to 1.
// heard is false on pause and without sound.
export function updateSurf(audio, output, heard, sea, shore, pan) {
    if (audio?.state !== "running" && heard || !scene && !(sea > 0 || shore > 0)) return;
    if (heard) scene ??= createSurf(audio, output);
    if (heard && scene.set(sea, shore, pan)) return;
    scene?.stop();
    scene = undefined;
}
