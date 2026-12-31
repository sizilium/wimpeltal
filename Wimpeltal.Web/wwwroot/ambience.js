let landscape;

// The sound fields share one stereo noise buffer. Independent clocks
// shift their timbre and loudness continuously, without a repeated wave clip.
function createLandscape(audio, output) {
    const noise = audio.createBuffer(2, 96000, 32000);
    for (let c = 0; c < 2; c++) {
        const values = noise.getChannelData(c);
        for (let i = 0; i < values.length; i++) values[i] = 2 * Math.random() - 1;
    }
    const sources = [];
    const mix = audio.createGain();
    mix.connect(output);
    function modulate(target, rate, amount) {
        const oscillator = audio.createOscillator();
        oscillator.frequency.value = rate;
        const depth = audio.createGain();
        depth.gain.value = amount;
        oscillator.connect(depth).connect(target);
        oscillator.start();
        sources.push(oscillator);
    }
    // A raised cosine cubed gives each gust a quiet interval. Keep the DC
    // term on the gain itself, since PeriodicWave ignores harmonic zero.
    function swell(gain, level, rhythm, firstPeak) {
        const wave = audio.createOscillator();
        const phase = 2 * Math.PI * rhythm * firstPeak;
        const harmonics = [0, 15 / 32, 6 / 32, 1 / 32];
        const real = harmonics.map((h, i) => h * Math.cos(i * phase));
        const imag = harmonics.map((h, i) => h * Math.sin(i * phase));
        wave.setPeriodicWave(audio.createPeriodicWave(real, imag, { disableNormalization: true }));
        wave.frequency.value = rhythm;
        gain.value = level * 10 / 32;
        const depth = audio.createGain();
        depth.gain.value = level;
        wave.connect(depth).connect(gain);
        wave.start();
        sources.push(wave);
    }
    function band(rate, frequency, q, level, rhythm, firstPeak) {
        const hiss = audio.createBufferSource();
        hiss.buffer = noise;
        hiss.loop = true;
        hiss.playbackRate.value = rate;
        const filter = audio.createBiquadFilter();
        filter.type = "bandpass";
        filter.frequency.value = frequency;
        filter.Q.value = q;
        // The frequency drifts for seconds. New coefficients per block of
        // 128 samples instead of per sample sound the same.
        filter.frequency.automationRate = "k-rate";
        modulate(filter.frequency, rhythm * .624, frequency * .22);
        const pulse = audio.createGain();
        swell(pulse.gain, level, rhythm, firstPeak);
        const gain = audio.createGain();
        gain.gain.value = 0;
        hiss.connect(filter).connect(pulse).connect(gain);
        hiss.start(0, Math.random() * 3);
        sources.push(hiss);
        return gain;
    }
    const wind = band(.81, 240, .8, .095, .123, 2);
    const rustle = band(1.13, 2100, 1.3, .044, .154, 2.6);
    // Keep the softer foam behind each crest, even during long sessions.
    const surf = band(.94, 480, .85, .16, .19, 1.4);
    const foam = band(1.21, 1680, 1, .042, .19, 2.2);
    // The diffuse wash uses the same stereo noise as the wind. Render the
    // individual drops once, then stagger two differently paced readings.
    // No timers or new audio nodes per drop, and no cost on dry maps.
    function rainField() {
        const field = audio.createGain();
        field.gain.value = 0;
        function layer(buffer, rate, level, frequency) {
            const source = audio.createBufferSource();
            source.buffer = buffer;
            source.loop = true;
            source.playbackRate.value = rate;
            const weight = audio.createGain();
            weight.gain.value = level;
            if (frequency) {
                const filter = audio.createBiquadFilter();
                filter.type = "bandpass";
                filter.frequency.value = frequency;
                filter.Q.value = .6;
                source.connect(filter).connect(weight);
            } else source.connect(weight);
            weight.connect(field);
            source.start(0, Math.random() * buffer.duration);
            sources.push(source);
        }
        layer(noise, .79, .058, 860);
        layer(noise, 1.04, .023, 3250);
        const rate = 20000;
        const drops = audio.createBuffer(2, 72000, rate);
        const left = drops.getChannelData(0), right = drops.getChannelData(1);
        for (let n = 0; n < 94; n++) {
            const start = Math.floor(Math.random() * (left.length - 1200));
            const pan = .2 + .6 * Math.random();
            const amplitude = .018 + .12 * Math.random() ** 3;
            const pitch = (780 + 2200 * Math.random()) * 2 * Math.PI / rate;
            const decay = 65 + 155 * Math.random();
            let water = 0;
            for (let i = 0; i < 1200; i++) {
                water += .56 * (Math.random() * 2 - 1 - water);
                const splash = water + .27 * Math.sin(pitch * i * (1 + .00042 * i));
                const drop = amplitude * splash * Math.min(1, i / 12) * Math.exp(-i / decay);
                left[start + i] += drop * (1 - pan);
                right[start + i] += drop * pan;
            }
        }
        layer(drops, .86, 1);
        layer(drops, 1.13, .74);
        return field;
    }
    let sandWind, shower;
    const stereo = audio.createStereoPanner();
    stereo.connect(mix);
    // A band nobody hears is unplugged once it has faded out. The browser
    // renders only what reaches the output; a silent band would cost as much
    // as a loud one, every second the game is open.
    const plugged = new Map(); // Infinity while heard, else the end of the fade
    function level(band, output, value, now, time) {
        const until = plugged.get(band);
        if (value > 0) {
            if (until === undefined) band.connect(output);
            plugged.set(band, Infinity);
        } else if (until === undefined) return;
        else if (until === Infinity) plugged.set(band, now + 12 * time);
        else if (now > until) {
            band.disconnect();
            plugged.delete(band);
            return;
        }
        band.gain.setTargetAtTime(value, now, time);
    }
    return {
        set(air, leaves, water, pan, sand, rain = 0) {
            const now = audio.currentTime;
            // Sand adds a higher, slower gust over the low wind. Allocate
            // only on first approach and reuse the same stereo noise.
            if (rain > 0) shower ??= rainField();
            if (shower) level(shower, mix, rain, now, .14);
            if (sand > 0) sandWind ??= band(.93, 840, 2.1, .11, .091, 3.4);
            if (sandWind) level(sandWind, mix, sand, now, .65);
            level(wind, mix, air + sand * .84, now, .45);
            level(rustle, mix, leaves, now, .36);
            level(surf, stereo, water, now, .28);
            level(foam, stereo, water, now, .23);
            stereo.pan.setTargetAtTime(pan, now, .24);
        },
        stop() {
            const now = audio.currentTime;
            mix.gain.setTargetAtTime(0, now, .009);
            for (const source of sources) source.stop(now + .055);
            sources[0].onended = () => mix.disconnect();
        }
    };
}

export function updateLandscape(audio, output, air, leaves, water, pan, sand, rain = 0) {
    if (!air && !leaves && !water && !sand && !rain) {
        landscape?.stop();
        landscape = undefined;
    } else if (audio?.state === "running") {
        landscape ??= createLandscape(audio, output);
        landscape.set(air, leaves, water, pan, sand, rain);
    }
}
