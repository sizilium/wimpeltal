// Ships on the sea. A ship is a real solid (ship-model.js), so it turns smoothly
// into every direction, rolls in the swell of sea.js and fills its sails. It is
// drawn into a picture of its own and laid over the water with painted ink
// lines and the depth of every point, so that trees and houses still hide it.
import { Mesh, M, BONE, STRIDE, buildShip, KINDS } from "./ship-model.js";
import * as code from "./ship-shaders.js";
import { assembleYard, forgetYards } from "./shipyard.js";
import { assembleHarbour, forgetHarbours, boarding } from "./harbour.js";
import { deckCrowd } from "./ship-crowd.js";
import { chosen, readRecords } from "./sea-records.js";
import { watchWounds, listing, damage, sinking, burst } from "./ship-damage.js";
import { plank, splash, crate } from "./ship-landing.js";
import { PLAIN, plainCell, paintPeople, CELL, FOOT, COLUMNS, ROWS, POSE, BARE, bareCell } from "./ship-people.js";

const { sin, cos, PI, max, min, abs, hypot, floor, ceil, round, exp } = Math;
const clamp = (t, a = 0, b = 1) => max(a, min(b, t));
const TILT = .625;
const TEAMS = [0x00e3e3, 0xcf6363, 0xdf7fef, 0xefef8f, 0x58cd57, 0xff932d, 0x5687ff, 0xf8f1eb]
    .map(c => [c >> 16 & 255, c >> 8 & 255, c & 255].map(v => v / 255));
const UNIT = { picture: 12, nearness: 13, grain: 14, sheet: 15 };

// ---- Small matrices, column by column ----
export const mat = {
    turn(x, y, z, heading = 0, pitch = 0, roll = 0) {
        const a = cos(heading), b = sin(heading), c = cos(pitch), d = sin(pitch), e = cos(roll), f = sin(roll);
        // Heading after pitch (bow up) after roll (starboard up).
        return new Float32Array([a * c, b * c, d, 0, -b * e - a * d * f, a * e - b * d * f, c * f, 0, b * f - a * d * e, -a * f - b * d * e, c * e, 0, x, y, z, 1]);
    },
    mul(a, b) { const o = new Float32Array(16); for (let i = 0; i < 4; ++i) for (let j = 0; j < 4; ++j) o[4 * i + j] = a[j] * b[4 * i] + a[4 + j] * b[4 * i + 1] + a[8 + j] * b[4 * i + 2] + a[12 + j] * b[4 * i + 3]; return o; },
    // Turned about a point that stays where it is.
    about([x, y, z], ...turn) { return this.mul(this.turn(x, y, z, ...turn), this.turn(-x, -y, -z)); },
    apply(m, p) { return [0, 1, 2].map(i => m[i] * p[0] + m[4 + i] * p[1] + m[8 + i] * p[2] + m[12 + i]); }
};
const spin = (x, y, z, a) => new Float32Array([1, 0, 0, 0, 0, cos(a), sin(a), 0, 0, -sin(a), cos(a), 0, x, y, z, 1]);

// The swell of the open sea, as in sea-shaders.js without its local wandering.
export function swellAt(x, y, time) {
    const beat = time / 7.5;
    return .72 * cos(2 * PI * ((x * .8 + y * .6) / 116 - beat)) + .34 * cos(2 * PI * ((x * .97 - y * .24) / 163 - beat * .84));
}

// Barrels, crates and sacks in the waist, one after the other.
function buildCargo(ship) {
    const m = new Mesh(), z = ship.deck.z, from = ship.deck.aft[1] + 4.2;
    const places = [[0, -6.6], [0, 6.6], [5.2, 7.8], [5.2, -7.8], [9.6, 1.9], [13.5, -2.1], [18.4, 6.4], [18.4, -6.4]];
    places.forEach(([x, y], i) => {
        m.at(.1 * i + .05); m.next();
        const c = [from + x + (i > 3 ? 7 : 0), y, z + (i === 4 || i === 5 ? 1.3 : 0)];
        if (i % 3 === 0) {
            m.lathe(c, [[0, 1.7], [1.2, 2.2], [2.6, 2.4], [4, 2.2], [5.1, 1.75]], M.oak, 10);
            for (const h of [.9, 3.7]) { m.next(); m.lathe([c[0], c[1], c[2] + h], [[0, 2.28], [.6, 2.36]], M.iron, 10); }
        } else if (i % 3 === 1) {
            const s = .22, ax = [[cos(s), sin(s), 0], [-sin(s), cos(s), 0], [0, 0, 1]];
            m.box([c[0], c[1], c[2] + 2.2], [2.3, 2.1, 2.2], M.pine, ax);
            m.next(); for (const h of [.35, 4.1]) m.box([c[0], c[1], c[2] + h], [2.45, 2.25, .35], M.dark, ax);
        } else { m.ball([c[0], c[1], c[2] + 1.5], 2.2, M.sack, [1.15, .95, .85], 6); m.next(); m.ball([c[0] + .3, c[1], c[2] + 3.4], .8, M.hemp, [1, 1, .8], 4); }
    });
    return m.pack();
}

// The water that the bow throws aside: it climbs the planks, curls over and
// falls back. It follows the flare of the hull at every height.
function buildBowWave(ship) {
    const m = new Mesh(), stations = [], last = 16;
    m.id = 250;
    for (let i = 0; i <= last; ++i) stations.push([-1, 1 - .36 * (1 - i / last) ** 1.3]);
    for (let i = last - 1; i >= 0; --i) stations.push([1, 1 - .36 * (1 - i / last) ** 1.3]);
    const front = ship.place(1, .5)[0];
    const rows = [[.3, .35], [1.7, .85], [3.7, 1], [6, .66], [8.6, .02]].map(([out, high]) => {
        const path = stations.map(([side, s]) => {
            const far = front - ship.place(s, .5)[0], h = 6.4 * exp(-far / 15) * (.6 + .4 * min(1, far / 5)) * high, p = ship.place(s, max(.4, h));
            return [p[0], side * p[1], h, far];
        });
        return path.map(([x, y, h, far], i) => {
            const a = path[max(0, i - 1)], b = path[min(path.length - 1, i + 1)], l = hypot(b[0] - a[0], b[1] - a[1]) || 1, grow = .7 + .5 * min(1, far / 9);
            return [x + out * grow * (b[1] - a[1]) / l, y - out * grow * (b[0] - a[0]) / l, h];
        });
    });
    m.net(rows, 21, (i, j) => [front - ship.place(stations[i][1], .5)[0], j], true);
    return m.pack();
}

// A dolphin, bent as in a leap; it faces along x.
function buildDolphin() {
    const m = new Mesh(), P = t => [9 * (t - .5), 0, -5.2 * (t - .5) ** 2], M = { iron: 14 };
    m.rod(Array.from({ length: 11 }, (_, i) => P(i / 10)), t => .12 + 1.45 * sin(PI * t ** .8) ** .85 * (1 - .25 * t), M.iron, 9);
    m.next(); m.rod([P(.97), [5.9, 0, -2]], t => .5 - .3 * t, M.iron, 6);
    m.next(); m.quad([.8, 0, .9], [-1.2, 0, 1], [-1.7, 0, 3.1], [-1.5, 0, 3], M.iron);
    for (const y of [-1, 1]) { m.next(); m.quad([1.9, y, -.9], [.6, y * 1.1, -.9], [-.6, y * 3.1, -2], [-.3, y * 3, -2], M.iron); m.next(); m.quad([-4.3, 0, -1.2], [-5, 0, -1.4], [-6.6, y * 2.3, -2], [-5.9, y * 2.2, -1.8], M.iron); }
    return m.pack();
}

export function createShips(host) {
    const still = matchMedia("(prefers-reduced-motion: reduce)");
    const programs = {}, shapes = new Map(), known = new Map(), sheets = new Map();
    let gl, grain, marks, scene, mirror, batches, tidied = 0, time = 40, clock = 0, step = 0, struck = 0;
    const api = { source: null, mat, still, drawn: 0, get time() { return time; } };

    function program(name, vertex, fragment) {
        if (programs[name]) return programs[name];
        const p = gl.createProgram();
        for (const [type, text] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
            const shader = gl.createShader(type);
            gl.shaderSource(shader, "#version 300 es\nprecision highp float;\nprecision highp int;\n" + text);
            gl.compileShader(shader);
            gl.attachShader(p, shader);
            gl.deleteShader(shader);
        }
        gl.linkProgram(p);
        const entry = programs[name] = { p, at: {} };
        if (!gl.getProgramParameter(p, gl.LINK_STATUS)) {
            console.warn("A ship cannot be drawn: " + name + " " + gl.getAttachedShaders(p).map(s => gl.getShaderInfoLog(s)).join(" ") + gl.getProgramInfoLog(p));
            entry.broken = true;
            return entry;
        }
        gl.useProgram(p);
        for (let i = 0, n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); i < n; ++i) {
            const key = gl.getActiveUniform(p, i).name.replace("[0]", "");
            entry.at[key] = gl.getUniformLocation(p, key);
        }
        for (const [key, unit] of Object.entries({ picture: UNIT.picture, nearness: UNIT.nearness, grain: UNIT.grain, people: UNIT.sheet, marks: UNIT.sheet, label: UNIT.picture }))
            if (entry.at[key]) gl.uniform1i(entry.at[key], unit);
        return entry;
    }

    function texture(pixels, w, h, repeat) {
        const t = gl.createTexture();
        gl.activeTexture(gl.TEXTURE0 + UNIT.grain);
        gl.bindTexture(gl.TEXTURE_2D, t);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, !repeat);
        if (pixels instanceof Uint8Array) gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
        else gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
        gl.generateMipmap(gl.TEXTURE_2D);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
        for (const key of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, key, repeat ? gl.REPEAT : gl.CLAMP_TO_EDGE);
        return t;
    }

    // Strokes along the wood, clouds, threads of foam, and fine grain.
    function paintGrain() {
        const n = 256, out = new Uint8Array(4 * n * n);
        let seed = 90217;
        const draw = () => (seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296;
        const noise = (cx, cy) => {
            const grid = Float32Array.from({ length: cx * cy }, draw), ease = t => t * t * (3 - 2 * t);
            return (x, y) => {
                const u = x / n * cx, v = y / n * cy, i = floor(u), j = floor(v), s = ease(u - i), t = ease(v - j);
                const g = (a, b) => grid[(b % cy) * cx + a % cx];
                return (g(i, j) * (1 - s) + g(i + 1, j) * s) * (1 - t) + (g(i, j + 1) * (1 - s) + g(i + 1, j + 1) * s) * t;
            };
        };
        const long = [noise(4, 64), noise(8, 128), noise(3, 32)], soft = [noise(4, 4), noise(8, 8), noise(16, 16), noise(32, 32)], fine = [noise(64, 64), noise(128, 128)];
        const cells = 12, px = Float32Array.from({ length: cells * cells }, draw), py = Float32Array.from({ length: cells * cells }, draw);
        for (let y = 0, at = 0; y < n; ++y) for (let x = 0; x < n; ++x, at += 4) {
            const cloud = .5 * soft[0](x, y) + .27 * soft[1](x, y) + .15 * soft[2](x, y) + .08 * soft[3](x, y);
            out[at] = 255 * clamp(.5 + 1.5 * (.45 * long[0](x, y) + .35 * long[1](x, y) + .2 * long[2](x, y) - .5));
            out[at + 1] = 255 * clamp(.5 + 1.7 * (cloud - .5));
            out[at + 3] = 255 * clamp(.5 + 1.3 * (.6 * fine[0](x, y) + .4 * fine[1](x, y) - .5));
            const u = (x / n + .07 * (cloud - .5)) * cells + cells, v = (y / n + .07 * (soft[1](x, y) - .5)) * cells + cells, i = floor(u), j = floor(v);
            let near = 9, next = 9;
            for (let b = -1; b < 2; ++b) for (let a = -1; a < 2; ++a) {
                const k = (j + b) % cells * cells + (i + a) % cells, d = hypot(u - i - a - px[k], (v - j - b - py[k]) * 1.2);
                if (d < near) { next = near; near = d; } else if (d < next) next = d;
            }
            out[at + 2] = 255 * clamp(1 - 2.3 * (next - near)) ** 1.3;
        }
        return texture(out, n, n, true);
    }

    // The signs of player-marks.js, one beside the other.
    function paintMarks() {
        const c = Object.assign(document.createElement("canvas"), { width: 1024, height: 128 }).getContext("2d");
        const forms = ["M6 1.4A4.6 4.6 0 1 1 5.99 1.4Z", "M1.9 1.9H10.1V10.1H1.9Z", "M6 1.1L10.9 10.2H1.1Z", "M6 .8L11.2 6L6 11.2L.8 6Z",
            "M4.4 1.4H7.6V4.4H10.6V7.6H7.6V10.6H4.4V7.6H1.4V4.4H4.4Z", "M6 .6L7.7 4L11.5 4.5L8.7 7.1L9.4 10.9L6 9.1L2.6 10.9L3.3 7.1L.5 4.5L4.3 4Z",
            "M1.5 1.1H10.5V6.5L9 9L6 11.4L3 9L1.5 6.5Z", "M.5 2L3.5 5.4L6 .6L8.5 5.4L11.5 2L10 10.3H2Z"];
        forms.forEach((d, i) => { c.setTransform(9, 0, 0, 9, 128 * i + 10, 10); c.fillStyle = "#fff"; c.fill(new Path2D(d)); });
        return texture(c.canvas, 1024, 128, false);
    }

    // The name for the stern board, painted once.
    const names = new Map();
    function nameplate(name) {
        if (!names.has(name)) {
            const c = Object.assign(document.createElement("canvas"), { width: 256, height: 58 }).getContext("2d");
            c.textAlign = "center"; c.textBaseline = "middle"; c.fillStyle = "#fff";
            c.font = "bold 44px Georgia, 'Times New Roman', serif";
            c.fillText(name, 128, 31, 244);
            if (names.size > 40) { for (const t of names.values()) gl.deleteTexture(t); names.clear(); }
            names.set(name, texture(c.canvas, 256, 58, false));
        }
        return names.get(name);
    }

    function solid({ vertices, indices, wide, count }) {
        const vao = gl.createVertexArray(), a = gl.createBuffer(), b = gl.createBuffer();
        gl.bindVertexArray(vao);
        gl.bindBuffer(gl.ARRAY_BUFFER, a);
        gl.bufferData(gl.ARRAY_BUFFER, vertices, gl.STATIC_DRAW);
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, b);
        gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, indices, gl.STATIC_DRAW);
        [[3, 0], [3, 3], [2, 6], [4, 8], [1, 12]].forEach(([n, at], i) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, STRIDE * 4, at * 4); });
        gl.bindVertexArray(null);
        return { vao, buffers: [a, b], count, type: wide ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT };
    }

    // A mesh once it is needed: key and the function that builds it.
    api.shape = (key, build) => {
        if (!shapes.has(key)) { const made = build(); shapes.set(key, { ...made, vertices: null, indices: null, solid: solid(made) }); }
        return shapes.get(key);
    };
    // A mesh that changes now and then, in place of an older one.
    const release = old => { if (old) { gl.deleteVertexArray(old.solid.vao); for (const b of old.solid.buffers) gl.deleteBuffer(b); } };
    api.melt = (old, made) => { release(old); return made && { solid: solid(made) }; };
    let heard = null;
    api.records = f => { heard = f; };
    // Another match counts its blows from the beginning.
    api.forget = () => { struck = 0; known.clear(); if (gl && !gl.isContextLost()) tidy(-1); };
    api.ship = (kind, figurehead = 0) => api.shape("ship " + kind + figurehead + host.level, () => buildShip(kind, { detail: host.level ? 1 : 0, figurehead }));

    function people(team) {
        if (!sheets.has(team)) {
            const canvas = paintPeople(team, host.budget.weak ? 4 : 5);
            sheets.set(team, { texture: texture(canvas, 0, 0, false) });
            canvas.width = canvas.height = 0;
        }
        const own = sheets.get(team);
        own.used = clock;
        return own.texture;
    }

    // The painted parts of harbours and yards, fetched when the first one is seen.
    const works = {};
    function painted(name) {
        const own = works[name] ??= {};
        own.used = clock;
        if (!own.asked) {
            own.asked = true;
            host.art?.(name).then(image => { own.image = image; }, () => { setTimeout(() => { own.asked = false; }, 15000); });
        }
        if (own.image && !own.texture) {
            let source = own.image;
            if (host.budget.weak) {
                source = Object.assign(document.createElement("canvas"), { width: own.image.width / 2, height: own.image.height / 2 });
                const c = source.getContext("2d");
                c.imageSmoothingQuality = "high";
                c.drawImage(own.image, 0, 0, source.width, source.height);
            }
            own.texture = texture(source, 0, 0, false);
            own.image = null;
            if (host.budget.weak) source.width = source.height = 0;
        }
        return own.texture;
    }

    api.painted = painted;
    // Whatever has not been seen for a while gives its memory back.
    const REST_TIME = 45000;
    function tidy(rest = REST_TIME) {
        for (const [team, own] of sheets) if (clock - own.used > rest) { gl.deleteTexture(own.texture); sheets.delete(team); }
        for (const [name, own] of Object.entries(works)) if (own.texture && clock - own.used > rest) { gl.deleteTexture(own.texture); delete works[name]; }
        if (scene && clock - scene.used > rest) { drop(scene); scene = null; }
        if (mirror && clock - mirror.used > rest) { drop(mirror); mirror = null; }
    }
    function drop(old) { gl.deleteFramebuffer(old.frame); gl.deleteTexture(old.picture); old.near && gl.deleteTexture(old.near); old.buffer && gl.deleteRenderbuffer(old.buffer); }

    // Twice the points of the display, but for a whole harbour no more than this many.
    const AREA = 1.25e6;
    function target(old, w, h, depth) {
        if (old && old.w >= w && old.h >= h) { old.used = clock; return old; }
        if (old) drop(old);
        // Begin with room for a ship, so that the first ones do not make it grow again and again.
        if (!old && !host.budget.weak) { w = max(w, depth ? 896 : 512); h = max(h, depth ? 768 : 512); }
        w = ceil(max(w, old?.w ?? 0) / 128) * 128; h = ceil(max(h, old?.h ?? 0) / 128) * 128;
        const plain = (format, inner, type, filter) => {
            const t = gl.createTexture();
            gl.activeTexture(gl.TEXTURE0 + UNIT.picture);
            gl.bindTexture(gl.TEXTURE_2D, t);
            gl.texImage2D(gl.TEXTURE_2D, 0, inner, w, h, 0, format, type, null);
            for (const key of [gl.TEXTURE_MIN_FILTER, gl.TEXTURE_MAG_FILTER]) gl.texParameteri(gl.TEXTURE_2D, key, filter);
            for (const key of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, key, gl.CLAMP_TO_EDGE);
            return t;
        };
        const made = { w, h, used: clock, frame: gl.createFramebuffer(), picture: plain(gl.RGBA, gl.RGBA8, gl.UNSIGNED_BYTE, depth ? gl.NEAREST : gl.LINEAR) };
        gl.bindFramebuffer(gl.FRAMEBUFFER, made.frame);
        gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, made.picture, 0);
        if (depth) {
            made.near = plain(gl.DEPTH_COMPONENT, gl.DEPTH_COMPONENT16, gl.UNSIGNED_SHORT, gl.NEAREST);
            gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, made.near, 0);
        } else {
            made.buffer = gl.createRenderbuffer();
            gl.bindRenderbuffer(gl.RENDERBUFFER, made.buffer);
            gl.renderbufferStorage(gl.RENDERBUFFER, gl.DEPTH_COMPONENT16, w, h);
            gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, made.buffer);
        }
        return made;
    }

    function bind(unit, t) { gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, t); }

    function prepare() {
        gl = host.gl;
        if (grain) return;
        grain = paintGrain(); marks = paintMarks();
        const batch = layout => {
            const vao = gl.createVertexArray(), buffer = gl.createBuffer(), stride = layout.reduce((a, b) => a + b, 0);
            gl.bindVertexArray(vao); gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
            let at = 0;
            layout.forEach((n, i) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, 4 * stride, 4 * at); at += n; });
            return { vao, buffer, stride, instanced(n) { for (let i = 0; i < n; ++i) gl.vertexAttribDivisor(i, 1); return this; } };
        };
        batches = { figures: batch([4, 4, 4, 2]).instanced(4), cards: batch([4, 4, 4, 4, 4, 4, 4, 4]).instanced(8), foam: batch([2, 4]), soft: batch([4, 4, 4]).instanced(3), none: { vao: gl.createVertexArray() } };
    }
    function fill(batch, list) {
        gl.bindVertexArray(batch.vao);
        gl.bindBuffer(gl.ARRAY_BUFFER, batch.buffer);
        gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(list), gl.DYNAMIC_DRAW);
        return list.length / batch.stride;
    }

    // One solid with its moving parts.
    function drawSolid(entry, part) {
        const { at } = entry, bones = new Float32Array(128);
        for (let i = 0; i < 8; ++i) bones.set(part.bones?.[i] ?? mat.turn(0, 0, 0), 16 * i);
        gl.uniformMatrix4fv(at.body, false, part.body);
        gl.uniformMatrix4fv(at.bones, false, bones);
        gl.uniform4fv(at.cloth, part.cloth ?? [0, 0, 0, 0, 0, 0, 0, 0]);
        gl.uniform3fv(at.wind, part.wind ?? [1, 0, .6]);
        gl.uniform1f(at.build, part.build ?? 2);
        gl.uniform1f(at.painted, part.painted ?? 1);
        gl.uniform1f(at.glow, part.glow ?? .5);
        gl.uniform1f(at.swell, part.swell ?? 0);
        gl.uniform1f(at.hoist, part.hoist ?? 1);
        gl.uniform3fv(at.team, TEAMS[part.team ?? 0]);
        gl.uniform1f(at.slot, part.team ?? 0);
        const holes = new Float32Array(12);
        if (part.holes) holes.set(part.holes);
        gl.uniform4fv(at.holes, holes);
        gl.bindVertexArray(part.shape.solid.vao);
        gl.drawElements(gl.TRIANGLES, part.shape.solid.count, part.shape.solid.type, 0);
    }

    // view: [viewX, viewY], frame: part of the world in map units.
    function drawScene(s, to, w, h, view, frame, cut) {
        gl.bindFramebuffer(gl.FRAMEBUFFER, to.frame);
        gl.viewport(0, 0, w, h);
        gl.enable(gl.SCISSOR_TEST); gl.scissor(0, 0, w, h);
        gl.clearColor(0, 0, 0, 0); gl.clearDepth(1);
        gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
        gl.disable(gl.SCISSOR_TEST);
        gl.disable(gl.BLEND); gl.enable(gl.DEPTH_TEST);
        const common = entry => {
            gl.useProgram(entry.p);
            gl.uniform3fv(entry.at.viewX, view[0]); gl.uniform3fv(entry.at.viewY, view[1]);
            gl.uniform4fv(entry.at.frame, frame);
            gl.uniform1f(entry.at.cut, cut);
        };
        let entry = program("solid", code.solidVertex, code.solidFragment);
        if (entry.broken) return;
        common(entry);
        gl.uniform1f(entry.at.time, time);
        const plate = nameplate(s.name ?? "");
        bind(UNIT.grain, grain); bind(UNIT.sheet, marks); bind(UNIT.picture, plate);
        // A ghost only casts the shadow of what is painted.
        for (const part of s.parts) if (!(cut ? part.wave : part.ghost)) drawSolid(entry, part);
        for (const [name, list] of Object.entries(s.cards ?? {})) {
            const sheet = list.length && painted(name);
            if (!sheet) continue;
            const e = program("card", code.cardVertex, code.cardFragment);
            if (e.broken) break;
            common(e);
            bind(UNIT.sheet, sheet);
            gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, fill(batches.cards, list));
        }
        if (!s.figures.length) return;
        entry = program("figure", code.figureVertex, code.figureFragment);
        if (entry.broken) return;
        common(entry);
        const list = [];
        for (const f of s.figures) {
            if (f.rope) {
                // Short strokes, one after the other.
                for (let i = 0; i + 1 < f.rope.length; ++i) {
                    const [a, b] = [f.rope[i], f.rope[i + 1]], u = b[0] - a[0], v = (b[2] - a[2]) - TILT * (b[1] - a[1]), l = hypot(u, v) + .6;
                    list.push((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2, 1, -l / 2, -.45, l, .9, 14.5 / COLUMNS, 6.5 / ROWS, .02 / COLUMNS, .3 / ROWS, 199, Math.atan2(v, u));
                }
                continue;
            }
            const flip = f.flip ? -1 : 1, size = (f.size ?? 1) * CELL;
            list.push(f.at[0], f.at[1], f.at[2], f.near ?? 1.2,
                -flip * FOOT[0] / CELL * size, -(CELL - FOOT[1]) / CELL * size, flip * size, size,
                f.column / COLUMNS, f.row / ROWS, 1 / COLUMNS, 1 / ROWS, f.row === 6 ? f.column === 2 ? 248 : 249 : 200 + s.figures.indexOf(f) % 40, f.turn ?? 0);
        }
        bind(UNIT.sheet, people(s.team ?? 0));
        const n = fill(batches.figures, list);
        gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, n);
    }

    // ---- What a ship is doing ----
    function track(r) {
        let k = known.get(r.id);
        if (!k || hypot(r.x - k.x, r.y - k.y) > 90) known.set(r.id, k = { x: r.x, y: r.y, heading: r.heading, turning: 0, wheel: 0, set: r.set ?? 1, heel: 0, trail: [], gone: 0, brace: 0, seed: (r.id * .618) % 1 });
        k.seen = time;
        if (step > 0) {
            let d = r.heading - k.heading; d -= 2 * PI * round(d / (2 * PI));
            k.turning += (d / step - k.turning) * min(1, step * 3);
            k.wheel += (clamp(k.turning * 7, -4.4, 4.4) - k.wheel) * min(1, step * 2.6);
            k.heel += (clamp(k.turning * .5, -.14, .14) - k.heel) * min(1, step * 1.2);
            k.heading = r.heading;
            k.gone += hypot(r.x - k.x, (r.y - k.y) / TILT);
        }
        k.x = r.x; k.y = r.y;
        watchWounds(k, r, time);
        const last = k.trail.at(-1);
        if ((r.afloat ?? 1) > .5 && (r.speed ?? 0) > 1 && (!last || hypot(r.x - last.x, (r.y - last.y) / TILT) > 5))
            k.trail.push({ x: r.x, y: r.y, heading: r.heading, time, power: clamp(r.speed / 26, 0, 1.3) });
        while (k.trail.length && time - k.trail[0].time > 11) k.trail.shift();
        return k;
    }

    // Parts and people of a ship, relative to its anchor.
    function assemble(r, k) {
        const shape = api.ship(r.kind ?? "carrack", r.figurehead ?? 0), calm = still.matches ? 0 : 1, afloat = r.afloat ?? 1;
        const c = cos(r.heading), d = sin(r.heading), wave = (x, y) => swellAt(r.x + c * x - d * y, r.y + TILT * (d * x + c * y), time) * calm * afloat;
        const bow = wave(34, 0), stern = wave(-34, 0), port = wave(0, -14), board = wave(0, 14), own = .3 * sin(time * 1.3 + 6 * k.seed) * calm * afloat;
        const pitch = (r.pitch ?? 0) + .034 * (bow - stern) + .006 * own + .012 * (r.speed ?? 0) / 26;
        const roll = (r.roll ?? 0) + .115 * (board - port) + .050 * own - k.heel;
        const hurt = (k.wounds?.length ?? 0), lean = hurt || k.list || k.jolt ? listing(k, r, step, time) : { pitch: 0, roll: 0, z: 0 };
        const body = mat.turn(0, 0, (r.z ?? 0) + .8 * wave(0, 0) + lean.z, r.heading, pitch + lean.pitch, roll + lean.roll);
        // The wind blows over the world; the yards are braced so that the sails draw.
        const blow = 2.55 + .18 * sin(time * .21), off = Math.atan2(sin(blow - r.heading), cos(blow - r.heading));
        // To the side on which more canvas is seen, and not back and forth.
        const shown = way => abs(sin(r.heading + .5 * way));
        if (!k.tack || shown(-k.tack) > shown(k.tack) + .22) k.tack = k.tack ? -k.tack : shown(1) > shown(-1) ? 1 : -1;
        const wanted = .48 * k.tack + .06 * sin(time * .3);
        k.brace += (wanted - k.brace) * min(1, step * .8);
        const gust = .5 + .5 * sin(time * .7 + 9 * k.seed) * calm;
        // Canvas is set and furled by hand.
        k.set += clamp((r.set ?? 1) - k.set, -.45 * step, .45 * step);
        const set = r.launched ? k.set = r.set : k.set;
        const fill = (r.fill ?? clamp(.25 + (r.speed ?? 0) / 30)) * (.86 + .14 * gust);
        const bones = [], cloth = [0, 0, 0, 0, 0, 0, 0, 0];
        shape.sails.forEach((s, i) => {
            bones[s.bone] = mat.turn(s.x, 0, s.z, k.brace * (i ? 1.15 : 1));
            // The yard of the great sail breaks first.
            if (hurt > 1 && !i) bones[s.bone] = mat.turn(s.x + 1, 0, s.z - 8, k.brace, .05, (-.40 + .035 * sin(time * 1.3) * calm) * (1 - .8 * clamp(((r.mend ?? 0) - .3) / .6)));
            const rip = hurt > 1 ? i ? 1 : 2 : hurt && !i ? 1 : 0;
            // Torn canvas stays at its yard.
            cloth.splice(4 * (s.bone - 1), 4, clamp(max(set, rip > 1 ? .8 : 0) * (i ? 1.25 : 1.1) - (i ? .25 : 0)), fill * (rip ? .7 : 1), .8 * sin(time * 1.1 + i) * (1 - fill), rip);
        });
        bones[BONE.rudder] = mat.turn(...shape.rudder, clamp(-k.wheel * .12, -.55, .55));
        bones[BONE.wheel] = spin(...shape.wheel.map((v, i) => i === 2 ? v + 4.4 : v), k.wheel);
        if (k.wounds?.some(w => w.side === 0)) {
            bones[BONE.sprit] = mat.about([shape.head[0] + 2, 0, shape.head[2] + 2.6], .5, -1.45);
            bones[BONE.stay] = new Float32Array([0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,1]);
        }
        const team = r.team ?? 0, build = r.build ?? 2, parts = [{ shape, body, bones, cloth, team, build, painted: r.painted ?? 1, hoist: r.hoist ?? 1,
            wind: [cos(off), sin(off), .75], glow: .5 + .5 * sin(time * 3.1 + 7 * sin(time * 1.7)) * calm }];
        if (r.cargo) parts.push({ shape: api.shape("cargo " + (r.kind ?? "carrack"), () => buildCargo(shape)), body, team, build: r.cargo / 10 });
        const swell = afloat * clamp((r.speed ?? 0) / 26, 0, 1.4) + (r.plough ?? 0);
        if (swell > .05) parts.push({ shape: api.shape("bow " + (r.kind ?? "carrack"), () => buildBowWave(shape)), body: mat.turn(0, 0, 0, r.heading), team, wave: true, swell });
        const figures = [];
        // Now and then two dolphins keep company with a ship under full sail.
        const visit = (time + 71 * k.seed) % 71 - 12, way = k.seed > .5 ? 1 : -1;
        if (calm && visit > 0 && visit < 11 && (r.speed ?? 0) > 18) for (let i = 0; i < 2; ++i) {
            const beat = visit / 2.1 + .37 * i, hop = (beat % 1) * 2, q = 2 * hop - 1, x = -6 - 15 * i + 7 * (hop - .5) + 1.5 * visit - 8, y = way * (47 + 10 * i);
            if (hop < 1) parts.push({ shape: api.shape("dolphin", buildDolphin), body: mat.turn(c * x - d * y, d * x + c * y, 11 * (1 - q * q) - 3, r.heading, -.85 * q).map((v, j) => j < 12 ? 1.75 * v : v), team });
            for (const [at, side] of [[0, -6], [1, 6]]) {
                const age = (hop - at + 2) % 2;
                if (age < .5) for (let j = 0; j < 5; ++j) { const u = x + side * .4 + 3 * sin(j * 2.4) * (.4 + age * 2); figures.push({ at: [c * u - d * y, d * u + c * y, 7 * age * (1 + .2 * j) - 13 * age * age], column: j ? 0 : 1, row: 6, size: .42 - .4 * age }); }
            }
        }
        let wide = figures.length ? 24 : 0;
        const soft = [], rings = [], about = { api, shape, body, mat, parts, figures, soft, rings, time, calm, detail: host.level > 0, level: host.level, team, heading: r.heading, r };
        if (hurt || k.patches?.length) damage(r, k, about);
        if (r.sunk) { sinking(r, k, about); wide = 46; }
        if (k.hit) { const age = time - k.hit.time; if (age > 2.5 || age < 0) k.hit = null; else { burst(k.hit, age, about, k.wounds?.at(-1)); wide = max(wide, 30); } }
        if (r.beach) { plank(r, k, about, host); wide = max(wide, 30); } else k.plank = 0;
        if (r.crew && !(r.sunk > .12)) {
            crew(r, k, shape, body, figures, calm);
            deckCrowd(r, k, { shape, api, time, step, calm, figures, at: p => mat.apply(body, p), landing: boarding(r.id) });
        }
        return { shape, body, parts, figures, soft, rings, team, afloat, k, name: r.name, wide };
    }

    // Which painted view shows somebody looking in a direction.
    api.look = (a, pose, row = 0) => {
        // Who walks shows the side as long as the way on the screen runs more across than up or down.
        const strides = pose >= POSE.walk && pose < POSE.walk + 4 || pose >= POSE.carry && pose < POSE.carry + 4;
        const y = sin(a), side = abs(y) < (strides ? .93 : .62);
        const view = side ? 0 : y > 0 ? 1 : 2, flip = side && cos(a) < 0;
        if (row === PLAIN) return { ...plainCell(pose, view), flip };
        return row === BARE ? { ...bareCell(pose, view), flip } : { column: pose, row: row + view, flip };
    };

    function crew(r, k, shape, body, figures, calm) {
        const at = p => mat.apply(body, p);
        // The helmsman's hands follow the wheel.
        figures.push({ at: at(shape.helm), ...api.look(r.heading, POSE.wheel + (floor(abs(k.wheel) * 1.6 + 40) & 1), 3), near: 2 });
        // Now and then somebody climbs to the lookout and points at the land.
        const span = 46, turn = (time + 46 * k.seed) % span, { foot, top } = shape.shroud, way = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
        const climb = calm ? clamp((turn - 6) / 7) - clamp((turn - 33) / 6) : 1;
        if (climb > .98) {
            const pointing = (turn > 15 && turn < 21) || (turn > 26 && turn < 30) || !calm, a = r.heading + .9 * sin(floor(turn / 9) * 2.4 + 5 * k.seed);
            figures.push({ at: at(shape.lookout), ...api.look(a, pointing ? POSE.point : POSE.stand, 3), near: -1 });
        } else if (climb > .01) figures.push({ at: at(climb < .88 ? way(foot, top, climb / .88) : way(top, shape.lookout, (climb - .88) / .1)), ...api.look(r.heading - PI / 2, POSE.climb + (floor(climb * 26) & 1), 3), near: 3 });
        else {
            // On deck he walks up and down, and over to the shrouds and back in time.
            const s = sin(time * .23 + k.seed * 9), go = cos(time * .23 + k.seed * 9);
            const over = !calm ? 0 : turn > 20 ? clamp((44 - turn) / 5) : clamp((turn - 1) / 5), deck = [shape.deck.aft[1] + 8 + 7 * s, 9.3, shape.deck.z];
            const crossing = over > 0 && over < 1, back = turn > 20 ? -1 : 1;
            figures.push({ at: at(way(deck, foot, over)), ...api.look(r.heading + (crossing ? Math.atan2(foot[1] - deck[1], (foot[0] - deck[0])) + (back < 0 ? PI : 0) : go < 0 ? PI : 0), !crossing && abs(go) < .25 ? POSE.stand : POSE.walk + (floor(time * 5) & 3), 3) });
        }
    }

    // ---- Foam on the water ----
    // A ring that runs outwards from where the hull went in.
    function circle(list, { x, y, age, heading, size = 1, strength = 1 }) {
        const n = 48, far = (26 + 24 * age) * size, thick = (5 + 3 * age) * (.4 + .6 * size), power = strength * exp(-age * .75), c = cos(heading), d = sin(heading);
        let before = null;
        for (let i = 0; i <= n; ++i) {
            const a = 2 * PI * i / n, wobble = 1 + .03 * sin(a * 5 + age);
            const at = r => { const u = (r * wobble + 20 * size) * cos(a), v = r * wobble * sin(a); return [x + c * u - d * v, y + TILT * (d * u + c * v)]; };
            const ring = [[...at(far - thick), -1, age, power, 2], [...at(far + thick), 1, age, power, 2]];
            if (before) for (const v of [before[0], before[1], ring[0], before[1], ring[1], ring[0]]) list.push(...v);
            before = ring;
        }
    }

    function foam(list, r, k, shape) {
        const power = clamp((r.speed ?? 0) / 26), c = cos(r.heading), d = sin(r.heading);
        const quad = (a, b, e, f) => { for (const v of [a, b, e, b, f, e]) list.push(...v); };
        // Wake from the places the stern has passed.
        const points = k.trail.map(p => ({ ...p, age: time - p.time }));
        if (points.length > 1 && power > .04) points.push({ x: r.x, y: r.y, heading: r.heading, age: 0, power });
        let before = null, off = -30;
        for (const p of points) {
            const a = cos(p.heading), b = sin(p.heading), wide = 10 + 5.6 * p.age ** .82, x = p.x + off * a, y = p.y + off * b * TILT;
            const pair = [-1, 1].map(s => [x - s * b * wide, y + s * a * wide * TILT, s, p.age, p.power * clamp((11 - p.age) / 3), 0]);
            if (before) quad(before[0], before[1], pair[0], pair[1]);
            before = pair;
        }
        if ((r.afloat ?? 1) < .5) return;
        // Along the planks, around the bow.
        const line = shape.outline, n = line.length, strength = clamp(.18 + power + (r.plough ?? 0));
        const path = [...line.map(([x, y], i) => [x, -y, i]), ...line.slice(0, -1).map(([x, y], i) => [x, y, i]).reverse()];
        before = null;
        for (let i = 0; i < path.length; ++i) {
            const [x, y, at] = path[i], a = path[max(0, i - 1)], b = path[min(path.length - 1, i + 1)], l = hypot(b[0] - a[0], b[1] - a[1]) || 1;
            const nx = (b[1] - a[1]) / l, ny = (a[0] - b[0]) / l, fore = (at / (n - 1)) ** 2, wide = 3.5 + strength * (3 + 6 * fore);
            const world = (px, py) => [r.x + c * px - d * py, r.y + TILT * (d * px + c * py)], force = strength * (.35 + .8 * fore);
            const pair = [[...world(x - nx * 2, y - ny * 2), 0, at * 3, force, 1], [...world(x + nx * wide, y + ny * wide), 1, at * 3, force, 1]];
            if (before) quad(before[0], before[1], pair[0], pair[1]);
            before = pair;
        }
    }

    // The broken gold rim of the trebuchet, here on the water and as long as the hull.
    function rim(list, r) {
        const c = cos(r.heading), d = sin(r.heading), wide = 2.2;
        for (let j = 0; j < 4; ++j) {
            let before = null;
            for (let i = -1; i <= 15; ++i) {
                const a = j * PI / 2 - .48 + .96 * clamp(i / 14), u = RIM[0] * cos(a), v = RIM[1] * sin(a), p = -RIM[0] * sin(a), q = RIM[1] * cos(a);
                let x = c * u - d * v, y = TILT * (d * u + c * v), tx = c * p - d * q, ty = TILT * (d * p + c * q);
                const l = hypot(tx, ty); tx /= l; ty /= l;
                const over = i < 0 ? -wide : i > 14 ? wide : 0;
                x += r.x + tx * over; y += r.y + ty * over;
                const pair = [-wide, wide].map(s => [x + 5 * c - ty * s, y + 5 * TILT * d + tx * s, s, over, 1, 3]);
                if (before) for (const v of [before[0], before[1], pair[0], before[1], pair[1], pair[0]]) list.push(...v);
                before = pair;
            }
        }
    }

    // The part of the world that a scene fills, in map units around its anchor.
    const RIM = [64, 34], shipBox = [-68, -112, 136, 158];

    // The place of the view comes with the sea, the ships follow after the meadow.
    let late = [], view = null;
    api.look0 = (...v) => view = v;
    api.draw = () => {
        late = [];
        if (!view || !api.source && !heard?.length && !known.size) return;
        const [x, y, panX, panY, scale, paused] = view;
        const now = performance.now();
        step = !paused && !still.matches && now - clock < 250 ? (now - clock) / 1000 : 0;
        time += step;
        clock = now;
        api.drawn = 0;
        api.view = { x, y, panX, panY, scale, width: host.width, height: host.height };
        if (host.gl.isContextLost()) return;
        const records = api.source ? api.source(time, step) : heard && readRecords(heard);
        if (!records) return;
        prepare();
        const main = gl.getParameter(gl.FRAMEBUFFER_BINDING), V = gl.getParameter(gl.VIEWPORT);
        const px = scale * V[2] / host.width, limit = host.budget.weak ? 1024 : 1792;
        const camera = e => { gl.uniform4f(e.at.camera, panX, panY, scale, 0); gl.uniform2f(e.at.origin, x, y); gl.uniform2f(e.at.resolution, host.width, host.height); };
        const seen = (r, box) => {
            const a = (r.x - x) * scale + panX, b = (r.y - y) * scale + panY;
            return a + (box[0] + box[2]) * scale > 0 && a + box[0] * scale < host.width && b + (box[1] + box[3]) * scale > 0 && b + box[1] * scale < host.height;
        };
        const scenes = [], lace = [];
        for (const b of records.blows ?? []) {
            // A blow is heard and felt once, by both who took part in it.
            if (b.id <= struck) continue;
            struck = b.id;
            const ships = (records.ships ?? []).filter(r => r.id === b.ship || r.id === b.other);
            for (const r of ships) {
                const k = track(r), dx = b.x - r.x, dy = (b.y - r.y) / TILT, c = cos(r.heading), d = sin(r.heading), l = hypot(dx, dy) || 1;
                k.jolt = { time: time - b.age, force: .35 + .8 * b.level, dir: [-(c * dx + d * dy) / l, (c * dy - d * dx) / l] };
                if (r.id === b.ship) k.hit = { ...b, time: time - b.age };
            }
            // A stone beside the ship: the wave lifts it.
            if (b.other === -1 && !b.level) for (const r of records.ships ?? []) {
                const dx = b.x - r.x, dy = (b.y - r.y) / TILT, l = hypot(dx, dy) || 1, c = cos(r.heading), d = sin(r.heading);
                if (l < 130) track(r).jolt = { time: time - b.age - .12, force: .75 * (1 - l / 150), dir: [-(c * dx + d * dy) / l, (c * dy - d * dx) / l] };
            }
            const a = (b.x - x) * scale + panX;
            if (b.age < 1 && a > -200 && a < host.width + 200) host.sound?.(b.level ? "shipcrash" : b.other === -1 ? "splash" : b.other === -2 ? "salvage" : "shipbump", b.level > 1 ? 1 : b.level ? .8 : .5, clamp(a / host.width * 2 - 1, -.9, .9));
        }
        for (const r of records.ships ?? []) {
            const k = track(r);
            if (r.sunk && !k.going) { k.going = true; const a = (r.x - x) * scale + panX; if (a > -200 && a < host.width + 200) host.sound?.("shipsink", .9, clamp(a / host.width * 2 - 1, -.9, .9)); }
            if (!seen(r, [-420, -300, 840, 600])) continue;
            const s = assemble(r, k);
            s.record = r; s.box = r.box ?? shipBox;
            if (s.wide) s.box = [s.box[0] - s.wide, s.box[1], s.box[2] + 2 * s.wide, s.box[3] + s.wide / 2];
            if (!(r.sunk > .6)) foam(lace, r, k, s.shape);
            for (const ring of s.rings) circle(lace, ring);
            if (!seen(r, s.box)) continue;
            r.extend?.(s, api);
            scenes.push(s);
        }
        // Stones that fell into the sea, and what floats there. Drawn with the people of a realm that is here anyway.
        const loose = [...sheets.keys()][0] ?? records.ships?.[0]?.team ?? 0;
        for (const [list, build, box] of [[records.blows?.filter(b => b.other === -1 && !b.level), splash, [-62, -96, 124, 130]], [records.crates, crate, [-26, -24, 52, 44]]])
            for (const r of list ?? []) {
                if (!seen(r, box)) continue;
                const s = { record: r, box, parts: [], figures: [], soft: [], rings: [], team: loose, afloat: 1 };
                build(r, { ...s, api, mat, time, calm: still.matches ? 0 : 1, detail: host.level > 0 });
                for (const ring of s.rings) circle(lace, ring);
                if (s.parts.length || s.figures.length) scenes.push(s);
            }
        const near = r => seen(r, [-260 - host.width / scale, -240 - host.height / scale, 520 + 2 * host.width / scale, 480 + 2 * host.height / scale]);
        if ((records.yards ?? []).some(near) || (records.harbours ?? []).some(near)) painted("art/sea-works.webp");
        if ((clock - tidied) > 5000) { tidied = clock; tidy(); }
        for (const r of records.yards ?? []) {
            if (!seen(r, [-220, -240, 440, 380])) continue;
            const s = assembleYard(r, { api, assemble, track, time, step, calm: still.matches ? 0 : 1 });
            s.record = r;
            if (s.ship.afloat > .1) foam(lace, { ...s.ship, plough: r.launch > 0 ? 1.2 * exp(-max(0, r.launch - 7.4) * .6) : 0 }, s.k, s.shape, s.ship.afloat);
            for (const ring of s.rings) circle(lace, ring);
            scenes.push(s);
        }
        for (const r of records.harbours ?? []) {
            if (!seen(r, [-260, -230, 520, 420])) continue;
            const s = assembleHarbour(r, { api, time, step, calm: still.matches ? 0 : 1 });
            s.record = r;
            scenes.push(s);
        }
        forgetHarbours(time);
        forgetYards(time);
        for (const [id, k] of known) if (time - k.seen > 20) known.delete(id);

        gl.disable(gl.DEPTH_TEST); gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
        const back = () => { gl.bindFramebuffer(gl.FRAMEBUFFER, main); gl.viewport(...V); gl.enable(gl.BLEND); gl.bindVertexArray(batches.none.vao); };
        scenes.sort((a, b) => a.record.y - b.record.y);
        for (const s of scenes) {
            // Snapped to whole points of the screen, two points of the picture each.
            const ax = ((s.record.x - x) * scale + panX) * V[2] / host.width, ay = ((s.record.y - y) * scale + panY) * V[3] / host.height;
            const left = floor(ax + s.box[0] * px), top = floor(ay + s.box[1] * px), w = ceil(s.box[2] * px), h = ceil(s.box[3] * px);
            const frame = [(left - ax) / px, (top - ay) / px, w / px, h / px];
            const rect = [left / V[2] * 2 - 1, 1 - (top + h) / V[3] * 2, w / V[2] * 2, h / V[3] * 2];
            s.place = { w, h, left, top, ax, ay };
            // On the water lie first its shadow and its mirror image.
            const coarse = min(.75, 512 / max(w, h)), mw = max(8, round(w * coarse)), mh = max(8, round(h * coarse));
            const passes = host.level ? [[1, [[1, 0, 0], [0, TILT, 1]], .62], [0, [[1, 0, .43], [0, TILT, .235]], .34]] : [[0, [[1, 0, .43], [0, TILT, .235]], .34]];
            for (const [mirrored, view, strength] of passes) {
                mirror = target(mirror, mw, mh, false);
                // The mirror image lies below the anchor, the shadow to the right of it.
                const f = mirrored ? [frame[0], frame[1] + 60, frame[2], frame[3]] : [frame[0] + 22, frame[1] + 40, frame[2], frame[3]];
                if (mirrored && s.mirror && s.mirrored < .5) continue;
                drawScene(mirrored && s.mirror ? { ...s, parts: s.mirror, figures: [], cards: null } : s, mirror, mw, mh, view, f, 1);
                back();
                const e = program("mirror", code.mirrorVertex, code.mirrorFragment);
                if (e.broken) continue;
                gl.useProgram(e.p); gl.disable(gl.DEPTH_TEST);
                bind(UNIT.picture, mirror.picture); bind(UNIT.grain, grain);
                const dx = (f[0] - frame[0]) * px / V[2] * 2, dy = (f[1] - frame[1]) * px / V[3] * 2;
                gl.uniform4f(e.at.rect, rect[0] + dx, rect[1] - dy, rect[2], rect[3]);
                gl.uniform4fv(e.at.frame, f);
                gl.uniform2f(e.at.offset, s.record.x, s.record.y);
                gl.uniform1f(e.at.time, time); gl.uniform1f(e.at.strength, strength * s.afloat); gl.uniform1f(e.at.mirrored, mirrored);
                gl.uniform2f(e.at.used, mw / mirror.w, mh / mirror.h);
                gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
            }

        }
        const marked = chosen.ship && (records.ships ?? []).find(r => r.id === chosen.ship && !r.sunk);
        if (marked) rim(lace, marked);
        if (lace.length) {
            const e = program("foam", code.foamVertex, code.foamFragment);
            if (!e.broken) {
                gl.useProgram(e.p); camera(e); gl.uniform1f(e.at.time, time); bind(UNIT.grain, grain);
                const n = fill(batches.foam, lace);
                gl.drawArrays(gl.TRIANGLES, 0, n);
            }
        }
        // Only the part that the screen shows, and a little around it for the ink.
        for (const s of scenes) {
            const { left, top } = s.place, l = max(left, -8), t = max(top, -8), w = min(left + s.place.w, V[2] + 8) - l, h = min(top + s.place.h, V[3] + 8) - t;
            const fine = min(2, limit / max(w, h, 1), max(1, Math.sqrt(AREA / max(1, w * h))));
            s.cut = { l, t, w, h, fine, pw: round(w * fine), ph: round(h * fine) };
        }
        // One sheet for all of them: growing in the middle of a picture would reserve the memory twice.
        const shown = scenes.filter(s => s.cut.w >= 1 && s.cut.h >= 1);
        if (shown.length) scene = target(scene, max(...shown.map(s => s.cut.pw)), max(...shown.map(s => s.cut.ph)), true);
        for (const s of shown) {
            const { ax, ay } = s.place, { l, t, w, h, fine, pw, ph } = s.cut;
            const frame = [(l - ax) / px, (t - ay) / px, w / px, h / px], rect = [l / V[2] * 2 - 1, 1 - (t + h) / V[3] * 2, w / V[2] * 2, h / V[3] * 2];
            scene = target(scene, pw, ph, true);
            drawScene(s, scene, pw, ph, [[1, 0, 0], [0, TILT, -1]], frame, 0);
            back();
            const e = program("lay", code.layVertex, code.layFragment);
            if (e.broken) continue;
            gl.useProgram(e.p);
            gl.enable(gl.DEPTH_TEST);
            bind(UNIT.picture, scene.picture); bind(UNIT.nearness, scene.near); bind(UNIT.grain, grain);
            gl.uniform4fv(e.at.rect, rect); gl.uniform4fv(e.at.frame, frame); gl.uniform2f(e.at.used, pw, ph);
            gl.uniform1f(e.at.ink, clamp(.34 * px * fine, 1, 5)); gl.uniform1f(e.at.time, time);
            gl.uniform1f(e.at.anchor, .05 + (s.record.y - y + 6) * .00001);
            gl.uniform1f(e.at.afloat, s.afloat);
            gl.uniform4f(e.at.land, ...(s.land ?? [0, 0, 0, 0]));
            gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
            api.drawn++;
        }
        late = (records.soft ?? []).concat(scenes.flatMap(s => s.soft ?? []));
        gl.enable(gl.DEPTH_TEST);
        host.restore();
    };
    // Smoke and dust, when the houses behind them are drawn.
    api.drawLate = () => {
        const soft = late;
        late = [];
        if (!soft.length || gl.isContextLost()) return;
        const [x, y, panX, panY, scale] = view;
        const camera = e => { gl.uniform4f(e.at.camera, panX, panY, scale, 0); gl.uniform2f(e.at.origin, x, y); gl.uniform2f(e.at.resolution, host.width, host.height); };
        gl.enable(gl.DEPTH_TEST); gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
        if (soft.length) {
            const e = program("soft", code.softVertex, code.softFragment);
            if (!e.broken) {
                gl.useProgram(e.p); camera(e); bind(UNIT.grain, grain);
                const n = fill(batches.soft, soft.flatMap(p => {
                    const a = p.alpha, [u, v, w] = p.colour;
                    return [p.x, p.y, p.size, .05 + ((p.foot ?? p.y) - y + 6) * .00001, u * a, v * a, w * a, p.glow ? 0 : a, p.soft ?? .5, p.turn ?? 0, p.long ?? 1, p.seed ?? 0];
                }));
                gl.depthMask(false);
                gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, n);
                gl.depthMask(true);
            }
        }
        host.restore();
    };
    return api;
}
export { KINDS, POSE };
