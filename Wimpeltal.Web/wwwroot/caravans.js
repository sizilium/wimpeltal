import { brushes } from "./merchant.js";
import { makerHead, leatherBoot } from "./bow-portraits.js";
import { paintedSettler, drawSettler, drawTunic } from "./painted-settler.js";

// Seven views from rear to front. Mirror the oblique views to fill all
// twelve bearings. Contact points are recorded while painting the limbs.
const id = Symbol("pack train"), steps = 12, poses = steps + 3, tau = 2*Math.PI;
const animal = 26, walker = 20, head = 20;
const personRow = 7*animal, headRow = personRow+7*walker, clothRow = headRow+4*head, goodsRow = clothRow+walker;
// The fist that holds the halter in the seven paintings, above the feet.
const fists = [[2.4,-4.2],[2.1,-4.2],[2.8,-3.9],[1,-3.9],[-2.8,-4],[-1.6,-4.3],[-3,-4.3]];

function project(angle) {
    const dx = Math.cos(angle), dy = Math.sin(angle);
    return (along, across, height) => [dx*along - dy*across, .55*(dy*along + dx*across)-height];
}

// Keep the planted hoof travelling backwards at ground speed for just
// over half a cycle. The lifted hoof swings forward at the bent joint.
function step(phase, stride) {
    if (phase < 0) return [0,0];
    const t = phase % 1;
    if (t < .54) return [stride*(.27-t),0];
    const swing = (t-.54)/.46;
    return [-stride*.27*Math.cos(Math.PI*swing), Math.sin(Math.PI*swing)];
}

export function donkey(c, angle, phase, rest, silks) {
    const {ink, shape, oval, wash, stroke} = brushes(c);
    const at = project(angle), dx = Math.cos(angle), dy = Math.sin(angle);
    const wave = Math.sin(phase*tau), bounce = .18*Math.cos(phase*2*tau);
    const coat = wash(-1,-9,0,-3,"#d1b69a","#938478","#625963","#43393a");
    const mane = "#342526", leather = "#8e3d1e";
    const legs = [];
    for (const front of [-1,1]) for (const side of [-1,1]) {
        const p = side*1.32, l = front*3.2;
        const [advance,lift] = step(rest ? -1 : phase+(side===1?.5:0)+(front===1?.27:0),11);
        const hip = at(l,p,5.6+bounce);
        const knee = at(l+.42*advance+(front>0?.4:-.56)*(1+lift),p,2.63+.96*lift);
        const foot = at(l+advance,p,.36+1.14*lift);
        legs.push({hip,knee,foot});
    }
    legs.sort((a,b)=>a.hip[1]-b.hip[1]);
    function leg({hip,knee,foot},near) {
        const line = `M${hip}L${knee}L${foot}`;
        stroke(line,ink,1.47);
        stroke(line,near?"#bba894":"#746563",.9);
        stroke(`M${hip}L${knee}`,near?"#968379":"#63575b",1.4);
        oval(hip[0],hip[1],1.23,1.74,near?coat:"#574c4d",.18);
        oval(foot[0]+dx*.15,foot[1],.79,.51,"#372825",.22);
        oval(foot[0],foot[1]-.22,.53,.18,near?"#b1a091":"#816f65");
    }
    const hip = at(-4.9,0,6+bounce);
    const swish = wave*.93 + (rest-1)*.53;
    const tip = at(-6.5,swish*1.74,2.45+.49*Math.abs(swish));
    function tail() {
        const path = `M${hip}Q${at(-6.55,0,5.4)} ${tip}`;
        stroke(path,ink,.96);
        stroke(path,"#99857a",.49);
        oval(...tip,.57,1.21,mane,.22,.24*swish);
    }
    // The head sits in front of a loaded saddle when coming towards us.
    // Keep its own layer so parcels cannot be painted across the eyes.
    const dip = rest === 2 ? -.73 : -.17*Math.sin(phase*2*tau);
    const skull = at(5.37,0,10.12+bounce+dip);
    const nose = at(7.51,0,8.27+bounce+dip);
    const bit = at(6.95,.95,8.3+bounce+dip);
    function face() {
        const neck = `M${at(3,0,6.44+bounce)}Q${at(4.14,0,10.19)} ${skull}`;
        stroke(neck,mane,4);
        stroke(neck,"#897771",3.31);
        stroke(`M${at(2.89,0,8.28)}Q${at(3.36,0,11.35)} ${skull}`,mane,1.21);
        for(const side of [-1,1]) {
            // Foreshorten the ears without folding the inner pair across
            // one another in a three-quarter view.
            const base=[skull[0]+(.76+.28*Math.abs(dy))*side-.56*dx,
                skull[1]-1.31+.27*side*dx];
            c.save();
            c.translate(...base);
            c.rotate(.25*side + dx*(-.24+.12*wave) + (rest===3?.27*side:0));
            shape("M-.55 0Q-1.54-3.4-.18-4.53Q1.34-3.28.49.1Z",
                wash(-.91,0,.78,0,"#ecd6b5","#877872","#4a4043"),.38);
            shape("M-.21-.28Q-.97-2.53-.16-3.84Q.56-2.61.19-.32Z",
                dy<-.6?"#70615a":"#d48771",.14);
            c.restore();
        }
        const [x,y] = skull;
        const fur = wash(x-1,y-2,x+.5,y+1.4,"#dfcaab","#9a8a80","#74676a");
        if(dy<0) muzzle();
        oval(x,y,2.2,2.23,fur,.39);
        function muzzle() {
            stroke(`M${skull}L${nose}`,ink,3.65);
            stroke(`M${skull}L${nose}`,"#9b8b82",2.98);
            oval(...nose,1.79,1.28,"#f4ddbb",.32,.24*dx);
            for (const side of [-1,1]) {
                if(side<0 && dy<.69) continue;
                oval(nose[0]+dx*.9-side*.82*dy,nose[1]-.19,.28,.38,mane,0,-.18);
            }
        }
        if(dy>=0) {
            muzzle();
            const strap = `M${x-1.73} ${y-1.24}Q${x-1.28} ${y+2.2} ${bit}L${nose[0]-.7*dx} ${nose[1]-1.12}`;
            stroke(strap,ink,.9);
            stroke(strap,leather,.56);
            oval(...bit,.42,.44,"#ffca51",.2);
        }
        if (dy>-.7) {
            for(const side of [-1,1]) {
                if(side<0 && dy<.7) continue;
                const ex=x+.89*dx-side*1.17*dy, ey=y-.21+.12*dy;
                oval(ex,ey,.81,.88,"#e2cdb1");
                oval(ex+dx*.11,ey,.57,rest===3?.16:.65,"#271c1c");
                if(rest!==3) oval(ex+.07,ey-.22,.21,.21,"#fff9d0");
            }
        }
        shape(`M${x-1.4} ${y-1.72}q1.1-1.3 2.78-.18l-.44 1.14l-.65-.44l-.45 .58Z`,mane,.19);
    }
    if (dy<0) face();
    else tail();
    leg(legs[0],false);
    leg(legs[1],false);
    c.save();
    c.translate(0,-6.09-bounce);
    c.rotate(Math.atan2(.55*dy,dx));
    const radius = 3.12+Math.hypot(dx,.55*dy)*2.65;
    oval(0,0,radius,2.94,coat,.45);
    oval(-.36,.97,radius*.78,1.27,"#cbb9a0");
    c.restore();
    leg(legs[2],true);
    leg(legs[3],true);
    // The shared trade atlas uses undyed cloth. Siege teams wear their own colours.
    const flap = Math.atan2(.48*dy,dx)*.65;
    c.save();
    c.translate(-.48*dx,-7.7-bounce);
    c.rotate(flap);
    shape("M-3.4-1.12Q-.4-2.31 3.2-1L3 2.49Q.1 3.19-3.19 2.52Z",
        silks ? wash(0,-1.8,0,3,silks[2],silks[1],silks[0])
            : wash(0,-1.8,0,3,"#f2dbab","#b99d70","#695138"),.4);
    stroke("M-2.8 1.94Q-.9 2.43 2.63 2","#fdd865",.4);
    stroke("M.86-1.33L1.02 3.55","#49251b",.86);
    oval(1,.9,.54,.52,"#dd9e32",.19);
    c.restore();
    if (dy<0) tail();
    return {face, bit, saddle:at(-1.06,0,8.03+bounce)};
}

export function trader(c,angle,phase,rest,delivery=false,atBench=false) {
    const {ink,shape,oval,wash,stroke}=brushes(c);
    const at=project(angle), dx=Math.cos(angle), dy=Math.sin(angle);
    const bounce = rest ? .1*rest : .26*Math.sin(phase*2*tau);
    const boot=wash(-1,-1,1,.7,"#bf6732","#652f1e","#321e1a");
    const shirt=delivery ? wash(-2,-10,1,-4,"#b6bf58","#687335","#303a21")
        : wash(-2,-10,1,-4,"#ffc871","#c17229","#713522");
    const hand=delivery ? at(3.88,2.62,6.95+bounce) : at(-1.88+.19*Math.sin(phase*tau),2.41,6.43+bounce);
    for(const side of [-1,1]) {
        const [advance,lift]=step(rest ? -1 : phase+(side>0?.5:0),9);
        const h=at(0,side*1.02,4.99+bounce);
        const k=at(.33+.54*advance+.72*lift,side*1.04,2.75+.47*lift);
        const f=at(advance,side*1.04,.63+1.12*lift);
        const leg=`M${h}L${k}L${f}`;
        stroke(leg,ink,2.04);
        stroke(leg,side>0?"#8b512c":"#54301d",1.47);
        stroke(`M${k}L${f}`,"#582c1a",1.74);
        stroke(`M${k[0]-.64} ${k[1]}h1.3`,"#d88b4c",.51);
        if(delivery && leatherBoot(c,...f,dx)) continue;
        oval(f[0]+dx*.44,f[1],1.08+.3*dx,.65,boot,.34);
        oval(f[0]+dx*.65,f[1]-.33,.55,.14,"#e89c51");
    }
    function arm(side) {
        const swing=rest ? 0 : 1.4*Math.cos(phase*tau);
        const shoulder=at(0,1.86*side,8.31+bounce);
        const elbow=at(side>0?(delivery ? .61 : -1.41):swing-.91,2.51*side,6.78+bounce);
        const grip=side>0?hand:at(swing+1.37,2.35*side,6.25+bounce);
        const line=`M${shoulder}L${elbow}L${grip}`;
        stroke(line,ink,1.92);
        stroke(line,side>0?"#ffe5a3":"#ae7550",1.43);
        stroke(`M${shoulder}L${elbow}`,shirt,1.94);
        oval(...grip,.85,.87,"#ee9853",.36);
        oval(grip[0]-.14,grip[1]-.27,.47,.33,"#ffd384");
    }
    if(!atBench) arm(-1);
    c.save();
    c.translate(0,-bounce);
    shape("M-2-8.8Q-.3-10.32 1.87-8.81L2.67-4.36Q.12-3.69-2.66-4.31Z",shirt,.44);
    stroke("M-2.2-5.81Q0-5.46 2.26-5.82","#45271a",.89);
    oval(dx*1.17,-5.64,.68,.51,"#f5b735",.19);
    shape("M-2.32-5.9L-.52-6L-.45-4.23Q-1.32-3.58-2.31-4.05Z","#8d3d20",.29);
    oval(-1.35,-5.16,.26,.26,"#ffc552");
    if(atBench) {
        shape("M-2.64-5L-2.29-9.52L2.39-9.2L2.77-4.9Z",wash(-2,-8,2,-7,"#bd8d5c","#ffdfaa","#99532b"),.24);
        shape("M-1.74-9.24L-.9-9.35L-.38-8L1.47-8.1L1.84-9.1L2.23-8.93L2.4-5H-1.49Z",wash(-1,-9,1,-5,"#512f21","#a96231","#502516"),.22);
        oval(-.96,-7.85,.24,.23,"#ffd685",.09);
    }
    c.restore();
    if(!atBench) arm(1);
    c.save();
    c.translate(dx*.45,-10.55-bounce);
    if(delivery && dy<-.65) {
        for(let k=-2;k<=2;k++) oval(k*.85,.35-.11*Math.abs(k),.74,1.23,
            wash(-1,-1,0,1.66,"#5a3923","#3c251b","#856447","#39241b"),.24,-.29);
    }
    if(!(delivery && makerHead(c,angle,atBench))) {
    oval(0,0,2.31,2.37,dy<-.65?"#65351f":"#dc8d47",.38);
    if(dy>-.65) {
        oval(.5*dx,.24,1.92,1.89,"#ffc27e");
        oval(-1.63*dx,.12,.85,.74,"#e9905b",.25);
        for(const side of [-1,1]) {
            if(side<0 && dy<.67) continue;
            const x=dx*1.24-side*.94*dy;
            oval(x,.07,.36,rest===2?.11:.49,"#392520");
            if(rest!==2) oval(x-.07,-.11,.13,.15,"#fff9d0");
        }
        oval(dx*.76,1.42,1.64,1.22,"#843e20",.27);
        oval(dx*1.4,1.24,.59,.21,ink);
        oval(dx*1.36,.86,1.22,.42,"#b4632d",.15);
        oval(dx*1.97,.44,.77,.62,"#ee8850",.21);
        oval(dx*2.04,.24,.34,.21,"#ffd690");
    }
    // Slouch hat, turned-up brim and a brass pin on the traveller's band.
    const felt=wash(-1.7,-3.6,.48,-.7,"#ffc772","#bc652a","#6f3522");
    oval(-.14,-1.63,3.68,.88,felt,.38,.052);
    shape("M-2.51-1.93Q-2.57-4.66-.44-4.35Q1.82-4.63 2.13-1.77Q-.39-.82-2.51-1.93Z",felt,.41);
    stroke("M-1.87-3.35Q-.83-4.19.61-3.81","#ffcf77",.34);
    stroke("M-2.42-2.07Q-.23-1.18 2-1.99","#3c2321",.67);
    oval(-1.02,-1.72,.47,.45,"#ffc13b",.17);
    }
    c.restore();
    return {hand, bounce, cloth(){
        c.save();
        shape("M-2.2-9.25Q0-8.64 2.11-9.35L1.86-7.94Q.3-7.22-2-8Z",
            wash(-2,-9,1.72,-8,"#888","#fff","#ccc"),.21);
        shape("M-2.22-8.74L-1.59-7.51L-2.47-5.4L-3.33-5.79Q-2.9-7.92-2.22-8.74Z",
            wash(-3,-6,-1.5,-9,"#999","#fff"),.24);
        c.restore();
    }};
}

// The merchant is one of the settlers, with a traveller's hat and a satchel.
function merchant(c, figure, view, phase, rest) {
    const angle=(view-3)*Math.PI/6, at=project(angle), {stroke,shape,oval}=brushes(c);
    const bounce=rest ? .1*(rest%3) : .26*Math.sin(phase*2*tau);
    const feet=[-1,1].map(side=>{
        const [advance,lift]=step(rest ? -1 : phase+(side>0?.5:0),9);
        return at(advance,0,1.14*lift);
    });
    // The left boot of the painting is the right one seen from behind.
    drawSettler(c,figure,view>3 ? [feet[1],feet[0]] : feet,bounce);
    const [x,y]=fists[view], bag=view<3 ? -2 : view===3 ? -1.1 : 2;
    c.save();
    c.translate(bag,-4.1-bounce);
    c.scale(.7,.7);
    if(view!==3) stroke(`M0-1L${-1.35*bag}-5.6`,"#4a281a",.62);
    shape("M-1.5-1.2Q0-1.7 1.5-1.2L1.7 1.4Q0 2.1-1.7 1.4Z","#a3562b",.34);
    shape("M-1.6-1.2Q0-1.8 1.6-1.2L1.35.3Q0 .95-1.35.3Z","#7b3a1e",.22);
    oval(0,.35,.32,.32,"#f5b735",.12);
    c.restore();
    return {hand:[x,y-bounce],bounce};
}

// Yield after small groups of poses so the first departure doesn't have
// to paint 105 frames in one go. Keep the atlas below 2048².
const views7 = sheets => Array.from({length:7},(_,view)=>paintedSettler(sheets,view,"Trade"));

function* atlas(texture, sheets, reduced) {
    const density = reduced ? 2 : 4;
    const image = document.createElement("canvas");
    image.width = poses*animal*density;
    image.height = (goodsRow+12)*density;
    const figures=views7(sheets);
    const c = image.getContext("2d",{willReadFrequently:true}), views = [];
    const place = (x,y) => c.setTransform(density,0,0,density,density*x,density*y);
    for(let view=0;view<7;view++) {
        const angle=(view-3)*Math.PI/6;
        const frames=[];
        const hx=10-4.4*Math.cos(angle), hy=17.5-2.95*Math.sin(angle);
        for(let i=0;i<poses;i++) {
            const rest=i<steps?0:i-steps+1, phase=i/steps;
            place((i+.5)*animal,view*animal+20);
            const {bit,saddle,face}=donkey(c,angle,phase,rest);
            if(view>=3) {
                place(i*head+hx,headRow+(view-3)*head+hy);
                face();
            }
            place((i+.5)*walker,personRow+view*walker+16.75);
            const {hand,bounce}=merchant(c,figures[view],view,phase,rest);
            if(!i) {
                place((view+.5)*walker,clothRow+16.75);
                drawTunic(c,figures[view]);
            }
            frames.push({hand,bounce,saddle,bit});
            if(i%3===2) yield;
        }
        views.push({hx,hy,frames});
    }
    const {shape,stroke,wash,oval}=brushes(c);
    // Bound parcels carry the actual item pictogram, including mixed orders.
    for(let k=0;k<=26;k++) {
        if(k===8 || (k>14 && k<24)) continue;
        place(k*10+5,goodsRow+6);
        shape("M-4-2.49L-2-4H3.77L3-2.46V3.25Q-.67 3.92-4 3.12Z",
            wash(0,-4,1,3,"#ffe497","#b77437","#712f13"),.62);
        shape("M3-2.46L3.77-4Q4.83-.74 3.9 2L3 3.25Z","#743a1b",.47);
        stroke("M-3.77-2.13H2.61M-3.54 2.68H2.68M-2.94 2.83V-2.49L-1.42-3.83M2 2.68V-2.5L3-3.86",
            "#f1c97c",.51);
        const [index,cell]=k===25?[10,8]:k===26?[21,2]:[9,k];
        const book=sheets[index], crop=book.cells[cell];
        if(crop) {
            const scale=5.76/Math.max(crop[2],crop[3]);
            const w=crop[2]*scale, h=crop[3]*scale;
            c.drawImage(book.image,...crop,-.36-w/2,.09-h/2,w,h);
        }
    }
    place(296,goodsRow+6);
    const shade=c.createRadialGradient(0,0,0,0,0,5);
    shade.addColorStop(0,"#25191ae0");
    shade.addColorStop(1,"#25191a00");
    oval(0,0,5,5,shade);
    place(310,goodsRow+6);
    oval(0,0,2,2,"#fff");
    return () => {
        texture(id,image.width,image.height,density,c.getImageData(0,0,image.width,image.height).data);
        image.width=image.height=0;
        return views;
    };
}

function facing(v) {
    return v<=3 ? 3+v : v<=9 ? 9-v : v-9;
}

// Ticks a merchant killed by archers stays on the ground (30 seconds, see BrowserCaravans.cs).
const LYING = 1500;

export function createCaravans(texture,draw,sheets) {
    let views, painting, upload, compact, batch = new Float32Array(16*192), n, scale;
    // Start when an order is being prepared. Receiving a shipment or
    // restoring a game can skip the panel. In that case finish immediately.
    function paint(reduced, background) {
        if(!painting || (compact && !reduced)) {
            compact=reduced;
            painting=atlas(texture,sheets,reduced);
            upload=views=null;
        }
        const until=performance.now()+4;
        while (!upload) {
            upload=painting.next().value;
            if(background && performance.now()>=until) return;
        }
        // Only touch WebGL inside the world rendering pass.
        if (!background) {
            views=upload();
            upload=painting=null;
        }
    }
    function quad(x,y,w,h,sx,sy,sw,sh,z,color=0xffffff) {
        if(n+16>batch.length) {
            const larger=new Float32Array(batch.length*2);
            larger.set(batch);
            batch=larger;
        }
        batch[n++]=x; batch[n++]=y; batch[n++]=w*scale; batch[n++]=h*scale;
        batch[n++]=sx; batch[n++]=sy; batch[n++]=0; batch[n++]=0;
        batch[n++]=sw; batch[n++]=sh; batch[n++]=z; batch[n++]=0;
        batch[n++]=(color>>16)/255; batch[n++]=((color>>8)&255)/255;
        batch[n++]=(color&255)/255; batch[n++]=1;
    }
    function part(x,y,z,side,cx,cy,u,v,size,color) {
        quad(x-(side>0?cx:size-cx)*scale,y-cy*scale,size,size,
            u+(side>0?0:size),v,side*size,size,z,color);
    }
    // Forwards, away from the animal behind him. The hat and the arrow go
    // with him. The animal and its load fade where they stand, he lies there longer.
    function fall(first,person,x,y,side,age) {
        const ease=t=>t*t*(3-2*t), ramp=(start,length)=>ease(Math.min(1,Math.max(0,(age-start)/length)));
        const angle=side*(1.5*ramp(0,26)-.1*Math.sin(Math.PI*ramp(26,10))), fade=1-ramp(58+LYING,37), gone=1-ramp(58,37);
        const cos=Math.cos(angle), sin=Math.sin(angle);
        for(let j=first;j<n;j+=16) {
            // The first quad is his own shadow.
            batch[j+15]=j===first || j>=person ? fade : gone;
            if(j<person) continue;
            const dx=batch[j]+batch[j+2]*.5-x, dy=batch[j+1]+batch[j+3]*.5-y;
            batch[j]=x+dx*cos-dy*sin-batch[j+2]*.5;
            batch[j+1]=y+dy*cos+dx*sin-batch[j+3]*.5;
            batch[j+6]=7+angle;
            batch[j+7]=-201;
        }
    }
    function render(zoom,height,reduced,bytes) {
        if(!views || (compact && !reduced)) paint(reduced,false);
        const data=new Float32Array(bytes.slice().buffer);
        scale=zoom;
        n=0;
        // BrowserCaravans.PoseWords = two projected anchors with view and
        // depth, colour, distance, idle phase, count and six ordered goods.
        for(let i=0;i<data.length;i+=18) {
            const x=data[i], y=data[i+1], z=data[i+2], a=data[i+3];
            const u=data[i+4], v=data[i+5], depth=data[i+6], b=data[i+7];
            const fallen=data[i+10]<0 ? -data[i+10] : 0;
            const color=data[i+8], t=data[i+9], idle=fallen ? 0 : data[i+10], count=data[i+11];
            const av=facing(a), bv=facing(b), left=a>3 && a<9?-1:1, side=b>3 && b<9?-1:1;
            const frame=cycles=>idle ? steps+[0,1,2,1][idle-1] : Math.floor(t*cycles*steps)%steps;
            const m=frame(3.55), d=frame(2.9);
            const leader=views[av].frames[m], animalView=views[bv], pack=animalView.frames[d];
            const flat=Math.cos((bv-3)*Math.PI/6);
            function shadow(x,y,w,h) {
                quad(x-w*zoom*.5,y-h*zoom*.5,w,h,291,goodsRow+1,10,10,.039);
            }
            const first=n;
            shadow(x,y,9,3.64);
            shadow(u,v,9+flat*6,8-flat*3);
            // The sag follows the actual hand and halter after passing
            // offsets, including the short crossing at a turn-around.
            const ax=x+left*leader.hand[0]*zoom, ay=y+leader.hand[1]*zoom;
            const bx=u+side*pack.bit[0]*zoom, by=v+pack.bit[1]*zoom;
            const length=Math.hypot(bx-ax,by-ay)/zoom;
            const segments=Math.max(3,Math.min(82,Math.ceil(length/.34)));
            const sag=Math.max(.19,Math.min(2.3,2.65-length*.12));
            for(let j=0;j<=segments && !fallen;j++) {
                const f=j/segments;
                const px=ax+(bx-ax)*f, py=ay+(by-ay)*f+zoom*4*f*(1-f)*sag;
                quad(px-.38*zoom,py-.38*zoom,.76,.76,307,goodsRow+3,6,6,
                    z+(depth-z)*f,j%3?0x54291b:0xb67033);
            }
            part(u,v,depth,side,13,20,d*animal,bv*animal,animal);
            const front=bv===6, cols=front?2:count>4?3:Math.min(2,count);
            const spread=2.65+flat*.46;
            for(let k=0;k<count;k++) {
                const row=Math.floor(k/cols), width=Math.min(cols,count-row*cols);
                const dx=front ? (k%2?3.23:-3.23) : (k%cols-(width-1)*.5)*spread;
                const dy=row*2.69+(front ? -1.24 : .23*dx*(bv-3)/3);
                quad(u+zoom*(side*(pack.saddle[0]+dx)-1.98),
                    v+zoom*(pack.saddle[1]-dy-1.72),3.96,3.86,data[i+12+k]*10,goodsRow+1,10,10,depth);
            }
            if(bv>=3) part(u,v,depth,side,animalView.hx,animalView.hy,d*head,headRow+(bv-3)*head,head);
            const person=n;
            part(x,y,z,left,10,16.75,m*walker,personRow+av*walker,walker);
            part(x,y-leader.bounce*zoom,z,left,10,16.75,av*walker,clothRow,walker,color);
            if(fallen) {
                // It entered his back and points up once he lies on his face.
                for(let j=0;j<=18;j++) {
                    const f=j/18, size=j>13?1.15:.75;
                    quad(x-(left*(3+6.8*f)+size*.5)*zoom,y-(8.6+.9*f+size*.5)*zoom,size,size,307,goodsRow+3,6,6,
                        z+.000001,j>13?0xf4efe2:0x7a4a22);
                }
                fall(first,person,x,y,left,fallen);
            }
        }
        if(n) draw(id,n/16,height,batch.subarray(0,n));
    }
    render.prepare = reduced => {
        if(views || painting) return;
        function next() {
            if(views || upload) return;
            paint(reduced,true);
            if(!upload) requestAnimationFrame(next);
        }
        requestAnimationFrame(next);
    };
    return render;
}
