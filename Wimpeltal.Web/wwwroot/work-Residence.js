// Reuse the roof, small shuttered floor and entrance of civic cell 6.
// Omit the projecting gallery. Keep the doorway tall enough for a carrier.
export function cottage(context, image, [x,y,right,bottom]) {
    const width = right - x;
    context.clearRect(x,y,width,bottom-y);
    context.imageSmoothingQuality = "high";
    context.drawImage(image,x,y+244,width,90,x,y+152,width,90);
    context.drawImage(image,x,y+334,width,118,x,y+242,width,172);
    context.drawImage(image,x,y,width,158,x,y,width,158);
    // Preserve the original stone arch and jambs independently of the
    // shortened facade. The visible opening is 5.7 × 15 world units.
    context.save();
    context.translate(x,y);
    context.clip(new Path2D("M68 391V274C68 205 152 205 152 274V398Z"));
    context.drawImage(image,x+76,y+341,66,103,68,215,84,186);
    context.restore();
    return [x,y,right,y+414];
}

// Shutter the same windows that light up when a road carrier takes the place.
export function vacantHouse(ctx, x, y, w, h) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(w / 347, h / 414);
    ctx.globalCompositeOperation = "source-atop";
    for (const [cx, cy, span] of [[85,188,32],[153,190,24],[228,186,22]]) {
        ctx.fillStyle = "#231c1a";
        ctx.fillRect(cx-span/2-2,cy-19,span+4,39);
        for (const side of [-1,1]) {
            ctx.fillStyle = side < 0 ? "#67523b" : "#554633";
            ctx.fillRect(cx+side,cy-17,side*(span/2-1),34);
            ctx.fillStyle = "#302c25";
            for (const dy of [-11,9]) ctx.fillRect(cx+side,cy+dy,side*span/2,4);
        }
    }
    ctx.restore();
}

function windowLight(ctx, x, y, width, height, light) {
    ctx.save();
    ctx.translate(x, y);
    const glow = ctx.createRadialGradient(0, 0, 2, 0, 0, width);
    glow.addColorStop(0, "#ffbc3990");
    glow.addColorStop(1, "#ff871000");
    ctx.globalAlpha = light;
    ctx.fillStyle = glow;
    ctx.fillRect(-width, -width, width * 2, width * 2);
    const pane = ctx.createLinearGradient(0, -height / 2, 0, height / 2);
    pane.addColorStop(0, "#e9781d");
    pane.addColorStop(.8, "#fff195");
    pane.addColorStop(1, "#ffaf2c");
    ctx.fillStyle = pane;
    for (const side of [-1, 1]) {
        ctx.fillRect(side * 1.5, -height / 2, side * (width / 2 - 1.5), height);
    }
    ctx.restore();
}

function shutter(ctx, side, angle) {
    // Cover the painted leaf with shaded plaster before swinging it about its hinge.
    ctx.save();
    ctx.translate(side < 0 ? 141 : 164, 172);
    const wall = ctx.createLinearGradient(0, 0, 0, 39);
    wall.addColorStop(0, "#88512a");
    wall.addColorStop(.5, "#d7974a");
    wall.addColorStop(1, "#f2bf69");
    ctx.fillStyle = wall;
    ctx.fillRect(0, 0, side * 14, 39);
    const reach = side * 12 * Math.cos(angle);
    const drop = 6 * Math.sin(angle) - .09 * reach;
    ctx.fillStyle = "#322013";
    ctx.fillRect(-1.5, 1, 3, 36);
    ctx.transform(reach / 12, drop / 12, 0, 1, 0, 1);
    ctx.fillStyle = "#243218";
    ctx.fillRect(0, 0, 12, 35);
    ctx.fillStyle = "#75883b";
    ctx.fillRect(1, 1, 10, 33);
    for (let y = 4; y < 33; y += 5) {
        ctx.fillStyle = "#364820";
        ctx.fillRect(2, y, 8, 3);
        ctx.fillStyle = "#b4bc5e";
        ctx.fillRect(2, y, 8, 1);
    }
    ctx.restore();
}

export function draw(ctx, t, v, w, h) {
    ctx.save();
    ctx.scale(w / 347, h / 414);
    const a = t * 2 * Math.PI;
    const gust = Math.sin(a / 2) ** 2;
    const flicker = .06 * Math.sin(3 * a) + .04 * Math.sin(5 * a);
    windowLight(ctx, 153, 190, 18, 30, .78 + flicker);
    windowLight(ctx, 85, 188, 27, 30, .24 + (v === 2 ? .66 : .18) * gust);
    windowLight(ctx, 228, 186, 17, 30, .87 - flicker);
    // A single loose leaf on either side, then a stronger gust catching both.
    shutter(ctx, -1, gust * (v === 0 ? 2.45 : v === 1 ? .35 : 2 + .4 * Math.sin(a)));
    shutter(ctx, 1, gust * (v === 1 ? 2.45 : v === 0 ? .35 : 2 - .4 * Math.sin(a)));

    // Sway the blossoms above the existing boxes, keeping the stems rooted.
    ctx.lineWidth = 2;
    ctx.strokeStyle = "#4a631c";
    for (const [x, y] of [[85, 213], [154, 216]]) {
        for (let i = -1; i <= 1; i++) {
            const root = x + 10 * i;
            const tip = root + 2 * i + 5 * Math.sin(a + x * .03 + i * .3);
            const top = y - 11 + 3 * i * i;
            ctx.beginPath();
            ctx.moveTo(root, y);
            ctx.quadraticCurveTo(root, y - 6, tip, top);
            ctx.stroke();
            ctx.beginPath();
            ctx.arc(tip, top, 3.6, 0, 2 * Math.PI);
            ctx.fillStyle = i ? "#e23a15" : "#ffc327";
            ctx.fill();
            ctx.fillStyle = "#fff392";
            ctx.fillRect(tip - 1.6, top - 2.3, 2.5, 2);
        }
    }
    ctx.restore();
}
