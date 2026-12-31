// Generated once per view for the worker atlas. The hull, passenger and load
// share a waterline origin. The near rail hides the lower edges of both.
export function skiff(direction, frame, width, height, seatX, seatY) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const c = canvas.getContext("2d");
    const angle = (direction % 6 + (direction >= 6 ? .5 : 0)) * Math.PI / 3;
    const fx = Math.cos(angle), fz = Math.sin(angle);
    const carry = frame === -3 || frame === -2;
    const ink = "#3c2016", oak = "#b6652e", edge = "#ffcb77";
    const side = fx < -.01 ? -1 : 1;
    const depth = Math.abs(fx) < .1;
    c.setTransform(4, 0, 0, 4, width / 2, height - 16 * 4);
    c.lineJoin = c.lineCap = "round";
    const p = (u, v, h = 0) => [
        fx * u - fz * v,
        carry ? -11.6 + .29 * fz * u + .36 * fx * v - .82 * h : .67 * (fz * u + fx * v) - h
    ];
    function path(points, color, weight = 0) {
        c.beginPath();
        for (const [x, y] of points) c.lineTo(x, y);
        if (weight) {
            c.strokeStyle = color;
            c.lineWidth = weight;
            c.stroke();
        } else {
            c.closePath();
            c.fillStyle = color;
            c.fill();
        }
    }
    function rod(points, color, weight, outline = .8) {
        path(points, ink, weight + outline);
        path(points, color, weight);
    }
    function rim(a, height, scale = 1) {
        const u = Math.cos(a);
        const v = Math.sin(a) * (1 - .35 * u * u);
        return p(20 * u * scale, v * 6.4 * scale, height + u ** 4 * 2.35);
    }
    const arc = (start, h, scale = 1, count = 28) =>
        Array.from({length:count + 1}, (_, i) => rim(start + Math.PI * i / 28, h, scale));
    // The visible half of the sheer line runs from right to left on screen.
    // Find the projected silhouette of the tapered, non-circular hull.
    let near = -angle;
    for (let i = 0; i < 96; i++) {
        const a = i * Math.PI / 48;
        if (rim(a, 4)[0] > rim(near, 4)[0]) near = a;
    }
    function planks() {
        for (let j = 0; j < 3; j++) {
            const top = arc(near, 3.9 - j * 1.52, 1 - j * .085);
            const lower = arc(near, 2.38 - j * 1.52, .915 - j * .085);
            path([...top, ...lower.reverse()], ["#c47a39", "#a65426", "#77361e"][j]);
            path(top, "#5c2d18", .35);
            for (let i = 4 + j; i < 23; i += 8)
                path(arc(near, 3.32 - j * 1.52, .96 - j * .085).slice(i,i+5), "#ffc26788", .25);
            path([top[0], lower[28]], ink, .68);
            path([top[28], lower[0]], ink, .68);
            if (j === 2) path(lower, ink, .65);
        }
        const rail = arc(near, 4);
        rod(rail, "#e29a4b", .92);
        path(arc(near, 4.29), "#ffe49d", .36);
        for (const i of [3, 8, 14, 20, 25]) {
            const [x,y] = rail[i];
            path([[x,y],[x+.03,y+.46]], "#664127", .63);
        }
    }
    if (frame === -5 || frame === -4 || frame === -1 || frame === -3) {
        if (!carry) {
            path(arc(0, -.4, 1.05, 56), "rgba(0,46,51,.43)");
            if (frame === -1) for (const s of [-1, 1]) {
                path([p(-21,s*3),p(-15,s*5),p(-5,s*6.8)], "#c5f9efaa", .54);
                path([p(7,s*6.5),p(14,s*5),p(18,s*2)], "#effffdda", .46);
            }
        }
        const rimLine = arc(0, 4, 1, 56);
        path(rimLine, "#60301a");
        path(rimLine, ink, 1.65);
        path(rimLine, "#e2a155", .78);
        path(arc(0, 3, .81, 56), "#915024");
        for (let i = -14; i <= 14; i += 4)
            path([p(i,-3.3,3),p(i,3.3,3)], "#4c2a1a", .37);
        for (const i of [-12,-5,4,13]) {
            const v = 5.8 - i*i/56;
            const seat = [p(i,-v,4),p(i,v,4)];
            rod(seat, oak, 1.85);
            path(seat, edge, .62);
        }
        if (carry || frame === -5) planks();
    } else if (frame === -2) {
        // The palm wraps under the lower strake at the shoulder.
        // Match the loaded walking torso's sleeve, including half turns.
        // The support hand follows the underside of the hull. Solve the
        // forward-bending elbow with two fixed-length segments.
        const facing = [2,3,4,8,9].includes(direction) ? -1 : 1;
        const cuff = direction < 6
            ? [facing * [-1.25,-4.5,-4.5,-1.25,4.5,4.5][direction], -7.65]
            : [facing * (direction < 9 ? -1 : 1) * (depth ? 4.45 : direction < 9 ? 3.85 : 3.5), -8.35];
        const grip = [cuff[0] + 2.25 * fx, -10.95 + .55 * fz];
        const dx = grip[0]-cuff[0], dy = grip[1]-cuff[1];
        const d = Math.hypot(dx,dy);
        const bend = Math.sqrt(Math.max(0, 2.35**2 - .25*d*d)) / d;
        const elbow = [cuff[0] + .5*dx - facing*dy*bend, cuff[1] + .5*dy + facing*dx*bend];
        rod([cuff,elbow,grip], "#c47546", 1.78);
        path([elbow,grip], "#f1a865", 1.24);
        rod([grip,[grip[0]+.64*facing,grip[1]-.38]], "#ffc57e", 1.8, .56);
    } else {
        planks();
        const t = frame * Math.PI / 4;
        const pull = Math.cos(t), dip = Math.sin(t);
        const hand = [seatX + 3.1*fx + 1.55*pull - fz*side*3.7, seatY - 5.9 + 1.9*fz + .85*dip];
        const arm = [[seatX - 1.4 * fx - fz*side*3.5, seatY-6.7],
            [hand[0]-2.6*fx-.6*fz, hand[1]+1.7], hand];
        const blade = p(-4 + 6.4*pull, side*10.4, 1.05 - 2.75*dip);
        if (depth) {
            blade[0] = hand[0] - 6 * fz;
            blade[1] = hand[1] + 7.2 + pull * 3.2;
        }
        const along = f => [hand[0]+(blade[0]-hand[0])*f, hand[1]+(blade[1]-hand[1])*f];
        rod(arm, "#d9864b", 1.86);
        path(arm.slice(1), "#ffbd78", 1.15);
        rod([along(-.18),blade], "#e9b666", .88);
        rod([along(.74),blade], oak, 2.05, .62);
        path([along(.69),blade], edge, .41);
        rod([hand,[hand[0]+.33,hand[1]+.2]], "#ffc284", 2.05, .55);
        if (dip > .1) {
            const [x,y] = blade;
            path([[x-2,y-.1],[x-1,y+.4],[x+.7,y+.45],[x+1.9,y-.24]], "#c4f9fa", .56);
        }
    }
    return c.getImageData(0,0,width,height).data;
}

