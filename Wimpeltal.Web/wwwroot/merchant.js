// Drawing coordinates are in map units. The same small sheet supplies the
// construction panel, site portrait, hit mask and both world resolutions.
export function brushes(c) {
    c.lineJoin = c.lineCap = "round";
    const ink = "#39211c";
    function paint(path, fill, edge) {
        if (fill) {
            c.fillStyle = fill;
            c.fill(path);
        }
        if (edge) {
            c.strokeStyle = ink;
            c.lineWidth = edge;
            c.stroke(path);
        }
    }
    function shape(d, fill, edge = .34) {
        paint(new Path2D(d), fill, edge);
    }
    function stroke(d, color, width) {
        c.strokeStyle = color;
        c.lineWidth = width;
        c.stroke(new Path2D(d));
    }
    function oval(x, y, rx, ry, color, edge = 0, angle = 0) {
        const p = new Path2D();
        p.ellipse(x, y, rx, ry, angle, 0, 2 * Math.PI);
        paint(p, color, edge);
    }
    function wash(x, y, u, v, ...colors) {
        const g = c.createLinearGradient(x, y, u, v);
        colors.forEach((color,i) => g.addColorStop(i / (colors.length-1), color));
        return g;
    }
    return {ink, shape, stroke, oval, wash};
}

export function merchantSheet() {
    const image = document.createElement("canvas");
    image.width = 44 * 4;
    image.height = 40 * 4;
    const c = image.getContext("2d");
    c.scale(4,4);
    const {ink, shape, stroke, oval, wash} = brushes(c);
    // Deterministic grain on timber and slate, including the charred copy.
    let seed = 145;
    function grain() {
        seed = (Math.imul(seed,1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
    }
    function beam(x,y,u,v,w=1.8) {
        const path = `M${x} ${y}L${u} ${v}`;
        stroke(path,ink,w+.52);
        stroke(path,"#874221",w);
        c.save();
        c.translate(-.21,-.24);
        stroke(path,"#c37332",w*.56);
        stroke(path,"#ffca74",w*.15);
        c.restore();
        const length = Math.hypot(u-x,v-y);
        c.save();
        c.translate(x,y);
        c.rotate(Math.atan2(v-y,u-x));
        for(let i=0; i<length; i++)
            stroke(`M${grain()*(length-2)} ${(grain()-.5)*w*.8}l${.3+1.7*grain()} .06`,
                i%2?"#ffe2a3a6":"#602815a6",.14);
        if (length>9) {
            const knot=length*(.24+.49*grain());
            oval(knot,.17,.84,.24,"#743115");
            oval(knot,.14,.46,.11,"#dc883e");
            stroke(`M${knot-2.43} .08q1.96-.97 3.32 -.22`,"#723019a6",.16);
        }
        c.restore();
        for (const [i,j] of [[x,y],[u,v]]) oval(i,j,.28,.28,"#36231e");
    }
    const stone = wash(0,35,0,39,"#f2d6a7","#aea08c","#5b5053");
    // Limewashed front, recessed timber side wall and a shallow stone plinth.
    shape("M5 37V18L18 6L32 18V37Z",wash(0,16,0,35,"#854020","#ffe9b1","#dda665"),.7);
    shape("M32 37V17L41 11V31Z","#744126",.65);
    for(let i=0;i<6;i++)
        stroke(`M${33+i*1.39} ${35-i*.9}v-15`,"#a96939",.66);
    beam(40,15,40,30);
    beam(32,33,40,21,1.35);
    beam(5,18,5,35);
    beam(31.6,18,31.6,35);
    shape("M4 35H33L41 30V32.5L33 37.6H4Z",stone,.55);
    for(let i=0;i<8;i++) stroke(`M${5+i*4} 35l.2 2.4`,"#736154",.28);
    shape("M33 35L41 30V32.5L33 37.6Z","#594842",.35);
    // Door centre (25,38) is also the road and the door shader's pivot.
    shape("M19.8 37.5V26C19.8 18 30.2 18 30.2 26V37.5Z","#804023",.7);
    shape("M21.3 37.7V26C21.3 20.9 28.7 20.9 28.7 26V37.7Z",
        wash(21.4,22,26,37,"#361a16","#a25328","#763318","#482516"),.55);
    for (let i=0;i<35;i++) {
        const x=21.7+6.83*grain(), y=24.66+9.81*grain();
        stroke(`M${x} ${y}q-.24 .63 -.03 ${.42+1.63*grain()}`,
            i%2?"#f69b4e87":"#4e1e11ba",.15);
    }
    for (let i=0;i<3;i++) {
        const x = 23 + 1.87*i;
        stroke(`M${x} 23.5V37`,"#532716",.32);
        stroke(`M${x+.26} 24.1V36`,"#d78a44",.18);
    }
    for (const y of [27,34]) {
        stroke(`M21.5 ${y}h4`,"#302122",.97);
        stroke(`M21.5 ${y-.22}h3.7`,"#927760",.22);
        oval(24.9,y,.21,.21,"#efbe76");
    }
    oval(27.2,30.5,.78,.87,"#dda446",.4);
    oval(27,30.23,.33,.28,"#fff39a");
    shape("M20.5 37H30L29 39H18Z",stone,.48);
    stroke("M19 38H29","#fff2c6",.29);
    // High gable, sunlight on the bargeboards. Stagger each row of
    // scalloped blue tiles under the one above it.
    shape("M3 19L16 4.5L33 19Z",wash(14,8,14,18,"#9d5934","#fff0b7"),.5);
    beam(16,7,16,18);
    beam(5,18,31,18);
    beam(9,13,13.5,17.5,1.22);
    beam(22,12,18.9,17.5,1.22);
    shape("M16 5L26.6 .6L43 14.8L32 20Z","#112831",.8);
    c.save();
    c.clip(new Path2D("M16 5L26.6 .6L43.4 14.5L42.3 15.5L32 20Z"));
    for (let j=5; j>=0; j--) {
        const x = 16 + j*2.69, y = 5 + j*2.42;
        c.save();
        c.transform(1,-.43,1.1,1,x,y);
        for(let i=0;i<4;i++) {
            const u = i*2.73;
            const light = ["#6db4bf","#4d8fa1","#69a7b7"][(i+2*j)%3];
            shape(`M${u} -.16h2.72v2.51q-1.35 1.06-2.72 .04Z`,
                wash(0,.12,0,2.86,"#1b3745","#316980",light),.28);
            stroke(`M${u+.28} 2.39q.68 .38 1.58 .19`,"#badde1",.17);
            stroke(`M${u+.28} 1.95v-1.23`,"#85b4c599",.18);
            for(let k=0;k<4;k++) stroke(`M${u+.2+2.15*grain()} ${.27+grain()*1.6}l.02 .39`,
                k%2?"#dbeaea57":"#1838467a",.17);
        }
        c.restore();
    }
    c.restore();
    beam(2,20,16,5,2.5);
    beam(16,5,33,20,2.5);
    beam(33,20,42.3,15.5,1.75);
    beam(16,5,26.5,1.4,1.86);
    oval(16,5,1.52,1.52,"#b36826",.44);
    oval(15.74,4.8,.85,.8,"#ffd67a",.21);
    // A little round louvred window above the awning.
    oval(16,13.5,2.9,3,"#a65221",.55);
    oval(16,13.5,2.18,2.24,"#28191b",.3);
    for (const y of [12.4,13.5,14.6]) stroke(`M14.7 ${y}h2.6`,"#f6b64d",.42);
    // Brass scales on a bevelled hanging sign, clear of the threshold.
    beam(31,18,42,18,1.33);
    for(const x of [34,40]) stroke(`M${x} 18v4`,"#292023",.64);
    shape("M31.8 21L33 20.3H41L42.3 21V28L37 30L31.8 28Z",
        wash(33,21,36,30,"#fdcf67","#b27027","#704223"),.65);
    shape("M32.5 21.3H41.5V27.4L37 29L32.5 27.4Z","#22505a",.32);
    stroke("M37 22V27.7M35.5 27.7H38.5M34.3 23.4L39.7 22.7","#ffdf74",.52);
    for (const [x,y] of [[34.5,23.4],[39.45,22.7]]) {
        stroke(`M${x-1.13} ${y+2.52}l1.13 -2.52l1.13 2.52`,"#ffe08e",.28);
        shape(`M${x-1.38} ${y+2.3}h2.76q-1.38 2.48-2.76 0`,"#ffdb61",0);
    }
    // Recessed stall with jars, cloth bolts, fruit and a timber counter.
    shape("M4 20H18V35H4Z",wash(4,21,7,32,"#221619","#673019"),.5);
    for (let i=0;i<6;i++) {
        const x = 5 + 2.1*i;
        oval(x,28.7,1.29,2.4,["#9e5125","#bf8340","#847041"][i%3],.42);
        oval(x,27.2,.89,.33,"#f1ba68",.2);
        oval(x-.24,28.2,.33,.5,"#ffd78e");
    }
    beam(17.4,19,17.4,36,1.49);
    beam(3.3,22,3.3,36,1.6);
    shape("M2 31.7H18V37.3H2Z",wash(3,32,3,37,"#53271c","#af602f","#804520"));
    for (let i=0;i<7;i++) {
        const x=3+i*2.3;
        stroke(`M${x} 32v5`,"#633221",.47);
        stroke(`M${x+.32} 32v4.7`,"#dc9756",.23);
        stroke(`M${x+.92} 32q-.4 2 .1 3`,"#8f441e",.18);
    }
    beam(2,32,18,32,1.45);
    beam(2,37,18,37,1.33);
    for (const x of [2.6,9.8,17.3]) {
        stroke(`M${x} 32.22v4.64`,"#6d351f",.87);
        stroke(`M${x-.19} 32.39v4.35`,"#d98639",.31);
        for (const y of [32.28,36.88]) {
            oval(x,y,.39,.39,ink);
            oval(x-.06,y-.1,.21,.21,"#ffe1a2");
        }
    }
    for(let i=0;i<10;i++) {
        const x=4+i*1.4, y=30.75-(i%2)*.79;
        oval(x,y,1.04,.93,i<5?"#d6391b":"#8eb338",.29);
        oval(x-.27,y-.29,.34,.25,"#ffde74");
    }
    // The curved canvas overhang and its own shadow on the front sill.
    shape("M4 18H19Q18 22 19 25H1Z","#5e271b",.44);
    for(let i=0;i<7;i++) {
        const x=4+i*2.42, u=1+i*2.62;
        const fabric = i%2 ? ["#bc905f","#fff4c5","#ffe39d"] : ["#961f21","#fc7145","#c53320"];
        shape(`M${x} 18.5h2.46Q${x+1.5} 22 ${u+2.7} 24H${u}Q${x-.62} 21.2 ${x} 18.5`,
            wash(x,18,x,24,...fabric),.15);
        shape(`M${u} 24h2.64v1.48q-1.32 2.36-2.64 0Z`,
            wash(0,24,0,26.6,fabric[2],fabric[0]),.25);
    }
    stroke("M1 24H19.3","#ffce8d",.32);
    for (let i=0;i<7;i++) {
        stroke(`M${1.38+i*2.61} 24.3v.99q.65 1.15 1.7 .53`,"#fbe6988f",.22);
        stroke(`M${1.9+i*2.61} 23.66q1.33 -1.67 2.45 -4.7`,"#ffeb9e73",.22);
    }
    // One bound parcel and a coopered barrel beside the side wall.
    shape("M31.5 32L34 30H39L36.5 32V38H31.5Z","#bd7436",.46);
    shape("M36.5 32L39 30V36L36.5 38Z","#764025");
    stroke("M32 35.04H36.22M32 36.61H36.22M32 33.64H36.22","#773814",.25);
    stroke("M31.8 32.3H36.4M32 37.4H36.4M34.2 37.6V32L36.7 30.3","#ffe397",.5);
    shape("M37 31.6Q35.7 35 37 38Q39.6 39.4 42 38Q43.3 35 42 31.6Z",
        wash(36,34,42,34,"#85431f","#efa94c","#84411e","#4f2c1e"),.51);
    for (const y of [33,36.5]) {
        stroke(`M37 ${y}q2.4 1.54 5.15 .04`,"#392723",.93);
        stroke(`M37 ${y-.23}q2.4 1.54 5.15 .04`,"#b3afa3",.29);
    }
    oval(39.45,31.5,2.63,1.2,"#e1a355",.41);
    oval(39.45,31.45,1.92,.69,"#714323",.28);
    for (const [x,y] of [[5,37.7],[3,38],[1.8,36],[32,38],[34,38.5],[1.4,33.8],[36,38.7]]) {
        oval(x,y,.48,1,"#639231",.22,-.8);
        oval(x+.48,y-.27,.55,1.06,"#b2c937",.19,.38);
    }
    return {image,cells:[[0,0,image.width,image.height]]};
}
