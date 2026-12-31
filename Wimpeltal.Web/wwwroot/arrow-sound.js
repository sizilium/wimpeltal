// Short mono Foley layers. Pitch and filtering differ per shot, with no effect
// on the simulation's random stream. Envelope times are in real seconds.
export function arrowPCM(stage, fire, variant, rate = 32000) {
    const duration = [.235, .34, fire ? .54 : .46, fire ? .76 : .39][stage];
    const pcm = new Float32Array(Math.ceil(rate * duration));
    let seed = 71237 + 7919 * variant + 163 * stage;
    const random = () => ((seed = (Math.imul(seed,1664525)+1013904223)>>>0) / 2147483648 - 1);
    // A short damped delay line models the released string. The rounded
    // reflections lose treble faster than the low modes die away.
    const string = new Float32Array(Math.round(rate/(238 + 11*variant)));
    const turn = 2 * Math.PI * (1 + (variant - 1) * .046);
    let low = 0, mid = 0, high = 0, sparks = 0, whirr = 0, phase = 0;
    for (let i = 0; i < pcm.length; i++) {
        const t = i / rate, u = t / duration, n = random();
        low += .042 * (n-low);
        mid += .245 * (n-mid);
        high += .73 * (n-high);
        const grain = high-mid, air = mid-low;
        if (fire) sparks = random() > .9982 ? .38 + .62 * Math.abs(n) : sparks * .981;
        const ring = (hz,d) => Math.sin(turn*hz*t)*Math.exp(-d*t);
        let v;
        if (stage === 0) {
            // The nock draws back, leather and wood under tension.
            const strain = .5 + .5 * Math.sin(turn*(35*t+87*t*t));
            v = Math.sin(Math.PI*u)**1.5 * ((air*.12 + grain*.036)*strain +
                (.037*grain + .18*low)*(.42+.58*strain) + (fire ? .13*low + sparks*grain*.15 : 0));
        } else if (stage === 1) {
            // A dry release transient over the dying modes of the bow limbs.
            const pos = i % string.length;
            const reflected = string[pos];
            string[pos] = i < string.length ? air + .29*grain :
                .83*(.54*reflected + .46*string[(pos+1)%string.length]);
            const twang = turn*(182*t + .98*(1-Math.exp(-48*t)));
            v = (.86*grain + .68*air)*Math.exp(-153*t) + .15*ring(117,28) + .38*reflected +
                .11*Math.sin(twang)*Math.exp(-30*t) + .08*Math.sin(2.07*twang)*Math.exp(-27*t) +
                .08*ring(773,44) + .32*air*Math.exp(-29*t);
            if (fire) v += (.82*low+.24*air+sparks*grain*.46)*Math.sin(Math.PI*u)**.7;
        } else if (stage === 2) {
            // Fletching pass-by. A moving resonant band gives the air a
            // descending pitch without a sustained oscillator whistle.
            const sweep = 1/(1+Math.exp((u-.51)*14));
            phase += turn*(790+715*sweep)/rate;
            whirr += .016*(air*Math.cos(phase)-whirr);
            const pass = Math.sin(Math.PI*u)**1.45;
            v = pass * (3.6*whirr*Math.cos(phase) + .27*air + .08*grain);
            if (fire) v += pass*(.96*low + .19*air + .64*grain*sparks);
        } else {
            // Shaft knock followed by the surface reaction. On armour,
            // a bright, short scrape follows the head as it glances off.
            v = (.65*grain + .68*mid)*Math.exp(-104*t) + .34*ring(132,36) + .63*air*Math.exp(-38*t) +
                .22*ring(247,42) + .13*ring(508,55) + .07*ring(1033,82) +
                .27*grain*Math.exp(-196*Math.abs(t-.034-variant*.005)) +
                .034*ring(681,23) + .36*air*Math.exp(-74*Math.abs(t-.077));
            if (fire) v += (1-Math.exp(-58*t))*Math.exp(-4.9*t)*(1.35*low+.26*air+.8*sparks*grain)
                + .095*ring(94,17) + .5*sparks*grain*Math.sin(Math.PI*u);
            else {
                const slide=Math.max(0,t-.021);
                v += .088*ring(1583,26) + .058*ring(2431,37) + .034*ring(3763,59)
                    + (1-Math.exp(-245*slide))*Math.exp(-25*slide) *
                        (.17*grain+.068*Math.sin(turn*(2100*slide-1790*slide*slide)));
            }
        }
        pcm[i] = Math.tanh(v*1.38) * Math.min(1,t*1800,(duration-t)*90);
    }
    return pcm;
}

const cache = new WeakMap();
export function playArrow(context, bus, voices, stage, fire, gain, from, to, fast) {
    if (!context || context.state !== "running" || !bus || voices.size >= 20 || gain <= .001) return;
    let clips = cache.get(context);
    if (!clips) cache.set(context, clips = new Map());
    const variant = Math.floor(Math.random()*3);
    const id = stage*6 + (fire ? 3 : 0) + variant;
    if (!clips.has(id)) {
        const wave = arrowPCM(stage, fire, variant);
        const buffer = context.createBuffer(1,wave.length,32000);
        buffer.getChannelData(0).set(wave);
        clips.set(id,buffer);
    }
    const source = context.createBufferSource(), level = context.createGain();
    source.buffer = clips.get(id);
    source.playbackRate.value = (.98 + Math.random()*.04) * (fast ? 1.28 : 1);
    level.gain.value = gain * (fire ? .68 : .79);
    source.connect(level);
    const stereo = context.createStereoPanner?.();
    if (stereo) {
        stereo.pan.setValueAtTime(from,context.currentTime);
        stereo.pan.linearRampToValueAtTime(to,context.currentTime + source.buffer.duration/source.playbackRate.value);
        level.connect(stereo).connect(bus);
    } else level.connect(bus);
    voices.add(source);
    source.onended = () => {
        voices.delete(source);
        source.disconnect();
        level.disconnect();
        stereo?.disconnect();
    };
    source.start();
}
