// The painted parts of harbour and shipyard. The pictures come from art/sea-works.webp,
// building sites and damage from art/sea-stages.webp, their places from sea-art.js. Every picture is laid into the same space as
// the ships: it knows how near each of its points is, so that people walk behind
// a post, goods lie on the planks and the hull stands in its scaffold.
import { ART, SHEET, STAGE_ART, STAGES } from "./sea-art.js";

const { hypot, abs } = Math;
const TILT = .625, NONE = [0, 0, 1e5];
export const PAINTED = 255;

// Nearness y + .625 z of a plane through three places, by the place on the screen.
// more: what is added at each of them. As a clip that grows steeply it cuts along a line.
export function plane(p, q, r, more = [0, 0, 0]) {
    const on = ([x, y, z], i) => [x, TILT * y - z, y + TILT * z + more[i]], [a, b, c] = [p, q, r].map(on);
    const ux = b[0] - a[0], uy = b[1] - a[1], un = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vn = c[2] - a[2], det = ux * vy - uy * vx;
    if (abs(det) < 1e-6) return NONE;
    const s = (un * vy - uy * vn) / det, t = (ux * vn - un * vx) / det;
    return [s, t, a[2] - s * a[0] - t * a[1]];
}

// stages: whether the second sheet is there yet, asked only by what needs it.
export function createCards(stages) {
    const list = [], rare = [], find = name => ART[name] ?? STAGE_ART[name];
    // o, u, v: a corner and both sides in space. planes: the surfaces of the solid that
    // is shown; none: the card itself. clip: the ground that hides its feet. base: how
    // high the ground lies on which the shadow falls.
    function add(name, o, u, v, { planes = [], clip = null, near = 0, shade = 1, shown = 1, flip = false, turn = false, cast = true, base = 0, crop = null, warm = 0 } = {}) {
        const art = find(name), sheet = ART[name] ? SHEET : STAGES;
        if (!art) return;
        let [x, y, w, h] = art;
        if (crop) { const [a, b, c = 0, d = 1] = crop; x += w * a; w *= b - a; y += h * c; h *= d - c; }
        if (flip) { x += w; w = -w; }
        if (turn) { y += h; h = -h; }
        const P = i => planes[i] ?? NONE;
        (sheet === SHEET ? list : rare).push(...o, PAINTED, ...u, shade, ...v, planes.length, x / sheet.w, y / sheet.h, w / sheet.w, h / sheet.h, ...P(0), near, ...P(1), shown, ...P(2), cast ? 1 + base : 0, ...(clip ?? [0, 0, -1e5]), warm);
    }
    return {
        sheets: { "art/sea-works.webp": list, "art/sea-stages.webp": rare }, flat: add,
        // A house as it grows, stands and falls: the frame, walls and rafters, the tiles.
        house(name, foot, { raise, burning, hurt = 0, base, near: by = 0 }) {
            const grow = (n, from, to, near) => raise > from && this.stand(n, foot, { base, near: near + by, warm: burning ? 2 : 0, shown: Math.min(1, (raise - from) / (to - from)) });
            if (raise >= 1 && !burning && !hurt) return this.stand(name, foot, { base, near: by });
            if (!stages()) return grow(name, 0, .9, 0);
            if (burning) return grow(name + (raise > .72 ? "1x" : "2x"), 0, .5, 0);
            if (raise >= 1) return this.stand(name + hurt + "x", foot, { base, near: by });
            grow(name + "1b", 0, .36, 0); grow(name + "2b", .36, .68, .2); grow(name, .68, .98, .4);
        },
        // Upright at its foot, always towards the viewer.
        stand(name, [x, y, z], more = {}) {
            const art = find(name);
            if (!art) return;
            const [, , w, h, left, top, unit] = art, k = more.size ?? 1, s = unit * k;
            add(name, [x + (more.flip ? -left * k - w * s : left * k), y, z - top * k], [w * s, 0, 0], [0, 0, -h * s], more);
        },
        // A picture of a whole solid, exactly as it is seen. Its surfaces are given.
        paint(name, [x, y, z], planes, more = {}) {
            const art = find(name);
            if (!art) return;
            const [, , w, h, left, top, unit] = art;
            add(name, [x + left, 0, z - TILT * y - top], [w * unit, 0, 0], [0, 0, -h * unit], { ...more, planes, cast: false });
        },
        // A beam, pole or rope from place to place, `wide` across. Its lit edge is up or left.
        strip(name, a, b, wide, more = {}) {
            const ux = b[0] - a[0], uy = TILT * (b[1] - a[1]) - (b[2] - a[2]), l = hypot(ux, uy) || 1;
            let nx = -uy / l, ny = ux / l;
            if (nx * .55 + ny * .83 < 0) { nx = -nx; ny = -ny; }
            nx *= wide; ny *= wide;
            add(name, [a[0] - nx / 2, a[1], a[2] + ny / 2], [b[0] - a[0], b[1] - a[1], b[2] - a[2]], [nx, 0, -ny], more);
        }
    };
}
