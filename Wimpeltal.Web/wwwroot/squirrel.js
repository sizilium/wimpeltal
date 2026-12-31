// A tiny red squirrel. Paint a single high-density strip on its first visit.
const id = Symbol("forest squirrel"), cell = 16, density = 5, poses = 22;

function atlas(texture) {
    const canvas = document.createElement("canvas"), size = cell * density;
    canvas.width = size * (poses + 1);
    canvas.height = size;
    const g = canvas.getContext("2d");
    function shape(path, fill, outline = true) {
        const p = new Path2D(path);
        g.fillStyle = fill;
        g.fill(p);
        if (outline) {
            g.strokeStyle = "#56291c";
            g.lineWidth = .3;
            g.lineJoin = "round";
            g.stroke(p);
        }
    }
    for (let i = 0; i < poses; i++) {
        g.setTransform(density, 0, 0, density, (i + .5) * size, 11 * density);
        const rest = i >= 12, eating = i >= 16;
        const bite = eating ? (i - 16) / 5 : 0;
        const angle = eating ? .65 + bite * .8 : (i % 12) * Math.PI / 6;
        const reach = rest ? 0 : -Math.cos(angle);
        const sniff = eating ? 1 - .22 * bite : rest ? (i - 12) / 3 : 0;
        const stretch = rest ? .85 : 1 + .14 * reach;
        g.save();
        g.translate(-1.15, -2);
        g.scale(.9, .94);
        g.rotate(.13 * Math.sin(angle) + .24 * reach + .22 * sniff);
        const fur = g.createLinearGradient(-5, -4, -3, 0);
        fur.addColorStop(0, "#ffb759");
        fur.addColorStop(.45, "#c75a23");
        fur.addColorStop(1, "#812e1c");
        shape("M0 1 Q-3 1 -4 -1 L-4.8 -1 L-4.4 -1.5 Q-7 -4 -4.6 -5.7 Q-3 -6.7 -1.5 -5.1 L-2 -5 Q-.9 -4 -1.6 -3.3 Q-3.5 -4 -2 -2.2 L-1.4 -2.3 Q-1 -.7 0 -.6Z", fur);
        shape("M-5 -3 Q-5.8 -6 -2.7 -5.5 Q-4.6 -5.1 -5 -3", "#ffdb89", false);
        g.restore();
        g.scale(stretch, 1);
        // The hind feet collect under the belly before pushing off.
        for (const back of [true, false]) {
            if (!back) {
                g.save();
                g.rotate(-sniff * .48);
                shape("M-2.5 -1 Q-3.1 -3.9 .5 -3.5 L2 -3.1 Q1 -5 2.4 -4.5 L2.25 -6 Q3.5 -5.8 3.5 -4.6 Q4.6 -4.5 5.15 -3.3 Q4.6 -2.1 3 -2.15 Q2 -.3 -1.5 -.65Z", fur);
                shape("M-.9 -1.3 Q1 -1.7 2.7 -2.9 L4.9 -3.1 Q4.4 -2.2 3 -2.15 Q1.5 -.5 -.9 -1.3", "#ffdda4", false);
                shape("M3.1 -4.8 L2.53 -5.6 L2.63 -4.6Z", "#ffa770", false);
                shape("M3.5 -3.8 a.43 .51 0 1 0 .86 0 a.43 .51 0 1 0 -.86 0 M4.75 -3.42h.49v.32h-.49Z", "#271817", false);
                g.fillStyle = "#fff7d5";
                g.fillRect(3.69, -4.12, .28, .26);
                g.restore();
            }
            const stride = reach + (back ? -.21 : .21) * Math.sin(angle);
            for (const side of [-1, 1]) {
                if (eating && side > 0) {
                    // Keep the forepaws on the nut as the nose dips to it.
                    g.save();
                    g.translate(1.45, -3.08 + .14 * bite);
                    if (back) {
                        shape("M0 0 Q.9 .7 1.56 -.22 L1.4 -.66 L0 -.52Z", "#813315");
                        g.translate(1.35, -.42 + .13 * bite);
                        shape("M-.89 0 Q-.92 -1 .15 -1 Q1 -1 .97 -.1 Q1 .68 .05 .95 Q-.83 .58 -.89 0Z", "#e3a04b");
                        shape("M-.96 -.23 Q-.6 -1.74 .89 -.6 Q.27 -.04 -.96 -.23Z", "#854020");
                    } else {
                        shape("M-.45 -.26 Q-.02 .95 1.49 .25 Q1.9 -.24 1.16 -.42 L.36 -.2Z", "#ed8836");
                        shape("M.26 .18 L1 -.18 L1.13 .08Z", "#ffd787", false);
                    }
                    g.restore();
                    continue;
                }
                g.save();
                g.translate(side * 1.52, -1.72 - (side > 0 ? 1.45 * sniff : 0));
                g.rotate(-side * stride * 1.06 - (side > 0 ? .23 + .66 * sniff : 0));
                shape(side < 0 ? "M-.87 -.52 Q1 -1.2 .41 1.18 Q1.4 1.38 1 1.7 H-.25 Q-1.45 .36 -.87 -.52Z" :
                    "M-.42 0 H.38 L.34 1.27 Q1.1 1.44 .7 1.68 H-.25Z", back ? "#79331c" : "#db702a");
                g.restore();
            }
        }
    }
    g.setTransform(density, 0, 0, density * .32, (poses + .5) * size, 11 * density);
    const shade = g.createRadialGradient(0, 0, 0, 0, 0, 5);
    shade.addColorStop(0, "#261a117c");
    shade.addColorStop(1, "#24151000");
    g.fillStyle = shade;
    g.fillRect(-5, -5, 10, 10);
    texture(id, canvas.width, canvas.height, density, g.getImageData(0, 0, canvas.width, canvas.height).data);
}

export function createSquirrel(texture, draw) {
    const batch = new Float32Array(32);
    let ready = false;
    return (age, x, y, zoom, facing, depth, height, nibble = false) => {
        if (!ready) { atlas(texture); ready = true; }
        const alpha = Math.max(0, Math.min(1, age / .21, (2.4 - age) / .21));
        const phase = age < .9 ? age / .3 : (age - 1.5) / .3;
        const rest = age >= .9 && age < 1.5;
        const t = (age - .9) / .6;
        let frame = Math.round(12 * phase) % 12;
        if (rest) {
            if (nibble && t >= .18 && t <= .82)
                frame = 16 + Math.round(5 * Math.sin((t - .18) / .64 * Math.PI * 4) ** 2);
            else
                frame = 12 + Math.round(3 * Math.sin(Math.PI * (nibble ? Math.min(t, 1 - t) / .36 : t)));
        }
        const lift = rest ? 0 : 1.9 * Math.sin(phase * Math.PI) ** 2;
        // With the tail, a squirrel spans roughly half a walker's height.
        // Scale around the feet so the paws and contact shadow stay together.
        const scale = zoom * .64;
        const size = cell * scale;
        for (let i = 0; i < 2; i++) {
            const column = i ? frame : poses;
            batch.set([x - size / 2, y - (11 + i * lift) * scale, size, size,
                (column + (facing < 0 ? 1 : 0)) * cell, 0, 0, 0, facing * cell, cell,
                i ? depth : .039, 0, 1, 1, 1, alpha], i * 16);
        }
        draw(id, 2, height, batch);
    };
}
