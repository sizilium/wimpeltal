import { localText } from "./locales.js";
// One fixed mark per player slot, so players are told apart without colour
// (item 9). The colours are Player.DefaultPlayerColors / Mission.PlayerColors:
// slot 0 is always the human (blue). Each slot keeps its shape everywhere.
// Marks are inline SVG on a 12-unit grid with a dark outline: sharp at 1x and
// 2x, readable on light and dark backgrounds.

const slots = [
    // [r,g,b], shape, colour names in de, en, it, fr, es, nl
    [[0,227,227], "circle",   ["Blau","Blue","Blu","Bleu","Azul","Blauw"]],
    [[207,99,99], "square",   ["Rot","Red","Rosso","Rouge","Rojo","Rood"]],
    [[223,127,239], "triangle", ["Violett","Purple","Viola","Violet","Violeta","Paars"]],
    [[239,239,143], "diamond",  ["Gelb","Yellow","Giallo","Jaune","Amarillo","Geel"]],
    [[88,205,87], "cross",    ["Grün","Green","Verde","Vert","Verde","Groen"]],
    [[255,147,45], "star",    ["Orange","Orange","Arancione","Orange","Naranja","Oranje"]],
    [[86,135,255], "shield", ["Königsblau","Royal blue","Blu reale","Bleu roi","Azul real","Koningsblauw"]],
    [[248,241,235], "crown", ["Elfenbein","Ivory","Avorio","Ivoire","Marfil","Ivoor"]]
];
const shapeNames = {
    circle:   ["Kreis","circle","cerchio","cercle","círculo","cirkel"],
    square:   ["Quadrat","square","quadrato","carré","cuadrado","vierkant"],
    triangle: ["Dreieck","triangle","triangolo","triangle","triángulo","driehoek"],
    diamond:  ["Raute","diamond","rombo","losange","rombo","ruit"],
    cross:    ["Kreuz","cross","croce","croix","cruz","kruis"],
    star:     ["Stern","star","stella","étoile","estrella","ster"],
    shield:   ["Schild","shield","scudo","bouclier","escudo","schild"],
    crown:    ["Krone","crown","corona","couronne","corona","kroon"]
};
// Plain shapes, no <path>: chart tests count the chart's own <path> lines.
const shapes = {
    circle:   ["circle",  {cx:6, cy:6, r:4.6}],
    square:   ["rect",    {x:1.9, y:1.9, width:8.2, height:8.2}],
    triangle: ["polygon", {points:"6,1.1 10.9,10.2 1.1,10.2"}],
    diamond:  ["polygon", {points:"6,.8 11.2,6 6,11.2 .8,6"}],
    cross:    ["polygon", {points:"4.4,1.4 7.6,1.4 7.6,4.4 10.6,4.4 10.6,7.6 7.6,7.6 7.6,10.6 4.4,10.6 4.4,7.6 1.4,7.6 1.4,4.4 4.4,4.4"}],
    shield:   ["polygon", {points:"1.5,1.1 10.5,1.1 10.5,6.5 9,9 6,11.4 3,9 1.5,6.5"}],
    crown:    ["polygon", {points:".5,2 3.5,5.4 6,.6 8.5,5.4 11.5,2 10,10.3 2,10.3"}],
    star:     ["polygon", {points:"6,.6 7.7,4 11.5,4.5 8.7,7.1 9.4,10.9 6,9.1 2.6,10.9 3.3,7.1 .5,4.5 4.3,4"}]
};
// Line styles for charts, in screen pixels (non-scaling strokes).
const dashes = ["", "7 3", "2 3", "9 3 2 3", "4 4", "7 2 2 2 2 2", "12 4", "2 2 5 2"];

// A slot number, or a colour "rgb(r,g,b)" / [r,g,b] that is matched to the
// nearest slot colour (charts and setup only know the colour).
export function playerSlot(value, fallback = 0) {
    if (Number.isInteger(value)) return ((value % slots.length) + slots.length) % slots.length;
    const rgb = Array.isArray(value) ? value : String(value ?? "").match(/\d+/g)?.slice(0,3).map(Number);
    if (!rgb || rgb.length < 3) return playerSlot(fallback);
    let best = 0, distance = Infinity;
    slots.forEach(([c], i) => {
        const d = (c[0]-rgb[0])**2 + (c[1]-rgb[1])**2 + (c[2]-rgb[2])**2;
        if (d < distance) { distance = d; best = i; }
    });
    return distance < 2400 ? best : playerSlot(fallback);
}

// Screen-reader text, e.g. "Blue, circle".
export function playerMarkText(value) {
    const [, shape, colours] = slots[playerSlot(value)];
    return localText(...colours) + ", " + localText(...shapeNames[shape]);
}

export function playerDash(value) { return dashes[playerSlot(value)]; }

// <svg class="player-mark"> filled with the slot colour. With label=true it
// carries its own name (role img); otherwise it is decorative and the caller
// puts playerMarkText() into the control's accessible name.
export function playerMark(value, {label = false, color} = {}) {
    const slot = playerSlot(value);
    const [rgb, shape] = slots[slot];
    const ns = "http://www.w3.org/2000/svg";
    const svg = document.createElementNS(ns, "svg");
    svg.setAttribute("viewBox", "0 0 12 12");
    svg.setAttribute("class", "player-mark");
    svg.dataset.mark = shape;
    svg.dataset.slot = String(slot);
    if (label) {
        svg.setAttribute("role", "img");
        svg.setAttribute("aria-label", playerMarkText(slot));
    } else svg.setAttribute("aria-hidden", "true");
    svg.setAttribute("focusable", "false");
    const [tag, attributes] = shapes[shape];
    const path = document.createElementNS(ns, tag);
    for (const [name, value] of Object.entries(attributes)) path.setAttribute(name, String(value));
    path.setAttribute("fill", color ?? `rgb(${rgb.join(",")})`);
    path.setAttribute("stroke", "#10130f");
    path.setAttribute("stroke-width", "1.1");
    path.setAttribute("stroke-linejoin", "round");
    path.setAttribute("paint-order", "stroke");
    if (shape === "square" || shape === "cross") path.setAttribute("shape-rendering", "crispEdges");
    svg.append(path);
    return svg;
}

// Inline style so the mark works without a stylesheet of its own.
if (!document.getElementById("player-mark-style")) {
    const style = document.createElement("style");
    style.id = "player-mark-style";
    style.textContent = ".player-mark{width:1em;height:1em;flex:none;overflow:visible;vertical-align:-.12em}";
    document.head.append(style);
}
