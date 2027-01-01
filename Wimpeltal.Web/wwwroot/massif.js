// Mountains, snow and sand in one continuous field, like the meadow: 512 x 320
// map units (16 x 16 tiles), a divisor of the 1024 x 1280 units after which the
// view plane repeats. The graphics card paints it once at the start; nothing is
// downloaded and no pixels pass through a canvas.
//   red    broad slabs, bedded up to the right
//   green  fissured rock, angular and broken
//   blue   scree, loose stones of two sizes
//   alpha  wind-blown drifts, for snow and for sand
// The ground shaders mix the three rocks over a much broader field
// (wimpeltal.js, splendour-shaders.js). One texture read serves every surface.
const WIDTH = 512, HEIGHT = 320;

const vertex = `
out vec2 uv;
void main() {
    uv = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2.;
    gl_Position = vec4(uv * 2. - 1., 0., 1.);
}`;

const fragment = `
precision highp float;
precision highp int;
in vec2 uv;
uniform int ring; // 9, as a uniform so that no compiler unrolls the loops
out vec4 pixel;

// Random numbers of a lattice point; the lattice closes after n cells.
vec4 dice(ivec2 c, ivec2 n, int layer) {
    c = ((c % n) + n) % n;
    uvec3 v = uvec3(c, layer) * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return vec4(v.x & 0xffffu, v.y & 0xffffu, v.z & 0xffffu, (v.x ^ v.y) >> 16u) / 65535.;
}
vec4 noise(vec2 at, ivec2 n, int layer) {
    vec2 p = at * vec2(n);
    ivec2 i = ivec2(floor(p));
    vec2 f = fract(p);
    f = f * f * (3. - 2. * f);
    return mix(mix(dice(i, n, layer), dice(i + ivec2(1, 0), n, layer), f.x),
               mix(dice(i + ivec2(0, 1), n, layer), dice(i + ivec2(1), n, layer), f.x), f.y) - .5;
}
// Irregular polygons: the cell's own dice, the way from its centre, the
// distance to its nearest edge and the direction towards that edge.
struct Cell { vec4 own; vec2 way; float edge; vec2 side; };
Cell cells(vec2 at, ivec2 n, int layer, vec2 size, float loose) {
    vec2 p = at * vec2(n);
    ivec2 i = ivec2(floor(p)), best = i;
    vec2 f = fract(p), near = vec2(0.);
    float least = 1e9;
    Cell c;
    for (int k = 0; k < ring; ++k) {
        ivec2 g = ivec2(k % 3, k / 3) - 1;
        vec4 r = dice(i + g, n, layer);
        vec2 d = (vec2(g) + .5 + (r.xy - .5) * loose - f) * size;
        float l = dot(d, d);
        if (l < least) { least = l; near = d; best = g; c.own = r; }
    }
    c.edge = 1e9;
    for (int k = 0; k < ring + 16; ++k) {
        ivec2 g = best + ivec2(k % 5, k / 5) - 2;
        vec2 d = (vec2(g) + .5 + (dice(i + g, n, layer).xy - .5) * loose - f) * size;
        vec2 apart = d - near;
        float l = dot(apart, apart);
        if (l < .001) continue;
        float e = dot(.5 * (near + d), apart / sqrt(l));
        if (e < c.edge) { c.edge = e; c.side = apart / sqrt(l); }
    }
    c.way = -near;
    return c;
}
// The sun stands low on the left; y runs down.
const vec2 sun = vec2(-.80, .60);

void main() {
    vec2 at = vec2(uv.x, uv.y);
    vec4 wide = noise(at, ivec2(13, 9), 1);
    vec4 mid = noise(at, ivec2(37, 29), 2);
    vec4 small = noise(at, ivec2(101, 79), 3);
    vec4 grain = noise(at, ivec2(307, 211), 4);
    vec2 unit = 1. / vec2(512., 320.);
    vec2 bend = (wide.xy * 9. + mid.xy * 5. + small.xy * 1.8) * unit;
    float brush = small.z * .5 + grain.z * .5;

    // Slabs: the rows climb to the right, one full period per width.
    vec2 q = at + bend;
    q.y += q.x;
    Cell slab = cells(q, ivec2(10, 15), 11, vec2(46., 21.), .86);
    Cell facet = cells(q + mid.zw * .004, ivec2(27, 34), 12, vec2(18., 9.), .9);
    float slabs = .52 + .22 * (slab.own.z - .5) + .13 * (facet.own.z - .5);
    slabs += .0042 * dot(slab.way, sun) + .006 * dot(facet.way, sun) * (.4 + facet.own.w);
    slabs += .17 * dot(slab.side, sun) * (1. - smoothstep(.5, 3.2, slab.edge));
    slabs -= (.22 + .16 * mid.z) * (1. - smoothstep(.15, 1.15 + wide.z, slab.edge));
    slabs -= .09 * (1. - smoothstep(0., .55, facet.edge)) * smoothstep(-.2, .25, mid.w);
    slabs += .10 * brush;

    // Fissures: smaller blocks, some gaping joints, splinters in between.
    q = at + bend * 1.15;
    q.y -= q.x;
    Cell block = cells(q, ivec2(23, 21), 21, vec2(22., 15.), .98);
    Cell chip = cells(q + small.zw * .0035, ivec2(67, 59), 22, vec2(7.6, 5.4), .98);
    float gape = smoothstep(-.28, .30, wide.w + .5 * mid.x);
    float cracked = .50 + .24 * (block.own.z - .5) + .15 * (chip.own.z - .5);
    cracked += .012 * dot(block.way, sun) + .012 * dot(chip.way, sun);
    cracked += .20 * dot(block.side, sun) * (1. - smoothstep(.4, 2.6, block.edge));
    cracked -= (.17 + .24 * gape) * (1. - smoothstep(.1, .7 + 1.5 * gape, block.edge));
    cracked -= .10 * (1. - smoothstep(0., .6, chip.edge));
    cracked += .10 * brush;

    // Scree: rounded stones, lit on the sunny side, shaded in the gaps.
    q = at + bend * .5;
    Cell stone = cells(q, ivec2(61, 53), 31, vec2(8.4, 6.), .84);
    Cell grit = cells(q + small.xy * .003, ivec2(149, 127), 32, vec2(3.4, 2.5), .9);
    float big = step(.45, stone.own.w);
    float pebble = .47 + .17 * (grit.own.z - .5) + .055 * dot(grit.way, sun)
        - .16 * (1. - smoothstep(.0, .55, grit.edge));
    float boulder = .55 + .22 * (stone.own.z - .5) + .050 * dot(stone.way, sun)
        + .10 * dot(stone.side, sun) * (1. - smoothstep(.3, 1.6, stone.edge));
    float scree = mix(pebble, boulder, big * smoothstep(.35, .75, stone.edge));
    scree -= .17 * big * (1. - smoothstep(.0, .55, abs(stone.edge - .30)));
    scree += .07 * brush;

    // Drifts: long soft ridges with a sharper lee side.
    float phase = at.y * 17. + at.x * 6. + wide.x * 3.1 + mid.y * .9 + small.x * .12;
    float wave = fract(phase), crest = smoothstep(0., .74, wave) * (1. - smoothstep(.74, 1., wave));
    float drift = .5 + (.20 * (crest - .5) + .10 * mid.z) * smoothstep(-.22, .38, wide.y + .3 * mid.w)
        + .16 * wide.z + .09 * small.w + .07 * grain.w;
    pixel = vec4(slabs, cracked, scree, drift);
}`;

// Leaves an even grey bound on `unit` and replaces it by the painting. Building
// the program takes Direct3D up to half a second, so where the browser can do
// that aside the start does not wait: the menu is open long before a map. Any
// failure keeps the grey: the mountains lose their drawing, never the game.
export function createMassif(gl, unit, scale) {
    const bind = texture => {
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(gl.TEXTURE_2D, texture);
    };
    const plain = gl.createTexture();
    bind(plain);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4).fill(128));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    const aside = gl.getExtension("KHR_parallel_shader_compile");
    const program = gl.createProgram();
    for (const [type, code] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
        const shader = gl.createShader(type);
        // No literal version line: tools look for exactly two in wimpeltal.js.
        gl.shaderSource(shader, "#version 300 " + "es\n" + code);
        gl.compileShader(shader);
        gl.attachShader(program, shader);
        gl.deleteShader(shader);
    }
    gl.linkProgram(program);

    function paint() {
        if (gl.isContextLost()) return;
        if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
            console.warn("Mountains without drawing: " + gl.getProgramInfoLog(program));
            return;
        }
        // This may run between two frames: everything touched is put back.
        const active = gl.getParameter(gl.ACTIVE_TEXTURE), before = gl.getParameter(gl.CURRENT_PROGRAM);
        const array = gl.getParameter(gl.VERTEX_ARRAY_BINDING), view = gl.getParameter(gl.VIEWPORT);
        const target = gl.getParameter(gl.DRAW_FRAMEBUFFER_BINDING), source = gl.getParameter(gl.READ_FRAMEBUFFER_BINDING);
        const switches = [gl.BLEND, gl.DEPTH_TEST, gl.SCISSOR_TEST].filter(name => gl.isEnabled(name));
        const mask = gl.getParameter(gl.COLOR_WRITEMASK);
        const width = WIDTH * scale, height = HEIGHT * scale;
        const texture = gl.createTexture(), buffer = gl.createFramebuffer(), vao = gl.createVertexArray();
        bind(texture);
        gl.texStorage2D(gl.TEXTURE_2D, Math.floor(Math.log2(width)) + 1, gl.RGBA8, width, height);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
        gl.bindFramebuffer(gl.FRAMEBUFFER, buffer);
        gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, texture, 0);
        const painted = gl.checkFramebufferStatus(gl.FRAMEBUFFER) === gl.FRAMEBUFFER_COMPLETE;
        if (painted) {
            for (const name of switches) gl.disable(name);
            gl.colorMask(true, true, true, true);
            gl.viewport(0, 0, width, height);
            gl.useProgram(program);
            gl.uniform1i(gl.getUniformLocation(program, "ring"), 9);
            gl.bindVertexArray(vao);
            gl.drawArrays(gl.TRIANGLES, 0, 3);
            gl.generateMipmap(gl.TEXTURE_2D);
            for (const name of switches) gl.enable(name);
            gl.colorMask(...mask);
        } else bind(plain);
        gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, target);
        gl.bindFramebuffer(gl.READ_FRAMEBUFFER, source);
        gl.viewport(...view);
        gl.bindVertexArray(array);
        gl.useProgram(before);
        gl.activeTexture(active);
        gl.deleteFramebuffer(buffer);
        gl.deleteVertexArray(vao);
        gl.deleteProgram(program);
        gl.deleteTexture(painted ? plain : texture);
    }
    if (!aside) { paint(); return; }
    const wait = () => {
        if (gl.isContextLost() || gl.getProgramParameter(program, aside.COMPLETION_STATUS_KHR)) paint();
        else setTimeout(wait, 30);
    };
    setTimeout(wait, 0);
}

// Rock from the three paintings. `kind` runs from slabs (0) over fissures (.5)
// to scree (1); higher stones win where two kinds meet. Brightness about .5.
export const rockMix = `
float rockTone(vec3 stone, float kind) {
    vec3 share = 1. - abs(clamp(kind, 0., 1.) * 2. - vec3(0., 1., 2.)) + .7 * (stone - .5);
    share = max(vec3(0.), share - max(share.x, max(share.y, share.z)) + .22);
    return dot(stone, share) / (share.x + share.y + share.z);
}
// Cool grey: blue in the joints, a little warmer on the lit faces.
vec3 rockPaint(float tone) {
    return mix(vec3(.290, .330, .398), vec3(.655, .698, .752), tone);
}
vec3 snowPaint(float drift) {
    return mix(vec3(.690, .768, .845), vec3(.872, .910, .932), smoothstep(.25, .75, drift));
}
`;
