 // Pre-render cloth in world units. The pole never moves. A fold travels from
 // the hoist to the free end, with less projected length as it curls.
export function pennant(width, height, rgb, phase, depot = false) {
    const cv = document.createElement("canvas");
    cv.width = width * 4;
    cv.height = height * 4;
    const c = cv.getContext("2d");
    c.scale(4,4);
    drawPennant(c,height,rgb,phase,depot);
    return c.getImageData(0,0,cv.width,cv.height).data;
}

export function drawPennant(c,height,rgb,phase,depot = false) {
    const road = height === 20 || depot;
    c.translate(road ? 3 : 1.25,0);
    const angle = phase * Math.PI * 2;
    const tail = (depot ? 13.6 : road ? 11.1 : 9.6) - .92*Math.sin(angle+.3)**2;
    const pole = depot ? height-4.6 : road ? 15.4 : 13;
    c.lineCap = c.lineJoin = "round";
    function stroke(x,y,u,v,colour,size) {
        c.beginPath(); c.moveTo(x,y); c.lineTo(u,v);
        c.strokeStyle=colour; c.lineWidth=size; c.stroke();
    }
    stroke(0,1,0,pole,"#382017",1.65);
    stroke(0,1,0,pole,"#985522",.92);
    stroke(-.24,1,-.24,pole-.2,"#ffcd76",.28);
    stroke(0,.85,0,.95,"#422919",1.6);
    stroke(-.06,.71,-.06,.94,"#ffc64b",.95);
    const cloth = new Path2D();
    function point(s, lower) {
        const lift = s * (.97*Math.sin(6*s-angle) + .35*Math.sin(9*s-angle*2));
        const fall = 1.3*s + .8*Math.sin(s*Math.PI);
        const half = depot ? 4.75-.64*s : (road ? 3.35 : 2.65)*(1-s*(road ? 1 : .38));
        return [.28+tail*s,(depot ? 6.8 : road ? 5.42 : 4.6)+fall+lift+(lower ? half : -half)];
    }
    for (let i=0;i<=24;i++) cloth.lineTo(...point(i/24,false));
    if (depot) cloth.lineTo(...point(.74,true).map((v,i)=>i?v-4.27:v));
    else if (!road) cloth.lineTo(...point(.69,true).map((v,i) => i ? v-1.7 : v));
    for (let i=24;i>=0;i--) cloth.lineTo(...point(i/24,true));
    cloth.closePath();
    const fabric=c.createLinearGradient(.2,0,tail+.35,0);
    const channels=[rgb>>16 & 255,rgb>>8 & 255,rgb & 255];
    for (let i=0;i<=16;i++) {
        const s=i/16;
        const light = .81+.22*Math.cos(6*s-angle)+.09*Math.sin(12*s-angle*2);
        const color = channels.map(v=>Math.min(255,Math.round(v*light+Math.max(0,light-.84)*160)));
        fabric.addColorStop(s,"rgb("+color.join(",")+")");
    }
    c.fillStyle=fabric; c.fill(cloth);
    if (depot) {
        c.save();
        c.clip(cloth);
        const gold = c.createLinearGradient(0,0,tail,0);
        for(let i=0;i<=16;i++){
            const s=i/16, light=.5+.5*Math.cos(6*s-angle);
            gold.addColorStop(s,`rgb(${177+77*light},${94+121*light},${20+72*light})`);
        }
        c.strokeStyle=gold; c.lineWidth=2.45; c.stroke(cloth);
        // A small stone cairn worked into the cloth, following its travelling fold.
        const [x,y]=point(.39,false);
        c.translate(x,y+4.4);
        c.transform(1,.11+.19*Math.cos(2.34-angle),0,1,0,0);
        const line=(d,fill)=>{
            const path=new Path2D(d);
            c.lineWidth=.67;c.strokeStyle="#3c251c";c.stroke(path);
            c.fillStyle=fill;c.fill(path);
        };
        line("M-3.7 2.45L-3.28 .5L-1.55 -.04L-.1 .56L.14 2.48Z","#ffdf91");
        line("M0 2.46L.19 .31L2.32 .07L3.46 1L3.89 2.39Z","#fff1bb");
        line("M-2.04 -.1L-1.6 -1.92L-.24 -2.78L1.4 -2.13L2.03 -.25Z","#fff5ce");
        c.restore();
        for(const y of [1.86,11.72,17.6]) stroke(-.67,y,.66,y,"#4c2b19",1.28);
        for(const y of [1.7,11.55,17.42]) stroke(-.7,y,.46,y,"#ffda74",.66);
    }
    c.lineWidth=.42; c.strokeStyle="#271827cf"; c.stroke(cloth);
    for (let i=1;i<=22;i++) {
        const [a,b]=point((i-1)/24,false), [x,y]=point(i/24,false);
        stroke(a,b+.34,x,y+.34,road?"#fff8dc99":"#ffe287d9",.27);
    }
    for (const y of [2.2,depot ? 11.4 : road ? 8.5 : 7]) stroke(-.34,y,.43,y,"#ffe69d",.44);

}

// Seven stationary poses shared across teams and every fold of the banner.
export function depotRack(width,height,stones) {
    const cv=document.createElement("canvas");
    cv.width=width*4; cv.height=height*4;
    const c=cv.getContext("2d");
    c.scale(4,4);
    c.lineJoin=c.lineCap="round";
    const shape=(d,fill,outline=0)=>{
        const p=new Path2D(d);
        c.fillStyle=fill; c.fill(p);
        if(outline) {c.strokeStyle="#372319"; c.lineWidth=outline; c.stroke(p);}
    };
    c.fillStyle="#32190866"; c.beginPath(); c.ellipse(8,10.6,7.8,2.25,0,0,2*Math.PI); c.fill();
    shape("M.52 9.52L2.28 7.4L15.4 7.4L14 10.66L.52 10.66Z","#72401f",.58);
    shape("M1.42 8.68L2.21 7.62H15.03L14.42 8.62Z","#ce9350");
    for(const [x,y,r] of [[3.35,9.97,-.09],[7.64,9.81,.06],[12.07,9.9,-.04],
        [5.57,7.41,.08],[10.05,7.52,-.11],[7.65,4.96,.04]].slice(0,stones)) {
        c.save(); c.translate(x,y); c.rotate(r);
        shape("M-2.2 -.25L-2.1 -2.51L-.75 -3.4L1.41 -3.14L2.32 -2.08L2.17 -.27L.92 .22L-1.24 .13Z","#817673",.52);
        shape("M-1.96 -2.43L-.71 -3.18L1.27 -2.92L1.64 -2.39L.57 -1.91L-1.78 -1.98Z","#f5e3ba");
        shape("M-1.87 -1.95L.59 -1.78L.8 -.14L-1.75 -.4Z","#c2b8a6");
        shape("M.83 -1.81L1.92 -2.36L1.94 -.52L.98 -.19Z","#5d5150");
        c.restore();
    }
    shape("M.56 9.54H14.35V11.25L.56 11.38Z","#955124",.56);
    shape("M.88 9.79H14V10.26H.88Z","#f9c479");
    for (const x of [1,12.1]) {
        c.fillStyle="#39261b"; c.fillRect(x,8.48,1.62,3.6);
        c.fillStyle="#bb783a"; c.fillRect(x+.27,8.62,1,3.12);
        c.fillStyle="#ffda89"; c.fillRect(x+.28,8.6,1.12,.55);
        c.fillStyle="#594035"; c.fillRect(x+.48,10.11,.51,.52);
    }
    return c.getImageData(0,0,cv.width,cv.height).data;
}
