// A paused mine shows its miner asleep: seated on the ground, the back against
// the timber of the entrance, the helmet over the eyes. Same painted figure
// as every settler (painted-settler.js). Painted once.
import { brushes } from "./merchant.js";
import { paintedSettler, drawSleeper } from "./painted-settler.js";

const id = Symbol("sleeping miner"), cell = 24, density = 5, breaths = 8;

// Seat at (0,0), painted with the back to the left. The atlas mirrors it:
// the miner leans to the right, against the rock beside the entrance.
function sleeper(c, figure, phase) {
    const {stroke,ink} = brushes(c);
    // The pickaxe rests against the same post.
    c.save();
    c.translate(-1.2,0);
    c.scale(.78,.78);
    stroke("M-8 .2L-5.8-10.6",ink,1.25);
    stroke("M-8 .2L-5.8-10.6","#a8672f",.8);
    stroke("M-9.6-9.3Q-5.9-12.5-2.5-9.9",ink,1.55);
    stroke("M-9.6-9.3Q-5.9-12.5-2.5-9.9","#aebcc6",.95);
    stroke("M-8.8-9.85Q-5.9-12.1-3.8-10.7","#f1f7f8",.28);
    c.restore();
    drawSleeper(c,figure,breath(phase));
}

const breath = phase => (1 - Math.cos(phase * 2 * Math.PI)) / 2;

function atlas(texture, figure) {
    const canvas = document.createElement("canvas"), size = cell * density;
    canvas.width = size * (breaths + 3);
    canvas.height = 2 * size;
    const g = canvas.getContext("2d",{willReadFrequently:true});
    for (let i = 0; i < breaths; i++) {
        g.setTransform(-density,0,0,density,i * size + 13 * density,19 * density);
        sleeper(g,figure,i / breaths);
        // The tunic carries the colour of the realm.
        g.setTransform(-density,0,0,density,i * size + 13 * density,size + 19 * density);
        drawSleeper(g,figure,breath(i / breaths),true);
    }
    const {shape,oval} = brushes(g);
    g.setTransform(density,0,0,density,(breaths + 1.5) * size,12 * density);
    const letter = "M-3.6-4.1H3.8V-2.2L-.6 2.3H3.8V4.4H-4V2.5L.5-2H-3.6Z";
    shape(letter,"#fff8df",1.5);
    g.setTransform(density,0,0,density * .3,(breaths + 2.5) * size,12 * density);
    const shade = g.createRadialGradient(0,0,0,0,0,11);
    shade.addColorStop(0,"#1d1410c0");
    shade.addColorStop(1,"#1d141000");
    oval(0,0,11,11,shade);
    texture(id,canvas.width,canvas.height,density,g.getImageData(0,0,canvas.width,canvas.height).data);
}

// Three letters rise one after another, grow and fade. x, y, depth, seconds, colour.
export function createNap(texture, draw, sheets) {
    let ready = false, batch = new Float32Array(96);
    return (zoom, height, bytes) => {
        if (!ready) {
            const figure = paintedSettler(sheets,3,"Hungry");
            if (!figure) return;
            atlas(texture,figure);
            ready = true;
        }
        const data = new Float32Array(bytes.slice().buffer);
        if (batch.length < data.length / 5 * 96) batch = new Float32Array(data.length / 5 * 96);
        let n = 0;
        const quad = (column, x, y, w, h, depth, alpha, rgb = 0xffffff, row = 0) => {
            batch.set([x,y,w,h,column * cell,row * cell,0,0,cell,cell,depth,0,
                (rgb >> 16) / 255,(rgb >> 8 & 255) / 255,(rgb & 255) / 255,alpha],n++ * 16);
        };
        for (let i = 0; i < data.length; i += 5) {
            const [x,y,depth,time,color] = data.subarray(i,i + 5), size = cell * zoom;
            const left = x - 13 * zoom, top = y - 19 * zoom;
            if (color >= 0) {
                quad(breaths + 2,x - 12 * zoom,y - 11.6 * zoom,size,size,.039,1);
                const now = Math.floor(time / 3.6 % 1 * breaths);
                quad(now,left,top,size,size,depth,1);
                quad(now,left,top,size,size,depth,1,color,1);
            }
            for (let k = 0; k < 3; k++) {
                const t = (time / 3.6 + k / 3) % 1, s = (5.5 + 6.5 * t) * zoom;
                quad(breaths + 1,x + (.5 - 5 * t + Math.sin(t * 7) * .8) * zoom - s / 2,
                    y - (12 + 13 * t) * zoom - s / 2,s,s,depth + .0005,Math.min(1,t / .15,(1 - t) / .35));
            }
        }
        if (n) draw(id,n,height,batch.subarray(0,n * 16));
    };
}
