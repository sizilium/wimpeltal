// World units relative to the original knight's head. The face, player
// colours, gauntlets and gait come from the actual moving body underneath.
// Same order as PlayerInfo.PlayerColors. Keep the metal rank-specific.
const fabrics = [
    ["#074347","#04a7ae","#00e3e3","#08767b"],
    ["#5c151b","#ba3734","#f67c70","#922124"],
    ["#511458","#ae4fc3","#e590f6","#76268a"],
    ["#78501b","#e5c041","#fff793","#ac7628"],
    ["#174819","#39ac46","#88e879","#28742d"],
    ["#6b2c10","#f17d1f","#ffb860","#b94c10"],
    ["#192958","#3964c5","#86afff","#304494"],
    ["#51484a","#ded2c9","#fffaf3","#a99b8f"]
];
export const wardrobeRows = fabrics.length * 5;
export { paint as paintKnightKit, fabrics as knightFabrics };
function paint(c, view, rank, team) {
    const left = [2,3,4,8,9].includes(view);
    const back = [4,5,9,10,11].includes(view);
    const axial = view === 7 || view === 10;
    const profile = view === 0 || view === 3;
    const slope = axial ? 0 : profile ? -.235 : back ? .11 : -.135;
    c.save();
    c.scale(left ? -1 : 1,1);
    c.lineCap = c.lineJoin = "round";
    const edge = "#3a201a";
    function shape(path,fill,line=edge,w=.28) {
        const p = new Path2D(path);
        if (fill) { c.fillStyle = fill; c.fill(p); }
        if (line) { c.strokeStyle = line; c.lineWidth = w; c.stroke(p); }
    }
    function gradient(x,y,u,v,...colors) {
        const g = c.createLinearGradient(x,y,u,v);
        colors.forEach((s,i)=>g.addColorStop(i/(colors.length-1),s));
        return g;
    }
    function bead(x,y,r,color) {
        c.fillStyle=color; c.beginPath(); c.arc(x,y,r,0,Math.PI*2); c.fill();
    }
    const steel = ["#38303a","#766963","#e9d6b9","#a2a1a6","#474054"];
    const gold = ["#703314","#c97a1e","#fff6ac","#e9a638","#924518"];
    const leather = ["#4f281e","#a35c30","#da9257","#b26e3f","#573122"];
    const bright = rank===4, heavy = rank>=3;
    const metal = bright ? gold : steel;
    const silk = fabrics[team];
    // Mantle, studded collar and quilted shoulders.
    if (heavy) {
        shape("M-3.6 6.7 Q-6 7 -6.5 12.25 L-4 11.5 -3 12 -2.4 8.4 Q0 10 3.5 8.2 L3 6.8Z",
            gradient(-6,8,2,12,...silk));
        shape("M-6.3 11.9 Q-4.8 11 -4 11.2 L-3.1 11.7",null,"#ffc664",.32);
    }
    if (rank===2) {
        shape("M-4 3 Q-4.4 6.6 -5.1 8.3 Q-1 10.7 3.9 8.5 L3.6 6.6 Q-.3 8.6 -2.1 3Z",gradient(-3,4,2,9,...steel));
        const last = back ? 4 : -1.8;
        if(back) shape("M-4 3 L4 3 4.4 8 Q0 10 -4.65 8Z",gradient(-4,5,4,7,"#343343","#827c79","#484657"));
        for(let j=0;j<6;j++) for(let x=-3.9;x<last;x+=.77) {
            const u=x+(j%2)*.34, v=4.37+j*.65-.043*u*u;
            bead(u,v,.35,"#393340");
            bead(u-.08,v+.18,.17,"#eee1c8");
        }
        shape("M-4 8 Q-1 9.75 3.6 8",null,"#ece0c2",.32);
        if(!axial) shape("M-3.1 7 Q-4.1 8.5 -4.4 11 L-3 10.42 -2.62 8Z",silk[1]);
    }
    function shoulder(side) {
        c.save();
        c.translate(side*(axial?4.25:profile?2.4:3.45),back?8.1:8.4);
        const hide = rank===0;
        const shell = gradient(-1,-1,.8,2,...(hide?leather:metal));
        if (hide || rank>1) {
            shape("M-2.15 1.55 Q-2.1 -.9 -.35 -1 Q1.65 -1.15 2 1.45 Q.4 2.55 -2.15 1.55Z",shell);
            shape("M-1.9 1.15 Q0 1.97 1.8 1.14",null,heavy?"#ffcb51":"#573820",.24);
            if (hide) {
                for(let j=-1.3;j<=1.3;j+=.85) shape("M"+j+" -.34 l.6 1.45",null,"#6b371f",.16);
            } else for (let j=-1.5;j<1.6;j+=1) bead(j,1.22-.11*j*j,.15,"#fff0bb");
        }
        c.restore();
    }
    shoulder(back?1:-1);
    if(axial) shoulder(back?-1:1);
    c.translate(profile?-.9:axial?0:back?.38:-.36,0);
    c.transform(1,slope,0,1,0,0);
    if (rank===0) {
        // Hood and padded leather, no metal helmet.
        shape("M-4.2 7 Q-5.2 3.8 -3.4 1.1 Q-.8 -1.5 2.4 .45 Q3.6 1 4.2 3.6 Q1.2 2.7 -1 3.8 L-2 6.6Z",
            gradient(-4,0,3,4,...leather));
        if(back) shape("M-4 3 L3.6 2.7 Q4.7 5.7 2 7.5 Q-.7 8.7 -4 6.5Z",gradient(-3,4,3,7,...leather));
        if(back) {
            for(let i=-3;i<4;i+=1.25) shape("M"+i+" 3.5 q-.66 1.5 .1 3",null,"#6f361d",.14);
            shape("M-3.5 5.9 Q.2 7.5 3.18 5.67",null,"#63301d",.24);
        }
        shape("M-3.9 3.9 Q-1.4 2.85 3.9 3.4",null,"#63311c",.44);
        for(let i=-3;i<3;i++) bead(i,3.1+.034*i*i,.105,"#ffce87");
        shape("M-1.7 .39 Q-3 1.4 -2.7 3.35 M.2 .2 Q-.8 1 -.5 3 M1.6 .48 Q1.2 1.5 1.65 3",null,"#703a23",.18);
    } else {
        if(heavy) {
            // Crest stalk and swept feathers. Back view shows the plume root.
            c.save();
            if(axial) c.scale(.66,1);
            shape("M.45 .7 C1 -4.1 -4.3 -4.7 -6.1 -1.6 L-5.4 -1.9 Q-6.4 -.3 -5.6 1.4 L-5.1 .2 L-4.5 2.25 Q-3.6 -1.8 -.6 .8Z",
                gradient(-2,-3.4,-3,1.3,...silk));
            for(let j=0;j<3;j++) shape("M0 .1 Q-2 "+(-5+j)+" "+(-5.65+j*.46)+" "+(-1.3+j*.88),null,silk[2],.24);
            shape("M-.9 .3 L-.72 -1.2 H.57 L.83 .45Z", gradient(-1,0,1,0,...gold));
            c.restore();
        }
        const cap = gradient(-4,-1,4,2,...metal);
        shape(rank===1 ? "M-3.6 3.55 C-3.5 -1.2 3.2 -1.1 3.55 3.6Z" :
            "M-4 3.5 Q-3.5 .2 0 -.62 Q3.7 .16 4 3.6Z", cap);
        shape("M-2.76 1.94 Q-2 .5 .05 .24",null,"#fff3c8",.29);
        shape("M0 -.19 Q1.03 1.1 .87 3.17",null,heavy?"#fbc74d":"#66585b",.35);
        const rim = gradient(-4,2,4,3,...(heavy?gold:steel));
        shape(rank===1 ? "M-5.4 4.1 L-3.5 2.75 Q-.1 3.1 3.55 2.75 L5.38 3.99 Q.1 3.5 -5.4 4.1Z" :
            "M-4.2 2.7 Q0 3 4.2 2.74 L4.45 3.89 Q0 3.43 -4.4 3.99Z",rim);
        for(let i=-3;i<=3;i+=1.45) bead(i,3.24,.14,"#ffedaf");
        if(rank===2) {
            shape("M.48 -.15 Q-1.6 -3.45 -4.85 -.86 L-3.96 -1 Q-5.2 .32 -4.5 2.35 Q-3 -.52 -.3 .44Z",
                gradient(-3,-2,-2,1,...silk));
            shape("M-3.9 .28 Q-3.1 -1.69 -.96 -.8",null,silk[2],.28);
            shape("M-3.3 1.85 Q-2 .2 .03 .1 L.56 .65 Q-1.6 .46 -3.3 1.85Z",silk[1]);
        }
        if (heavy) {
            shape("M-3.74 2 Q-2.65 .03 -.2 -.26 L.52 .7 Q-2.15 .51 -3.74 2Z",silk[1]);
            shape("M-3.48 1.6 Q-2 .22 -.56 .18",null,silk[2],.24);
        }
        if(heavy && back) shape("M-3.6 3.7 Q-.3 4.1 3.7 3.7 L4.05 6.2 Q.3 7.8 -4 6.45Z",cap);
        if(rank===3 && back) {
            shape("M-3.6 5.83 Q0 7.15 3.73 5.98",null,"#865023",.38);
            for(let i=-3;i<=3;i+=1.5) bead(i,6.22-.05*i*i,.14,"#ffe187");
        }
        if(rank===3 && !back) {
            const u=axial?-3:profile?.22:-1.55;
            c.save(); c.translate(u,0); c.scale((4.3-u)/4.25,1);
            shape("M0 3.59 L4.2 3.8 4.4 6.48 1.9 7.41 .06 6Z",gradient(0,3.6,4,6,...steel));
            shape("M.32 4 L4.1 4.1 4 4.68 .46 4.65Z","#271b25",null);
            for(let j=1;j<4;j+=.72) shape("M"+j+" 5.1 l.08 .86",null,"#332735",.29);
            c.restore();
        }
        if(bright) {
            function wing(x) {
                c.save(); c.translate(x,3.9);
                for(let i=0;i<3;i++){
                    c.save();c.rotate(-.51+i*.38);
                    shape("M.23 .33 Q-3 .25 -3.26 -3.8 Q-1.75 -2.18 0 -1.06Z",gradient(-3,-3,0,0,...gold),"#67330e",.22);
                    c.restore();
                }
                bead(0,0,.8,"#763311");bead(0,-.08,.62,"#f9ca45");bead(.1,-.08,.36,"#773099");bead(.02,-.26,.13,"white");
                c.restore();
            }
            wing(profile?-1.55:-3.1);
            if(axial || back) {c.scale(-1,1);wing(-3.1);}
        }
    }
    c.restore();
}

export function knightWardrobe(scale) {
    const canvas=document.createElement("canvas");
    canvas.width=12*16*scale;
    canvas.height=wardrobeRows*18*scale;
    const c=canvas.getContext("2d");
    for(let team=0;team<fabrics.length;team++) for(let rank=0;rank<5;rank++) for(let view=0;view<12;view++){
        c.setTransform(scale,0,0,scale,(16*view+8)*scale,(18*(team*5+rank)+5)*scale);
        c.save(); c.beginPath();c.rect(-7.8,-4.8,15.6,17.6);c.clip();
        paint(c,view,rank,team);
        c.restore();
    }
    return canvas;
}

let guard;
export function guardKitPixels(view,rank) {
    if(!guard) {
        const canvas=document.createElement("canvas");
        canvas.width=48; canvas.height=32;
        guard=canvas.getContext("2d",{willReadFrequently:true});
    }
    guard.setTransform(4,0,0,4,24,0);
    guard.clearRect(-6,0,12,8);
    paint(guard,view,rank%5,Math.floor(rank/5));
    return guard.getImageData(0,0,48,32).data;
}
