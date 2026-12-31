"""Touch and Web Audio checks for mobile_smoke.py."""


def observe_audio(page):
    # Observe from document creation, including autoplay after the intro.
    page.add_init_script("""(() => {
        const connect = AudioNode.prototype.connect;
        window.stopObservingAudio = () => { AudioNode.prototype.connect = connect; };
        const outputs = window.audioOutputs = [];
        AudioNode.prototype.connect = function(target, ...args) {
            const result = connect.call(this, target, ...args);
            if (this instanceof MediaElementAudioSourceNode) window.musicGain = target;
            if (this instanceof GainNode && target === this.context.destination) {
                const analyser = this.context.createAnalyser();
                connect.call(this, analyser);
                this.peak = () => {
                    const samples = new Float32Array(analyser.fftSize);
                    analyser.getFloatTimeDomainData(samples);
                    return Math.max(...samples.map(Math.abs));
                };
                outputs.push(this);
            }
            return result;
        };
    })()""")


def check_volume_controls(page, swipe):
    page.evaluate("""() => {
        stopObservingAudio();
        window.effectsGain = audioOutputs.find(node => node !== window.musicGain);
        if (!effectsGain || !audioOutputs.includes(window.musicGain))
            throw Error("Missing separate Web Audio outputs");
    }""")
    music = page.locator(".audio-channel input[type=checkbox]").first
    assert music.is_checked()
    assert page.locator("#game-music-volume").input_value() == "40"
    assert abs(page.evaluate("musicGain.gain.value") - .4) < .001
    page.wait_for_function("musicGain.peak() > 0.0001")
    # Simulate an OS background/foreground transition and observe the real graph.
    page.evaluate("""() => {
        Object.defineProperty(document, "hidden", {configurable:true, value:true});
        document.dispatchEvent(new Event("visibilitychange"));
    }""")
    page.wait_for_function("musicGain.context.state === 'suspended'")
    page.evaluate("""() => {
        delete document.hidden;
        document.dispatchEvent(new Event("visibilitychange"));
    }""")
    page.wait_for_function("musicGain.context.state === 'running' && musicGain.peak() > 0.0001")
    for control, channel, other, index in (
        ("game-music-volume", "music", "effects", 8),
        ("game-volume", "effects", "music", 2),
    ):
        level = page.locator("#" + control)
        box = level.bounding_box()
        x, y, width = box["x"], box["y"] + box["height"]/2, box["width"]
        unchanged = page.evaluate(other + "Gain.gain.value")
        page.touchscreen.tap(x + 2, y)
        assert level.input_value() == "0"
        page.wait_for_function(channel + "Gain.gain.value === 0 && " + channel + "Gain.peak() === 0")
        # Leave the track vertically to test that the first contact stays in control.
        swipe(x + width * .2, y, width * .55, 32)
        value = int(level.input_value())
        assert 72 <= value <= 81, (control, value)
        assert page.locator(f'output[for="{control}"]').inner_text() == f"{value} %"
        assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','options')")[index] == value
        assert abs(page.evaluate(channel + "Gain.gain.value") - value / 100) < .001
        assert abs(float(page.evaluate(f"localStorage['wimpeltal.{channel}Volume']")) - value / 100) < .001
        assert page.evaluate(other + "Gain.gain.value") == unchanged
        page.wait_for_function("musicGain.peak() > 0.0001")
    # Leave a siege while paused during the fade. Resume at the chosen level.
    page.evaluate("""async () => {
        const game = await import('./wimpeltal.js');
        game.siegeMusic(true);
        game.pauseMusic(true);
        game.siegeMusic(false);
        await new Promise(resolve => setTimeout(resolve, 450));
        game.pauseMusic(false);
    }""")
    page.wait_for_function("musicGain.peak() > 0.0001")
    assert abs(page.evaluate("musicGain.gain.value") - float(page.locator('#game-music-volume').input_value()) / 100) < .001
    music.tap()
    page.wait_for_function("musicGain.peak() === 0")
    # No world sounds in the main menu. Send a quiet, known sample through
    # the normal effects path and measure its peak after the master gain.
    page.evaluate("""async () => {
        const game = await import('./wimpeltal.js');
        const tone = Float32Array.from({length:24000},
            (_, i) => 0.05 * Math.sin(i * Math.PI / 24));
        game.registerSound(-1, 24000, tone);
        game.sound(-1, 1);
    }""")
    page.wait_for_function("Math.abs(effectsGain.peak() - effectsGain.gain.value * .05) < .002")
