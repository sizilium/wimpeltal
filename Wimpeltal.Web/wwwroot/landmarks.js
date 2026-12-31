// Coordinates on the 384px masters. The fragment program samples the actual
// painted cell. A frame needs neither an extra texture nor a canvas redraw.
export const landmarkMotion = `
vec4 landmarkAt(vec2 p) {
    vec2 inset = .5 / atlasExtent();
    return atlasSample(clamp(mix(bounds.xy,bounds.zw,p/384.),bounds.xy+inset,bounds.zw-inset));
}
mat2 turnPart(float a) {
    float c=cos(a), s=sin(a);
    return mat2(c,s,-s,c);
}
// A travelling fold widens towards the free end. Keep the pole and finial
// still, including on the two small standards at the sides of each arena.
vec4 streamer(vec4 ink, vec2 p, vec3 mast, float t) {
    vec2 q=p-mast.xy;
    if(q.x<=2. || q.x>mast.z || abs(q.y)>22.) return ink;
    float span=(q.x-2.)/(mast.z-2.);
    float wave=5.1*t+.11*mast.x-.128*q.x;
    float sway=span*(5.6*sin(wave)+2.4*sin(.61*wave+.062*q.x));
    vec4 flag=landmarkAt(p-vec2(0.,sway));
    flag.rgb*=1.+.13*span*cos(wave);
    return flag;
}
vec4 hearth(vec4 ink, vec2 p, vec3 basket, float t) {
    // Keep the grate fixed. Flame tips rise and lean independently of the
    // light cast by the embers onto the stones above the opening.
    vec2 q=(p-basket.xy)/basket.z;
    if(abs(q.x)>1.38 || q.y>1. || q.y< -1.7) return ink;
    float glow=.6+.22*sin(t*9.7)+.18*sin(t*16.8+q.x*4.);
    if(q.y<0.) {
        float plume=smoothstep(.02,1.3,-q.y)*(1.-smoothstep(.75,1.38,abs(q.x)));
        float wave=sin(9.1*t+q.y*4.+q.x*3.);
        vec2 bend=vec2(.13*wave+.08*sin(4.7*t),.17*sin(11.*t+q.x*7.)+.07*wave);
        ink=landmarkAt(p+basket.z*bend*plume);
    }
    float heat=max(0.,ink.r-ink.b);
    ink.rgb+=vec3(.39,.29,.052)*(glow-.32)*heat*(1.-smoothstep(.44,1.36,length(q)));
    return ink;
}
vec4 bell(vec4 ink,vec2 p,vec3 hanger,float t) {
    vec2 d=(p-hanger.xy)/hanger.z;
    if(d.y<0. || d.y>1.12 || abs(d.x)>.43) return ink;
    float sway=.074*sin(3.75*t)*(.68+.32*sin(t*.71));
    // The tongue trails the yoke and strikes the inside of the lip.
    vec2 q=turnPart(sway)*d;
    q.x+=.049*sin(t*3.75-1.6)*smoothstep(.82,.96,d.y);
    float weight=(1.-smoothstep(.345,.43,abs(d.x)))*(1.-smoothstep(1.,1.12,d.y));
    return mix(ink,landmarkAt(hanger.xy+q*hanger.z),weight);
}
vec4 fountain(vec4 ink,vec2 p,float t) {
    vec2 q=p-vec2(261.,309.);
    if(abs(q.x)>38. || q.y<0. || q.y>35.) return ink;
    float fall=clamp(q.y/26.,0.,1.);
    float jet=1.-smoothstep(2.,6.,abs(q.x+fall*1.65*sin(9.*t-.32*q.y)));
    float band=.56+.44*sin(1.05*q.y-24.*t);
    vec2 pool=vec2(q.x,(q.y-29.)*5.2);
    float r=length(pool);
    float ripple=(.5+.5*cos(.75*r-9.*t))*(1.-smoothstep(20.,36.,r));
    float sheen=jet*band*(1.-smoothstep(24.,31.,q.y))+.7*ripple;
    return mix(ink,vec4(.8,.96,1.,1.),.78*sheen);
}
vec4 landmark(float cell,float t,vec2 p,vec4 ink) {
    if(cell==4.) return hearth(ink,p,vec3(193.,57.,37.),t);
    if(cell==15.) return hearth(ink,p,vec3(191.,146.,20.),t);
    if(cell==3.) return hearth(ink,p,vec3(292.,322.,24.),t);
    if(cell==10.) return hearth(ink,p,vec3(273.,306.,20.),t);
    if(cell==14.) return hearth(ink,p,vec3(274.,298.,21.),t);
    if(cell==19.) return fountain(ink,p,t);
    if(cell==18.) {
        vec2 q=p-vec2(282.,299.);
        if(abs(q.x)<23. && abs(q.y)<22.)
            ink.rgb+=vec3(.15,.35,.08)*(.5+.5*sin(q.y*.65-16.*t))*(1.-smoothstep(3.,16.,abs(q.x)));
        return ink;
    }
    if(cell==8.) return bell(ink,p,vec3(268.,93.,43.),t);
    if(cell==16.) return bell(ink,p,vec3(188.,82.,36.),t);
    if(cell==23.) {
        if(p.y<248.) return bell(ink,p,vec3(157.,124.,110.),t);
        if(p.x<291.) return hearth(ink,p,vec3(257.,330.,19.),t);
        // Project the spokes back to the circular wheel before turning them.
        // The iron tyre and the bearing on the axle stay fixed.
        vec2 radius=vec2(31.,39.), hub=vec2(330.,318.);
        vec2 q=(p-hub)/radius;
        if(dot(q,q)<.76) {
            vec4 wheel=landmarkAt(hub+radius*(turnPart(-t*1.13)*q));
            ink=mix(ink,wheel,1.-smoothstep(.69,.85,length(q)));
        }
        return ink;
    }
    if(cell==6.) {
        // The blade runs behind both the railing and the timber upright.
        vec2 hub=vec2(159.,249.), r=vec2(46.,52.), q=(p-hub)/r;
        if(p.x<168. && p.y<262.-(p.x-120.)*.12 && dot(q,q)<1.07) {
            float a=atan(q.y,q.x), d=length(q);
            float glint=.5+.5*sin(6.*a-t*9.);
            if(d>.83 && p.x<160.) {
                // Neighbouring teeth trade places after one pitch. Mask the
                // ends of the arc so the wooden rail never follows the saw.
                float stepAt=fract(t*6.);
                vec4 tooth=landmarkAt(hub+turnPart(-stepAt*.2244)*q*r);
                vec4 next=landmarkAt(hub+turnPart((1.-stepAt)*.2244)*q*r);
                float arc=smoothstep(.04,.32,-q.x)*(1.-smoothstep(-.07,.08,q.y));
                ink=mix(ink,mix(tooth,next,stepAt),arc);
            } else if(d>.37) ink.rgb*=.79+.32*glint;
        }
        return ink;
    }
    if(cell==5.) return streamer(streamer(ink,p,vec3(82.,46.,61.),t),p,vec3(292.,45.,66.),t);
    if(cell==7.) return streamer(streamer(ink,p,vec3(99.,36.,80.),t),p,vec3(267.,33.,74.),t);
    if(cell==9.) {
        ink=streamer(ink,p,vec3(72.,70.,62.),t);
        ink=streamer(ink,p,vec3(201.,37.,76.),t);
        return streamer(ink,p,vec3(316.,74.,60.),t);
    }
    if(cell==17.) {
        ink=streamer(ink,p,vec3(99.,79.,49.),t);
        ink=streamer(ink,p,vec3(176.,31.,63.),t);
        return streamer(ink,p,vec3(262.,67.,60.),t);
    }
    if(cell==20.) {
        ink=streamer(ink,p,vec3(48.,88.,46.),t);
        ink=streamer(ink,p,vec3(103.,52.,66.),t);
        ink=streamer(ink,p,vec3(193.,36.,78.),t);
        return streamer(ink,p,vec3(291.,64.,67.),t);
    }
    if(cell==22.) return streamer(streamer(ink,p,vec3(107.,34.,61.),t),p,vec3(251.,33.,63.),t);
    if(cell==0. || cell==2. || cell==11.) {
        // Cable and payload swing about the pin, with less travel at the top.
        vec2 pivot=cell==0. ? vec2(338.,149.) : cell==2. ? vec2(47.,211.) : vec2(343.,149.);
        vec2 q=p-pivot;
        float lengthY=cell==2.?76.:130.;
        if(q.y<0. || q.y>lengthY+14. || abs(q.x)>43.) return ink;
        float span=1.-smoothstep(32.,43.,abs(q.x));
        float tail=1.-smoothstep(lengthY,lengthY+14.,q.y);
        return landmarkAt(p+vec2(.053*q.y*sin(t*2.7)*span*tail,0.));
    }
    if(cell==24.) {
        // The gnomon and sun face are fixed. Only the shadow crosses the dial.
        vec2 q=p-vec2(171.,136.);
        if(length(q-vec2(0.,10.))<42. && q.y>7.) {
            float a=1.04*sin(t*.27);
            float across=abs(dot(q,vec2(cos(a),-sin(a))));
            float shadow=1.-smoothstep(.85,2.7+.05*q.y,across);
            ink.rgb*=1.-.53*shadow*smoothstep(7.,15.,q.y);
        }
        return ink;
    }
    // Sunlight travels over the glasshouse, glazed domes and gilt crest.
    vec3 pane=cell==12.?vec3(202.,92.,81.):cell==21.?vec3(218.,86.,67.):
        cell==25.?vec3(147.,179.,44.):cell==13.?vec3(230.,59.,24.):vec3(177.,53.,43.);
    vec2 q=(p-pane.xy)/pane.z;
    if(dot(q,q)<1.) {
        float ray=fract(.152*t+.063*cell)*5.-2.5;
        float shine=(1.-smoothstep(.04,.22,abs(q.x+.34*q.y-ray)))*(1.-dot(q,q));
        ink.rgb+=vec3(.68,.58,.36)*shine*ink.a;
    }
    return ink;
}
`;
