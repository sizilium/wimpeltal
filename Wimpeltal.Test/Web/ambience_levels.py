"""Measure the Web Audio landscape before zoom and user volume, without speakers."""
from pathlib import Path
from playwright.sync_api import sync_playwright


def measure(page, source):
    return page.evaluate("""async () => {
        """ + source.replace("export function", "function") + """
        const result = {};
        const rate = 48000;
        for (const [name, air, trees, sea, sand = 0] of [
            ["meadow", .48, 0, 0], ["forest", .48, 1, 0], ["shore", .48, 0, 1],
            ["desert", .48, 0, 0, 1]
        ]) {
            let seed = 813;
            Math.random = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) / 4294967296;
            const audio = new OfflineAudioContext(2, rate * 24, rate);
            const scene = createLandscape(audio, audio.destination);
            scene.set(air, trees, sea, 0, sand);
            const channel = (await audio.startRendering()).getChannelData(0);
            const powers = [];
            const block = rate / 4;
            for (let start = rate; start < channel.length; start += block) {
                let sum = 0;
                for (let i = start; i < start + block; i++) sum += channel[i] ** 2;
                powers.push(sum / block);
            }
            const db = p => Math.round(100 * Math.log10(Math.max(1e-12, p))) / 10;
            powers.sort((a,b) => a-b);
            result[name] = {
                rms: db(powers.reduce((a,b) => a+b) / powers.length),
                quiet: db(powers[Math.floor(powers.length * .1)]),
                loud: db(powers[Math.floor(powers.length * .9)])
            };
        }
        // Use the simulation's three-second attack and release, sampled
        // every 200 ms. A second burst ends abruptly on pause.
        const audio = new OfflineAudioContext(2, rate * 21, rate);
        const bus = audio.createGain();
        bus.connect(audio.destination);
        let clock = 0;
        Object.defineProperty(audio, "currentTime", {get: () => clock});
        const scene = createLandscape(audio, bus);
        for (let step = 0; step <= 80; ++step) {
            clock = step / 5;
            scene.set(0, 0, 0, 0, 0, Math.max(0, Math.min(1, clock / 3, (16 - clock) / 3)));
        }
        bus.gain.setValueAtTime(0, 6);
        bus.gain.setValueAtTime(1, 7);
        clock = 18;
        scene.set(0, 0, 0, 0, 0, 1);
        clock = 20;
        scene.stop();
        const buffer = await audio.startRendering();
        const left = buffer.getChannelData(0), right = buffer.getChannelData(1);
        function rms(from, to, side = false) {
            let sum = 0;
            for (let i = Math.round(from * rate); i < Math.round(to * rate); i++)
                sum += (side ? left[i] - right[i] : left[i]) ** 2;
            return Math.round(100 * Math.log10(Math.max(1e-12, sum / ((to - from) * rate)))) / 10;
        }
        let peak = 0;
        for (const sample of left) peak = Math.max(peak, Math.abs(sample));
        result.rain = {start:rms(0,.5), wet:rms(4,6), muted:rms(6.1,6.9), stereo:rms(4,6,true),
            tail:rms(15.5,16), dry:rms(17,18), again:rms(19,20), paused:rms(20.1,21), peak};
        return result;
    }""")


if __name__ == "__main__":
    script = Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot/ambience.js"
    with sync_playwright() as pw:
        for engine, options in [(pw.chromium, {"channel": "chrome"}), (pw.firefox, {})]:
            browser = engine.launch(**options)
            levels = measure(browser.new_page(), script.read_text(encoding="utf8"))
            browser.close()
            print(engine.name, levels)
            rain = levels["rain"]
            assert -45 < rain["wet"] < -32 and .04 < rain["peak"] < .24
            assert max(rain["start"], rain["tail"]) < rain["wet"] - 12
            assert rain["stereo"] > rain["wet"] and abs(rain["again"] - rain["wet"]) < 2
            assert max(rain["muted"], rain["dry"], rain["paused"]) < -88
            assert levels["desert"]["rms"] > levels["meadow"]["rms"] + 6
            for name, ceiling in [("meadow", -48), ("forest", -43), ("shore", -35), ("desert", -37)]:
                stats = levels[name]
                assert -65 < stats["rms"] < ceiling, (name, stats)
                assert stats["loud"] - stats["quiet"] > 14, (name, stats)
