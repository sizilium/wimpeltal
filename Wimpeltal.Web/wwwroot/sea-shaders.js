// Shaders of the sea, see sea.js. LEVEL is 0 on low graphics and weak devices,
// 1 on medium and 2 on high. Lengths are map units: a tile is 32 by 20.
export const seaVertex = `
layout(location=0) in vec2 cell;
uniform vec4 camera;      // pan, scale, size of a square
uniform vec2 origin;      // map place of the upper left corner
uniform vec2 resolution;
uniform vec2 extent;
out vec2 place;
void main() {
    place = min((cell + vec2(gl_VertexID & 1, gl_VertexID >> 1)) * camera.w, extent);
    vec2 screen = ((place - origin) * camera.z + camera.xy) / resolution;
    gl_Position = vec4(screen.x * 2. - 1., 1. - screen.y * 2., 0., 1.);
}`;

// The wave at a place: its beach, the waterline, and where the crest is.
const wave = `
uniform vec2 fieldSize;
uniform float time;
uniform sampler2D field;  // distance to the waterline, kind of beach, openness, river mouth
uniform sampler2D noise;  // two clouds, threads of foam, fine grain
const float PERIOD = 7.5; // seconds from wave to wave
const float LENGTH = 116.;
struct Wave { vec4 coast; float grass, sand, pebble, rock, d, force, u, q, crest, runup, edge; };
Wave waveAt(vec2 place, vec4 near, vec4 slow) {
    Wave w;
    w.coast = textureLod(field, place / fieldSize, 0.);
    float kind = w.coast.y + (near.g - .5) * .7;
    w.grass = 1. - smoothstep(.3, .62, kind);
    // Under a grassy edge the sea reaches a little further in, over the plain bank.
    w.d = w.coast.x + (near.r - .5) * mix(11., 5., w.grass) + 6. * w.grass;
    w.rock = smoothstep(2.15, 2.6, kind);
    w.pebble = smoothstep(1.35, 1.8, kind) * (1. - w.rock);
    w.sand = 1. - w.grass - w.rock - w.pebble;
    w.force = mix(.45, 1., w.coast.z);
    // One wave after the other, never at the same moment along the coast.
    w.u = fract(time / PERIOD + slow.r * 4. + (place.x * .6 - place.y * .4) / 900.);
    w.q = w.u < .86 ? w.u : w.u - 1.;
    w.crest = .5 * LENGTH * (1. - 2. * w.q);        // how far the next wave still is
    w.runup = (w.grass * 3. + w.sand * 25. + w.pebble * 15. + w.rock * 8.) * w.force * (.55 + .95 * slow.g);
    w.edge = 2. - w.runup * smoothstep(.45, .63, w.q) * (1. - smoothstep(.65, .86, w.q));
    return w;
}
// Slow over land and water alike, so that a wave arrives as a whole.
// Blended by hand: the steps of the texture unit would show as fine lines.
vec4 slowly(vec2 place) {
    vec2 at = place / 237. + .9, part = fract(at);
    ivec2 i = ivec2(floor(at));
    int level = int(log2(float(textureSize(noise, 0).x) / 8.) + .5);
    part *= part * (3. - 2. * part);
    return mix(mix(texelFetch(noise, i & 7, level), texelFetch(noise, i + ivec2(1, 0) & 7, level), part.x),
        mix(texelFetch(noise, i + ivec2(0, 1) & 7, level), texelFetch(noise, i + 1 & 7, level), part.x), part.y);
}
`;

export const seaFragment = wave + `
in vec2 place;
out vec4 color;
uniform vec2 extent;
uniform sampler2D grit;   // slabs lit, gravel lit and by tone, height of the slabs
const float TURN = 6.2831853;

void main() {
    if (texture(field, place / fieldSize).x < -52.) discard;
    vec4 near = texture(noise, place / 230.);
    vec4 broad = texture(noise, place / 1270. + .37);
    Wave w = waveAt(place, near, slowly(place));
    float grass = w.grass, sand = w.sand, pebble = w.pebble, rock = w.rock, force = w.force;
    float d = w.d, u = w.u, q = w.q, crest = w.crest, runup = w.runup, edge = w.edge, beat = time / PERIOD;
    float age = fract(u - .64);                     // since the last wave stood highest
    float film = d - edge;
    float wet = smoothstep(-runup - 3., -runup + 4., d) * (1. - .45 * smoothstep(.15, 1., age));

    // Beach: what the sea has made of the land behind it.
    vec4 grain = texture(grit, place / 128.);
#if LEVEL > 0
    float fine = texture(noise, place.yx / 61. + .21).a;
#else
    float fine = near.a;
#endif
    vec3 sandy = vec3(.90, .79, .56) * (.88 + .24 * mix(near.a, fine, .6)) + vec3(.03, .025, .01) * (broad.g - .5);
    vec3 tone = mix(vec3(.50, .48, .45), vec3(.80, .74, .63), grain.b);
    vec3 stony = tone * (.46 + .74 * grain.g);
    stony = mix(stony, sandy * .86, .55 * smoothstep(.48, .66, near.r + .25 * (fine - .5)));
    // Rock: slabs and ledges stand out of gravel and earth. Further up only
    // the highest are left, single stones between the grass.
    vec4 ledge = texture(grit, place / 176. + .13);
    float up = -d / (10. + 30. * smoothstep(.25, .8, broad.r * .6 + near.g * .4));
    float bare = .30 + .24 * (near.b - .3) + .22 * (broad.g - .5) + .62 * smoothstep(.25, 1.25, up);
    float slab = smoothstep(bare - .02, bare + .07, ledge.a);
    vec3 cliff = mix(vec3(.17, .20, .25), vec3(.47, .51, .55), smoothstep(.05, .55, ledge.r));
    cliff = mix(cliff, vec3(.80, .77, .66), smoothstep(.52, .95, ledge.r));
    vec3 rubble = mix(stony * vec3(.66, .67, .68), vec3(.40, .37, .20) * (.75 + .5 * fine), smoothstep(.1, .8, up + .5 * (near.a - .5)));
    rubble *= mix(1., .5, smoothstep(bare - .14, bare, ledge.a));
    vec3 craggy = mix(rubble, cliff, slab);
    vec3 soil = mix(vec3(.50, .40, .24), vec3(.34, .26, .16), smoothstep(-7., 0., d));
    vec3 beach = sandy * sand + stony * pebble + craggy * rock + soil * grass;
    float width = sand * 31. + pebble * 21. + grass * 2.5;
    float shore = smoothstep(-width - 9., -width + 5., d + (near.a - .5) * 9. + (near.b - .3) * 5.);
    // Earth and gravel end in tufts of the meadow, the slabs reach beyond.
    float tuft = texture(noise, place / vec2(37., 71.)).a;
    float stand = max(slab * (1. - smoothstep(1.15, 1.5, up)), 1. - smoothstep(-.28, .30, up - .55 - .9 * (tuft - .5) - .5 * (near.a - .5)));
    shore = mix(shore, stand, rock);
    beach = mix(beach, beach * vec3(.76, .72, .66), wet * (1. - .6 * grass));
#if LEVEL > 1
    beach += vec3(.10, .12, .13) * wet * smoothstep(.5, .2, age) * sand;
#endif

    // The swell runs in one direction, and turns towards the shore near it.
    float bank = 1. - smoothstep(46., 168., d);
    float wander = (near.r - .5) * .10 + (broad.g - .5) * .55;
    float open = cos(TURN * (dot(place, vec2(.80, .60)) / LENGTH - beat + wander));
#if LEVEL > 0
    open = .72 * open + .34 * cos(TURN * (dot(place, vec2(.97, -.24)) / 163. - beat * .84 - wander * .7));
#endif
    float inward = cos(TURN * (u + d / LENGTH - .5));
    float groups = smoothstep(.30, .74, broad.g * .4 + broad.r * .7 + .1 * sin(time * .11));
    float swell = mix(open * (.35 + .75 * groups), inward * smoothstep(-4., 46., d) * force, bank);
    float ridge = max(0., swell);
    ridge *= ridge;

    float rim = min(min(place.x, place.y), min(extent.x - place.x, extent.y - place.y));
    float haze = 1. - smoothstep(0., 230., rim + (broad.r - .5) * 110.);
    float deep = smoothstep(60., 210., d + (broad.g - .5) * 90.);
    vec3 shallow = mix(vec3(.36, .76, .71), vec3(.28, .58, .58), rock * .7 + pebble * .3);
    vec3 body = mix(shallow, vec3(.10, .52, .60), smoothstep(8., 74., d + (near.g - .5) * 26.));
    body = mix(body, vec3(.045, .315, .465), deep);
    // The bed shines through while the water is shallow.
    vec3 bed = (sandy * (sand + grass * .5) + stony * pebble + craggy * (rock + grass * .5)) * vec3(.74, .86, .82);
    body = mix(bed, body, .16 + .84 * smoothstep(0., 34., film));
    vec2 drift = vec2(time * 3.2, time * 2.1);
#if LEVEL > 0
    float ripple = texture(noise, (place - drift) / vec2(97., 61.)).g - texture(noise, (place + drift.yx) / vec2(71., 52.)).r;
#else
    float ripple = texture(noise, (place - drift) / vec2(97., 61.)).g - .5;
#endif
    float calm = 1. - .65 * haze;
    body *= 1. + calm * smoothstep(0., 30., film) * (.17 * swell + .15 * ripple);
    body += vec3(.10, .17, .18) * ridge * calm * smoothstep(20., 70., d) * (.55 + ripple);
#if LEVEL > 1
    // Light nets on the bed, and sun on the crests.
    float net = texture(noise, (place + drift * .8 + ripple * 9.) / 88.).b * texture(noise, (place - drift * .7) / 117.).b;
    body += vec3(.22, .30, .24) * net * smoothstep(2., 18., film) * (1. - smoothstep(34., 96., d));
    float spark = texture(noise, (place - drift * 1.7) / 43.).a * texture(noise, (place + drift * 1.3) / 57.).a;
    body += vec3(.85, .9, .8) * smoothstep(.50, .62, spark) * smoothstep(.35, 1., swell) * smoothstep(60., 120., d) * calm * .35;
#endif

    // Foam: a few white horses, the breaking wave, and the net it leaves behind.
#if LEVEL > 0
    float threads = max(texture(noise, (place + vec2(ripple * 7., -ripple * 5.)) / 74.).b, .8 * texture(noise, place.yx / 47. + beat * .05).b);
#else
    float threads = texture(noise, place / 74.).b;
#endif
    float horse = smoothstep(.80, 1., swell) * smoothstep(.62, .76, near.r * .8 + broad.g * .25) * smoothstep(90., 150., d);
    float foam = horse * calm * (.35 + .65 * threads) * .75;
    float ahead = d - crest;
    float breaking = smoothstep(56., 20., crest) * step(q, .56) * force * (.45 + .55 * smoothstep(.34, .58, near.g));
    float tail = 6. + 20. * smoothstep(50., 0., crest);
    foam += breaking * smoothstep(-3.5, 0., ahead) * (1. - smoothstep(1., 7., ahead));
    foam += breaking * smoothstep(-1., 3., ahead) * (1. - smoothstep(4., tail + 8., ahead)) * smoothstep(.25, .75, threads);
    float washed = smoothstep(.44, .55, q) * (1. - smoothstep(.62, .86, q));
    foam += washed * smoothstep(-1.5, .5, film) * (1. - smoothstep(1.5, 5., film)) * (1. - .6 * grass);
    foam += washed * smoothstep(0., 4., film) * (1. - smoothstep(20., 44., d)) * smoothstep(.30, .80, threads) * .8;
    // A thin lace always rests where water and beach meet.
    foam += .38 * smoothstep(-1., 1., film) * (1. - smoothstep(1.5, 4.5, film)) * smoothstep(.15, .6, threads);

    float water = smoothstep(-1.4, 1.4, film);
    float ground = shore;
    float burst = smoothstep(.44, .52, q) * (1. - smoothstep(.56, .74, q)) * force * rock;
    float spray = burst * smoothstep(-16., -2., d) * (1. - smoothstep(4., 26., d)) * smoothstep(.42, .72, near.a * .6 + threads * .55);

    // A dark foot under a low grassy edge.
    beach = mix(beach, beach * .62, grass * smoothstep(-5., -.5, d) * (1. - smoothstep(-.5, 2., d)));
    float residue = (1. - smoothstep(0., .6, age)) * smoothstep(3.2, .6, abs(d + runup)) * (sand + pebble) * smoothstep(.1, .5, threads);
    vec3 land = mix(beach, vec3(.95, .97, .94), residue * .7);

    body = mix(body, vec3(.47, .64, .69), haze * haze * .42);
    foam = clamp(foam, 0., 1.);
    vec3 sea = mix(body, mix(vec3(.80, .91, .90), vec3(.98, 1., .98), foam), foam * .93);
    // A river runs out without a beach across its mouth.
    float mouth = smoothstep(.12, .6, w.coast.w);
    ground *= 1. - mouth;
    water *= mix(1., smoothstep(-6., 42., w.coast.x), mouth);
    float cover = max(ground, water);
    vec3 result = mix(land, sea, water);
    result = mix(result, vec3(.97, 1., .99), spray * .85 * (1. - mouth));
    cover = max(cover, spray * (1. - mouth));
    color = vec4(result * cover, cover);
}`;

// The grey rocks of the valley, standing in the surf. Their foot lies in the
// water: the waterline runs around it and rises with each wave.
export const rockVertex = wave + `
layout(location=0) in vec4 rock;   // middle and foot, width, height
layout(location=1) in float kind;  // picture, and mirrored from 4 on
uniform vec4 camera;
uniform vec2 origin;
uniform vec2 resolution;
out vec2 at;            // -1 to 1 across, 0 at the foot to 1 at the top
out vec2 place;
flat out vec4 body;     // width, height, depth of the water, strength of the wave
flat out float picture;
void main() {
    at = vec2(float(gl_VertexID & 1) * 2.8 - 1.4, mix(-.45, 1.04, float(gl_VertexID >> 1)));
    place = rock.xy + vec2(at.x * .5 * rock.z, -at.y * rock.w);
    Wave w = waveAt(rock.xy, textureLod(noise, rock.xy / 230., 0.), slowly(rock.xy));
    // How long ago the crest passed here, in waves.
    float since = fract(w.u - .5 + w.d / LENGTH + .06) - .06;
    float passing = smoothstep(-.05, .02, since) * (1. - smoothstep(.06, .34, since));
    body = vec4(rock.zw, w.d - w.edge, passing * w.force);
    picture = kind;
    vec2 screen = ((place - origin) * camera.z + camera.xy) / resolution;
    gl_Position = vec4(screen.x * 2. - 1., 1. - screen.y * 2., 0., 1.);
}`;

export const rockFragment = `
in vec2 at;
in vec2 place;
flat in vec4 body;
flat in float picture;
out vec4 color;
uniform sampler2D noise;
uniform sampler2D art;
void main() {
    float side = picture < 4. ? at.x : -at.x, sheet = mod(picture, 4.);
    vec4 stone = texture(art, vec2((sheet + .5 + clamp(side, -1., 1.) * .48) / 4., .98 - clamp(at.y, 0., 1.) * .96));
    if (abs(at.x) > 1. || at.y < 0. || at.y > 1.) stone = vec4(0.);
    vec4 fine = texture(noise, place / 74.);
    float size = body.x, water = smoothstep(-1., 5., body.z);
    // In map units above the waterline, which bends around the front.
    float bend = sqrt(max(0., 1. - min(1., at.x * at.x * .92)));
    float line = size * (.24 - .15 * bend) + body.w * size * .05 + (fine.r - .5) * size * .08;
    float above = at.y * body.y - line * water;
    vec3 wetness = mix(vec3(.50, .60, .62), vec3(1.), smoothstep(0., size * .16, above - size * .02));
    vec3 tone = stone.rgb * mix(vec3(1.), wetness, water);
    // Below the line the foot goes down into the water.
    float sunk = (1. - smoothstep(-1.2, .8, above)) * water;
    float shine = 1. - smoothstep(0., size * .26, -above);
    vec3 below = mix(tone, vec3(.08, .36, .42) * stone.a, .55);
    vec4 result = mix(vec4(tone, stone.a), vec4(below, stone.a) * .55 * shine, sunk);
    // Its shadow on the beach, or the darker water at its foot.
    vec2 round = vec2(at.x - .10, (at.y * body.y - size * .06) / (size * .30));
    float shade = (1. - smoothstep(.55, 1.15, length(round))) * .34;
    result += vec4(vec3(.02, .10, .13) * shade, shade) * (1. - result.a);
    // Foam washes around the front while a wave goes by, then falls apart.
    float reach = abs(above + size * .01) / (1.4 + size * .07 * (.4 + body.w));
    float around = (1. - smoothstep(.35, 1.25, reach)) * (1. - smoothstep(.86, 1.08, abs(at.x))) * smoothstep(-.42, -.25, at.y) * (1. - smoothstep(.42, .55, at.y));
    float foam = around * water * body.w * smoothstep(.18, .62, fine.b + .55 * body.w * (1. - reach * .6));
    color = mix(result, vec4(.94, .98, .97, 1.), clamp(foam, 0., 1.) * .92);
}`;
