import { operator, shield, stance } from "./siege-people.js";
// All lengths are map pixels. X points down the drawbar, Y across the axles.
// No state is advanced here. A paused game, a replay and the two sides of a
// map seam use exactly the same hand, hoist, sling and projectile positions.
import { brushes } from "./merchant.js";
import { scaffoldTimber } from "./scaffolds.js";
import { donkey } from "./caravans.js";
import { knightFabrics } from "./knight-kit.js";

const {sin,cos,PI,abs,atan2,hypot} = Math, tau=2*PI;
export const phase = {build:0,idle:1,drive:2,raise:3,ready:4,wind:5,throw:6,fold:7,burn:8};
export const release=24, end=84;
export const swivelTime=(from,to)=>abs(sin((to-from)*.5))<.002?.13:.35;
export const foldAlignment=(from,to)=>swivelTime(from,to)>.2?.44:0;
const lerp=(a,b,t)=>a+(b-a)*t;
const clamp=t=>Math.max(0,Math.min(1,t));
const ease=t=>(t=clamp(t),t*t*(3-2*t));
// A steady turn of the crank with a short start and stop (parts of the time).
const steady=(t,start,stop)=>{
    t=clamp(t);
    const v=1/(1-(start+stop)*.5);
    return t<start?v*t*t*.5/start:t>1-stop?1-v*(1-t)**2*.5/stop:v*(t-start*.5);
};
const mix=(a,b,t)=>a.map((x,i)=>lerp(x,b[i],t));
const project=a=>(x,y,z)=>[cos(a)*x-sin(a)*y,.625*(sin(a)*x+cos(a)*y)-z];
const ang=(a,b,t)=>a+t*atan2(sin(b-a),cos(b-a));
const sides=[-1,1], dark="#392019", shadow="#35201a65";
// The first pair can reach the winches. Send the next pair to the front
// before filling the flanks. The two supply points are beside the axles.
const stations=[[-22,-12],[-21,15],[12,-20],[13,21],[-6,-23],[-5,23]];
// Use the game's planks and cut limestone as the wear surfaces. Take the
// grain along the full length of the board, not across the end cut.
let goods;
export function siegeMaterials(book) { goods=book; }
function surface(c,cell,sx,sy,w,h,x,y,dx,dy) {
    const [u,v,gw,gh]=goods.cells[cell];
    c.drawImage(goods.image,u+sx*gw,v+sy*gh,w*gw,h*gh,x,y,dx,dy);
}
// A single inclined channel runs along the rotating bed, between the
// A-frames. The two hand winches have stub axles outside this channel.
export const rock=2.06;
const gap=4.63;
export function rackAt(i) { return [-11.58+gap*i,0,8.31+.16*i]; }
const longArm=22.6, pivot=26.8, sling=11.25, catchAngle=-.658, throwAngle=1.58;
function armAt(angle,up) {
    const x=2.65-1.65*up,z=lerp(14.9,pivot,up);
    const at=r=>[x-r*cos(angle),0,z+r*sin(angle)];
    return {tip:at(longArm),joint:at(0),hinge:at(-7.5)};
}
function pocket(tip,t) {
    // The free end initially trails, then overtakes the spar on release.
    const a=-3.99*Math.pow(t,1.48);
    // The pouch rests on the tailboard. The loose rope pays out before
    // the sling takes the load. Keep the rock clear of the windlass.
    const taut=ease((t-.37)/.088);
    return [lerp(-15.38,tip[0]+sling*cos(a),taut),0,
        lerp(8.28,tip[2]+sling*sin(a),taut)];
}
// Two men pull in turn, half a crank apart. One pull lasts as long as the
// sound of the winch in siege-art.js: 46 ticks to wind, 72 to raise.
export const crankRadius=1.5;
const platform=7, footing=[-13.8,10.1];
function windlass(p,swivel) {
    const span=2700*(.775-swivel), turns=Math.floor(span/92-1), stop=95.5;
    const start=span-92*turns-stop;
    return [turns,steady((p-swivel-.01)/(.775-swivel),2*start/span,2*stop/span)];
}
const launch=pocket(armAt(throwAngle,1).tip,1);
// Local linkage coordinates are measured from the bed. Lift the entire
// assembly on the kingpost as the outriggers take the weight. The lowest
// rotating handle (5.05 - .64) must clear the tyre crown (4.41 + 4.46).
const liftHeight=5.15;
launch[2]+=liftHeight;
export const takeOff=angle=>project(angle)(...launch);
export const releaseHeight=launch[2];
export function motion({state,progress:p,bearing,aim,previousAim=bearing}) {
    const firing=state===phase.throw, winding=state===phase.wind, tick=firing?Math.round(p*end):0;
    const align=state===phase.fold?foldAlignment(previousAim,bearing):0;
    const raised=state===phase.raise?p:state===phase.fold?1-clamp((p-align)/(1-align)):state>=phase.ready?1:0;
    const swivel=swivelTime(previousAim,aim);
    const up=ease((raised-.265)/.412), turn=winding?ease(p/swivel):firing?1:0;
    const rotation=state===phase.fold?ang(previousAim,bearing,align?ease(p/align):1):ang(previousAim,aim,turn);
    const [turns,wound]=windlass(p,swivel), tension=winding?wound:firing?1:0;
    // The axle first climbs to the pins. Only then can the two operators
    // pay out the arm rope and let the counterweight descend.
    const releaseArm=ease((raised-.685)/.21);
    const folding=state===phase.fold;
    const crank=tau*(turns*tension+(folding?3:5)*steady((raised-.265)/.412,.112,.334)-
        (folding?1:2)*steady((raised-.685)/.21,.181,.6));
    const swing=clamp(tick/release), spent=Math.max(0,tick-release);
    const recoil=sin(spent*.21)*Math.exp(-spent*.078);
    const arm=lerp(.02,throwAngle,releaseArm)+(catchAngle-throwAngle)*tension*(1-swing**2.14)+.32*recoil;
    const {tip,joint,hinge}=armAt(arm,up);
    const weight=[hinge[0]-2*recoil,0,hinge[2]-lerp(.2,4.55,up)];
    const load=winding?ease((p-.8)/.145):firing?1:0;
    const bag=pocket(tip,swing);
    const setDown=winding?ease((p-.737)/.05):firing?1:0;
    // At rest the two loose ends hang down. When catching the arm the
    // far end is drawn along the cradle before the stone is lifted.
    const hanging=[tip[0]+1.05+cos(tension*5),0,Math.max(8.45,tip[2]-sling*.95)];
    const free=side=>{
        const t=ease(spent/31), a=-3.99-t*(side<0?3.88:3.37)-recoil*.52;
        const loose=[tip[0]+sling*cos(a),side*t*1.2,tip[2]+sling*sin(a)];
        return mix(mix(hanging,bag,setDown),loose,ease(spent/3));
    };
    const stone=mix(rackAt(0),bag,load);
    stone[2]+=1.88*sin(load*PI);
    const advance=firing&&tick>=release ? 1-ease((tick-37)/28) : 0;
    const lift=lerp(1.25,liftHeight,ease((raised-.109)/.152));
    return {up,raised,rotation,arm,tip,joint,hinge,weight,stone,free,crank,lift,
        winding,firing,swing,tick,load,tension,spent,recoil,turn,advance,swivel,align,
        loaded:(winding&&p>=.8 || firing&&tick<release)};
}

// Angular fieldstone, with the same facets in the wagon, sling and flight.
export function fieldStone(c,x,y,r,spin=0) {
    const {shape,wash,stroke}=brushes(c);
    c.save(); c.translate(x,y); c.rotate(spin); c.scale(r/3,r/3);
    shape("M-3.2 .2L-2.36-1.9L-.59-2.78L1.57-2.38L3.08-.66L2.75 1.41L1.03 2.52L-1.84 2.29L-3.03 1.3Z",
        wash(-.6,-2.8,.6,2.45,"#f6e4b9","#bcafa0","#786760","#443938"),.45);
    shape("M-2.4-1.85L-.61-2.7L1.53-2.36L.67-1.17L-.85-.49L-2.91-.05Z","#eedab8",0);
    shape("M.66-1.18L1.56-2.37L3.06-.66L1.51 1.41L.06 1.12Z","#93897c",0);
    shape("M-.04 1.13L1.56 1.32L2.8-.18L2.58 1.27L1.01 2.38L-1.72 2.13Z","#5d504e",0);
    stroke("M-2.22-1.65L-.66-2.43L.84-2.16M-1.03-.36L.56-1.02","#ffefcb",.27);
    stroke("M-1.6 1.51L-1.34.85L-1.54.48M1.43-.04l.34.16","#766e68",.21);
    if(goods) {
        c.clip(new Path2D("M-3 .2L-2.26-1.79L-.59-2.59L1.57-2.24L2.92-.66L2.63 1.31L1.03 2.38L-1.84 2.17L-2.84 1.3Z"));
        c.globalAlpha=.65;
        surface(c,9,.19,.15,.44,.38,-3.2,-3.1,6.4,6.2);
    }
    c.restore();
}

function wheel(c,centre,bearing,spin,front) {
    const {oval,stroke,wash}=brushes(c);
    c.save(); c.translate(...centre);
    const dx=cos(bearing), dy=.625*sin(bearing), wide=Math.max(.003,abs(dx));
    const side=dx<0?-1:1, ax=-sin(bearing)*side, ay=.625*abs(dx);
    // Two shoulders of the tyre are separated along the real axle. Project
    // the curved iron band between them, keeping the space between spokes open.
    const width=.96;
    const point=(a,t,r)=>[r*dx*cos(a)+ax*t,r*(sin(a)+dy*cos(a))+ay*t];
    const face=t=>c.transform(side*wide,dy,0,1,ax*t,ay*t);
    c.save();face(-width);
    c.beginPath();c.arc(0,0,3.59,0,tau);c.strokeStyle="#36272a";c.lineWidth=1.63;c.stroke();
    c.restore();
    const start=atan2(dx*ay-dy*ax,ax)+side*PI*.5;
    const outer=(r,from,to,col)=>{
        c.beginPath();
        for(let i=0;i<=18;i++) c.lineTo(...point(from+(to-from)*i/18,-width,r));
        for(let i=18;i>=0;i--) c.lineTo(...point(from+(to-from)*i/18,width,r));
        c.closePath();c.fillStyle=col;c.fill();
    };
    // Only the visible half of the outer tread, and the opposite inside
    // face, are solid. At an end-on view the wheel still has real breadth.
    outer(2.84,start-PI,start,"#58331c");
    outer(4.41,start,start+PI,wash(0,-4.6,0,4.5,"#4b3b35","#cbab7b","#756151","#453633","#271b19"));
    for(let j=0;j<12;j++) {
        const a=spin+j*tau/12;
        if(sin(a-start)<=0)continue;
        stroke("M"+point(a,-width,4.4)+"L"+point(a,width,4.4),"#382827",.24);
        stroke("M"+point(a+.066,-width,4.4)+"L"+point(a+.066,width,4.4),"#f6cd8d",.12);
    }
    stroke("M"+point(0,-1.31,0)+"L"+point(0,1.51,0),dark,2.32);
    stroke("M"+point(0,-1.31,0)+"L"+point(0,1.51,0),"#ae612b",1.52);
    // Keep the projected axle signed. The bottom spoke travels against the
    // forward direction on both sides of the cart, including on left turns.
    face(width);
    const iron=wash(-2,-4,1,4,"#ffe6ad","#71605c","#392f33","#8e7160");
    function rim(r,col,w) {
        c.beginPath(); c.arc(0,0,r,0,tau); c.strokeStyle=col; c.lineWidth=w; c.stroke();
    }
    for(let i=0;i<4;i++) {
        const a=spin+i*PI/4, line="M"+[-3.6*cos(a),-3.6*sin(a)]+"L"+[3.6*cos(a),3.6*sin(a)];
        stroke(line,dark,1.09); stroke(line,front?"#db9347":"#9a5633",.56);
    }
    rim(3.58,dark,1.75); rim(3.58,iron,1.2); rim(3.28,front?"#d88c41":"#8b4825",.59);
    for(let i=0;i<10;i++) oval(3.84*cos(spin+i*tau/10),3.84*sin(spin+i*tau/10),.16,.16,"#ffe3ab");
    oval(0,0,1.31,1.24,"#66311d",.36); oval(0,0,.84,.79,iron,.23);
    oval(-.18,-.18,.26,.26,"#fff0ad"); c.restore();
}

// In the game the knights around the machine are ordinary walkers. Only the
// two at the handles come with the pose, as `crew`: {role, feet, engage}. They
// begin at the feet they walked in on. Returns where each of them stands now.
export function paintMachine(c,pose) {
    const {state,progress:p,bearing,team,ranks=[],crew,guards=ranks.length,stones:load,travel=0,steer=0,yaw=0,worker,time=0,icon=false,burnt=state===phase.burn?p:undefined}=pose;
    // While the engine is being built this slot carries the unused boards and steel.
    const building=state===phase.build, stones=building?0:load;
    const m=motion(building?{...pose,stones}:pose), {up,raised,rotation,tip,joint,hinge,weight,stone,crank,winding,firing,spent}=m;
    const {stroke,shape,oval,wash}=brushes(c), {beam,peg}=scaffoldTimber(c,27895);
    const alight=burnt!==undefined, char=alight?ease((burnt-.27)/.64):0;
    const craft=state===phase.build?p:1, moving=state===phase.drive, onDuty=(winding||firing)&&guards>=2;
    const rigging=state===phase.raise||state===phase.fold;
    const base=project(bearing), world=project(rotation), silks=knightFabrics[team];
    const deck=(x,y,z)=>world(x,y,z+m.lift);
    const fwd=cos(bearing)<0?-1:1, side=cos(rotation)<0?-1:1;
    // The inner and outer wheels turn in opposite directions on the spot.
    // Animals and escorts follow their own arcs around the same centre.
    const stride=(along,across)=>(travel-yaw*Math.sign(across)*hypot(along,across))/11;
    const stake=clamp(craft*5.1), tread=ease((craft-.2)/.17), growth=ease((craft-.37)/.32);
    const spread=ease((raised-.105)/.113), loadStop=ease((raised-.062)/.049);
    // Each outrigger is pinned to the end of the chassis, clear of the
    // wheels (9.45 axle + 4.45 outer radius) throughout its entire stroke.
    const socket=(s,e)=>base(15.28*e,5.03*s,5.15);
    const support=(s,e)=>base((15.28+spread*1.32)*e,(5.03+spread*6.27)*s,5.15-spread*4.6);
    const windAt=(s,d=0)=>deck(-11+cos(crank+(s>0?0:PI))*d,s*8.2,7.35+sin(crank+(s>0?0:PI))*d);
    const braceLever=s=>mix(base(-15.28-1.32*spread,s*(7.7+2.32*spread),6.8-2.62*spread),
        socket(s,-1),ease((raised-.217)/.048));
    const linkGrip=(s,hand,turn=crank)=>deck(-11+cos(turn)*s*crankRadius,s*(8.9+hand*.7),7.35+sin(turn)*s*crankRadius);
    // One spot from which both hands reach the handle all the way round. He
    // stands there for the whole job instead of following the crank.
    const foothold=(feet,face,s)=>{
        for(let i=0;i<16;i++)
            feet=stance(feet,face,sides.map(k=>linkGrip(s,k,i*PI/4)),.33,0).feet;
        return feet;
    };
    const top=s=>deck(joint[0],s*4.08,lerp(6,joint[2],growth));
    const line=(a,b,color,width)=>stroke("M"+a+"L"+b,color,width);
    const tie=(a,b,slack,width=.79,sway=0)=>{
        const left=mix(a,b,.29),right=mix(a,b,.71);
        left[1]+=slack*.8;right[1]+=slack;
        left[0]+=sway*.46;right[0]+=sway;
        const path="M"+a+"C"+left+" "+right+" "+b;
        stroke(path,dark,width); stroke(path,"#f2ba66",width*.46);
    };
    const bar=(a,b,w,dim=false)=>{
        const l=hypot(a[0]-b[0],a[1]-b[1]);
        if(l<=.35) return;
        beam(...a,...b,w,dim);
        if(!goods || l<4 || w<1.65) return;
        c.save(); c.translate(...a); c.rotate(atan2(b[1]-a[1],b[0]-a[0]));
        c.beginPath();c.rect(.11,-w*.37,l-.22,w*.71);c.clip();
        c.globalAlpha=dim?.33:.62;
        c.transform(1,0,0,1,0,-w*.04);
        const shade=wash(0,-w*.36,0,w*.36,"#ffdf9780","#cb882f30","#281414b8");
        c.save();c.scale(l,w*4.7); c.rotate(.49);c.scale(1.13,1);
        surface(c,7,.025,.023,.94,.58,-.1,-.49,1.1,.62);
        c.restore(); c.globalAlpha=1;
        c.fillStyle=shade;c.fillRect(0,-w/2,l,w);
        c.restore();
    };
    const pin=(a,r=1)=>{
        oval(...a,r,r,"#33262a",.23);
        oval(a[0]-.07,a[1]-.1,r*.69,r*.72,wash(a[0],a[1]-r,a[0],a[1]+r,"#fff2c3","#b68c56","#62504e"));
        oval(a[0]-.2,a[1]-.36,.22,.19,"#fff8b8");
    };
    // Soft contact shadows plus the cast silhouettes of the arm and frame.
    const cast=([x,y,z])=>{
        const a=world(x,y,0); return [a[0]+.43*(z+m.lift),a[1]+.235*(z+m.lift)];
    };
    const middle=base(13.5*stake-13.5,0,0);
    if(stake>0) oval(middle[0]+2,middle[1]+1,15*stake+2,1.4+4.2*stake,"#27170e42",0,atan2(.625*sin(bearing),cos(bearing)));
    if(craft<.24) {
        // Show the assembly site before the first delivery has arrived.
        for(const e of sides) for(const s of sides) {
            const foot=base(e*12,s*5.5,0), mark=base(e*12,s*5.5,3.9);
            line(foot,[foot[0]+2,foot[1]+1],shadow,1.6);
            bar(foot,mark,1.26);
            oval(...mark,.73,.36,"#ffe5b3",.19);
            if(s<0) tie(mark,base(e*12,5.5,3.9),.9,.6);
        }
    }
    if(craft>.68) {
        line(cast(hinge),cast(tip),"#30221839",2.19);
        for(const s of sides) line(cast([s*10,0,5]),cast(joint),"#30221838",1.84);
        oval(...cast(weight),3.6,2.14,"#24171941");
    }
    const groups=[], stowed=[];
    function add(depth,paint) {groups.push({depth,paint});}
    if(building && load>0) {
        // Delivered and not built in yet, stacked clear of the path of the builder.
        const boards=load%8, steel=load>>3, row=fwd;
        add(40,()=>{
            const at=(x,y,z)=>{const q=base(x,row*(18.5+y),0);return [q[0],q[1]-z];};
            if(boards) oval(...at(-1,1.2,0),8.4,2.6,"#27170e38",0,atan2(.625*sin(bearing),cos(bearing)));
            for(let i=0;i<boards;i++) {
                const y=(i%3)*1.75+(i>2?.8:0), z=1+(i>2?1.35:0);
                bar(at(-9,y,z),at(3.6,y,z),1.7);
            }
            for(let i=0;i<steel;i++) {
                const a=at(6.4,i*1.9,.9), b=at(11.2,i*1.9,.9);
                line(a,b,"#33262a",2.1); line(a,b,"#93a3ad",1.35);
                line([a[0]+.3,a[1]-.4],[b[0]-.3,b[1]-.4],"#e4edf0",.4);
            }
        });
    }
    // The narrow running boards fold down outside the swept tyre radius.
    // Both operators step up to work at axle height, then step off again
    // before the next turn. Their boots and the boards share one elevation.
    const bridge=rigging?ease((raised-.156)/.055)*(1-ease((raised-.945)/.053)):
        onDuty?winding?ease((p-m.swivel+.12)/.116):1-ease((m.tick-68)/16):0;
    const boardZ=platform, [standX,standY]=footing;
    if(bridge>0)for(const s of sides) {
        const inner=world(standX,s*standY,0);
        add(inner[1]-.52,()=>{
            const hinge=deck(-11.3,s*6,5.48);
            const board=(x,y)=>mix(hinge,world(x,s*y,boardZ),bridge);
            const a=board(standX+2,standY),b=board(standX-2.3,standY),d=board(-19.55,5.23);
            bar(hinge,a,1.21,true);
            bar(deck(-13.2,s*2.65,6.14),d,1.35,true);
            for(const offset of [-1.1,0,1.1]) {
                const q=board(standX-2.3+offset,standY+.5*offset);
                bar(board(standX+2.3,standY+offset),q,1.39);
                bar(q,board(-19.55+offset,4.83),1.36);
            }
            peg(...a);peg(...b);peg(...d);
        });
    }
    // Keep both animals harnessed even if all knights have been recalled.
    if(!icon&&craft>.925&&!alight) for(const s of sides) {
        const turn=ease(raised/.235);
        // Lead both donkeys clear of the throwing plane. Their heads must
        // remain distinct from the weight when viewed down the cross axle.
        const park=base(17,s*18.3,0), outward=park[0]<0?-1:1;
        park[0]=outward*31.1;
        if(abs(park[1])<13) park[1]=Math.sign(park[1]||s)*13;
        const feet=mix(base(23+s*1.28,s*5.95,0),park,turn);
        const face=ang(bearing+steer*1.62,(outward<0?PI:0)+s*.54,turn);
        const walk=moving?stride(23+s*1.28,5.95*s)+s*.25+1:turn*1.36+1;
        const q=base(11,s*3.7,5.04), harness=project(face)(-1.4,s*1.5,7.5);
        if(turn<.89) {
            c.save(); c.globalAlpha=1-ease((turn-.55)/.34);
            tie(q,[feet[0]+harness[0],feet[1]+harness[1]],moving?.62:3.6,.93);
            c.restore();
        }
        add(feet[1],()=>{
            c.save(); c.translate(...feet);
            oval(.8,.08,6.7,2.17,shadow,0,atan2(.625*sin(face),cos(face)));
            const {face:head}=donkey(c,face,walk,moving||turn>0&&turn<1?0:1,silks);
            if(sin(face)>=0) head();
            c.restore();
        });
    }
    const standing=[];
    function escort(j,man) {
        const s=j%2?1:-1, row=j>>1;
        const [along,across]=stations[j], flank=across+s*spread*(row?4.5:1);
        // The winch crew follows the turntable. The sentries hold their
        // stations relative to the chassis, facing out from the machine.
        const sentry=j>=2;
        const guardPos=man?man.feet:(sentry?base:world)(along,flank,0);
        let hands=null, feet=guardPos, bend=0, face=sentry?bearing+s*spread*1.18:rotation;
        let gait=moving?sin(stride(along,across)*tau+s+row*1.12):0;
        if(row&&rigging) gait=.82*sin(1.5*tau*spread);
        if(j<2&&rigging) {
            // Follow the same pins and lever on the way down. The crew walks
            // beside the props, keeping the soles on the ground throughout.
            const engage=man?man.engage:ease(raised/.06)*(1-ease((raised-.936)/.064));
            const change=ease((raised-.206)/.059), lock=ease((raised-.89)/.041);
            const atBrace=base(-17.82-spread*1.32,s*(11.3+spread*2.17),0);
            const atCrank=foothold(base(standX,s*standY,boardZ),rotation-s*.3,s);
            feet=mix(guardPos,mix(atBrace,atCrank,change),engage);
            face=ang(rotation,rotation-s*.3,engage);
            // Feet and body stay put at the crank. The arms do the work, the
            // shoulders only follow with a hint of weight.
            const effort=.3-.035*s*sin(crank);
            bend=engage*lerp(.21+.79*spread,lerp(effort,.74,lock),change);
            gait=.82*sin(tau*(engage*1.5+spread*.75+change*1.25));
            if(engage>.09) {
                const rest=[feet[0]+cos(face)*1.68,feet[1]-5.53];
                const reach=ease((engage-.5)*2);
                const lever=braceLever(s), pin=deck(-10.4,s*7.91,8.78);
                hands=sides.map(k=>{
                    const d=base(.61*k,0,0);
                    const crankHand=mix(linkGrip(s,k),pin,lock);
                    return mix(rest,mix([lever[0]+d[0],lever[1]+d[1]],crankHand,change),reach);
                });
                stowed.push(s);
            }
        } else if(j<2&&onDuty) {
            const engage=man?man.engage:winding?ease((p-m.swivel+.13)/.14):1-ease((m.tick-48)/33);
            const hoist=winding?ease((p-.774)/.026):0;
            const unhook=winding?ease((p-.948)/.049):1;
            const cranking=foothold(world(standX,s*standY,boardZ),rotation-s*.3,s);
            const lifting=world(stone[0]-3.77,stone[1]+s*6.01,boardZ);
            const clear=world(-14,s*15.2,0);
            // The guards walk round the pivot. A straight interpolation
            // between opposite world positions would cut through the mast.
            feet=mix(guardPos,mix(mix(cranking,lifting,hoist),clear,unhook),engage);
            face=rotation-s*(.3+.46*hoist)*engage;
            const rest=[feet[0]+cos(face)*1.68,feet[1]-5.53];
            // Release the handle before stepping to the cradle and take the
            // hands off the load before stepping clear of the throwing arm.
            const hold=ease((engage-.74)/.26)*(1-ease(unhook*3));
            if(engage>.12) hands=sides.map(k=>mix(rest,
                mix(linkGrip(s,k),deck(stone[0]-.42+k*.94,s*1.85,stone[2]-.85),hoist),hold));
            bend=hold*lerp(.3-.035*s*sin(crank),.74-.65*sin(m.load*PI),hoist);
            gait=sin((engage+hoist+unhook*2+m.load)*tau)*.68*
                Math.max(sin(PI*engage),sin(PI*hoist),sin(PI*unhook),sin(PI*m.load));
            if(engage>.12) stowed.push(s);
        }
        if(!sentry && (winding&&p<m.swivel || m.align&&p<m.align)) {
            const arc=rotation-(pose.previousAim??bearing);
            const walk=winding?p/m.swivel:p/m.align;
            gait+=sin(arc*hypot(along,flank)*tau/11)*.73*sin(PI*walk);
        }
        standing[j]={feet:hands?stance(feet,face,hands,bend,gait).feet:feet,face,hands,bend,gait};
        add(feet[1]+(j<2?bridge*(boardZ+3):0),()=>operator(c,feet,face,man?man.role:ranks[j],team,gait,hands,bend));
    }
    if(crew) crew.forEach((man,j)=>man&&escort(j,man));
    else for(let j=0;j<ranks.length;j++) escort(j);
    if(worker&&state===phase.build) {
        const job=pose.job??builderPose(time,0,true);
        // Stand clear of the wheel rims. Start at the rear trestle,
        // then move between the end joints and the two axle pins.
        const jointAt=q=>base(p<.2?(q>0?12:-12):q*11.8,fwd*5.45,p<.2?3.87:5.05);
        const where=q=>{
            const [x,y]=jointAt(q);
            return [x+(x<0?-4.34:4.34),y+6.5];
        };
        const post=mix(where(job.from),where(job.to),job.walk);
        const feet=job.come<1?mix(job.gate,post,job.come):post;
        const hand=job.come<1?[feet[0]+(post[0]<feet[0]?-4:4),feet[1]-6]:jointAt(job.to);
        const climb=job.come<1?sin(hypot(post[0]-job.gate[0],post[1]-job.gate[1])*job.come*tau/11)*.89:0;
        add(feet[1],()=>paintBuilder(c,feet,hand,team,job,worker%2===0,climb));
    }
    function chassis(s,near) {
        for(const e of sides) {
            const wheelAt=base(e*9.45,s*6.4,4.41);
            if(tread>0&&near) oval(...base(e*9.45,s*6.4,0),3.2,1.18,shadow);
            if(tread>0) {
                c.save(); c.translate(...wheelAt); c.scale(tread,tread);
                wheel(c,[0,0],bearing+(e>0?steer:0),(travel-yaw*s*6.4)/4.29,near);
                c.restore();
                if(loadStop>.02) {
                    const a=base(e*(12.9+1.9*(1-loadStop)),s*6.5,1.1);
                    bar(a,base(e*13.7,s*6.5,.27),1.36); peg(...a);
                }
            }
        }
        if(rigging && raised<.265) {
            const handle=braceLever(s);
            bar(socket(s,-1),handle,1.1,!near);
            bar([handle[0]-1,handle[1]],[handle[0]+1,handle[1]],.76);
            pin(handle,.5);
        }
    }
    function outriggers(s,near) {
        if(craft<.38)return;
        for(const e of sides) {
            const pivot=socket(s,e), foot=support(s,e);
            bar(base(e*12.5,s*4.8,5.15),pivot,1.76,!near);
            if(spread>0) {
                if(spread>.84) oval(...base(e*16.6,s*11.3,0),2.13,1.06,shadow);
                bar(pivot,foot,1.79,!near);
                const toe=base(e*1.35,0,0);
                bar([foot[0]-toe[0],foot[1]-toe[1]],[foot[0]+toe[0],foot[1]+toe[1]],1.25);
                peg(...foot);
            }
            pin(pivot,.97);
        }
    }
    function upright(s,near) {
        if(craft<=.37) return;
        const a=top(s), foot=e=>deck(10.8*e,5*s,6);
        for(const e of sides) {
            const b=foot(e), q=mix(b,a,.32);
            // Two nested members stay at their original lengths as the
            // post telescopes. Iron sleeves lead the narrow member upwards.
            const length=hypot(joint[0]-10.8*e,joint[2]-6);
            const sleeve=mix(b,a,Math.min(.98,13.6/length));
            bar(b,a,1.89,!near);
            bar(b,sleeve,2.55,!near); pin(b,.73);
            line(mix(b,sleeve,.88),sleeve,"#473636",2.39);
            pin(sleeve,.52);
            if(up>.05) {
                bar(q,deck(1+e*1.4,s*4.64,6),1.28,!near); peg(...q);
                const band=mix(a,b,.18); line(mix(a,b,.15),band,"#4c3730",2.16); peg(...band);
            }
        }
        bar(foot(-1),foot(1),2.12,!near);
        if(stowed.includes(s)) {
            const pegAt=deck(5.85,s*5.1,7.15), hook=deck(5.85,s*6.1,5.65);
            tie(pegAt,hook,.18,.92);
            shield(c,...hook);
            pin(pegAt,.5);
        }
        if(near) {
            pin(a,1.55);
            const dx=cos(rotation)*s>0?1:-1;
            shape("M"+[a[0]-.68,a[1]+1.41]+"l1.85.12 .11 3.55 -1.04-.62 -.77.83Z",
                wash(a[0],a[1]+1,a[0]+dx,a[1]+5,silks[2],silks[1],silks[3]),.21);
        }
        const start=windAt(s),handle=windAt(s,crankRadius);
        // Separate winch drums leave the full width of the stone chute free.
        bar(deck(-11,s*4.7,7.35),start,2.32,!near);
        for(let j=0;j<6;j++) {
            const k=s*(5.2+j*.43);
            line(deck(-11,k,8.42),deck(-11,k,6.34),j%2?"#a96930":"#ffde9b",.49);
        }
        const tooth=deck(-10.4,s*7.91,8.78+ease(m.swing*6)*.74);
        bar(deck(-9.14,s*7.7,7.16),tooth,.88); pin(tooth,.46);
        if(rigging&&raised>.21&&raised<.705) {
            const block=mix(a,foot(-1),.22);
            tie(deck(-11,s*6.85,8.3),block,.34,1.04);
            tie(block,deck(-5,s*5.4,6.7),.21,.84);
            pin(block,1.07);
        }
        bar(start,handle,1.27,!near); pin(start,1);
        line(handle,linkGrip(s,1),dark,1.19);
        line(handle,linkGrip(s,1),"#ffc580",.67);
        if(near) pin(handle,.6);
    }
    function channel() {
        // The guide, stops and stones share a rotating timber bed. Draw
        // these below the boom even if its projection crosses a stone.
        const start=deck(-13.63,0,5.88), end=deck(13.59,0,6.82);
        const rail=s=>bar(deck(-13.2,s*2.65,6.66),deck(13.4,s*2.65,7.58),1.25,s!==side);
        bar(start,end,2.27,true);
        rail(-side);
        if(raised>.25) {
            const slide=ease((raised-.25)/.12);
            for(const s of sides) {
                const end=deck(-12.43-4.98*slide,s*2.21,6.1);
                bar(deck(-12,s*2.21,5.95),end,1.34,s!==side);
                pin(end,.45);
            }
        }
        // A half-open catch meters the remaining rocks one seat at a time.
        const lift=1-sin(PI*m.advance);
        for(const i of [-1,1]) {
            const x=i<0?-13.46:13.47;
            bar(deck(x,0,6.25),deck(x,0,i<0?6.57+.94*lift:9.23),1.03);
        }
        for(let i=stones-1;i>=(m.loaded?1:0);i--) {
            const k=i+m.advance;
            const seat=deck(...rackAt(k));
            oval(seat[0],seat[1]+rock*.75,rock,rock*.47,"#24141185");
            fieldStone(c,...seat,rock,k*gap/rock);
        }
        rail(side);
    }
    function upper() {
        if(craft>.32) {
            // The pivot rests on an iron-rimmed turntable. Both longitudinal
            // timbers sit on it even at right angles to the wagon beneath.
            const z=5.01+m.lift;
            oval(0,-5.12,7.28,4.14,"#3e3029",.42);
            // Fixed trestle and kingpin under a broad, iron-bound drum.
            // The brass roller studs turn with the deck above the axles.
            for(const s of sides) {
                bar(base(6.9*s,3,5.22),base(3*s,3,z),2.16,true);
                bar(base(4*s,3,5.1),base(4*s,3,z),1.64);
            }
            shape("M-6.48 "+(-z)+"v"+m.lift+"a6.48 3.8 0 0 0 12.96 0v"+(-m.lift)+"Z",
                wash(-6.5,0,6.5,0,"#402921","#b37237","#784326","#38241f"),.32);
            for(let i=-5;i<=5;i+=2) {
                const rise=3.8*Math.sqrt(1-i*i/42);
                line([i,-z+rise],[i,-5.15+rise],"#41251e",.28);
            }
            oval(0,-z+.74,7.6,4.52,"#3a2d2c",.41);
            oval(0,-z,7.6,4.52,"#c38243",.39);
            oval(0,-z-.11,6.74,3.94,"#70432a",.29);
            for(let i=0;i<12;i++) {
                const a=rotation+i*tau/12;
                if(sin(a)>0)oval(7.4*cos(a),-z+.37+4.51*sin(a),.24,.22,"#ffdb8a");
            }
            for(const s of sides) {
                bar(deck(11.72*s,-5,5.84),deck(11.72*s,5,5.84),1.87);
                bar(deck(-12,4.9*s,5.56),deck(12,4.9*s,5.56),1.69,true);
            }
        }
        upright(-side,false);
        if(craft>.32) channel();
        if(craft>.685) {
            bar(top(-1),top(1),2.53,true);
            // The boom is pushed out from the pivot, then the counterweight
            // is hung on it, and the sling and the ropes come last.
            const reach=ease((craft-.685)/.1), hung=craft>.8, rigged=craft>.87;
            const a=deck(...joint), t=mix(a,deck(...tip),reach), h=mix(a,deck(...hinge),reach), w=deck(...weight);
            const sway=moving?sin(travel*.49+yaw*3):
                firing?m.recoil*1.8:winding?sin(p*PI)*sin(p*84):rigging?sin(raised*PI)*sin(raised*64):0;
            if(!rigged) {}
            else if(!firing||!m.swing) {
                const slack=1-clamp(m.tension*3);
                tie(deck(-11,side*5.18,8.04),mix(t,a,.19),.23+slack*(3.59+.66*sway),.82,
                    slack*(side*2.65+sway));
            }
            else tie(deck(-11,side*5.18,8.04),deck(-9,side*5.18,6),1.3);
            if(hung) {
            for(const s of sides) tie(h,[w[0]+s*2,w[1]-.68],.14,1.02);
            c.save(); c.translate(...w); c.rotate(.14*m.recoil);
            shape("M-3.56-2.29L3.14-2.42L3.56 1.88L-2.93 2.61Z",
                wash(-3,-2,2,3,"#f7ad5b","#b0632c","#70331c"),.53);
            shape("M-3.58-2.26L-1.9-3.49L3.73-3.23L3.13-2.33Z","#ffd282",.26);
            shape("M3.13-2.33L3.72-3.1L4.12 1.14L3.48 1.88Z","#67371e",.27);
            for(const s of sides) line([s*1.96,-2.4],[s*1.96+.23,1.99],"#413638",.84);
            line([-3,.13],[3.15,-.03],"#562f21",.32);
            for(const i of [-2,2]) for(const j of [-1.32,1.33]) oval(i,j,.23,.21,"#ffeabb");
            c.restore();
            }
            bar(h,a,2.99); bar(a,t,2.38); pin(h,1.08); pin(t,.77);
            for(const e of [.12,.16,.77,.81,.85]) line(mix(a,t,e),mix(a,t,e+.024),"#64422a",2.26);
            if(rigged) {
            const loose=1-ease(m.load*2)+ease(spent/16);
            const drift=loose*(sway*.85+1.1*m.recoil);
            const bag=deck(...m.free(-1));bag[0]+=drift;
            const tilt=.94*m.swing-.83*ease(spent/32);
            for(const s of sides) {
                const end=deck(...m.free(s)), reach=s*2.35*(s>0?1-ease(spent/5):1);
                end[0]+=reach*cos(tilt)-.53*sin(tilt)+drift;
                end[1]+=reach*sin(tilt)+.53*cos(tilt);
                tie([t[0]+s*.31,t[1]],end,.18+loose*1.02+ease(spent/25)*1.15,.65,
                    loose*(s*1.61-1.11*sway)+1.32*m.recoil);
            }
            c.save(); c.translate(...bag); c.rotate(tilt);
            shape("M-2.79.22Q0 1.47 2.75.03Q1.37 4.11-1.89 2.19Z","#8c4126",.39);
            c.restore();
            }
        }
        if(m.loaded&&stones) fieldStone(c,...deck(...stone),rock,-.42*m.load);
        if(m.loaded&&m.load>.85) {
            const b=deck(...stone);
            stroke("M"+[b[0]-2.63,b[1]+.38]+"q2.2 2.61 5.23-.11","#6b3622",.81);
        }
        upright(side,true);
    }
    add(0,()=>{
        c.save(); c.scale(1-.16*char,1-.8*char);
        outriggers(-fwd,false);
        chassis(-fwd,false);
        for(let j=0;j<5;j++) {
            const a=base(-13.5,-4.8+j*2.4,5.08), b=base(-13.5+stake*27,-4.8+j*2.4,5.08);
            bar(a,b,2.68,j===4);
        }
        if(craft>.17) for(const e of sides) bar(base(11.73*e,-5.2,5.5),base(11.73*e,5.2,5.5),1.23);
        outriggers(fwd,true);
        chassis(fwd,true);
        upper();
        c.restore();
    });
    groups.sort((a,b)=>a.depth-b.depth);
    for(const group of groups) group.paint();
    return standing;
}

// Eight work stations, each with a walk, a short seating/checking motion
// and a different rhythm. The sound and the tool use the same contact ticks.
const stationsX=[-.96,.18,.92,-.31,-.82,.72,-.04,.57];
const strikes=[[103,142,203],[127,164],[107,158,193],[119,183,211]];
// Tools down beside the stakes until the building material is complete.
export const waitingPose={t:0,from:-.96,to:-.96,walk:1,reach:0,travel:0,saw:false,impact:100,lift:0,high:false,cut:100};
export function builderPose(time,id,wood) {
    const tick=(time+137*id)%2000, index=Math.floor(tick/250), t=tick%250;
    const to=stationsX[index], from=stationsX[(index+7)%8];
    const walk=ease(t/72), travel=sin(PI*walk);
    const saw=wood&&(index===2||index===5);
    const beats=saw?[]:strikes[index%4];
    let lift=0, impact=100;
    for(const at of beats) {
        const dt=t-at;
        // The upstroke is slower than the downstroke. A loose wrist
        // absorbs the impact before the next full backswing.
        if(dt>=0) impact=Math.min(impact,dt);
        lift=Math.max(lift,ease((dt+27)/18)*(1-ease((dt+9)/9)),
            .19*ease(dt/4)*(1-ease((dt-4)/6)));
    }
    const reach=ease((t-69)/20)*(1-ease((t-217)/27));
    return {t,to,from,walk,reach,travel,saw,impact,lift,
        high:index%3===1,cut:saw?Math.min((t+250-112)%250,(t+250-172)%250):100};
}

export function paintBuilder(c,feet,contact,team,job,female=false,climb=0) {
    const {t,reach,lift,impact,walk,travel,saw,cut}=job;
    const side=contact[0]>feet[0]?1:-1;
    const gait=climb||sin(walk*tau*2)*travel;
    const press=sin(PI*ease((t-68)/24));
    const stroke=saw&&cut<30?sin(tau*cut/30):0;
    const bend=.08+press*.71+reach*(saw?.64+.16*stroke:.64-.52*lift)+.14*travel;
    const angle=lerp(.86,saw?-.09:-.54-1.24*lift,reach);
    const len=saw?2.35:2.76;
    const dx=abs(contact[0]-feet[0]),dy=contact[1]-feet[1];
    const fx=lerp(1.45-.57*gait,dx-len*(saw?1:cos(-.54))-.88*lift+stroke,reach);
    const fy=lerp(-4.2-.75*press,dy-len*(saw?0:sin(-.54))-lift*3.38,reach);
    const fist=[feet[0]+fx*side,feet[1]+fy];
    const brace=[feet[0]+side*lerp(1.48+.62*gait,dx-.36,reach),
        feet[1]+(job.ascent>0&&job.ascent<.735?-8.1+gait:lerp(-4.18,dy+1.64,reach))];
    operator(c,feet,side>0?.18:PI-.18,female?5:0,team,gait,[fist,brace],bend,true);
    c.save();
    c.translate(...fist); c.scale(side,1); c.rotate(angle);
    const {shape,stroke:line,wash}=brushes(c);
    if(saw) {
        shape("M.35-.61L5.2-.45L5.04 .17L4.67 .53L4.31 .21L3.91 .58L3.53 .21L3.12 .65L2.72 .25L2.31 .66L1.91 .23L1.49 .7L.35 .61Z",
            wash(0,-.64,0,.64,"#fff5d9","#abbec6","#64717a"),.2);
        shape("M-.45-.81H.83L.44 .89H-.48Z","#b3662a",.27);
    } else {
        line("M-.45 0H2.91",dark,.94); line("M-.39-.09H2.91","#d89548",.53);
        c.translate(len,0);
        shape("M-.69-1.3H.57L.48 .43L.75 1.21H-.76L-.49 .36Z",
            wash(-.76,0,.72,0,"#efe3c3","#8794a0","#41444b"),.3);
        line("M-.47-1.11H.36","#fff6db",.23);
    }
    c.restore();
    if(impact<11||cut<11) {
        const f=Math.min(impact,cut)/11;
        c.save(); c.translate(...contact); c.globalAlpha*=1-f;
        for(let j=0;j<3;j++) {
            c.fillStyle=j===1?"#775139":"#ffe4a7";
            c.fillRect((j-1)*3.1*f,(7*f-4-j)*f,.76,.51);
        }
        c.restore();
    }
}

