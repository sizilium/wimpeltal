// Small swallows, painted once at four texels per world pixel. The outer
// feathers trail the wrist and the two wings foreshorten in opposite phases.
const cell = 24, density = 4, pitches = 7, poses = 9;
const atlas = Symbol("swallows");

function paintSwallow(ctx, lift) {
    const ink = "#182036";
    function shape(path, fill, stroke = false) {
        const p = new Path2D(path);
        ctx.fillStyle = fill;
        ctx.fill(p);
        if (stroke) ctx.stroke(p);
    }
    function wing(side) {
        ctx.save();
        ctx.scale(1, side);
        const span = 7.1 - side * lift * 5 - lift * lift * 2.6;
        const wrist = 4.5 - side * lift * 2.5;
        const tip = -4 - lift * lift * 1.8;
        shape(`M-2 .4 Q-1 ${wrist} ${tip} ${span} Q1 ${span} 2.1 ${wrist} Q3 1 1 .2Z`,
            side > 0 && lift > .5 ? "#7894ab" : "#344d70", true);
        shape(`M.4 1 Q1 ${wrist} ${tip + 1} ${span * .94} Q3 ${wrist} 1.9 1Z`, "#7396b5");
        ctx.restore();
    }
    ctx.lineWidth = .58;
    ctx.lineJoin = "round";
    ctx.strokeStyle = ink;
    wing(-1);
    shape("M-2 -.9 L-8 -2.6 L-5 0 L-8 2.5 L-2 .9Z", "#263558", true);
    shape("M-5 0 Q-2 -2 1 -1.6 Q4 -3 4.6 -.7 L6 -.25 L4.4 .2 Q2 3 -5 0Z", "#365687", true);
    shape("M-3 .2 Q0 2 3 -.3 L4 0 Q2 2.7 -3 .2Z", "#fff1ca");
    shape("M2.5 -.4 Q3.7 -1 4.4 -.1 L3 1Z", "#ef8a44");
    shape("M2.7 -1.1 Q3 -2 3.8 -1.1 Q3 -.2 2.7 -1.1", ink);
    wing(1);
}

function uploadAtlas(texture) {
    const sheet = document.createElement("canvas");
    const size = cell * density;
    sheet.width = pitches * size;
    sheet.height = (poses + 1) * size;
    const ctx = sheet.getContext("2d");
    for (let i = 0; i < pitches; ++i) {
        for (let j = 0; j < poses; ++j) {
            ctx.setTransform(density, 0, 0, density, (i + .5) * size, (j + .5) * size);
            ctx.rotate((i - 3) * .12);
            paintSwallow(ctx, (j - 4) / 4);
        }
    }
    ctx.setTransform(density, 0, 0, density, size / 2, (poses + .5) * size);
    ctx.scale(1, .42);
    const shade = ctx.createRadialGradient(0, 0, 0, 0, 0, 8);
    shade.addColorStop(0, "#18252562");
    shade.addColorStop(1, "#18252500");
    ctx.fillStyle = shade;
    ctx.fillRect(-8, -8, 16, 16);
    texture(atlas, sheet.width, sheet.height, density, ctx.getImageData(0, 0, sheet.width, sheet.height).data);
}

// A pass starts outside the current view. From then on both the route and
// wingbeats depend only on simulation time, even while the camera moves.
export function createBirds(texture, draw) {
    const batch = new Float32Array(8 * 2 * 16);
    let ready = false, flight, next, singles;
    return function drawBirds(time, reset, cx, cy, zoom, width, height, worldWidth, worldHeight) {
        if (reset || next == null) {
            flight = null;
            next = time + 2;
            singles = 4 + Math.floor(Math.random() * 4);
        }
        if (!flight && time >= next) {
            if (!ready) {
                uploadAtlas(texture);
                ready = true;
            }
            const flock = singles-- === 0;
            if (flock) singles = 7 + Math.floor(Math.random() * 5);
            const count = flock ? 5 + Math.floor(Math.random() * 4) : 1;
            const dir = Math.random() < .5 ? -1 : 1;
            const start = width / (2 * zoom) + 54;
            const slope = (Math.random() - .5) * .46;
            flight = {
                time, dir, slope, speed: 93 + Math.random() * 32,
                x: cx - dir * start, y: cy + (Math.random() - .6) * height * .37 / zoom - slope * start,
                birds: Array.from({length:count}, (_, i) => ({
                    lag: Math.ceil(i / 2) * 28 + Math.random() * 10,
                    side: Math.ceil(i / 2) * (i % 2 ? -21 : 21) + Math.random() * 7,
                    phase: Math.random() * Math.PI * 2, size: .84 + Math.random() * .24
                }))
            };
            next = time + 18 + Math.random() * 14;
        }
        if (!flight) return;
        const age = time - flight.time;
        const {dir, slope, speed} = flight;
        let count = 0;
        function sprite(x, y, size, pitch, pose, depth) {
            if (x < -size || y < -size || x > width + size || y > height + size) return;
            batch.set([x - size / 2, y - size / 2, size, size,
                (pitch + (dir < 0 ? 1 : 0)) * cell, pose * cell, 0, 0,
                dir * cell, cell, depth, 0, 1, 1, 1, 1], count++ * 16);
        }
        for (const bird of flight.birds) {
            const d = age * speed - bird.lag;
            const phase = age * 1.6 + bird.phase;
            const arc = d / 115;
            const dy = flight.y - cy + d * slope + bird.side + 17 * Math.sin(arc) + 4 * Math.sin(phase);
            // Vertical seams on the staggered map displace X by half a
            // tile (16 pixels) for every row (20 pixels) crossed.
            const wraps = Math.round(dy / worldHeight);
            const dx = flight.x - cx + d * dir + wraps * worldHeight * 16 / 20;
            const x = width / 2 + (dx - Math.round(dx / worldWidth) * worldWidth) * zoom;
            const y = height / 2 + (dy - wraps * worldHeight) * zoom;
            const pitch = 3 + Math.round((slope + .148 * Math.cos(arc) + .06 * Math.cos(phase)) / .12);
            const flap = Math.min(1, Math.max(0, 1.5 * Math.cos(phase) + .55));
            const beat = Math.sin(age * 28 / bird.size + bird.phase) * flap;
            // Scale the silhouette and its shadow together, independently of wingbeat timing.
            const size = cell * .64 * bird.size * zoom;
            sprite(x + 23 * zoom, y + (65 + 5 * Math.cos(phase)) * zoom, size, 0, poses, .039);
            sprite(x, y + beat * .42 * zoom, size, Math.max(0, Math.min(6, pitch)), 4 + Math.round(4 * beat), .95);
        }
        if (count) draw(atlas, count, height, batch.subarray(0, count * 16));
        else if (age > 14) flight = null;
    };
}
