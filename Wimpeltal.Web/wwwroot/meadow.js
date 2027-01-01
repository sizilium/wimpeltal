// A broader, independent colour field breaks up the repeating fine grass.
// Four map units per texel, 32 × 32 tiles per repeat, including the half-row
// shift of the smallest world. Bake the octaves once, even on phones.
export function meadowTints() {
    const width = 256, height = 160;
    const pixels = new Uint8Array(width * height * 4);
    let seed = 472995;
    const smooth = t => t*t*(3-2*t);
    const mix = (a,b,t) => a + (b-a)*t;
    function noise(cols, rows) {
        const field = Float32Array.from({length: cols*rows}, () => {
            seed = (Math.imul(1664525, seed) + 1013904223) >>> 0;
            return seed / 2147483648 - 1;
        });
        return (u,v) => {
            const x = u*cols, y = v*rows;
            const i = Math.floor(x), j = Math.floor(y);
            const x0 = (i+cols)%cols, x1 = (x0+1)%cols;
            const y0 = ((j+rows)%rows)*cols, y1 = (y0+cols)%field.length;
            const t = smooth(x-i);
            return mix(mix(field[y0+x0],field[y0+x1],t),
                mix(field[y1+x0],field[y1+x1],t),smooth(y-j));
        };
    }
    const moisture = noise(9,8), swath = noise(25,19), speckle = noise(72,59), border = noise(47,37);
    for (let y=0; y<height; ++y)
    for (let x=0; x<width; ++x) {
        const u=x/width, v=y/height;
        const fine = speckle(u,v);
        const mid = swath(u + .005*fine, v);
        const value = moisture(u+.027*mid, v-.021*mid) + .45*mid + .16*fine;
        // Warm oat grass, fresh shoots and cooler sage. Apply a tint to
        // the existing blades, preserving light and relief on every slope.
        const warm = smooth(Math.min(1, Math.max(0, .22+value*.92)));
        const cool = smooth(Math.min(1, Math.max(0, -.03-value*1.1)));
        const index = 4*(y*width+x);
        pixels[index] = 126 + 72*warm - 26*cool;
        pixels[index+1] = 127 + 11*warm - 9*cool;
        pixels[index+2] = 128 + 18*warm + 60*cool;
        // Where two surfaces meet, this bends the line between them.
        pixels[index+3] = 128 + 84*border(u,v) + 40*fine;
    }
    return {width, height, pixels};
}

// One continuous 16 × 16 tile field. The period divides the smallest world
// and its half-row shift, so flowers remain anchored across wrapped edges.
export function createMeadow(scale = 4) {
    const w = 512, h = 320;
    const canvas = document.createElement("canvas");
    canvas.width = w * scale;
    canvas.height = h * scale;
    const c = canvas.getContext("2d", { alpha: false });
    c.scale(scale, scale);
    let seed = 123847;
    const random = () => ((seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296);
    const pick = a => a[Math.floor(random() * a.length)];

    // Layer soft warm and cool patches at several sizes. Duplicate the
    // outermost samples for bilinear filtering across the texture boundary.
    c.fillStyle = "#649641";
    c.fillRect(0, 0, w, h);
    for (const [step, opacity] of [[32,.29],[8,.24],[2,.17],[1,.12]]) {
        const patch = document.createElement("canvas");
        const cols = w / step, rows = h / step;
        patch.width = cols + 2;
        patch.height = rows + 2;
        const brush = patch.getContext("2d");
        for (let j = 0; j < rows; j++)
            for (let i = 0; i < cols; i++) {
                brush.fillStyle = pick(["#36754d","#548737","#71964a","#96ad4f","#d6c473"]);
                brush.fillRect(i + 1, j + 1, 1, 1);
            }
        brush.drawImage(patch, cols,1,1,rows, 0,1,1,rows);
        brush.drawImage(patch, 1,1,1,rows, cols+1,1,1,rows);
        brush.drawImage(patch, 0,rows,cols+2,1, 0,0,cols+2,1);
        brush.drawImage(patch, 0,1,cols+2,1, 0,rows+1,cols+2,1);
        c.globalAlpha = opacity;
        c.drawImage(patch, -step,-step,w+2*step,h+2*step);
    }
    c.globalAlpha = 1;
    function oval(x,y,rx,ry,angle,paint) {
        c.beginPath();
        c.ellipse(x,y,rx,ry,angle,0,2*Math.PI);
        c.fillStyle = paint;
        c.fill();
    }
    function bladeLine(x, y, tx, ty, width, paint) {
        c.beginPath();
        c.moveTo(x, y);
        c.quadraticCurveTo(x + (tx - x) * .3, (y + ty) * .5, tx, ty);
        c.lineWidth = width;
        c.lineCap = "round";
        c.strokeStyle = paint;
        c.stroke();
    }
    // Small tapered strokes keep individual leaves visible in close-up.
    // Batch by shade so this detail adds no per-frame draw calls.
    for (const paint of ["#314f4361", "#e3de8669", "#eff7a564"]) {
        c.beginPath();
        for (let i=0; i<3700; ++i) {
            const x=random()*w, y=random()*h, length=.3+random()*.75;
            const tip=.7*Math.sin(x*.07363+y*.09817) + random()*.7-.35;
            c.moveTo(x-.19,y);
            c.quadraticCurveTo(x-.1,y-length*.55,x+tip,y-length);
            c.lineTo(x+.19,y);
        }
        c.fillStyle = paint;
        c.fill();
    }
    function tuft(x,y,size) {
        oval(x+.54*size,y+.13*size,1.42*size,.33*size,0,"#2d473748");
        const breeze = .66 * Math.sin(2 * Math.PI * (3*x/w + 3*y/h));
        for (let i = -1; i <= 1; i++) {
            const tip = x + (i * (1 + random()*.5) + breeze) * size;
            const top = y - size * (1.2 + random()*.9 - .55*Math.abs(i));
            const base = x + i*.39*size;
            c.beginPath();
            c.moveTo(base-.4*size,y);
            c.quadraticCurveTo(base-.2*size,top+.38*size,tip,top);
            c.quadraticCurveTo(base+.33*size,top+.75*size,base+.3*size,y);
            c.fillStyle = pick(["#a7c653d2","#c8d16ecd","#336b44d8","#e5c277c5","#46702dc1"]);
            c.fill();
            if (size > .75)
                bladeLine(base-.1*size,y-.25*size,tip,top+.24*size,.15*size,"#fff6aca6");
        }
    }
    for (let i = 0; i < 2750; i++)
        tuft(2 + random()*(w-4), 3 + random()*(h-4), .32 + random()*.85);

    // Flowers grow in small groups separated by open ground. A group is
    // smaller than the footprint of a worker and cannot obscure a road.
    for (let i = 0; i < 124; i++) {
        const x = 8 + random()*(w-16), y = 6 + random()*(h-12);
        const [petal, reverse] = pick([
            ["#fff6ce","#d5b46f"], ["#ffcf48","#cb8228"], ["#f5f9e4","#aec7ab"],
            ["#e4c0fb","#aa86bd"], ["#ffc586","#cb8941"], ["#fd8467","#b34c39"],
            ["#b0ceff","#686bac"], ["#fff9ea","#e2ada1"],
        ]);
        const count = 2 + Math.floor(random()*4);
        for (let j = 0; j < count; j++) {
            const u = x + 9*(random()-.5), v = y + 5*(random()-.5);
            const size = .65 + random()*.58;
            tuft(u,v,size);
            if (j === 0) continue;
            bladeLine(u-.25*size,v,u,v-1.39*size,.19*size,"#54742b");
            oval(u-.41*size,v-.67*size,.53*size,.19*size,-.4,"#8aab49");
            oval(u+.34*size,v-.49*size,.44*size,.15*size,-.7,"#598438");
            oval(u+.1*size,v-1.34*size,.85*size,.44*size,-.1,reverse);
            for (let k = 0; k < 5; k++) {
                const a = 2*Math.PI*k / 5;
                oval(u+.43*size*Math.cos(a), v-size*(1.42+.34*Math.sin(a)),
                    .37*size,.24*size,-a,petal);
            }
            oval(u,v-1.42*size,.32*size,.24*size,0,"#e78d21");
            oval(u-.09*size,v-1.5*size,.13*size,.1*size,0,"#ffe485");
        }
    }
    for (let i = 0; i < 73; i++) {
        const x = 9 + random()*(w-18), y = 6 + random()*(h-12);
        const size = .6 + random()*.45;
        oval(x+.4*size,y+.25*size,1.8*size,.42*size,0,"#2a49313d");
        for (const [dx,dy,angle] of [[-.48,-.26,-.53],[.48,-.25,.53],[0,-.73,0]]) {
            const u = x + dx*size, v = y + dy*size;
            oval(u,v,.59*size,.36*size,angle,"#3f7736");
            oval(u-.11*size,v-.1*size,.42*size,.22*size,angle,"#87ad49");
        }
        bladeLine(x-.25*size,y+.28*size,x,y-.36*size,.16*size,"#b3bf68");
    }
    return canvas;
}
