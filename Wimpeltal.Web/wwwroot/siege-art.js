import { brushes } from "./merchant.js";
import { timberKnight } from "./siege-people.js";
import { drawCutLog } from "./cargo.js";
import { scaffoldTimber } from "./scaffolds.js";
import { fieldStone, builderPose, waitingPose, paintBuilder, paintMachine, phase, release, releaseHeight, swivelTime, foldAlignment, takeOff } from "./siege-machine.js";

const {sin,cos,PI,abs,max,min}=Math;
const clamp=t=>max(0,min(1,t));
const lerp=(a,b,t)=>a+t*(b-a);
function chip(seed,n) {
    let v=Math.imul(seed*37+n+1,2654435761);
    v=Math.imul(v^(v>>>16),0x7feb352d);
    v=Math.imul(v^(v>>>15),0x846ca68b);
    return ((v^(v>>>16))>>>0)/4294967296;
}
const masonry=new Set([10,21,22,24,26]);
const timber=new Set([0,1,2,3,4,5,6,7,8,9,11,12,14,17,25,29,30]);
const material=kind=>masonry.has(kind)?"masonry":timber.has(kind)?"timber":"tile";

export function flight(angle,dx,dy,ax,ay,t) {
    const start=takeOff(angle);
    const lift=(36+.176*Math.hypot(dx,dy))*4*t*(1-t);
    return [lerp(start[0],dx+ax,t),lerp(start[1],dy+ay,t)-lift,lift];
}

// The shape follows the material. A broken arch leaves courses of stone,
// a roof exposes rafters and battens, a snapped fence exposes its rails.
// All fragments are fixed to the adjoining courses; there is no particle
// work on a settled building. Static facades stay cached until repair.
const tiles={
    slate:["#b3b1b6","#697082","#353c51","#232638"],
    clay:["#ffbd68","#db6633","#8f331b","#57251c"],
    green:["#dbbd57","#858533","#505722","#352e1c"],
    copper:["#ffd586","#cb773c","#80412a","#452728"]
};
const roofType={10:"slate",13:"clay",16:"clay",20:"slate",23:"copper",27:"green",28:"clay"};
function fracture(kind,landmark,x,floor) {
    if(landmark>=0)return [
        "slate","wall","clay","wall","wall","wall","slate","wall","slate","wall",
        "slate","slate","wall","wall","clay","wall","clay","slate","clay","clay",
        "oak","wall","wall","slate","wall","wall"
    ][landmark];
    if(kind===24&&floor>60)return "clay";
    if(kind===21||kind===22||kind===24||kind===26)return "wall";
    if(kind===12)return "straw";
    if(kind===18)return "brick";
    if(kind===11||kind===14||kind===17||kind===29||kind===30)return "oak";
    return roofType[kind]||"oak";
}

// Outer ends of splits, in map pixels from the building's own threshold.
// Choose timber joints, gables and stone courses rather than the bounding box.
const ends = [
    [], [-16,-2, 12,-28,15,-10], [-14,-6, 0,-25,16,-3], [-15,-7,9,-25],
    [-14,-3,4,-29,16,-6], [-15,-10,-7,-25,16,-4], [-19,-5,6,-34,17,-12],
    [-16,-4,-7,-24,12,-33,17,-8], [-13,-8,3,-29,15,-4], [-11,-4,1,-28,13,-9],
    [-21,-12,-11,-37,6,-4,23,-8], [-11,-6,-8,-22,11,-4,9,-24],
    [-20,-11,-5,-32,7,-6,21,-32], [-14,-15,1,-30,16,-6],
    [-11,-32,-8,-26,18,-36,16,-26], [-7,-6,-4,-38,11,-12],
    [-16,-12,0,-27,7,-4,18,-10], [-28,-4,-15,-2,22,-23,28,-5],
    [-15,-4,-3,-37,11,-10],[-13,-8,3,-29,15,-4],[-16,-9,-8,-33,14,-29,17,-5],
    [-11,-4,8,-8,-7,-43,9,-39],[-29,-6,-28,-48,0,-57,10,-26,23,-8,31,-42],
    [-17,-9,-2,-39,10,-7,17,-18],[-21,-3,-18,-50,-3,-38,7,-26,16,-13,34,-26,5,-60],
    [-11,-7,-4,-29,8,-5,14,-11],[13,-19,22,-22,39,-9,37,-20],
    [-16,-19,4,-37,8,-5,22,-6],[-18,-10,-6,-33,11,-4,18,-27],
    [-12,-14,2,-28,8,-4,16,-10],[-15,-3,-7,-22,6,-28,12,-6]
];
const landmarkEnds = [
    [-23,-11,-7,-52,9,-7,25,-18], [-14,-5,0,-45,12,-8,20,-19],
    [-18,-6,-12,-36,10,-45,17,-6],[-21,-7,0,-42,12,-7,22,-20],
    [-15,-7,-10,-56,9,-59,13,-8],[-30,-7,-23,-47,0,-54,22,-12,24,-51,34,-20],
    [-25,-11,-12,-46,11,-8,28,-25],[-25,-6,-20,-48,0,-39,16,-50,21,-8],
    [-21,-6,-9,-34,13,-9,22,-29],[12,-5,14,-17,31,-23,31,-10],
    [-19,-6,-12,-30,14,-47,17,-9],[-21,-6,-6,-39,12,-4,24,-25],
    [-26,-7,-9,-49,10,-6,23,-34],[-18,-7,-8,-45,8,-8,21,-24],
    [-23,-8,-10,-38,7,-7,24,-26],[-14,-6,-9,-50,9,-43,13,-8],
    [-21,-7,-10,-36,11,-44,21,-9],[-20,-7,-11,-35,3,-48,14,-5,23,-28],
    [-22,-6,-13,-41,7,-8,18,-34],[-20,-11,-10,-41,11,-18,24,-8],
    [-32,-26,-11,-6,-12,-15,-30,-12],[-21,-7,-8,-38,11,-9,23,-31],
    [-27,-6,-22,-47,4,-51,17,-7,29,-47],[-17,-6,-8,-46,11,-8,19,-39],
    [-22,-8,-13,-35,8,-48,19,-7],[-26,-7,-17,-44,7,-55,15,-6,27,-30]
];

export function paintFracture(c,kind,landmark,stage,x,y,r) {
    const points=landmark<0?ends[kind]:landmarkEnds[landmark];
    const seed=kind*67+landmark*113, keep=kind===24;
    const stone=landmark>=0||masonry.has(kind)||[4,5,6,7,8,15,18,23].includes(kind);
    const severity=stage-1;
    function trace(a,b,endX,endY,index,width,fork) {
        const dx=endX-a,dy=endY-b,len=Math.hypot(dx,dy);
        if(len<1)return;
        const steps=Math.max(2,Math.ceil(len/3.1)),path=new Path2D();
        let branch,tip;
        path.moveTo(a,b);
        for(let i=1;i<=steps;i++){
            const u=i/steps, n=index*107+i*9;
            const bend=(chip(seed,n)-.5)*min(len*.36,4.6);
            const px=a+dx*u-bend*dy/len,py=b+dy*u+bend*dx/len;
            if(i===steps) {
                tip=new Path2D();
                tip.moveTo(px,py);
                tip.lineTo(px+dx/steps*.83,py+dy/steps*.83);
            }
            path.lineTo(px-dx/steps*.48,py-dy/steps*.13);
            path.lineTo(px,py);
            if(i===Math.ceil(steps*.55))branch=[px,py];
        }
        c.lineJoin="bevel";c.lineCap="round";
        c.strokeStyle="#2b160f51";c.lineWidth=width*2.35;c.stroke(path);
        c.save();c.translate(-.32,.49);
        c.strokeStyle=stone?"#ffe1a98c":"#ffc4778c";c.lineWidth=width*1.14;c.stroke(path);
        c.restore();c.strokeStyle="#281c19";c.lineWidth=width;c.stroke(path);
        c.lineWidth=width*.43;c.stroke(tip);
        if(fork&&steps>=4){
            const s=index%3?1:-1;
            trace(...branch,branch[0]+.22*(dx-dy*s),branch[1]+.22*(dy+dx*s),123+index,width*.61,false);
        }
    }
    c.save();
    const wash=c.createRadialGradient(x,y,r*.23,x,y,r*2.35);
    wash.addColorStop(0,"#281709da");wash.addColorStop(.56,"#381a1338");wash.addColorStop(1,"#40170300");
    c.fillStyle=wash;c.fillRect(x-3*r,y-3*r,6*r,6*r);
    for(let n=0;n<points.length;n+=2) {
        // Stress spreads to the other towers, then up to the keep.
        if(keep && n>=6+stage*2 || kind===22 && n>=4+stage*2)continue;
        let a=x,b=y;
        if(keep&&n===8){a=16;b=-30;}
        if(keep&&n===10){a=16;b=-30;}
        if(keep&&n===12){a=-2;b=-39;}
        if(kind===22 && n>=6){a=-x;b=-28;}
        if(kind===22 && landmark===7 && n===0){a=-19;b=-28;}
        if(kind===22 && landmark===22 && n===0){a=-23;b=-29;}
        trace(a,b,points[n],points[n+1],n,(stone?.72:.62)+.088*severity,true);
    }
    if(keep){
        if(stage>=3)trace(6,-57,27,-50,32,.63+.09*severity,true);
        if(stage>=2)trace(16,-17,16,-47,18,1.12,true);
        if(stage>=3)trace(17,-32,33,-11,19,1.04,true);
        if(stage>=4)trace(6,-58,3,-83,20,1.25,true);
        if(stage>=5)trace(4,-69,21,-76,21,1.18,true);
    }
    function opening(a,b,size) {
        c.save();c.translate(a,b);
        paintBreach(c,kind,size,stage,-1,0,0,-b,landmark,a,0);
        c.restore();
    }
    opening(x,y,r*(stone?.60:.68)+min(severity,4)*.72);
    if(keep&&stage>=2)opening(16,-30,2.55+severity*.81);
    if(keep&&stage>=3)opening(5,-58,1.6+severity*.8);
    if(keep&&stage>=4)opening(30,-19,3.4+severity*.43);
    if(keep&&stage>=5)opening(-17,-11,3.25);
    if(keep&&stage>=6){trace(23,-7,35,-41,22,1.17,true);opening(29,-38,4.6);}
    if(keep&&stage>=7){trace(-12,-41,19,-48,23,1.21,true);opening(6,-77,5.6);}
    if(kind===22&&stage>=4){trace(x,-31,x,-5,28,1.18,true);opening(x,-12,4.3);}
    if(kind===22&&stage>=2)opening(-x,-28,stage*2.25);
    if(kind===22&&stage>=3)opening(1,-43,5.1);
    if(kind===21&&stage>=2)opening(-5,-15,3.15);
    if(kind===11&&stage>=2)opening(-9,-19,3.25);
    c.restore();
}

export function paintBreach(c,kind,r,damage,work,worker,team,floor,landmark,x,time) {
    const {stroke,shape,oval,wash}=brushes(c), {beam,peg}=scaffoldTimber(c,kind+landmark+1871);
    const seed=kind*17+landmark*57+32+x*13, random=i=>chip(seed,i), u=clamp(work/100);
    const type=fracture(kind,landmark,x,floor), tile=tiles[type];
    const stone=type==="wall"||type==="brick", side=x<0?-1:1;
    const stoneColors=type==="brick"?["#dda07a","#a25845","#7d4339","#4c2c29"]:
        kind===26?["#fff0bc","#c9aa7f","#a48566","#675148"]:
        ["#ffe6b5","#c7ac89","#988470","#665248"];
    c.save();
    c.scale(r/9,r/9);
    // Rotate roof rows with the pitch. Keep courses in towers almost level.
    c.transform(1,side*(tile?.17:stone?-.04:.065),tile?-.17*side:0,1,0,0);
    const rough=stone?"M-10-3L-8-3L-8-5L-4-5L-3-8L1-8L2-6L6-6L6-3L9-3L9 2L7 3L7 5L2 5L1 8L-4 8L-4 6L-8 5L-8 2L-10 2Z":
        tile?"M-10-5L-6-5L-6-7L1-8L2-6L7-6L7-3L10-2L9 4L5 4L3 7L-3 7L-4 5L-9 4Z":
        "M-10-5L-4-4L-4-7L4-7L4-5L9-5L9 4L6 4L6 6L-5 7L-5 4L-10 5Z";
    // Fine cracks start at neighbouring mortar joints. Outside edges are
    // shorter, so they cannot extend into the sky at a corner of a tower.
    if(stone)for(let i=0;i<5+damage;i++) {
        const angle=i*2.4+random(i)*.5;
        let a=cos(angle)*6,b=sin(angle)*5,d="M"+[a,b];
        for(let j=0;j<3;j++) {
            a+=cos(angle)*(2+random(51+6*i+j)*1.4);
            b+=sin(angle)*(1+random(31+j+i)*1.7);
            if(a*side>8 || b<-12 || b>floor*9/r-1)break;
            d+="l"+[.57*cos(angle),1.1*(j%2?1:-1)]+"L"+[a,b];
        }
        stroke(d,"#ffe6b04a",1.04); stroke(d,"#3a241ec9",.55);
    }
    shape(rough,wash(0,-7,1,8,"#251b18","#45322c","#81614b"),.48);
    c.save(); c.clip(new Path2D(rough));
    if(stone) {
        // Recessed running bond. A few lit courses become visible behind
        // a fractured outer skin, with a deep return along the broken edge.
        for(let j=0;j<7;j++) for(let k=-1;k<5;k++) {
            const a=-11+5*k+(j%2)*2.25,b=-9+j*2.67;
            c.fillStyle=["#473a35","#675343","#59463b"][(j+2*k+17)%3];
            c.fillRect(a,b,4.68,2.35);
            stroke("M"+[a,b+.14]+"h4.3","#aa8a65",.26);
        }
    } else {
        for(let i=-2;i<=2;i++)beam(i*4.5-2,-9,i*4.5+1,9,3.97,true);
    }
    const shade=c.createRadialGradient(2*side,2.5,1,1,-2,11);
    shade.addColorStop(0,"#23140e17");shade.addColorStop(.5,"#1a100eb0");shade.addColorStop(1,"#120a09f9");
    c.fillStyle=shade;c.fillRect(-11,-10,22,20);
    if(stone) {
        // Jagged lining inside the break, lighter on the sun-facing side.
        shape("M-10-6L-6-5L-5-2L-2-1L-5 2L-4 6L-8 7L-11 2Z",
            wash(-9,1,-3,0,stoneColors[3],"#917462","#50392d"),.29);
        if(damage>1)beam(-8*side,5,(-2+random(37)*5)*side,-7,1.39,true);
    } else {
        for(const j of [-1,1])beam(j*4.6-1.5,-9,j*4.6+1.5,8,1.68,j===side);
        beam(-10,1,8,-1,1.28,true);
    }
    if(u>.25)beam(-10,2,10,3,1.66);
    if(u>.52)beam(-10,-3,9,-3.5,1.8);
    c.restore();
    function block(a,b,w,h,turn=0,colors=stoneColors) {
        c.save();c.translate(a,b);c.rotate(turn);c.scale(w/4,h/3);
        shape("M-2-1L1.21-1.3L2-.58L1.73 1.22L-1.8 1.46Z",
            wash(0,-1,0,1.5,colors[1],colors[2],colors[3]),.29);
        shape("M-2-1L-1.34-1.71L1.72-1.86L1.21-1.3Z",colors[0],.18);
        shape("M1.21-1.3L1.72-1.86L2.48-.8L2.16 .9L1.73 1.22L2-.58Z",colors[3],.16);
        stroke("M-1.79-.87L1.19-1.14",colors[0],.2);
        c.restore();
    }
    if(stone) {
        const offsets=[[-7.7,-2.35],[-6.3,1.01],[-7,4],[-4.5,5.71],[-1.4,6.8],[2,5.63],[5.5,4.1],[7.86,1.38],[6.63,-2.17],[4.75,-5],[-3.05,-6.33]];
        for(const [i,[a,b]] of offsets.entries()) {
            if(i>7&&random(i+78)<.44)continue;
            block(a,b,2.48+1.68*random(i+20),1.97+1.1*random(i+71),(random(i+40)-.5)*(b>4?.9:.46));
        }
        for(let j=0;j<5+damage;j++)
            block(random(98+j)*9-4.5,3.48+random(j+142)*2.72,1.04+random(j+57)*1.53,1.16,random(j+92)*1.9);
    } else if(tile) {
        // Curled broken lips and exposed dark underside of the adjacent
        // shingles. A raised seam down each face catches the roof light.
        for(let row=0;row<5;row++)for(let k=0;k<6;k++) {
            const a=-8.6+3.29*k+.63*(row%2),b=-6.67+3*row;
            if(row!==4&&k>0&&k<5&&(row!==0||random(k)<.59))continue;
            if((k===0||k===5)&&row===4)continue;
            const i=row*6+k;
            c.save();c.translate(a,b);c.rotate(.32*(random(i+115)-.5));
            shape("M-1.62-1.52L1.57-1.7L1.72 1.29L.29 2.23L-1.38 1.62Z",tile[3],.28);
            const end=random(72+i)*1.6;
            shape("M-1.61-1.64L1.51-1.77L1.71 1.1L.59 "+end+"L-.38 1.59L-1.43 .74Z",
                wash(-1.3,0,1.45,.3,tile[2],tile[1],tile[2]),.26);
            stroke("M-1.52-1.48L-1.19 .63L-.36 1.31",tile[0],.34);
            c.restore();
        }
        block(-1.14,3.42,3.31,1.68,-.45,tile);block(3.22,4.1,1.91,1.29,.66,tile);
    } else if(type==="straw") {
        for(let i=0;i<38;i++) {
            const a=-9+i*.48,h=1+random(i)*3.72;
            const b=abs(a)>6?-5:4;
            stroke("M"+[a,b]+"l"+[-.57,h],["#8c4817","#ffe37c","#cf831e","#ffbb29"][i%4],.64);
        }
        beam(-9,-4,1,-6.1,1.52);
    } else {
        for(let j=0;j<4;j++)for(const s of [-1,1]){
            c.save();c.translate(s*9.65,j*3.09-4.82);c.scale(-s,1);
            const len=2.08+random(j+14*s)*5.02;
            shape("M0-1.44H"+len+"l-1.37 .94 2.05 .06 -2.18 .51 1.04 1.04L0 1.35Z",
                wash(0,-1.46,0,1.48,"#f7c375","#af6531","#5e311d"),.34);
            stroke("M.42-.86h"+(len-.87),"#ffe2a2",.21);
            oval(.78,.17,.22,.22,"#482719"); c.restore();
        }
    }
    if(u>.23)for(let j=0;j<Math.floor((u-.23)*8);j++) {
        if(stone||tile)for(let i=0;i<4;i++)block(-6.1+i*4.08,6-j*2.64,4.04,2.8,0,tile||stoneColors);
        else beam(-8,6-j*2.64,8,6-j*2.64,2.66);
    }
    c.restore();
}

export function paintRepair(c,kind,r,damage,work,worker,team,floor,landmark,x,job) {
    const {beam,peg}=scaffoldTimber(c,kind+landmark+1871);
    const side=x<0?-1:1, level=Math.min(floor,r*.58);
    if(work>0&&floor>level) {
        for(const s of [-1,1]) {
            beam(s*(r-.8),floor,s*r*.8,-r*.38,1.68);
            peg(s*r*.8,.3);
        }
        beam(-r*.93,floor-1,r*.86,level,1.23,true);
        beam(-r-2,level,r+2,level,1.88);
        if(floor-level>5) {
            const rail=y=>side*(r+lerp(0,2,(y-level)/(floor-level)));
            for(const s of [-2.1,2.1]) beam(rail(floor)+s,floor,rail(level)+s,level-1,.84);
            for(let y=level+1;y<floor;y+=2.35)beam(rail(y)-2,y,rail(y)+2,y,.66,true);
        }
    }
    if(!worker)return;
    if(worker>2) {
        // Killed by the hit. He drops off the scaffold and stays on the ground.
        const fall=min(1,-work/24);
        c.translate(side*r,lerp(level,floor,fall*fall));
        c.rotate(side*fall*PI*.5);
        paintBuilder(c,[0,0],[-4*side,-6],team,{t:0,reach:0,lift:0,impact:100,walk:0,travel:0,saw:false,cut:100,ascent:1},worker>3);
        return;
    }
    if(job.ascent<1) {
        const rise=Math.min(1,job.ascent*1.36), u=rise*rise*(3-2*rise);
        const onDeck=clamp((job.ascent-.735)/.265);
        const step=sin((floor-level)*u*PI/2.35)*.89;
        const x=lerp(side*(r+2-2*u),side*lerp(job.from,job.to,job.walk)*(r-.36),onDeck);
        const y=lerp(floor,level,u);
        paintBuilder(c,[x,y],[x-4*side,y-6],team,job,worker>1,step);
        return;
    }
    const step=job.walk;
    const foot=q=>side*q*(r-.36);
    const across=lerp(foot(job.from),foot(job.to),step);
    const y=work?level:floor;
    const sign=foot(job.to)>0?-1:1;
    const hit=[foot(job.to)+sign*4.28,y-(job.high?7.19:5.91)];
    paintBuilder(c,[across,y],hit,team,job,worker>1);
}

// A single reusable strip serves all flights, dust and debris. No per-frame
// particle allocations or long-lived random state. Angles and bounces derive
// solely from the local shot age and serial number.
function debrisSheet(c) {
    const {shape,oval,wash,stroke}=brushes(c);
    fieldStone(c,6,6,4.4);
    c.save(); c.translate(18,6);
    shape("M-4.4-1.1L-1.8-3.84L3.9-2.81L4.6.58L1.5 3.8L-2.88 2.43Z",
        wash(-.5,-4,.7,3.4,"#ffe4a6","#c3ab8c","#69564e","#433735"),.45);
    shape("M-4-1.24L-1.8-3.65L3.71-2.71L.96-.45Z","#efd6a4",0);
    stroke("M1-.62L1.04 2.91","#856753",.43); c.restore();
    c.save(); c.translate(30,6);
    shape("M-4.67-1.48L4.27-2.38L2.99-.61L4.53.5L-3.92 1.8L-2.8.46Z",
        wash(0,-1.7,0,2,"#f9c567","#b36432","#613521"),.48);
    stroke("M-3.8-.53L3.08-1.52","#ffe49b",.32); c.restore();
    c.save(); c.translate(42,6);
    shape("M-3.84-3L3.67-2L1.09 3.43L-3.13 2.22Z",
        wash(-2,-2,2,2,"#f59c48","#c1562d","#76311f"),.49);
    stroke("M-3.4-2.46L2.34-1.7","#ffd48b",.33); c.restore();
    for(let i=0;i<2;i++) {
        const x=54+12*i, g=c.createRadialGradient(x,6,.25,x,6,5.6);
        g.addColorStop(0,i?"#2d211fb4":"#fff6dbed"); g.addColorStop(.52,i?"#28170f61":"#e5cca2a6");
        g.addColorStop(1,i?"#23180f00":"#b4977e00"); oval(x,6,5.65,5.65,g);
    }
    // Short tapered strokes of stone dust. The tail always follows the
    // tangent of the trajectory, including on almost vertical shots.
    shape("M.5 18Q7 17.12 10.9 17.42L11.6 18.08Q10 18.72 .5 18",
        wash(0,18,11,18,"#fff6df00","#d6c5a680","#fff4d6e6"),0);
}

const record=32, depth=.00001;
export function createSiegeArt(upload,draw,play) {
    let batch=new Float32Array(16*1024), n=0;
    const wagons=[], holes=[], textures=[], painted=[], cutters=[];
    let slowCars=0;
    // Follow actual travel. During a turn in place the wheels pivot silently.
    const rolling=new Map();
    // Only workers who were seen waiting at the foot of this scaffold
    // need to climb it. Panning back to an existing repair keeps them up.
    const ladders=new Map();
    // Building sites seen without their builder -> when he came to the flag.
    const arrivals=new Map();
    let frame=0;
    let aa;
    function surface(pool,i,w,h,d,key,paint,smooth=false) {
        let item=pool[i];
        if(!item) {
            const canvas=document.createElement("canvas");
            item=pool[i]={id:Symbol("siege"),canvas,c:canvas.getContext("2d"),key:null};
        }
        if(item.key===key&&item.smooth===smooth&&item.canvas.width===w*d) return item.id;
        if(item.canvas.width!==w*d) {
            item.canvas.width=w*d;item.canvas.height=h*d;
        }
        // One shared 2x scratch surface. Thin ropes, spokes and iron bands
        // are filtered before upload without increasing the texture cache.
        if(smooth&&!aa) {
            const canvas=document.createElement("canvas");
            canvas.width=w*d*2;canvas.height=h*d*2;aa=canvas.getContext("2d");
        }
        const c=smooth?aa:item.c, scale=smooth?2*d:d;
        c.setTransform(scale,0,0,scale,0,0);c.clearRect(0,0,w,h);c.save();
        paint(c); c.restore();
        if(smooth) {
            item.c.resetTransform();
            item.c.clearRect(0,0,w*d,h*d);
            item.c.imageSmoothingEnabled=true;
            item.c.drawImage(aa.canvas,0,0,w*d,h*d);
        }
        item.smooth=smooth; item.key=key; upload(item.id,item.canvas,d);
        return item.id;
    }
    let zoom, height;
    function quad(x,y,z,w,h,u,v,sw,sh,alpha=1,angle=0) {
        if(n+16>batch.length) {
            const more=new Float32Array(batch.length*2); more.set(batch);batch=more;
        }
        batch[n++]=x;batch[n++]=y;batch[n++]=w*zoom;batch[n++]=h*zoom;
        batch[n++]=u;batch[n++]=v;batch[n++]=angle?7+angle%6.28:0;batch[n++]=angle?-201:0;
        batch[n++]=sw;batch[n++]=sh;batch[n++]=z;batch[n++]=0;
        batch[n++]=1;batch[n++]=1;batch[n++]=1;batch[n++]=alpha;
    }
    function flush(id) {
        if(n)draw(id,n/16,height,batch.subarray(0,n));
        n=0;
    }
    function tile(index,x,y,z,w,h,alpha=1,spin=0) {
        quad(x-w*.5*zoom,y-h*.5*zoom,z,w,h,index*12,0,12,12,alpha,spin);
    }
    function flame(x,y,z,w,h,p,time,seed) {
        quad(x-w*.5*zoom,y-h*zoom,z,w,h,0,0,w,h);
        batch[n-5]=11; batch[n-4]=p;batch[n-3]=time;batch[n-2]=seed;batch[n-1]=0;
    }
    // The breach smokes on: dark puffs rise from the hole, thinner and thinner.
    function smoulder(id,x,y,z,life,quality) {
        const puffs=quality===0?4:quality===1?8:12, rise=quality===0?3.2:3.8;
        for(let j=0;j<puffs;j++) {
            const run=life/rise+j/puffs, turn=Math.floor(run), u=run-turn;
            const birth=life-u*rise;
            if(birth<.3) continue;
            const strength=clamp((46-birth)/24), seed=j+37*turn;
            if(strength===0) continue;
            const r=chip(id,seed+211), side=chip(id,seed+307)-.5;
            const size=(13+11*r)*(.55+1.35*u);
            tile(4,x+(side*9+u*u*17+sin(u*5+r*6)*2.5)*zoom,y-(2+u*(52+26*r))*zoom,z,size,size*.9,
                .88*strength*sin(PI*u)**.7,.4+u*1.1+r);
            batch[n-4]=batch[n-3]=batch[n-2]=.36+.32*u;
        }
    }
    return function render(scale,quality,w,h,gain,fast,time,elapsed,bytes) {
        const a=new Float32Array(bytes.slice().buffer);
        zoom=scale; height=h;
        frame++;
        let cars=0,walls=0,shots=0,fresh=0,cutting=0;
        const slowBefore=slowCars;
        slowCars=0;
        const density=quality===0?2:4;
        const audible=elapsed>0&&gain>0;
        const pan=x=>.86*max(-1,min(1,2*x/w-1));
        const events=new Map();
        const cue=(id,event,x,y,level=1,to=x,pitch=1)=>{
            const amplitude=gain*clamp(1-Math.hypot(2*x/w-1,2*y/h-1))*level;
            const key=id+event;
            if(amplitude>.002&&(!events.has(key)||events.get(key)[1]<amplitude))
                events.set(key,[event,amplitude,pan(x),pan(to),fast,pitch]);
        };
        function passed(age,threshold) {return audible&&age>=threshold&&age-elapsed<threshold;}
        for(let i=0;i<a.length;i+=record) {
            const type=a[i],id=a[i+1],x=a[i+2],y=a[i+3],z=a[i+4];
            if(type===0) {
                const code=a[i+5],state=code%16,p=a[i+6],ticks=a[i+21],worker=a[i+18];
                const fell=code>15?(code>>4&15)-1:state;
                // Slow movement shares a picture over several ticks, and only
                // one machine is painted per frame. Keep the whole slingshot.
                const poseKey=[...a.subarray(i+5,i+21)];
                const roles=a[i+12]+16*a[i+13];
                const slow=quality<2&&!worker&&(state===phase.wind||state===phase.raise||state===phase.fold);
                const share=quality===0?4:2, late=slow?(ticks+id)%share:0;
                if(late&&p>0&&p<1) {
                    poseKey[1]=Math.fround(Math.max(0,ticks-late)/Math.round(ticks/p));
                }
                const selected=a[i+22]===1;
                let waiting=worker>2, job=waiting?waitingPose:worker?builderPose(time,id,true):null;
                if(state!==phase.build) arrivals.delete(id);
                else if(!worker) arrivals.set(id,null);
                else if(arrivals.has(id)) {
                    if(arrivals.get(id)===null) arrivals.set(id,time);
                    const come=((time-arrivals.get(id)+450000)%450000)/max(1,Math.hypot(a[i+30],a[i+31])/.38);
                    if(come<1) {
                        waiting=false;
                        job={...waitingPose,come,gate:[a[i+30],a[i+31]]};
                    } else arrivals.delete(id);
                }
                const slot=cars++%12, turn=slow?slowCars++:0, last=painted[slot];
                // The crew at the handles walked in: two feet and the grip.
                const beat=Math.floor((ticks+id)/share);
                const crew=slow&&last?.id===id&&last.roles===roles&&last.beat===beat?last.crew:a.slice(i+24,i+30);
                let key=[...poseKey,...crew,job&&!waiting?time%2000:0,job?id:0,selected,a[i+23]].join();
                if(slow&&slowBefore>1&&frame%slowBefore!==turn%slowBefore&&last?.id===id&&last.state===state&&
                    last.selected===selected&&last.guards===a[i+11]&&last.roles===roles&&last.density===density) key=last.key;
                painted[slot]={id,state,selected,guards:a[i+11],roles,crew,beat,density,key};
                const img=surface(wagons,slot,92,104,density,key,c=>{
                    c.translate(46,75);
                    if(selected) {
                        // Broken gold rim on the ground, underneath wheels and crew.
                        c.save();
                        c.lineCap="round";
                        c.beginPath();
                        for(let k=0;k<4;k++) {
                            const from=k*PI/2-.48;
                            c.moveTo(29*cos(from),15*sin(from));
                            c.ellipse(0,0,29,15,0,from,from+.96);
                        }
                        c.lineWidth=2.5;c.strokeStyle="#3b2614af";c.stroke();
                        c.lineWidth=1.35;c.strokeStyle="#ffe594ed";c.stroke();
                        c.restore();
                    }
                    wagons[slot].standing=paintMachine(c,{state:fell,progress:code>15?(code>>8)/1000:poseKey[1],
                        burnt:state===phase.burn?p:undefined,bearing:a[i+7],aim:a[i+8],team:a[i+9],stones:a[i+10],
                        guards:a[i+11],crew:[0,1].map(j=>a[i+12+j]?
                            {role:a[i+12+j]-1,feet:[crew[2*j],crew[2*j+1]],engage:crew[4+j]}:null),worker,job,travel:a[i+19],yaw:a[i+23],time,
                        steer:state===phase.drive?a[i+20]:0,
                        previousAim:fell===phase.drive?a[i+7]:a[i+20]});
                },quality===2);
                // Tell the game where they stand, in case they are called away.
                wagons[slot].standing.forEach(({feet},j)=>
                    bytes.set(new Uint8Array(new Float32Array(feet).buffer),4*(i+24+2*j)));
                quad(x-46*zoom,y-75*zoom,z,92,104,0,0,92,104);
                if(state===phase.burn) {
                    for(let j=-1;j<=1;j++) flame(x+8*j*zoom,y+2*zoom,z+2*depth,26,41-j*6,p,ticks/50,id*3+j);
                    if(passed(ticks%51,0)) cue(id,"burn",x,y,1-p);
                }
                flush(img);
                if(!audible)continue;
                if(job&&!fast&&passed(job.impact,0)) cue(id,"mallet",x,y,.73);
                if(job&&!fast&&passed(job.cut,0)) cue(id,"saw",x,y,.72);
                // Overlapping grains give one steady rumble for as long as it rolls.
                if(state===phase.drive) {
                    const travel=a[i+19], roll=rolling.get(id);
                    if(!roll) rolling.set(id,{travel,due:time,fast});
                    else {
                        if(travel>roll.travel&&(time>=roll.due||roll.due-time>999||fast!==roll.fast)) {
                            cue(id,"roll",x,y,.68,x,.97+.06*Math.random());
                            // 100 simulation ticks/s at 1x. Fast clips play at 1.28x.
                            roll.due=time+(fast?340:110);
                            roll.fast=fast;
                        }
                        roll.travel=travel;
                    }
                } else rolling.delete(id);
                if(state===phase.raise||state===phase.fold) {
                    const raise=state===phase.raise, align=raise?0:foldAlignment(a[i+20],a[i+7]);
                    const stage=raise?p:1-clamp((p-align)/(1-align));
                    const stop=t=>passed(ticks,raise?t*2250:950*(1-(1-align)*t));
                    if(stop(.217)||stop(.677)||stop(.908))
                        cue(id,"pin",x,y);
                    if(!fast&&stage>.265&&stage<.895&&a[i+11]>=2&&passed(ticks%72,0))
                        cue(id,"winch",x,y,.7,x,.88+.12*stage);
                }
                if(state===phase.wind&&a[i+11]>=2) {
                    if(!fast&&p>swivelTime(a[i+20],a[i+8])+.01&&p<.78&&passed(ticks%46,0))
                        cue(id,"winch",x,y,.95,x,.9+.27*p);
                    // The pawl locks once the arm is down.
                    if(passed(ticks,2119)) cue(id,"pin",x,y,1,x,.86);
                    if(passed(ticks,2214)||passed(ticks,2531)) cue(id,"leather",x,y);
                }
                if(state===phase.throw) {
                    if(passed(ticks,0)) cue(id,"release",x,y,1);
                    if(passed(ticks,release)) cue(id,"whip",x,y);
                }
            } else if(type===3) {
                const pose=a.subarray(i+5,i+14);
                const img=surface(cutters,cutting++%12,32,24,density,pose.join(),c=>{
                    c.translate(16,19);
                    timberKnight(c,...pose);
                });
                quad(x-16*zoom,y-19*zoom,z,32,24,0,0,32,24);
                flush(img);
            } else if(type===4) {
                const img=surface(cutters,12,28,8,density,0,c=>{
                    c.translate(14,5);
                    const shade=c.createRadialGradient(4.65,0,0,4.65,0,7.5);
                    shade.addColorStop(0,"#27191299"); shade.addColorStop(1,"#24120300");
                    c.save(); c.scale(1,.24); c.fillStyle=shade; c.fillRect(-3,-8,16,16); c.restore();
                    drawCutLog(c);
                });
                quad(x-14*zoom,y-5*zoom,z,28,8,0,0,28,8,a[i+5]);
                flush(img);
            } else if(type===2) {
                const worker=a[i+9], job=worker&&worker<3?builderPose(time,id,timber.has(a[i+5])):null;
                const work=a[i+8];
                if(job) {
                    if(!work) ladders.set(id,{start:null,seen:frame});
                    const ladder=ladders.get(id);
                    if(ladder) {
                        ladder.seen=frame;
                        if(work) ladder.start??=time;
                        const age=work?(time-ladder.start+450000)%450000:0;
                        job.ascent=clamp(age/(52+2*a[i+11]));
                        if(job.ascent<1) {
                            job.reach=job.lift=job.travel=0;
                            job.impact=job.cut=100; job.saw=false;
                        } else ladders.delete(id);
                    }
                }
                const key=[...a.subarray(i+5,i+14),job?time%2000:0,job?id:0,job?.ascent].join();
                const img=surface(holes,walls++%24,56,88,density,key,c=>{
                    c.translate(28,22); paintRepair(c,...a.subarray(i+5,i+14),job);
                });
                quad(x-28*zoom,y-22*zoom,z+.65*depth,56,88,0,0,56,88,a[i+15]||1);
                batch[n-4]=batch[n-3]=batch[n-2]=a[i+14]||1;
                flush(img);
                if(job&&!fast&&passed(job.impact,0)) cue(id,"mallet",x,y,.72);
                if(job&&!fast&&passed(job.cut,0)) cue(id,"saw",x,y,.67);
            } else { shots++; if(a[i+5]-a[i+6]<200) fresh++; }
        }
        if(shots) {
            const img=surface(textures,0,72,24,density,0,debrisSheet);
            for(let i=0;i<a.length;i+=record) {
                if(a[i]!==1) continue;
                const id=a[i+1],x=a[i+2],y=a[i+3],z=a[i+4],age=a[i+5],duration=a[i+6];
                const dx=a[i+7],dy=a[i+8],angle=a[i+9],kind=a[i+10],ax=a[i+11],ay=a[i+12],hit=a[i+13];
                const t=clamp(age/duration), start=x+dx*zoom, floor=y+dy*zoom, endX=start+ax*zoom, endY=floor+ay*zoom;
                if(age<duration) {
                    const [u,v,lift]=flight(angle,dx,dy,ax,ay,t);
                    // Over the sea it is seen against the waves and from farther away.
                    const radius=(5.62+5.14*sin(PI*t))*(a[i+14]===2?1.32:1);
                    const altitude=lerp(releaseHeight,-ay,t)+lift, ground=v+altitude;
                    tile(5,x+(u+altitude*.43)*zoom,y+(ground+altitude*.235)*zoom,.041,
                        radius*1.66,radius*.81,.92-.004*lift);
                    if(quality&&age>2) {
                        const [bx,by]=flight(angle,dx,dy,ax,ay,t-1/duration);
                        const spin=Math.atan2(v-by,u-bx), vx=cos(spin), vy=sin(spin);
                        for(const s of [-1,1]) {
                            const len=5+Math.hypot(u-bx,v-by)*2+s*1.1;
                            const d=radius*.41+len*.5, offset=s*radius*.23;
                            const l=u-d*vx-offset*vy, top=v-d*vy+offset*vx;
                            quad(x+(l-len*.5)*zoom,y+(top-2)*zoom,.709,len,4,0,12,12,12,.64,spin);
                        }
                    }
                    tile(0,x+u*zoom,y+v*zoom,.71,radius,radius,1,t*11.49);
                    if(passed(age,duration*.52)) cue(id,"fly",x+u*zoom,y+v*zoom,.91,endX);
                    continue;
                }
                // Into the water, see ship-landing.js.
                if(a[i+14]===2) continue;
                if(passed(age,duration)) cue(id,hit?material(kind):"ground",endX,endY,1.27);
                const life=(age-duration)/50;
                if(hit&&!a[i+14]) smoulder(id,endX,endY,z+23*depth,life,quality);
                if(life>4) continue;
                const chips=quality===0?7:quality===1?19:min(44,8+Math.floor(128/max(1,fresh)));
                for(let j=0;j<chips;j++) {
                    const birth=j<7?0:.13*chip(id,j+83);
                    const u=life-birth;
                    if(u<0)continue;
                    const a=chip(id,j*13)*PI*2, distance=14+chip(id,41+j)*32;
                    const along=cos(a)*distance, across=sin(a)*distance*.64;
                    const behind=across<0, span=.54+chip(id,j+112)*.57;
                    const frac=clamp(u/span), travel=frac+min(.23,max(0,u-span)*.57);
                    const hop=max(0,u-span);
                    const bounce=clamp(hop/(span*.36)), skip=clamp((hop-span*.36)/(span*.15));
                    const height=4*(19+chip(id,j+19)*17)*frac*(1-frac)+
                        24*bounce*(1-bounce)+6*skip*(1-skip);
                    const size=j<7?5.1+chip(id,j+31)*4.1:1.25+chip(id,j+17)*3.16;
                    const px=endX+along*travel*zoom;
                    const py=lerp(endY,floor,frac)+across*travel*zoom;
                    const fade=clamp((2.42-u-.41*chip(id,j+26))/.6);
                    if(fade===0) continue;
                    tile(5,px+2*zoom,floor+across*travel*zoom,.041,size*1.4,size*.65,.5*fade);
                    const part=j%4===0?0:!hit||masonry.has(kind)?1:timber.has(kind)?2:3;
                    tile(part,px,py-height*zoom,z+(behind?-15:20)*depth,size,size,fade,
                        (j%2?1:-1)*(frac*6.7+min(.5,hop)*4.32));
                    if(quality&&j<7&&hop>0&&hop<.36) {
                        const r=size*(.84+hop*3);
                        tile(4,px,py,z+(behind?-16:19)*depth,r,r*.58,.59*(1-hop/.36));
                    }
                }
                // Fast first spall before the heavier, drifting dust billows
                // out. Darken the centre so the hole still reads as a breach.
                if(life<.43) {
                    const k=life/.43;
                    tile(5,endX,endY,z+21*depth,24+16*k,21+13*k,.88*(1-k));
                    for(let j=0;j<5;j++) {
                        const a=1.257*j+chip(id,j+122), dist=3+15*Math.sqrt(k);
                        const span=9+14*k;
                        tile(4,endX+cos(a)*dist*zoom,endY+sin(a)*dist*.7*zoom,
                            z+22*depth,span,span*.9,.94*(1-k));
                    }
                }
                const smoke=quality===0?5:quality===1?11:min(24,6+Math.floor(72/max(1,fresh)));
                for(let j=0;j<smoke;j++) {
                    const u=clamp((life-.36*chip(id,j+173))/(1.1+chip(id,j+57)*1.21));
                    if(u<=0||u>=1) continue;
                    const r=chip(id,j+151), angle=chip(id,j+69)*2*PI;
                    const px=endX+zoom*(cos(angle)*(3+u*26)+u*u*10);
                    const py=endY+zoom*(sin(angle)*u*12-u*(r*20+7));
                    const size=(14+24*r)*(.48+u);
                    tile(4,px,py,z+23*depth,size,size*.82,.69*sin(u*PI)**.71,u*1.68);
                    if(quality===2) { batch[n-10]=1+u; batch[n-9]=-204; }
                }
            }
            flush(img);
        }
        for(const [id,ladder] of ladders) if(ladder.seen!==frame) ladders.delete(id);
        for(const event of events.values()) play(...event);
    };
}
