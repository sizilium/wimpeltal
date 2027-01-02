// The sea around an island: swell, surf and beaches. Lakes and rivers are not
// drawn here. One pass over the finished ground, and only where a part of the
// sea or its beach is in view. Purely visual, and the same on every device.
import { seaVertex, seaFragment, rockVertex, rockFragment } from "./sea-shaders.js";

const CELL = 64;         // map units of one drawn square
const INLAND = 56;       // how far a beach reaches at most
// Outline of the front rock in the picture of the group.
const FRONT = [[.05, .72], [.11, .44], [.30, .17], [.60, .07], [.77, .21], [.88, .51], [.96, .79], [.95, .90], [.44, .99], [.15, .93]];
const UNIT = { field: 12, noise: 13, grit: 14, art: 15 };

// How the coast looks at every place: distance to the waterline (positive in
// the sea), kind of beach (0 grass, 1 sand, 2 pebbles, 3 rock), how open the
// place is to the swell, and where a river ends.
export function coastField(columns, rows, level, tiles, q) {
    const width = columns * 32, height = rows * 20;
    const w = Math.ceil(width / q), h = Math.ceil(height / q), n = w * h;
    const at = (u, v) => 2 * (Math.max(0, Math.min(rows - 1, v)) * columns + Math.max(0, Math.min(columns - 1, u)));
    const sea = new Uint8Array(n), fresh = new Float32Array(n);
    const lift = 4 * level;
    for (let j = 0, i = 0; j < h; ++j) {
        const y = (j + .5) * q + lift, v = Math.floor(y / 20), fy = y / 20 - v, odd = v & 1;
        for (let k = 0; k < w; ++k, ++i) {
            const s = ((k + .5) * q + 16 * odd + 16 * fy) / 32, u = Math.floor(s), down = s - u > fy;
            const a = tiles[at(u, v) + 1];
            if (v >= rows || !(a & (down ? 1 : 2))) { sea[i] = v >= rows ? 1 : 0; continue; }
            // The lower corners of a tile stand in the next row, half a tile to the left.
            const left = u - odd;
            const corners = a | tiles[at(left + 1, v + 1) + 1] | tiles[(down ? at(u + 1, v) : at(left, v + 1)) + 1];
            if (corners & 128) sea[i] = 1; else fresh[i] = 1;
        }
    }
    const out = distances(sea, w, h, 0), inside = distances(sea, w, h, 1);
    const distance = new Float32Array(n);
    for (let i = 0; i < n; ++i) distance[i] = (sea[i] ? out[i] - .5 : .5 - inside[i]) * q;
    const smooth = Math.max(1, Math.round(9 / q));
    for (let i = 0; i < 2; ++i) blur(distance, w, h, smooth);
    for (let i = 0; i < 2; ++i) blur(fresh, w, h, Math.round(12 / q));
    const open = Float32Array.from(sea);
    for (let i = 0; i < 2; ++i) blur(open, w, h, Math.round(88 / q));

    // Mountains behind the shore make it rocky, desert makes it sandy.
    const size = columns * rows, rough = new Float32Array(size), dry = new Float32Array(size), land = new Float32Array(size);
    for (let i = 0; i < size; ++i) {
        const flags = tiles[2 * i + 1], type = flags >> 3 & 15;
        if (flags & 3) continue;
        land[i] = 1;
        rough[i] = Math.min(1, Math.max(0, tiles[2 * i] - level) / 16) + (type > 10 ? .4 : 0);
        dry[i] = type > 7 && type < 11 ? 1 : 0;
    }
    for (const values of [rough, dry, land]) for (let i = 0; i < 2; ++i) blur(values, columns, rows, 3);
    const places = lattice(23), details = lattice(71);
    const field = new Float32Array(4 * n);
    for (let j = 0, i = 0; j < h; ++j) {
        const y = (j + .5) * q, v = Math.min(rows - 1, Math.round((y + lift) / 20));
        for (let k = 0; k < w; ++k, ++i) {
            const x = (k + .5) * q, t = v * columns + Math.min(columns - 1, Math.round(x / 32));
            const some = land[t] + .02;
            const chance = .72 * places(x / 430, y / 430) + .28 * details(x / 170, y / 170);
            let kind = 1.35 + 6.2 * (chance - .5) + 2.4 * (rough[t] / some - .42);
            kind += (1 - kind) * Math.min(1, 1.3 * dry[t] / some);
            field[4 * i] = Math.max(-200, Math.min(400, distance[i]));
            field[4 * i + 1] = Math.max(0, Math.min(3, kind));
            field[4 * i + 2] = Math.max(0, Math.min(1, (open[i] - .28) / .42));
            field[4 * i + 3] = Math.min(1, 2 * fresh[i]);
        }
    }
    return { field, w, h };
}

// Exact distance, in cells, to the nearest cell holding the value.
function distances(cells, w, h, value) {
    const far = 1e9, grid = new Float32Array(w * h);
    for (let i = 0; i < grid.length; ++i) grid[i] = cells[i] === value ? 0 : far;
    const longest = Math.max(w, h), line = new Float64Array(longest), hull = new Int32Array(longest), bound = new Float64Array(longest + 1);
    function pass(start, step, count) {
        let k = 0;
        for (let i = 0; i < count; ++i) line[i] = grid[start + i * step];
        hull[0] = 0; bound[0] = -far; bound[1] = far;
        for (let i = 1; i < count; ++i) {
            let s;
            do {
                const p = hull[k];
                s = (line[i] + i * i - line[p] - p * p) / (2 * (i - p));
            } while (s <= bound[k] && --k >= 0);
            hull[++k] = i; bound[k] = s; bound[k + 1] = far;
        }
        k = 0;
        for (let i = 0; i < count; ++i) {
            while (bound[k + 1] < i) ++k;
            grid[start + i * step] = (i - hull[k]) ** 2 + line[hull[k]];
        }
    }
    for (let x = 0; x < w; ++x) pass(x, w, h);
    for (let y = 0; y < h; ++y) pass(y * w, 1, w);
    for (let i = 0; i < grid.length; ++i) grid[i] = Math.sqrt(grid[i]);
    return grid;
}

function blur(values, w, h, radius) {
    if (radius < 1) return;
    const line = new Float32Array(Math.max(w, h)), share = 1 / (2 * radius + 1);
    function pass(start, step, count) {
        for (let i = 0; i < count; ++i) line[i] = values[start + i * step];
        const last = count - 1;
        let sum = line[0] * (radius + 1);
        for (let i = 1; i <= radius; ++i) sum += line[Math.min(last, i)];
        for (let i = 0; i < count; ++i) {
            values[start + i * step] = sum * share;
            sum += line[Math.min(last, i + radius + 1)] - line[Math.max(0, i - radius)];
        }
    }
    for (let y = 0; y < h; ++y) pass(y * w, 1, w);
    for (let x = 0; x < w; ++x) pass(x, w, h);
}

const ease = t => t * t * (3 - 2 * t);
function random(seed) {
    return () => ((seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296);
}

// Smooth values by place, 0 to 1.
function lattice(seed) {
    const n = 32, draw = random(seed * 7919), values = Float32Array.from({ length: n * n }, draw);
    return (x, y) => {
        const i = Math.floor(x), j = Math.floor(y), s = ease(x - i), t = ease(y - j);
        const get = (a, b) => values[(b & n - 1) * n + (a & n - 1)];
        const top = get(i, j) + (get(i + 1, j) - get(i, j)) * s, low = get(i, j + 1) + (get(i + 1, j + 1) - get(i, j + 1)) * s;
        return top + (low - top) * t;
    };
}

// Repeating clouds of noise, spread about the middle.
function clouds(n, first, last, seed) {
    const draw = random(seed), sum = new Float32Array(n * n);
    for (let cells = first, weight = 1; cells <= last; cells *= 2, weight *= .55) {
        const grid = Float32Array.from({ length: cells * cells }, draw), step = n / cells;
        for (let y = 0; y < n; ++y) {
            const v = y / step, j = Math.floor(v), t = ease(v - j), a = j * cells, b = (j + 1) % cells * cells;
            for (let x = 0; x < n; ++x) {
                const u = x / step, i = Math.floor(u), s = ease(u - i), k = (i + 1) % cells;
                const top = grid[a + i] + (grid[a + k] - grid[a + i]) * s, low = grid[b + i] + (grid[b + k] - grid[b + i]) * s;
                sum[y * n + x] += weight * (top + (low - top) * t);
            }
        }
    }
    let mean = 0, spread = 0;
    for (const s of sum) mean += s;
    mean /= sum.length;
    for (const s of sum) spread += (s - mean) ** 2;
    spread = Math.sqrt(spread / sum.length);
    return sum.map(s => Math.max(0, Math.min(1, .5 + .21 * (s - mean) / spread)));
}

// Repeating cells: nearest and second distance, and a value for each stone.
function stones(n, cells, seed, paint, warp, bend = 0) {
    const draw = random(seed), px = [], py = [], tone = [];
    for (let i = 0; i < cells * cells; ++i) { px.push(.12 + .76 * draw()); py.push(.12 + .76 * draw()); tone.push(draw()); }
    for (let y = 0, at = 0; y < n; ++y) for (let x = 0; x < n; ++x, ++at) {
        const u = (x / n + (bend && bend * (warp[at] - .5)) + 1) * cells;
        const v = (y / n + (bend && bend * (warp[(at + 37 * n + 11) % warp.length] - .5)) + 1) * cells;
        const i = Math.floor(u), j = Math.floor(v);
        let near = 9, next = 9, which = 0, dx = 0, dy = 0;
        for (let b = -1; b < 2; ++b) for (let a = -1; a < 2; ++a) {
            const id = (j + b) % cells * cells + (i + a) % cells;
            const ex = u - i - a - px[id], ey = (v - j - b - py[id]) * 1.25, e = Math.sqrt(ex * ex + ey * ey);
            if (e < near) { next = near; near = e; which = id; dx = ex; dy = ey; } else if (e < next) next = e;
        }
        paint(at, near, next, tone[which], dx, dy);
    }
}

// Repeating slabs of broken rock, large between small, with straight edges:
// their light from the upper left, height over the gravel, and own tone.
function slabs(n, cells, seed, rough, warp, paint) {
    const draw = random(seed), sites = [], step = cells / n, FLAT = 1.5, LEAN = .45, reach = rough > .5 ? 2 : 1;
    for (let i = 0; i < cells * cells; ++i) {
        const turn = 6.283 * draw(), tilt = rough * (.25 + .75 * draw()), split = 6.283 * draw();
        sites.push({ x: .08 + .84 * draw(), y: .08 + .84 * draw(), size: rough * 1.1 * draw() ** 3, tone: draw(),
            light: tilt * Math.cos(turn), fold: [Math.cos(split), Math.sin(split), .3 * draw() - .1], bend: tilt * Math.cos(turn + 1.3 + 2 * draw()) });
    }
    const around = [];
    for (let y = 0, at = 0; y < n; ++y) for (let x = 0; x < n; ++x, ++at) {
        const u = x * step + .14 * (warp[at] - .5), v = y * step + .12 * (warp[(at + 91 * n + 57) % warp.length] - .5);
        const i = Math.floor(u), j = Math.floor(v);
        let best = null, count = 0;
        for (let b = -reach; b <= reach; ++b) for (let a = -reach; a <= reach; ++a) {
            const s = sites[(j + b + cells) % cells * cells + (i + a + cells) % cells];
            const dy = (v - j - b - s.y) * FLAT, dx = u - i - a - s.x + LEAN * dy;
            const o = around[count] ??= {};
            ++count;
            o.s = s; o.dx = dx; o.dy = dy; o.power = dx * dx + dy * dy - s.size;
            if (!best || o.power < best.power) best = o;
        }
        // Exact distance to the nearest edge, and which way that edge looks.
        let edge = 9, ex = 0, ey = 0;
        for (let k = 0; k < count; ++k) {
            const o = around[k];
            // A slab much further away has no edge here.
            if (o === best || o.power - best.power > 2.4) continue;
            const nx = best.dx - o.dx, ny = best.dy - o.dy, far = Math.sqrt(nx * nx + ny * ny), e = (o.power - best.power) / (2 * far);
            if (e < edge) { edge = e; ex = nx / far; ey = ny / far; }
        }
        const s = best.s, fold = best.dx * s.fold[0] + best.dy * s.fold[1] - s.fold[2];
        paint(at, edge, -.55 * ex - .83 * ey, s, fold > 0 ? s.light : s.bend, Math.abs(fold));
    }
}

// Where rocks stand: in groups along the rocky shore, a few further out, of
// every size but mostly small. Five numbers each: middle, foot, width, height
// and picture, from the back to the front.
function seaRocks({ field, w, h }, q, shapes) {
    const draw = random(60013), groups = lattice(37), list = [], near = new Map();
    const stepX = 17, stepY = 13;
    for (let y = stepY; y < h * q - stepY; y += stepY) for (let x = stepX; x < w * q - stepX; x += stepX) {
        const px = x + stepX * (draw() - .5), py = y + stepY * (draw() - .5), chance = draw(), large = draw(), turn = draw(), look = draw();
        const at = 4 * (Math.floor(py / q) * w + Math.floor(px / q)), d = field[at], kind = field[at + 1];
        if (d < -9 || d > 105 || kind < 2.1 || field[at + 3] > .08) continue;
        const group = Math.max(0, groups(px / 62, py / 62) - .36) / .5, rocky = Math.min(1, (kind - 2.1) / .5);
        const often = d < 30 ? Math.min(.9, 1.1 * group) + .06 : d < 60 ? .55 * group * group : .30 * group * group * group;
        if (chance > often * rocky) continue;
        const width = (9 + 33 * large ** 2.6 * (.45 + .9 * group)) * (d < 0 ? .7 : 1);
        // Two may touch, but none stands inside another.
        const i = Math.floor(px / 48), j = Math.floor(py / 48);
        let free = true;
        for (let b = -1; b < 2; ++b) for (let a = -1; a < 2; ++a) for (const o of near.get((j + b) * 4096 + i + a) ?? [])
            free &&= Math.hypot(o[0] - px, 1.5 * (o[1] - py)) > .36 * (o[2] + width);
        if (!free) continue;
        // The large group of rocks only where it has room.
        const shape = width > 25 && look < .6 ? 0 : 1 + Math.floor(look * 2.99);
        const rock = [px, py, width, width * shapes[shape], shape + (turn < .5 ? 4 : 0)], key = j * 4096 + i;
        near.has(key) ? near.get(key).push(rock) : near.set(key, [rock]);
        list.push(rock);
    }
    return list.sort((a, b) => a[1] - b[1]);
}

export function createSea(host) {
    const still = matchMedia("(prefers-reduced-motion: reduce)");
    const programs = {};
    let gl, field, noise, grit, art, shapes, batch, stand, rocks = [], plots = [], extent, size, seen, cells, across, shown = "", count = 0, rockCount = 0, time = 40, clock = 0, drawn = 0;

    // The water by level, and the rocks.
    function program(level) {
        if (programs[level]) return programs[level];
        const [vertex, fragment] = level === "rocks" ? [rockVertex, rockFragment] : [seaVertex, seaFragment];
        const p = gl.createProgram();
        for (const [type, code] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
            const shader = gl.createShader(type);
            gl.shaderSource(shader, `#version 300 es\n#define LEVEL ${+level || 0}\nprecision highp float;\n` + code);
            gl.compileShader(shader);
            gl.attachShader(p, shader);
            gl.deleteShader(shader);
        }
        gl.linkProgram(p);
        return programs[level] = { p };
    }

    // Asked for with the first picture, so that the driver can compile meanwhile.
    function uniforms(entry) {
        if (entry.at) return entry.at;
        if (!gl.getProgramParameter(entry.p, gl.LINK_STATUS)) {
            console.warn("The sea cannot be drawn: " +
                (gl.getAttachedShaders(entry.p) ?? []).map(s => gl.getShaderInfoLog(s)).join(" ") + gl.getProgramInfoLog(entry.p));
            entry.at = {};
            entry.broken = true;
            return entry.at;
        }
        entry.at = Object.fromEntries(["camera", "origin", "resolution", "extent", "fieldSize", "time", "field", "noise", "grit", "art"]
            .map(key => [key, gl.getUniformLocation(entry.p, key)]));
        gl.useProgram(entry.p);
        for (const key in UNIT) gl.uniform1i(entry.at[key], UNIT[key]);
        return entry.at;
    }

    function texture(unit, n, pixels, width = n) {
        const t = gl.createTexture();
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(gl.TEXTURE_2D, t);
        gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, n, 0, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
        gl.generateMipmap(gl.TEXTURE_2D);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
        return t;
    }

    function materials() {
        const n = host.budget.weak ? 128 : 256, m = host.budget.weak ? 256 : 512;
        const one = new Uint8Array(4 * n * n), two = new Uint8Array(4 * m * m);
        const soft = clouds(n, 4, 32, 771), other = clouds(n, 4, 32, 9241), fine = clouds(n, 32, 64, 5119);
        for (let i = 0; i < n * n; ++i) {
            one[4 * i] = 255 * soft[i];
            one[4 * i + 1] = 255 * other[i];
            one[4 * i + 3] = 255 * fine[i];
        }
        // Foam lies in a net of thin threads.
        stones(n, 11, 4243, (i, near, next) => { one[4 * i + 2] = 255 * Math.max(0, 1 - 2.4 * (next - near)) ** 1.5; }, soft, .16);
        // Flat broken slabs, and fine gravel of the same kind.
        const uneven = clouds(m, 32, 128, 313), one01 = v => Math.max(0, Math.min(1, v));
        slabs(m, 13, 6007, 1, uneven, (i, edge, facing, s, light, fold) => {
            const grain = uneven[(i * 7 + 13) % uneven.length] - .5, rim = one01(1 - edge / .10);
            const lit = .46 + .30 * light + .20 * (s.tone - .5) + .20 * grain + .42 * facing * rim - .12 * one01(1 - fold / .02);
            two[4 * i] = 255 * one01(lit * (.30 + .70 * one01(edge / .035)));
            two[4 * i + 3] = 255 * one01(.12 + .62 * s.tone + .26 * one01(edge / .16) + .10 * grain);
        });
        slabs(m, 46, 8081, .4, uneven, (i, edge, facing, s, light) => {
            two[4 * i + 1] = 255 * one01((.62 + .30 * light + .16 * facing * one01(1 - edge / .3)) * (.45 + .55 * one01(edge / .10)));
            two[4 * i + 2] = 255 * s.tone;
        });
        noise = texture(UNIT.noise, n, one);
        grit = texture(UNIT.grit, m, two);
        // Four pictures side by side: the group of rocks, the single one tall and low, and the front one of the group.
        const { image, cells: boxes } = host.forest, side = host.budget.weak ? 64 : 128;
        const canvas = Object.assign(document.createElement("canvas"), { width: 4 * side, height: side });
        const ctx = canvas.getContext("2d", { willReadFrequently: true }), group = boxes[6], single = boxes[8], part = .59 * group[3];
        const front = [group[0], group[1] + part, .61 * group[2], group[3] - part];
        shapes = [group[3] / group[2], single[3] / single[2], .56, front[3] / front[2]];
        [group, single, single, front].forEach((box, i) => {
            const u = x => (i + .02 + .96 * x) * side, v = y => (.02 + .96 * y) * side;
            ctx.save();
            if (i === 3) {
                // Only its own outline, without the two behind it.
                ctx.beginPath();
                for (const [x, y] of FRONT) ctx.lineTo(u(x), v(y));
                ctx.clip();
            }
            ctx.drawImage(image, ...box, u(0), v(0), .96 * side, .96 * side);
            ctx.restore();
        });
        const pixels = ctx.getImageData(0, 0, 4 * side, side).data;
        for (let i = 0; i < pixels.length; i += 4) for (let k = 0; k < 3; ++k) pixels[i + k] *= pixels[i + 3] / 255;
        canvas.width = canvas.height = 0;
        art = texture(UNIT.art, side, new Uint8Array(pixels.buffer), 4 * side);
        for (const key of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, key, gl.CLAMP_TO_EDGE);
    }

    return {
        get drawn() { return drawn; },
        map(columns, rows, level, tiles) {
            gl = host.gl;
            if (gl.isContextLost()) return;
            const q = host.budget.weak ? 16 : 8;
            const coast = coastField(columns, rows, level, tiles, q);
            extent = [columns * 32, rows * 20];
            size = [coast.w * q, coast.h * q];
            if (field) gl.deleteTexture(field);
            field = gl.createTexture();
            gl.activeTexture(gl.TEXTURE0 + UNIT.field);
            gl.bindTexture(gl.TEXTURE_2D, field);
            gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA16F, coast.w, coast.h, 0, gl.RGBA, gl.FLOAT, coast.field);
            for (const [key, value] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR],
                [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, key, value);
            // Squares without sea or beach are never drawn.
            across = Math.ceil(extent[0] / CELL);
            cells = Math.ceil(extent[1] / CELL);
            seen = new Uint8Array(across * cells);
            const step = CELL / q;
            for (let j = 0; j < coast.h; ++j) for (let i = 0; i < coast.w; ++i)
                if (coast.field[4 * (j * coast.w + i)] > -INLAND) seen[Math.floor(j / step) * across + Math.floor(i / step)] = 1;
            if (!batch) {
                materials();
                batch = { vao: gl.createVertexArray(), buffer: gl.createBuffer() };
                gl.bindVertexArray(batch.vao);
                gl.bindBuffer(gl.ARRAY_BUFFER, batch.buffer);
                gl.enableVertexAttribArray(0);
                gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 8, 0);
                gl.vertexAttribDivisor(0, 1);
                stand = { vao: gl.createVertexArray(), buffer: gl.createBuffer() };
                gl.bindVertexArray(stand.vao);
                gl.bindBuffer(gl.ARRAY_BUFFER, stand.buffer);
                for (let i = 0; i < 2; ++i) {
                    gl.enableVertexAttribArray(i);
                    gl.vertexAttribPointer(i, i ? 1 : 4, gl.FLOAT, false, 20, 16 * i);
                    gl.vertexAttribDivisor(i, 1);
                }
            }
            rocks = seaRocks(coast, q, shapes);
            if (rocks.length) program("rocks");
            shown = "";
            program(host.level);
            host.restore();
        },
        // Places of yards and harbours: middle and half the width of each.
        // Nothing stands in the surf there.
        keepFree(list) {
            if (list.length === plots.length && list.every((v, i) => v === plots[i])) return;
            plots = list;
            shown = "";
        },
        draw(x, y, panX, panY, scale, paused) {
            const now = performance.now();
            if (!paused && !still.matches && now - clock < 250) time += (now - clock) / 1000;
            clock = now;
            drawn = 0;
            if (!seen || gl.isContextLost()) return;
            const left = Math.max(0, Math.floor((x - panX / scale) / CELL)), top = Math.max(0, Math.floor((y - panY / scale) / CELL));
            const right = Math.min(across - 1, Math.floor((x + (host.width - panX) / scale) / CELL));
            const bottom = Math.min(cells - 1, Math.floor((y + (host.height - panY) / scale) / CELL));
            const key = left + "," + top + "," + right + "," + bottom;
            if (key !== shown) {
                shown = key;
                const list = [];
                for (let j = top; j <= bottom; ++j) for (let i = left; i <= right; ++i) if (seen[j * across + i]) list.push(i, j);
                count = list.length / 2;
                if (count) {
                    gl.bindBuffer(gl.ARRAY_BUFFER, batch.buffer);
                    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(list), gl.DYNAMIC_DRAW);
                }
                const inView = rocks.filter(([a, b]) => a > (left - 1) * CELL && a < (right + 2) * CELL && b > (top - 1) * CELL && b < (bottom + 2) * CELL &&
                    !plots.some((_, i) => i % 3 === 0 && Math.hypot(a - plots[i], 1.5 * (b - plots[i + 1])) < plots[i + 2]));
                rockCount = inView.length;
                if (rockCount) {
                    gl.bindBuffer(gl.ARRAY_BUFFER, stand.buffer);
                    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(inView.flat()), gl.DYNAMIC_DRAW);
                }
            }
            if (count) {
                for (const [unit, t] of [[UNIT.field, field], [UNIT.noise, noise], [UNIT.grit, grit], [UNIT.art, art]]) {
                    gl.activeTexture(gl.TEXTURE0 + unit);
                    gl.bindTexture(gl.TEXTURE_2D, t);
                }
                gl.disable(gl.DEPTH_TEST);
                if (pass(program(host.level), batch.vao, count)) drawn = count;
                if (rockCount) pass(program("rocks"), stand.vao, rockCount);
                gl.enable(gl.DEPTH_TEST);
            }
            host.restore();

            function pass(entry, vao, instances) {
                const at = uniforms(entry);
                if (entry.broken) return false;
                gl.useProgram(entry.p);
                gl.uniform4f(at.camera, panX, panY, scale, CELL);
                gl.uniform2f(at.origin, x, y);
                gl.uniform2f(at.resolution, host.width, host.height);
                gl.uniform2fv(at.extent, extent);
                gl.uniform2fv(at.fieldSize, size);
                gl.uniform1f(at.time, time);
                gl.bindVertexArray(vao);
                gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, instances);
                return true;
            }
        }
    };
}
