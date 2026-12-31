// Only the outermost samples carry a stronger tint. Ignore clipped edges
// at the top and bottom, where the map continues with a column offset.
export function territoryOpacity(at, owner, col, row, w, h, staggered = false) {
    const i = row*w + col;
    const left = col ? i-1 : i+w-1, right = col+1 < w ? i+1 : i-w+1;
    const diagonal = row & 1 ? left : right;
    const border = at(left) !== owner || at(right) !== owner ||
        (row > 0 && (at(i-w) !== owner || (staggered && at(diagonal-w) !== owner))) ||
        (row+1 < h && (at(i+w) !== owner || (staggered && at(diagonal+w) !== owner)));
    return border ? .60 : .28;
}

// Building.Type numbers are also used by the recorded territory map.
export function siteLayer(type) {
    if (type === 24) return 3;
    if (type === 10) return 2;
    return posts[type] ? 1 : 0;
}

// Distinct silhouettes even at phone size: overhanging roof, lookout, twin towers.
const posts = {
    240: [[-1.25,-.85],[-1.05,-1.14],[1.25,-.3],[1.07,.04],[.36,-.2],[.9,.8],[1.18,.8],[1.18,1.1],[-1.1,1.1],[-1.1,.8],[-.78,.8],[-.12,-.43]],
    11: [[-.74,.78],[-.74,-.12],[-1,-.12],[0,-.98],[1,-.12],[.74,-.12],[.74,.78]],
    21: [[-.62,1],[-.62,-.24],[-.88,-.4],[-.88,-1],[-.36,-1],[-.36,-.65],
        [.36,-.65],[.36,-1],[.88,-1],[.88,-.4],[.62,-.24],[.62,1]],
    22: [[-1.12,.8],[-1.12,-.9],[-.45,-.9],[-.45,-.2],[.45,-.2],[.45,-.9],[1.12,-.9],[1.12,.8]]
};

// The centre always stays on the map vertex used for notifications.
export function drawMapSite(ctx, x, y, type, color, r, stroke) {
    const layer = siteLayer(type);
    ctx.beginPath();
    if (layer === 3) {
        ctx.moveTo(x-r,y+.76*r);
        for (const dx of [-1,-.22,.56]) {
            const top = y - r * (dx === -.22 ? 1 : .72);
            ctx.lineTo(x+dx*r,top);
            ctx.lineTo(x+(dx+.44)*r,top);
            ctx.lineTo(x+(dx+.44)*r,y-.1*r);
            if (dx < 0) ctx.lineTo(x+(dx+.78)*r,y-.1*r);
        }
        ctx.lineTo(x+r,y+.76*r);
    } else if (layer === 2) {
        ctx.rect(x-r,y-r,2*r,2*r);
    } else if (layer === 1) {
        for (const [dx,dy] of posts[type]) ctx.lineTo(x+dx*r,y+dy*r);
    } else {
        ctx.moveTo(x-r,y+r);
        ctx.lineTo(x-r,y-.3*r);
        ctx.lineTo(x,y-r);
        ctx.lineTo(x+r,y-.3*r);
        ctx.lineTo(x+r,y+r);
    }
    ctx.closePath();
    ctx.lineJoin = "round";
    ctx.lineWidth = stroke * (layer ? 3 : 1);
    ctx.strokeStyle = "#12251b";
    if (layer) ctx.stroke();
    ctx.fillStyle = color;
    ctx.fill();
    ctx.lineWidth = stroke;
    if (layer) ctx.strokeStyle = layer === 1 ? "#fff5dc" : "#ffd169";
    ctx.stroke();
    if (layer === 3 || layer === 1) {
        ctx.fillStyle = "#12251b";
        if (type === 21) ctx.fillRect(x-.18*r,y-.28*r,.36*r,.7*r);
        else ctx.fillRect(x-.22*r,y+.12*r,.44*r,.68*r);
    } else if (layer === 2) {
        ctx.beginPath();
        ctx.moveTo(x-r,y+r); ctx.lineTo(x+r,y-r);
        ctx.moveTo(x-r,y-r); ctx.lineTo(x+r,y+r);
        ctx.stroke();
    }
}
