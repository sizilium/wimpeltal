import { workArm, grip } from "./work-arm.js";

const ink = "#462117", tau = 2 * Math.PI;
function line(c, x, y, u, v, width, colour) {
    c.beginPath(); c.moveTo(x,y); c.lineTo(u,v);
    c.lineWidth = width; c.strokeStyle = colour; c.stroke();
}
function oval(c,x,y,w,h,fill,edge = 0) {
    c.beginPath(); c.ellipse(x,y,w,h,0,0,tau);
    c.fillStyle = fill; c.fill();
    if (edge) { c.strokeStyle = ink; c.lineWidth = edge; c.stroke(); }
}
function tankard(c, x, y, angle) {
    c.save();
    c.translate(x,y);
    c.rotate(angle);
    oval(c,-1.44,.04,.75,.8,"#edaf43",.32);
    oval(c,-1.44,.04,.4,.46,ink);
    const beer = c.createLinearGradient(-1,0,1,0);
    for (const [at, shade] of [[0,"#ba540c"],[.39,"#ffdb57"],[.8,"#eb8510"],[1,"#9a3f0c"]])
        beer.addColorStop(at, shade);
    c.fillStyle = beer;
    c.fillRect(-1.13,-1.18,2.26,2.54);
    c.strokeRect(-1.13,-1.18,2.26,2.54);
    for (const band of [-.8,1]) {
        line(c,-1.02,band,1.02,band,.52,ink);
        line(c,-1.02,band,1.02,band,.27,"#e5ddd1");
    }
    oval(c,0,-1.38,1.32,.52,"#fff1bc",.28);
    oval(c,-.58,-1.72,.6,.49,"#fff9de");
    oval(c,.23,-1.68,.67,.53,"#fffdf6");
    oval(c,.58,-1.12,.26,.62,"#fff9de");
    c.restore();
}

function oak(c, x, y, w, h) {
    c.fillStyle = "#86431e"; c.fillRect(x-w/2,y,w,h);
    c.strokeStyle = ink; c.lineWidth = .45; c.strokeRect(x-w/2,y,w,h);
    oval(c,x,y,w/2+.19,1.34,"#d08a46",.35);
    line(c,x-w*.35,y-.47,x+w*.35,y-.47,.23,"#ffe5a1");
    line(c,x-w*.42,y+.3,x+w*.44,y+.3,.18,"#88411d");
    line(c,x-w*.24,y+.6,x+w*.08,y+.72,.17,"#efc474");
}

// Two independent tables leave a clear aisle to the door. The guest layer
// sits above the stools but beneath each mug or lute.
export function Tavern(c,t,variant,w,h) {
    c.translate(0,h-3);
    for (const x of [11,w-13]) {
        oval(c,x,2.15,10.25,.76,"rgba(48,21,12,.38)");
        for (const seat of [x-6,x+6]) {
            for (const i of [-1,1]) line(c,seat+i,.1,seat+1.5*i,2.28,1.06,ink);
            oak(c,seat,0,4.55,.75);
        }
        line(c,x,-1.3,x,1.94,2.47,ink);
        line(c,x-.32,-1.28,x-.32,1.9,1.05,"#bd7533");
        line(c,x-1.48,2,x+1.48,2,.84,ink);
        oak(c,x,-1.52,7.76,1.04);
    }
}

function lute(c,t) {
    const sway = .35*Math.sin(tau*t);
    workArm(c,0,20,9+sway,true);
    line(c,16,13,23,6+sway,2.4,ink);
    line(c,16,13,23,6+sway,1.56,"#cd884a");
    for (let i=0; i<3; i++) oval(c,21+i,7-i+sway,.48,1.15,"#f9d16a",.28);
    oval(c,16,13,4.05,3.28,"#904219",.48);
    oval(c,16.28,12.6,3.8,3.1,"#f2b950",.4);
    oval(c,17.3,12,1.03,1.06,ink);
    for (let i=0; i<2; i++) line(c,14,14.6+i*.5,23,5.7+i*.5+sway,.18,"#fff1a3");
    grip(c,20,9+sway);
    workArm(c,0,15.6,12.92+1.48*Math.sin(2*tau*t));
}

// 20 x 20 cell. Seat at (10,12). Variant = gesture * 2 + direction.
// The two rims meet exactly on frame 8, the audio cue in TavernScene.
export function Guest(c,t,variant) {
    const gesture = variant >> 1, wave = Math.sin(tau*t);
    c.translate(10,12); c.scale(variant & 1 ? -1 : 1,1);
    line(c,-1.18,-.74,1.9,-.62,2.1,ink);
    line(c,-1.18,-.93,1.95,-.85,1.39,"#7f4a2a");
    line(c,1.92,-.58,1.89,1.66,1.96,ink);
    line(c,1.9,-.48,1.82,1.26,1.05,"#ad6733");
    oval(c,2.43,1.93,1.45,.7,"#6c341c",.38);
    c.scale(.625,.625);
    c.translate(-13,-15.6);
    if (gesture === 3) { lute(c,t); return; }
    const lift = Math.min(1,1.56*Math.sin(Math.PI*t)**2);
    const toast = gesture === 1 ? lift : 0;
    const sip = gesture === 2 ? lift : 0;
    const x = 19.15 + 1.11*toast - 1.44*sip;
    const y = 11.42 - 6.72*toast - 6.88*sip;
    const tilt = .14*toast - 1.02*sip;
    const mx = x - 2.05*Math.cos(tilt), my = y - 2.05*Math.sin(tilt);
    if (!gesture) {
        // Leave the mug on the oak, turn a palm towards the other guest.
        workArm(c,0,16.34+wave,11.15+1.4*Math.cos(tau*t),true);
    }
    c.save(); c.translate(x,y); c.scale(1.87,1.87);
    tankard(c,0,0,tilt); c.restore();
    workArm(c,0,mx,my);
}

// A brewer in the baker's apron stirs the small mash tun below the kettle.
// One shaft pivots through the same hand and liquid surface on every stroke.
export function Mash(c,t,variant) {
    const a = t*tau, x = 19.5+1.35*Math.sin(a), y = 14.5+.33*Math.cos(a);
    const u = 16 + (1+.14*variant)*Math.cos(a), v = 10.8-.62*Math.sin(a);
    c.fillStyle = "#894122"; c.fillRect(16,14,7.5,5.75);
    c.strokeStyle = ink; c.lineWidth = .4; c.strokeRect(16,14,7.5,5.75);
    for (let i=0; i<4; i++) line(c,16.72+1.82*i,14.8,16.72+1.82*i,19.5,1.45,i%2?"#cf7134":"#f19b44");
    for (const b of [16,19]) line(c,16,b,23.5,b,.81,"#554748");
    oval(c,19.75,14,3.84,1.39,"#f6c066",.45);
    oval(c,19.75,14.22,3.48,.9,"#ae5015");
    line(c,x,y,u+(u-x)*.55,v+(v-y)*.55,1.09,ink);
    line(c,x,y,u+(u-x)*.55,v+(v-y)*.55,.53,"#e5a361");
    oval(c,x+.6,y,.64,.3,"#ffe897");
    workArm(c,0,u,v);
}

// Fresh wort runs from the copper kettle only during the boiling phase.
export function Brewery(c,t,variant) {
    c.scale(.1,.1);
    c.translate(105,431);
    oval(c,0,4,13,11,"#944017",3);
    line(c,0,4,11,11,12,ink); line(c,0,4,11,11,8,"#f2aa45");
    line(c,11,11,11,25,6,"#974413");
    line(c,6,5,6,-5,5,ink); line(c,0,-5,12,-5,5,ink);
    const pulse = Math.sin(tau*t);
    c.fillStyle = "#983e18"; c.fillRect(-17,47,58,43);
    c.strokeStyle = ink; c.lineWidth = 4; c.strokeRect(-17,47,58,43);
    for (let i=0; i<5; i++) line(c,-10+i*11,49,-10+i*11,86,8,i%2?"#df7426":"#bb571e");
    for (const b of [60,84]) line(c,-16,b,41,b,5,"#493334");
    oval(c,12,47,29,8,"#ffca61",3);
    oval(c,12,48,25,5,"#c7630f");
    line(c,11,25,11,48,4+pulse,"#ffce4d");
    for (let i=0;i<6;i++) {
        const age = (t*(2+variant)+i*.37)%1;
        oval(c,11+age*(i-2.5)*7,48-7*Math.sin(age*Math.PI),4-2*age,3-1.3*age,"#fff2c5");
    }
}
