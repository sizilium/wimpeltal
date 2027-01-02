// Build-layer artwork is rasterised once at atlas creation. Coordinates are
// in map units so all zoom levels retain the same centre and ground anchor.
export function markerPixels(id, width, height) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const ctx = canvas.getContext("2d");
    ctx.scale(4, 4);
    ctx.lineJoin = ctx.lineCap = "round";

    const ink = "#37261f", cream = "#fff6c8";
    function draw(path, fill, stroke = null, size = .65) {
        if (typeof path === "string") path = new Path2D(path);
        if (fill) {
            ctx.fillStyle = fill;
            ctx.fill(path);
        }
        if (stroke) {
            ctx.lineWidth = size;
            ctx.strokeStyle = stroke;
            ctx.stroke(path);
        }
    }
    function oval(x, y, rx, ry, ...paint) {
        const path = new Path2D();
        path.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2);
        draw(path, ...paint);
    }
    function gradient(y, bottom, ...colors) {
        const paint = ctx.createLinearGradient(0, y, 0, bottom);
        colors.forEach((color, i) => paint.addColorStop(i / (colors.length - 1), color));
        return paint;
    }
    function jewel(x, y, r) {
        oval(x, y, r, r, gradient(y - r, y + r, "#fffce1", "#45eadf", "#058f9d", "#19415b"), "#133843", .55);
        oval(x - .25 * r, y - .37 * r, r * .36, r * .27, "#fff");
    }
    const gold = gradient(1, 22, "#ffdf89", "#ce792a", "#ffec94", "#bf5716", "#ffc94a");
    const roof = gradient(1, 9, "#ffe868", "#fc982d", "#bb3814");
    const stone = gradient(6, 14, "#e4ae63", "#fff0c1", "#d79551");
    if (id === 45) {
        // Both filigree leaves are mirrored about the active map point.
        for (const side of [1, -1]) {
            ctx.save();
            ctx.translate(13, 12);
            ctx.scale(side, 1);
            draw("M3 -11 C15 -9 15 9 3 11 Q2 10.6 4 9 C11 5 11 -5 4 -9 Q2 -10.6 3 -11Z",
                gradient(-11, 11, "#fff1a3", "#e39634", "#ffe586", "#b7601d", "#ffce64"), ink, .8);
            draw("M4 -10 Q9 -8 10 -3 M4 10 Q9 8 10 3", null, cream, .58);
            draw("M10.5 -3.8 Q14 0 10.5 3.8 Q6.2 0 10.5 -3.8Z", "#ffce61", ink, .56);
            jewel(10.35, 0, 1.32);
            ctx.restore();
        }
    } else if (id === 32) {
        jewel(2.5, 2.5, 1.94);
    } else if (id === 31) {
        const rim = "M1.4 11 L8 7.1 14.6 11 8 14.9 Z";
        draw(rim, "#11353d99", "#112d37", 2.1);
        draw(rim, null, gold, 1);
        draw("M1.4 11 L8 7.1 14.6 11", null, cream, .8);
        jewel(8, 11, 1.47);
    } else if (id < 45) {
        // A green check always means the road can continue. A slope
        // indicator is secondary, so level ground never reads as "minus".
        if (id === 43) {
            oval(8, 11, 3.6, 3.6, "#401d20c9", "#efab90", .55);
            draw("M6.45 9.45L9.55 12.55M9.55 9.45L6.45 12.55", null, "#ffd0ad", 1.07);
        } else if (id === 44) {
            oval(8, 10.8, 5, 4.6, "#343227", "#efca7e", .65);
            draw("M6.9 8L4.5 10 6.9 12 M4.5 10 Q11 8.6 11 13", null, "#ffdc78", 1.28);
        } else {
            oval(8, 10.8, 4.8, 4.6, gradient(6, 15, "#367759", "#113d36"), "#bbebbf", .55);
            draw("M5.55 10.8L7.4 12.5L10.6 9", null, "#d2ffce", 1.45);
            if (id !== 38) {
                const rising = id > 38;
                ctx.translate(8, 4.1);
                if (!rising) ctx.scale(1, -1);
                const peak = -Math.min(2.5, .65 + Math.abs(id - 38) * .44);
                const slope = new Path2D("M-2.5 .15L0 " + peak + " 2.5 .15");
                draw(slope, null, "#16352c", 2.35);
                draw(slope, null, rising ? "#ffda80" : "#9deeff", 1.24);
            }
        }
    } else {
        oval(8, 13, 7, 1.7, "#16261d91");
        if (id === 48) {
            draw("M2.7 8L6.6 4 13.6 7V12.5L10 13.8 2.7 13Z", stone, ink, .85);
            draw("M10 8L13.4 7V12.2L10 13.5Z", "#a76941");
            draw("M5 13V10.7A1.45 1.45 0 0 1 7.9 10.7V13.3Z", "#613421", ink, .47);
            draw("M.7 8.3L6.1 2 10.6 2.8 15.3 8.6 10.8 9.5 6 4.9 2.4 9Z", roof, ink, .78);
            draw("M2 8L6.1 2.9 10.2 3.5 M9.5 5.7L12 5.1 M11 7.4L13 6.9", null, "#ffc35a", .52);
            draw("M11.1 10L12.7 9.5V11.4L11.1 12Z", ink);
        } else if (id === 49) {
            draw("M1.8 5.3H5.6V7H7.3V6H8.7V7H10.4V5.3H14.2V13H1.8Z", stone, ink, .76);
            draw("M6.4 13V11A1.6 1.6 0 0 1 9.6 11V13Z", "#64301d", ink, .66);
            for (const x of [3.7, 12.3]) {
                ctx.save();
                ctx.translate(x, 0);
                draw("M-2 5H2V12.8Q0 14 -2 12.8Z", stone, ink);
                draw("M-3.1 5.2L0 .6 3.1 5.2Q0 6.3 -3.1 5.2Z", roof, ink);
                draw("M-1.6 4.5L0 1.8", null, "#ffca68", .5);
                draw("M0 7.8V9.5", null, ink, 1);
                ctx.restore();
            }
        } else if (id === 47) {
            draw("M.7 13L5 4 9 6 14 13Z", "#a8c5cc", ink, .9);
            draw("M4 12L6 5 9 7 12 12Z", "#5a7589");
            draw("M5 12.5L11 4", null, ink, 2.6);
            draw("M5 12.5L11 4", null, "#e49437", 1.35);
            draw("M6.4 1.8Q13 1 15 8L10 4.9Z", "#bdd7de", ink, .85);
            draw("M8 2.4L11.5 3.3", null, "#ffffef", .5);
        } else if (id === 52) {
            // An anchor: a harbour or a shipyard could stand here.
            const anchor = "M8 4.6V13.2 M4.9 6.7H11.1 M2.6 9.3Q3.4 13.4 8 13.6 12.6 13.4 13.4 9.3";
            draw(anchor, null, ink, 3.1);
            oval(8, 3.1, 1.6, 1.6, null, ink, 2.9);
            draw("M.9 10.9L2.5 7.5 5 10.3Z M15.1 10.9L13.5 7.5 11 10.3Z", gold, ink, .8);
            draw(anchor, null, gold, 1.7);
            oval(8, 3.1, 1.6, 1.6, null, gold, 1.5);
            draw("M7.6 5V12.6 M5.2 6.4H10.6", null, cream, .5);
        } else if (id === 51) {
            draw("M3.6 12L12.5 4", null, ink, 5);
            draw("M3.6 12L12.5 4", null, gold, 3.5);
            draw("M3.3 11.5L12 3.7", null, cream, .6);
        } else {
            // Fallback when the painted flag sheet is unavailable.
            draw("M4 2Q8 1 14 5Q10 5 4 10Z", id === 50 ? gold : roof, ink);
            draw("M4 13V1", null, ink, 1.5);
            draw("M4 13V1", null, "#e6ab58", .68);
        }
    }
    const data = ctx.getImageData(0, 0, width, height).data;
    for (let i = 0; i < data.length; i += 4) {
        const r = data[i];
        data[i] = data[i + 2];
        data[i + 2] = r;
    }
    return new Uint8Array(data.buffer);
}
