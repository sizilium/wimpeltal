// Registered to the shoulders and eyes of the 26 × 23 walking and turn views.
// The sampling pose leans this same outfit together with the upper body.
export function surveyOutfit(direction, walking) {
    const sheet = document.createElement("canvas");
    sheet.width = 104;
    const pad = 2;
    sheet.height = 92 + pad * 4;
    const c = sheet.getContext("2d");
    const left = [2,3,4,8,9].includes(direction);
    const rear = direction === 4 || direction === 5 || direction >= 9;
    const front = direction === 1 || direction === 2;
    const axial = direction === 7 || direction === 10;
    const oblique = direction >= 6 && !axial;
    c.setTransform(left ? -4 : 4, 0, 0, 4, 52, pad * 4);
    c.lineJoin = c.lineCap = "round";
    const ink = "#42251e";
    function shape(path, fill, edge = .38) {
        const p = new Path2D(path);
        c.fillStyle = fill;
        c.fill(p);
        if (edge) { c.lineWidth = edge; c.strokeStyle = ink; c.stroke(p); }
    }
    function gradient(y, h, bright, dark) {
        const paint = c.createLinearGradient(0,y,0,y+h);
        paint.addColorStop(0,bright); paint.addColorStop(1,dark);
        return paint;
    }
    // Leather sample satchel, two brass clasps and a rolled survey map.
    c.save();
    if (direction === 7) {
        // In a straight-on view only the shoulder straps are in front.
        for (const side of [-1,1]) {
            c.save();
            c.scale(side,1);
            shape("M2.2 7.4Q3 8.8 2.8 11.8L3.45 12Q3.9 9.1 3 7.6Z","#83452b",.25);
            shape("M2.7 10H3.7V10.8H2.7Z","#ffca62",.17);
            c.restore();
        }
    } else {
        c.translate(axial ? 0 : oblique ? (rear ? -3.5 : -5.75) : rear ? -1.3 : front ? -6 : -5.3, 8);
        c.scale(axial ? 1.2 : oblique ? (rear ? .92 : .64) : rear ? 1.12 : front ? .54 : .69, 1);
        shape("M-3 1 Q-3 0 0 0 Q3 0 3 1 L3 6 Q2 7 -2 7 L-3 6Z",gradient(1,6,"#bc6732","#5c2e20"));
        shape("M-3 1H3V3.6L0 4.3L-3 3.6Z","#cc7639");
        shape("M-2 1h.8v5.4H-2ZM1.2 1H2v5.4h-.8Z","#6b3725",.2);
        shape("M-2.2 3.5H-1v1.1h-1.2ZM1 3.5h1.2v1.1H1Z","#ffc666",.2);
        shape("M-3.4 -1H3.4Q4.7 0 3.4 1H-3.4Q-4.6 0 -3.4 -1Z",gradient(-1,2,"#ffedb7","#bd8046"));
        shape("M-2 -1H-1V1H-2ZM1 -1H2V1H1Z","#714226",.2);
    }
    c.restore();

    // A broad ochre brim, dark felt band and a glass lens on a brass mount.
    c.save();
    c.translate(axial ? 0 : rear ? .28 : -.75, rear ? -.26 : -1.5);
    c.rotate(axial ? 0 : rear ? .05 : -.11);
    if (rear) c.scale(1.11, 1.11);
    else {
        if (axial) c.scale(1,.9);
        // Dark lining hides the old cap while the eyes stay below the rim.
        c.translate(0, 1.89);
        shape("M-5.3 2.55Q-5.4 5.35 -2.5 4.9L2 3.1Z","#794125",.2);
        c.translate(0, -1.89);
    }
    shape("M-5 3.6 Q-4.3 .2 -2.7 .3 L1.7 .55 Q4 .2 4.8 3.6Z", gradient(.4,3,"#ffdf7b","#bd6322"));
    shape("M-4.9 2.8 Q0 3.4 4.55 2.65 L4.9 4 H-5Z","#733722",.22);
    shape("M-7 3.55 Q0 4.6 6.9 3.35 Q6.7 5.4 1 5.2 Q-6.4 5.6 -7 3.55Z",gradient(3.4,2,"#ffc953","#a5501d"));
    if (!rear) {
        c.translate(axial ? 0 : oblique ? 2.75 : front ? 1.6 : 3.65, 2.9);
        shape("M-1.5 0a1.5 1.5 0 1 0 3 0a1.5 1.5 0 1 0 -3 0","#ffc767");
        shape("M-1 0a1 1 0 1 0 2 0a1 1 0 1 0 -2 0",gradient(-1,2,"#fffbd4","#469da9"),.22);
    }
    c.restore();
    if (!walking) return c.getImageData(0,0,104,sheet.height).data;

    // Short rock pick carried head down, with the fist over the handle.
    c.translate(axial ? (rear ? 4.5 : -4.5) : oblique ? (rear ? 3.5 : -3.85) : rear ? 4.6 : front ? -4.6 : -1.65, 10.8);
    if (axial) c.rotate(rear ? .28 : .51);
    shape("M0 0Q-1.7 .7 -1 3L1 4.1L2 2.4L.7 1.9L1 .5Z",gradient(0,4,"#b76940","#ffbd79"));
    c.translate(1.6,3);
    c.rotate(rear ? -.57 : -.36);
    shape("M-.43 -1.3H.43V4H-.43Z","#a86535",.26);
    shape("M-2.3 2.9L.4 2.65Q2 2.6 3.2 4.45L.55 3.8H-2.3Z",gradient(2.6,1.4,"#e4edf2","#586478"));
    shape("M-1 -.3Q-1 -1 .45 -.9Q1.3 -.7 .8 .9Q0 1.6 -1 .8Z","#ffb977");
    return c.getImageData(0,0,104,sheet.height).data;
}
