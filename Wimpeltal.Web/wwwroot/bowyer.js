import { bowFace } from "./bow-portraits.js";
import { brushes } from "./merchant.js";
import { trader } from "./caravans.js";
import { paintedSettler, drawAtBench } from "./painted-settler.js";

// The same carved bow, steel tips and red bindings appear on the gable,
// order card and road messenger. The neutral working box is 16 by 16 units.
function product(c,type) {
    const {shape,stroke,oval,wash,ink}=brushes(c);
    const grip=wash(-2,-2,2,1,"#683018","#efaa46","#814022");
    if(type===1) {
        const arc="M-6.8-6.8Q-5.8-5.54-4.65-6.03Q-.64-5.87 0 0Q5.9 1.09 6 4.55Q5.6 5.8 6.84 6.83";
        stroke("M-6-6L-3.67 3.78L6 6",ink,.72);
        stroke("M-6-6L-3.67 3.78L6 6","#fff4c5",.29);
        stroke(arc,ink,1.82);
        stroke(arc,grip,1.24);
        stroke(arc,"#ffc770",.52);
        stroke("M-.47-1.31L1.32.47","#52241c",1.49);
        for(let i=0;i<3;i++)
            stroke(`M${-.82+i*.64} ${-.82+i*.63}l.74-.74`,"#f1c96a",.35);
        stroke("M-4.55 4.51L4.87-4.9",ink,.97);
        stroke("M-4.55 4.51L4.87-4.9","#eebb69",.54);
        shape("M3.4-5.03L6-6L5.15-3.52L4.55-4.43Z","#e3edef",.29);
        shape("M-5.8 5.8L-5.3 3.82L-3.6 2.8L-3 3.58L-3.94 5.23Z","#cd3820");
    } else {
        c.save();c.rotate(.53);
        for(const i of [-2,2,-1,1,0]) {
            c.save();c.rotate(i*.075);c.translate(i*1.33,i%2*.46);
            stroke("M0-5.48V6.78",ink,1.48);
            stroke("M0-5.48V6.78","#ecae51",.88);
            shape("M-1.1-4.56L0-7.64L1.09-4.56Z",wash(-1,-5,1,-5,"#fff","#a3bfd7","#536882"),.31);
            shape("M0 2.59L1.04 4.39V6.67L0 5.93L-1.05 6.67V4.39Z",i%2?"#f0d896":"#e24428",.3);
            stroke("M0 3.21V6.62","#ffe599",.32);
            c.restore();
        }
        for(const y of [-2.44,1.46]){
            stroke(`M-3.4 ${y}q3.4 1.09 6.8 0`,ink,1.68);
            stroke(`M-3.4 ${y}q3.4 1.09 6.8 0`,"#c53920",1.09);
            oval(.11,y+.43,.45,.45,"#ffdd76",.14);
        }
        c.restore();
    }
}

export function bowIcon(type) {
    const image=document.createElement("canvas");
    image.width=image.height=96;
    const c=image.getContext("2d");
    c.translate(48,48); c.scale(5.75,5.75);
    product(c,type);
    return image;
}

export async function bowyerSheet(painting) {
    if (!painting) {
        painting = new Image();
        painting.src = new URL("bowyer.webp", document.baseURI);
        await painting.decode();
    }
    const image=document.createElement("canvas");
    image.width=368; image.height=168;
    const c=image.getContext("2d",{willReadFrequently:true});
    c.imageSmoothingQuality="high";
    c.drawImage(painting,0,0,176,168);
    for(let k=1;k<=2;k++) c.drawImage(bowIcon(k),176+96*(k-1),0);
    return {image,cells:[[0,0,176,168],[176,0,96,96],[272,0,96,96]]};
}

// Feet at (9,38) in the workshop. The lower body is behind the bench.
// First dress a straight stave, then string the tillered bow. Short shafts
// get their tips and bindings during the second half of a fletching job.
function posture(mode,phase) {
    const turn=phase*2*Math.PI, swing=-Math.cos(turn), lift=Math.max(0,-Math.sin(turn));
    if (!mode) return {x:.58+.43*Math.sin(turn),y:.13*swing,lean:.05-.08*swing,side:phase>.58 && phase<.91};
    if (mode===1) return {x:.48+.58*swing,y:.18*swing-.24*lift,lean:.06+.12*swing,side:false};
    const rise=phase*phase*(3-2*phase);
    return {x:.82+.82*rise,y:.13-1.25*rise,lean:.12-.18*rise,side:phase>.54,rise};
}

function elbows(mode,phase,pose) {
    if(!mode) return [[-1.91,-6.53],[3.06,-6.68]];
    if(mode===1) {
        const swing=-Math.cos(phase*2*Math.PI),lift=Math.max(0,-Math.sin(phase*2*Math.PI));
        return [[-2+.72*swing,-6.69-.53*lift],[3.16+.24*swing,-6.75]];
    }
    return [[pose.x-2.47,-6.52-.34*pose.rise],[pose.x+2.8,-6.63-.82*pose.rise]];
}

function upperBody(c,pose,joints,female,tunic) {
    const {x,y,lean,side}=pose;
    const figure=paintedSettler([],side?3:4,"Forge",female);
    c.save();
    c.beginPath();c.rect(-5.5,-15.5,11,9);c.clip();
    c.translate(x,y-7.8);
    c.rotate(lean);
    c.translate(0,7.8);
    drawAtBench(c,figure,tunic);
    c.restore();
    // Team-dyed sleeves stop at the rolled cuffs. Paint them behind the
    // forearms, even when the hands cross the chest to tie the string.
    const {stroke,ink,wash}=brushes(c);
    c.save();
    c.beginPath();c.rect(-5.5,-15.5,11,9);c.clip();
    for(const [i,[ex,ey]] of joints.entries()) {
        const sx=x+(i ? 1.84 : -1.84),sy=y-7.58;
        const path=`M${sx} ${sy}L${(sx+ex)*.5} ${(sy+ey)*.5}`;
        if(!tunic) stroke(path,ink,1.88);
        else stroke(path,wash(sx,sy-.65,ex,ey,"#fff","#ddd","#777"),1.48);
    }
    c.restore();
}

function craftsman(c,job,phase) {
    const {oval,stroke,shape,ink,wash}=brushes(c);
    const swing=-Math.cos(phase*2*Math.PI);
    const lift=Math.max(0,-Math.sin(phase*2*Math.PI));
    const mode=!job ? 0 : job>4 ? 2 : 1,pose=posture(mode,phase);
    const joints=elbows(mode,phase,pose);
    function arm(side,x,y) {
        const [elbow,level]=joints[side<0 ? 0 : 1];
        const line=`M${elbow} ${level}L${x} ${y}`;
        stroke(line,ink,1.82);
        stroke(line,wash(x-.5,y-.7,x+.2,y+.66,"#ffda98","#e79455","#994c2b"),1.29);
        oval(x,y,.82,.77,wash(x-.4,y-.58,x+.12,y+.69,"#ffde9f","#ec9b52","#a64923"),.24);
        oval(x-.19,y-.22,.35,.17,"#ffe0a5");
    }
    if(!job) {
        // A short glance towards the road, then rest the chin in one hand.
        const lift=(1-Math.cos(phase*Math.PI*2))*.5;
        arm(-1,-.92+lift*1.79,-6.34-2.12*lift);
        arm(1,3.45,-6.53);
        return;
    }
    if(job>4) {
        const t=pose.rise;
        const x=.32+1.11*t,y=-6.43-1.34*t;
        c.save();c.translate(x,y);c.rotate(-.19*t);
        if(job===5) {
            const bow="M-6.5 1.24Q-4.55-2 0-.27Q4.55-2 6.5 1.24";
            stroke("M-6.5 1.24H6.5",ink,.65);stroke("M-6.5 1.24H6.5","#ffebbe",.34);
            stroke(bow,ink,1.5);stroke(bow,"#efaf47",.96);
            stroke("M-.85-.4H.85","#5d2f1e",1.14);
        } else {
            c.scale(.71,.27);c.rotate(Math.PI/2-.53);product(c,2);
        }
        c.restore();
        arm(-1,x-1.35,y-.38+.32*t);
        arm(1,x+2.76,y-.64-.47*t);
        return;
    }
    // Each job has a different tool and contact point. The left hand fixes
    // the workpiece on the bench while the other works along the grain.
    const stringing=job===2, binding=job===4;
    let x=-1.24+2.28*swing, y=-6.93-lift, hold=3.78, height=-6.22;
    if(job===1) {
        stroke("M-6.21-6.14L6.97-6.14",ink,1.36);
        stroke("M-6.21-6.14L6.97-6.14","#edab55",.86);
        stroke("M-5.8-6.35H6.72","#ffe49a",.24);
        // Slender curled shavings leave the plane only on its cutting stroke.
        for(let n=0;n<3;n++) {
            const t=(phase*2-n*.29);
            if(t<0 || t>=1) continue;
            c.save();
            c.translate(x+1.32+t*1.72,-6.27-1.6*t+3.15*t*t);
            c.rotate(5*t);
            c.globalAlpha=1-t*t;
            stroke("M0 .48Q1.22-.65.2-.84Q-.62-.91-.3-.28","#ffdd8d",.4);
            c.restore();
        }
        shape(`M${x-1.09} ${y+.87}l.32-1.07h2.02l.46 1.07Z`,"#864621",.27);
        stroke(`M${x-1} ${y+.73}h2.59`,"#dfedda",.31);
    } else if(stringing) {
        const tension=(1+swing)*.5;
        x=.26-1.9*lift;
        y=-5.4+.84*tension;
        height=-7.19+.44*tension;
        const bow=`M-6.21 -5.39Q-4.37 ${-9.13+tension} 0 -7.18Q4.94 ${-9.13+tension} 6.97 -5.39`;
        stroke(bow,ink,1.5);stroke(bow,"#efaf47",.96);
        stroke("M-.86-7.3L.84-7.27","#5d2f1e",1.14);
        const string=`M-6.2-5.4L${x} ${y}L6.97-5.39`;
        stroke(string,ink,.66);stroke(string,"#ffebbe",.34);
    } else {
        x=binding ? -2.9+.9*swing : -1.12+2.46*swing;
        y=binding ? -6.42+.74*Math.sin(phase*Math.PI*4) : -6.73-lift;
        hold=binding?1.92:3.71;
        for(let j=0;j<2;j++) {
            const axis=-6.86+j*1.36;
            stroke(`M-5 ${axis}h10`,ink,1);stroke(`M-5 ${axis}h10`,"#f1bc72",.52);
            shape(`M4.93 ${axis-.76}l1.97 .76-1.97 .76.32-.76Z`,"#c9e0ef",.19);
            stroke(`M5.12 ${axis-.2}h.86`,"#fff9e6",.26);
            if(binding) {
                shape(`M-5.42 ${axis-.82}l2.26 .24.79 .69-2.93 .44.49-.74Z`,j?"#e14627":"#ffe6b5",.24);
                stroke(`M-2.44 ${axis-.4}v.8`,"#833828",.39);
            }
        }
        if(binding) {
            stroke(`M-2.47 -5.46L${x} ${y}`,"#fff4c4",.33);
        } else {
            stroke(`M${x-.6} ${y-1}l2.1 1.39`,ink,1.16);
            stroke(`M${x-.6} ${y-1}l2.1 1.39`,"#dddfe3",.66);
        }
    }
    arm(-1,x,y);
    arm(1,hold,height);
}

export function bowyerPortrait() { return bowFace(1); }

const actors=Symbol("bowyer and couriers");
function paintActors(texture,reduced,couriers) {
    const d=reduced?2:4, image=document.createElement("canvas");
    // Only replays before rule 20 use a separate courier. Leave those
    // seven rows out of the texture until one is actually on the road.
    const bench=couriers?168:0;
    image.width=288*d;image.height=(bench+144)*d;
    const c=image.getContext("2d",{willReadFrequently:true}), grips=[];
    const place=(x,y)=>c.setTransform(d,0,0,d,x*d,y*d);
    if(couriers) for(let j=0;j<7;j++) for(let i=0;i<=8;i++) {
        place(12+i*24,19+j*24);
        const {hand,bounce,cloth}=trader(c,(j-3)*Math.PI/6,i/8,i===8?1:0,true);
        grips.push([hand[0],hand[1],bounce]);
        if(!i&&!j) {place(232,20);cloth();}
    }
    // Two rows per posture. The right half holds the matching dye masks.
    // Share the hands and tools across both workers to keep the atlas size.
    for(let mode=0;mode<3;mode++) for(let i=0;i<12;i++) {
        const phase=i/(mode===2 ? 11 : 12),pose=posture(mode,phase),joints=elbows(mode,phase,pose);
        for(let female=0;female<2;female++) for(let dye=0;dye<2;dye++) {
            place(6+i*12+144*dye,bench+16+(mode*2+female)*10);
            upperBody(c,pose,joints,!!female,!!dye);
        }
    }
    for(let j=0;j<7;j++) for(let i=0;i<12;i++) {
        place(10+i*20,bench+73+j*12);
        craftsman(c,j,i/(j>4 ? 11 : 12));
    }
    if(couriers) paintCargo(c,place);
    texture(actors,image.width,image.height,d,c.getImageData(0,0,image.width,image.height).data);
    return grips;
}

function paintCargo(c,place) {
    const {oval}=brushes(c);
    for(let kind=1;kind<=2;kind++) {
        place(228+24*(kind-1),156);
        c.save();c.rotate(kind===1 ? -.48 : .52);
        c.scale(kind===1 ? .64 : .54,.61);product(c,kind);c.restore();
        oval(0,0,.95,.84,"#ee9853",.29);
        oval(-.1,-.26,.55,.3,"#ffd384");
    }
    place(276,156);
    const shade=c.createRadialGradient(0,0,0,0,0,5);
    shade.addColorStop(0,"#25191ae0");
    shade.addColorStop(1,"#25191a00");
    oval(0,0,5,5,shade);
}

export function createBowyers(texture,draw) {
    let grips, compact, batch=new Float32Array(1024);
    return (zoom,height,reduced,bytes)=>{
        const data=new Float32Array(bytes.slice().buffer);
        let couriers=!!grips?.length;
        for(let i=3;!couriers && i<data.length;i+=8) couriers=data[i]>=0;
        if(!grips || (compact&&!reduced) || (couriers&&!grips.length)) {
            grips=paintActors(texture,reduced,couriers);
            compact=reduced;
        }
        const bench=couriers?168:0;
        let n=0;
        function quad(x,y,z,u,v,w=24,h=24,side=1,rgb=0xffffff,sw=w,sh=h) {
            if(n+16>batch.length) {
                const larger=new Float32Array(batch.length*2);
                larger.set(batch);batch=larger;
            }
            batch[n++]=x;batch[n++]=y;batch[n++]=w*zoom;batch[n++]=h*zoom;
            batch[n++]=u+(side<0?sw:0);batch[n++]=v;batch[n++]=0;batch[n++]=0;
            batch[n++]=side*sw;batch[n++]=sh;batch[n++]=z;batch[n++]=0;
            batch[n++]=(rgb>>16)/255;batch[n++]=((rgb>>8)&255)/255;
            batch[n++]=(rgb&255)/255;batch[n++]=1;
        }
        for(let i=0;i<data.length;i+=8) {
            const x=data[i], y=data[i+1], z=data[i+2], a=data[i+3], item=data[i+4];
            const rgb=data[i+5], phase=data[i+6], finish=data[i+7];
            if(a<0) {
                const job=!item ? 0 : finish===100 ? 4+item : item*2-(finish<50?1:0);
                const step=Math.min(11,Math.floor(phase*12));
                const row=bench+(!job ? 0 : job>4 ? 40 : 20)+(a===-2 ? 10 : 0);
                quad(x-6*zoom,y-16*zoom,z,12*step,row,12,10);
                quad(x-6*zoom,y-16*zoom,z,144+12*step,row,12,10,1,rgb);
                quad(x-10*zoom,y-13*zoom,z,20*step,bench+60+job*12,20,12);
                continue;
            }
            const view=a<=3?3+a:a<=9?9-a:a-9, side=a>3&&a<9?-1:1;
            const step=phase<0?8:Math.floor(phase*8)%8;
            const [dx,dy,bounce]=grips[9*view+step];
            quad(x-4.5*zoom,y-2*zoom,.039,271,151,9,4,1,0xffffff,10,10);
            quad(x-12*zoom,y-19*zoom,z,24*step,24*view,24,24,side);
            quad(x-5*zoom,y-(11+bounce)*zoom,z,227,9,10,8,side,rgb);
            if(item) quad(x+(side*dx-12)*zoom,y+(dy-12)*zoom,z,216+(item-1)*24,144,24,24,side);
        }
        if(n) draw(actors,n/16,height,batch.subarray(0,n));
    };
}

