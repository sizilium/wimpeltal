// Two painted busts shared by the post, attack preview and workshop.
// A single decoded sheet, no game-atlas slot and no per-frame pixel work.
const portraits = new Image();
const version = JSON.parse(document.getElementById("full-art")?.textContent || "{}")["bow-portraits.webp"];
portraits.src = new URL("bow-portraits.webp" + (version ? "?art=" + version : ""),document.baseURI);
export const portraitsReady = portraits.decode().catch(() => false);

// Retain the directional heads, boots and armour before the full paintings
// are released. All drawing here happens when baking the two pose sheets.
let boot, helmet, shoulder;
const faces=[], craftsmen=[];
function detail(image, width, height, x, y, w, h, outline) {
    const tile=document.createElement("canvas");
    tile.width=w; tile.height=h;
    const c=tile.getContext("2d");
    c.translate(-x,-y);
    c.clip(new Path2D(outline));
    c.drawImage(image,0,0,width,height);
    return tile;
}
export function retainWorkerArt(sheets) {
    const source=sheets[11]?.image;
    if(!source) return;
    boot=detail(source,800,990,397,258,63,57,"M399 260Q416 268 437 258L440 284Q458 284 458 304Q441 322 399 303Z");
    helmet=detail(source,800,990,339,665,103,94,"M341 756L349 731Q346 692 376 671Q415 662 432 708L440 723Q398 721 351 756Z");
    shoulder=detail(source,800,990,325,767,57,50,"M326 805Q341 757 365 771Q383 781 378 809L372 817Z");
    // Keep the entire turn of the painted head, from hairline to chin.
    // Split the fabric at its actual seam so team dye never covers the face.
    const turn=sheets[19]?.image;
    function head(index,image,w,h,x,y,width,height,seam) {
        if(!image) return;
        const mask = new Path2D(seam);
        const tile=document.createElement("canvas");
        tile.width=width; tile.height=height;
        const ctx=tile.getContext("2d");
        ctx.drawImage(image,-x,-y,w,h);
        const cloth=ctx.getImageData(0,0,width,height),d=cloth.data;
        for(let v=0;v<height;v++) for(let u=0;u<width;u++) {
            const p=(u+v*width)*4;
            if(!ctx.isPointInPath(mask,u+x,v+y)) {d[p+3]=0;continue;}
            const l=Math.max(16, Math.min(255,(d[p]*.45+d[p+1]*.55)*1.32-54));
            d[p]=d[p+1]=d[p+2]=l;
        }
        ctx.save();
        ctx.translate(-x,-y);
        ctx.clip(mask);
        ctx.clearRect(x,y,width,height);
        ctx.restore();
        const dye=document.createElement("canvas");
        dye.width=width; dye.height=height;
        dye.getContext("2d").putImageData(cloth,0,0);
        faces[index]={tile,dye};
    }
    head(0,turn,1440,1080,1192,360,144,135,"M1192 360h144v139h-144Z");
    head(1,source,768,768,586,260,113,96,"M586 260H699V315L672 291Q657 329 605 332L586 344Z");
    head(2,turn,1440,1080,826,363,137,132,"M826 363H963V414L941 389Q923 452 868 475L826 466Z");
    head(3,source,768,768,64,259,106,91,"M64 259H170V297L149 279Q130 307 98 327L74 331L64 318Z");
    head(4,source,768,768,314,260,116,94,"M314 260H430V313L418 294L395 282Q369 295 351 329L314 332Z");
    head(5,turn,1440,1080,117,362,147,132,"M117 362H264V418L238 389Q204 390 163 461L117 454Z");
    head(6,turn,1440,1080,463,362,159,132,"M463 362H622V431L591 445L580 419L543 392L511 414L488 449L463 451Z");
    for(const [i,x] of [70,339,620].entries()) {
        const head=detail(source,800,990,x,6,110,123,
            "M"+x+" 6h110v123h-110Z");
        const ctx=head.getContext("2d"), p=ctx.getImageData(0,0,110,123);
        for(let y=0;y<123;y++) for(let u=0;u<110;u++) {
            const k=(y*110+u)*4, d=p.data;
            if(d[k+2]>d[k]) d[k+3]=0;
            if(y<84-u*.43 && d[k+2]>68) {
                d[k]*=.61;d[k+1]*=.69;d[k+2]*=.37;
            }
        }
        ctx.putImageData(p,0,0);
        craftsmen.push(head);
    }
}
export function workerFace(c,angle,hood=false) {
    const i=Math.round(angle*6/Math.PI)+3;
    const head=faces[i] ?? faces[i<3?1:4];
    if(!head) return false;
    const width=[7.84,7.88,7.69,7.66,7.94,7.7,8.05][i];
    const left=[-3.92,-4.04,-3.62,-3.54,-3.91,-3.88,-4.05][i];
    c.drawImage(hood ? head.dye : head.tile,left,-16.92,width,7.31);
    return true;
}
export function makerHead(c,angle,bench) {
    const image=craftsmen[angle<-.65?2:angle>.36?1:0];
    if(!image) return false;
    c.save();
    // Pivot at the collar so the chin still meets the resting hand.
    c.translate(0,1.08);
    if(bench) c.rotate(.15);
    c.drawImage(image,-2.61,-4.78,5.3,5.92);
    c.restore();
    return true;
}
export function leatherBoot(c,x,y,dx) {
    if(!boot) return false;
    c.drawImage(boot,x-1.27,y-1.76,2.65+.73*dx,2.83);
    return true;
}
export function steelCap(c,rear) {
    if(!helmet) return false;
    c.save();
    c.translate(0,-14.7);
    c.rotate(rear ? .37 : .22);
    c.drawImage(helmet,-4.1,-3.42,8.14,5.42);
    c.restore();
    return true;
}
export function pauldron(c) {
    if(!shoulder) return false;
    c.drawImage(shoulder,-1.99,-1.85,3.99,3.5);
    return true;
}

// The same painted face stays visible under the rank equipment. Keep the
// hood and scarf as team cloth even when the shoulders are fully plated.
function rankEquipment(c,rank) {
    const steel=rank===2;
    const edge="#35201c";
    const metal=["#39434a","#718591","#e4ecdf","#a7b3b1","#525f69","#313540","#acb2aa"];
    const leather=["#482315","#8d4927","#e39c54","#98512a","#63331d","#392016","#a06736"];
    function wash(x,y,u,v,colors) {
        const g=c.createLinearGradient(x,y,u,v);
        colors.forEach((color,i)=>g.addColorStop(i/(colors.length-1),color));
        return g;
    }
    function path(d,fill,line=edge,w=1.6) {
        const p=new Path2D(d);
        if(fill) { c.fillStyle=fill; c.fill(p); }
        c.lineWidth=w; c.strokeStyle=line; c.stroke(p);
    }
    function stud(x,y,r=1.6) {
        c.beginPath(); c.arc(x,y,r,0,Math.PI*2);
        c.fillStyle="#ce8b3c"; c.fill(); c.strokeStyle=edge; c.lineWidth=1; c.stroke();
        c.beginPath(); c.arc(x-.3,y-.56,r*.52,0,Math.PI*2);
        c.fillStyle="#ffedb0"; c.fill();
    }
    c.save();
    c.lineJoin=c.lineCap="round";
    if(steel) {
        path("M28 42Q28 4 63 1Q80-1 88 12L84 17Q58 20 34 48Z",wash(31,15,85,34,metal));
        path("M39 31Q43 10 62 3Q44 13 44 31",null,"#f7f6d8",1.3);
        path("M55 21Q59 7 68 2L72 3Q65 9 63 20Z","#a7b3b1",edge,1);
        path("M32 30Q46 18 63 15",null,"#fff9ce",1);
    }
    const band=steel?"M24 39Q47 11 86 10L92 15Q50 20 29 49Z":
        "M31 38Q49 12 83 11L86 16Q54 18 34 46Z";
    path(band,wash(33,38,77,10,steel?metal:leather));
    path(steel?"M27 39Q52 12 86 12":"M33 38Q54 14 82 12",null,"#f7c572",1.15);
    const temple=steel?"M31 42L44 30L42 52L34 57Z":"M34 40L42 32L40 48L35 53Z";
    path(temple,wash(31,40,44,40,steel?metal:leather));
    for(const [x,y] of [[37,37],[47,28],[59,21.5],[72,16.3]]) stud(x,y,1.4);
    // Overlapping lames follow the angle of the painted shoulder and strap.
    c.beginPath(); c.roundRect(5,86,111,40,13); c.clip();
    const layers=steel?3:2;
    for(let i=layers-1;i>=0;i--) {
        c.save(); c.translate(-1.6*i,7*i);
        path("M8 116Q16 90 40 93Q54 95 59 112Q33 102 8 116Z",
            wash(10,106,60,101,steel?metal:leather),edge,2);
        path("M12 112Q31 102 56 109",null,steel?"#fbe5a0":"#ffba61",1);
        if(i===0) {
            path("M16 104Q32 86 50 100",null,steel?"#ffffeb":"#f5bb7d",1.5);
            for(const [x,y] of [[18,107],[34,103],[50,105]]) stud(x,y);
        }
        c.restore();
    }
    c.restore();
}

export function bowFace(index, team, rank=0) {
    const icon = document.createElement("canvas");
    icon.width = icon.height = 128;
    const ctx = icon.getContext("2d",{willReadFrequently:!!team});
    function paint() {
        if (!portraits.naturalWidth) return;
        const half = portraits.naturalWidth/2;
        ctx.imageSmoothingQuality = "high";
        ctx.drawImage(portraits,index*half,0,half,portraits.naturalHeight,0,0,128,128);
        if (!team) return;
        // Only the turquoise hood carries the player's colours. Keep the
        // printed folds, hair, fletchings and the leather shoulder in place.
        const pixels = ctx.getImageData(0,0,128,128);
        ctx.fillStyle = team;
        ctx.fillRect(0,0,1,1);
        const colour = ctx.getImageData(0,0,1,1).data;
        const d = pixels.data;
        for (let i=0;i<d.length;i+=4) {
            const r=d[i], g=d[i+1], b=d[i+2];
            const tint=Math.min(1,(Math.min(g,b)-r-3)/24);
            const pixel = i/4;
            if (!d[i+3] || tint<=0 || (pixel<41*icon.width && pixel%icon.width>68)) continue;
            const shade=(g+b)/340;
            for(let k=0;k<3;k++) {
                const v=shade<1 ? shade*colour[k] : colour[k]+(255-colour[k])*(shade-1)*2;
                d[i+k]+=(v-d[i+k])*tint;
            }
        }
        ctx.putImageData(pixels,0,0);
        if (!index && rank) rankEquipment(ctx,rank);
    }
    if (portraits.complete && portraits.naturalWidth) paint();
    else portraitsReady.then(paint);
    return icon;
}
