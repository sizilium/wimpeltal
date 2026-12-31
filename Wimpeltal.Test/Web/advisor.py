"""Advisor in real campaign games and a test save with a pending watch rotation.

    py -E -X utf8 advisor.py <web package> <fixture directory or swap.save> <screenshots> [chrome firefox]

Generate the save with WIMPELTAL_ADVISOR_SWAP in AdvisorNeedsRealReliefInTheRightZone.
Optionally set WIMPELTAL_ADVISOR_CARRIER to the save from AdvisorFollowsAWorkingCarrierAfterLoading.
"""
import os
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


# Watch the real decoded clips through to playback, without replacing them.
# Keep the simulation on its normal monotonic clock.
OBSERVE = r"""(() => {
    performance.setResourceTimingBufferSize(4000);
    const now = Date.now;
    window.elapsed = 0;
    Date.now = () => now() + elapsed;
    window.voices = [];
    const connect = AudioNode.prototype.connect;
    AudioNode.prototype.connect = function(target,...args) {
        if (this instanceof MediaElementAudioSourceNode) window.scoreGain = target.gain;
        return connect.call(this,target,...args);
    };
    const clips = new WeakMap(), read = Response.prototype.arrayBuffer;
    Response.prototype.arrayBuffer = async function(...args) {
        const bytes = await read.apply(this,args);
        const file = this.url.match(/\/audio\/(?:advisor\/de\/([^/?]+)|(wachtausch))\.mp3/);
        if (file) clips.set(bytes,file[1] || file[2]);
        return bytes;
    };
    const decode = BaseAudioContext.prototype.decodeAudioData;
    BaseAudioContext.prototype.decodeAudioData = function(bytes,...args) {
        const result = decode.call(this,bytes,...args);
        const file = clips.get(bytes);
        if (file) result.then(buffer => clips.set(buffer,file), () => {});
        return result;
    };
    const start = AudioBufferSourceNode.prototype.start;
    AudioBufferSourceNode.prototype.start = function(...args) {
        const file = clips.get(this.buffer);
        const result = start.apply(this,args);
        if (file) {
            const spoken = {file, duration:this.buffer.duration, ended:false};
            const begin = this.context.currentTime;
            voices.push(spoken);
            // Well after the short fade, while the voice is still running.
            setTimeout(() => { if (!spoken.ended) spoken.score = window.scoreGain?.value; }, 700);
            if (file === "wachtausch") {
                // Listen to the running source in parallel, leaving the
                // game's output graph and system volume untouched.
                const meter = this.context.createAnalyser();
                this.connect(meter);
                const samples = new Float32Array(meter.fftSize);
                spoken.peak = 0;
                function measure() {
                    meter.getFloatTimeDomainData(samples);
                    for (const sample of samples) spoken.peak = Math.max(spoken.peak, Math.abs(sample));
                    if (!spoken.ended) requestAnimationFrame(measure);
                }
                measure();
            }
            this.addEventListener("ended", () => {
                spoken.elapsed = this.context.currentTime - begin;
                spoken.ended = true;
            }, {once:true});
        }
        return result;
    };
})();"""


def prepare(page, url, save, slots=("Wache", "Traeger", "Bewachung", "Boot", "Weg")):
    # Import just the generated scenes into a disposable local browser profile.
    if save.is_dir():
        files = {slot: save / (slot + ".save") for slot in slots}
    else:
        files = {"Wache": save}
        if carrier := os.environ.get("WIMPELTAL_ADVISOR_CARRIER"):
            files["Traeger"] = Path(carrier)
    scenes = {"__scene-" + slot: path.read_bytes() for slot, path in files.items()}
    page.route("**/__scene-*", lambda route: route.fulfill(body=scenes[route.request.url.rsplit("/", 1)[-1]]))
    page.goto(url + "game-config.json")
    page.evaluate("""async slots => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.jost.welcome","1");
        const {withSaves} = await import("./storage.js");
        for (const slot of slots) {
            const bytes = new Uint8Array(await (await fetch("__scene-" + slot)).arrayBuffer());
            await withSaves("readwrite", store => store.put(bytes,slot + ".save"));
        }
        const req = indexedDB.open("wimpeltal.campaign");
        req.onupgradeneeded = () => req.result.createObjectStore("progress");
        const db = await new Promise(resolve => req.onsuccess = () => resolve(req.result));
        const tx = db.transaction("progress","readwrite");
        tx.objectStore("progress").put(9,"unlocked");
        await new Promise(resolve => tx.oncomplete = resolve);
        db.close();
    }""", list(files))
    page.add_init_script(OBSERVE)
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    page.locator("#front-menu").wait_for(timeout=90000)


def settings(page, expected, enable=None, out=None):
    q = page.locator
    q("[data-hud=game]").tap()
    q("[data-action=ShowOptions]").tap()
    switch = q("#advisor-enabled")
    switch.wait_for()
    assert switch.is_checked() == expected, (expected, q(".game-options").inner_text())
    if out:
        page.screenshot(path=out / "settings.png")
        reachable(switch)
    if enable is not None:
        switch.tap()
        assert switch.is_checked() == enable
    q(".game-options .hub-close").tap()
    q("[data-hud=game]").wait_for()


def mission(page, number):
    q = page.locator
    q("[data-menu=missions]").tap()
    q("#touch-setup .mission-list-toggle").tap()
    q("#touch-setup .mission-list button").nth(number - 1).tap()
    page.wait_for_function("n => document.querySelector('#setup-value').textContent.includes(n+' /')", arg=number)
    q("#touch-start:enabled").tap()
    q("[data-hud=game]").wait_for(timeout=90000)


def found_castle(page):
    # A regular tap at a legal castle site. The virtual game view is cropped
    # to the screen, keeping its centre at (480, 320).
    point = page.evaluate("""() => {
        const scale = Math.max(innerWidth/960, innerHeight/640);
        for (let r=0; r<250; r+=8) for (let a=0; a<6.28; a+=.12) {
            const x=Math.round(r*Math.cos(a)), y=Math.round(r*Math.sin(a));
            const px=Math.round(innerWidth/2+x*scale), py=Math.round(innerHeight/2+y*scale);
            if (px<24 || px>innerWidth-24 || py<80 || py>innerHeight-120) continue;
            if ([[0,0],[-3,0],[3,0],[0,-3],[0,3]].every(([dx,dy]) =>
                DotNet.invokeMethod("Wimpeltal.Web","TooltipKey",480+x+dx,320+y+dy)==="BuildCastle"))
                return [px,py];
        }
    }""")
    assert point, "No castle site in reach"
    page.touchscreen.tap(*point)
    q = page.locator
    q("[data-hud=build][data-action-code=BuildCastle], #game-hud[data-castle=true]").first.wait_for()
    if q("#game-hud").get_attribute("data-castle") == "false":
        q("[data-hud=build]").tap()
    q("#game-hud[data-castle=true]").wait_for()


def quit_game(page):
    q = page.locator
    q("[data-hud=game]").tap()
    q("[data-action=ShowQuit]").tap()
    q("[data-action=QuitConfirm]").tap()
    q("#front-menu").wait_for()


def reachable(control):
    # Playwright.tap scrolls targets into view itself. Verify their actual
    # visibility first, particularly in the small landscape guard menu.
    control.wait_for()
    assert control.evaluate("""b => {
        const r = b.getBoundingClientRect();
        return !b.disabled && !b.closest("[inert]") && r.left >= 0 && r.right <= innerWidth+1 &&
            r.top >= 0 && r.bottom <= innerHeight+1 && [r.top+6, r.y+r.height/2, r.bottom-6].every(
                y => b.contains(document.elementFromPoint(r.x+r.width/2,y)));
    }"""), (control, control.bounding_box())


def snapshot(page, out, label, width, height):
    page.set_viewport_size(dict(width=width, height=height))
    page.wait_for_timeout(350)
    page.screenshot(path=out / f"{label}-{width}.png")
    card = page.locator("#advisor")
    if card.is_visible():
        collisions = card.evaluate("""card => {
            const r = card.getBoundingClientRect();
            const panels = "#game-hud, .hud-playback, [data-hud=game], #mail-dock, #letter, #minimap";
            return [...document.querySelectorAll(panels)].filter(e => {
                const b = e.getBoundingClientRect();
                return b.width && b.height && r.right>b.left && b.right>r.left &&
                    r.bottom>b.top && b.bottom>r.top;
            }).map(el => el.id || el.className);
        }""")
        assert not collisions, (width, height, collisions)
        assert card.evaluate("c => c.scrollWidth<=c.clientWidth+1 && c.scrollHeight<=c.clientHeight+1")
        for button in card.locator("[data-advisor]:visible").all():
            reachable(button)


def advisor_action(page, action):
    button = page.locator(f"[data-advisor={action}]")
    if not button.is_visible():
        page.locator("[data-advisor=show]").tap()
    reachable(button)
    button.tap()


def advance(page, seconds):
    # Only skip wall time. Rendering, simulation, input and audio retain
    # their own real clocks. Wait for a real frame after each change.
    page.evaluate("s => window.elapsed += s * 1000", seconds)
    page.wait_for_timeout(500)


def wait_for_tip(page):
    q = page.locator
    assert q("#advisor").is_hidden()
    advance(page, 55)
    assert q("#advisor").is_hidden(), "Too early"
    advance(page, 24)
    for _ in range(5):
        if q("#advisor").is_visible():
            return
        advance(page, 7)
    q("#advisor").wait_for(timeout=5000)


def hints(page):
    return [hint.split(",") for hint in page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','AdvisorHints')")]


def idle_settlement(page):
    q = page.locator
    found_castle(page)
    q("[data-hud=fast]").tap()
    page.wait_for_function("() => DotNet.invokeMethod('Wimpeltal.Web','AdvisorHints').length", timeout=35000)
    q("[data-hud=play]").tap()
    q("[data-hud=play][aria-pressed=true]").wait_for()


def spoke(page, key):
    page.wait_for_function("k => voices.some(v=>v.file===k && v.duration>.5)", arg=key, timeout=16000)
    assert page.evaluate("k => voices.filter(v=>v.file===k).length", key) == 1, page.evaluate("voices")


def cursor_advice(page):
    """The real build cursor follows a visible site once, without a camera jump."""
    def call(method, *args):
        return page.evaluate("([m,...a])=>DotNet.invokeMethod('Wimpeltal.Web',m,...a)", [method, *args])

    key, pos, _, zone, subject, end, *_ = hints(page)[0]
    pos = int(pos)
    args = [int(zone), int(subject), int(end)]
    assert call("ShowCameraView", pos, 40, 40)
    # Move the cursor away by three tiles. Check it through the same hit
    # test as a held finger, independently of any marker in the DOM.
    assert call("CursorDrag", 480, 320, True) == pos
    other = call("CursorDrag", 576, 320, False)
    assert other >= 0 and other != pos
    assert not call("PointAdvice", key, other, *args)
    assert call("CursorDrag", 576, 320, True) == other
    # At phone width the site is still in the virtual 960px canvas but
    # outside the visible crop. A valid tip must leave the cursor alone.
    assert call("TouchPan", 250, 0)
    away = call("CameraView")
    assert call("PointAdvice", key, pos, *args)
    assert call("CameraView") == away
    ring = page.locator("#minimap i.advice")
    assert ring.count() == 1
    assert ring.evaluate("e=>[e.style.left,e.style.top].every(p=>parseFloat(p)>=0 && parseFloat(p)<100)")
    call("ClearAdvice")
    assert ring.count() == 0
    assert call("TouchPan", -250, 0)
    assert call("CursorDrag", 576, 320, True) == other
    assert call("TouchPan", -64, 0)
    before = call("CameraView")
    assert before[0] != pos
    # Keep a real mouse drag active across both checks for the first tip.
    # The cursor is 32 logical pixels right of centre after the pan.
    x, y = page.evaluate("[innerWidth/2+32*innerHeight/640, innerHeight/2]")
    page.mouse.move(x, y)
    page.mouse.down()
    try:
        page.mouse.move(x + 12, y)
        page.mouse.move(x, y)
        advance(page, 85)
        advance(page, 7)
        assert page.locator("#advisor").is_hidden()
        assert call("CursorDrag", 512, 320, True) == other
    finally:
        page.mouse.up()
    for _ in range(5):
        if page.locator("#advisor").is_visible():
            break
        advance(page, 7)
    page.locator("#advisor").wait_for(timeout=5000)
    assert page.locator("#advisor").get_attribute("data-key") == key
    assert call("CameraView") == before
    assert call("CursorDrag", 416, 320, True) == pos
    assert page.locator("#game-menus").is_hidden()


def downloads(page):
    return page.evaluate(r"""performance.getEntriesByType("resource").map(r=>new URL(r.name).pathname)
        .filter(p=>/\/(advisor\.webp|advisor-[a-z]{2}\.json|advisor-panel\.js|audio\/advisor\/)/.test(p))""")


def no_download(page, settings_opened=False):
    assets = downloads(page)
    if settings_opened:
        # Only the portrait beside the checkbox is needed while advice is off.
        assert any(path.endswith("/advisor.webp") for path in assets)
        assets = [path for path in assets if not path.endswith("/advisor.webp")]
    assert not assets, assets
    assert not page.evaluate("voices")


def languages(page, out):
    q = page.locator
    q("[data-menu=options]").tap()
    # This can be the first action after a reload, while the world is built.
    q("#game-language").wait_for(timeout=90000)
    for lang in ("en", "fr", "it", "es", "pt", "nl", "pl", "zh", "ar", "hi", "sv", "tr", "de"):
        q("#game-language").tap()
        q(f"#language-list [value={lang}]").tap()
        q(f"html[lang={lang}]").wait_for()
        assert q("html").get_attribute("dir") == ("rtl" if lang == "ar" else "ltr")
        if lang in ("sv", "tr"):
            assert q("#advisor-enabled").is_hidden()
        else:
            box = q("#advisor-enabled")
            box.wait_for()
            assert box.evaluate("b=>b.previousElementSibling.matches('img[src=\"advisor.webp\"]')")
            label = box.evaluate("input=>input.labels[0].textContent")
            assert label and (label == "Berater") == (lang == "de"), (lang, label)
            assert not box.is_checked()
            assert box.evaluate("""input => {
                const row = input.labels[0], text = row.querySelector("span");
                const parent = row.getBoundingClientRect(), r = text.getBoundingClientRect();
                return document.documentElement.dir === "rtl" ? parent.right-r.right < 10 : r.left-parent.left < 10;
            }"""), lang
            box.scroll_into_view_if_needed()
            reachable(box)
            page.screenshot(path=out / f"settings-{lang}.png")
    q(".game-options .hub-close").tap()


def campaign(page, out):
    q = page.locator
    no_download(page)
    for level in (1, 9, 8):
        mission(page, level)
        settings(page, True, out=out if level == 1 else None)
        assert page.evaluate("localStorage.getItem('wimpeltal.settings.advisor')") is None
        if level != 8:
            quit_game(page)
    idle_settlement(page)
    cursor_advice(page)
    snapshot(page, out, "advisor", 390, 844)
    key = q("#advisor").get_attribute("data-key")
    spoke(page, key)
    # A bundled panel would load even for players who opted out. It must
    # first appear as an independent request with the first useful hint.
    assets = downloads(page)
    for path in ("advisor-panel.js", "advisor.webp", "advisor-de.json", f"audio/advisor/de/{key}.mp3"):
        assert sum(asset.endswith("/" + path) for asset in assets) == 1, (path, assets)
    assert q("[data-advisor=off]").count() == 0 and q("[data-advisor=close]").is_visible()
    advisor_action(page, "show")
    snapshot(page, out, "controls", 320, 568)
    assert q("[data-advisor=off]").count() == 0
    advisor_action(page, "close")
    assert page.evaluate("localStorage.getItem('wimpeltal.settings.advisor')") is None
    settings(page, True, enable=False)
    assert q("#minimap i.advice").count() == 0
    page.wait_for_function("voices.every(v => v.ended)")
    quit_game(page)
    harness.reload(page)
    q("#front-menu").wait_for(timeout=90000)
    languages(page, out)
    mission(page, 1)
    idle_settlement(page)
    advance(page, 100)
    advance(page, 8)
    no_download(page, settings_opened=True)
    assert q("#advisor").is_hidden()
    settings(page, False, enable=True)
    # Move the camera away before the hint arrives. Only a tap may bring
    # us back, and it must be to a placement suggested by the real engine.
    page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','TouchPan',460,280)")
    camera = "DotNet.invokeMethod('Wimpeltal.Web','CameraView')[0]"
    away = page.evaluate(camera)
    wait_for_tip(page)
    key = q("#advisor").get_attribute("data-key")
    point = next(int(h[1]) for h in hints(page) if h[0] == key)
    assert page.evaluate(camera) == away != point
    spoke(page, key)
    for w,h in ((320,568), (568,320), (768,1024), (1280,800)):
        snapshot(page, out, "advisor", w, h)
    q("[data-advisor=show] b").tap()
    q("#advisor-arrow").wait_for()
    assert q("#minimap i.advice").count() == 1
    # On a staggered row the camera centre can round to the next column.
    page.wait_for_function("pos => Math.abs(" + camera + " - pos) <= 1", arg=point)
    snapshot(page, out, "target", 1280, 800)
    page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','TouchPan',760,460)")
    q("#advisor-arrow.edge").tap()
    page.wait_for_function("pos => Math.abs(" + camera + " - pos) <= 1", arg=point)
    advisor_action(page, "close")
    assert q("#advisor").is_hidden()
    advance(page, 6)
    assert q("#advisor-arrow").is_visible()
    advance(page, 3)
    q("#advisor-arrow").wait_for(state="hidden")
    advance(page, 30)
    assert q("#advisor").is_hidden()
    quit_game(page)
    assert q("#advisor-arrow").is_hidden()


def watch(page, out):
    q = page.locator
    page.set_viewport_size(dict(width=390, height=844))
    q("[data-menu=load]").tap()
    q('[data-hub=load] button[data-slot="Wache"]').tap()
    q("#game-hud[data-castle=true]").wait_for()
    wait_for_tip(page)
    assert q("#advisor").get_attribute("data-key") == "rotate", hints(page)
    zone = next(int(h[3]) for h in hints(page) if h[0] == "rotate")
    spoke(page, "rotate")
    snapshot(page, out, "rotation", 390, 844)
    # Reading a different panel does not spend the remaining tip time.
    def detour():
        q("[data-hud=stats]").tap()
        hub = q("[data-hub=statistics]:visible")
        hub.wait_for()
        q("#advisor").wait_for(state="hidden")
        advance(page, 60)
        hub.locator(".hub-close").tap()
        q("#advisor[data-key=rotate]").wait_for()
        q("#advisor-arrow").wait_for()
        assert page.evaluate("voices.filter(v=>v.file==='rotate').length") == 1
    detour()
    q("[data-advisor=show]").tap()
    military = q("[data-hud=military].lesson-target")
    reachable(military)
    spoke(page, "military")
    snapshot(page, out, "military", 390, 844)
    detour()
    military.tap()
    guard = q("[data-hub=knights] [data-page=guard].lesson-target")
    reachable(guard)
    spoke(page, "guard")
    snapshot(page, out, "guard", 390, 844)
    guard.tap()
    swap = q(".knight-swap button.lesson-target")
    swap.wait_for()
    assert swap.evaluate("b=>[...b.parentNode.children].indexOf(b)") == 2 - zone
    spoke(page, ["swapInland","swapBorder","swapFront"][zone])
    for w,h in ((320,568), (568,320), (768,1024), (1280,800), (390,844)):
        snapshot(page, out, "swap", w, h)
        reachable(swap)
    assert not q(".knight-swap button:disabled").count()
    assert not page.evaluate("voices.some(v=>v.file==='wachtausch')")
    swap.tap()
    disabled = q(".knight-swap button:disabled")
    disabled.wait_for()
    assert disabled.evaluate("b=>[...b.parentNode.children].indexOf(b)") == 2 - zone
    q(".lesson-target").wait_for(state="hidden")
    note = q(".jost-note")
    note.wait_for()
    reachable(note.locator("button"))
    page.screenshot(path=out / "stagger.png")
    page.wait_for_function("voices.some(v=>v.file==='wachtausch' && v.ended)", timeout=10000)
    drums = page.evaluate("voices.filter(v=>v.file==='wachtausch')")
    assert len(drums) == 1 and drums[0]["peak"] > .001 and drums[0]["duration"] > .1, drums
    assert drums[0]["elapsed"] >= drums[0]["duration"]-.1, drums
    spoke(page, "stagger")
    page.wait_for_function("voices.some(v=>v.file==='stagger' && v.ended)", timeout=16000)
    assert page.evaluate("voices.some(v=>v.file==='stagger' && v.elapsed>=v.duration-.1)")
    # The music steps back to half of its set level (40) and returns afterwards.
    score = page.evaluate("voices.find(v=>v.file==='stagger').score")
    assert abs(score - .2) < .01, score
    page.wait_for_function("voices.some(v=>!v.ended) || Math.abs(scoreGain.value - .4) < .01", timeout=4000)
    q("[data-hub=knights] .hub-close").tap()
    assert q("#advisor-arrow").is_hidden()
    assert not any(h[0] == "rotate" and int(h[3]) == zone for h in hints(page))
    if q("#advisor").is_visible():
        advisor_action(page, "close")
    # A quiet moment well beyond the first six minutes. No distracting jump
    # to the map for a personal memory, and no new speech after closing.
    advance(page, 330)
    if q("#advisor").is_hidden():
        advance(page, 7)
    q("#advisor[data-key=story1]").wait_for()
    spoke(page, "story1")
    page.screenshot(path=out / "story.png")
    advisor_action(page, "close")
    advance(page, 75)
    assert q("#advisor").is_hidden()
    assert page.evaluate("voices.every(v => v.ended)")
    print(out.name, "spoken", page.evaluate("voices"), flush=True)


def moving_carrier(page, out):
    q = page.locator
    quit_game(page)
    q("[data-menu=options]").tap()
    effects = q(".audio-channel:has(#game-volume) input[type=checkbox]")
    assert effects.is_checked()
    effects.tap()
    assert not effects.is_checked()
    q(".game-options .hub-close").tap()
    assets = downloads(page)
    page.set_viewport_size(dict(width=768, height=1024))
    q("[data-menu=load]").tap()
    q('[data-hub=load] button[data-slot="Traeger"]').tap()
    q("#game-hud[data-castle=true]").wait_for()
    advance(page, 80)
    advance(page, 7)
    q("#advisor[data-key=promote]").wait_for()
    q("[data-advisor=show]").tap()
    arrow = q("#advisor-arrow")
    arrow.wait_for()
    # A worker traversing this straight road passes through intermediate
    # positions. The marker must move with the figure, not jump by whole tiles.
    page.evaluate("""() => {
        const arrow = document.getElementById("advisor-arrow");
        window.trail = [];
        function sample() {
            const r = arrow.getBoundingClientRect();
            if (r.width) trail.push(Math.round(r.x+r.width/2));
            if (!window.endTrail) requestAnimationFrame(sample);
        }
        sample();
    }""")
    for frame in range(7):
        page.screenshot(path=out / f"carrier-{frame}.png")
        page.wait_for_timeout(150)
    trail = page.evaluate("() => {window.endTrail=true;return trail}")
    assert len(set(trail)) >= 8 and max(trail)-min(trail) > 20, trail
    assert downloads(page) == assets, "Muted advice requested additional assets"
    # At this zoom the carrier's body is 23 CSS pixels below the marker.
    x, y = arrow.evaluate("a=>{const r=a.getBoundingClientRect();return [r.x+r.width/2,r.bottom+23]}")
    page.touchscreen.tap(x, y)
    q("[data-action=PromoteCarrier]:enabled").wait_for()
    page.screenshot(path=out / "promotion.png")
    print(out.name, "moving carrier", len(set(trail)), "distinct arrow positions", flush=True)


def check(browser, url, name, save, out):
    out.mkdir(exist_ok=True, parents=True)
    page = browser.new_page(viewport=dict(width=390, height=844), locale="de-CH", has_touch=True)
    page.set_default_timeout(12000)
    guard = harness.Guard(page)
    try:
        prepare(page, url, save)
        campaign(page, out)
        guard.check(name + " campaign")
        watch(page, out)
        guard.check(name + " rotation")
        if save.is_dir() or os.environ.get("WIMPELTAL_ADVISOR_CARRIER"):
            moving_carrier(page, out)
            guard.check(name + " moving carrier")
    except Exception:
        page.screenshot(path=out / "failure.png")
        print(name, guard.problems(), page.evaluate("voices"), flush=True)
        raise
    finally:
        page.close()


if __name__ == "__main__":
    save = Path(sys.argv[2])
    assert save.is_dir() or save.is_file(), save
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                check(browser, url, name, save, Path(sys.argv[3]) / name)
