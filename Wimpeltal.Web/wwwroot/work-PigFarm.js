import { workArm } from "./work-arm.js";

// Right bay of buildings-trades.webp, cell 1. The rear row of pigs starts
// at y=128 in this crop. Keep the trough and its shadow under the eaves.
const woodPores = new Path2D("M258 112 L266 113 M273 115 L278 115 M295 111 L302 111 M312 116 L319 115");
const brassJoint = new Path2D("M314 76 L316.5 79 L315 82");
const twilight = new Path2D("M263 97 H314 M271 98 H290");
const basin = new Path2D("M259 95 H327 L334 106 H252 Z");

// Move the front corner posts inward and up, tapering the side rails into
// the curve. The roof, rear wall, gate and all neighbouring cells stay put.
export function roundPaddock(ctx, [left, top, right, bottom]) {
    const w = right - left, h = bottom - top;
    // One read and one write. Hundreds of one-pixel drawImage calls from
    // a 1254² source can repeatedly copy the entire backing store on mobile.
    const src = ctx.getImageData(left, top, w, h).data;
    const result = ctx.createImageData(w,h);
    const dst = result.data;
    dst.set(src.subarray(0,135*w*4));
    for (let x = 0; x < w; x++) {
        const edge = Math.min(x, w - 1 - x);
        const lift = 48 * Math.min(1, Math.max(0, (157 - edge) / 119)) ** 2;
        const stretch = (h - 135) / (h - 135 - lift);
        for (let y = 135; y < h - lift; y++) {
            const sy = Math.min(h-1, 134.5 + (y-134.5)*stretch);
            const inset = 38 * Math.min(1, Math.max(0, (sy - 149) / 117)) ** 2;
            const sx = (x+.5-inset)*w/(w-2*inset)-.5;
            if (sx < 0 || sx > w-1) continue;
            const u = Math.floor(sx), v = Math.floor(sy);
            const dx = sx-u, dy = sy-v;
            const a = 4*(v*w+u), b = u+1<w ? a+4 : a;
            const step = v+1<h ? 4*w : 0;
            for (let c=0;c<4;c++)
                dst[4*(y*w+x)+c] = (1-dy)*((1-dx)*src[a+c]+dx*src[b+c]) +
                    dy*((1-dx)*src[a+step+c]+dx*src[b+step+c]);
        }
    }
    ctx.putImageData(result,left,top);
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 450, h / 329);
    ctx.lineJoin = ctx.lineCap = "round";
    function paint(d, fill, stroke = "#452513", width = 2.5) {
        const path = new Path2D(d);
        if (fill) {
            ctx.fillStyle = fill;
            ctx.fill(path);
        }
        ctx.strokeStyle = stroke;
        ctx.lineWidth = width;
        ctx.stroke(path);
    }

    ctx.fillStyle = "#39180480";
    ctx.beginPath();
    ctx.ellipse(295, 117, 46, 6, 0, 0, 2 * Math.PI);
    ctx.fill();
    paint("M249 107 L258 92 H329 L337 107 L334 118 H253 Z", "#915124");
    paint("M249 107 L258 92 H329 L337 107 Z", "#e7aa56");
    paint("M252 109 H334 M266 112 H296 M306 114 H323", null, "#d6893d", 1.8);
    ctx.strokeStyle = "#59351e";
    ctx.lineWidth = 1.25;
    ctx.stroke(woodPores);
    for (const x of [261, 322]) {
        ctx.fillStyle = "#47352b";
        ctx.fillRect(x, 108, 5, 11);
        ctx.fillStyle = "#bcad8b";
        ctx.fillRect(x, 109, 2, 8);
        ctx.fillStyle = "#e7cd9d";
        ctx.fillRect(x + 1.5, 110, 1.7, 1.7);
        ctx.fillRect(x + 1.5, 115, 1.7, 1.7);
    }
    const water = ctx.createLinearGradient(0, 95, 0, 106);
    water.addColorStop(0, "#293736");
    water.addColorStop(.5, "#357c84");
    water.addColorStop(1, "#89ccd1");
    ctx.fillStyle = water;
    ctx.fill(basin);
    ctx.strokeStyle = "#b8e4de9e";
    ctx.lineWidth = 1.05;
    ctx.stroke(twilight);

    // A short spout embedded in the masonry. Time the ripples to the
    // accelerating fall of a single drop, a double drip or a brief trickle.
    paint("M317 72 L324 77 L315 84 H299 V77 Z", "#945022");
    paint("M301 78 L317 73 L321 76", null, "#deb56a", 2);
    paint("M299 80 H311 V84 H299 Z", "#201a16", "#673513", 1.5);
    ctx.strokeStyle = "#edbd6c";
    ctx.lineWidth = 1.1;
    ctx.stroke(brassJoint);
    const count = [1, 2, 5][v];
    for (let i = 0; i < count; i++) {
        const age = t - i * (v === 1 ? .28 : .085);
        if (age < 0 || age > .62) continue;
        const x = 304 - i * .9;
        if (age < .2) {
            const p = age / .2;
            ctx.fillStyle = "#b7eff5";
            ctx.beginPath();
            ctx.ellipse(304 + (x - 304) * p, 85 + 16 * p * p, 2, 2.4 + 2 * p, 0, 0, 2 * Math.PI);
            ctx.fill();
        } else {
            const p = (age - .2) / .42;
            ctx.save();
            ctx.clip(basin);
            ctx.strokeStyle = `rgba(222,255,250,${1 - p})`;
            ctx.lineWidth = 2.4 - p;
            ctx.beginPath();
            ctx.ellipse(x, 101, 2 + 27 * p, 1 + 6 * p, 0, 0, 2 * Math.PI);
            ctx.stroke();
            ctx.restore();
        }
    }
    ctx.restore();
}

// Shared worker overlay, in the same 26 × 23 coordinates as the standing
// figure. The hand turns the pail at the near end of its iron hoop.
export function Feeding(ctx, t, variant) {
    const phase = Math.round(t * 8);
    const lift = [0, .15, .58, .94, 1, .76, .25, 0][phase];
    const tilt = [0, -.12, .22, 1.03, 1.84, 1.57, .5, 0][phase];
    const reach = variant - 1;
    const x = 15.6 + (1.9 + reach * .45) * lift;
    const y = 13.3 - (2.4 + reach * .5) * lift;
    function paint(d, fill, stroke = "#492719", width = .4) {
        const path = new Path2D(d);
        if (fill) {
            ctx.fillStyle = fill;
            ctx.fill(path);
        }
        ctx.lineWidth = width;
        ctx.strokeStyle = stroke;
        ctx.stroke(path);
    }
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(tilt);
    ctx.translate(1.7, .6);
    paint("M-2.4 -1.5 L-1.9 2 Q0 3 1.9 2 L2.4 -1.5Z", "#bb652d");
    paint("M-.8 -1 L-.6 2 M1 -1 L.8 2", null, "#713515", .27);
    paint("M-1.8 -1 L-1.5 1 M-.3 -1 V1", null, "#f9bc68", .45);
    paint("M-2 1 Q0 1.8 2 1 L1.9 1.7 Q0 2.5 -1.9 1.7Z", "#91a4ac", "#473327", .28);
    paint("M-2.5 -1.5 C-2.5 -2.7 2.5 -2.7 2.5 -1.5 C2.5 -.3 -2.5 -.3 -2.5 -1.5Z",
        phase < 5 ? "#ffce57" : "#573520", "#3b2116", .55);
    paint("M-2.3 -1.2 Q0 -.2 2.3 -1.2", null, "#ffde9c", .37);
    ctx.restore();

    workArm(ctx, phase >= 2 && phase <= 5 ? 1 : 0, x, y);

    // Stagger release across the lip, then let the grains bounce and settle.
    if (phase < 3) return;
    for (let i = 0; i < 12; i++) {
        const release = i * .14;
        const age = phase - 3 - release;
        if (age < 0) continue;
        const p = Math.min(1, age / 2.2);
        const end = 20.5 + (i * 7 % 12) * .35 + reach * .5;
        const ground = 17.8 + (i * 5 % 7) * .36;
        // Transform the right lip at release, then let gravity take over.
        const at = Math.min(1, release);
        const a = 1.03 + .81 * at;
        const height = .94 + .06 * at;
        const lipX = 15.6 + (1.9 + reach * .45) * height + 3.95*Math.cos(a) + .9*Math.sin(a);
        const lipY = 13.3 - (2.4 + reach * .5) * height + 3.95*Math.sin(a) - .9*Math.cos(a);
        const gx = lipX + (end - lipX) * p + 1.2 * Math.sin(p * Math.PI);
        const gy = lipY + (ground - lipY) * p * p - .7 * Math.sin(p * Math.PI)
            - (age > 2.2 ? .55 * Math.sin(Math.min(1, age - 2.2) * Math.PI) : 0);
        ctx.beginPath();
        ctx.ellipse(gx, gy, .54, .33, i + p, 0, 2 * Math.PI);
        ctx.lineWidth = .23;
        ctx.strokeStyle = "#763608";
        ctx.stroke();
        ctx.fillStyle = i % 2 ? "#ffdf59" : "#fff2a1";
        ctx.fill();
    }
}
