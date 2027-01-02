// Shaders of ships and the shipyard, see ship.js. The solid is drawn larger into
// a picture of its own: colour, and in alpha the number of the part. ship.js then
// lays it on the sea with an ink line wherever two parts meet, like a painting.
//
// Places are map units from the anchor on the water: x right, y towards the
// viewer, z up. On the screen a place lies at (x, .625 y - z).
export const DEPTH = 320;  // range of nearness, y + .625 z

const project = `
uniform vec3 viewX;
uniform vec3 viewY;
uniform vec4 frame;       // left, top, width, height
vec4 projected(vec3 p) {
    vec2 s = (vec2(dot(viewX, p), dot(viewY, p)) - frame.xy) / frame.zw;
    return vec4(s.x * 2. - 1., 1. - s.y * 2., -(p.y + .625 * p.z) / ${DEPTH}., 1.);
}`;

export const solidVertex = project + `
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec2 uv;
layout(location=3) in vec4 info;    // material, part, bone, building stage
layout(location=4) in float coat;   // 1 realm's colour, 2 painted lozenges
uniform mat4 body;
uniform mat4 bones[8];
uniform vec4 cloth[2];    // set, fill, sway, side
uniform vec3 wind;        // direction of the wind over the deck, strength
uniform float time;
uniform float build;      // how far the building has come, 2 when finished
uniform float swell;      // bow wave
uniform float hoist;      // pennants
out vec3 place;
out vec3 facing;
out vec2 at;
out float height;
flat out vec4 kind;       // material, part, coat, age since it was fitted
out vec3 local;           // on the hull itself
flat out float rip;       // 1 torn canvas, 2 in rags
const float PI = 3.14159265;

// Canvas hanging from its yard: u across, v down.
vec3 canvasAt(float u, float v, vec3 size, vec4 c) {
    float set = c.x, arch = 1. - u * u;
    float belly = sin(PI * pow(clamp(v, 0., 1.), .72)) * (.55 + .45 * arch) + .22 * v * arch;
    float slack = (1. - c.y) * set;
    float shake = sin(v * 7. - time * 6.5 + u * 2.7) * .9 * slack * v + sin(u * 9. + time * 8.) * .35 * v * (.25 + slack);
    vec3 p;
    p.x = 2.6 + (size.x * .60 * c.y * belly + shake) * set;
    p.y = u * size.x * (.97 + .07 * v - .10 * c.y * sin(PI * v)) + c.z * v;
    p.z = -1. - size.y * v * set * (1. - .15 * arch * v * v) + (1. - set) * .4;
    return p;
}

void main() {
    int bone = int(info.z + .5);
    float material = info.x;
    vec3 p = position, n = normal;
    if (material == 5.) {
        vec4 c = cloth[bone - 1];
        float e = .02;
        p = canvasAt(uv.x, uv.y, position, c);
        n = normalize(cross(canvasAt(uv.x + e, uv.y, position, c) - canvasAt(uv.x - e, uv.y, position, c),
            canvasAt(uv.x, uv.y + e, position, c) - canvasAt(uv.x, uv.y - e, position, c)));
        if (c.x < .03) p = vec3(0., 0., -1.);
    } else if (material == 13.) {
        // The furled bundle below the yard.
        float much = 1. - cloth[bone - 1].x;
        p = vec3(3., position.y, -1.2) + (position - vec3(3., position.y, -1.2)) * (.25 + .95 * much);
    } else if (material == 11.) {
        // A pennant streams with the wind from its hoist.
        float u = uv.x, wave = sin(u * 7.5 - time * 7.) * (.25 + u) * 1.5;
        vec2 along = wind.xy, side = vec2(-along.y, along.x);
        float droop = mix(6., 1.2, wind.z) * u * u;
        p = vec3(normal.xy, mix(26., normal.z, hoist)) + vec3(along * position.x * u + side * wave, (uv.y - .5) * position.y * (1. - .82 * u) - droop + .6 * wave);
        n = normalize(vec3(side * .9 + along * cos(u * 7.5 - time * 7.) * .7, .5));
    }
    if (material == 21.) p = vec3(p.x, p.y * (.94 + .06 * swell), p.z * swell + .3 * sin(time * 5. + p.x * .9) * swell);
    mat4 m = body * bones[bone];
    vec4 w = m * vec4(p, 1.);
    // A new piece is lowered into its place.
    float fresh = clamp((build - info.w) / .014, 0., 1.);
    w.z += (1. - fresh) * (1. - fresh) * 9.;
    if (fresh <= 0.) w.xyz = vec3(0., 0., -9000.);
    local = bone == 0 ? p : vec3(9999.);
    rip = material == 5. ? cloth[bone - 1].w : 0.;
    place = w.xyz;
    facing = mat3(m) * n;
    at = uv;
    height = p.z;
    kind = vec4(material, info.y, coat, fresh);
    gl_Position = fresh <= 0. ? vec4(2., 2., 2., 1.) : projected(place);
}`;

export const solidFragment = `
in vec3 place;
in vec3 facing;
in vec2 at;
in float height;
flat in vec4 kind;
in vec3 local;
flat in float rip;
uniform vec4 holes[3];     // where the hull was struck, and how wide
uniform sampler2D grain;   // wood, clouds, threads, fine
uniform sampler2D marks;   // the sign of each realm
uniform sampler2D label;   // the name of the ship
uniform vec3 team;
uniform float slot;
uniform float painted;     // how far the paint has come, 0 to 1
uniform float glow;        // lantern
uniform float time;
uniform float cut;         // 1: only what stands above the water
out vec4 color;

const float PI = 3.14159265;

// Shadow, tone and light of each material.
const vec3 tones[81] = vec3[81](
    vec3(.30,.145,.085), vec3(.69,.395,.18), vec3(1.,.76,.42),     // oak
    vec3(.42,.235,.11), vec3(.84,.565,.27), vec3(1.,.87,.57),      // pine
    vec3(.17,.085,.065), vec3(.43,.225,.115), vec3(.80,.49,.25),   // dark oak
    vec3(.1), vec3(.5), vec3(1.),                                  // realm
    vec3(.49,.38,.27), vec3(.88,.79,.60), vec3(1.,.97,.85),        // cream
    vec3(.56,.44,.32), vec3(.93,.85,.68), vec3(1.,.985,.90),       // canvas
    vec3(.25,.15,.09), vec3(.52,.36,.20), vec3(.86,.67,.40),       // rope
    vec3(.45,.20,.05), vec3(.93,.62,.14), vec3(1.,.93,.55),        // gold
    vec3(.12,.13,.17), vec3(.33,.36,.42), vec3(.72,.78,.82),       // iron
    vec3(.13,.07,.05), vec3(.36,.20,.105), vec3(.60,.37,.19),      // inside
    vec3(.85,.42,.08), vec3(1.,.78,.30), vec3(1.,.97,.75),         // glass
    vec3(.1), vec3(.5), vec3(1.),                                  // flag
    vec3(.05,.045,.055), vec3(.15,.125,.125), vec3(.42,.38,.38),   // tar
    vec3(.50,.39,.28), vec3(.89,.80,.62), vec3(1.,.97,.86),        // furled canvas
    vec3(.25,.27,.31), vec3(.56,.58,.60), vec3(.87,.87,.82),       // stone
    vec3(.36,.22,.10), vec3(.74,.53,.27), vec3(.97,.81,.52),       // sack
    vec3(.10,.22,.06), vec3(.28,.48,.13), vec3(.60,.75,.25),       // leaf
    vec3(.75,.18,.04), vec3(1.,.50,.10), vec3(1.,.90,.45),         // ember
    vec3(.66,.44,.20), vec3(.95,.74,.41), vec3(1.,.93,.70),        // shavings
    vec3(.60,.28,.05), vec3(.98,.68,.20), vec3(1.,.93,.60),        // window
    vec3(.45,.33,.20), vec3(.78,.62,.40), vec3(1.,.88,.64),        // hemp
    vec3(.50,.76,.79), vec3(.84,.95,.95), vec3(1.),                // foam
    vec3(.36,.11,.08), vec3(.72,.27,.15), vec3(.97,.58,.34),       // roof tiles
    vec3(.49,.38,.27), vec3(.88,.79,.60), vec3(1.,.97,.85),        // name board
    vec3(.33,.07,.06), vec3(.72,.23,.17), vec3(.98,.58,.44),       // meat, ore
    vec3(.52,.31,.05), vec3(.92,.69,.20), vec3(1.,.94,.58),        // wheat
    vec3(.18,.27,.34), vec3(.50,.65,.72), vec3(.92,.98,.98));      // fish

float cloud0() { return texture(grain, vec2(at.x / 37. - time * .35, at.y / 23.)).g; }

void main() {
    if (cut > .5 && place.z < .2) discard;
    int m = int(kind.x + .5);
    vec3 n = normalize(facing);
    bool back = dot(n, vec3(0., .78, .625)) < 0.;
    if (m == 5 || m == 11) { if (n.y * .84 + n.z * .55 < 0.) n = -n; }
    if (m == 21) {
        // Ragged towards its end and its outer edge.
        float gone = at.x / 30. + .55 * max(0., at.y - 1.6);
        if (cloud0() + .25 * (texture(grain, at / 11.).g - .5) < .16 + .62 * gone) discard;
    }
    if (back && m != 9) n = -n;
    float fray = 9.;
    if (m == 5 && rip > .5) {
        // A long tear first, then rags.
        float jag = (texture(grain, vec2(at.y * .8, .31)).a - .5) * .10 + (texture(grain, vec2(at.y * .23, .7)).g - .5) * .30;
        fray = (abs(at.x - .34 - jag + .22 * (at.y - .5)) - .085 * sin(PI * clamp((at.y - .20) / .56, 0., 1.))) * 9.;
        if (at.y < .20 || at.y > .76) fray = 9.;
        if (rip > 1.5) {
            float ends = .70 - .46 * texture(grain, vec2(at.x * .33 + .1, .55)).g - .30 * (texture(grain, vec2(at.x * 1.3, .2)).a - .5) + .28 * abs(at.x);
            fray = min(fray, (ends - at.y) * 7.);
            fray = min(fray, (.655 - texture(grain, vec2(at.x * .55 + .62, at.y * .42 + .1)).g) * 11.);
        }
        if (fray < 0.) discard;
    }
    float hole = 9.;
    for (int i = 0; i < 3; ++i) if (holes[i].w > 0.) {
        vec3 q = (local - holes[i].xyz) * vec3(1., .55, 1.08);
        float jag = (texture(grain, vec2(local.x / 21. + float(i) * .3, local.z / 15.)).g - .5) * .8 + (fract(floor(local.z / 1.9) * .618 + float(i) * .37) - .5) * .42;
        hole = min(hole, length(q) / holes[i].w + jag * .7);
    }
    vec3 low = tones[3 * m], tone = tones[3 * m + 1], high = tones[3 * m + 2];
    vec4 near = texture(grain, at / vec2(34., 3.) + kind.y * .137);
    vec4 cloud = texture(grain, place.xy / 61. + place.z / 47. + .3);
    bool wood = m < 3 || m == 9;
    float coat = kind.z;
    if (coat > .5 && coat < 2.5 && painted > 0.) {
        float edge = smoothstep(-.02, .02, painted * 1.1 - at.x / 78. - .06 * (cloud.g - .5));
        vec3 hue = team;
        if (coat > 1.5) {
            // Lozenges in the realm's colour on cream.
            vec2 q = vec2(abs(fract(at.x / 5.2) - .5), abs(fract(at.y) - .5));
            hue = mix(vec3(.96, .88, .68), team, step(q.x * 1.05 + q.y, .40));
        }
        float worn = smoothstep(.80, .93, near.r + .2 * (near.a - .5));
        edge *= 1. - .55 * worn;
        low = mix(low, hue * hue * .30 + vec3(.05, .02, .03), edge); tone = mix(tone, hue * .84, edge); high = mix(high, mix(hue, vec3(1., .97, .85), .55), edge);
    }
    if (m == 3 || m == 11) { low = team * team * .32 + vec3(.05, .02, .04); tone = team * .88; high = mix(team, vec3(1., .98, .9), .6); }
    if (m == 5) {
        // Two broad stripes, and the sign of the realm in the middle.
        float across = abs(at.x);
        float stripe = smoothstep(.505, .52, across) * (1. - smoothstep(.80, .815, across));
        vec2 q = vec2(at.x, (at.y - .49) * 1.86) / .80 + .5;
        float sign = 0.;
        if (q.x > 0. && q.x < 1. && q.y > 0. && q.y < 1.) sign = texture(marks, vec2((slot + q.x) / 8., q.y)).a;
        float dye = max(stripe, smoothstep(.4, .6, sign)) * (.90 + .10 * cloud.g);
        low = mix(low, team * team * .42 + vec3(.07, .03, .04), dye); tone = mix(tone, team * .88, dye); high = mix(high, mix(team, vec3(1.), .45), dye);
    }

    // Light from the upper left, a little from the front, and the sky above.
    vec3 sun = normalize(vec3(-.58, .34, .74));
    float lit = dot(n, sun);
    float s = .41 + .44 * lit + .12 * n.z;
    if (m == 5) {
        // The sun shines through the canvas.
        s = .50 + .40 * lit;
        float seam = abs(fract(at.x * 4.5) - .5);
        s -= .13 * (1. - smoothstep(.0, .035, abs(seam - .5)));
        for (float r = .22; r < .6; r += .2) {
            float d = at.y - r;
            s -= .12 * (1. - smoothstep(.004, .012, abs(d)));
            vec2 tie = vec2(fract(at.x * 9.) - .5, d * 9. - .22);
            s -= .28 * (1. - smoothstep(.04, .09, abs(tie.x))) * step(0., tie.y + .22) * step(tie.y, .32);
        }
        s += .13 * (cloud.g - .5) + .07 * (near.a - .5);
        s -= .22 * smoothstep(.95, .99, max(abs(at.x), at.y));
    }
    if (wood) {
        float board = fract(at.y), plank = floor(at.y), strength = m == 9 ? .6 : 1.;
        s += (near.r - .5) * .34 * strength;
        s -= .34 * (1. - smoothstep(.02, .16, board)) * strength;
        s += .17 * smoothstep(.70, .92, board) * strength * step(0., lit);
        s += .10 * (fract(plank * .618) - .5);
        // Ends of the boards, with their nails.
        float end = fract(at.x / 27. + plank * .381 + .5) * 27.;
        float joint = smoothstep(0., .25, end) * (1. - smoothstep(.45, .7, end));
        vec2 nail = vec2(abs(end - 1.9), (board - .5) * 2.2);
        if (m != 9 && kind.y < 120.) s -= .30 * joint + .22 * (1. - smoothstep(.14, .30, length(nail)));
        s += .09 * (cloud.g - .5);
    }
    if (m == 6 || m == 20) s += .22 * (fract(at.x * .7 + at.y * .5) - .5);
    if (m == 11) s = .60 + .34 * n.x * sign(n.y + .01) + .1 * n.z;
    if (m == 22) {
        // Rows of round tiles.
        float row = floor(at.y * 1.6), y = fract(at.y * 1.6), x = fract(at.x / 2.3 + .5 * mod(row, 2.)) - .5;
        float rim = y - .30 + .9 * x * x * 1.3;
        s += .16 * (fract(sin(row * 17.3 + floor(at.x / 2.3 + .5 * mod(row, 2.)) * 5.1) * 43.7) - .5) + .20 * (y - .4);
        s += .42 * (cloud.g - .5) - .07;
        s -= .34 * (1. - smoothstep(.0, .14, abs(rim))) + .20 * (1. - smoothstep(.03, .09, .5 - abs(x))) * step(0., rim);
    }
    if (m == 21) s = .46 + .20 * smoothstep(0., 4., place.z) + .25 * lit + .2 * (cloud.a - .5);
    if (m == 13) s += .30 * (texture(grain, vec2(at.y * .5, at.x / 9.)).r - .5) - .18 * smoothstep(.3, .0, abs(fract(at.x / 6.3) - .5) - .02);
    if (m == 7 || m == 8) s = s * 1.15 - .08 + .35 * pow(max(0., dot(reflect(-sun, n), normalize(vec3(0., .84, .55)))), 10.);
    if (m == 14 || m == 15 || m == 16) s += .30 * (cloud.a - .5) + .2 * (near.g - .5);
    if (m == 18) s += .5 * (near.r - .5);
    if (m == 10 || m == 19 || m == 17) s = .55 + .35 * glow + .1 * n.z;
    if (m == 19) { vec2 q = abs(fract(at * 1.2 + .5) - .5); s -= .0 * q.x; }
    // The hull is darker and wet near the water.
    float wet = (1. - smoothstep(0., 3.4, place.z + 1.6 * (cloud.g - .5))) * cut;
    s = clamp(s, 0., 1.05);
    // Broad strokes instead of a smooth gradient.
    float stroke = floor(s * 6. + .5 * cloud.a + .25) / 6.;
    s = mix(s, stroke, .42);
    vec3 c = s < .5 ? mix(low, tone, smoothstep(0., .5, s)) : mix(tone, high, smoothstep(.5, 1.02, s) * .92);
    if (m == 23) c = mix(c, vec3(.20, .09, .06), texture(label, at).a);
    if (fray < 1.) c *= mix(.62, 1., fray);
    if (hole < 1.7 && m != 8) {
        // Raw wood around the hole, and the dark hold with its ribs behind it.
        float fine = .72 + .5 * near.r;
        c = mix(c, c * .62, smoothstep(1.7, 1.25, hole));
        c = mix(c, vec3(1., .78, .46) * fine, smoothstep(1.30, 1.16, hole) * step(.25, fract(hole * 2.7 + near.r)));
        vec3 hold = mix(vec3(.055, .03, .035), vec3(.27, .145, .085), step(.74, fract(local.x / 3.7)) * smoothstep(1., .5, hole));
        c = mix(c, hold, smoothstep(1.03, .95, hole));
    }
    if (back && (m == 0 || m == 2)) c *= .7;
    c = mix(c, c * vec3(.50, .60, .64), max(wet, 0.));
    color = vec4(min(c, 1.), kind.y / 255.);
}`;

// Men, drops and sparks: upright pictures with their feet at a place.
export const figureVertex = project + `
layout(location=0) in vec4 foot;      // place, nearness
layout(location=1) in vec4 box;       // left, bottom, width, height
layout(location=2) in vec4 source;    // in the sheet
layout(location=3) in vec2 more;      // part, turned by
out vec2 at;
flat out float part;
void main() {
    vec2 corner = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    at = source.xy + source.zw * vec2(corner.x, 1. - corner.y);
    vec2 q = box.xy + box.zw * corner;
    vec2 middle = box.xy + .5 * box.zw;
    q = middle + mat2(cos(more.y), sin(more.y), -sin(more.y), cos(more.y)) * (q - middle);
    vec3 p = foot.xyz + vec3(q.x, 0., q.y);
    part = more.x;
    gl_Position = projected(p);
    gl_Position.z -= foot.w / ${DEPTH}.;
}`;
export const figureFragment = `
in vec2 at;
flat in float part;
uniform sampler2D people;
uniform float cut;
out vec4 color;
void main() {
    vec4 c = texture(people, at);
    if (c.a < .5) discard;
    color = vec4(c.rgb / c.a, part / 255.);
}`;

// Painted parts of harbour and yard, see sea-cards.js. A picture carries the
// nearness of the solid it shows: that of up to three surfaces.
export const cardVertex = project + `
layout(location=0) in vec4 corner;    // place, part
layout(location=1) in vec4 along;     // side, shade
layout(location=2) in vec4 down;      // side, number of surfaces
layout(location=3) in vec4 source;    // in the sheet
layout(location=4) in vec4 first;     // surface, nearer by
layout(location=5) in vec4 second;    // surface, share that is there
layout(location=6) in vec4 third;     // surface, 1 + height of the ground for its shadow
layout(location=7) in vec4 ground;    // surface, fresh wood
uniform float cut;
out vec2 at;
out vec4 depths;
out vec3 place;
out vec2 inside;
flat out vec4 look;       // part, shade, share, number of surfaces
flat out vec2 more;       // fresh wood, nearer by
float nearness(vec3 plane, vec2 s) { return dot(plane, vec3(s, 1.)); }
void main() {
    vec2 c = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    place = corner.xyz + along.xyz * c.x + down.xyz * c.y;
    at = source.xy + source.zw * c;
    inside = c;
    vec2 s = vec2(place.x, .625 * place.y - place.z);
    depths = vec4(nearness(first.xyz, s), nearness(second.xyz, s), nearness(third.xyz, s), nearness(ground.xyz, s));
    look = vec4(corner.w, along.w, second.w, down.w);
    more = vec2(ground.w, first.w);
    if (cut > .5) place -= vec3(0., 1.6, 1.) * (third.w - 1.);
    gl_Position = projected(place);
    if (cut > .5 && third.w < .5) gl_Position = vec4(2., 2., 2., 1.);
}`;
export const cardFragment = `
in vec2 at;
in vec4 depths;
in vec3 place;
in vec2 inside;
flat in vec4 look;
flat in vec2 more;
uniform sampler2D people;
uniform float cut;
out vec4 color;
void main() {
    vec4 c = texture(people, at);
    if (c.a < .5) discard;
    if (cut > .5 && place.z < .2) discard;
    // While it is being built it grows from below.
    // A fire eats its way down in tongues, with a glowing edge.
    bool fire = more.x > 1.5;
    float left = look.z - (1. - inside.y);
    if (fire) left += look.z * (1. - look.z) * (.34 * sin(inside.x * 19.) + .22 * sin(inside.x * 47. + 1.3) + .12 * sin(inside.x * 101.) - .2);
    if (left < 0.) discard;
    float near = place.y + .625 * place.z;
    if (look.w > .5) near = depths.x;
    if (look.w > 1.5) near = min(near, depths.y);
    if (look.w > 2.5) near = min(near, depths.z);
    if (near < depths.w - .6) discard;
    gl_FragDepth = .5 - .5 * (near + more.y) / ${DEPTH}.;
    vec3 tone = c.rgb / c.a * look.y;
    if (fire) {
        float black = 1. - smoothstep(.0, .16, left), ember = 1. - smoothstep(.0, .035, left);
        tone = mix(mix(tone, tone * vec3(.34, .24, .20), black * step(look.z, .999)), vec3(1., .56, .16), ember * .85 * step(look.z, .999));
    } else if (more.x > 0.) tone = mix(tone, vec3(1., .86, .60) * (.30 + 1.05 * dot(tone, vec3(.3, .6, .1))), more.x);
    color = vec4(min(tone, 1.), look.x / 255.);
}`;

// The finished picture over the sea. Two by two points make one of the screen.
export const layVertex = `
uniform vec4 rect;         // on the screen in clip space
uniform vec2 used;
out vec2 at;
void main() {
    vec2 corner = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    at = corner * used;
    gl_Position = vec4(rect.xy + rect.zw * corner, 0., 1.);
}`;
export const layFragment = `
in vec2 at;
uniform sampler2D picture;
uniform sampler2D nearness;
uniform vec4 frame;
uniform vec2 used;
uniform float ink;         // width of the line, in points of the picture
uniform float anchor;      // depth of the anchor in the scene
uniform float afloat;      // 1 in the water, 0 on land
uniform vec4 land;         // rising ground: slope along x and y, what it starts from, its height
uniform float time;
uniform sampler2D grain;
out vec4 color;
float nearAt(ivec2 p) { return -(texelFetch(nearness, p, 0).r * 2. - 1.) * ${DEPTH}.; }
void main() {
    ivec2 base = ivec2(at - .5), last = ivec2(used) - 1;
    vec4 sum = vec4(0.);
    float front = -1e4;
    int reach = max(1, int(ink + .5));
    const ivec2 ways[4] = ivec2[4](ivec2(1, 0), ivec2(0, 1), ivec2(-1, 0), ivec2(0, -1));
    for (int k = 0; k < 4; ++k) {
        ivec2 p = clamp(base + ivec2(k & 1, k >> 1), ivec2(0), last);
        vec4 c = texelFetch(picture, p, 0);
        float own = nearAt(p), line = 0.;
        bool person = c.a > .77;
        vec3 edge = c.rgb;
        for (int j = 0; j < 4; ++j) {
            ivec2 q = clamp(p + ways[j] * reach, ivec2(0), last);
            vec4 o = texelFetch(picture, q, 0);
            bool painted = o.a > .995;
            if (o.a == c.a || person || o.a > .77 && !painted) continue;
            // A solid in front of something painted keeps its line.
            if (painted && (c.a == 0. || own < nearAt(q))) continue;
            float other = nearAt(q);
            // The line belongs to the nearer part, outside it to both.
            if (c.a == 0.) {
                // No ink where the hull is already under water.
                float across = frame.y + (used.y - float(q.y)) / used.y * frame.w;
                float high = .625 * (other + .625 * across) / 1.390625 - across;
                line = max(line, mix(1., smoothstep(.2, 1.4, high), afloat)); edge = o.rgb;
            }
            else if (painted) line = max(line, .9);
            else if (o.a == 0. || own > other) line = max(line, o.a == 0. ? 1. : clamp((own - other) * .55 + .35, 0., .9));
        }
        vec3 dark = mix(vec3(.15, .075, .055), edge * .30, .45);
        vec3 tint = mix(c.rgb, dark, line);
        float cover = c.a == 0. ? line * .85 : 1.;
        if (c.a > 0.) {
            vec2 s = frame.xy + vec2(p.x, used.y - float(p.y)) / used * frame.zw;
            float y = (own + .625 * s.y) / 1.390625, z = .625 * y - s.y;
            // Below the waterline the hull sinks into the colour of the sea.
            float lap = .8 * sin(s.x * .35 + time * 2.1) + .5 * sin(s.x * .83 - time * 3.2);
            float under = afloat * smoothstep(.3, -.6, z + lap * .55);
            tint = mix(tint, vec3(.07, .33, .41), under * .62);
            cover *= 1. - under * (.42 + .58 * smoothstep(0., -7.5, z));
            front = max(front, y);
        }
        sum += vec4(tint * cover, cover);
    }
    color = sum * .25;
    if (color.a < .004) discard;
    if (front < -9e3) front = 0.;
    // Everything else in the world is sorted by its place on the screen, which the height of the ground lifts.
    float high = clamp(dot(land.xy, vec2(frame.x + at.x / used.x * frame.z, front)) - land.z, 0., land.w);
    gl_FragDepth = clamp(1. - (anchor + (.625 * front - high) * .00001), 0., 1.);
}`;

// Shadow and mirror image on the water, before the ship.
export const mirrorVertex = `
uniform vec4 rect;
out vec2 at;
out vec2 place;
uniform vec4 frame;
void main() {
    at = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    place = frame.xy + frame.zw * vec2(at.x, 1. - at.y);
    gl_Position = vec4(rect.xy + rect.zw * at, 0., 1.);
}`;
export const mirrorFragment = `
in vec2 at;
in vec2 place;
uniform sampler2D picture;
uniform sampler2D grain;
uniform float time;
uniform float strength;
uniform vec2 used;
uniform float mirrored;    // 1 mirror image, 0 shadow
uniform vec2 offset;
out vec4 color;
void main() {
    vec2 where = place + offset;
    float wave = texture(grain, (where - vec2(time * 3.2, time * 2.1)) / vec2(97., 61.)).g - .5;
    vec2 q = at;
    if (mirrored > .5) {
        q.x += (wave * 7. + 1.6 * sin(where.y * .95 + time * 2.6)) / 170. * smoothstep(0., 40., place.y + 14.);
        if (min(min(q.x, q.y), min(1. - q.x, 1. - q.y)) < .03) discard;
        vec4 c = texture(picture, q * used);
        float a = step(.002, c.a), fade = (1. - smoothstep(4., 78., place.y)) * (.62 + .9 * wave);
        // Broken into strokes by the waves.
        vec3 tone = vec3(0.);
        for (int i = -2; i < 3; ++i) tone += textureLod(picture, (q + vec2(float(i) * .012, float(i & 1) * .01)) * used, 0.).rgb / 5.;
        a *= smoothstep(.34, .58, texture(grain, vec2(where.x / 190., where.y / 21. - time * .07)).g) * clamp(fade, 0., 1.);
        color = vec4(mix(tone, vec3(.06, .36, .45), .52) * a, a) * strength;
        return;
    }
    q += wave * .02;
    // Beyond the edge lies what a larger picture has left behind.
    if (min(min(q.x, q.y), min(1. - q.x, 1. - q.y)) < .012) discard;
    float a = 0.;
    for (int j = -1; j < 2; ++j) for (int i = -1; i < 2; ++i) a += step(.002, texture(picture, (q + vec2(i, j) * .0052) * used).a) / 9.;
    a *= strength;
    color = vec4(vec3(.012, .10, .15) * a, a);
}`;

// Foam on the water: the wake, and the water along the hull.
export const foamVertex = `
layout(location=0) in vec2 where;
layout(location=1) in vec4 data;     // across, along, strength, kind (0 wake, 1 hull)
uniform vec4 camera;                 // pan, scale
uniform vec2 origin;
uniform vec2 resolution;
out vec2 place;
out vec4 foam;
void main() {
    place = where; foam = data;
    vec2 s = ((where - origin) * camera.z + camera.xy) / resolution;
    gl_Position = vec4(s.x * 2. - 1., 1. - s.y * 2., 0., 1.);
}`;
export const foamFragment = `
in vec2 place;
in vec4 foam;
uniform sampler2D grain;
uniform float time;
out vec4 color;
void main() {
    float across = abs(foam.x), age = foam.y, power = foam.z;
    if (foam.w > 2.5) {
        // The rim around a chosen ship: gold on a dark line, both with round ends.
        float d = length(foam.xy), soft = fwidth(d) * .5 + .01;
        float dark = .69 * (1. - smoothstep(1.25 - soft, 1.25 + soft, d)), gold = .93 * (1. - smoothstep(.675 - soft, .675 + soft, d));
        color = vec4(mix(vec3(.231, .149, .078) * dark, vec3(1., .898, .580), gold), max(dark, gold));
        return;
    }
    vec4 net = texture(grain, place / 53.), broad = texture(grain, place / 117. + .4);
    vec4 fine = texture(grain, place / 23. + .2);
    float lace = .55 * net.b + .30 * fine.b + .25 * (broad.g - .5);
    float a, shade = 0.;
    if (foam.w > 1.5) {
        float lip = smoothstep(1., .1, across);
        a = lip * smoothstep(.20 + .10 * age, .46 + .10 * age, lace + .22 * lip) * power;
        shade = .25 * smoothstep(1., .0, across) * power;
    } else if (foam.w > .5) {
        // Lace along the planks, drawn aft by the speed.
        float edge = 1. - across;
        float drift = texture(grain, place / 31. + .6).g;
        a = smoothstep(.16, .0, across - .24 - .62 * power * (.35 + 1.1 * (drift - .3))) * (.55 + .45 * smoothstep(.18, .5, lace + .25 * power));
        a *= smoothstep(1., .75, across);
        shade = .22 * smoothstep(1., .2, across);
    } else {
        // Two arms that open behind the stern, and churned water between them.
        float fade = exp(-age * .34) * smoothstep(0., .15, age) * power;
        float arm = smoothstep(.16 + .10 * age * .1, .02, abs(across - .86));
        float middle = smoothstep(.62, .10, across) * exp(-age * .55);
        a = arm * smoothstep(.22 + .055 * age, .40 + .07 * age, lace + .16) * fade * 1.15;
        a = max(a, middle * smoothstep(.10 + .08 * age, .34 + .08 * age, lace) * power * smoothstep(0., .1, age));
        // Close behind the stern the water is still white.
        a = max(a, smoothstep(.75, .2, across + .22 * age + .9 * (.5 - broad.g)) * smoothstep(1.9, .2, age) * power * .9);
        // Small waves cross the wake.
        float ripple = sin(age * 9. - across * 5.) * smoothstep(.9, .5, across) * fade;
        shade = .12 * max(0., -ripple) + .10 * fade * smoothstep(1., .7, across);
        a += .10 * max(0., ripple);
    }
    a = clamp(a, 0., 1.);
    vec3 white = mix(vec3(.72, .89, .90), vec3(.98, 1., .98), smoothstep(.2, .8, a));
    shade *= 1. - a;
    color = vec4(white * a + vec3(.02, .22, .31) * shade, a + shade);
}`;

// Smoke, spray and light: soft round strokes over everything.
export const softVertex = `
layout(location=0) in vec4 spot;    // place on the map, size, depth
layout(location=1) in vec4 tint;    // premultiplied
layout(location=2) in vec4 form;    // softness, turned by, stretched, seed
uniform vec4 camera;
uniform vec2 origin;
uniform vec2 resolution;
out vec2 at;
flat out vec4 hue;
flat out vec4 shape;
void main() {
    at = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2. - 1.;
    vec2 q = at * vec2(spot.z * form.z, spot.z);
    q = mat2(cos(form.y), sin(form.y), -sin(form.y), cos(form.y)) * q;
    vec2 s = ((spot.xy + q - origin) * camera.z + camera.xy) / resolution;
    hue = tint; shape = form;
    gl_Position = vec4(s.x * 2. - 1., 1. - s.y * 2., 1. - 2. * spot.w, 1.);
}`;
export const softFragment = `
in vec2 at;
flat in vec4 hue;
flat in vec4 shape;
uniform sampler2D grain;
out vec4 color;
void main() {
    float r = length(at);
    float rough = texture(grain, at * .16 + shape.w).g - .5;
    float a = 1. - smoothstep(1. - shape.x - .12, 1. - .12, r + rough * .55 * (1. - shape.x));
    if (a < .01) discard;
    // Lit from the upper left.
    float light = shape.x > .95 ? 1. : clamp(.90 - .22 * dot(at, vec2(.6, .8)) + .25 * rough, .55, 1.08);
    // Smoke has grey shadows, water has those of the sea.
    vec3 dim = hue.b > hue.r ? mix(vec3(.50, .86, .93), vec3(1.05), smoothstep(.62, .92, light)) : vec3(light);
    // Without cover of its own it is light: added to what is there.
    color = vec4(hue.a > 0. ? min(hue.rgb * dim, vec3(hue.a)) : hue.rgb, hue.a) * a;
}`;
