"""Measure the Web Audio landscape before zoom and user volume, without speakers.
With a file name, the surf of an island is also written there as a WAV."""
import base64, struct, sys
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


def surf(page, source):
    """An island coast in view for 40 s, then inland for 10 s, back at the coast, pause at 64 s."""
    return page.evaluate("""async () => {
        """ + source.replace("export ", "") + """
        let seed = 813;
        Math.random = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) / 4294967296;
        const hz = 48000, db = p => Math.round(100 * Math.log10(Math.max(1e-12, p))) / 10;
        async function render(length, view) {
            const audio = new OfflineAudioContext(2, hz * length, hz);
            let clock = 0;
            Object.defineProperty(audio, "currentTime", {get: () => clock});
            Object.defineProperty(audio, "state", {get: () => "running"});
            for (let step = 0; step < length * 5; ++step) {
                clock = step / 5;
                const [heard, sea, shore] = view(clock);
                updateSurf(audio, audio.destination, heard, sea, shore, .2);
            }
            scene = undefined;
            const buffer = await audio.startRendering();
            return [buffer.getChannelData(0), buffer.getChannelData(1)];
        }
        // Energy by quarter second, all of it or only the hiss above 5 kHz.
        function blocks(wave, from, to, hiss) {
            const list = [], w = Math.tan(Math.PI * 5000 / hz), k = 1 / (1 + Math.SQRT2 * w + w * w);
            let x1 = 0, x2 = 0, y1 = 0, y2 = 0, sum = 0;
            for (let i = from * hz; i < to * hz; ++i) {
                let v = wave[i];
                if (hiss) {
                    const y = k * (v - 2 * x1 + x2) - 2 * k * (w * w - 1) * y1 - k * (1 - Math.SQRT2 * w + w * w) * y2;
                    x2 = x1; x1 = v; y2 = y1; v = y1 = y;
                }
                sum += v * v;
                if ((i + 1) % (hz / 4) === 0) { list.push(sum / (hz / 4)); sum = 0; }
            }
            return list;
        }
        function stats(list) {
            const s = list.toSorted((a, b) => a - b);
            return {rms: db(s.reduce((a, b) => a + b) / s.length), quiet: db(s[Math.floor(.1 * s.length)]), loud: db(s[Math.floor(.9 * s.length)])};
        }
        const start = performance.now(), [left, right] = await render(68, t => t >= 64 ? [false, 0, 0] : t >= 40 && t < 50 ? [true, 0, 0] : [true, .6, 1]);
        const [open] = await render(40, () => [true, 1, 0]), [inland] = await render(4, () => [true, 0, 0]);
        // How alike two stretches of the loudness are: a heard loop would repeat.
        const course = blocks(left, 3, 40).map(Math.sqrt), mean = course.reduce((a, b) => a + b) / course.length;
        let alike = 0;
        for (let lag = 16; lag < 80; ++lag) {
            let a = 0, b = 0, c = 0;
            for (let i = 0; i + lag < course.length; ++i) {
                const u = course[i] - mean, v = course[i + lag] - mean;
                a += u * v; b += u * u; c += v * v;
            }
            alike = Math.max(alike, a / Math.sqrt(b * c));
        }
        const deep = rumblePCM()[0];
        let jump = 0, most = 0, peak = 0, apart = 0, total = 0;
        for (let i = 1; i < deep.length; ++i) most = Math.max(most, Math.abs(deep[i] - deep[i - 1]));
        jump = Math.abs(deep[0] - deep.at(-1));
        for (let i = 0; i < left.length; ++i) {
            peak = Math.max(peak, Math.abs(left[i]), Math.abs(right[i]));
            apart += (left[i] - right[i]) ** 2; total += left[i] ** 2 + right[i] ** 2;
        }
        const ends = [0, 1, 2].flatMap(v => wavePCM(v).flatMap(w => [Math.abs(w[0]), Math.abs(w.at(-1))]));
        const t0 = performance.now(); wavePCM(0); const wave = performance.now() - t0;
        const pcm = new Int16Array(60 * hz);
        for (let i = 0; i < 30 * hz; ++i) { pcm[2 * i] = 32767 * left[i + 3 * hz]; pcm[2 * i + 1] = 32767 * right[i + 3 * hz]; }
        let text = ""; const bytes = new Uint8Array(pcm.buffer);
        for (let i = 0; i < bytes.length; i += 32768) text += String.fromCharCode(...bytes.subarray(i, i + 32768));
        return {coast: stats(blocks(left, 3, 40)), hiss: stats(blocks(left, 3, 40, true)), open: stats(blocks(open, 3, 40)),
            leaving: stats(blocks(left, 40, 42)).rms, gone: stats(blocks(left, 47, 50)).rms, again: stats(blocks(left, 54, 64)).rms,
            paused: stats(blocks(left, 65, 68)).rms, inland: stats(blocks(inland, 0, 4)).rms, alike, seam: jump / most, peak,
            stereo: apart / total, ends: Math.max(...ends), wave, sample: btoa(text)};
    }""")


if __name__ == "__main__":
    script = Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot/ambience.js"
    with sync_playwright() as pw:
        for engine, options in [(pw.chromium, {"channel": "chrome"}), (pw.firefox, {})]:
            browser = engine.launch(**options)
            levels = measure(browser.new_page(), script.read_text(encoding="utf8"))
            sea = surf(browser.new_page(), script.with_name("surf-sound.js").read_text(encoding="utf8"))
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
            sample = base64.b64decode(sea.pop("sample"))
            if len(sys.argv) > 1 and engine is pw.chromium:
                Path(sys.argv[1]).write_bytes(b"RIFF" + struct.pack("<I", 36 + len(sample)) + b"WAVEfmt " +
                    struct.pack("<IHHIIHH", 16, 1, 2, 48000, 192000, 4, 16) + b"data" + struct.pack("<I", len(sample)) + sample)
            print("  surf", sea)
            # As loud as the shore of a lake, a little more at most, and never at its limit.
            assert abs(sea["coast"]["rms"] - levels["shore"]["rms"]) < 3 and .03 < sea["peak"] < .5
            assert -52 < sea["open"]["rms"] < sea["coast"]["rms"] - 4
            # Waves, not a constant hiss: the high part is small and comes and goes.
            assert sea["coast"]["loud"] - sea["coast"]["quiet"] > 8
            assert sea["hiss"]["rms"] < sea["coast"]["rms"] - 12 and sea["hiss"]["loud"] - sea["hiss"]["quiet"] > 10
            assert sea["alike"] < .6 and sea["seam"] < 1 and sea["ends"] < 1e-3 and .1 < sea["stereo"] < 1.2
            # Scrolled inland it fades, away from the sea there is none, and pause is silent.
            assert sea["gone"] < sea["leaving"] - 15 and sea["gone"] < -60 and abs(sea["again"] - sea["coast"]["rms"]) < 5
            assert max(sea["paused"], sea["inland"]) < -88
