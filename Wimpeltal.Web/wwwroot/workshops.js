import { draw as Baker } from "./work-Baker.js";
import { draw as Butcher } from "./work-Butcher.js";
import { draw as Castle } from "./work-Castle.js";
import { draw as CoalMine } from "./work-CoalMine.js";
import { draw as Farm, Reap, Water } from "./work-Farm.js";
import { draw as Fisher } from "./work-Fisher.js";
import { draw as Forester } from "./work-Forester.js";
import { draw as Fortress } from "./work-Fortress.js";
import { draw as GoldMine } from "./work-GoldMine.js";
import { draw as GoldSmelter } from "./work-GoldSmelter.js";
import { draw as IronMine } from "./work-IronMine.js";
import { draw as Lumberjack } from "./work-Lumberjack.js";
import { draw as Mill } from "./work-Mill.js";
import { draw as PigFarm, Feeding } from "./work-PigFarm.js";
import { draw as Piglet } from "./work-Piglet.js";
import { draw as Residence } from "./work-Residence.js";
import { draw as Sawmill } from "./work-Sawmill.js";
import { draw as SteelSmelter } from "./work-SteelSmelter.js";
import { draw as Stock } from "./work-Stock.js";
import { draw as StoneMine } from "./work-StoneMine.js";
import { draw as Stonecutter } from "./work-Stonecutter.js";
import { draw as TrainingArena, ArenaGate } from "./work-TrainingArena.js";
import { draw as WeaponSmith, Forging } from "./work-WeaponSmith.js";
import { Shovel, FoodSign } from "./work-Shovel.js";
import { Tavern, Brewery, Guest, Mash } from "./work-Tavern.js";
import { workArm } from "./work-arm.js";
const work = { Tavern, Brewery, Guest, Mash, ArenaGate, Baker, Butcher, Castle, CoalMine, FoodSign, Farm, Reap, Water, Fisher, Forester, Forging, Fortress, GoldMine, GoldSmelter, IronMine, Lumberjack, Mill, PigFarm, Feeding, Piglet, Residence, Sawmill, Shovel, SteelSmelter, Stock, StoneMine, Stonecutter, TrainingArena, WeaponSmith };
const canvas = document.createElement("canvas");
const ctx = canvas.getContext("2d", { willReadFrequently: true });

// The rim of either vessel is near (24,11) in the worker cell. On the
// return stroke the gold assay cup lifts a sample, the steel rake skims slag.
function tendFurnace(c, t, variant, gold) {
    const dipping = t >= .25 && t <= .625;
    const reach = Math.sin(Math.PI * t * 8 / 7) ** 2;
    const sweep = Math.sin(2 * Math.PI * t * 8 / 7);
    const lift = Math.max(0, -sweep);
    const x = 16 + 1.15 * reach, y = 11 - lift + sweep * .5;
    const tipX = 22 + 1.15 * reach + sweep * (variant + 1) * .32;
    const tipY = 9 + 2.5 * reach - lift * (gold ? 3 : 1.2) + .4 * variant * sweep;
    c.save();
    c.translate(tipX,tipY);
    c.rotate(Math.atan2(tipY-y,tipX-x));
    const length = Math.hypot(tipX-x,tipY-y);
    for (const [width,shade] of [[1.34,"#3d2118"],[.67,"#b5a499"]]) {
        c.lineWidth = width;
        c.strokeStyle = shade;
        c.beginPath(); c.moveTo(-length-1,0); c.lineTo(0,0); c.stroke();
    }
    c.strokeStyle = "#38201a"; c.lineWidth = .42;
    c.fillStyle = "#62545a";
    if (gold) {
        c.beginPath(); c.arc(0,0,1.48,0,Math.PI); c.closePath(); c.fill(); c.stroke();
        c.fillStyle = dipping || lift > .2 ? "#ffe55a" : "#a68162";
        c.beginPath(); c.ellipse(0,0,1.31,.43,0,0,2*Math.PI); c.fill();
        if (lift > .4) {
            c.fillStyle = "#ffaf19";
            c.beginPath(); c.arc(.5,2+lift,.4,0,2*Math.PI); c.fill();
        }
    } else {
        c.fillRect(-.4,-1,1,2.7); c.strokeRect(-.4,-1,1,2.7);
        c.fillStyle = dipping ? "#ffdf79" : "#e96029";
        c.fillRect(-.24,.45,.7,1.15);
    }
    c.restore();
    workArm(c,dipping ? 2 : 0,x,y);
}
work.GoldPour = (c,t,v) => tendFurnace(c,t,v,true);
work.SteelPour = (c,t,v) => tendFurnace(c,t,v,false);

// The original painting includes a lit hearth. Save just the opening for
// the production animation, then expose the coal bed in the resting facade.
const hotHearths = new Map();
export function prepareHearths(sheet, bounds) {
    const ctx = sheet.getContext("2d");
    function hearth(name, cell, x, y, width, height, arch, bed) {
        const [left, top, right, bottom] = bounds[cell];
        const hot = document.createElement("canvas");
        hot.width = width;
        hot.height = height;
        const fire = hot.getContext("2d");
        fire.drawImage(sheet, left+x, top+y, width, height, 0, 0, width, height);
        fire.globalCompositeOperation = "destination-in";
        fire.fill(new Path2D(arch));
        hotHearths.set(name, {hot, x, y, w:right-left, h:bottom-top});

        ctx.save();
        ctx.translate(left+x, top+y);
        ctx.clip(new Path2D(arch));
        const wall = ctx.createRadialGradient(width/2,bed,1,width/2,bed,bed);
        wall.addColorStop(0,"#b13810");
        wall.addColorStop(.35,"#542116");
        wall.addColorStop(.82,"#241512");
        wall.addColorStop(1,"#150f10");
        ctx.fillStyle = wall;
        ctx.fillRect(0,0,width,height);
        // Recessed brick courses reflect a little light from below.
        ctx.lineWidth = 1.4;
        ctx.strokeStyle = "#160d0e99";
        for (let row=0; row*10<bed; row++) {
            ctx.beginPath();
            ctx.moveTo(0,row*10);
            ctx.quadraticCurveTo(width/2,row*10-4,width,row*10);
            for (let i=row%2*11; i<width; i+=22) {
                ctx.moveTo(i,row*10-1);
                ctx.lineTo(i,row*10+9);
            }
            ctx.stroke();
        }
        for (let row=0; row<3; row++) {
            for (let i=0; i<=10; i++) {
                const k = (i*17 + row*31) % 7;
                const cx = i*width/10 + row%2*4, cy = bed+row*3+k%3;
                ctx.beginPath();
                ctx.ellipse(cx,cy,6,3.2,.13*(k-3),0,2*Math.PI);
                ctx.fillStyle = k%3 ? "#361d19" : "#5e2115";
                ctx.fill();
                ctx.fillStyle = ["#b43a11","#e45614","#93311b","#ff9c2b"][k%4];
                ctx.beginPath();
                ctx.ellipse(cx-1,cy-1.5,1.6+k%3,.9,.13*(k-3),0,2*Math.PI);
                ctx.fill();
            }
        }
        if (name === "SteelSmelter") {
            // Keep the painted iron rim. Only a dull reflection of the embers
            // remains in the empty crucible until ore is being smelted.
            const pot = ctx.createLinearGradient(0,77,0,94);
            pot.addColorStop(0,"#291711");
            pot.addColorStop(.58,"#572018");
            pot.addColorStop(1,"#b24116");
            ctx.fillStyle = pot;
            ctx.fillRect(0,77,width,18);
        }
        ctx.restore();
    }
    hearth("WeaponSmith", 3, 164, 253, 75, 49,
        "M2 42 Q3 6 29 3 Q51 1 73 29 L73 47 Z", 36);
    hearth("SteelSmelter", 5, 77, 232, 92, 96,
        "M0 80 L0 40 Q47 -12 92 42 L92 79 C87 68 6 69 0 80Z " +
        "M7 85 A39 8 0 1 1 85 85 A39 8 0 1 1 7 85Z", 65);
}

export function workshopPixels(name, w, h, step, steps, variant) {
    const draw = work[name];
    if (!draw) return new Uint8Array();
    if (canvas.width !== w*4 || canvas.height !== h*4) {
        canvas.width = w*4;
        canvas.height = h*4;
    }
    ctx.clearRect(0,0,canvas.width,canvas.height);
    ctx.save();
    ctx.scale(4,4);
    ctx.lineJoin = ctx.lineCap = "round";
    const hearth = hotHearths.get(name);
    if (hearth) {
        const {hot, x, y, w:sw, h:sh} = hearth;
        ctx.drawImage(hot,x*w/sw,y*h/sh,hot.width*w/sw,hot.height*h/sh);
    }
    draw(ctx, step/steps, variant, w, h);
    ctx.restore();
    const pixels = ctx.getImageData(0,0,w*4,h*4).data;
    let l=w, r=-1, top=h, bottom=-1;
    for(let i=3; i<pixels.length; i+=4) {
        if (!pixels[i]) continue;
        const x = (i>>4)%w, y = Math.floor(i/(64*w));
        l=Math.min(l,x); r=Math.max(r,x);
        top=Math.min(top,y); bottom=Math.max(bottom,y);
    }
    if (r<0) return new Uint8Array(4);
    const width=r-l+1, height=bottom-top+1;
    const result = new Uint8Array(4+width*height*64);
    result.set([l,top,width,height]);
    let index=4;
    for(let row=0;row<height*4;row++) {
        let pos=((top*4+row)*w+l)*16;
        for (let x=0; x<width*4; x++, pos+=4) {
            result[index++]=pixels[pos+2];
            result[index++]=pixels[pos+1];
            result[index++]=pixels[pos];
            result[index++]=pixels[pos+3];
        }
    }
    return result;
}
