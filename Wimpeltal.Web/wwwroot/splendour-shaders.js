// Shaders of the high graphics level (splendour.js). None of them is compiled
// on eco, medium or a weak device. The GLSL version line is added by the
// loader, so tools that read the two basic shaders in wimpeltal.js still find
// exactly two.

import { rockMix } from "./massif.js";

// Screen (logical pixels) -> view plane of the terrain mesh -> world. The
// smallest map repeats every 1024 x 1280 map units including its half-row
// shift. Everything anchored here uses a divisor of that period: no seams.
const plane = `
uniform vec4 camera;    // map origin on screen (x, y), zoom, 1 / zoom
uniform vec2 origin;    // world position of the view plane
uniform vec4 field;     // terrain field: offset and 1 / size in map units
uniform float time;
`;
const noise = `
uniform sampler2D noises;
vec4 cloudNoise(vec2 world) { return texture(noises, world); }
`;

// The same geometry as styles 9, 14 and 15 of the basic shader: a face reaches
// a sixteenth of a pixel past its top and left edge and reads its first mask
// row there. Keep both in step.
export const faceVertex = `
layout(location=0) in vec4 rect;
layout(location=1) in vec4 source;
layout(location=2) in vec4 details;
layout(location=3) in vec4 tint;
uniform vec2 resolution;
uniform vec2 groundPan;
uniform vec2 atlasSize;
uniform vec4 shift;     // field pass: buffered origin on screen, 1 / zoom
uniform vec4 field;
out vec2 maskUv;
flat out vec4 maskBox;
flat out vec4 kind;     // rock, snow, sand, water
out float light;
const vec2 corners[4] = vec2[4](vec2(0,0), vec2(1,0), vec2(0,1), vec2(1,1));
void main() {
    vec2 corner = corners[min(gl_VertexID, 3)];
    vec2 reach = (1. - corner) * .0625;
    #ifdef FIELD
    reach = vec2(0.);
    #endif
    vec2 extent = vec2(32., 41.);
    vec2 local = extent * (corner - reach / rect.zw);
    maskUv = (source.zw + local) / atlasSize;
    maskBox = vec4(source.zw, source.zw + extent) / atlasSize.xyxy;
    light = tint.x + dot(tint.yz, local);
    // Meadow has none of the four. Land carries its surface, see BrowserLayer.
    uint own = details.w > 13. ? 4u : uint(details.y) >> 12 & 7u;
    kind = vec4(equal(uvec4(own), uvec4(2u, 3u, 1u, 4u)));
    #ifdef FIELD
    // Map units, independent of the zoom: a face covers whole texels.
    vec2 p = floor((rect.xy - shift.xy) * shift.z + .5) + local;
    gl_Position = vec4((p + field.xy) * field.zw * 2. - 1., 0., 1.);
    #else
    vec2 p = (rect.xy + groundPan + vec2(.49) + rect.zw * corner) / resolution;
    gl_Position = vec4(p.x * 2. - 1., 1. - p.y * 2., 1. - 2. * details.z, 1);
    gl_Position.xy += vec2(-reach.x, reach.y) * 2. / resolution;
    #endif
}`;

const maskLookup = `
uniform sampler2D atlas;
in vec2 maskUv;
flat in vec4 maskBox;
bool owns() {
    vec2 size = vec2(textureSize(atlas, 0));
    ivec2 cell = max(ivec2(maskUv * size), ivec2(maskBox.xy * size + .5));
    return texelFetch(atlas, cell, 0).a > .2;
}
`;

// Terrain field, one texel per map unit: which surface, how much light.
export const fieldFragment = `
precision highp float;
${maskLookup}
flat in vec4 kind;
in float light;
layout(location=0) out vec4 surface;
layout(location=1) out vec4 relief;
void main() {
    if (!owns()) discard;
    surface = kind;
    // Water lies flat; its light must not leak onto the banks.
    float land = 1. - kind.w;
    relief = vec4(light * .5 * land, land, 0., 1.);
}`;

export const screenVertex = `
out vec2 uv;
void main() {
    uv = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2.;
    gl_Position = vec4(uv * 2. - 1., 0., 1.);
}`;

export const blurFragment = `
precision highp float;
uniform sampler2D first;
uniform sampler2D second;
uniform vec2 stride;
in vec2 uv;
layout(location=0) out vec4 a;
layout(location=1) out vec4 b;
const float w[4] = float[4](.176, .127, .069, .030);
void main() {
    a = texture(first, uv) * .196;
    b = texture(second, uv) * .196;
    for (int i = 0; i < 4; ++i) {
        vec2 d = stride * (float(i) * 2. + 1.5);
        a += w[i] * (texture(first, uv + d) + texture(first, uv - d));
        b += w[i] * (texture(second, uv + d) + texture(second, uv - d));
    }
}`;

// The painted ground. Land surfaces meet along a weathered line instead of the
// triangle edges; water gets depth, a lapping bank, caustics and sky light.
export const groundFragment = `
precision highp float;
precision highp sampler2DArray;
${plane}
${noise}
${maskLookup}
uniform sampler2D meadow;
uniform sampler2D meadowTint;
uniform sampler2D massif;   // three rocks and the drifts, see massif.js
uniform sampler2D near0;    // rock, snow, sand, water
uniform sampler2D near1;    // light, land, -, coverage
uniform sampler2D wide0;
uniform sampler2D wide1;
uniform sampler2DArray paints; // sand, water
uniform vec4 logical;       // logical pixels per fragment, offsets
out vec4 pixel;
const vec2 span = vec2(128., 80.);

// Two offset copies of a painting, chosen by a broad field: no visible grid.
vec3 paint(vec2 world, float layer, float choice, vec2 dx, vec2 dy) {
    vec2 p = world / span;
    vec3 a = textureGrad(paints, vec3(p, layer), dx / span, dy / span).rgb;
    vec3 b = textureGrad(paints, vec3(p + vec2(.37, .59), layer), dx / span, dy / span).rgb;
    return mix(a, b, smoothstep(-.12, .12, choice - .5 + .35 * (b.g - a.g)));
}
${rockMix}
void main() {
    if (!owns()) discard;
    vec2 screen = vec2(gl_FragCoord.x * logical.x + logical.z, logical.w - gl_FragCoord.y * logical.y);
    vec2 v = (screen - camera.xy) * camera.w;
    vec2 world = v + origin;
    vec2 dx = vec2(logical.x * camera.w, 0.), dy = vec2(0., -logical.y * camera.w);
    vec2 at = (v + field.xy) * field.zw;
    vec4 broad = cloudNoise(world / vec2(512., 320.));
    vec4 fine = cloudNoise(world / vec2(128., 80.));
    // Bend the lookup a little: triangle edges become natural outlines.
    vec2 bend = ((broad.xy - .5) * 10. + (fine.zw - .5) * 8.) * vec2(1., .8) * field.zw;
    vec4 near = texture(near0, at + bend) / max(.001, texture(near1, at + bend).a);
    vec4 here = texture(near1, at);
    float light = 2. * here.r / max(.02, here.g);
    vec4 region = texture(wide1, at);
    vec4 far = texture(wide0, at) / max(.001, region.a);

    // The waterline is rounder than the triangles and a little uneven.
    float wet = mix(near.w, far.w, .3) + .05 * (cloudNoise(world / vec2(64., 40.)).z - .5);

    vec3 color = vec3(0.);
    if (wet < .62) {
        // The near field jumps along the triangles, so the line would follow
        // them however much of the wide field is added. Four more reads next
        // to a border (never inside a surface) turn the jump into a slope.
        vec4 mild = near;
        if (max(max(far.x, far.y), max(far.z, 1. - far.x - far.y - far.z)) < .985) {
            vec2 r = field.zw * vec2(8., 6.4);
            vec4 sum = near;
            for (int i = 0; i < 4; ++i) {
                vec2 q = at + bend + r * (i < 2 ? vec2(float(i) * 2. - 1., .35) : vec2(.35, float(i) * 2. - 5.));
                sum += textureLod(near0, q, 0.) / max(.001, textureLod(near1, q, 0.).a);
            }
            mild = mix(sum * .2, far, .3);
        }
        vec4 land = vec4(mild.xyz, max(0., 1. - mild.x - mild.y - mild.z - mild.w));
        // The shallows borrow the surface of their bank.
        land /= max(.02, land.x + land.y + land.z + land.w);
        vec3 rock = vec3(0.), snow = rock, sand = rock;
        float hRock = 0., hSnow = 0., hSand = 0.;
        vec2 turf = vec2(512., 320.);
        vec3 grass = textureGrad(meadow, world / turf, dx / turf * .8, dy / turf * .8).rgb;
        vec3 tint = textureLod(meadowTint, world / vec2(1024., 640.), 0.).rgb * 2.;
        grass *= mix(tint, vec3(1.), smoothstep(.61, .91, max(grass.r, grass.b)));
        float hGrass = .35 + .5 * (fine.y - .5) + .5 * (grass.g - .5);
        if (land.x + land.y > .01) {
            // Slabs, fissures and scree over a field as wide as the view.
            vec4 stone = textureGrad(massif, world / turf, dx / turf * .8, dy / turf * .8);
            // The same slow waves as rockKind in wimpeltal.js, with ragged borders.
            vec2 k = world * 6.2831853 / vec2(1024., 1280.);
            float kind = .47 + .25 * sin(3. * k.x + 4. * k.y + 1.) + .23 * sin(-2. * k.x + 5. * k.y + 2.6)
                + .20 * sin(5. * k.x - 3. * k.y) + .14 * sin(6. * k.x + 7. * k.y + 4.);
            float tone = rockTone(stone.rgb, kind + .5 * (broad.z - .5));
            rock = rockPaint(tone);
            snow = snowPaint(stone.a);
            hRock = .3 + 1.1 * (tone - .5);
            hSnow = .3 + .9 * (stone.a - .5) + .6 * (fine.w - .5);
        }
        if (land.z > .01) {
            sand = paint(world, 0., broad.w, dx, dy);
            hSand = .3 + .8 * (sand.g - .6);
        }
        vec4 score = mix(vec4(-9.), land + .34 * vec4(hRock, hSnow, hSand, hGrass), step(.015, land));
        float top = max(max(score.x, score.y), max(score.z, score.w));
        vec4 w = max(vec4(0.), score - top + .13);
        w /= w.x + w.y + w.z + w.w;
        color = rock * w.x + snow * w.y + sand * w.z + grass * w.w;
        // Bare earth where the turf thins out.
        color *= mix(vec3(1.), vec3(.88, .80, .66), 2.2 * w.w * (1. - w.w));
        // The bank: soil or beach towards the waterline, damp at its foot.
        vec3 soil = mix(vec3(.62, .52, .33), vec3(.76, .66, .44), fine.y) * (.86 + .3 * fine.z);
        if (land.z > .3) soil = sand;
        color = mix(color, soil, smoothstep(.30, .45, wet + .10 * (fine.y - .5)) * .85);
        color *= 1. - .30 * smoothstep(.41, .50, wet);
        // Mountains: the engine's light, deepened on slopes that turn away and
        // once more where the ground lies darker than its surroundings.
        float hollow = light - 2. * region.r / max(.02, region.g);
        float form = light < 1. ? pow(light, 1.4) : 1. + (light - 1.) * mix(1.1, .3, w.y);
        form *= clamp(1. + mix(1.15, .75, w.y) * hollow, .74, 1.15);
        // A soft floor: the deepest gorge keeps its drawing.
        form = max(form, .30 + .25 * form) - .06 * w.y;
        vec3 alpine = form * mix(vec3(.94, .99, 1.08), vec3(1.02, 1., .97), smoothstep(.45, 1.05, form));
        // The snow lies on the rock with a lip that shades its foot.
        alpine *= 1. - .20 * w.x * smoothstep(.10, .42, land.y);
        color *= mix(vec3(light), alpine, w.x + w.y);
    }
    if (wet > .44) {
        // Two sheets of the painted water drift against each other.
        vec2 flow = vec2(time * 1.9, time * .7);
        vec2 wobble = 2.2 * vec2(sin(world.y * 6.2831853 / 51.2 + time * .8), cos(world.x * 6.2831853 / 64. + time * .66))
            + 3. * (fine.xy - .5);
        vec3 one = textureGrad(paints, vec3((world + flow + wobble) / span, 1.), dx / span, dy / span).rgb;
        vec3 two = textureGrad(paints, vec3((world - flow * .8 - wobble.yx) / span + .41, 1.), dx / span, dy / span).rgb;
        vec3 sheet = mix(one, two, .5);
        float caustic = min(one.r, two.r);
        float depth = smoothstep(.5, 1., wet) * .3 + .7 * smoothstep(.5, 1., far.w);
        vec3 body = mix(vec3(.30, .70, .66), vec3(.075, .55, .64), smoothstep(0., .42, depth));
        body = mix(body, vec3(.04, .455, .57), smoothstep(.35, 1.1, depth + .22 * (broad.x - .5)));
        body *= 1. + 1.5 * (dot(sheet, vec3(.12, .5, .38)) - .6);
        // The bed shines through near the bank.
        vec3 bed = vec3(.70, .62, .42) * (.8 + .5 * caustic) * vec3(.72, .93, .88);
        body = mix(bed, body, smoothstep(0., .24, depth) * .8 + .2);
        body += vec3(.55, .80, .72) * smoothstep(.09, .36, caustic) * mix(.60, .26, smoothstep(.1, .8, depth));
        // Broad pale bands of sky travel over open water.
        float sky = cloudNoise((world + vec2(time * 3.1, time * 1.3)) / vec2(256., 80.)).z;
        body += vec3(.07, .12, .13) * smoothstep(.45, .95, sky) * smoothstep(.2, .8, depth);
        // Foam: a thin edge that breathes, and one weaker line behind it.
        float swell = .5 + .5 * sin(time * 1.05 + broad.y * 21.);
        float reach = wet + .035 * (fine.x - .5) + .018 * swell;
        float edge = 1. - smoothstep(0., .030, abs(reach - .528));
        float trail = 1. - smoothstep(0., .024, abs(reach - .60 - .045 * swell));
        float broken = smoothstep(.36, .60, cloudNoise((world + vec2(time * .9, 0.)) / vec2(64., 40.)).x);
        body = mix(body, vec3(.88, .97, .93), edge * (.40 + .4 * broken) + trail * broken * .34 * (1. - swell * .4));
        color = wet < .62 ? mix(color, body, smoothstep(.485, .505, wet + .012 * swell)) : body;
    }
    pixel = vec4(color, 1.);
}`;

// Reeds and lilies: painted once, swaying from the root.
export const plantVertex = `
layout(location=0) in vec4 plant; // view position, variant, phase
uniform vec2 resolution;
uniform vec2 cells;
${plane}
out vec2 uv;
flat out vec4 box;
flat out float sway;
void main() {
    vec2 corner = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    vec2 p = ((plant.xy + corner * vec2(38., 42.)) * camera.z + camera.xy + .49) / resolution;
    gl_Position = vec4(p.x * 2. - 1., 1. - p.y * 2., 0., 1.);
    vec2 cell = vec2(mod(plant.z, cells.x), floor(plant.z / cells.x));
    uv = (cell + corner) / cells;
    box = vec4(cell, cell + 1.) / cells.xyxy;
    sway = sin(time * 1.3 + plant.w) * .6 + sin(time * 2.7 + plant.w * 1.7) * .25;
}`;
export const plantFragment = `
precision highp float;
uniform sampler2D plants;
in vec2 uv;
flat in vec4 box;
flat in float sway;
out vec4 pixel;
void main() {
    float up = max(0., .56 - (uv.y - box.y) / (box.w - box.y));
    vec2 p = uv + vec2(sway * up * up * .5 * (box.z - box.x), 0.);
    if (p.x < box.x || p.x > box.z) discard;
    pixel = texture(plants, p);
    if (pixel.a < .01) discard;
}`;

// The basic program draws its projected silhouettes into the shade layer (MAX
// blending, nothing darkens twice); the contact shade joins in green.
export const contactVertex = `
layout(location=0) in vec4 rect;
layout(location=1) in vec4 source;
layout(location=2) in vec4 details;
layout(location=3) in vec4 tint;
uniform vec2 resolution;
uniform float caster; // 0 plants and stones, 1 figures, 2 buildings
out vec2 p;
flat out float strength;
void main() {
    vec2 corner = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    vec2 unit = rect.zw / abs(details.xy);
    float width = abs(details.x), base = tint.x;
    vec2 centre = vec2(width * .5, base), radius;
    strength = tint.z;
    if (caster > 1.5) {
        float depth = tint.w > 0. ? tint.w : width * .2;
        centre.y -= depth * .55 + 1.;
        radius = vec2(width * .60, depth * .85 + 6.);
        // Open scaffolds and half built walls press less on the ground.
        strength *= source.z > 0. ? .5 : .85;
    } else if (caster > .5) {
        radius = vec2(4.6, 2.1);
        strength *= .75;
    } else {
        // Flags, signs and border posts are narrow; plants and rocks spread.
        bool broad = width > 17.;
        radius = broad ? vec2(width * .46, width * .22) : vec2(3.6, 1.6);
        if (broad) centre.y -= 1.;
        strength *= .6;
    }
    p = corner * 2. - 1.;
    vec2 pos = (rect.xy + vec2(.49) + (centre + p * radius) * unit) / resolution;
    gl_Position = vec4(pos.x * 2. - 1., 1. - pos.y * 2., 0., 1.);
}`;
export const contactFragment = `
precision mediump float;
in vec2 p;
flat in float strength;
out vec4 pixel;
void main() {
    float d = 1. - dot(p, p);
    if (d <= 0.) discard;
    pixel = vec4(0., d * d * (3. - 2. * d) * strength, 0., 0.);
}`;
export const shadeFragment = `
precision highp float;
uniform sampler2D shade;
uniform vec2 soft; // blur radius in texture units
in vec2 uv;
out vec4 pixel;
void main() {
    vec4 centre = texture(shade, uv);
    float veil = centre.a * 2.;
    for (int i = 0; i < 12; ++i) {
        float a = float(i) * 2.39996, r = sqrt((float(i) + .5) / 12.);
        veil += texture(shade, uv + soft * r * vec2(cos(a), sin(a))).a;
    }
    // Shade keeps the colour of the ground and turns cool.
    vec3 tone = mix(vec3(1.), vec3(.30, .40, .55), min(1., veil / 14. * 1.75));
    tone *= mix(vec3(1.), vec3(.42, .42, .44), min(.85, centre.g));
    pixel = vec4(tone, 1.);
}`;

// Small life of the air, computed from the world lattice: no buffers, no
// simulation. The ground below decides what a cell carries.
export const moteVertex = `
precision highp sampler2D;
${plane}
uniform vec2 resolution;
uniform ivec4 cells;    // first cell, columns, particles per cell
uniform sampler2D near0;
uniform sampler2D near1;
out vec2 p;
flat out vec4 look;     // kind, alpha, two seeds
flat out float flap;
vec4 random(ivec2 cell, int n) {
    uvec3 v = uvec3(cell.x + 97, cell.y + 53, n + 7) * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return vec4(v.x & 0xffffu, v.y & 0xffffu, v.z & 0xffffu, (v.x ^ v.y) >> 16u) / 65535.;
}
void main() {
    int per = cells.w, n = gl_InstanceID % per, index = gl_InstanceID / per;
    ivec2 cell = cells.xy + ivec2(index % cells.z, index / cells.z);
    // 64 map units per cell; 16 x 20 cells are one period of the world.
    ivec2 home = ivec2((cell.x % 16 + 16) % 16, (cell.y % 20 + 20) % 20);
    vec4 r = random(home, n), q = random(home + 32, n);
    vec2 v = (vec2(cell) + r.xy) * 64. - origin;
    vec2 at = (v + field.xy) * field.zw;
    vec4 ground = textureLod(near0, at, 0.);
    float cover = textureLod(near1, at, 0.).a;
    ground /= max(.05, cover);
    float grass = 1. - ground.x - ground.y - ground.z - ground.w;
    vec2 size = vec2(1.), offset = vec2(0.);
    float kind = 0., alpha = 0.;
    flap = 1.;
    if (cover > .5) {
        if (ground.w > .93) {
            // Sun glints on open water.
            float t = fract(time * (.16 + .1 * r.z) + r.w);
            float life = max(0., 1. - abs(t - .5) * 14.);
            if (n < 2) { kind = 3.; alpha = life * .65; size = vec2(2.2 + 1.7 * q.x) * (.5 + .5 * life); }
        } else if (ground.y > .8) {
            if (n < 4) {
                float t = fract(time * (.13 + .09 * r.z) + r.w);
                float life = max(0., 1. - abs(t - .5) * 11.);
                kind = 3.; alpha = life; size = vec2(1.6 + 1.3 * q.x) * (.5 + .5 * life);
            } else {
                float t = fract(time * .11 + r.w);
                kind = 2.; alpha = .33 * sin(3.1416 * t) * q.y;
                offset = vec2(-40. + 80. * t, -6. + 5. * sin(t * 9. + r.z * 6.));
                size = vec2(9. + 7. * q.x, 1.5);
            }
        } else if (ground.z > .85) {
            if (n < 3) {
                float t = fract(time * (.10 + .05 * q.z) + r.w);
                kind = 2.; alpha = .42 * sin(3.1416 * t) * (.4 + .6 * q.y);
                offset = vec2(-55. + 110. * t, 3. * sin(t * 8. + r.z * 6.));
                size = vec2(10. + 9. * q.x, 1.4 + q.x);
            }
        } else if (grass > .9) {
            if (n == 0 && r.z < .055) {
                // Butterflies wander in loops around their patch of flowers.
                float t = time * (.55 + .25 * r.w) + 40. * q.x;
                offset = vec2(16. * sin(t * .7) + 7. * sin(t * 1.9 + 2.), 7. * sin(t * .93 + 1.) + 3.2 * sin(t * 2.7));
                kind = 4.; alpha = 1.; size = vec2(2.5, 2.1);
                flap = abs(sin(time * (13. + 3. * q.y) + 9. * q.z)) * .6 + .4;
            } else if (n > 0 && n < 4) {
                float t = fract(time * (.030 + .018 * r.z) + r.w);
                offset = vec2(-34. + 68. * t + 5. * sin(t * 11. + 6. * q.x), 9. - 27. * t + 3. * sin(t * 17. + 6. * q.y));
                kind = 1.; alpha = .75 * sin(3.1416 * t); size = vec2(.75 + .5 * q.z);
            }
        }
    }
    p = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2. - 1.;
    look = vec4(kind, alpha, q.zw);
    if (alpha <= .004) { gl_Position = vec4(2., 2., 2., 1.); return; }
    // Butterflies bank into their turns.
    float lean = kind > 3.5 ? .9 * sin(time * (.39 + .17 * r.w) + 40. * q.x) : 0.;
    vec2 reach = p * size;
    reach = vec2(reach.x * cos(lean) - reach.y * sin(lean), reach.x * sin(lean) + reach.y * cos(lean));
    vec2 pos = ((v + offset + reach) * camera.z + camera.xy + .49) / resolution;
    gl_Position = vec4(pos.x * 2. - 1., 1. - pos.y * 2., 0., 1.);
}`;
export const moteFragment = `
precision highp float;
in vec2 p;
flat in vec4 look;
flat in float flap;
out vec4 pixel;
void main() {
    float d = length(p);
    vec4 c;
    if (look.x < 1.5) {
        // Floating seed: a bright core in a loose tuft.
        c = vec4(1., .98, .86, 1.) * max(.95 * (1. - smoothstep(.25, .6, d)), .35 * (1. - smoothstep(.3, 1., d)));
    } else if (look.x < 2.5) {
        float a = (1. - p.x * p.x) * (1. - p.y * p.y);
        c = vec4(1., .95, .84, 1.) * a * a;
    } else if (look.x < 3.5) {
        vec2 q = abs(p);
        c = vec4(1., 1., .96, 1.) * min(1., max(0., 1. - (q.x + q.y + 6. * q.x * q.y)) * 1.6 + .5 * max(0., 1. - d * 2.));
    } else {
        // Two wings fold about the body.
        float x = abs(p.x) / flap;
        float wing = min(length((vec2(x, p.y) - vec2(.52, -.28)) / vec2(.48, .56)),
                         length((vec2(x, p.y) - vec2(.40, .46)) / vec2(.36, .42)));
        vec3 tone = look.z < .34 ? vec3(1., .95, .80) : look.z < .67 ? vec3(1., .74, .20) : vec3(.55, .74, 1.);
        float aa = max(.02, fwidth(wing));
        float a = 1. - smoothstep(1. - aa, 1. + aa, wing);
        vec3 paint = mix(tone, vec3(.24, .13, .08), smoothstep(.70, .92, wing));
        float body = (1. - smoothstep(.07, .15, abs(p.x))) * (1. - smoothstep(.5, .62, abs(p.y)));
        c = vec4(mix(paint, vec3(.17, .10, .08), body), 1.) * max(a, body);
    }
    pixel = c * look.y;
}`;

// Warm light of a fire on everything around it.
export const glowVertex = `
layout(location=0) in vec4 rect;
layout(location=2) in vec4 details;
layout(location=3) in vec4 tint;
uniform vec2 resolution;
out vec2 p;
flat out float power;
void main() {
    p = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2. - 1.;
    power = 0.;
    if (details.w != 11.) { gl_Position = vec4(2., 2., 2., 1.); return; }
    power = smoothstep(0., .15, tint.x) * (1. - smoothstep(.6, 1., tint.x)) *
        (.86 + .09 * sin(tint.y * 9. + tint.z) + .05 * sin(tint.y * 23. + tint.z * 3.));
    vec2 pos = (rect.xy + rect.zw * (vec2(.5, .72) + p * vec2(1.9, 1.35))) / resolution;
    gl_Position = vec4(pos.x * 2. - 1., 1. - pos.y * 2., 0., 1.);
}`;
export const glowFragment = `
precision mediump float;
in vec2 p;
flat in float power;
out vec4 pixel;
void main() {
    float d = max(0., 1. - length(p));
    pixel = vec4(vec3(1., .46, .13) * d * d * .50 * power, 0.);
}`;

// Resolve: average the finer picture, let cloud shadows drift over the land,
// then a restrained grade. The interface is drawn afterwards, untouched.
export const finishFragment = `
precision highp float;
${plane}
${noise}
uniform sampler2D scene;
uniform vec4 logical;
uniform vec4 texels;    // 1 / size of the scene, sample spread, sharpen reach
in vec2 uv;
out vec4 pixel;
void main() {
    vec3 c;
    if (texels.z > 0.) {
        vec2 d = texels.xy * texels.z, e = vec2(d.x, -d.y);
        c = .25 * (texture(scene, uv + d).rgb + texture(scene, uv - d).rgb +
            texture(scene, uv + e).rgb + texture(scene, uv - e).rgb);
    } else c = texture(scene, uv).rgb;
    // Return the crispness an average takes, bounded by the neighbours.
    vec2 s = texels.xy * texels.w;
    vec3 n = texture(scene, uv + vec2(0., s.y)).rgb, m = texture(scene, uv - vec2(0., s.y)).rgb;
    vec3 o = texture(scene, uv + vec2(s.x, 0.)).rgb, u = texture(scene, uv - vec2(s.x, 0.)).rgb;
    vec3 low = min(c, min(min(n, m), min(o, u))), high = max(c, max(max(n, m), max(o, u)));
    c = clamp(c + .25 * (c - .25 * (n + m + o + u)), low, high);

    vec2 screen = vec2(gl_FragCoord.x * logical.x + logical.z, logical.w - gl_FragCoord.y * logical.y);
    vec2 drift = (screen - camera.xy) * camera.w + origin - vec2(time * 7., time * 2.6);
    float cloud = cloudNoise(drift / vec2(1024., 640.)).x * .72 + cloudNoise(drift / vec2(512., 320.) + .3).y * .28;
    float cover = smoothstep(.50, .66, cloud);
    // Clouds cool the land; the sunny gaps are a touch warmer than before.
    c *= mix(vec3(1.02, 1.01, .98), vec3(.82, .87, .92), cover);
    c = clamp(mix(vec3(dot(c, vec3(.2126, .7152, .0722))), c, 1.05), 0., 1.);
    pixel = vec4(mix(c, c * c * (3. - 2. * c), .15), 1.);
}`;
