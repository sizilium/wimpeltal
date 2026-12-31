// The high graphics level on devices that are not weak: finer sampling, a
// painted ground with natural borders, living water, softer shade, drifting
// clouds and small life in the air. Purely visual. Nothing here is compiled,
// loaded or allocated on eco, medium or a weak device, and every failure falls
// back to the basic picture for the rest of the visit.
import * as glsl from "./splendour-shaders.js";
import { shorePlants } from "./landscape.js";

// The terrain field in map units, one texel each. It covers the view plane
// plus the tile that a sub-tile pan can uncover and a rim for the blur.
const FIELD = { x: 80, y: 88, width: 1152, height: 832 };
const PLANTS = 60, PLANT_COLUMNS = 10, PLANT_DENSITY = 6;
const UNIT = { noises: 4, near0: 5, near1: 6, wide0: 7, wide1: 8, paints: 9, first: 10, second: 11 };
const EMPTY = new Float32Array(4);
const PIXELS = 9e6; // largest finer picture, about 3840 x 2160

export function createSplendour(host) {
    let gl, programs, building, art, failed = false, active = false, tier = 0;
    let scene, shade, field, noises, paints, plantArt, plantBatch, blank;
    let tiles, plants, plantCount = 0, plantsDirty = false;
    let groundCount = 0, fieldDirty = true, casting = false, usable = false;
    let time = 0, clock = 0, paused = false;
    let size = { width: 0, height: 0, scale: 1 };
    const view = { x: 0, y: 0, scale: 1, panX: 0, panY: 0 };
    const still = matchMedia("(prefers-reduced-motion: reduce)");
    // Sustained slow frames that the engine did not cause step this down.
    const pace = { last: 0, since: 0, frames: 0, script: 0, slow: 0 };

    // A compact offline copy has no full-size materials to paint with.
    const compact = document.documentElement.hasAttribute("data-offline-compact");
    const wanted = () => !failed && !compact && host.budget.quality === 2 && !host.budget.weak &&
        host.flatAtlas && host.menuVisible === false && !!host.raster;

    function give(reason) {
        failed = true;
        console.warn("High graphics effects are off: " + reason);
    }

    // Start every compile at once and look at the result a few frames later;
    // drivers with parallel compilation then never stall a frame.
    function compile() {
        const make = (vertex, fragment, define = "") => {
            const program = gl.createProgram();
            for (const [type, code] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
                const shader = gl.createShader(type);
                gl.shaderSource(shader, "#version 300 es\n" + define +
                    (type === gl.VERTEX_SHADER ? "precision highp float;\n" : "") + code);
                gl.compileShader(shader);
                gl.attachShader(program, shader);
                gl.deleteShader(shader);
            }
            gl.linkProgram(program);
            return program;
        };
        return {
            field: make(glsl.faceVertex, glsl.fieldFragment, "#define FIELD\n"),
            blur: make(glsl.screenVertex, glsl.blurFragment),
            ground: make(glsl.faceVertex, glsl.groundFragment),
            plant: make(glsl.plantVertex, glsl.plantFragment),
            contact: make(glsl.contactVertex, glsl.contactFragment),
            shade: make(glsl.screenVertex, glsl.shadeFragment),
            mote: make(glsl.moteVertex, glsl.moteFragment),
            glow: make(glsl.glowVertex, glsl.glowFragment),
            finish: make(glsl.screenVertex, glsl.finishFragment)
        };
    }

    function finishCompile() {
        const parallel = gl.getExtension("KHR_parallel_shader_compile");
        const list = Object.entries(building);
        if (parallel && !list.every(([, p]) => gl.getProgramParameter(p, parallel.COMPLETION_STATUS_KHR))) return false;
        const done = {};
        const units = { atlas: 0, meadow: 1, meadowTint: 2, noises: UNIT.noises, near0: UNIT.near0, near1: UNIT.near1,
            wide0: UNIT.wide0, wide1: UNIT.wide1, paints: UNIT.paints, first: UNIT.first, second: UNIT.second,
            plants: UNIT.first, shade: UNIT.first, scene: UNIT.first };
        for (const [name, program] of list) {
            if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
                const shaders = gl.getAttachedShaders(program) ?? [];
                give(name + " " + shaders.map(s => gl.getShaderInfoLog(s)).join(" ") + gl.getProgramInfoLog(program));
                return false;
            }
            const at = {};
            const count = gl.getProgramParameter(program, gl.ACTIVE_UNIFORMS);
            for (let i = 0; i < count; ++i) {
                const key = gl.getActiveUniform(program, i).name.replace("[0]", "");
                at[key] = gl.getUniformLocation(program, key);
            }
            gl.useProgram(program);
            for (const [key, unit] of Object.entries(units)) if (at[key]) gl.uniform1i(at[key], unit);
            if (at.resolution) gl.uniform2f(at.resolution, host.width, host.height);
            if (at.field) gl.uniform4f(at.field, FIELD.x, FIELD.y, 1 / FIELD.width, 1 / FIELD.height);
            if (name === "plant") gl.uniform2f(at.cells, PLANT_COLUMNS, PLANTS / PLANT_COLUMNS);
            done[name] = { program, at };
        }
        programs = done;
        building = undefined;
        return true;
    }

    const bind = (unit, texture, target = gl.TEXTURE_2D) => {
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(target, texture);
    };
    function clamp() {
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    }
    // A drawing target with one or two colour planes and optional depth.
    function target(width, height, formats, depth = false) {
        const buffer = gl.createFramebuffer();
        const planes = formats.map(format => {
            const texture = gl.createTexture();
            bind(UNIT.first, texture);
            gl.texStorage2D(gl.TEXTURE_2D, 1, format, width, height);
            gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
            gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
            clamp();
            return texture;
        });
        gl.bindFramebuffer(gl.FRAMEBUFFER, buffer);
        planes.forEach((p, i) => gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0 + i, gl.TEXTURE_2D, p, 0));
        gl.drawBuffers(planes.map((_, i) => gl.COLOR_ATTACHMENT0 + i));
        let store;
        if (depth) {
            store = gl.createRenderbuffer();
            gl.bindRenderbuffer(gl.RENDERBUFFER, store);
            gl.renderbufferStorage(gl.RENDERBUFFER, gl.DEPTH_COMPONENT24, width, height);
            gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, store);
        }
        const whole = gl.checkFramebufferStatus(gl.FRAMEBUFFER) === gl.FRAMEBUFFER_COMPLETE;
        const result = { buffer, planes, store, width, height };
        gl.bindFramebuffer(gl.FRAMEBUFFER, null);
        if (whole) return result;
        release(result);
    }
    function release(t) {
        if (!t) return;
        gl.deleteFramebuffer(t.buffer);
        for (const p of t.planes) gl.deleteTexture(p);
        if (t.store) gl.deleteRenderbuffer(t.store);
    }

    // Four periodic fields of smooth noise, each spread about the middle.
    function noiseTexture() {
        const n = 256, pixels = new Uint8Array(n * n * 4);
        let seed = 771203;
        const random = () => ((seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296);
        const ease = t => t * t * (3 - 2 * t);
        for (let c = 0; c < 4; ++c) {
            const sum = new Float32Array(n * n);
            for (let cells = 4, weight = 1; cells <= 64; cells *= 2, weight *= .52) {
                const lattice = Float32Array.from({ length: cells * cells }, random), step = n / cells;
                for (let y = 0; y < n; ++y) {
                    const v = y / step, j = Math.floor(v), t = ease(v - j), a = j * cells, b = (j + 1) % cells * cells;
                    for (let x = 0; x < n; ++x) {
                        const u = x / step, i = Math.floor(u), s = ease(u - i), k = (i + 1) % cells;
                        const top = lattice[a + i] + (lattice[a + k] - lattice[a + i]) * s;
                        const low = lattice[b + i] + (lattice[b + k] - lattice[b + i]) * s;
                        sum[y * n + x] += weight * (top + (low - top) * t);
                    }
                }
            }
            let mean = 0, spread = 0;
            for (const s of sum) mean += s;
            mean /= sum.length;
            for (const s of sum) spread += (s - mean) ** 2;
            spread = Math.sqrt(spread / sum.length);
            for (let i = 0; i < sum.length; ++i)
                pixels[4 * i + c] = Math.max(0, Math.min(255, 128 + 52 * (sum[i] - mean) / spread));
        }
        const texture = gl.createTexture();
        bind(UNIT.noises, texture);
        gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, n, n, 0, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
        gl.generateMipmap(gl.TEXTURE_2D);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
        return texture;
    }

    // The four painted materials in their own resolution (the basic tiles keep
    // a fifth of it), their borders cross-faded so that they repeat.
    function paintTextures(image) {
        const n = 512, over = 64, texture = gl.createTexture();
        const sheet = document.createElement("canvas"), tile = document.createElement("canvas");
        sheet.width = sheet.height = n + over;
        tile.width = tile.height = n;
        const s = sheet.getContext("2d"), t = tile.getContext("2d", { willReadFrequently: true });
        bind(UNIT.paints, texture, gl.TEXTURE_2D_ARRAY);
        gl.texStorage3D(gl.TEXTURE_2D_ARRAY, 10, gl.RGBA8, n, n, 4);
        const w = image.naturalWidth / 2, h = image.naturalHeight / 2, pad = w * 5 / 627;
        // Sheet order: grass, rock, sand, water. Snow is laid over the rock.
        [1, 1, 2, 3].forEach((cell, layer) => {
            s.drawImage(image, cell % 2 * w + pad, (cell >> 1) * h + pad, w - 2 * pad, h - 2 * pad, 0, 0, n + over, n + over);
            // Fade the surplus below into the top, then the right into the left.
            for (let i = 0; i < over; ++i) {
                s.globalAlpha = 1 - (i + .5) / over;
                s.drawImage(sheet, 0, n + i, n + over, 1, 0, i, n + over, 1);
            }
            s.globalAlpha = 1;
            t.globalAlpha = 1;
            t.drawImage(sheet, 0, 0);
            for (let i = 0; i < over; ++i) {
                t.globalAlpha = 1 - (i + .5) / over;
                t.drawImage(sheet, n + i, 0, 1, n, i, 0, 1, n);
            }
            const p = t.getImageData(0, 0, n, n).data;
            for (let i = 0; layer < 3 && i < p.length; i += 4) {
                if (layer === 2) {
                    // The painting is a glowing orange; the desert of this game is tan.
                    const l = (p[i] + p[i + 1] + p[i + 2]) / 461 - 1;
                    p[i] = 214 * (1 + .72 * l); p[i + 1] = 165 * (1 + .85 * l); p[i + 2] = 96 * (1 + 1.05 * l);
                } else if (layer) {
                    const l = Math.max(0, Math.min(1, ((p[i] + p[i + 1] + p[i + 2]) / 765 - .32) / .42));
                    const k = l * l * (3 - 2 * l);
                    p[i] = 172 + 50 * k; p[i + 1] = 191 + 40 * k; p[i + 2] = 213 + 26 * k;
                } else {
                    // Keep the familiar cool grey of the mountains.
                    const l = .3 * p[i] + .5 * p[i + 1] + .2 * p[i + 2];
                    p[i] = .25 * p[i] + .75 * l * .97;
                    p[i + 1] = .25 * p[i + 1] + .75 * l * 1.02;
                    p[i + 2] = .25 * p[i + 2] + .75 * l * 1.10;
                }
            }
            gl.texSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, layer, n, n, 1, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(p.buffer));
        });
        gl.generateMipmap(gl.TEXTURE_2D_ARRAY);
        gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
        const sharp = gl.getExtension("EXT_texture_filter_anisotropic");
        if (sharp) gl.texParameterf(gl.TEXTURE_2D_ARRAY, sharp.TEXTURE_MAX_ANISOTROPY_EXT, 4);
        sheet.width = sheet.height = tile.width = tile.height = 0;
        return texture;
    }

    function plantTexture() {
        const w = 38 * PLANT_DENSITY, h = 42 * PLANT_DENSITY, sheet = document.createElement("canvas");
        sheet.width = w * PLANT_COLUMNS;
        sheet.height = h * PLANTS / PLANT_COLUMNS;
        const c = sheet.getContext("2d");
        for (let i = 0; i < PLANTS; ++i)
            c.drawImage(shorePlants(i, PLANT_DENSITY), i % PLANT_COLUMNS * w, Math.floor(i / PLANT_COLUMNS) * h);
        const texture = gl.createTexture();
        bind(UNIT.first, texture);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true);
        gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, sheet);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
        gl.generateMipmap(gl.TEXTURE_2D);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
        clamp();
        sheet.width = sheet.height = 0;
        return texture;
    }

    function prepare() {
        gl = host.gl;
        if (gl.isContextLost()) return false;
        if (!programs) {
            building ??= compile();
            if (!finishCompile()) return false;
        }
        if (!field) {
            // The painting comes from the browser cache; until then and while
            // it decodes the basic picture stays.
            if (art === undefined) {
                art = null;
                host.painting().then(image => { art = image; }, () => give("painting"));
            }
            if (!art) return false;
            const float = gl.getExtension("EXT_color_buffer_float") || gl.getExtension("EXT_color_buffer_half_float");
            const formats = [gl.RGBA8, float ? gl.RGBA16F : gl.RGBA8];
            const w = FIELD.width, h = FIELD.height;
            field = { raw: target(w, h, formats), half: target(w, h, formats), near: target(w, h, formats),
                step: target(w / 4, h / 4, formats), wide: target(w / 4, h / 4, formats) };
            if (!Object.values(field).every(Boolean)) { give("field"); return false; }
            noises = noiseTexture();
            paints = paintTextures(art);
            plantArt = plantTexture();
            art = undefined;
            blank = gl.createVertexArray();
            plantBatch = { vao: gl.createVertexArray(), buffer: gl.createBuffer() };
            gl.bindVertexArray(plantBatch.vao);
            gl.bindBuffer(gl.ARRAY_BUFFER, plantBatch.buffer);
            gl.enableVertexAttribArray(0);
            gl.vertexAttribPointer(0, 4, gl.FLOAT, false, 16, 0);
            gl.vertexAttribDivisor(0, 1);
            fieldDirty = plantsDirty = true;
        }
        return resize();
    }

    function resize() {
        const { width, height } = host.canvas;
        if (!width || !height) return false;
        if (scene && size.width === width && size.height === height && size.tier === tier) return true;
        let scale = tier > 0 || host.budget.mobile ? 1 : Math.min(2, Math.sqrt(PIXELS / (width * height)));
        // Whole or half steps keep the averaging even.
        scale = Math.max(1, Math.floor(scale * 2) / 2);
        while (scale > 1 && Math.max(width, height) * scale > host.limit) scale -= .5;
        release(scene); release(shade);
        const w = Math.round(width * scale), h = Math.round(height * scale);
        scene = target(w, h, [gl.RGBA8], true);
        shade = scene && target(Math.ceil(w / 2), Math.ceil(h / 2), [gl.RGBA8]);
        size = { width, height, scale, tier };
        // One check per allocation, never per frame.
        const error = gl.getError();
        if (scene && shade && !error) return true;
        release(scene); release(shade);
        scene = shade = undefined;
        if (scale > 1 && error !== gl.CONTEXT_LOST_WEBGL) { tier = 1; return resize(); }
        give("memory " + error);
        return false;
    }

    function viewport(factor) {
        const r = host.raster;
        gl.viewport(-r.left * factor, -r.top * factor, r.fullWidth * factor, r.fullHeight * factor);
    }
    function use(name, factor = 1) {
        const { program, at } = programs[name];
        gl.useProgram(program);
        if (at.camera) gl.uniform4f(at.camera, view.panX, view.panY, view.scale, 1 / view.scale);
        if (at.origin) gl.uniform2f(at.origin, view.x, view.y);
        if (at.time) gl.uniform1f(at.time, time);
        if (at.logical) {
            const r = host.raster, x = host.width / (r.fullWidth * factor), y = host.height / (r.fullHeight * factor);
            gl.uniform4f(at.logical, x, y, r.left * factor * x, host.height - r.top * factor * y);
        }
        return at;
    }
    function restore() {
        gl.useProgram(host.program);
        gl.activeTexture(gl.TEXTURE0);
        gl.bindVertexArray(host.stream.vao);
        gl.bindBuffer(gl.ARRAY_BUFFER, host.stream.buffer);
    }

    function watch(now) {
        const gap = now - pace.last;
        pace.last = now;
        // A paused picture is drawn only a few times per second.
        if (!pace.since || paused || gap > 400) {
            pace.since = now;
            pace.frames = pace.script = pace.slow = 0;
            return;
        }
        pace.frames++;
        const span = now - pace.since;
        if (span < 2000) return;
        const interval = span / pace.frames, script = pace.script / pace.frames;
        // A frame limit of thirty on phones and tablets is not slowness. This
        // acts before RenderBudget would give up the whole high level.
        const slow = interval > (host.budget.mobile ? 38 : 21) && script < interval * .6;
        pace.slow = slow ? pace.slow + 1 : 0;
        pace.since = now;
        pace.frames = pace.script = 0;
        if (pace.slow < 2) return;
        pace.slow = 0;
        if (tier === 0 && size.scale > 1) tier = 1;
        // Chosen by hand, "high" stays high. Only the finer sampling goes.
        else if (host.budget.preference === "high") return;
        else if (tier < 2) tier = 2;
        else give("slow frames");
    }

    function buildField() {
        fieldDirty = false;
        gl.disable(gl.BLEND);
        gl.disable(gl.DEPTH_TEST);
        gl.bindFramebuffer(gl.FRAMEBUFFER, field.raw.buffer);
        gl.viewport(0, 0, FIELD.width, FIELD.height);
        for (let i = 0; i < 2; ++i) gl.clearBufferfv(gl.COLOR, i, EMPTY);
        const at = use("field");
        gl.uniform2f(at.atlasSize, host.groundAtlas.width, host.groundAtlas.height);
        gl.uniform4fv(at.tiles, tiles);
        gl.uniform4f(at.shift, (1 - view.scale) * host.width / 2, (1 - view.scale) * host.height / 2, 1 / view.scale, 0);
        gl.bindVertexArray(host.ground.vao);
        gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, groundCount);
        gl.bindVertexArray(blank);
        const blur = use("blur");
        const pass = (from, to, x, y) => {
            gl.bindFramebuffer(gl.FRAMEBUFFER, to.buffer);
            gl.viewport(0, 0, to.width, to.height);
            bind(UNIT.first, from.planes[0]);
            bind(UNIT.second, from.planes[1]);
            gl.uniform2f(blur.stride, x / to.width, y / to.height);
            gl.drawArrays(gl.TRIANGLES, 0, 3);
        };
        pass(field.raw, field.half, 1, 0);
        pass(field.half, field.near, 0, 1);
        pass(field.near, field.step, 1.5, 0);
        pass(field.step, field.wide, 0, 1.5);
        gl.enable(gl.BLEND);
        gl.enable(gl.DEPTH_TEST);
        gl.bindFramebuffer(gl.FRAMEBUFFER, scene.buffer);
        viewport(size.scale);
    }

    function flushShade() {
        casting = false;
        gl.blendEquation(gl.FUNC_ADD);
        gl.bindFramebuffer(gl.FRAMEBUFFER, scene.buffer);
        gl.viewport(0, 0, scene.width, scene.height);
        gl.blendFunc(gl.DST_COLOR, gl.ZERO);
        const at = use("shade");
        bind(UNIT.first, shade.planes[0]);
        const soft = .85 * view.scale * host.raster.fullWidth / host.width;
        gl.uniform2f(at.soft, soft / size.width, soft / size.height);
        gl.bindVertexArray(blank);
        gl.drawArrays(gl.TRIANGLES, 0, 3);
        gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
        gl.enable(gl.DEPTH_TEST);
        viewport(size.scale);
        restore();
    }

    function motes() {
        // No drifting life with reduced motion or on the last step down.
        if (still.matches || tier > 1) return;
        const cell = 64, per = 6;
        const x = Math.floor((view.x - view.panX / view.scale) / cell) - 1;
        const y = Math.floor((view.y - view.panY / view.scale) / cell) - 1;
        const columns = Math.ceil(host.width / view.scale / cell) + 3, rows = Math.ceil(host.height / view.scale / cell) + 3;
        const at = use("mote");
        gl.uniform4i(at.cells, x, y, columns, per);
        gl.bindVertexArray(blank);
        gl.disable(gl.DEPTH_TEST);
        gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, columns * rows * per);
        gl.enable(gl.DEPTH_TEST);
    }

    return {
        // From the engine: camera, atlas places of the materials, bank plants.
        scenery(x, y, scale, stopped) {
            view.x = x;
            view.y = y;
            view.scale = scale;
            paused = stopped;
        },
        materials(places) { tiles = Float32Array.from(places); },
        plants(values) {
            plants = values;
            plantCount = values.length / 4;
            plantsDirty = true;
        },
        begin() {
            active = false;
            if (!wanted()) return;
            // The materials arrive with the first frame of a map.
            if (!tiles) return;
            const now = performance.now();
            watch(now);
            const ready = prepare();
            if (!ready || failed) {
                gl.bindFramebuffer(gl.FRAMEBUFFER, null);
                if (failed) this.dispose();
                restore();
                return;
            }
            if (!still.matches && !paused && now - clock < 250) time += (now - clock) / 1000;
            clock = now;
            active = true;
            usable = casting = false;
            restore();
            gl.bindFramebuffer(gl.FRAMEBUFFER, scene.buffer);
            viewport(size.scale);
        },
        groundChanged() { fieldDirty = true; },
        ground(count, panX, panY) {
            if (!active) return false;
            groundCount = count;
            view.panX = (1 - view.scale) * host.width / 2 + panX;
            view.panY = (1 - view.scale) * host.height / 2 + panY;
            if (fieldDirty) buildField();
            bind(UNIT.noises, noises);
            bind(UNIT.near0, field.near.planes[0]);
            bind(UNIT.near1, field.near.planes[1]);
            bind(UNIT.wide0, field.wide.planes[0]);
            bind(UNIT.wide1, field.wide.planes[1]);
            bind(UNIT.paints, paints, gl.TEXTURE_2D_ARRAY);
            const at = use("ground", size.scale);
            gl.uniform2f(at.atlasSize, host.groundAtlas.width, host.groundAtlas.height);
            gl.uniform2f(at.groundPan, panX, panY);
            gl.bindVertexArray(host.ground.vao);
            gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, count);
            usable = true;
            restore();
            return true;
        },
        // Replaces the wave, bank and border sprites of the basic picture.
        banks() {
            if (!active) return false;
            if (!plantCount) return true;
            gl.bindVertexArray(plantBatch.vao);
            if (plantsDirty) {
                plantsDirty = false;
                gl.bindBuffer(gl.ARRAY_BUFFER, plantBatch.buffer);
                gl.bufferData(gl.ARRAY_BUFFER, plants, gl.STATIC_DRAW);
            }
            use("plant");
            bind(UNIT.first, plantArt);
            gl.disable(gl.DEPTH_TEST);
            gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, plantCount);
            gl.enable(gl.DEPTH_TEST);
            restore();
            return true;
        },
        // Around the basic silhouettes: collect them in the shade layer.
        castStart() {
            if (!active) return false;
            if (!casting) {
                casting = true;
                gl.bindFramebuffer(gl.FRAMEBUFFER, shade.buffer);
                gl.clearBufferfv(gl.COLOR, 0, EMPTY);
                viewport(size.scale / 2);
                gl.disable(gl.DEPTH_TEST);
                gl.blendEquation(gl.MAX);
            }
            gl.colorMask(false, false, false, true);
            return true;
        },
        castEnd(vao, count, caster) {
            gl.colorMask(false, true, false, false);
            const at = use("contact");
            gl.uniform1f(at.caster, caster);
            gl.bindVertexArray(vao);
            gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, count);
            gl.colorMask(true, true, true, true);
            restore();
        },
        // Before the first sprite after the shadows: lay the shade on the ground.
        flush() { if (casting) flushShade(); },
        // The smoke pass has just drawn from the stream buffer.
        glow(count) {
            if (!active) return;
            use("glow");
            gl.disable(gl.DEPTH_TEST);
            gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, count);
            gl.enable(gl.DEPTH_TEST);
            restore();
        },
        // Before the interface layers, and at the end of a frame without any.
        finish() {
            if (!active) return;
            if (casting) flushShade();
            if (usable) motes();
            active = false;
            gl.bindFramebuffer(gl.FRAMEBUFFER, null);
            gl.viewport(0, 0, size.width, size.height);
            gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
            gl.disable(gl.BLEND);
            gl.disable(gl.DEPTH_TEST);
            const at = use("finish");
            bind(UNIT.first, scene.planes[0]);
            // One bilinear read averages four texels at twice the size.
            gl.uniform4f(at.texels, 1 / scene.width, 1 / scene.height, size.scale === 1.5 ? .5 : 0, size.scale);
            gl.bindVertexArray(blank);
            gl.drawArrays(gl.TRIANGLES, 0, 3);
            gl.enable(gl.BLEND);
            gl.enable(gl.DEPTH_TEST);
            viewport(1);
            restore();
        },
        spent(ms) { pace.script += ms; },
        // A lower level gives the memory back at once.
        dispose() {
            if (!field || host.budget.quality === 2 && !host.budget.weak && !failed) return;
            release(scene);
            release(shade);
            Object.values(field).forEach(release);
            for (const t of [noises, paints, plantArt]) gl.deleteTexture(t);
            gl.deleteVertexArray(plantBatch.vao);
            gl.deleteBuffer(plantBatch.buffer);
            gl.deleteVertexArray(blank);
            scene = shade = field = noises = paints = plantArt = plantBatch = blank = undefined;
            fieldDirty = plantsDirty = true;
            restore();
        }
    };
}
