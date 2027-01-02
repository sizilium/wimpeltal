import { drawMapSite, siteLayer, territoryOpacity } from "./map-site.js";

const panel = document.getElementById("minimap");
const [canvas, overlay] = panel.querySelectorAll("canvas");
const toggle = document.querySelector('[data-hud="map"]');
let world, camera;
let siege = [];
const terrain = [[17,76,119],[20,99,149],[31,133,169],[62,164,177],[140,180,91],[127,169,69],
    [110,152,66],[164,177,100],[202,180,119],[224,191,121],[219,177,115],[155,145,126],
    [135,139,131],[149,154,155],[203,216,221],[241,245,237]];

export function installOverview(t, invoke) {
    function updateTitle() {
        canvas.title = t("Zum Ort springen · M zum Ausblenden", "Jump to location · M to hide");
        canvas.setAttribute("aria-label", canvas.title);
    }
    updateTitle();
    document.addEventListener("wimpeltal-language", updateTitle);
    let home = null;  // Where a press hit the castle, until it becomes a drag.
    function navigate(event) {
        if (!world) return;
        // A finger never rests exactly. Its tremble must not leave the castle again.
        if (event.type === "pointermove" && home &&
            Math.hypot(event.clientX-home.x, event.clientY-home.y) <= 5) return;
        home = null;
        document.getElementById("game").focus({preventScroll:true});
        const box = canvas.getBoundingClientRect();
        const v = Math.max(0, Math.min(1, (event.clientY-box.top)/box.height));
        const u = Math.max(0, Math.min(1, (event.clientX-box.left)/box.width));
        // A tap on the castle glyph should still hit home on a large map
        // where one CSS pixel spans several tiles. Dragging stays continuous.
        if (event.type === "pointerdown" && world.home &&
            Math.hypot((u-.5)*box.width, (v-.5)*box.height) <= 5) {
            home = {x:event.clientX, y:event.clientY};
            invoke("VisitMapTile", world.w/2, world.h/2);
            return;
        }
        if (world.island) {
            // Nothing lies beyond the sea. A castle is where it is drawn.
            const castle = event.type === "pointerdown" && world.castles.find(c =>
                Math.hypot((u-c.x/world.w)*box.width, (v-c.y/world.h)*box.height) <= 5);
            if (castle) home = {x:event.clientX, y:event.clientY};
            const y = castle ? castle.y : Math.min(world.h-1, Math.round(v*world.h));
            invoke("VisitMapTile", castle ? castle.x : Math.min(world.w-1, Math.round(u*world.w+(y & 1)/2)), y);
            return;
        }
        const row = Math.round(v * world.h);
        // Crossing the vertical seam shifts the staggered map by half its height.
        const col = Math.round(u * world.w + (row & 1) / 2);
        invoke("VisitMapTile", (col + (row === world.h ? world.h / 2 : 0)) % world.w, row % world.h);
    }
    canvas.style.touchAction = "none";
    canvas.addEventListener("click", () => document.getElementById("game").focus({preventScroll:true}));
    canvas.addEventListener("pointerdown", event => {
        if (!event.isPrimary || event.button !== 0) return;
        event.preventDefault();
        canvas.setPointerCapture(event.pointerId);
        navigate(event);
    });
    canvas.addEventListener("pointermove", event => {
        if (event.isPrimary && canvas.hasPointerCapture(event.pointerId)) navigate(event);
    });
    new ResizeObserver(draw).observe(canvas);
}

export function mapOverview(w, h, bytes, island) {
    const data = bytes.slice();
    const paletteBytes = data.length - 4*w*h;
    // Rows whose ground has to be painted again. The border of a territory
    // also depends on the rows above and below.
    let stale = new Uint8Array(h).fill(1), ground;
    if (world && w === world.w && h === world.h && data.length === world.data.length) {
        const old = world.data;
        let palette = false, any = false;
        for (let i = 0; i < paletteBytes; ++i) if (data[i] !== old[i]) palette = any = true;
        const rows = palette ? stale : world.stale;
        for (let row = 0, i = paletteBytes; row < h; ++row) {
            const end = i + 4*w;
            while (i < end && data[i] === old[i]) ++i;
            if (i === end) continue;
            i = end;
            any = true;
            rows[Math.max(0, row-1)] = rows[row] = rows[Math.min(h-1, row+1)] = 1;
        }
        if (!any) return;
        stale = rows;
        ground = world.ground;
    }
    const teams = Array.from({length: paletteBytes/3}, (_, i) => Array.from(data.subarray(i * 3, i * 3 + 3)));
    const colors = teams.map(rgb => "rgb(" + rgb.join(",") + ")");
    const centre = paletteBytes + 4*((h/2)*w + w/2);
    const castles = [];
    for (let i = 0; island && i < w * h; ++i)
        if (data[paletteBytes + 4*i + 3] === 24) castles.push({x: i % w, y: Math.floor(i / w)});
    world = {w, h, island, castles, data, stale, ground, paletteBytes, teams, colors, home: !island && data[centre + 3] === 24};
    // A tile is 32 by 20. New worlds are square, older ones up to three times
    // as wide. The frame takes the shape of the world, so the viewfinder looks
    // like the screen.
    panel.style.aspectRatio = String(w * 32 / (h * 20));
    panel.classList.toggle("wide", w > h);
    panel.classList.toggle("square", w * 32 < h * 25);
    draw();
}

// A ring at the place a new letter comes from, five pulses long. With the map
// closed it waits half a minute, so opening the map still shows the place.
export function mapBlink(u, v, alarm, once = false) {
    // Outside the map: another game begins, forget the old marks.
    if (u < 0) return panel.querySelectorAll("i").forEach(i => i.remove());
    const same = [...panel.querySelectorAll("i:not(.guide)")].filter(i => i.dataset.at === u + "/" + v);
    same.forEach(i => i.remove());
    addRing(u, v, alarm, once);
}

// Jost and urgent letters can point to the same place. Keep both lifetimes
// independent, and move an existing pulse along with a carrier without restarting it.
export function mapAdvice(u, v, follow, secondary = false) {
    if (!follow && !secondary) panel.querySelector("i.destination")?.remove();
    guideRing(secondary ? "destination" : "advice", u, v);
}

export function mapTutorial(u, v) {
    guideRing("tutorial", u, v);
}

function guideRing(kind, u, v) {
    const ring = panel.querySelector("i." + kind);
    if (!(u >= 0 && v >= 0)) return ring?.remove();
    if (!ring) addRing(u, v, false, false, kind);
    else if (ring.dataset.at !== u + "/" + v) positionRing(ring, u, v);
}

function positionRing(ring, u, v) {
    ring.dataset.at = u + "/" + v;
    ring.style.left = 100 * u + "%";
    ring.style.top = 100 * v + "%";
}

function addRing(u, v, alarm, once, kind) {
    const ring = document.createElement("i");
    ring.classList.toggle("alarm", alarm);
    ring.classList.toggle("once", once);
    ring.setAttribute("aria-hidden", "true");
    positionRing(ring, u, v);
    if (kind) ring.classList.add("guide", kind);
    else {
        ring.addEventListener("animationend", () => ring.remove());
        setTimeout(() => ring.remove(), 30000);
    }
    panel.append(ring);
    return ring;
}

export function mapCamera(visible, x, y, width, height) {
    const opening = panel.hidden && visible;
    panel.hidden = !visible;
    toggle.setAttribute("aria-pressed", String(visible));
    camera = visible ? {x, y, width, height} : null;
    if (opening) draw();
    else if (visible) drawCamera();
}

export function mapSiege(bytes) {
    siege = new Float32Array(bytes.slice().buffer);
    if (!panel.hidden) drawCamera();
}

// A hull with a full sail in the colour of its realm.
function drawShip(ctx, x, y, color, r, stroke) {
    ctx.beginPath();
    ctx.moveTo(x - r, y + .3 * r); ctx.lineTo(x + r * 1.1, y + .3 * r);
    ctx.quadraticCurveTo(x + .8 * r, y + r, x + .4 * r, y + r);
    ctx.lineTo(x - .55 * r, y + r); ctx.closePath();
    ctx.moveTo(x - .1 * r, y - 1.25 * r);
    ctx.quadraticCurveTo(x + 1.05 * r, y - .7 * r, x + .75 * r, y + .08 * r);
    ctx.lineTo(x - .1 * r, y + .08 * r); ctx.closePath();
    ctx.lineJoin = "round";
    ctx.lineWidth = 2 * stroke;
    ctx.strokeStyle = "#11281d";
    ctx.stroke();
    ctx.fillStyle = color;
    ctx.fill();
}

function drawCamera() {
    if (!world || !camera || !canvas.clientWidth) return;
    const ctx = overlay.getContext("2d");
    const tw = overlay.width / world.w, th = overlay.height / world.h;
    const density = overlay.width / canvas.clientWidth;
    ctx.clearRect(0, 0, overlay.width, overlay.height);
    // An island has no seam to draw across.
    const turns = world.island ? 0 : 1;
    for (let row = -turns; row <= turns; ++row) {
        const x = camera.x - row * world.h / 2;
        const y = camera.y + row * world.h;
        for (let col = -turns; col <= turns; ++col) {
            const left = (x + col * world.w - camera.width / 2) * tw;
            const top = (y - camera.height / 2) * th;
            ctx.lineWidth = 2.6 * density;
            ctx.strokeStyle = "#11281dca";
            ctx.strokeRect(left, top, camera.width * tw, camera.height * th);
            ctx.lineWidth = 1.2 * density;
            ctx.strokeStyle = "#fff5cf";
            ctx.strokeRect(left, top, camera.width * tw, camera.height * th);
        }
    }
    // A marker may straddle either seam. Wrap the slanted lattice exactly
    // like the viewfinder, even while a wagon is between map vertices.
    const radius = 3.6 * Math.max(.72, markScale(canvas.clientWidth / world.w)) * density, margin = 2 * radius;
    for (let i = 0; i < siege.length; i += 3) {
        const afloat = siege[i+2] >= 100, color = world.colors[siege[i+2] % 100];
        if (!color) continue;
        for (let row = -turns; row <= turns; ++row) {
            const y = (siege[i+1] + row * world.h) * th;
            if (y < -margin || y > overlay.height + margin) continue;
            const column = siege[i] - row * world.h / 2;
            const wrapped = (column % world.w + world.w) % world.w;
            for (let col = -turns; col <= turns; ++col) {
                const x = (wrapped + col * world.w) * tw;
                if (x >= -margin && x <= overlay.width + margin)
                    if (afloat) drawShip(ctx, x, y, color, radius * 1.15, .8 * density);
                    else drawMapSite(ctx, x, y, 240, color, radius, .8 * density);
            }
        }
    }
}

function markScale(tile) { return Math.max(.52, Math.min(1, tile / 2.2)); }

// Centre each terrain sample at the corresponding staggered map vertex.
// A second, half-step horizontal sample keeps sloped roads aligned.
function paintGround(world) {
    const {w, h, data, paletteBytes, teams, stale} = world;
    if (!world.ground) {
        const sheet = document.createElement("canvas");
        sheet.width = w * 2 + 2;
        sheet.height = h + 1;
        const geo = sheet.getContext("2d");
        world.ground = {sheet, geo, field: geo.createImageData(sheet.width, sheet.height)};
    }
    const {sheet, geo, field} = world.ground;
    const px = field.data, line = sheet.width * 4;
    const ownerAt = i => data[paletteBytes + 4*i + 1];
    let last = -1;
    for (let row = 0; row < h; row++) {
        if (!stale[row]) continue;
        stale[row] = 0;
        last = row;
        for (let col = 0; col < w; col++) {
            const p = paletteBytes + (row * w + col) * 4;
            const elevation = data[p], team = teams[data[p+1] - 1];
            const color = terrain[elevation & 15];
            const tint = team ? territoryOpacity(ownerAt, data[p+1], col, row, w, h, true) : 0;
            const shade = ((elevation >> 4) - 8) * 7;
            const pos = (row * sheet.width + 2 * col + 1 - (row & 1)) * 4;
            for (let channel = 0; channel < 3; channel++) {
                let value = color[channel] + shade;
                if (data[p+3] === 254) value = value * .48 + (channel === 1 ? 25 : 0);
                if (team) value += (team[channel] - value) * tint;
                px[pos + channel] = px[pos + channel + 4] = value;
            }
            px[pos + 3] = px[pos + 7] = 255;
        }
        const start = row * line, end = start + line;
        if (row & 1) px.copyWithin(end - 8, start, start + 8);
        else {
            // Wrap both half-samples for bilinear filtering at the seam.
            px.copyWithin(start, end - 8, end - 4);
            px.copyWithin(end - 4, start + 4, start + 8);
        }
    }
    if (last === h - 1) px.copyWithin(h * line, (h - 1) * line, h * line);
    // All of it: a browser may drop the contents of a canvas in the background.
    geo.putImageData(field, 0, 0);
    return sheet;
}

// The bare land for the chronicle: bytes as in mapOverview, without a palette. Nobody owns it.
// Returns the picture, which is drawn from one tile left and half a tile above the corner.
export function landPicture(w, h, bytes) {
    const data = bytes.slice();
    for (let i = 1; i < data.length; i += 4) data[i] = 0;
    return paintGround({w, h, data, paletteBytes: 0, teams: [], stale: new Uint8Array(h).fill(1)});
}

function draw() {
    if (!world || panel.hidden || !canvas.clientWidth) return;
    const {w, h, data, paletteBytes} = world;
    const density = Math.min(3, Math.max(1.5, devicePixelRatio));
    canvas.width = Math.round(canvas.clientWidth * density);
    canvas.height = Math.round(canvas.clientHeight * density);
    const ctx = canvas.getContext("2d");
    const cw = canvas.width, ch = canvas.height;
    const tw = cw / w, th = ch / h;
    const offsetX = (cw - w * tw) / 2, offsetY = (ch - h * th) / 2;

    const ground = paintGround(world);
    const roads = new Path2D(), sites = [[],[],[],[]];
    const forest = new Path2D(), needles = new Path2D(), peaks = new Path2D();
    const relief = tw > 3.6 * density, size = Math.min(tw * .32, 7 * density);
    for (let row = 0; row < h; row++) {
        for (let col = 0; col < w; col++) {
            const p = paletteBytes + (row * w + col) * 4;
            const elevation = data[p], path = data[p+2], type = data[p+3];
            if (!relief && !path && (!type || type > 253)) continue;
            const x = offsetX + (col - (row & 1) * .5) * tw, y = offsetY + row * th;
            if (x < -tw || y < -th || x > cw + tw || y > ch + th) continue;
            if (relief) {
                const seed = (row * 1987 + col * 1297 + row * col * 11) % 23;
                const r = size * (.7 + seed / 46);
                if (type === 254) {
                    forest.moveTo(x, y - r * 1.65);
                    forest.lineTo(x - r, y + r * .45);
                    forest.quadraticCurveTo(x, y + r, x + r, y + r * .45);
                    forest.closePath();
                    needles.moveTo(x, y - r * 1.65);
                    needles.lineTo(x - r * .8, y);
                    needles.lineTo(x, y - r * .25);
                    needles.closePath();
                } else if ((elevation & 15) >= 11 && seed < 7) {
                    peaks.moveTo(x - r * 1.3, y + r * .4);
                    peaks.lineTo(x, y - r * 1.6);
                    peaks.lineTo(x + r * 1.3, y + r * .4);
                    peaks.lineTo(x, y - r * .5);
                    peaks.closePath();
                }
            }
            if (path) {
                if (path & 1) { roads.moveTo(x, y); roads.lineTo(x + tw, y); }
                if (path & 2) { roads.moveTo(x, y); roads.lineTo(x + .5 * tw, y + th); }
                if (path & 4) { roads.moveTo(x, y); roads.lineTo(x - .5 * tw, y + th); }
            }
            if (type && type !== 254 && type !== 255)
                sites[siteLayer(type)].push({x, y, color: world.colors[data[p+1] - 1] ?? "#efddbc", type});
        }
    }
    ctx.imageSmoothingQuality = "high";
    ctx.drawImage(ground, offsetX - tw, offsetY - th / 2, ground.width * tw / 2, ground.height * th);
    if (relief) {
        ctx.lineJoin = "round";
        ctx.fillStyle = "#275d37cc";
        ctx.fill(forest);
        ctx.strokeStyle = "#123e2b88";
        ctx.lineWidth = density * .5;
        ctx.stroke(forest);
        ctx.fillStyle = "#8fbe55";
        ctx.fill(needles);
        ctx.fillStyle = "#fff5dd";
        ctx.strokeStyle = "#52606499";
        ctx.fill(peaks);
        ctx.stroke(peaks);
    }
    ctx.lineCap = "round";
    ctx.strokeStyle = "#392817";
    ctx.lineWidth = 1.7 * density;
    ctx.stroke(roads);
    ctx.strokeStyle = "#f3c47c";
    ctx.lineWidth = .85 * density;
    ctx.stroke(roads);
    // Neighbouring houses stand about two tiles apart. Small tiles get small marks.
    const fit = markScale(canvas.clientWidth / w);
    const radii = [Math.max(.9, Math.min(1.7, 95 / w)), 2.8 * fit, 2.7 * fit, 3.9 * Math.max(.72, fit)];
    for (const [layer, group] of sites.entries())
        for (const {x,y,type,color} of group)
            drawMapSite(ctx, x, y, type, color, radii[layer] * density, .8 * Math.max(.7, fit) * density);
    overlay.width = canvas.width;
    overlay.height = canvas.height;
    drawCamera();
}
