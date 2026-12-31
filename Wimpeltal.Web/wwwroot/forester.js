// The hair and leaf-green cape sit on the existing head layer. The arm swing,
// braid, team-coloured tunic and boots come from the original walking frames.
export function foresterOutfit(view, woman) {
    const canvas = document.createElement("canvas");
    canvas.width = 64;
    canvas.height = 52;
    const c = canvas.getContext("2d");
    const left = [2,3,4,8,9].includes(view);
    const rear = view === 4 || view === 5 || view >= 9;
    const axial = view === 7 || view === 10;
    const profile = view === 0 || view === 3;
    const diagonal = view === 1 || view === 2;
    c.setTransform(left ? -4 : 4,0,0,4,32,4);
    c.lineJoin = c.lineCap = "round";
    function path(d, fill, edge = "#382014", width = .24) {
        const p = new Path2D(d);
        if (fill) { c.fillStyle = fill; c.fill(p); }
        if (edge) { c.lineWidth = width; c.strokeStyle = edge; c.stroke(p); }
    }
    function shades(y,h,...colors) {
        const g = c.createLinearGradient(0,y,0,y+h);
        colors.forEach((color,i)=>g.addColorStop(i/(colors.length-1),color));
        return g;
    }

    // A folded collar follows the near shoulder. Keep the moving wrist clear.
    c.save();
    if (!rear) { c.translate(0,2.25); c.scale(1,.8); }
    if (profile) { c.translate(-.35,0); c.scale(.77,1); }
    const clasp = rear ? 6 : axial ? 0 : diagonal ? 1.55 : 3.3;
    path("M-5.8 10.8Q-5.2 7.6 -2.6 6.8Q.2 8.3 2.7 6.8Q5.1 7.4 5.7 10.6Q3 10.2 1.1 11.6Q-2.4 10.5 -5.8 10.8Z",
        shades(7,4.3,"#436422","#7eb337","#355d1e"),"#203515");
    path("M-4.8 9Q-3.2 6.5 -2.1 6.7Q.4 7.65 2.5 6.85Q4 7 4.8 9.15Q2.5 9 1.1 10.2Q-1.8 8.8 -4.8 9Z",
        shades(6.8,3,"#284817","#91bf43","#517523"),"#263717");
    path("M-4.3 9.7Q-2.3 9.3 0 10.5M1.9 10.6Q3 9.6 4.5 9.65",null,"#b7d75f",.18);
    path("M-4.65 10.5L-3.21 9.69L-3.94 10.52ZM-3 10.4L-2 9.8L-2.38 10.53ZM4 10.4L3.2 9.88L3.46 10.39Z","#304719",null);
    if (!rear) {
        c.translate(clasp,9.5);
        path("M0 -1Q1.5 -.15 .6 .65Q-.15 1.25 -.7 .4Q-1 -.3 0 -1Z","#e6a738");
        path("M-.25 -.3L.12 .27",null,"#fff4ac",.34);
    }
    c.restore();

    // Sweep the locks around the brow, from profile through the two extra
    // three-quarter paintings to the straight rear view.
    c.save();
    if (diagonal) c.translate(-.75,0);
    if (rear && !axial) { c.translate(-.72,0); c.scale(.87,1); }
    const light = woman ? "#df7931" : "#ac5524";
    const mid = woman ? "#a04419" : "#733214";
    const ink = "#431e11";
    const hair = shades(0,6, mid,light,mid,ink);
    const brow = rear ? "Q4.6 6.4 2 6.6Q.9 7.7 -.3 6.8Q-2.2 7.4 -3.2 6.5Q-5.1 6.4 -5 4.4" :
        axial ? "Q4.8 6 3.5 4.1Q2.2 3.9 1.5 2.8Q.6 3.7 -.4 2.9Q-1.7 4.1 -2.6 3.6Q-3.8 6.7 -5 4.4" :
        profile ? "Q4.4 1.8 3.1 2.15Q2.6 3.15 1.5 3Q1.3 4.4 .2 4.4Q-.55 5.7 -1.25 5Q-3.5 6.7 -5 4.4" :
        "Q4.5 2.15 3.3 2.3Q2.4 3.3 1.45 2.85Q.35 4.15 -.7 3.7Q-1 5.2 -2.2 5Q-4.8 6.4 -5 4.4";
    const crown = "M-5 4.4Q-5.85 3 -4.3 2.3Q-4.4 .81 -3.03 1.03Q-2.61 -.38 -1.47 .24Q-.55 -.97 .32 -.33Q1.36 -.88 1.85 .2Q3.6 -.34 3.85 1.48";
    path(crown + (rear || axial ? "Q5.7 2.1 4.9 4" : "Q5.15 2.35 4 2.8") + brow + "Z",hair,ink,.37);
    const shine = woman ? "#ffb15a" : "#da873f";
    if (!woman) {
        path("M-3.85 3.58Q-4.03 2.36 -3 2.16Q-3.6 3.46 -2.47 3.53C-1.1 3.9 -1.16 1.87 -1.97 2.52Q-1.67 1.22 -.28 2Q.76 3.95 -1.43 4Q-2.76 5.45 -3.85 3.58Z",hair,ink);
        path("M.81 1.38C1 .1 2.95 .28 2.45 1.51Q3.48 .92 3.27 2.29Q2.72 1.74 1.91 2.52Q.78 2.72 .81 1.38",hair,ink);
        path("M-4.7 3Q-6 5.3 -4.4 5.2Q-4.7 6.6 -3.2 6.1Q-1.55 5.7 -2.3 4.6Q-2.85 4.1 -3.34 4.9Q-4.59 4.32 -4.7 3",hair,ink);
        path("M-4.53 5.05Q-3.88 5.62 -3.6 5.12M-2.98 4.8L-2.73 5.2",null,light,.26);
    }
    if (woman) path("M-4.7 3.3Q-3.2 3.7 -2.9 2.1Q-2.4 .8 -.8 1.2M-4 5Q-3.4 3.62 -2.1 3.2Q-.3 2.8 -.2 1.3M.1 2.8Q1.35 2.45 1.7 .7M1.65 2.65Q2.56 1.3 3.8 1.95",null,ink,.25);
    path("M-4.48 2.74Q-3.34 2.51 -3.3 1.74M-3.77 4.07Q-3.08 3.17 -2.29 2.8M-2.22 2.26Q-1.78 1.74 -1.1 1.7M-.65 2.83Q.54 2.23 .8 1.1M1.83 1.85Q2.58 1.06 3.08 1.48",null,shine,.24);
    if (axial || rear) {
        path("M2.6 2.42Q4.6 2.83 4.3 4.63Q3.5 4.05 3.21 3.35M3.76 1.98Q4.81 2.26 4.88 3.4",null,ink,.23);
        path("M3.12 2.15Q4.6 2.34 4.6 3.97",null,shine,.23);
    }
    if (rear) {
        path("M-4.4 5.5Q-2.35 5.75 -1.61 3.38M-2.75 6.4Q-.47 5.1 .52 3.05M-.65 6.65Q1.27 4.98 2 2.55M1.5 6.1Q3.11 4.95 3.58 3",null,ink,.28);
        path("M-3.65 4.96Q-2.64 4.3 -2.49 3.7M-1.74 5.03L-.76 3.82M.69 4.55L1.31 3.5M2.1 4.59L2.92 3.48",null,light,.28);
    }
    if (woman) {
        c.translate(axial && rear ? 0 : profile ? -2.54 : -3.55,5.7);
        path("M-2.1 1Q-2.3 -.88 -.7 -1.33Q1.62 -1.51 1.48 .62Q1.77 1.4 .56 2.3Q-1.3 2.57 -2.1 1Z",hair,ink);
        path("M-1.6 .2Q-1.3 -1.1 .1 -.95Q1.6 -.8 1.3 .35L.5 1.1Q1.6 1.85 .15 2.7Q-1.4 2 -.8 1.15Z",mid,ink);
        path("M-.82 .14Q-.36 .74 .64 .66M-.48 1.41L.48 2",null,light,.31);
        path("M0 .95Q-2.5 1.85 -2.25 -.1Q-.97 -.09 0 .95Q-.4 -1.5 1.35 -1.35Q1.58 .16 0 .95Z","#96ba36","#435b18");
    }
    c.restore();
    return canvas;
}

// Keep the original eyes, braid, beard and saplings. Borrow just the exposed
// hair from the woodcutter and sawyer paintings on the companion sheet.
export function drawForesterPortrait(c, sheets, sheet, x, y, width, height) {
    const woman = sheet === 15;
    const alternate = sheets[14];
    c.save();
    c.translate(x,y);
    c.scale(width/192,height/192);
    c.save();
    const outline = woman
        ? "M2 126Q18 125 19 111Q13 99 24 74L31 48L74 18L99 14L114 36L127 79L135 0H192V192H0Z"
        : "M0 116Q10 108 36 104L36 58L88 12L113 19L123 33L133 0H192V192H0Z";
    c.clip(new Path2D(outline));
    c.drawImage(sheets[sheet].image,...sheets[sheet].cells[7],0,0,192,192);
    c.restore();
    c.clip(new Path2D(woman
        ? "M0 0H149L120 72L114 41L102 26L86 17L77 25L59 38L53 61L36 76L37 85L30 81L23 77Q4 88 0 66Z"
        : "M0 0H147L124 38L102 24L87 21L75 39L65 58L64 80L56 90L52 115L31 106L18 68Z"));
    c.drawImage(alternate.image,...alternate.cells[woman ? 4 : 5],woman ? -42 : -21,0,192,192);
    c.restore();
}
