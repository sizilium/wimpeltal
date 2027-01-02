// Retain only the nine original 4x standing poses before finishWorkerArt
// releases the sheet. Dimensions and cells match WebAssets.StandingFigure.
import { paintKnightKit } from "./knight-kit.js";
import { tradeOutfit } from "./trade-outfit.js";
import { scale } from "./painted-settler.js";
import { grip } from "./work-arm.js";
import { cargoPixels, siegeLog } from "./cargo.js";

const colors=[0x00e3e3,0xcf6363,0xdf7fef,0xefef8f,0x58cd57,0xff932d,0x5687ff,0xf8f1eb];
const cells=[], uniforms=new Map(), aprons=[];
const {cos,sin,abs,atan2,hypot}=Math;
function layer(w=104,h=92) {
    const canvas=document.createElement("canvas");
    canvas.width=w; canvas.height=h;
    return canvas.getContext("2d",{willReadFrequently:true});
}
export function retainSiegePeople(sheets) {
    const sheet=sheets[11];
    for(let i=0;i<9;i++) {
        const width=(i%3===0?10:13)+(i>=6?3:0), c=layer();
        c.imageSmoothingQuality="high";
        c.drawImage(sheet.image,...sheet.cells[i],52-width*2,0,width*4,84);
        cells[i]=c.getImageData(0,0,104,92);
    }
    uniforms.clear();
}

function uniform(index,team,female=false) {
    const id=index+16*team+(female?128:0);
    if(uniforms.has(id)) return uniforms.get(id);
    const c=layer(), pixels=new Uint8ClampedArray(cells[index].data);
    if(female&&index>=6) {
        // Same registration below the visor as WebAssets.Art.ArmouredWoman.
        const view=index-6, portrait=cells[index-3].data;
        for(let y=10;y<58;y++) for(let x=20;x<80;x++) {
            const offset=(y*104+x)*4;
            const brim=view===0?24-Math.trunc((x-28)*11/43):22-Math.trunc((x-34)*7/29);
            if(view!==2&&y>=brim&&y<31&&x>=39&&(y<29||x>=47)) {
                const source=((y-2)*104+x+(view===0?5:2))*4;
                if(portrait[source+3]&&pixels[offset+3])
                    for(let j=0;j<3;j++) pixels[offset+j]=portrait[source+j]*Math.min(1,(155+(y-brim)*32)/255);
                else if(!view&&x>=60&&y>brim+1) pixels[offset+3]=0;
            }
            const sx=x+(view===0?10:view===2?-3:0);
            if(sx<32||sx>(view?51:46)||y<(view===2?25:22)||(!view&&pixels[offset+3])) continue;
            const hair=((y-1)*104+sx)*4;
            if(portrait[hair+3]>=128&&portrait[hair]>portrait[hair+2]+12)
                pixels.set(portrait.subarray(hair,hair+4),offset);
        }
    }
    const rgb=colors[team];
    for(let i=0;i<pixels.length;i+=4) {
        const r=pixels[i], g=pixels[i+1], b=pixels[i+2];
        if(!pixels[i+3]||b-g<10||b-r<22) continue;
        const light=(2*r+6*g+2*b)/2550;
        for(let j=0;j<3;j++) {
            const value=(rgb>>(16-j*8))&255;
            pixels[i+j]=Math.trunc(light<.45?value*(.32+1.51*light):value+(255-value)*((light-.45)*1.15));
        }
    }
    c.putImageData(new ImageData(pixels,104,92),0,0);
    if(uniforms.size>=48) uniforms.delete(uniforms.keys().next().value);
    uniforms.set(id,c.canvas);
    return c.canvas;
}

let stowed;
export function shield(c,x,y) {
    // Use the complete shield from the cargo painting. A cropped section
    // of a guard also contained part of a detached sleeve and sword.
    if(!stowed) {
        const img=layer(48,48);
        const rgb=new Uint8ClampedArray(cargoPixels(25,-1,0,48,48));
        for(let i=0;i<rgb.length;i+=4) {
            const b=rgb[i];rgb[i]=rgb[i+2];rgb[i+2]=b;
        }
        img.putImageData(new ImageData(rgb,48,48),0,0);
        stowed=img.canvas;
    }
    c.drawImage(stowed,x-3,y-3,6,6);
}

// Brown hair for somebody whose hat is in the air.
function bareHead(c,view) {
    const hair=c.createLinearGradient(-2,0,2,4);
    hair.addColorStop(0,"#a9743c"); hair.addColorStop(.6,"#6d4121"); hair.addColorStop(1,"#3a2013");
    const x=view?0:-.1;
    c.beginPath(); c.ellipse(x,3.1,2.35,view===2?2.75:2.35,0,view===2?0:Math.PI*.98,view===2?7:Math.PI*2.02);
    if(view!==2) c.quadraticCurveTo(x+1.2,1.7,x+(view?0:.9),1.9);
    c.closePath();
    c.fillStyle=hair; c.fill(); c.strokeStyle="#2b170e"; c.lineWidth=.4; c.stroke();
}

function apron(view) {
    if(!aprons[view]) {
        const image=layer(64,64);
        image.putImageData(new ImageData(new Uint8ClampedArray(tradeOutfit("Build",view)),64,64),0,0);
        aprons[view]=image.canvas;
    }
    return aprons[view];
}

// Fit both shoulders to the cranks before drawing. If a knight cannot
// reach a grip, step closer instead of stretching the mail over the helm.
const armLength=7.6;
export function stance(feet,bearing,hands,bend,gait) {
    const side=cos(bearing)<0?-1:1, depth=sin(bearing);
    const lean=2.22*bend*abs(cos(bearing)), dip=2.15*bend-abs(gait)*.46;
    const spread=abs(depth)<.34?1.63:depth>0?2.25:-2.25;
    const a=-11.55+dip, first=hands[0][0]*side < hands[1][0]*side ? 0 : 1;
    const joints=[0,1].map(j=>{
        const hand=hands[(j===0)===(spread>0)?first:1-first];
        return {x:lean+(j?spread:-spread),y:a,hand};
    });
    let x=feet[0],y=feet[1];
    for(let i=0;i<2;i++) for(const joint of joints) {
        const dx=joint.hand[0]-x-joint.x*side*scale, dy=joint.hand[1]-y-a*scale;
        const length=hypot(dx,dy);
        if(length>armLength*scale) {
            const shift=1-armLength*scale/length;
            x+=dx*shift; y+=dy*shift;
        }
    }
    return {feet:[x,y],joints};
}

// Both boots, face and sleeve mail come from the march and duel paintings.
export function operator(c,feet,bearing,role,team,gait,hands,bend=0,builder=false,carry=false,boots=null) {
    const side=cos(bearing)<0?-1:1, y=sin(bearing);
    const view=abs(y)<.34?0:y>0?1:2, female=role>=5, rank=role%5;
    const guard=uniform(view+6,team,female), plain=hands?uniform(view+(female?3:0),team):null;
    const figure=builder?plain:guard, working=!!hands;
    const bob=abs(gait)*.46, lean=2.22*bend*abs(cos(bearing)), dip=2.15*bend-bob;
    const pose=working&&!builder?stance(feet,bearing,hands,bend,gait):null;
    if(pose) feet=pose.feet;
    c.save(); c.translate(...feet);
    const shade=c.createRadialGradient(.54,.15,0,.54,.15,4.33);
    shade.addColorStop(0,"#1d100d98");shade.addColorStop(1,"#20171200");
    c.save(); c.scale(1,.42); c.fillStyle=shade; c.fillRect(-4,-4,9,9); c.restore();
    c.scale(scale*side,scale);
    // Boot soles stay fixed when the hips sink to lift a load.
    for(const s of [-1,1]) {
        c.save(); c.translate(-13,-21);
        const start=view?(s<0?24:52):24;
        const w=view?28:56;
        // A walker may bring the place of each boot himself.
        const [step,rise]=boots?boots[s<0?0:1]:[gait*s*1.88,0];
        const shear=(step-lean)/(5-dip);
        c.transform(1,0,shear,1,step-21*shear,0);
        c.drawImage(working?plain:figure,start,64,w,20,start*.25,16+dip,w*.25,5-dip+rise);
        c.restore();
    }
    function arm(far) {
        const joint=pose?.joints[far?1:0];
        const hand=builder?hands[far?1:0]:joint.hand;
        const tx=(hand[0]-feet[0])*side/scale, ty=(hand[1]-feet[1])/scale;
        const x=joint?.x??(lean+(far?1.64:-1.64)), a=-11.55+dip;
        const reach=hypot(tx-x,ty-a);
        // Elbows point down and back, or away from the body in front view.
        const fold=Math.min(builder?2.65:3.1,Math.sqrt(Math.max(0,(armLength**2-reach**2)/4)))*
            (!builder&&view&&x>lean?-1:1);
        const radius=Math.max(.8,reach);
        const ex=(x+tx)*.5-(ty-a)*fold/radius, ey=(a+ty)*.5+(tx-x)*fold/radius;
        const sleeve=uniform(builder?0:6,team);
        function strip(u,v,l,h) {
            c.save(); c.translate(u,v); c.rotate(atan2(h-v,l-u)-Math.PI/2);
            const len=hypot(l-u,h-v);
            c.lineWidth=2.36;c.strokeStyle="#4c3027";c.lineCap="round";
            c.beginPath();c.moveTo(0,0);c.lineTo(0,len);c.stroke();
            c.drawImage(sleeve,32,42,12,10,-1,-.65,2,len+1.35);c.restore();
        }
        strip(x,a,ex,ey); strip(ex,ey,tx,ty);
        grip(c,tx,ty);
    }
    // A rear view hides the forearms as they pass behind the helmet.
    if(working) arm(true);
    if(working&&view===2) arm(false);
    c.save(); c.translate(lean,-21+dip);
    if(!working) c.drawImage(guard,0,0,104,69,-13,0,26,17.25);
    else {
        // Only the central panel of the tunic is clear of the original
        // hanging arms. The knight boots also contained the sword tip.
        const tunic=uniform((view===2?2:1)+(female?3:0),team);
        c.save();
        const cloth=new Path2D("M-3.75 8L3.55 8L3.12 12.5L4.02 16Q0 17.15-4.1 15.96L-3.3 12.54Z");
        c.clip(cloth);
        c.drawImage(tunic,46,33,17,32,-4.15,8,8.3,8.87);
        c.lineWidth=.56;c.strokeStyle="#3c271f";c.stroke(cloth);
        c.restore();
        c.drawImage(figure,0,0,104,36,-13,0,26,9);
    }
    if(builder==="bare") bareHead(c,view);
    // An ordinary carrier wears nothing over his tunic.
    if(builder==="plain");
    else if(builder) {
        // Without the hat only the part below the chin is worn.
        const top=builder==="bare"?34:0;
        c.drawImage(apron([0,1,5][view]),0,top,64,64-top,-8,-2+top/4,16,16-top/4);
    }
    else paintKnightKit(c,[0,1,5][view],rank,team);
    c.restore();
    if(working&&view!==2&&!carry) arm(false);
    c.restore();
    if(carry && view!==2) return ()=>{
        c.save(); c.translate(...feet); c.scale(scale*side,scale); arm(false); c.restore();
    };
}

// The blade and both fists share one pivot. Strike the standing trunk across
// the grain, then use a steeper angle for branches lying on the ground.
export function timberKnight(c,team,role,view,action,stroke,contact,cycle,stride,lift) {
    const gait=sin(stride*Math.PI/4);
    const point=(x,y)=>[x*scale,y*scale];
    if(lift>=0) {
        const bearing=(view%6+(view>=6?.5:0))*Math.PI/3;
        let fingers,forearm;
        siegeLog(c,view,lift,action===1,(cx,cy,dx,dy,t)=>{
            // Slide the hands in from the cut end. Leave the fingers on
            // the near side of the bark as the weight settles on the shoulder.
            fingers=[-1,1].map(side=>{
                const along=side*(2.05+t)-5.35*(1-t);
                return [cx+along*dx-dy*1.92,cy-19+along*dy+dx*1.92];
            });
            c.save(); c.translate(0,19); c.scale(1/scale,1/scale);
            forearm=operator(c,[0,0],bearing,role,team,gait,fingers.map(p=>point(...p)),1-.86*t,false,true);
            c.restore();
        });
        if(forearm) forearm();
        else {
            c.scale(scale,scale);
            grip(c,...fingers[cos(bearing)<0?1:0]);
        }
        return;
    }
    const smooth=t=>t*t*(3-2*t);
    const rose=contact?Math.min(1,stroke/Math.max(1,contact-1)):0;
    const swing=contact?Math.max(0,Math.min(1,stroke-contact+1)):0;
    const back=contact?Math.max(0,(stroke-contact)/(8-contact)):0;
    const high=smooth(rose)*(1-swing*swing), hit=swing*swing*(1-smooth(back));
    const rebound=sin(Math.min(1,back*3)*Math.PI);
    const low=action>117;
    const bend=.1+.86*hit-.15*high;
    const x=3.65+.68*high-.48*hit, y=-9.1-(4.7+cycle*.55)*high+(low?1.65:.73)*hit;
    const angle=-.85-(.58+cycle*.09)*high+(.85+(low?.56:.28))*hit-.3*rebound;
    const dx=cos(angle),dy=sin(angle);
    const fists=[-1,1].map(s=>point(x+s*dx,y+s*dy));
    operator(c,[0,0],0,role,team,gait,fists,bend);
    c.scale(scale,scale);
    // A broad, bright edge readable at map zoom.
    c.save();
    c.translate(x,y);
    c.rotate(angle);
    c.lineJoin=c.lineCap="round";
    function line(x,y,u,v,color,w) {
        c.beginPath(); c.moveTo(x,y); c.lineTo(u,v); c.lineWidth=w; c.strokeStyle=color; c.stroke();
    }
    line(-2.4,0,2.1,0,"#3b221c",1.55);
    line(-2.35,0,2.1,0,"#a35a28",.79);
    line(-2.6,0,-2.45,0,"#f9c45b",1.05);
    c.beginPath(); c.moveTo(1.9,-.91); c.lineTo(8.65,-.74); c.lineTo(10.22,0);
    c.lineTo(8.65,.74); c.lineTo(1.9,.91); c.closePath();
    c.fillStyle="#8cabca"; c.fill(); c.strokeStyle="#26303a"; c.lineWidth=.53; c.stroke();
    c.beginPath(); c.moveTo(2,-.72); c.lineTo(8.65,-.55); c.lineTo(9.9,0); c.lineTo(2,.12);
    c.fillStyle="#fffdeb"; c.fill();
    line(2,-1.8,2,1.8,"#412518",1.23); line(2,-1.8,2,1.8,"#ffce5b",.66);
    c.restore();
    for(const s of [-1,1]) grip(c,x+s*dx,y+s*dy);
    if(contact && stroke>=contact && stroke<contact+2) {
        const t=(stroke-contact)*.5;
        c.globalAlpha=1-t*t;
        for(let i=0;i<4;i++) {
            c.save();
            c.translate(10+(i%2?-1:1)*(1+t*(3+i)),-3-(low?0:3)-(10+i*4)*t+20*t*t);
            c.rotate(i*2+t*7);
            line(-.6,0,.6,0,"#693920",1.16);
            line(-.6,-.16,.6,-.16,"#ffda8a",.68);
            c.restore();
        }
    }
}
