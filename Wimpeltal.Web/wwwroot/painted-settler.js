// The settlers of the world are painted figures with a trade's clothes on top
// (WebAssets.Workers). Figures that are drawn by scripts use the same paintings,
// so that a merchant or a sleeping miner belongs to the same people.
import { tradeOutfit } from "./trade-outfit.js";

// Units of the painting. A figure is 21 high, its feet stand at (centre, ground).
// The world shows it at IWorkerPart.Scale.
export const scale = .62;
const cell = {width:20, height:24, centre:10, ground:22.6};
const density = 8, top = cell.ground - 21, hem = 15.3, hip = 14.3;

// Seven views from the back to the front: painting, width and clothes. The
// last column replaces the oblique paintings where the turning set is missing.
const views = [
    [19,3,12,10, 11,2,13], [19,2,10,11, 11,2,13], [11,2,13,5], [11,0,10,0],
    [11,1,13,1], [19,0,11,6, 11,1,13], [19,1,12,7, 11,1,13]];
const clothes = {2:5, 1:1, 0:0};

function layer(width = cell.width, height = cell.height) {
    const canvas = document.createElement("canvas");
    canvas.width = width * density;
    canvas.height = height * density;
    const c = canvas.getContext("2d",{willReadFrequently:true});
    c.imageSmoothingQuality = "high";
    c.scale(density,density);
    return [canvas,c];
}

// The paintings are released once the worker atlas is baked (finishWorkerArt).
// Keep the few figures the scripts need, including the two views at the bench.
const kept = new Map();
export function keepSettlers(sheets) {
    for (let view = 0; view < 7; view++) kept.set("Trade" + view,paintedSettler(sheets,view,"Trade"));
    kept.set("Hungry3",paintedSettler(sheets,3,"Hungry"));
    for (const view of [3,4]) for (const female of [false,true])
        kept.set("Forge" + view + (female ? "F" : ""),paintedSettler(sheets,view,"Forge",female));
}

// The body, its trade's clothes and a white mask of the tunic for the realm's colour.
export function paintedSettler(sheets, view, trade, female = false) {
    const key = trade + view + (female ? "F" : "");
    if (kept.has(key)) return kept.get(key);
    let [sheet,index,width,outfit,otherSheet,otherIndex,otherWidth] = views[view];
    if (!sheets[sheet]) [sheet,index,width,outfit] = [otherSheet,otherIndex,otherWidth,clothes[otherIndex]];
    const book = sheets[sheet];
    if (!book) return null;
    if (female) index += sheet === 19 ? 4 : 3;
    const [body,c] = layer();
    c.drawImage(book.image,...book.cells[index],cell.centre - width / 2,top,width,21);
    const pixels = c.getImageData(0,0,body.width,body.height), data = pixels.data;
    const [cloth,m] = layer(), mask = m.createImageData(body.width,body.height);
    for (let i = 0; i < data.length; i += 4) {
        const r = data[i], g = data[i + 1], b = data[i + 2];
        if (!data[i + 3] || b < 1.22 * r || b < 1.12 * g) continue;
        const shade = Math.min(255,b * 1.32 + 6);
        mask.data[i] = mask.data[i + 1] = mask.data[i + 2] = shade;
        mask.data[i + 3] = data[i + 3];
        data[i] = data[i + 1] = data[i + 2] = b * .8;
    }
    c.putImageData(pixels,0,0);
    m.putImageData(mask,0,0);
    const wear = document.createElement("canvas");
    wear.width = wear.height = 64;
    wear.getContext("2d").putImageData(new ImageData(new Uint8ClampedArray(tradeOutfit(trade,outfit)),64,64),0,0);
    // The clothes hide the tunic below them.
    m.globalCompositeOperation = "destination-out";
    m.drawImage(wear,cell.centre - 8,top - 2,16,16);
    return {body, cloth, wear, side:view === 3};
}

// Copy a band of rows: from, to on the figure; the same rows moved on the target.
function band(c, image, from, to, x, y, height = to - from, left = 0, right = cell.width) {
    c.drawImage(image,left * density,from * density,(right - left) * density,(to - from) * density,
        x + left,y,right - left,height);
}

function legs(c, body, feet, side) {
    const start = top + hip, end = cell.height, length = cell.ground - start;
    for (const [near,[dx,dy]] of feet.entries()) {
        // Seen from the side one boot hides the other: both use the whole leg.
        const [left,right] = side ? [0,cell.width] : near ? [cell.centre,cell.width] : [0,cell.centre];
        c.save();
        if (side && !near) c.filter = "brightness(.72)";
        for (let row = start; row < end; row += .25) {
            const part = Math.min(1,(row - start) / length), next = Math.min(1,(row + .25 - start) / length);
            const y = row + dy * part;
            band(c,body,row,row + .25,dx * part,y,Math.max(.27,.25 + dy * (next - part) + .03),left,right);
        }
        c.restore();
    }
}

// A walking or waiting figure. feet: offsets of the far and near boot.
export function drawSettler(c, figure, feet, bounce) {
    c.save();
    c.scale(scale,scale);
    c.translate(-cell.centre,-cell.ground);
    feet = feet.map(([x,y]) => [x / scale,y / scale]);
    bounce /= scale;
    legs(c,figure.body,feet,figure.side);
    band(c,figure.body,0,top + hem,0,-bounce);
    c.drawImage(figure.wear,cell.centre - 8,top - 2 - bounce,16,16);
    c.restore();
}

export function drawTunic(c, figure) {
    c.save();
    c.scale(scale,scale);
    c.translate(-cell.centre,-cell.ground);
    band(c,figure.cloth,0,top + hem,0,0);
    c.restore();
}

// The counter hides the boots and the free arms replace the hanging ones.
// Leave the sleeve caps in the painting and let the collar pivot with the head.
export function drawAtBench(c, figure, tunic = false) {
    c.save();
    c.scale(scale,scale);
    c.translate(-cell.centre,-cell.ground);
    band(c,tunic ? figure.cloth : figure.body,0,top + 12,0,0);
    if (!tunic) c.drawImage(figure.wear,cell.centre - 8,top - 2,16,16);
    c.restore();
}

// Seated on the ground with the back to the left, legs stretched out, the hat
// over the eyes. The seat is at (0,0). air: 0 to 1, one breath.
export function drawSleeper(c, figure, air, tunic = false) {
    const seat = top + hem - .6;
    c.save();
    c.scale(scale,scale);
    if (!tunic) for (const [lift,shade] of [[.3,.72],[.06,1]]) {
        c.save();
        c.translate(1.5,-1.5);
        c.rotate(-Math.PI / 2 + .14 - lift);
        c.translate(-cell.centre,-(top + hip));
        if (shade < 1) c.filter = `brightness(${shade})`;
        band(c,figure.body,top + hip,cell.height,0,top + hip);
        c.restore();
    }
    c.save();
    c.rotate(-.3 + .02 * air);
    c.scale(1 + .03 * air,1 + .015 * air);
    c.translate(-cell.centre,-seat);
    band(c,tunic ? figure.cloth : figure.body,0,top + hem,0,0);
    if (!tunic) {
        // Vest where it belongs, helmet tilted forward.
        const x = cell.centre - 8, y = top - 2, split = 9.4;
        c.drawImage(figure.wear,0,split * 4,64,64 - split * 4,x,y + split,16,16 - split);
        c.translate(cell.centre,top + 3);
        c.rotate(.26 - .05 * air);
        c.translate(-cell.centre + .5,-(top + 3) + 1.15);
        c.drawImage(figure.wear,0,0,64,split * 4,x,y,16,split);
    }
    c.restore();
    c.restore();
}
