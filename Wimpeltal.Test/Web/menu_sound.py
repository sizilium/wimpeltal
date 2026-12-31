"""Measure both menu outputs, including a cold start before the world is ready.

    py -X utf8 menu_sound.py <package or URL> [chrome firefox]
"""
import json
import sys
from playwright.sync_api import sync_playwright
import harness


# Tap the real gain nodes at the speakers. Leave the media and autoplay
# implementations alone. In Chromium even a locator wait can activate the
# page, so collect the first sample from a console event before using one.
PROBE = """(() => {
    const meters = [], data = new Float32Array(2048);
    const connect = AudioNode.prototype.connect;
    AudioNode.prototype.connect = function(target, ...args) {
        if (target === this.context.destination && this instanceof GainNode) {
            const meter = this.context.createAnalyser();
            connect.call(this, meter);
            meters.push({node:this, meter});
        }
        return connect.call(this, target, ...args);
    };
    const start = AudioBufferSourceNode.prototype.start;
    let loops = 0, overlap = false;
    AudioBufferSourceNode.prototype.start = function(...args) {
        if (this.loop) loops++;
        return start.apply(this, args);
    };
    window.Audio = class extends Audio {
        constructor(...args) {
            super(...args);
            window.track = this;
        }
    };
    window.levels = () => {
        const peak = meters.map(({meter}) => {
            meter.getFloatTimeDomainData(data);
            return Math.max(...data);
        });
        return {peak, gain:meters.map(m => m.node.gain.value), loops, overlap,
            playing:!!window.track && !track.paused && track.currentTime > 0};
    };
    document.addEventListener("playing", ({target:video}) => {
        if (video.id !== "intro-video") return;
        const timer = setInterval(() => {
            if (video.paused) return clearInterval(timer);
            if (loops || window.track && !track.paused) overlap = true;
        }, 50);
    }, true);
})()"""


def verify(result, music, effects):
    print(result, flush=True)
    assert not result["overlap"]
    assert result["loops"] == int(effects) and result["playing"] == music
    if music or effects:
        assert len(result["gain"]) == 2
        expected = [1, .4] if music and effects else [.35, .6]
        assert all(abs(a - b) < .001 for a, b in zip(result["gain"], expected))
        assert all((p > .00001) == on for p, on in zip(result["peak"], [effects, music]))


def check(page, music, effects):
    if music or effects:
        page.wait_for_function("""([music, effects]) => {
            const s = levels();
            return (!music || s.playing && s.peak[1] > 0.00001) &&
                   (!effects || s.peak[0] > 0.00001);
        }""", arg=[music, effects], timeout=8000)
    verify(page.evaluate("levels()"), music, effects)


def exercise(browser, url, case):
    print(case, flush=True)
    page = browser.new_page(has_touch=True, locale="de-CH")
    guard = harness.Guard(page)
    q = page.locator
    held = []
    early = case in ("skip", "music", "effects")
    music, effects = case not in ("effects", "silent"), case not in ("music", "silent")
    try:
        page.add_init_script(PROBE)
        if case in ("music", "effects", "silent"):
            harness.use_mill(page)
            settings = dict(music=music, sfx=effects, musicVolume=60, sfxVolume=35)
            page.add_init_script("""for (const [key,value] of Object.entries(%s))
                localStorage.setItem("wimpeltal.settings."+key,JSON.stringify({value,rev:1}))"""
                                 % json.dumps(settings))
        if early:
            page.route("**/workers-directions.webp*", lambda route: held.append(route))
        page.add_init_script("""(() => {
            const timer = setInterval(() => {
                if (!performance.getEntriesByName('wimpeltal-menu').length ||
                    !document.getElementById("intro").hidden) return;
                clearInterval(timer);
                setTimeout(() => console.log("menu-audio " + JSON.stringify({...levels(),
                    activated:navigator.userActivation?.hasBeenActive,
                    film:!!performance.getEntriesByName("wimpeltal-film").length})), 1500);
            }, 50);
        })()""")
        with page.expect_console_message(lambda m: m.text.startswith("menu-audio "), timeout=90000) as message:
            page.goto(url + "?lang=de", wait_until="domcontentloaded")
            if case == "skip":
                q("#intro-skip").tap()
        first = json.loads(message.value.text.split(" ", 1)[1])
        if case != "skip":
            assert not first.get("activated"), first
        if case in ("film", "blocked"):
            assert first["film"]
        if case == "blocked":
            verify(first, False, False)
            # A tap on the landscape must be sufficient. No menu button.
            page.touchscreen.tap(12, 12)
        else:
            verify(first, music, effects)
        if case == "silent":
            page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length", timeout=90000)
        check(page, music, effects)
        if early:
            assert q("#stage.preparing-world").count() == 1
            q("[data-menu=new]").tap()
            q("#setup-close").wait_for()
            check(page, music, effects)
            assert len(held) == 1
            held.pop().continue_()
            page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length", timeout=90000)
            q("#setup-close").tap()
            q("#front-menu").wait_for()
            check(page, music, effects)
        guard.check(case)
    except Exception:
        print(guard.problems(), page.evaluate("levels()"), flush=True)
        raise
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[2:]):
            for allowed, cases in [(True, ["music", "effects", "silent", "film"]), (False, ["skip", "blocked"])]:
                _, options = harness.launch_options(name)
                if name == "chrome":
                    policy = "no-user-gesture-required" if allowed else "document-user-activation-required"
                    options["args"].append("--autoplay-policy=" + policy)
                else:
                    options["firefox_user_prefs"]["media.autoplay.default"] = 0 if allowed else 1
                with harness.browser(pw, name, intro=True, **options) as browser:
                    print(name, flush=True)
                    for case in cases:
                        exercise(browser, url, case)
