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
            assert levels["desert"]["rms"] > levels["meadow"]["rms"] + 6
            for name, ceiling in [("meadow", -48), ("forest", -43), ("shore", -35), ("desert", -37)]:
                stats = levels[name]
                assert -65 < stats["rms"] < ceiling, (name, stats)
                assert stats["loud"] - stats["quiet"] > 14, (name, stats)
