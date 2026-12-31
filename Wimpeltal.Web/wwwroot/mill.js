// One geometry for the static preview, tutorial, resting mill and all working
// frames. The sprite uses a 48 × 60 logical box and a fixed entrance at x=24.
export function drawMill(source, width, height, phase) {
    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const c = canvas.getContext("2d");
    // Both landmarks carry the same sails on their differently inclined
    // shafts. Keep one square transparent rotor for the whole atlas.
    if (phase < 0) {
        c.scale(width/44,height/44);
        c.translate(22,22);
        sails(c);
        return c.getImageData(0,0,width,height).data;
    }
    const scale = Math.min(width / 48, height / 60);
    c.translate((width - 48 * scale) / 2, (height - 60 * scale) / 2);
    c.scale(scale, scale);
    c.imageSmoothingQuality = "high";
    c.drawImage(source.image, ...source.cells[0], 15, 2, 26, 57);
    // At the building site the round wall already stands behind the rotor.
    if (phase === null) return c.getImageData(0, 0, width, height).data;

    // The shaft projects from the wall at (33,123) in the 131 × 288 master.
    // Compress the rotor as one plane so the axle cannot wander off the wall.
    c.translate(15 + 26 * 33 / 131, 2 + 57 * 123 / 288);
    c.scale(.89, 1);
    c.rotate(phase * Math.PI / 2 - .6);
    sails(c);
    return c.getImageData(0, 0, width, height).data;
}

function sails(c) {
    c.lineJoin = "round";
    for (let i = 0; i < 4; i++) {
        c.fillStyle = "#78421e";
        c.strokeStyle = "#401d13";
        c.lineWidth = .52;
        c.fillRect(-.73, -21, 1.46, 21);
        c.strokeRect(-.73, -21, 1.46, 21);
        c.fillStyle = "#d79a4f";
        c.fillRect(-.45, -20.8, .33, 19.8);
        c.fillStyle = "#61371c";
        c.fillRect(.33, -19.7, .21, 17.7);
        const cloth = c.createLinearGradient(0, 0, 4.9, 0);
        cloth.addColorStop(0, "#cc934f");
        cloth.addColorStop(.45, "#fff5cd");
        cloth.addColorStop(1, "#ebca85");
        c.fillStyle = cloth;
        c.beginPath();
        c.moveTo(.6, -20.3);
        c.lineTo(5, -20.3);
        c.lineTo(4.1, -6.8);
        c.lineTo(.6, -6.8);
        c.closePath();
        c.fill();
        c.stroke();
        c.beginPath();
        c.moveTo(4.53, -19.7);
        c.quadraticCurveTo(4.37, -13.5, 3.72, -7.25);
        c.strokeStyle = "#9e734aa3";
        c.lineWidth = .27;
        c.setLineDash([.58, .45]);
        c.stroke();
        c.setLineDash([]);
        c.fillStyle = "#98643f";
        for (let rib = 0; rib <= 4; rib++)
            c.fillRect(.5, -20.4 + rib * 3.35, 4.9 - .22 * rib, .36);
        c.fillStyle = "#f9dfa4";
        for (let rib = 0; rib < 4; rib++)
            c.fillRect(.83, -20.07 + rib * 3.35, 2.8 - .17 * rib, .15);
        c.rotate(Math.PI / 2);
    }
    for (const [radius, fill] of [[2.4, "#422315"], [1.75, "#ae6836"], [.88, "#ffdc87"]]) {
        c.beginPath();
        c.arc(0, 0, radius, 0, 2 * Math.PI);
        c.fillStyle = fill;
        c.fill();
    }
}
