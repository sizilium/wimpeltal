// Silhouettes and cloth colours follow the profession portraits. Each small
// layer is baked into the worker atlas once. Sleeves retain the team colour.
const trades = {
    Fell:      ["knit",  "#fb6045","#a71718","#652022","#ead2a0"],
    CutStone:  ["flat",  "#aea7bd","#4a4256","#d1b584","#514760"],
    Saw:       ["wrap",  "#fff0cb","#b99269","#8c4724","#f4dfbc"],
    Dig:       ["flat",  "#cf9050","#734221","#573420","#eab971"],
    Build:     ["wrap",  "#ffcf46","#cc720d","#8b431a","#ffd985"],
    Hungry:    ["lamp",  "#9fa6a5","#423c41","#513226","#ad8862"],
    Smelt:     ["wrap",  "#565560","#272432","#aa4f1e","#de8839"],
    FishRight: ["wide",  "#5fafe4","#193f82","#264078","#f7cb68"],
    Feed:      ["wide",  "#e29949","#925125","#617433","#a3af43"],
    Butcher:   ["wrap",  "#fa4b30","#9b211d","#fff2ca","#a2251e"],
    Sow:       ["straw", "#ffe685","#b87822","#88511f","#f8c45b"],
    Mill:      ["flat",  "#fff8d7","#be986c","#eccc99","#92562d"],
    Bake:      ["puff",  "#fffde6","#d9b995","#fff4d2","#c93428"],
    Trade:     ["wide",  "#f0b45f","#8f4d22","#6b3420","#e9b64c"],
    Forge:     ["wrap",  "#9a8192","#493449","#502824","#eb5540"]
};

export function tradeOutfit(trade, view) {
    const [kind, light, mid, vest, trim] = trades[trade];
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = 64;
    const c = canvas.getContext("2d", {willReadFrequently:true});
    const left = [2,3,4,8,9].includes(view);
    const rear = [4,5,9,10,11].includes(view);
    const axial = view === 7 || view === 10, side = view === 0 || view === 3;
    const ink = "#382017";
    c.setTransform(left ? -4 : 4, 0, 0, 4, 32, 8);
    c.lineJoin = c.lineCap = "round";
    function path(d, fill, stroke = ink, width = .28) {
        const shape = new Path2D(d);
        if (fill) { c.fillStyle = fill; c.fill(shape); }
        if (stroke) { c.strokeStyle = stroke; c.lineWidth = width; c.stroke(shape); }
    }
    function gradient(y,h,...colors) {
        const g = c.createLinearGradient(0,y,0,y+h);
        colors.forEach((color,i)=>g.addColorStop(i/(colors.length-1),color));
        return g;
    }
    // Chest piece and cross-straps sit inside the near arm, with the
    // neck opening displaced towards the forward shoulder.
    c.save();
    if (side) { c.translate(1.4,0); c.scale(.68,1); }
    else if (!axial) c.translate(rear ? -.65 : .6,0);
    const coat = gradient(8,5,ink,vest,vest,"#512f21");
    if (rear) {
        c.scale(axial ? .87 : .7,1);
        if (trade === "Fell" || trade === "Feed" || trade === "FishRight")
            path("M-2.6 8Q0 9 2.6 8L3.8 12.7Q0 13.5 -3.8 12.7Z",coat);
        else path("M-3.8 8.1L2.7 12.8H1L-4.6 9ZM3.8 8.1L-2.7 12.8H-1L4.6 9Z",vest);
    } else {
        const apron = ["Saw","Build","Bake","Forge","Butcher","Smelt","Mill"].includes(trade);
        path(apron ? "M-2.8 8L-1.2 9.6H1.7L2.6 8L3.4 8.7L2.4 10.3L2.9 13.2Q0 14 -2.5 13.2L-2.2 10L-3.7 8.8Z" :
            "M-3.5 8Q0 11 3.4 8L2.9 12.5L.6 13L.1 11.9L-.3 13L-2.9 12.6Z",coat);
        if (apron) path("M-1.9 12.8L-1.4 11M1.6 11L2 12.7",null,"#62291188",.27);
        else path("M0 9.6L.1 11.9M-.7 10.3L.9 10.9M-.7 10.9L.9 10.3",null,trim,.26);
        path("M-1.55 10v.2M1.8 10v.2",null,"#ffd977",.46);
    }
    if (trade === "Fell") {
        path("M-4.8 9Q-2.8 7 -1 8Q1 9 3.5 7.7L4.3 9L3.1 8.9L3 9.6L1.7 9.1L1 9.9L-.3 9.2L-1.7 9.8L-2 9.2L-3.7 9.8L-3.3 9Z",
            gradient(7.8,2,"#896349",trim,"#917355"));
        path("M-1 10.1V12.6M1.3 10V12.7M-2.2 11.4H2.5",null,"#bd3323",.72);
    } else if (["CutStone","Trade","FishRight","Feed","Bake","Hungry","Butcher","Forge"].includes(trade)) {
        path("M-4.3 8.8Q-3.9 7.4 -2 7.7Q1 8.6 3.6 7.6L4.2 8.9L1.3 10.1Q-1.3 9.1 -4.3 8.8Z",gradient(7.6,2.5,ink,trim,ink));
        path("M-2.9 8.3Q0 9.4 2.9 8.45",null,trim,.33);
    }
    if (trade === "Forge") {
        path("M-1.3 9.05L.3 9.2L2 8.8L.75 10.8Z",trim);
        const rivets = rear ? "M0 10.3v.15M-1.6 12v.1M1.6 12v.1" :
            "M-1.7 10.4v.15M1.8 10.4v.15M-1.7 12.4v.15M1.8 12.4v.15";
        path(rivets,null,"#271513",1);
        path(rivets,null,"#f9d88e",.56);
    }
    c.restore();
    // Follow the brow, leaving eyes and braids uncovered in profile.
    if (!axial) c.translate(rear ? -.55 : -.38,0);
    if (rear && !axial) c.scale(.93,1);
    const base = gradient(-1,6,mid,light,mid,ink);
    const edge = rear ? "Q1 6.8 -4.8 4.8" : axial ? "Q0 2.4 -4.8 3.7" : "Q.5 2.5 -4.8 4.8";
    const tip = rear ? "4.8 4.3" : axial ? "4.8 3.7" : "4.8 2.5";
    const crown = {
        puff:"M-4.8 4.8C-6.5 4 -6 1.2 -4.8 .85Q-4.4 -1.35 -2 -.75Q0 -2 1.8 -.75Q5.1 -1.4 5.4 1.6L",
        knit:"M-4.8 4.8Q-6.8 .75 -4.5 .65Q1 -2.85 3.8 .8L",
        flat:"M-4.8 4.8Q-6.4 2 -4.5 .65Q-1.7 -.98 2.2 .1Q5.8 .35 5.1 2L",
        wrap:"M-4.8 4.8Q-5.3 1.2 -3.3 .4Q1.4 -1.9 4 .96L"
    }[kind] || "M-4.8 4.8Q-4.8 -.72 -.5 -.69Q4.2 -.67 4.6 2.12L";
    if (kind === "wrap") {
        path("M-4.3 3.5Q-7.3 3.4 -6.85 5.7L-5.2 5L-6.2 7.5Q-3.6 7.4 -4.3 3.5Z",base);
    }
    path(crown + tip + edge + "Z",base);
    c.save();
    c.clip(new Path2D(crown + tip + edge + "Z"));
    if (kind === "knit" || kind === "puff") {
        for (let x=-4;x<=4;x+=kind==="knit" ? .76 : 1.7)
            path(`M${x} .1q-.66 1.2 0 3`,null,mid,.25);
    } else {
        path("M-4.5 3.2Q-3 1.15 .4 .5M-3.7 3.7Q-2.3 2.6 1.5 1.5",null,mid,.31);
        path("M-3.3 1.85Q-1.4 .18 .65 .24",null,light,.29);
    }
    c.restore();
    if (kind === "wide" || kind === "straw" || kind === "lamp") {
        const wide = kind !== "lamp";
        c.save();
        c.translate(0,rear ? 4 : axial ? 2.7 : 3.2);
        if (!axial) c.rotate(rear ? .08 : -.2);
        if (!wide) c.scale(.81,.72);
        path("M-4.8 -.2Q0 -1.45 4.5 -.5L4.8 .3Q0 -.4 -4.8 1Z",trim);
        path("M-7.3 1.3Q-6 -1.05 .4 -.48Q6.5 -.78 7.35 .38Q7.2 1.2 5.1 .75Q0 .01 -4.7 1.95Q-6.9 2.5 -7.3 1.3Z",gradient(-.5,2.7,light,mid,ink));
        if (kind === "straw")
            for (let x=-6;x<=5;x++) path(`M${x} ${.18-.085*x}l-.25 .5`,null,light,.21);
        c.restore();
        if (!wide && !rear) {
            c.translate(axial ? 0 : 3.6,1.55);
            path("M-1 1L-1 -.4L0 -1.4L1 -.46L1 1Z","#ffc142");
            path("M0 -.6V.45",null,"#fffbc4",.8);
        }
    } else {
        const band = rear ? "M-4.7 3.6Q0 5.4 4.8 3.3" : axial ? "M-4.7 3Q0 1.7 4.7 3" : "M-4.7 4Q-.4 1.8 4.7 1.8";
        path(band,null,ink,1.25);
        path(band,null,kind === "knit" ? "#d6271c" : mid,.88);
        path(band,null,light,.19);
        if (kind === "flat" && !rear)
            path(axial ? "M-4.7 3Q0 .6 4.7 3Q0 2.35 -4.7 3Z" : "M-.8 2.5Q4.6 .63 6.3 1.57L3.1 2.38Z",light);
        // The smelter keeps the amber glass pushed up on the head scarf.
        if (trade === "Smelt" && !rear) {
            c.translate(axial ? 0 : side ? 2.55 : 1.7,1.08);
            if (!axial) c.rotate(-.17);
            for (const x of [-1.45,1.45]) {
                c.save(); c.translate(x,0);
                path("M0 -1.2A1.22 1.22 0 1 1 -.01 -1.2Z",gradient(-1,1.9,"#ffcb64","#b83808","#ff9125"),ink,.44);
                path("M-.65 -.35L-.4 -.64",null,"#fff4cf",.34);
                c.restore();
            }
        }
    }
    return c.getImageData(0,0,64,64).data;
}
