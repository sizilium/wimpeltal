// Burning buildings in depth, on the high graphics level only: smoke and tall
// flames behind the house, glowing windows, flames out of roof and walls, small
// ones in front, and sparks. Everything is a pure function of the burn time that
// the engine sends, so it rests with a paused game and needs no state.
// Any other level, a weak device or a failure keeps the one basic flame.
const KIND = { flame: 0, wall: 1, ember: 2, smoke: 3 };
const WORDS = 16;           // floats per instance, the layout of all batches
const LIMIT = 2000;         // instances in one frame, whatever is burning
const PIXEL = .00001;       // depth of one map pixel (BrowserLayer.AddInstances)

const vertex = `#version 300 es
precision highp float;
layout(location=0) in vec4 rect;    // middle, size
layout(location=1) in vec4 look;    // kind, angle, depth, tone
layout(location=2) in vec4 life;    // time, seed, strength, spare
layout(location=3) in vec4 art;     // place in the atlas
uniform vec2 resolution;
uniform vec2 atlasSize;
out vec2 p;
out vec2 uv;
flat out vec4 box;
flat out vec4 state;
flat out vec2 kind;
void main() {
    vec2 corner = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    p = corner * 2. - 1.;
    kind = look.xw;
    state = life;
    vec2 span = art.zw * 2. / atlasSize, start = art.xy / atlasSize;
    uv = start + corner * span;
    box = vec4(start + .5 / atlasSize, start + span - .5 / atlasSize);
    float c = cos(look.y), s = sin(look.y);
    vec2 at = (rect.xy + vec2(.49) + mat2(c, s, -s, c) * (p * rect.zw * .5)) / resolution;
    gl_Position = vec4(at.x * 2. - 1., 1. - at.y * 2., 1. - 2. * look.z, 1.);
}`;

const fragment = `#version 300 es
precision highp float;
uniform sampler2D atlas;
in vec2 p;
in vec2 uv;
flat in vec4 box;
flat in vec4 state;
flat in vec2 kind;
out vec4 pixel;
float hash(vec2 q) {
    vec3 a = fract(q.xyx * vec3(.1031, .11369, .13787));
    a += dot(a, a.yzx + 19.19);
    return fract((a.x + a.y) * a.z);
}
float noise(vec2 q) {
    vec2 i = floor(q), f = fract(q);
    f = f * f * (3. - 2. * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + 1.), f.x), f.y);
}
// Brush colours from the rim to the core. Tone 0 lies far back, 1 in front.
vec3 paint(float heat, float tone) {
    vec3 c = mix(vec3(.62, .07, .015), vec3(.93, .25, .03), smoothstep(.0, .22, heat));
    c = mix(c, vec3(1., .53, .07), smoothstep(.18, .42, heat));
    c = mix(c, vec3(1., .82, .36), smoothstep(.40 + .16 * (1. - tone), .72 + .2 * (1. - tone), heat));
    return mix(c * vec3(.90, .66, .6), c, tone);
}
void main() {
    float t = state.x, seed = state.y, strength = state.z;
    if (kind.x < .5) {
        // One tongue: a rooted, swaying drop whose tip tears off.
        float y = .5 - .5 * p.y;
        float x = p.x + (noise(vec2(seed, y * 1.7 - t * 1.25)) - .5) * 1.25 * y + .16 * sin(t * 2.1 + seed) * y * y;
        // Long strokes that climb, finer ones in between.
        float n = noise(vec2(x * 2.3 + seed, y * 2.2 - t * 2.3)) * .50 +
            noise(vec2(x * 5.2 - seed + y, y * 3.6 - t * 3.5)) * .32 +
            noise(vec2(x * 11. + seed, y * 6.5 - t * 5.2)) * .18;
        float width = (.22 + .68 * smoothstep(0., .30, y)) * pow(max(0., 1. - y), .66);
        float heat = (1. - abs(x) / max(.02, width)) * .70 + (n - .5) * (1.05 + 1.5 * y) - .16 * y;
        float body = smoothstep(.0, .17, heat) * smoothstep(0., .16, y) * (1. - smoothstep(.84, 1., abs(p.x))) *
            (1. - smoothstep(.9, 1., y));
        if (body < .01) discard;
        float a = body * (.60 + .38 * smoothstep(0., .45, heat)) * strength;
        pixel = vec4(paint(heat * .92, kind.y) * a, a * .93);
        return;
    }
    if (kind.x < 1.5) {
        // The facade itself: fire light on the painted wall, embers glowing in
        // windows, doors and joints. Purely added, so the wall stays readable.
        vec4 wall = texture(atlas, clamp(uv, box.xy, box.zw));
        if (wall.a < .01) discard;
        float y = .5 - .5 * p.y;
        // Not on the outline, which is as dark as a window.
        vec2 d = (box.zw - box.xy) * .024;
        float within = min(min(texture(atlas, clamp(uv + vec2(d.x, 0.), box.xy, box.zw)).a, texture(atlas, clamp(uv - vec2(d.x, 0.), box.xy, box.zw)).a),
            min(texture(atlas, clamp(uv + vec2(0., d.y), box.xy, box.zw)).a, texture(atlas, clamp(uv - vec2(0., d.y), box.xy, box.zw)).a));
        float dark = smoothstep(.5, 1., within) * (1. - smoothstep(.10, .34, max(wall.r, max(wall.g, wall.b)) / wall.a));
        float n = noise(p * vec2(2.6, 3.1) + vec2(seed, t * 1.6)) * .6 + noise(p * 7. + vec2(-seed, t * 2.9)) * .4;
        float lick = .5 + .5 * n + .10 * sin(t * 11. + seed);
        vec3 light = wall.rgb * vec3(1., .40, .10) * lick * lick * (.64 - .36 * y);
        float inside = dark * smoothstep(.34, .72, n + .12);
        light += mix(vec3(.85, .16, .02), vec3(1., .66, .16), smoothstep(.45, .75, n)) * inside * wall.a * .95;
        // The soft edge of the sprite already hides the flames behind it and
        // would show a thin line of meadow. Give it their colour.
        float rim = (1. - wall.a) * min(1., strength * 1.4) * .85 * smoothstep(.1, .5, y);
        pixel = vec4(light * strength + vec3(.98, .38, .05) * rim, rim);
        return;
    }
    if (kind.x < 2.5) {
        // A spark: hot grain, short tail below it, soft halo.
        float d = length(vec2(p.x, p.y < 0. ? p.y : p.y * .62));
        float core = 1. - smoothstep(.16, .40, d), halo = max(0., 1. - length(p));
        vec3 c = mix(vec3(.95, .20, .03), vec3(1., .80, .32), t);
        float a = max(core, halo * halo * .7) * strength;
        if (a < .01) discard;
        pixel = vec4(mix(c, vec3(1., .95, .72), core * t * .7) * a, a * core * .8);
        return;
    }
    // Smoke: a soft, brushed ball, lit from below while it is young.
    float n = noise(p * 1.7 + vec2(seed, t * .5)) * .6 + noise(p * 3.9 + vec2(-seed, t * .8)) * .4;
    float a = smoothstep(.0, .85, 1. - length(p) + (n - .5) * .9) * (1. - smoothstep(.65, 1., length(p))) * strength;
    if (a < .01) discard;
    vec3 c = mix(vec3(.13, .11, .105), vec3(.34, .31, .29), n * .8 + .12 - p.y * .18);
    c += vec3(.62, .20, .04) * kind.y * smoothstep(-.3, .9, p.y);
    pixel = vec4(c * a, a);
}`;

const smooth = (a, b, v) => { const u = Math.max(0, Math.min(1, (v - a) / (b - a))); return u * u * (3 - 2 * u); };
// A fixed number between 0 and 1 for a place and a part of it.
const pick = (a, b) => {
    let h = Math.imul(a + 1 | 0, 0x9E3779B1) ^ Math.imul(b + 7 | 0, 0x85EBCA6B);
    h = Math.imul(h ^ h >>> 15, 0xC2B2AE35);
    h = Math.imul(h ^ h >>> 13, 0x27D4EB2F);
    return ((h ^ h >>> 16) >>> 0) / 4294967296;
};

export function createBlaze(host) {
    let gl, program, building, at, batch, failed = false;
    let source = new Float32Array(64 * WORDS);
    const out = new Float32Array(LIMIT * WORDS);
    let used = 0, fires = 0, lastFires = 0, z = 0;
    const calm = matchMedia("(prefers-reduced-motion: reduce)");
    const wanted = () => !failed && host.budget.quality === 2 && !host.budget.weak && host.menuVisible === false;

    // Compiled in the background with the first map, long before it burns.
    function prepare() {
        gl = host.gl;
        if (gl.isContextLost()) return;
        if (!building) {
            building = gl.createProgram();
            for (const [type, code] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
                const shader = gl.createShader(type);
                gl.shaderSource(shader, code);
                gl.compileShader(shader);
                gl.attachShader(building, shader);
                gl.deleteShader(shader);
            }
            gl.linkProgram(building);
            return;
        }
        const parallel = gl.getExtension("KHR_parallel_shader_compile");
        if (parallel && !gl.getProgramParameter(building, parallel.COMPLETION_STATUS_KHR)) return;
        if (!gl.getProgramParameter(building, gl.LINK_STATUS)) {
            failed = true;
            console.warn("Layered fire is off: " + (gl.getAttachedShaders(building) ?? [])
                .map(s => gl.getShaderInfoLog(s)).join(" ") + gl.getProgramInfoLog(building));
            return;
        }
        program = building;
        at = { resolution: gl.getUniformLocation(program, "resolution"), atlasSize: gl.getUniformLocation(program, "atlasSize") };
        batch = host.batch();
        restore();
    }
    function restore() {
        gl.useProgram(host.program);
        gl.bindVertexArray(host.stream.vao);
        gl.bindBuffer(gl.ARRAY_BUFFER, host.stream.buffer);
    }

    function put(kind, x, y, w, h, angle, tone, time, seed, strength, ax = 0, ay = 0, aw = 0, ah = 0) {
        if (used >= LIMIT || strength <= .01 || w <= 0 || h <= 0) return;
        const o = used++ * WORDS;
        out[o] = x; out[o + 1] = y; out[o + 2] = w; out[o + 3] = h;
        out[o + 4] = kind; out[o + 5] = angle; out[o + 6] = z; out[o + 7] = tone;
        out[o + 8] = time; out[o + 9] = seed; out[o + 10] = strength; out[o + 11] = 0;
        out[o + 12] = ax; out[o + 13] = ay; out[o + 14] = aw; out[o + 15] = ah;
    }

    // One burning building, unpacked from the flame the engine sends.
    function read(o) {
        const phase = source[o + 12], width = source[o + 8] - 8, scale = source[o + 2] / source[o + 8];
        return {
            scale, phase, width, time: source[o + 13], wall: source[o + 15], height: source[o + 9] / 1.36 - 9,
            id: Math.round(source[o + 14]) + 131 * Math.round(width),
            left: source[o] + 4 * scale, floor: source[o + 1] + source[o + 3], depth: source[o + 10],
            ax: source[o + 4], ay: source[o + 5],
            // The roof comes down while the facade fades (RenderBuilding.DrawFire).
            stand: 1 - .55 * smooth(.42, .72, phase)
        };
    }
    // Many fires in one picture share the budget. Leave single parts out; the
    // places of the others stay, so nothing jumps when one more house burns.
    const share = () => Math.min(1, 8 / Math.max(1, lastFires));
    const spared = (f, part) => pick(f.id, part) > .35 + .65 * share();
    const row = f => Math.max(3, Math.min(8, Math.round(f.width / 12)));

    // A row of tongues. Each catches and dies in its own time.
    function tongues(f, layer, count, tone, from, to, base, tall, wide, speed) {
        for (let i = 0; i < count; ++i) {
            if (spared(f, 9000 + 16 * layer + i)) continue;
            const r = n => pick(f.id + 977 * layer, i * 16 + n);
            const catches = r(0) * .13, ends = .70 + r(1) * .18;
            const grown = smooth(catches, catches + .11, f.phase) * (1 - smooth(ends, ends + .14, f.phase));
            if (grown <= 0) continue;
            const beat = f.time * speed * (.8 + r(2) * .45) + r(3) * 40;
            const pulse = .90 + .10 * Math.sin(beat * 2.3) + .07 * Math.sin(beat * 5.1 + 2);
            const x = from + (to - from) * (count > 1 ? (i + .15 + .7 * r(4)) / count : .5);
            // Tallest over the middle of the house.
            const middle = 1 - .42 * Math.abs(2 * x - 1);
            const h = tall * (.60 + .85 * r(5) * r(5)) * middle * (.22 + .78 * grown) * pulse * (.45 + .55 * f.stand);
            const w = wide * (.78 + .5 * r(6)) * (.5 + .5 * grown);
            const foot = base(r(7)) * f.stand;
            put(KIND.flame, f.left + x * f.width * f.scale, f.floor - (foot + h * .5) * f.scale,
                w * f.scale, h * f.scale, .05 + .05 * Math.sin(f.time * .7 + layer), tone, beat, r(8) * 60, Math.min(1, grown * 1.6));
        }
    }
    function smoke(f) {
        const amount = smooth(.02, .16, f.phase) * (1 - smooth(.80, 1, f.phase));
        const count = 9 + 2 * row(f);
        for (let i = 0; i < count; ++i) {
            if (spared(f, 9100 + i)) continue;
            const turn = f.time / (5.5 + 2.5 * pick(f.id, 700 + i)) + i / count, round = Math.floor(turn), u = turn - round;
            const r = n => pick(f.id + 31 * round, 720 + i * 8 + n);
            const size = (.42 + .75 * u) * (15 + f.width * .46) * (.8 + .5 * r(1)) * f.scale;
            const rise = f.height * .55 * f.stand + u * (46 + f.height * .95);
            const x = (.5 + (r(0) - .5) * .6) * f.width + u * u * 22 + 4 * Math.sin(f.time * .5 + i);
            put(KIND.smoke, f.left + x * f.scale, f.floor - rise * f.scale, size, size,
                r(2) * 6, (1 - smooth(.05, .5, u)) * amount, f.time * .5, r(3) * 50,
                .40 * amount * smooth(0, .22, u) * (1 - smooth(.3, 1, u)));
        }
    }
    function behind(f) {
        smoke(f);
        // Rooted behind the wall: far enough in that no foot shows beside it.
        tongues(f, 1, row(f), .15, .20, .80, () => f.height * .26, 34 + f.height * 1.0, 21 + f.width * .26, .72);
    }
    function between(f) {
        tongues(f, 2, row(f), .5, .14, .86, r => f.height * (.30 + .30 * r), 25 + f.height * .62, 15 + f.width * .19, .95);
    }
    function walls(f) {
        if (f.wall > 0 && host.flatAtlas)
            put(KIND.wall, f.left + f.width * f.scale / 2, f.floor - f.wall * f.scale / 2, f.width * f.scale, f.wall * f.scale,
                0, 0, f.time, f.id % 61, smooth(.01, .14, f.phase) * (1 - smooth(.43, .64, f.phase)), f.ax, f.ay, f.width, f.wall);
        // Out of windows, doors and roof edge.
        tongues(f, 3, row(f), .8, .10, .90, r => f.height * (.12 + .55 * r), 15 + f.height * .42, 11 + f.width * .13, 1.2);
    }
    function front(f) {
        // Low at the foot of the wall, so that the house stays visible.
        tongues(f, 4, row(f) + 1, 1, .04, .96, r => 1 + f.height * .06 * r, 12 + f.height * .28, 11 + f.width * .10, 1.4);
    }
    // Sparks and small flying flames. They rise, slow down, drift and go out.
    function embers(f) {
        if (calm.matches) return;
        const count = Math.round(Math.min(96, 38 + f.width * f.height / 100) * share());
        for (let i = 0; i < count; ++i) {
            const flying = i % 6 === 0;
            const span = flying ? .9 + .5 * pick(f.id, 40 + i) : 1.5 + 1.9 * pick(f.id, 40 + i);
            const turn = f.time / span + pick(f.id, 140 + i), round = Math.floor(turn), u = turn - round;
            const born = f.time - u * span;
            if (born < 0) continue;
            const r = n => pick(f.id + 53 * round, 2000 + i * 16 + n);
            // The burn time runs evenly, so the phase at birth is known.
            const then = f.phase * born / Math.max(.01, f.time);
            if (r(0) > smooth(.01, .12, then) * (1 - .85 * smooth(.70, .98, then))) continue;
            const x0 = .06 + .88 * r(1), y0 = f.height * (.12 + .75 * r(2)) * (1 - .72 * smooth(.42, .70, then));
            const lift = (flying ? 20 : 34) + (22 + f.height * .55) * r(3), way = 1 - (1 - u) ** 1.7;
            const swing = 2.2 + 3.5 * r(4), beat = 3 + 4 * r(5), a = u * span * beat + r(6) * 6;
            const wind = 5 + 17 * r(7);
            const x = f.left + (x0 * f.width + swing * Math.sin(a) * u + wind * u * u) * f.scale;
            const y = f.floor - (y0 + lift * way) * f.scale;
            // Lean along the way it flies.
            const angle = Math.atan2(swing * beat * Math.cos(a) * u + 2 * wind * u / span,
                lift * 1.7 * (1 - u) ** .7 / span + 4);
            const fade = smooth(0, .07, u) * (1 - smooth(.55, 1, u));
            if (flying) {
                const size = (5.5 + 5 * r(8)) * (1 - .45 * u) * f.scale;
                put(KIND.flame, x, y, size * .8, size * 1.35, angle * .8, 1, f.time * 1.6 + i, r(9) * 60, fade);
            } else {
                const size = (4 + 3.6 * r(8) * r(8)) * (1 - .4 * u) * f.scale;
                const glint = .78 + .22 * Math.sin(f.time * (9 + 9 * r(9)) + i);
                put(KIND.ember, x, y, size, size * (1.25 + .5 * (1 - u)), angle, 0, Math.max(0, 1 - 1.25 * u), 0, fade * glint);
            }
        }
    }
    // Depth of each part against the engine's flame: the facade lies two map
    // pixels behind it, the ruin one, scaffolding and loose material six.
    const parts = [[-8, behind], [-2.5, between], [-.9, walls], [0, front], [1, embers]];

    return {
        begin() {
            lastFires = fires;
            fires = used = 0;
            if (!program && wanted()) prepare();
        },
        // The sorted batch of flames, fading walls and smoke. Draws it with
        // the parts of each fire in between and returns true, or leaves it.
        draw(id, count, bytes) {
            if (!program || !wanted()) return false;
            const length = count * WORDS;
            if (source.length < length) source = new Float32Array(2 ** Math.ceil(Math.log2(length)));
            bytes.copyTo(new Uint8Array(source.buffer, 0, length * 4));
            const queue = [];
            let burning = 0;
            for (let i = 0; i < count; ++i) {
                const o = i * WORDS;
                if (source[o + 11] !== 11) { queue.push({ z: source[o + 10], item: i }); continue; }
                const f = read(o);
                ++burning;
                for (const [offset, part] of parts) queue.push({ z: f.depth + offset * PIXEL, part, f });
            }
            if (!burning) return false;
            fires += burning;
            queue.sort((a, b) => a.z - b.z);
            const sheet = host.atlas(id);
            host.bindAtlas(id);
            for (let i = 0, j; i < queue.length; i = j) {
                j = i;
                if (queue[i].part) {
                    const first = used;
                    for (; j < queue.length && queue[j].part; ++j) {
                        z = queue[j].z;
                        queue[j].part(queue[j].f);
                    }
                    if (used === first) continue;
                    gl.useProgram(program);
                    gl.uniform2f(at.resolution, host.width, host.height);
                    gl.uniform2f(at.atlasSize, sheet.width, sheet.height);
                    gl.bindVertexArray(batch.vao);
                    gl.bindBuffer(gl.ARRAY_BUFFER, batch.buffer);
                    gl.bufferData(gl.ARRAY_BUFFER, out.subarray(first * WORDS, used * WORDS), gl.STREAM_DRAW);
                    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, used - first);
                    restore();
                } else {
                    while (j < queue.length && !queue[j].part && queue[j].item === queue[i].item + j - i) ++j;
                    host.draw(id, j - i, source.subarray(queue[i].item * WORDS, (queue[i].item + j - i) * WORDS));
                }
            }
            // The light on everything around, from the flames alone.
            let n = 0;
            for (let i = 0; i < count; ++i)
                if (source[i * WORDS + 11] === 11) source.copyWithin(n++ * WORDS, i * WORDS, (i + 1) * WORDS);
            gl.bufferData(gl.ARRAY_BUFFER, source.subarray(0, n * WORDS), gl.STREAM_DRAW);
            host.glow(n);
            return true;
        }
    };
}
