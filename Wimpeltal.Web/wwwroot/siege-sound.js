// Short effects synthesized once on demand, routed through the ordinary map
// effects bus. No network request and no timer independent of the simulation.
const lengths={roll:1.5, pin:.38, winch:1.02, leather:.47, release:.7, whip:.59,
    fly:.83, masonry:1.57, tile:1.43, timber:1.51, ground:.91, burn:.86, mallet:.31, saw:.6, shipbump:.9, shipcrash:2.1, shipsink:3.4, splash:1.9, salvage:.8, plank:.9};
export const rate=32000;
export function siegePCM(event,variant=1) {
    const out=new Float32Array(Math.ceil(lengths[event]*rate));
    let state=44617+variant*21;
    const rand=()=>((state=Math.imul(1664525,state)+1013904223>>>0)/4294967296);
    const tau=2*Math.PI, tune=.959+.041*variant;
    // Local resonances of the object that is struck. Start with a broad,
    // very short transient, then let the larger modes die away more slowly.
    function hit(at,hz,gain,decay,hardness=1) {
        let low=0, mid=0;
        const a=tau*hz*tune/rate, start=Math.floor(rate*at), tail=out.length-start;
        for(let j=0;j<tail&&j<rate*7/decay;j++) {
            const t=j/rate, n=2*rand()-1, u=j*a;
            low+=.067*(n-low); mid+=.45*(n-mid);
            const damp=Math.exp(-t*decay);
            const v=.53*Math.sin(u)+.37*Math.sin(2.47*u)*damp+.18*Math.sin(5.39*u)*damp*damp;
            const crack=(n*.45+mid)*hardness*Math.exp(-t*(122+decay));
            out[start+j]+=gain*(damp*(v*.76+low*.94+mid*.15*damp)+crack*.69);
        }
    }
    function rasp(at,length,gain,kind) {
        let lp=0, bp=0, hp=0, resonator=0, phase=0, sparks=0;
        const start=Math.floor(rate*at);
        for(let j=0;j<rate*length&&j+start<out.length;j++) {
            const t=j/rate,u=t/length,n=2*rand()-1;
            lp+=.039*(n-lp); bp+=.19*(n-bp); hp+=.58*(n-hp);
            const arc=Math.sin(u*Math.PI), grain=hp-bp, air=bp-lp;
            const hz=kind==="air"?225+430/(1+Math.exp((u-.56)*11)):kind==="rope"?135+141*u:515+131*u;
            phase+=tau*hz*tune/rate;
            resonator+=.012*(air*Math.cos(phase)-resonator);
            let v=0;
            if(kind==="air") v=arc**1.35*(lp*1.08+.21*air+8.3*resonator*Math.cos(phase)+.055*grain);
            else if(kind==="rope") {
                const rub=.42+.58*Math.sin(tau*(21*t+32*t*t));
                v=arc*(rub*(5.83*resonator*Math.cos(phase)+.35*air+.08*grain)+.28*lp);
            } else if(kind==="fire") {
                sparks=rand()>.9989?.41+.59*rand():sparks*.969;
                v=arc*(.99*lp+.42*air+.16*grain)+sparks*(.6*air+.83*grain);
            } else if(kind==="crack") v=arc**.6*(2.16*lp+air*.65+grain*.43);
            else v=arc*(lp*.55+air*.86+grain*.64)*(.59+.41*Math.sin(phase*.073));
            out[start+j]+=v*gain;
        }
    }
    // Dry wood or taut rope sticks and slips: a slow, uneven row of small
    // jerks sets the body ringing. from/to give the jerks per second.
    function creak(at,length,gain,from,to,body) {
        const ring=body.map(([hz,q])=>({c:2*Math.exp(-q/rate)*Math.cos(tau*hz*tune/rate),d:Math.exp(-2*q/rate),
            g:Math.sin(tau*hz*tune/rate),y:0,z:0}));
        const start=Math.floor(rate*at), n=Math.floor(rate*length);
        let next=0, push=0;
        for(let j=0;j<n&&start+j<out.length;j++) {
            const u=j/n;
            if(j>=next) {
                push=(.62+.38*rand())*Math.sin(Math.PI*u)**.7;
                next=j+rate/(from+(to-from)*u)*(.84+.32*rand());
            } else push*=.72;
            let v=0;
            for(const r of ring) {
                const y=push*r.g+r.c*r.y-r.d*r.z;
                r.z=r.y;r.y=y;v+=y;
            }
            out[start+j]+=gain*v;
        }
    }
    // Iron-shod wheels on earth and gravel, never quite even.
    function wheels(gain) {
        let low=0, floor=0, axle=0, mid=0, grain=0, sway=0;
        const turn=tau*(.58+.07*variant)*tune/rate, lag=1.7*variant;
        for(let j=0;j<out.length;j++) {
            const n=2*rand()-1;
            low+=.042*(n-low); axle+=.06*(low-axle); floor+=.011*(axle-floor);
            mid+=.18*(n-mid);
            sway+=.00024*((2*rand()-1)*8-sway);
            grain=rand()>.9991 ? .35+.65*rand() : grain*.991;
            const weight=.72+.19*Math.sin(j*turn+lag)+.09*Math.sin(j*turn*2.3)+sway;
            out[j]+=gain*weight*(3.2*(axle-floor)+(.075+.35*grain)*(mid-low));
        }
    }
    switch(event) {
    // One grain of the drive. The next one starts after 1.1 s, both blend.
    case "roll": {
        wheels(.19);
        // Front and rear axles cross the same rut, a little apart.
        const rut=.24+.33*rand();
        for(const at of [rut,rut+.51+.16*rand()]) {
            hit(at,86+12*rand(),.085,24,.03);
            hit(at+.032,178+35*rand(),.052,31,.055);
        }
        if(variant!==1) creak(rut+.03,.43,.015,21,32,[[326,76],[562,100],[912,160]]);
        const fade=.4*rate;
        for(let i=0;i<out.length;i++) {
            const edge=Math.min(1,i/fade,(out.length-1-i)/fade);
            out[i]*=Math.sin(edge*Math.PI/2);
        }
        break;
    }
    case "saw": rasp(0,.32,.15,"saw"); rasp(.32,.27,.11,"saw"); break;
    case "mallet": hit(0,198,.44,30); hit(.007,532,.153,32); break;
    case "pin": hit(0,113,.42,22); hit(.075,772,.23,28); hit(.081,1561,.099,24); break;
    // One pull at the winch: the rope groans, the pawl clicks over the
    // ratchet and drops into its notch.
    case "winch": {
        creak(.02,.66,.062,34,71+6*variant,[[214,70],[391,95],[742,150]]);
        rasp(.03,.6,.075,"rope");
        for(let i=0;i<4;i++) {
            const at=.09+.155*i-.012*i*i+.008*rand();
            hit(at,1240+70*rand(),.075,74,.5); hit(at+.004,2310,.032,96,.3); hit(at+.006,231,.115,41,.2);
        }
        hit(.7,318,.2,38,.55); hit(.706,1010,.07,62,.45); hit(.718,121,.24,23,.14);
        break;
    }
    case "leather": rasp(0,.44,.33,"saw"); hit(.27,153,.18,27,.34); break;
    case "release":
        hit(0,536,.42,39); hit(.026,218,.35,22); rasp(.039,.38,.36,"rope");
        hit(.298,87,.63,15,.38); hit(.31,164,.27,21,.46); break;
    case "whip":
        rasp(0,.19,.61,"air"); hit(.026,317,.36,41,1.28);
        hit(.076,103,.37,17,.37); rasp(.093,.22,.23,"rope"); break;
    case "fly": rasp(0,.83,.72,"air"); break;
    case "burn": rasp(0,.86,.28,"fire"); hit(.108,187,.13,31); break;
    case "ground": hit(0,81,.73,17,.58); rasp(0,.47,.46,"crack"); break;
    // A hull that touches: dull, with some water.
    case "shipbump": hit(0,92,.5,14,.3); hit(.04,163,.22,20,.3); creak(.1,.5,.3,26,9,[[210,26],[388,34]]); rasp(.02,.85,.16,"air"); break;
    // A heavy stone into deep water: the slap, the hollow gulp, then the rain of drops.
    case "splash":
        hit(0,64,.8,11,.5); hit(.05,104,.5,15,.2); hit(.17,149,.24,19,.05); rasp(0,.42,.62,"crack"); rasp(.06,1.5,.58,"air");
        for(let i=0;i<30;i++) hit(.32+rand()**.7*1.3,620+rand()*1500,.03+.05*rand(),46+40*rand(),.3); break;
    case "salvage": hit(0,171,.3,24,.3); hit(.12,262,.16,30,.3); rasp(0,.6,.26,"air");
        for(let i=0;i<9;i++) hit(.1+rand()*.55,700+rand()*1200,.03+.03*rand(),50,.2); break;
    case "plank": creak(0,.36,.3,18,42,[[240,24],[431,40]]); hit(.37,118,.62,17,.9); hit(.378,284,.36,24,.8); hit(.5,131,.2,26,.4); rasp(.36,.5,.3,"air"); break;
    case "shipcrash":
        hit(0,58,.95,8,.9); hit(.012,118,.7,12,1); rasp(0,.5,.6,"crack"); hit(.07,205,.42,16,1);
        for(let i=0;i<13;i++) hit(.05+rand()*.75,150+rand()*420,.1+.2*rand(),20+26*rand(),.9);
        creak(.35,1.2,.5,38,8,[[170,18],[322,26],[540,38]]); rasp(.2,1.85,.34,"air"); break;
    case "shipsink":
        creak(0,2.3,.62,9,34,[[118,11],[207,18],[361,30]]); creak(.9,1.9,.4,22,7,[[88,9],[266,24]]); rasp(.1,3.2,.42,"air");
        for(let i=0;i<22;i++) hit(.5+rand()*2.6,190+rand()*260,.05+.1*rand(),26+20*rand(),.06); break;
    default: {
        const wood=event==="timber", roof=event==="tile";
        hit(0,wood?112:69,.82,10,.82); hit(.008,wood?294:152,.58,16,1);
        hit(.027,wood?164:211,.37,17,.73); rasp(.003,wood?.17:.32,.49,"crack");
        for(let i=0;i<7;i++) hit(.036+rand()*.22,(roof?780:wood?171:285)*(1+.84*rand()),.18+.13*rand(),24+17*rand());
        for(let i=0;i<17;i++) {
            const t=.27+rand()*.85, hz=wood?97+rand()*159:roof?257+rand()*751:103+rand()*364;
            const power=(.086+.25*rand())*(1.4-t);
            hit(t,hz,power,28+rand()*29,.67);
            hit(t+.083+.067*rand(),hz*1.14,power*.46,42,.42);
        }
        if(!wood) for(let i=0;i<8;i++) hit(.22+rand()*.74,580+rand()*870,.057,36+rand()*18,.45);
        else for(let i=0;i<5;i++) hit(.1+i*.038,139+i*47,.23,27,.29);
        rasp(.23,.85,.09,"saw");
    }}
    for(let i=0;i<out.length;i++) {
        if(i>2066) out[i]+=.117*out[i-787]+.093*out[i-1193]+.074*out[i-2066];
        out[i]=Math.tanh(out[i]*1.49)*Math.min(1,i/7,(out.length-1-i)/162);
    }
    return out;
}

const buffers=new WeakMap();
export function playSiege(context,bus,voices,event,gain,from,to,fast,pitch=1) {
    if(!context||context.state!=="running"||!bus||voices.size>=19||gain<.007) return;
    let clips=buffers.get(context);
    if(!clips) buffers.set(context,clips=new Map());
    const variant=Math.floor(Math.random()*3), key=event+variant;
    if(!clips.has(key)) {
        const wave=siegePCM(event,variant);
        const b=context.createBuffer(1,wave.length,rate);
        b.getChannelData(0).set(wave);
        clips.set(key,b);
    }
    const src=context.createBufferSource(), amp=context.createGain(), pan=context.createStereoPanner?.();
    src.buffer=clips.get(key);
    src.playbackRate.value=(fast?1.28:1)*pitch;
    amp.gain.value=.73*gain;
    src.connect(amp);
    if(pan) {
        pan.pan.setValueAtTime(from,context.currentTime);
        pan.pan.linearRampToValueAtTime(to,context.currentTime+src.buffer.duration/src.playbackRate.value);
        amp.connect(pan).connect(bus);
    } else amp.connect(bus);
    voices.add(src);
    src.onended=()=>{voices.delete(src);src.disconnect();amp.disconnect();pan?.disconnect();};
    src.start();
}
