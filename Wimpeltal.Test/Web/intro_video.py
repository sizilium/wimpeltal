"""Play the opening films from a published package, using disposable profiles.

    py -E -X utf8 intro_video.py <package or URL> <screenshots> [chrome firefox]
"""
import sys
import tempfile
from pathlib import Path
from urllib.parse import urlsplit
from urllib.request import Request, urlopen

from playwright.sync_api import sync_playwright
import harness


def media_range(url):
    with urlopen(Request(url, headers={"Range": "bytes=4-11"}), timeout=15) as result:
        assert result.status == 206 and result.headers["Content-Type"] == "video/mp4", url
        assert result.headers["Content-Range"].startswith("bytes 4-11/"), url
        data = result.read()
        assert len(data) == 8 and data.startswith(b"ftyp"), (url, data)


def playing(page, *, muted=False):
    page.wait_for_function("""() => {
        const video = document.getElementById("intro-video");
        return video && !video.paused && video.currentTime > .15 &&
            getComputedStyle(video).opacity === '1' && video.videoWidth > 0;
    }""", timeout=15000)
    assert page.locator(".loading-mill").is_hidden()
    assert page.locator("#front-menu").is_hidden()
    assert page.locator("#intro-video").evaluate("v=>v.hasAttribute('playsinline')")
    assert page.locator("#intro-video").evaluate("v=>v.muted") == muted
    assert page.locator("#intro-sound").get_attribute("aria-pressed") == str(not muted).lower()
    for selector in ("#intro-skip", "#intro-sound"):
        assert page.locator(selector).evaluate("""b => {
            const r = b.getBoundingClientRect();
            return r.width >= 44 && r.height >= 44 && r.left >= 0 && r.top >= 0 &&
                r.bottom <= innerHeight+1 && r.right <= innerWidth+1 &&
                b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2));
        }"""), selector


def finished(page, screenshot=None):
    page.locator("#intro").wait_for(state="hidden", timeout=3000)
    assert page.locator("#intro-video").evaluate("v=>v.paused && !v.hasAttribute('src')")
    assert not page.locator(".intro-valley").count()
    if screenshot:
        page.screenshot(path=screenshot)
    page.locator("#front-menu").wait_for(timeout=90000)


def preference(page, enabled, out):
    page.locator("[data-menu=options]").tap()
    box = page.locator("#intro-enabled")
    box.wait_for(timeout=90000)
    assert box.is_checked() == enabled
    other = page.locator("#advisor-enabled")
    first, second = box.bounding_box(), other.bounding_box()
    assert abs(first["x"] - second["x"]) < 2 and second["y"] - first["y"] >= 43
    before = other.is_checked()
    box.tap()
    assert box.is_checked() != enabled
    assert page.locator("#advisor-enabled").is_checked() == before
    if not enabled:
        page.locator("#game-graphics").select_option("low")
    page.screenshot(path=out / ("settings-off.png" if enabled else "settings-on.png"))
    page.locator(".game-options .hub-close").tap()


def toggle_and_reload(page, out, requested):
    preference(page, True, out)
    requested.clear()
    harness.reload(page)
    page.locator(".loading-mill").wait_for()
    assert page.locator("#intro").is_hidden()
    page.screenshot(path=out / "mill.png")
    page.locator("#front-menu").wait_for(timeout=90000)
    assert not requested, requested
    assert page.evaluate("""performance.getEntriesByName('wimpeltal-menu')[0].startTime -
        performance.getEntriesByName('wimpeltal-intro')[0].startTime >= 5990""")
    preference(page, False, out)
    harness.reload(page)
    playing(page, muted=True)
    assert page.evaluate("attempts") == [False, True]
    page.keyboard.press("Space")
    playing(page)
    assert page.locator("#intro-video").evaluate("v=>new URL(v.currentSrc).pathname.endsWith('/intro/portrait-low.mp4')")
    page.keyboard.press("Escape")
    finished(page)


def fallback(browser, url):
    page = browser.new_page(locale="de-CH")
    guard = harness.Guard(page)
    try:
        page.route("**/intro/*.mp4*", lambda route: route.fulfill(content_type="video/mp4", body="damaged"))
        with page.expect_request("**/intro/*.mp4*"):
            page.goto(url + "?lang=de", wait_until="domcontentloaded")
        page.locator(".loading-mill").wait_for(timeout=5000)
        finished(page)
        assert page.evaluate("!performance.getEntriesByName('wimpeltal-film').length")
        guard.check("invalid video")
    finally:
        page.close()


def exercise(page, url, out, shape, quality):
    name = shape + "-" + quality
    path = "intro/" + name + ".mp4"
    media_range(url + path)
    requested = []

    def observe(request):
        src = urlsplit(request.url).path
        if "/intro/" in src or src.endswith("/intro.js"):
            requested.append(src)
    page.on("request", observe)
    save_data = "true" if name == "portrait-low" else "false"
    memory = 2 if name == "landscape-low" else 8
    page.add_init_script("""(() => {
        performance.setResourceTimingBufferSize(4000);
        window.filmEnded = false;
        document.addEventListener("ended", e => {
            if (e.target.id === "intro-video") window.filmEnded = true;
        }, true);
        Object.defineProperty(navigator,"deviceMemory",{value:%d});
        Object.defineProperty(navigator,"hardwareConcurrency",{value:8});
        Object.defineProperty(navigator,"connection",{value:{effectiveType:"4g",saveData:%s}});
    })()""" % (memory, save_data))
    blocked = name == "portrait-high"
    if blocked:
        page.add_init_script("""(() => {
            const play = HTMLMediaElement.prototype.play;
            localStorage.setItem("wimpeltal.introSound", "off");
            window.attempts = [];
            HTMLMediaElement.prototype.play = function () {
                if (this.id === "intro-video") {
                    attempts.push(this.muted);
                    if (attempts.length === 1 && !this.muted)
                        return Promise.reject(new DOMException("Autoplay", "NotAllowedError"));
                }
                return play.call(this);
            };
        })()""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    if blocked:
        playing(page, muted=True)
        assert page.evaluate("attempts") == [False, True]
        before = q("#intro-video").evaluate("v=>v.currentTime")
        page.touchscreen.tap(160, 280)
        assert q("#intro-video").evaluate("v=>v.currentTime") >= before
    playing(page)
    assert not q("#intro-play").count()
    video = q("#intro-video")
    src, width, height, duration = video.evaluate("v=>[v.currentSrc,v.videoWidth,v.videoHeight,v.duration]")
    assert urlsplit(src).path.endswith("/" + path), src
    assert (width > height) == (shape == "landscape") and width != height, (width, height)
    assert 19.9 <= duration <= 30.5, (src, duration)
    assert all(asset.endswith(("/" + path, "/intro.js")) for asset in requested), requested
    allowed = ["/" + path, "/intro.js"]
    if shape == "portrait":
        assert .87 <= width / height <= .91
        assert video.evaluate("v=>getComputedStyle(v).objectFit==='contain' && getComputedStyle(v).backgroundColor==='rgb(0, 0, 0)'")
        bottom = (page.viewport_size['height'] + page.viewport_size['width'] * height / width) / 2
        assert all(q(selector).bounding_box()['y'] >= bottom for selector in ('#intro-sound', '#intro-skip'))
    page.screenshot(path=out / (name + ".png"))
    if name == "landscape-high":
        # The real runtime must be loading before the film ends. Wait for
        # actual playback to finish, without seeking or changing its rate.
        page.wait_for_function("""performance.getEntriesByType('resource').some(r =>
            r.name.includes('/_framework/') && r.name.includes('.wasm'))""", timeout=20000)
        assert not page.evaluate("filmEnded") and q("#intro").is_visible()
        # Leave time for the last screenshot while the runtime finishes
        # loading. The ended event below independently checks the full film.
        for moment in (5, 11, 17, duration - 5):
            page.wait_for_function("t=>document.getElementById('intro-video').currentTime >= t", arg=moment)
            assert q("#front-menu").is_hidden()
            page.screenshot(path=out / f"film-{moment:.0f}.png")
        page.locator(".intro-valley").wait_for(timeout=10000)
        assert video.evaluate("v=>v.getAnimations().some(a=>a.effect.getKeyframes().some(k=>k.transform))")
        page.wait_for_function("() => {const a = +getComputedStyle(document.getElementById('intro')).opacity; return a > .15 && a < .85}")
        assert q("#front-menu").is_visible()
        page.screenshot(path=out / "dissolve.png")
        page.wait_for_function("filmEnded", timeout=20000)
    elif name == "portrait-high":
        assert page.evaluate("attempts") == [False, True]
        q("#intro-sound").tap()
        assert video.evaluate("v=>v.muted && !v.paused")
        q("#intro-sound").tap()
        assert video.evaluate("v=>!v.muted && !v.paused")
        assert q("#intro-sound").get_attribute("aria-pressed") == "true"
        q("#intro-sound").tap()
        assert video.evaluate("v=>v.muted && !v.paused")
        assert page.evaluate("localStorage.getItem('wimpeltal.introSound')") == "off"
        q("#intro-skip").tap()
    elif name == "landscape-low":
        page.keyboard.press("Escape")
    else:
        allowed.append("/intro/landscape-low.mp4")
        q("#intro-sound").tap()
        video.evaluate("v=>v.currentTime=9")
        page.wait_for_function("()=>document.getElementById('intro-video').currentTime>9.2")
        for w, h, target in [(844,390,'landscape'),(390,844,'portrait')]:
            before = video.evaluate("v=>v.currentTime")
            page.set_viewport_size(dict(width=w, height=h))
            page.wait_for_function("""shape=>{
                const v=document.getElementById('intro-video');
                return v.currentSrc.includes('/intro/'+shape+'-low.mp4') && v.readyState>=2 &&
                    !v.seeking && !v.paused && !document.querySelector('#intro > canvas')
            }""", arg=target, timeout=8000)
            assert before-.05 <= video.evaluate("v=>v.currentTime") < before+2
            playing(page, muted=True)
            page.screenshot(path=out / ("turned-"+target+".png"))
        q("#intro-skip").tap()
    finished(page, out / f"{name}-after.png")
    assert all(asset.endswith(tuple(allowed)) for asset in requested), requested
    if name == "portrait-high":
        toggle_and_reload(page, out, requested)
    print(name, width, height, round(duration, 2), "s", flush=True)
    return width * height, duration


def phone_turn(browser, url, out):
    media_range(url + "intro/landscape-phone.mp4")
    page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale="de-CH",
                            user_agent="Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15")
    guard = harness.Guard(page)
    pending = []
    requests = []
    page.on("request", lambda r: requests.append(urlsplit(r.url).path) if "/intro/" in r.url else None)
    page.route("**/intro/landscape-phone.mp4*", lambda r: pending.append(r))
    page.add_init_script("""localStorage.setItem('wimpeltal.graphics','high');
        Object.defineProperty(navigator,'connection',{value:{effectiveType:'4g',saveData:false}})""")
    try:
        page.goto(url + "?lang=de", wait_until="domcontentloaded")
        playing(page)
        assert requests and all(p.endswith("/portrait-high.mp4") for p in requests), requests
        video = page.locator("#intro-video")
        video.evaluate("v=>v.currentTime=14")
        page.wait_for_function("()=>document.querySelector('#intro-video').currentTime>14.2")
        before = video.evaluate("v=>v.currentTime")
        with page.expect_request("**/intro/landscape-phone.mp4*"):
            page.set_viewport_size(dict(width=844, height=390))
        busy = page.locator('#intro[aria-busy=true]')
        busy.wait_for(timeout=2000)
        page.wait_for_timeout(350)
        assert busy.evaluate("""el=>el.querySelector('canvas') && getComputedStyle(el,'::after').width==='32px'""")
        page.screenshot(path=out / "phone-loading.png")
        page.unroute("**/intro/landscape-phone.mp4*")
        for request in pending:
            request.continue_()
        busy.wait_for(state="detached", timeout=5000)
        playing(page)
        assert video.evaluate("v=>v.videoWidth===1280 && v.videoHeight===720")
        assert before-.05 <= video.evaluate("v=>v.currentTime") < before+2
        assert not page.locator("#intro > canvas").count()
        page.screenshot(path=out / "phone-ready.png")
        page.locator("#intro-skip").tap()
        finished(page)
        guard.check("phone turn")
        print("phone turn: 720p, loading ring, position and sound OK", flush=True)
    finally:
        page.close()


def sign_out(browser, package):
    # No real profiles or remote sync service.
    with tempfile.TemporaryDirectory() as tmp, harness.serve(package, sync_db=Path(tmp)/"db") as url:
        page = browser.new_page(locale="de-CH", has_touch=True)
        guard = harness.Guard(page)
        q = page.locator
        try:
            page.goto(url, wait_until="domcontentloaded")
            playing(page)
            q("#intro-skip").tap()
            finished(page)
            q("[data-menu=profile]").tap()
            q("[data-sync=create]").tap()
            q(".save-sync code").wait_for()
            q(".save-sync details summary").tap()
            q("[data-sync=disconnect]").tap()
            page.evaluate("localStorage.setItem('wimpeltal.intro','on')")
            requests = []
            page.on("request", lambda r: requests.append(r.url) if "/intro/" in r.url or "/intro.js" in r.url else None)
            with page.expect_navigation(wait_until="domcontentloaded"):
                q("[data-sync=confirm]").tap()
            q("#front-menu").wait_for(timeout=90000)
            assert not requests and q("#intro").is_hidden(), requests
            assert page.evaluate("localStorage.getItem('wimpeltal.intro')") == "on"
            harness.reload(page)
            playing(page)
            guard.check("sign out")
            print("sign out skips only one film", flush=True)
        finally:
            page.close()


def check(browser, url, out):
    out.mkdir(parents=True, exist_ok=True)
    for shape, size in (("landscape", (1280, 720)), ("portrait", (320, 568))):
        sizes = {}
        for quality in ("high", "low"):
            page = browser.new_page(viewport=dict(width=size[0], height=size[1]), locale="de-CH",
                                    has_touch=True, reduced_motion="no-preference")
            guard = harness.Guard(page)
            try:
                sizes[quality] = exercise(page, url, out, shape, quality)
                guard.check(shape + "-" + quality)
            except Exception:
                page.screenshot(path=out / "failure.png")
                print(guard.problems(), flush=True)
                raise
            finally:
                page.close()
        assert sizes["high"][0] > sizes["low"][0], sizes
        assert abs(sizes["high"][1] - sizes["low"][1]) < .3, sizes
    phone_turn(browser, url, out)
    fallback(browser, url)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], default=("chrome",)):
            _, options = harness.launch_options(name)
            if name == "chrome":
                options["args"].append("--autoplay-policy=no-user-gesture-required")
            elif name == "firefox":
                options["firefox_user_prefs"]["media.autoplay.default"] = 0
            with harness.browser(pw, name, intro=True, **options) as browser:
                check(browser, url, Path(sys.argv[2]) / name)
                if not sys.argv[1].startswith(("http://", "https://")):
                    sign_out(browser, Path(sys.argv[1]))
