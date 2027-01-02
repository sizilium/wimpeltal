import { bowFace, workerFace, leatherBoot, steelCap, pauldron } from "./bow-portraits.js";
import { brushes } from "./merchant.js";
import { scaffoldTimber } from "./scaffolds.js";

// Gilt bow and arrow on blue enamel. Draw at atlas density so the narrow rim,
// nock and string stay separate even on the small emblems above the gate.
function galleryShield(c,x,y,width,height) {
    c.save();
    c.translate(x,y);
    c.scale(width/6,height/7);
    const {shape,stroke}=brushes(c);
    const brass=c.createLinearGradient(-2,-3,1,3.5);
    brass.addColorStop(0,"#ffeba0"); brass.addColorStop(.22,"#dfa038");
    brass.addColorStop(.45,"#fff2a0"); brass.addColorStop(.76,"#b96a18"); brass.addColorStop(1,"#ffc663");
    shape("M-3-2.8L0-3.5L3-2.8L2.85-.35Q2.65 1.95 0 3.5Q-2.65 1.95-2.85-.35Z",brass,.5);
    shape("M-2.45-2.37L0-2.9L2.45-2.37L2.3-.44Q2.14 1.44 0 2.84Q-2.14 1.44-2.3-.44Z","#122949",.23);
    shape("M-2.25-2.2L0-2.65L-.2 2.4Q-2 .9-2.25-.3Z","#194477",0);
    stroke("M-1.38-1.72L1.49 1.23","#faf4cf",.18);
    stroke("M-1.55-1.86Q1.6-1.9 1.59 1.38M-1.25 1.36L1.28-1.3","#ffc74d",.44);
    shape("M.37-1.09L1.72-1.8L1.16-.28Z","#fff2b0",.12);
    c.restore();
}

// Local coordinates are relative to the deck, shared with the builder.
function gallery(c,kind,layer,sheets) {
    // Each bay follows the front or return of the actual lookout. Uprights
    // stay vertical; the deck, handrail and head beam share the same pitch.
    function scaffold(line,height,ladder) {
        const {beam,peg,post}=scaffoldTimber(c,1208+kind);
        for(let i=1;i<line.length;i++) {
            const [x,y]=line[i-1], [u,v]=line[i];
            const shade=v<y;
            const low=i%2 ? -1 : -height, high=-height-1-low;
            beam(x,y+low,u,v+high,1.3,true);
            for(let j=3;j>=0;j--)
                beam(x,y-j*.7,u,v-j*.7,1.36,shade);
            beam(x,y+.76,u,v+.76,1.94,shade);
            for(const h of [height*.39,height])
                beam(x,y-h,u,v-h,1.56,shade);
        }
        for(const [x,y] of line) {
            post(x,y-height-.55,y+1.35,false);
            peg(x,y-height*.39);
            peg(x,y-height);
        }
        const steps=Math.round(height/2.5);
        for(let i=0;i<steps;i++) {
            const x=ladder+2*i/steps,y=-i*height/steps;
            beam(x,y,x+4,y,1);
        }
        for(const x of [ladder,ladder+4]) beam(x,1,x+2,-height,1.38);
    }
    // The opening is measured on the painting. Keep the recess behind the
    // archer and the roof, posts and sill in front, even while aiming.
    function lookout(x,y,w,h,opening) {
        const image=sheets[25].image;
        const sw=image.width/2,sh=image.height/2;
        c.save();
        c.translate(x,y);
        c.scale(w/768,h/512);
        if(layer===1) {
            const hole=new Path2D(opening);
            hole.rect(0,0,kind===0?924:768,512);
            c.clip(hole,"evenodd");
        } else {
            // Only the recess belongs to the back layer. Overlap the cut
            // slightly to avoid an antialiasing seam on small textures.
            c.beginPath();
            c.rect(174,24,420,368);
            c.clip();
        }
        c.imageSmoothingQuality="high";
        if(kind===0 && layer===1) {
            // The hut below shows more of its right wall. Widen the return
            // beyond the corner post, keeping the front and its crest intact.
            const corner=624;
            c.drawImage(image,0,0,sw*(corner+3)/768,sh,0,0,corner+3,512);
            c.drawImage(image,sw*corner/768,0,sw*(768-corner)/768,sh,corner,0,300,512);
        } else c.drawImage(image,(kind%2)*sw,(kind>>1)*sh,sw,sh,0,0,768,512);
        c.restore();
    }
    function lodge() {
        c.save();
        c.transform(1,.057,0,1,0,0);
        // The deck caps the lower lookout. Its underside extends back
        // under the eaves on the right, never across the three faces.
        if(layer!==0) {
            c.fillStyle="#412215";
            if(layer===1) {
                // Close the side bays against the shaded back wall while
                // keeping the shooting window clear for the archer.
                c.fillRect(-15.2,-13,8,11.5);
                c.fillRect(6,-13.5,14.4,11);
            }
            // Meet the level cut of the old roof under the slanting joists.
            // The sill is 2 map units below the deck, before this shear.
            c.fill(new Path2D("M-16-2H13L22-6V1.20L13 1.71L-16 3.37Z"));
            const {beam}=scaffoldTimber(c,18);
            for(const x of [-15.6,-6.2,3.2,12.7])
                beam(x,0,x,2.4,1.8);
            for(const x of [17.5,21.5])
                beam(x,(13-x)*.47,x,2,1.6,true);
            beam(-16,.6,13,.6,1.48);
            beam(13,.6,22,-3.6,1.48,true);
        }
        if(layer===2) scaffold([[-16,0],[-6.2,0],[13,0],[22,-4.2]],16,5.6);
        else lookout(-21.7,-30,41.5,31.5,"M278 265H484V370H278Z");
        if(layer===1) galleryShield(c,-.93,-3.1,5.85,6.9);
        c.restore();
    }
    function belfry() {
        if(layer===2) return scaffold([[-15,-3.5],[-7,0],[8,0],[16,-3.5]],16,-6);
        lookout(-23,-29,47,32,"M272 281H487V371H272Z");
        if(layer===1) galleryShield(c,.55,-1.3,6.1,6.9);
    }
    function bastion() {
        if(layer===2) return scaffold([[-9,-2],[-5,0],[5,0],[9,-2]],11,0);
        lookout(-12.4,-16,24.8,28,"M215 66H563V172H541L532 199H439V245H348V199H253L245 172H215Z");
        if(layer===1) galleryShield(c,0,1.45,3.65,6.15);
    }
    function merlon(x,y,width,height) {
        const keep=sheets[16], [sx,sy,sw,sh]=keep.cells[0];
        const {shape,stroke}=brushes(c);
        c.save();
        c.translate(x,y); c.scale(width/4,height/5);
        // The dressed block above the main gate, including its top bevel.
        const block="M-2 5V.77L-1.25 0L2 .12V4.3L1.4 5Z";
        shape(block,"#d1a169",.42);
        c.clip(new Path2D(block));
        c.drawImage(keep.image,sx+.237*sw,sy+.573*sh,.054*sw,.046*sh,-2,0,4,5);
        shape("M1.25 .8L2 .1V4.3L1.25 5Z","#75412775",.13);
        stroke("M-1.85 .77L1.24 .85L1.9 .18M-1.84 .95V4.4","#fff5ce",.22);
        stroke("M-1.8 2.77H1.2L2 2.13","#65341499",.15);
        c.restore();
    }
    function oriel(east,rear) {
        if(rear) {
            // A shaft of the keep's own ashlar under each rear parapet.
            // The west turret rises behind the conical roof of the front one.
            if(!east) {
                c.clip(new Path2D("M-13-13H13V23H1L-4.9 6Q-3.4 2-6.4 2Q-8.4 2-7 6L-13 20Z"));
            }
            if(layer===2) {
                const {beam,post}=scaffoldTimber(c,east?1214:1213);
                for(const x of [-6,5]) post(x,-2,22,x>0);
                for(let y=0;y<20;y+=10) {
                    beam(-6,y+10,5,y,1.25,true);
                    beam(-6,y+10,5,y+10,1.4);
                }
            } else if(layer===0) {
                const keep=sheets[16], [sx,sy,sw,sh]=keep.cells[0];
                c.save();
                c.clip(new Path2D("M-7 3H6.8L6.4 17L6.6 20L3.5 22H-6.6L-6 18Z"));
                c.imageSmoothingQuality="high";
                c.drawImage(keep.image,sx+(east?40.1:3.5)*sw/68,sy+67*sh/109,
                    12*sw/68,18*sh/109,-7,3,14,19);
                const shade=c.createLinearGradient(-7,0,6,0);
                shade.addColorStop(0,"#512c1e88"); shade.addColorStop(.18,"#fff1b522");
                shade.addColorStop(.55,"#854b260a"); shade.addColorStop(1,"#2b170ea3");
                c.fillStyle=shade; c.fillRect(-7,3,14,19);
                const shadow=c.createLinearGradient(0,7,0,12);
                shadow.addColorStop(0,"#401d0fc9"); shadow.addColorStop(1,"#401d0f00");
                c.fillStyle=shadow; c.fillRect(-7,7,14,5);
                const {stroke,shape}=brushes(c);
                stroke("M-6.8 6L-6.2 18L-6.6 22M6.5 6V18L6.7 21","#422010",.46);
                stroke("M-6.4 18.6L3.4 18.9L6.8 17.3M-6.5 20.4L3.4 20.7L7 19","#55361d",.47);
                stroke("M-6.3 19.1L3.4 19.4L6.6 17.9","#fff2bb",.42);
                // Continue the courses around the shaded return. The jamb
                // and the stone sill catch the light above the far wall.
                stroke("M3.4 9V19M-6.4 11H-3.7M1.3 11H3.4L6.5 10M-6.3 14.1H-3.7M1.3 14.1H3.4L6.5 13M-6.4 17.2H3.4L6.5 16","#643b287e",.22);
                const stone=c.createLinearGradient(-3.4,0,1.3,0);
                stone.addColorStop(0,"#fff1c9");stone.addColorStop(.6,"#e4bc8a");stone.addColorStop(1,"#a66b42");
                shape("M-3.55 16V12Q-3.55 9.8-1.25 9Q1.1 9.8 1.1 12V16Z",stone,.33);
                shape("M-2.84 15.3V12Q-2.84 10.6-1.25 9.9Q.4 10.6 .4 12V15.3Z","#391e12",.21);
                shape("M-2.38 15V12.2Q-2.38 11.1-1.1 10.72Q.04 11.1 .04 12.2V15Z","#ffbf49",.2);
                stroke("M-2.3 12L0 14.4M-2.3 13.6L-1 15M-2.3 14.4L0 12M-1.22 15L0 13.65","#78350a",.17);
                stroke("M-3.65 16.2H1.3M-6.3 17.5H3.4","#ffefc6",.28);
                c.restore();
                // Restore the actual crenellations in front of the shaft,
                // rather than placing a flat bottom edge on top of them.
                if(east) {
                    c.save();
                    c.clip(new Path2D("M-8 16L-5.7 16L-5.7 14H8V22.5H-8Z"));
                    c.drawImage(keep.image,sx+51*sw/68,sy+46*sh/109,
                        16*sw/68,8.5*sh/109,-8,14,16,8.5);
                    c.restore();
                }
            }
        }
        if(layer===2) return scaffold([[east?-9:-11,-2],[-5,0],[4,0],[east?8:9,-2]],10,-3);
        const w=rear?22:23;
        c.scale(w/22,1);
        if(layer===0) {
            const {shape,stroke}=brushes(c);
            const recess=c.createLinearGradient(0,-7,0,-1);
            recess.addColorStop(0,"#ae7854");recess.addColorStop(.55,"#472418");recess.addColorStop(1,"#301708");
            shape("M-8.25-5.3L-5.7-7.2H5.7L8.25-5.3V-.9L5 1H-5L-8.25-.9Z",recess,.29);
            stroke("M-6-6.9H6","#eac999",.45);
            stroke("M-5-5H5M-1.1-5V-6.6M1.3-5V-3","#42261a",.23);
            shape("M-6-2L0-3.7L6-2V0H-6Z","#94572e",.25);
            for(const x of [-5.7,5.7]) merlon(x,-10.2,3.3,4.9);
        }
        if(layer===1) {
            const {stroke,shape}=brushes(c);
            // Carry the arcaded frieze of the gate around the four towers.
            // The corbels below it land directly on the old shaft.
            const keep=sheets[16], [sx,sy,sw,sh]=keep.cells[0];
            const collar="M-8.55-4.1L-5.4-2.7H5.4L8.55-4.1V.1L7.6 2V5L6 8H4.9V5H2.7L2 8H.9L.5 5H-2L-2.5 8H-3.6L-4.1 5H-5.2L-5.5 7H-6.1L-7.8 3Z";
            shape(collar,"#623515",.35);
            c.save();
            c.clip(new Path2D(collar));
            c.imageSmoothingQuality="high";
            c.drawImage(keep.image,sx+.24*sw,sy+.607*sh,.332*sw,.101*sh,-8.6,-2.7,17.2,10.8);
            const curve=c.createLinearGradient(-8.5,0,8.5,0);
            curve.addColorStop(0,"#552c19b3");curve.addColorStop(.18,"#fff2ba22");
            curve.addColorStop(.65,"#fff2ba00");curve.addColorStop(1,"#29160bec");
            c.fillStyle=curve;c.fillRect(-9,-4,18,13);
            c.restore();
            for(const sign of [-1,1]) {
                merlon(7.24*sign,-8.5,2.73,5.6);
                merlon(3.96*sign,-7.95,2.89,5.4);
            }
            // Gilt edges on the string course follow the gatehouse stonework.
            stroke("M-8.4-1L-6-.3H6L8.4-1","#573322",.37);
            stroke("M-8.25-1.5L-6-.83H6L8.25-1.5","#ffecb5",.33);
            for(const x of [-4.55,-.65,3.43]) {
                stroke(`M${x-1.45} 4.7q0-3.3 1.45-3.42q1.45 .12 1.45 3.42`,"#462a16",.29);
                stroke(`M${x-1.7} 4.65q0-3.5 1.7-3.62`,"#ffefbd",.22);
            }
            galleryShield(c,0,-.3,3.48,5.6);
        }
    }
    // The galleries are painted at the size the hut and the fortress once had.
    const size=[.86,1,84/78,1][kind];
    c.save();
    c.scale(size,size);
    if(kind===0) lodge();
    if(kind===1) belfry();
    if(kind===2) {
        bastion();
        c.save();c.translate(41,6);bastion();c.restore();
    }
    if(kind===3) {
        // Stack the two pairs in one 96 x 64 cell without growing the atlas.
        for(const rear of [false,true]) for(const east of [false,true]) {
            c.save();
            c.translate(east?(rear?42:38):0,(rear?25:0)+(east?2:0));
            oriel(east,rear);
            c.restore();
        }
    }
    c.restore();
}

// Bake the 24 building steps once. Adjacent columns belonging to the same
// course share a quad. No new texture or pixel readback for a building site.
function castleSteps(step) {
    const layers=[[],[],[]];
    for(let bay=0;bay<4;bay++) {
        const rear=bay<2, east=bay%2, work=Math.min(6,step-bay*6);
        const x=east*48, base=rear?26:0, deck=(rear?39:14)+east*2, end=rear?64:26;
        if(work<0) continue;
        // Start with the work floor, then the shaft, the back wall and
        // finally the sill. Dismantle each scaffold as its bay is finished.
        for(let layer=0;layer<3;layer++) {
            if(layer===2 && work>=6 || layer!==2 && work<=0) continue;
            const top=layer===2 ? (work?base:deck-3) :
                work===6 ? base : deck+(rear?22:10)-(rear?6:4)*work-(layer?0:4);
            const row=Math.max(base,top);
            if(row<end) layers[layer].push({x,w:48,row,h:end-row,rear});
        }
    }
    return layers;
}
function buildingSteps(style) {
    if(style===3) return Array.from({length:24},(_,step)=>castleSteps(step));
    const cy=42;
    return Array.from({length:24},(_,step)=>{
        const layers=[[],[],[]];
        function course(layer,left,width,top) {
            const row=Math.max(0,Math.round(cy+top));
            const parts=layers[layer], last=parts.at(-1);
            if(last && last.row===row && last.x+last.w===left) last.w+=width;
            else parts.push({x:left,w:width,row});
        }
        const twin=style>=2;
        const span=style===0 ? 22 : style===1 ? 20 : 13;
        for(let wing=0;wing<=(twin?1:0);wing++) {
            const origin=25+wing*(style===2?44:45);
            const base=wing*(style===2?6:2);
            // A builder works on the left post first, then crosses the gate.
            const work=twin ? Math.max(0,Math.min(12,step-12*wing)) : step;
            for(let col=-span;col<span;col+=2) {
                const x=origin+col, centre=col+1;
                const edge=Math.abs(centre)/span;
                const side=style===0 ? Math.max(0,centre-11)*.45-centre*.057 :
                    Math.max(0,edge-.4)*(twin?5:7);
                const lift=base-side;
                const frame=step<4 ? lift-[2,6,11,15][step] : 0;
                if(step<4) course(2,x,2,frame);
                if(!work) continue;
                if(twin) {
                    // Set the rear crenellations before the front parapet.
                    const stone=work>=11 ? -17 : 10-2*work;
                    course(0,x,2,lift+stone-6);
                    course(1,x,2,lift+stone+(Math.abs(col)%6===1?1:0));
                } else if(work>=4) {
                    // First the recessed wall, then each upright from the rail
                    // to the eaves. Lay roof tiles from the hips to the ridge.
                    const eave=style===0?-12:-13;
                    const roof=work>=22 ? -32 : eave-(work-16)*(style===0?2:2.6)-edge*3;
                    const bay=centre < -6 ? 1 : centre>6 ? 2 : 0;
                    const front=work<16 ? Math.max(eave,2-(work-4)*1.6-bay*2) : roof;
                    const rear=work<16 ? Math.max(eave,-3-(work-4)*2.1) : roof;
                    course(0,x,2,lift+rear);
                    course(1,x,2,lift+front);
                }
            }
        }
        // The two scaffolds of a castle are separate quads, see the drawing below.
        if(step>=4 && style===2) layers[2].push({x:0,w:48,row:0},{x:48,w:48,row:0});
        else if(step>=4) course(2,0,96,-cy);
        return layers;
    });
}
const siteSteps=[0,1,2,3].map(buildingSteps);

// Keep the stave outside the face in the two foreshortened views.
// The projectile and the painter share the exact same bow-hand position.
function bowSpread(dy) {
    return dy<-.95 ? -3.41 : dy<-.57 ? 2.43 : dy>.95 ? -3.56 : dy>.72 ? -2.04 : -1.49;
}

function archer(c, angle, frame, layer, rank=0) {
    const {ink,stroke,shape,oval,wash}=brushes(c);
    const dx=Math.cos(angle), dy=Math.sin(angle);
    const at=(f,s,h)=>[dx*f-dy*s,.56*(dy*f+dx*s)-h];
    const walk=frame<8 ? Math.PI*frame/4 : 0;

    const pull=frame===9 ? .34 : frame===10 ? .72 : frame===11 ? 1 : 0;
    const aiming=frame>=9;
    const brace=frame===16;
    const lower=frame===14?.32:frame===15?.74:brace?.5:aiming?0:1;
    const skin=wash(-1,-14,1,-9.7,"#a34c24","#ffcd83","#ffdfa3","#e79456","#893c20");
    const hair=wash(-1,-13,0,-9,"#402018","#a65328","#7c391b","#442016");
    function limb(a,b,d,w,shade) {
        const p=`M${a}L${b}L${d}`;
        stroke(p,ink,w+.52);
        stroke(p,shade,w);
        c.save(); c.translate(-.17,-.21);
        stroke(p,"#ffcf7c75",w*.45);
        c.restore();
    }
    if(layer==="legs") for(const s of [-1,1]) {
        const stride=(frame<8?Math.sin(walk):-.42)*s, lift=Math.max(0,-Math.cos(walk)*s)*(frame<8?1:0);
        const ankle=at(2.87*stride,s*1.43,1+lift);
        limb(at(0,s,5.4),at(1.7*stride+lift,s*1.36,3.5+lift),ankle,2.24,"#633624");
        if(leatherBoot(c,...ankle,dx)) continue;
        oval(...ankle,1.24,.94,"#7e4729",.34);
        oval(...at(2.87*stride+.52,s,.6+lift),1.29,.63,"#532c1e",.32);
        oval(...at(2.42*stride,s,2.33+lift),1.14,.43,"#9a552f",.21);
        oval(...at(2.87*stride+.79,s,.99+lift),.63,.16,"#d99756");
    }
    if(layer==="legs") return;
    function quiver() {
        const from=at(-2,1.35,6), top=at(-3.03,2.22,11.4);
        limb(from,top,top,2.16,"#99421f");
        for(const j of [7.1,9.9,10.7])
            oval(...at(-2-(j-6)*.19,1.35+(j-6)*.16,j),1.1,.3,"#d79743",.14);
        oval(...top,1.23,.52,"#eab34f",.29);
        oval(...top,.92,.34,"#4b2016");
    }
    // One silhouette from the shoulder seam through the elbow to the palm.
    // The bracer sits inside that contour, with no dark join at the wrist.
    function sleeve(root,elbow,wrist,near) {
        const path=`M${root}L${elbow}L${wrist}`;
        const upper=`M${root}L${elbow}`;
        const w=near?2.16:1.84;
        stroke(upper,ink,w+.7);
        stroke(path,ink,w+.48);
        stroke(path,near?"#b36836":"#824528",w);
        const length=Math.hypot(elbow[0]-root[0],elbow[1]-root[1]);
        c.save();
        c.translate(...root);
        c.rotate(Math.atan2(elbow[1]-root[1],elbow[0]-root[0]));
        const cloth=wash(0,-1.27,0,1.27,"#65371e","#b47c47","#e8bc78","#cd914f","#71351f");
        stroke("M-.15 0H"+length,cloth,w+.24);
        for(const portion of [.42,.73]) {
            const a=length*portion;
            stroke("M"+a+" -.94q-.5 1 .19 1.94","#56271e94",.32);
            stroke("M"+(a-.21)+" -.74q-.33.64 .14 1.06","#ffdb90",.21);
        }
        c.restore();
        const x=wrist[0]-elbow[0],y=wrist[1]-elbow[1],len=Math.hypot(x,y);
        if(len>.62) {
            c.save();
            c.translate(...elbow);
            c.rotate(Math.atan2(y,x));
            const leather=wash(0,-w*.5,0,w*.5,"#ffcc78","#b76a34","#73351e","#52271b");
            stroke(`M0 0H${len}`,leather,w*.95);
            stroke(`M${len*.54} ${-.46*w}v${.92*w}`,"#e4a354",.24);
            c.restore();
        }
    }
    const spread=bowSpread(dy);
    const fall=frame>=17, loose=layer==="loose";
    const grip=fall ? (frame===17?[4.4,-8.7]:frame===18?[3,-11.6]:[3.8,-7.7]) : at(5-.4*lower,spread-.53*lower,10.2-3.28*lower);
    // Let the draw hand follow through behind the cheek before it descends.
    const hand=fall ? (frame===17?[-2.8,-5.7]:frame===18?[-3.4,-9.6]:[2.2,-6.8]) : pull ? at(3.42-pull*4.24,.38,9.67) :
        frame===12 ? at(-1.51,.63,9.94) : frame===13 ? at(-1.94,.97,9.67) :
        frame===14 ? at(-1.25,1.3,8.35) : frame===15 ? at(.26,1.56,7.14) :
        brace ? at(1.7,.98,10.38) : at(1.6,1,6.81);
    function fingers(palm) {
        oval(...palm,.92,.89,wash(0,palm[1]-.81,0,palm[1]+.8,"#ffe7b3","#fabd7c","#af5c2d"),.26);
        stroke(`M${palm[0]-.44} ${palm[1]+.15}l.71.12`,"#934723",.13);
    }
    function holdBow() {
        const bowRoot=at(.12,-1.32,8.76);
        const bowElbow=at(2.53-1.06*lower,(spread-1.32)*.5,9.17-2.79*lower);
        if(!loose) sleeve(bowRoot,fall?[2.1,grip[1]+.5]:bowElbow,grip,false);
        if(fall) return fingers(grip);
        c.save();
        if(!loose) c.translate(...grip);
        const tilt=loose?0:.11+lower*(.50+.14*Math.max(0,dy))+
            (frame===12?-.065:frame===13?.09:brace?.32:0);
        const height=(1-pull*.09)*(dy<-.57?.79:1);
        c.rotate(tilt);
        c.scale(1+pull*.23,height);
        const arc="M-2.04-6.52Q-2.41-5.84-1.54-5.83Q.49-3.14 0 0Q.49 3.14-1.54 5.83Q-2.41 5.84-2.04 6.52";
        stroke(arc,ink,1.19);
        stroke(arc,"#b66424",.77);
        stroke(arc,"#ffcf65",.36);
        for(const y of [-1.2,-.65,.65,1.2]) stroke(`M-.42 ${y}h.91`,"#ffe295",.37);
        c.scale(1/(1+pull*.23),1/height);
        c.rotate(-tilt);
        const tip=s=>[-2.04*(1+pull*.23)*Math.cos(tilt)-s*6.52*height*Math.sin(tilt),
            -2.04*(1+pull*.23)*Math.sin(tilt)+s*6.52*height*Math.cos(tilt)];
        const nock=pull?[hand[0]-grip[0],hand[1]-grip[1]]:[(frame===12?-1.04:-2.04)*Math.cos(tilt),-2.04*Math.sin(tilt)];
        const string=`M${tip(-1)}L${nock}L${tip(1)}`;
        stroke(string,"#3a231b",.54);
        stroke(string,"#fff0be",.27);
        if(pull) {
            const dir=Math.atan2(-nock[1],-nock[0]);
            const tipX=Math.cos(dir)*2.27, tipY=Math.sin(dir)*2.27;
            const shaft=`M${nock}L${tipX} ${tipY}`;
            stroke(shaft,ink,1.01);
            stroke(shaft,"#ffc972",.57);
            oval(tipX,tipY,.89,.46,"#d2e9ef",.23,dir);
        }
        c.restore();
        if(!loose) fingers(grip);
    }
    const behind=dy<-.3;
    if(loose || layer==="rear") return holdBow();
    if(layer==="arms") {
        if(!behind) holdBow();
        const shoulder=at(-.38,1.38,8.91);
        const elbow=fall ? (frame===17?[-2.4,-7.2]:frame===18?[-2.5,-7.8]:[-.3,-6.2]) : pull ? at(1-3.72*pull,2.42,7.51+pull*1.05) :
            frame===12 ? at(-3.17,2.36,8.86) : frame===13 ? at(-3.34,2.39,8.02) :
            frame===14 ? at(-2.87,2.54,6.91) : frame===15 ? at(-1.52,2.46,6.22) :
            brace ? at(.68,2.13,7.23) : at(-.69,2.42,6.21);
        sleeve(shoulder,elbow,hand,true);
        fingers(hand);
        return;
    }
    const front=dy>.73;
    if(layer==="hood") {
        if(workerFace(c,angle,true)) {
            const mantle=wash(-3.5,-11,2.4,-8.6,"#393939","#bdbdbd","#6c6c6c","#414141","#8b8b8b");
            if(!front) {
                shape("M-3.51-13.4Q-4.1-11.82-3.76-10.63L-4.52-9.17Q-3.12-8.91-2.27-9.24L-.62-9.88Q-2.5-10.42-2.32-12.31Z",mantle,.24);
                stroke("M-3.56-10.04Q-2.86-10.24-2.62-11.33","#ccc",.24);
            }
            shape("M-3.52-10.19Q-.52-8.83 2.64-9.98L3.23-9.04Q1.06-8.73-.11-7.7Q-1.42-8.54-3.74-8.9Z",mantle,.24);
            stroke("M-2.9-9.94Q-.45-8.59 1.99-9.56","#eee",.26);
            oval(-.07,-8.65,.39,.39,"#ccc",.18);
            return;
        }
        const back=dy<-.65, three=dy>.3;
        const cloth=wash(-2.8,-15,2.8,-10,"#747474","#efefef","#aaaaaa","#505050","#838383");
        const outline=back
            ? "M-3.89-9Q-3.3-10.1-3.85-12.9L-2.99-15.1Q-.97-16.9.42-16.53L3.14-14.93Q4.02-12.05 3.04-10L3.84-8.77L.25-7.56Z"
            : front
            ? "M-4.26-8.32Q-3.16-9.56-3.72-12.15Q-4.29-14.82-.32-16.68Q2.83-16.16 3.55-13.42L3.32-10.26L4.13-8.26L1.94-8.9L2.64-12.38Q2.35-14.43.08-14.98Q-2.51-14.26-2.78-12.42L-1.99-9.01Z"
            : three
            ? "M-4.15-8.74L-3.52-10.37Q-5.01-14.1-.29-16.49Q2.75-16.31 3.52-13.68Q2.93-14.61 1.31-14.72Q-1.83-13.9-1.86-11.41L-.98-9.09Z"
            : "M-4.2-8.57L-3.12-10.17L-3.99-11.62L-3.19-14.35Q-1.47-16.26 1.55-16.44L3.28-14.64Q.83-15.13-.83-12.48L-1.36-10.51L.12-8.84Z";
        shape(outline,cloth,.31);
        c.save();c.clip(new Path2D(outline));
        stroke("M-3.43-10.41Q-2.75-14.45.75-16.48","#fff9",.54);
        stroke("M-3.3-9Q-2.12-11.77-1.76-12.12","#2229",.58);
        stroke("M-3.56-9.2Q-2.61-10.17-2.23-11.53","#fffd",.32);
        if(back) {
            stroke("M-2.86-11.45Q-.41-9.03 2.29-13.82Q1.74-10.72-.52-9.71","#343434",.45);
            stroke("M-2.78-11.03Q-.95-9.03 1.21-11.33","#ddd",.32);
        }
        c.restore();
        shape("M-3.55-9.59Q-1-9.78.98-8.87L3.19-9.6L2.33-8.23L.49-7.67Q-1.09-8.64-3.62-8.34Z",
            wash(0,-9.65,0,-7.82,"#565656","#eee","#747474","#353535"),.26);
        return;
    }
    if(layer==="gear") {
        const metal=rank===2;
        if(!metal) {
            const band="M-3.42-13.27Q-.44-15.42 3.19-14.08";
            stroke(band,ink,1.52);
            stroke(band,wash(-3,-13,3,-13,"#63311a","#cd7537","#87401e"),1.08);
            for(let i=-2;i<=2;i++) oval(i*1.28,-14.54+.14*i*i-.14*i,.22,.22,"#ffdb82",.12);
            shape("M-3-13.47L-1.77-13.94L-2.06-11.76L-2.81-11.62Z","#80391b",.21);
        } else if(!steelCap(c,behind)) {
            const steel=wash(-2,-15,2,-13,"#485463","#e7f9ff","#9caeba","#475365","#bbd4dc");
            shape("M-3.34-12.98Q-3.21-16.52 .19-16.86Q3.14-16.38 3.33-13.31Q.25-14.27-3.34-12.98Z",steel,.43);
            stroke("M-3.33-13Q-.23-14.21 3.24-13.39",ink,.79);
            stroke("M-3.33-13Q-.23-14.21 3.24-13.39","#ffcf71",.36);
            stroke("M-.89-13.77Q-.91-15.82 .3-16.86","#fff",.4);
            stroke("M-2.19-13.72Q-1.92-15.86 .3-16.86","#323c4d",.31);
            oval(.27,-16.91,.54,.35,"#efbe61",.22);
            if(!front) shape("M-2.62-13.05L-1.53-13.35L-1.8-10.61L-2.56-10.96Z",steel,.27);
        }
        c.save();
        c.translate(...at(-.76,1.52,8.55));
        c.scale(metal?1.16:1.04,1);
        const plate=wash(-1.48,-1.15,1.28,.86,...(metal?
            ["#485467","#f7ffff","#879ead","#36445a"]:["#67321f","#d98a43","#93421e","#522418"]));
        if(metal) shape("M-1.66-.01L-1.68 1.52Q0 2.16 1.6 1.15L1.34-.73Z",plate,.33);
        if(metal && pauldron(c)) { c.restore(); return; }
        shape("M-1.68.64Q-1.72-1.61 .08-1.5Q1.5-1.48 1.65.33Q.34 1.2-1.68.64Z",plate,.37);
        stroke("M-1.54.48Q.17.94 1.46.25",metal?"#ffda81":"#f1b467",.29);
        oval(-.94,.01,.22,.22,"#fff0bb",.12);
        c.restore();
        return;
    }
    if(dy>=0) quiver();
    c.save();
    c.scale(1.38,1);
    shape("M-2.36-5L-2-9.67Q0-11.3 2-9.67L2.36-5Q0-4.31-2.36-5Z",
        rank===2?wash(-2,-8,2,-7,"#334054","#e3f3fa","#768798","#303c4a"):
        rank===1?wash(-2,-9,2,-6,"#e6a452","#904a22","#51291b"):
        wash(-2,-8,2,-7,"#93613b","#ffe5a7","#a96f3c"),.43);
    stroke("M-2-6.1Q0-5.62 2-6.1",ink,.92);
    for(let i=0;i<rank;i++) {
        c.save(); c.translate(0,i*.7);
        stroke("M-2.41-5.44Q0-4.91 2.41-5.44",ink,1.04);
        stroke("M-2.41-5.44Q0-4.91 2.41-5.44",rank===2?"#b3c5d1":"#bd6b34",.55);
        c.restore();
    }
    stroke("M-2-9.8L2-6.46",ink,1.06);
    stroke("M-2-9.91L2-6.52","#d39852",.46);
    shape("M-.48-6.4h1v.91h-1Z","#ffda75",.16);
    c.restore();
    if(workerFace(c,angle)) {
        if(dy<0) quiver();
        return;
    }
    oval(0,-11.86,2.65,2.87,hair,.36);
    if(dy>=-.3) {
        oval(.76*dx,-11.67,2.4,2.57,skin,.21);
        for(const s of [-1,1]) if(dy>.57||s===1) {
            const [ex,ey]=at(1.73,s*.96,12.43+dy*.77);
            oval(ex,ey,.45,.53,"#ffe6b5");
            oval(ex+.1,ey+.04,.26,.46,"#2b1a12");
            oval(ex+.15,ey-.15,.095,.12,"#fff");
            stroke(`M${ex-.46} ${ey-.66}q.52-.21 .95.02`,"#67301a",.24);
        }
        const nx=dx*2.53,ny=front?-11.44:-11.26;
        oval(nx,ny,.77,.64,"#ed995a",.18);
        oval(nx-.07,ny-.21,.46,.23,"#ffe1a3");
        oval(nx*.59,-10.2,.64,.23,"#6e321d",0,-.08);
        stroke(`M${nx*.59-.44}-9.94h.76`,"#ffd8a2",.17);
        const earx=front?-3.05:-1.42*dx-1;
        for(let k=0;k<3;k++) oval(earx+.41*k,-11.5-.74*k,.64,.96,hair,.15,-.43);
        oval(earx+.82,-11.35,.57,.72,"#e39154",.21,-.18);
        oval(earx+.87,-11.36,.26,.38,"#a45432");
        shape("M-2.1-12.24Q-1.2-15.63 2.56-13.76Q1.69-13.21 .24-13.23L.76-12.85Q-.72-12.66-1.66-11.54Z",hair,.18);
        stroke("M-1.44-12.75Q-.16-13.86 1.6-13.64","#ec9844",.3);
    } else {
        for(let k=-2;k<=2;k++) oval(k*.98,-11+Math.abs(k)*-.34,.74,1.24,hair,.12,-.21);
    }
    if(dy<0) quiver();
}

// The flying arrow against its painted size: a little smaller than the archer's own.
const ARROW_SIZE = .72;
// Shoulder drop behind the sill of the hut, tower, fortress and castle.
const watchDrop = [2.4,1.7,1.85,.7];

export function archerPortrait(color="#13b7bb",rank=0) { return bowFace(0,color,rank); }

const atlasId=Symbol("archery");
// The forward views have no rear arm layer. Pack two follow-through poses
// and a shielding pose in those empty cells and the strip beside the glow.
function armCell(view,pose,rear) {
    if(pose<6) return [pose*24+(rear?144:0),48+view*24];
    const cell=10*(pose-6)+view+(rear?7:0);
    return cell<24 ? [144+24*(cell%6),120+24*Math.floor(cell/6)] : [48+24*(cell-24),216];
}
const arms=Array.from({length:7},(_,view)=>Array.from({length:9},(_,pose)=>({
    front:armCell(view,pose,false), back:view<3?armCell(view,pose,true):null
})));
function paint(texture,density,sheets) {
    const image=document.createElement("canvas");
    image.width=384*density;
    image.height=502*density;
    const c=image.getContext("2d");
    const place=(x,y)=>c.setTransform(density,0,0,density,x*density,y*density);
    for(let kind=0;kind<4;kind++) for(let layer=0;layer<3;layer++) {
        place(96*kind+25,244+layer*64+(kind===3?14:42));
        gallery(c,kind,layer,sheets);
    }
    // Empty cells beside the last arm row. The bow leaves the hand on impact.
    place(204,228);
    archer(c,0,8,"loose");
    for(let k=0;k<3;k++) {
        place(228+24*k,236);
        archer(c,0,17+k,"arms");
    }
    // Reuse the arm poses across all ranks and eight walking frames.
    // Each view occupies one row. Legs and armour fit in the old top margin.
    for(let view=0;view<=6;view++) {
        const angle=(view-3)*Math.PI/6;
        for(let frame=0;frame<8;frame++) {
            place(6+12*(frame+8*(view%2)),8+11*Math.floor(view/2));
            archer(c,angle,frame,"legs");
        }
        place(201+12*view,23);
        archer(c,angle,8,"legs");
        for(let pose=0;pose<arms[view].length;pose++) {
            const {front,back}=arms[view][pose];
            place(12+front[0],20+front[1]);
            archer(c,angle,8+pose,"arms");
            if(back) {
                place(12+back[0],20+back[1]);
                archer(c,angle,8+pose,"rear");
            }
        }
        for(let rank=0;rank<3;rank++) {
            place(300+24*rank,68+24*view);
            archer(c,angle,8,"body",rank);
            if(rank) {
                place(293+13*view,19+22*(rank-1));
                archer(c,angle,8,"gear",rank);
            }
        }
        place(372,68+24*view);
        archer(c,angle,8,"hood");
    }
    const {oval,stroke,shape,ink}=brushes(c);
    for(let count=1;count<=3;count++) {
        place(210+count*8,34);
        for(let i=0;i<count;i++) {
            const x=i*.96-(count-1)*.48, y=-2.8-i%2*.57;
            stroke(`M0 0L${x} ${y}`,ink,.72);
            stroke(`M0 0L${x} ${y}`,"#e6b367",.33);
            oval(x,y,.4,1,i===1?"#fff1c7":"#c94026",.2,-.35);
        }
    }
    // A steel bodkin, silk binding, goose feathers and a red cock feather.
    // Pre-rotate the shaft and fragments once, including at low detail.
    for(let k=0;k<48;k++) {
        place((k%24)*16+8,446+16*Math.floor(k/24));
        c.rotate(k*Math.PI/24);
        // The bevel stays light on the sunward edge as the arrow turns.
        const sun=k*Math.PI/24;
        c.save();
        if(Math.cos(sun)<Math.sin(sun)*.65) c.scale(1,-1);
        stroke("M-6.36 0H5",ink,1.52);
        stroke("M-6.36 0H5","#a85221",.99);
        stroke("M-6.24-.14H3.88","#efab4b",.64);
        stroke("M-2.17-.24H2.42","#fff2b0",.32);
        shape("M3.4-.48L3.28-1.36L6.72 0L3.28 1.36L3.4.48H2.68V-.48Z","#415769",.4);
        shape("M3.52-1.1L6.44 0H3.7L2.79-.32H3.65Z","#e4f3fc",0);
        stroke("M3.8 0L6.3 0","#a4bcc8",.25);
        c.restore();
        stroke("M2.48-.48L2.23.45M1.96-.47L1.71.45","#87321c",.4);
        shape("M-2.17-.27Q-3.85-1.72-6.48-1.51L-5.91-.77L-6.19-.69L-5.67-.27Z","#ffeac2",.33);
        shape("M-2.17.27Q-3.85 1.72-6.48 1.51L-5.91.77L-6.19.69L-5.67.27Z","#c63220",.33);
        stroke("M-5.33-.56L-5.96-1.24M-4.4-.51L-5.01-1.12","#b78958",.18);
        stroke("M-5.51.6L-4.13.55L-3.23.41","#ff9363",.32);
        if(k>=24) continue;
        place(k*16+8,478);
        c.rotate(k*Math.PI/12);
        shape("M-2.17 .23L-1.14-.65L2.11-.27L.37.47Z","#eda64a",.26);
        shape("M-2.07 .17L-1.14-.65L2.11-.27L-.79-.13Z","#fffde5",0);
        place(k*16+8,494);
        c.rotate(k*Math.PI/12);
        const wake=c.createLinearGradient(-6.5,0,6.5,0);
        wake.addColorStop(0,"#ffffff00");
        wake.addColorStop(.82,"#fff");
        wake.addColorStop(1,"#ffffff9c");
        shape("M-6.5 0Q5.73-1.41 6.5 0Q5.73 1.41-6.5 0Z",wake,0);
    }
    place(274,10);
    shape("M-3.76-.62L-.9-.87L-1.47-3.65L.35-1L2.7-2.51L1.04-.27L3.77.54L.94.84L1.34 3.65L-.4 1.17L-2.84 2.66L-1.09.34Z","#ffcb53",0);
    shape("M-2.46-.31L-.54-.46L-.75-2.22L.41-.56L1.94-1.47L.59-.06L2.53.33L.42.5L.77 2.4L-.39.52L-1.75 1.54L-.59.12Z","#fffef1",0);
    place(16,230);
    const light=c.createRadialGradient(0,0,.12,0,0,11);
    light.addColorStop(0,"#fffedf");
    light.addColorStop(.21,"#ffd62fbb");
    light.addColorStop(.53,"#ff671450");
    light.addColorStop(1,"#ff4a0400");
    oval(0,0,11,11,light);
    place(36,230);
    oval(0,0,.75,.93,"#fff");
    const pixels=c.getImageData(0,0,image.width,image.height).data;
    // Same limestone treatment as Art.ApplyPainting on the parent castle.
    for(let y=244*density;y<372*density;y++) for(let x=288*density;x<384*density;x++) {
        const k=(y*image.width+x)*4;
        const r=pixels[k],g=pixels[k+1],b=pixels[k+2];
        if(r>=g && g>b) {
            const stone=(r+2*g+b)/4;
            const weight=Math.min(84,Math.max(24,155-(r-g)))/100;
            for(let j=k;j<k+3;j++) pixels[j]+=weight*(stone-pixels[j]);
        }
    }
    // Recover mortar lines and tile edges lost to resampling the small
    // gallery plate. Cache only the three luminance rows around the brush.
    const row=image.width, detail=new Uint8Array(row*3);
    for(let y=244*density;y<372*density;y++) {
        const next=y%3*row, current=(y+2)%3*row, above=(y+1)%3*row;
        for(let x=0,k=y*row*4;x<row;x++,k+=4)
            detail[next+x]=(pixels[k]+2*pixels[k+1]+pixels[k+2])/4;
        if(y<244*density+2) continue;
        for(let x=1,k=((y-1)*row+1)*4;x<row-1;x++,k+=4) {
            if(pixels[k+3]<240) continue;
            const edge=detail[current+x]-(detail[current+x-1]+detail[current+x+1]+detail[above+x]+detail[next+x])*.25;
            const light=Math.min(19,Math.max(-25,edge*(x<288*density?1.6:1.04)));
            for(let j=k;j<k+3;j++) pixels[j]+=light;
        }
    }
    texture(atlasId,image.width,image.height,density,pixels);
    image.width=image.height=0;
}

// spare: a world with ships has less room for pictures, three points are enough there.
export function createArchery(texture,draw,sheets,spare) {
    let density=0, batch=new Float32Array(16*128);
    let flight;
    function render(scale,height,reduced,bytes,coarse=reduced,deferArrows=false) {
        const wanted=coarse?2:spare?.()?3:4;
        if(density<wanted) {
            density=wanted;
            paint(texture,density,sheets);
        }
        const data=new Float32Array(bytes.slice().buffer);
        let n=0, firstArrow=-1;
        function part(x,y,z,cx,cy,u,v,w,h,side=1,color=0xffffff) {
            if(n+16>batch.length) {
                const larger=new Float32Array(batch.length*2);
                larger.set(batch);
                batch=larger;
            }
            batch[n++]=x-scale*(side<0?w-cx:cx); batch[n++]=y-scale*cy;
            batch[n++]=w*scale; batch[n++]=h*scale;
            batch[n++]=side<0?u+w:u; batch[n++]=v;
            batch[n++]=0; batch[n++]=0;
            batch[n++]=side*w; batch[n++]=h;
            batch[n++]=z; batch[n++]=0;
            batch[n++]=(color>>16)/255; batch[n++]=((color>>8)&255)/255;
            batch[n++]=(color&255)/255; batch[n++]=1;
        }
        // Fall backwards over one hip. The boots trail the shoulders, the bow
        // turns freely and lands a beat later. All times are simulation ticks.
        function fall(x,y,z,side,rank,color,age,ammo) {
            const ramp=(start,length)=>Math.min(1,Math.max(0,(age-start)/length));
            const ease=t=>t*t*(3-2*t);
            const fade=1-ease(ramp(58,37)), t=ramp(3,27);
            const recoil=Math.sin(Math.PI*ramp(0,8));
            const bounce=Math.sin(Math.PI*ramp(30,8));
            const hipX=-12*(1-(1-t)**2)-.7*recoil-1.6*ease(ramp(30,12));
            const hipY=-3.95+.65*recoil-4*4*t*(1-t)+1.2*t-.93*bounce;
            const lean=.16*recoil-1.54*ease(t)+.15*bounce;
            const legs=-1.42*ease(ramp(8,27))-.29*Math.sin(Math.PI*ramp(18,16));
            function piece(px,py,a,u,v,w,h,sx=.94,sy=.79,rgb=0xffffff,opacity=1) {
                part(x+side*px*scale,y+py*scale,z,0,0,u,v,w,h,side,rgb);
                const j=n-16;
                batch[j+2]*=sx; batch[j+3]*=sy;
                batch[j]=x+(side*px-w*sx*.5)*scale;
                batch[j+1]=y+(py-h*sy*.5)*scale;
                batch[j+6]=7+side*a; batch[j+7]=-201;
                batch[j+15]=opacity*fade;
                z+=.000001;
            }
            function body(cx,cy,u,v,w,h,a=lean,rgb) {
                const rx=(w*.5-cx)*.94, ry=(h*.5-cy+5)*.79;
                piece(hipX+rx*Math.cos(a)-ry*Math.sin(a),hipY+ry*Math.cos(a)+rx*Math.sin(a),
                    a,u,v,w,h,.94,.79,rgb);
            }
            body(6,8,231,15,12,11,legs);
            const shafts=Math.ceil(ammo/2);
            if(shafts) body(7.03,16.15,206+8*shafts,28,8,8);
            body(6,17,294+24*rank,123,12,15);
            body(5,17,367,123,10,10,lean,color);
            const pose=age<11?0:age<25?1:2;
            if(age<3) body(12,20,0,120,24,24);
            else body(12,20,216+pose*24,216,24,24);
            if(rank) body(6,19,326,22*(rank-1),13,16);
            if(age>=3) {
                const b=ramp(3,32), hop=Math.sin(Math.PI*ramp(35,8));
                piece(4+6*b+1.4*ease(ramp(35,9)),-6+5*b-34*b*(1-b)-1.4*hop,
                    .61+4.05*b+.24*hop,192,216,24,24,.87,.82);
            }
            // Only a loaded quiver can shed a shaft.
            if(ammo && age>=11) {
                const p=ramp(11,28);
                piece(-11-17*p,-13+13*p-31*p*(1-p),-1.7+4.74*p,0,438,16,16,.55,.55);
            }
            const dust=ramp(29,15);
            if(dust>0 && dust<1 && !reduced) for(let j=0;j<5;j++) {
                const size=.6+dust*.74;
                piece(-15+(j-2)*(1+2*dust),-1-(j%2+1)*dust*1.6,0,34,228,4,4,
                    size,size*.7,0xf6d598,.68*Math.sin(Math.PI*dust));
            }
        }
        // Use the main building fire shader (including the reduced-detail
        // variant), sized to the annex alone. Time is simulation time.
        function flame(x,y,z,w,h,phase,time,seed) {
            part(x,y,z,w*.5,h,0,0,w,h);
            batch[n-5]=11;
            batch[n-4]=phase;
            batch[n-3]=time;
            batch[n-2]=seed;
            batch[n-1]=0;
        }
        // 18 floats per BrowserArchery entry. Place the front rail after
        // archers to blend its curved highlights over their boots. The
        // translucent fire and sparks must blend over the finished rail.
        // The last one is the share left of a building that hides the build cursor.
        let veilFrom=0, veil=1;
        function applyVeil() {
            if(veil<1) for(let j=veilFrom;j<n;j+=16) if(batch[j+11]!==11) batch[j+15]*=veil;
            veilFrom=n;
        }
        for(let pass=0;pass<3;pass++) for(let i=0;i<data.length;i+=18) {
            applyVeil();
            // Arrows in flight stay fully visible.
            veil=pass===2 ? 1 : data[i+17];
            const kind=data[i], x=data[i+1], y=data[i+2], z=data[i+3];
            const fire=data[i+14]===1, burn=data[i+15];
            if(kind>=0) {
                if(pass===2) continue;
                const style=data[i+16], elapsed=20-burn;
                const tint=!burn?0xffffff:0x010101*Math.round(255-185*Math.min(1,elapsed/9));
                const cy=style===3?14:42;
                const rearX=style===3?data[i+9]*scale:0, rearY=style===3?data[i+10]*scale:0;
                // The second bastion of a landmark castle, relative to the painted pair.
                const dx=style===2?data[i+9]*scale:0, dy=style===2?data[i+10]*scale:0;
                if(kind<100) {
                    const progress=kind*24/100;
                    const layers=siteSteps[style][Math.min(23,style===3?Math.floor(progress):Math.round(progress))];
                    for(let layer=pass;layer<=(pass?2:0);layer++) {
                        const depth=z+(layer===2?.000025:pass*.00002);
                        for(const {x:left,w,row,h=64-row,rear} of layers[layer])
                            part(x+(rear?rearX:left>=48?dx:0),y+(rear?rearY:left>=48?dy:0),depth,
                                25-left,(rear?39:cy)-row,96*style+left,244+64*layer+row,w,h);
                    }
                    continue;
                }
                const split=dx||dy;
                if(style===3) {
                    part(x+rearX,y+rearY,z+pass*.00002,25,39-26,288,244+pass*64+26,96,38,1,tint);
                    if(burn>0) batch[n-1]=Math.min(1,burn/5);
                }
                part(x,y,z+pass*.00002,25,cy,96*style,244+pass*64,split?48:96,style===3?26:64,1,tint);
                if(burn>0) batch[n-1]=Math.min(1,burn/5);
                if(split) {
                    part(x+dx,y+dy,z+pass*.00002,-23,cy,96*style+48,244+pass*64,48,64,1,tint);
                    if(burn>0) batch[n-1]=Math.min(1,burn/5);
                }
                if(pass && burn>0) {
                    const w=[34,32,23,24][style],h=[36,46,30,36][style];
                    flame(x,y+(style===3?6:1)*scale,z+.00003,w,h,elapsed/20,elapsed,12);
                    if(style===2) flame(x+44*scale+dx,y+7*scale+dy,z+.00003,w,h,elapsed/20,elapsed,27);
                    if(style===3) {
                        flame(x+38*scale,y+8*scale,z+.00003,21,h,elapsed/20,elapsed,8);
                        flame(x+rearX,y+rearY+6*scale,z+.00003,20,h,elapsed/20,elapsed,3);
                        flame(x+rearX+42*scale,y+rearY+8*scale,z+.00003,20,h,elapsed/20,elapsed,19);
                    }
                }
                continue;
            }
            if(pass===1) continue;
            const angle=(Math.round(data[i+4])+12)%12, phase=data[i+5], color=data[i+6],
                rank=data[i+7], age=data[i+8];
            const sink=kind===-2?data[i+15]:0;
            const side=angle>3&&angle<9?-1:1;
            const facing=angle<=3?angle+3:angle<=9?9-angle:angle-9;
            if(kind===-3) {
                if(pass===0 && age<95) fall(x,y,z,side,rank,color,age,data[i+13]);
                continue;
            }
            const bearing=(facing-3)*Math.PI/6;
            const dxView=Math.cos(bearing), dyView=Math.sin(bearing);
            const count=Math.ceil(data[i+13]/2);
            // The lookout has a six-unit opening like a knight on watch.
            // At rest only the head and shoulders show above each sill.
            const lookout=kind===-1;
            const sx=lookout ? .76 : .94, sy=lookout ? .74 : .79;
            const rest=lookout ? watchDrop[data[i+16]] : 0;
            const rise=lookout ? .75 : 0;
            const shot=age>=0&&age<31;
            const ready=lookout && shot ? Math.min(1,(age+1)/6,(31-age)/13) : 0;
            const stance=-rest+(rest+rise)*ready;
            if(pass===0) {
                // Both shooters see the incoming fire arrow. Dip under cover
                // just before contact and recover on the simulation clock.
                const guard=fire && age>34 && age<65 ?
                    Math.min(1,(age-34)/10,(65-age)/16) : 0;
                // Keep the stride under the shooting pose while the escort is moving.
                const step=phase<0?8:Math.floor(phase*8)%8;
                const breathe=age>70 ? .23*Math.sin(phase*Math.PI*2) : 0;
                const lift=lookout ? stance-1.6*guard+breathe :
                    guard ? -1.56*guard : shot ? 0 :
                    step<8 ? .36*Math.abs(Math.sin(step*Math.PI/4)) : breathe;
                const firstLayer=n;
                function arrows() {
                    if(!count) return;
                    const qx=-3.03*dxView-2.22*dyView;
                    const qy=.56*(-3.03*dyView+2.22*dxView)-11.4-lift;
                    part(x+side*qx*scale,y+qy*scale,z+(facing<3?.000010:.000004),
                        4,6,206+count*8,28,8,8,side);
                }
                const pose=shot?(age<4?1:age<8?2:age<12?3:age<15?4:age<19?5:age<24?6:7):
                    guard>.36?8:guard?7:0;
                const {front,back}=arms[facing][pose];
                const py=y-lift*scale, row=48+facing*24;
                const legX=step<8?12*(step+8*(facing%2)):195+12*facing;
                const legY=step<8?11*Math.floor(facing/2):15;
                // Behind a parapet the lowered bow and both hands are out of
                // sight. Keep the walking limbs for the escort on the road.
                const showArms=!lookout || shot || guard>.36;
                if(!lookout) part(x,y,z+.000001,6,8,legX,legY,12,11,side);
                if(showArms && back) part(x,py,z+.000003,12,20,back[0],back[1],24,24,side);
                if(facing>=3) arrows();
                part(x,py,z+.000005,6,17,294+rank*24,row+3,12,15,side);
                part(x,py,z+.000006,5,17,367,row+3,10,10,side,color);
                if(showArms) part(x,py,z+.000008,12,20,front[0],front[1],24,24,side);
                if(rank) part(x,py,z+.000009,6,19,287+13*facing,22*(rank-1),13,16,side);
                if(facing<3) arrows();
                for(let j=firstLayer;j<n;j+=16) {
                    batch[j]=x+(batch[j]-x)*sx;
                    batch[j+1]=y+(batch[j+1]-y)*sy;
                    batch[j+2]*=sx;
                    batch[j+3]*=sy;
                    // On the way from a ship the water hides his legs.
                    if(sink>0) {
                        const shown=Math.max(0,Math.min(1,(y-sink*scale-batch[j+1])/batch[j+3]));
                        batch[j+3]*=shown; batch[j+9]*=shown;
                        batch[j+1]+=sink*scale;
                    }
                }
                continue;
            }
            if(age<0 || age>70) continue;
            if(deferArrows && firstArrow<0) firstArrow=n;

            // All effects use simulation time. Measure flight from the bow grip
            // to the point of impact, with the arrowhead leading the shaft.
            const across=bowSpread(dyView);
            const release=Math.atan2(.56*(5.82*dyView+(across-.38)*dxView)-.53,
                5.82*dxView-(across-.38)*dyView);
            const ox=data[i+9]+sx*side*(5*dxView-across*dyView+2.27*Math.cos(release));
            // Until release the burning tip follows the rising hand. Once
            // airborne its origin is fixed even while the bow is lowered.
            const oy=data[i+10]+sy*(.56*(5*dyView+across*dxView)-10.2+2.27*Math.sin(release)-(age<12?stance:rise));
            // Hit the rail below the gallery archer or the ground just in
            // front of the escort. A fire exchange need not kill either one.
            const returning=fire && kind===-1;
            // End-on, choose opposite edges of the parapet and the verge.
            // Otherwise a vertical shaft would run straight through a face.
            const edge=fire && Math.abs(dxView)<.1 ? (returning?5.7:4.5)*dyView : 0;
            const tx=data[i+11]+side*(edge-(returning?5*dxView:0));
            const ty=data[i+12]-(returning?1+3*dyView:fire?4:7);
            const dx=tx-ox, dy=ty-oy;
            // The gallery shoots down directly, the field archer lobs up
            // over the parapet. Keep both shafts legible at the crossing.
            const distance=Math.hypot(dx,dy);
            const loft=!fire?Math.min(33,distance*.28):returning?
                Math.min(15,distance*.12):Math.min(38,distance*.34);
            // A steep shot projected almost end-on would turn through 180°
            // at its apex. Flatten only that view, keeping the endpoints.
            const arc=Math.min(loft,Math.abs(dy)*.16+Math.abs(dx)*.34);
            const tilt=t=>Math.atan2(dy-4*arc*(1-2*t),dx);
            const spin=a=>(Math.round(a*12/Math.PI)%24+24)%24;
            const seed=angle*.73+rank+count*.41;
            function sprite(px,py,u,v,size,depth,alpha=1,rgb=0xffffff,ratio=1) {
                const half=size*ratio*.5;
                part(x+px*scale,y+py*scale,depth,half,half,u,v,size,size,1,rgb);
                batch[n-14]*=ratio;
                batch[n-13]*=ratio;
                batch[n-1]=alpha;
            }
            function shaft(px,py,a,fade,length=1) {
                // Pivot about the actual painted tip, including angle rounding.
                const k=(Math.round(a*24/Math.PI)%48+48)%48, axis=k*Math.PI/24;
                length*=ARROW_SIZE;
                sprite(px-length*6.72*Math.cos(axis),py-length*6.72*Math.sin(axis),
                    16*(k%24),438+16*Math.floor(k/24),16,.079,fade,0xffffff,length);
            }
            function kindle(px,py,strength,size) {
                sprite(px,py,5,219,22,.07905,.71*strength,0xffffff,.66+.36*strength);
                flame(x+px*scale,y+(py+Math.min(1.7,size*.41))*scale,.0791,size,1.26*size,.4,age/23+seed,4);
            }
            if(age<12) {
                if(fire) {
                    const reach=1.58+4.24*(age<4?.34:age<8?.72:1);
                    const dir=Math.atan2(.56*(reach*dyView+(across-.38)*dxView)-.53,
                        reach*dxView-(across-.38)*dyView);
                    kindle(ox+sx*side*2.27*(Math.cos(dir)-Math.cos(release)),
                        oy+sy*2.27*(Math.sin(dir)-Math.sin(release)),.45,5.5);
                }
                continue;
            }
            if(age>=45) {
                const t=(age-45)/26, heading=tilt(1);
                if(fire) {
                    // The tip bites into the rail or earth. The nock vibrates,
                    // the glowing wrap goes out before the last cinders.
                    const recoil=.2*Math.sin(t*32)*(1-t)**5;
                    if(t<.75) shaft(tx,ty,heading+recoil,Math.min(1,2.4*(.75-t)));
                    kindle(tx,ty,1-t,(returning?5.7:7.3)*(1-t)**1.5);
                } else {
                    // A glancing impact on armour. The point kicks back, the
                    // heavier head drops, then the shaft settles at the feet.
                    const fall=Math.min(1,(age-45)/18);
                    const kick=fall*(2-fall), rest=dx<0?Math.PI:0;
                    const deflect=Math.atan2(Math.sin(rest-heading),Math.cos(rest-heading));
                    shaft(tx-5.2*Math.cos(heading)*kick,ty+6.6*fall*fall-5*fall*(1-fall),
                        heading+deflect*kick+.18*Math.sin(fall*5)*Math.cos(heading),
                        Math.min(1,1.73*(1-t)));
                }
                if(t<.24) sprite(tx,ty,270,6,8,.0792,1-4*t,fire?0xffad43:0xffffff,1-.94*t);
                for(let j=0;j<(fire?9:5);j++) {
                    const a=heading+Math.PI+Math.sin(seed+j*4.21)*1.48;
                    const speed=9+5*Math.sin(j*3.78+seed);
                    const spark=fire && j>1;
                    const px=tx+Math.cos(a)*speed*t+(spark?1.47*Math.sin(j+10*t)*t:0);
                    const py=ty+Math.sin(a)*speed*t-8*t+(spark?-3:14)*t*t;
                    const fade=(1-t)*(1-t*.65);
                    if(j>1) {
                        sprite(px,py,34,228,4,.07922,fade,j%2?0xffe69a:fire?0xff8727:0xfff8d9,
                            (.88+.23*Math.sin(j+21*t))*(1-.5*t));
                    } else {
                        sprite(px,py,spin(a+8*t)*16,470,16,.07919,fade,fire?0xffb664:0xffffff,fire?.82:.61);
                    }
                }
                continue;
            }
            const t=(age-12)/33;
            const initial=side<0?Math.PI-release:release;
            const blend=Math.min(1,(age-12)/4);
            const turn=tilt(t)-initial;
            const heading=initial+blend*Math.atan2(Math.sin(turn),Math.cos(turn));
            const px=ox+t*dx, py=oy+t*dy-4*arc*t*(1-t);
            if(fire) {
                // Follow the burning tip's path, leaving the oldest embers
                // to drift upwards. Stop the trace at the archer's grip.
                const rate=Math.max(1,Math.hypot(dx,dy-4*arc*(1-2*t)));
                const step=Math.min(.065,5.2/rate);
                let back=t-1.5/rate;
                for(let j=0;back>0 && j<5;j++) {
                    const prev=Math.max(0,back-step);
                    const bx=ox+back*dx, by=oy+back*dy-4*arc*back*(1-back);
                    const vx=(back-prev)*dx, vy=(back-prev)*(dy-4*arc*(1-back-prev));
                    const size=Math.min(1,Math.hypot(vx,vy)/6.5);
                    sprite(bx-vx*.5,by-vy*.5-j*.48,spin(Math.atan2(vy,vx))*16,486,16,.0789,
                        .92-j*.12,j<2?0xffdb55:0xff7125,size);
                    back=prev;
                    if(!j) continue;
                    const wind=Math.sin(age*.26+j*3.62+seed);
                    sprite(bx+wind*1.31,by-j*1.01+wind,34,228,4,.0792,
                        .96-.14*j,j%2?0xffeb73:0xff7623,.87-.08*j);
                }
            } else {
                // Keep the pale wake attached to the fletching on tight arcs.
                const wake=Math.min(1,(Math.hypot(px-ox,py-oy)-12)/13);
                const tail=12*ARROW_SIZE+6.5*wake;
                if(wake>0) sprite(px-tail*Math.cos(heading),py-tail*Math.sin(heading),
                    spin(heading)*16,486,16,.0789,.54,0xfff4ce,wake);
            }
            shaft(px,py,heading,1,.59+.41*blend);
            if(fire) {
                // The burning wrapping travels with the shaft. The taller
                // upright flame only appears once the arrow has struck.
                const hotX=px-1.34*ARROW_SIZE*Math.cos(heading), hotY=py-1.34*ARROW_SIZE*Math.sin(heading);
                kindle(hotX,hotY,.71,3.3+.43*Math.sin(.72*age));
                sprite(hotX,hotY,34,228,4,.07921,1,0xffec87);
            }
        }
        applyVeil();
        // The last pass contains only arrows and their translucent trails.
        // Keep a view of our own batch, never the borrowed WASM memory.
        flight=firstArrow>=0 && firstArrow<n ? batch.subarray(firstArrow,n) : null;
        if(flight) n=firstArrow;
        if(n) draw(atlasId,n/16,height,batch.subarray(0,n));
        return !!flight;
    }
    render.arrows=height=>{
        if(flight) draw(atlasId,flight.length/16,height,flight);
        flight=null;
    };
    return render;
}
