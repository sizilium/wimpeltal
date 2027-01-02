"""Exercise the web build in isolated Chrome and Firefox profiles.

Run with Python and Playwright. Arguments are the URL (or published directory),
a screenshot folder, and optionally chrome or firefox. Set WIMPELTAL_TEST_LANGUAGE
to override the language for both browsers. No connection to existing profiles.
Set WIMPELTAL_TEST_STORAGE=1 to simulate IndexedDB failures and retry in fullscreen.
"""

import os
import sys
import tempfile
from contextlib import ExitStack
from pathlib import Path
from xml.etree import ElementTree

from playwright.sync_api import sync_playwright
from mail_hud import check_mail
import harness

url, work = sys.argv[1], Path(sys.argv[2])
work.mkdir(parents=True, exist_ok=True)
props = ElementTree.parse(Path(__file__).resolve().parents[2] / "Directory.Build.props")
version = ".".join(
    props.findtext(".//WimpeltalVersion" + part) for part in ("Major", "Minor", "Patch")
)
wanted = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"),
                          reason="desktop smoke needs fullscreen, downloads and persistent profiles; not wired for WebKit")
if not url.startswith(("http://", "https://")):
    import threading
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
    from serve_web import preview

    served = preview(url)
    threading.Thread(target=served.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{served.server_port}/"
with sync_playwright() as p:
    engines = {name: harness.engine(p, name) for name in wanted}
    watches = []

    def check_watches(label):
        # Unexpected console errors and crash reports, across browser restarts.
        for watch in watches:
            watch.check(label)

    def test_browser(name):
        engine, opts = engines[name]
        with tempfile.TemporaryDirectory(prefix="wimpeltal-browser-") as profile, ExitStack() as stack:
            def start():
                context = engine.launch_persistent_context(
                    profile, viewport={"width": 960, "height": 760},
                    accept_downloads=True, **opts
                )
                stack.callback(context.close)
                harness.use_mill(context)
                watches.append(harness.Guard(context))
                page = context.new_page()
                page.bring_to_front()
                return page
            page = start()
            errors, missing = [], []
            page.on("pageerror", lambda e: errors.append(str(e)))
            page.on(
                "response", lambda r: missing.append(r.url) if r.status >= 400 else None
            )
            lang = os.getenv(
                "WIMPELTAL_TEST_LANGUAGE", "de" if name == "chrome" else "en"
            )
            assert lang in {"de", "en", "it", "fr", "es", "nl"}
            page.add_init_script(f"localStorage.setItem('wimpeltal.language','{lang}')")
            test_storage = os.getenv("WIMPELTAL_TEST_STORAGE") == "1"
            if test_storage:
                page.add_init_script("""const openDB = IDBFactory.prototype.open;
                    IDBFactory.prototype.open = function(...args) {
                        if (args[0] === "wimpeltal") {
                            IDBFactory.prototype.open = openDB;
                            throw new DOMException("test", "SecurityError");
                        }
                        return openDB.apply(this, args);
                    };""")
            # Keep a reference to the real, detached music element. Playback
            # and decoding still run through each browser's media pipeline.
            page.add_init_script("""
                window.Audio = class extends Audio {
                    constructor(...args) {
                        super(...args);
                        window.testMusic ??= this; // The second element is the band of the inn.
                    }
                };
            """)
            # Record actual WebGL uploads, including generated masks, worker
            # poses and animation atlases which have no equivalent file on disk.
            page.add_init_script("""
                window.atlasSizes = [];
                const api = WebGL2RenderingContext.prototype;
                const upload = api.texImage2D, strip = api.texSubImage2D;
                api.texImage2D = function(...args) {
                    if (args.length === 9 && (args[8] === null || args[8] instanceof Uint8Array)) {
                        const w = args[3], h = args[4];
                        window.atlasSizes.push([w,h,args[8]?.length ?? 0,this.getParameter(this.MAX_TEXTURE_SIZE)]);
                        if (args[8]?.length > 4*1024*1024) throw Error("Unbounded atlas upload");
                    }
                    return upload.apply(this,args);
                };
                api.texSubImage2D = function(...args) {
                    const atlas = window.atlasSizes[window.atlasSizes.length - 1];
                    const [,,x,y,w,h,,,pixels] = args;
                    if (x !== 0 || w !== atlas[0] || y*w*4 !== atlas[2] ||
                        pixels.length !== w*h*4 || pixels.length > 4*1024*1024)
                        throw Error("Invalid atlas strip " + [x,y,w,h,pixels.length]);
                    atlas[2] += pixels.length;
                    return strip.apply(this,args);
                };
            """)
            # Opt-in diagnostics on, so any crash report would be caught by the guard.
            page.goto(harness.diagnose(url), wait_until="domcontentloaded")
            if test_storage:
                page.locator("#retry-saves").wait_for()
                assert page.locator(".loading-mill").is_hidden()
                page.locator("#retry-saves").click()
            canvas = page.locator("#game")
            menu = page.locator("#front-menu")
            menu.wait_for(state="visible", timeout=60000)
            assert page.locator("#setup").is_hidden()
            assert page.locator("#title").evaluate("""el => {
                const r = el.getBoundingClientRect();
                return r.width >= 320 && r.left > innerWidth / 2 - 32 && r.top > 0;
            }""")
            assert page.locator("[data-menu=profile]").evaluate("""b => {
                const r = b.getBoundingClientRect();
                return r.width >= 68 && r.top >= 18 && innerWidth-r.right >= 18;
            }""")
            assert page.locator("#version").inner_text() == f"Wimpeltal v{version} (sizilium)"
            assert page.title() == "Wimpeltal - back to the roots"
            assert page.locator("#title").text_content() == page.title()
            assert page.locator("#version").evaluate("""el => {
                const r = el.getBoundingClientRect();
                return r.right <= innerWidth && r.right >= innerWidth - 24 &&
                       r.bottom <= innerHeight && r.bottom >= innerHeight - 36;
            }""")
            license_link = page.locator('.game-credits a[href="./LICENSE.txt"]')
            privacy = page.locator("#privacy-link")
            assert privacy.evaluate("a => a.hash") == "#" + lang
            assert privacy.inner_text() == {"de":"Datenschutz","en":"Privacy","it":"Privacy","nl":"Privacy","fr":"Confidentialité","es":"Privacidad"}[lang]
            assert license_link.inner_text() == "Open Source · GPLv3"
            license_url = license_link.evaluate("a => a.href")
            assert "GNU GENERAL PUBLIC LICENSE" in page.request.get(license_url).text()
            page.keyboard.press("F11")
            page.wait_for_function("document.fullscreenElement?.id === 'stage'")
            license_link.click()
            panel = page.locator("#license-panel")
            panel.locator("pre").filter(has_text="GNU GENERAL PUBLIC LICENSE").wait_for()
            panel.locator(".menu-back").click()
            panel.wait_for(state="detached")
            assert page.evaluate("document.fullscreenElement?.id === 'stage'")
            assert page.locator("#front-menu").is_visible()
            page.keyboard.press("F11")
            page.wait_for_function("!document.fullscreenElement")
            assert page.locator("#title").evaluate("t => t.scrollWidth <= t.clientWidth + 1")
            page.wait_for_timeout(650)
            assert page.locator("#game-hint").is_hidden()
            assert page.locator("html").get_attribute("lang") == lang
            page.screenshot(path=work / f"{name}-menu.png")
            print(
                name, "main menu", menu.locator("button").all_inner_texts(), flush=True
            )

            def point(x, y):
                box = canvas.bounding_box()
                scale = min(box["width"] / 960, box["height"] / 640)
                return {
                    "x": x * scale + (box["width"] - 960 * scale) / 2,
                    "y": y * scale + (box["height"] - 640 * scale) / 2,
                }

            def landscape():
                return page.locator("#stage").evaluate("""stage => {
                    const r = stage.getBoundingClientRect(), s = getComputedStyle(stage);
                    return [r.x, r.y, r.width, r.height, s.backgroundImage, s.backgroundPosition, s.backgroundSize];
                }""")

            def choose(mode):
                before = landscape()
                menu.locator(f"[data-menu='{mode}']").click()
                # Early clicks on engine-backed dialogs wait for the renderer.
                # Keep the regular interaction timeout once it has started.
                if mode in ("options", "load", "tutorial"):
                    page.locator("#setup[hidden]").wait_for(state="attached", timeout=90000)
                menu.wait_for(state="hidden")
                page.wait_for_timeout(200)
                if mode in ("options", "load", "new", "missions"):
                    assert "menu-landscape" in before[4] and landscape() == before, mode
                    assert canvas.is_hidden() and page.locator("#mission-legend").is_hidden(), mode

            def check_report():
                report = page.locator("[data-hub=report]:visible")
                goals = report.locator(".realm-race")
                goals.wait_for()
                tabs = report.locator(".realm-tabs button")
                assert tabs.count() == 2 and tabs.first.get_attribute("aria-pressed") == "true"
                chart = report.locator(".report-chart")
                assert chart.is_hidden()
                tabs.last.click()
                chart.wait_for()
                assert goals.is_hidden() and tabs.last.get_attribute("aria-pressed") == "true"
                snap("report-history")
                assert not chart.locator("table").count()
                assert chart.locator(".report-metrics button").count() == 4
                assert chart.locator("svg path").count() == chart.locator(".report-teams button").count() >= 2
                assert chart.locator(".report-teams button").first.evaluate("""b=>{
                    const amount=b.querySelector("strong"), label=b.querySelector("span:not(.sr-only)");
                    const old=amount.textContent, box=b.closest(".game-menu");
                    const sizes=["9%","10%","100%"].map(v=>{
                        amount.textContent=v;
                        return [label.offsetWidth,b.offsetHeight,box.offsetHeight,amount.offsetWidth].join();
                    });
                    amount.textContent=old;
                    return new Set(sizes).size===1;
                }""")
                assert chart.locator("svg path").evaluate_all(
                    "paths => paths.every(path => /^M[0-9]/.test(path.getAttribute('d')))"
                )
                chart.locator(".report-metrics button").last.click()
                assert chart.locator(".report-metrics button").last.get_attribute("aria-pressed") == "true"
                chart.locator("input").press("Home")
                assert chart.locator("input").get_attribute("aria-valuetext") == chart.locator(".report-times span").first.inner_text()
                chart.locator("input").press("End")
                chart.locator(".report-metrics button").first.click()

            def launch():
                seen = page.evaluate("localStorage.getItem('wimpeltal.productionGuideSeen')")
                page.locator("#touch-start").click()
                guide = page.locator("#production-guide")
                if not seen:
                    guide.wait_for()
                    assert guide.locator(".chain-board svg > path").count() >= 20
                    guide.locator("[data-chain=CoalMine]").click()
                    assert guide.locator("[data-chain=GoldSmelter].quiet").count() == 0
                    assert guide.locator("[data-chain=Lumberjack].quiet").count() == 1
                    guide.locator("[data-chain=CoalMine]").click()
                    snap("production-guide")
                    guide.locator("footer > button").click()
                    assert page.evaluate("localStorage.getItem('wimpeltal.productionGuideSeen')") == "1"
                assert not guide.count()
                page.wait_for_function(
                    "!document.querySelector('#game').classList.contains('main-menu')",
                    timeout=12000,
                )

            page.set_default_timeout(10000)
            page.on("pageerror", lambda e: print("err", str(e)[:200]))

            def snap(label):
                page.wait_for_timeout(240)
                page.screenshot(path=work / f"{name}-{label}.png")

            def hud(key):
                return page.locator(f"[data-hud={key}]")

            def click(action):
                page.locator(
                    ".game-menu:not([hidden]) [data-action=" + action + "]:visible"
                ).click()

            def esc():
                page.keyboard.press("Escape")
                page.wait_for_timeout(200)

            choose("options")
            page.locator(".game-options:visible #game-volume").wait_for()
            # A host can reject fullscreen despite advertising support. The
            # fallback must be reversible and leave the open menu usable.
            screen = page.locator(".game-options:visible input[type=checkbox]").nth(2)
            page.evaluate("""() => {
                document.querySelector('#stage').requestFullscreen = () =>
                    Promise.reject(new TypeError('fullscreen disabled by host'));
            }""")
            screen.click()
            page.wait_for_function("document.documentElement.classList.contains('window-fit')")
            assert screen.is_checked() and page.evaluate("!document.fullscreenElement")
            page.keyboard.press("Escape")
            assert screen.is_visible() and not screen.is_checked()
            assert page.evaluate("!document.documentElement.classList.contains('window-fit')")
            page.evaluate("delete document.querySelector('#stage').requestFullscreen")
            levels = page.locator(".game-options:visible input[type=range]")
            assert levels.count() == 2
            music_level = page.locator(".game-options:visible #game-music-volume")
            effect_level = page.locator(".game-options:visible #game-volume")
            assert music_level.input_value() == "40"
            music_level.fill("25")
            music_level.press("ArrowRight")
            effect_level.fill("75")
            effect_level.press("ArrowLeft")
            assert music_level.input_value() == "30" and effect_level.input_value() == "70"
            snap("preferences")
            music = page.locator(".game-options:visible input[type=checkbox]").first
            assert music.is_checked()
            page.wait_for_function("testMusic.currentTime > 0 && testMusic.duration > 300")
            assert page.evaluate("!testMusic.loop && !testMusic.error && testMusic.src.endsWith('/talwind.mp3')")
            # Seek through the actual media element to exercise playlist advancement.
            for title in ("muehlbach", "marktsonntag", "abendrot", "kornwind", "weiden", "zunft", "talwind"):
                page.evaluate("testMusic.currentTime = testMusic.duration - .2")
                page.wait_for_function("""title => testMusic.src.endsWith('/'+title+'.mp3') &&
                    !testMusic.loop && !testMusic.error && !testMusic.paused &&
                    testMusic.currentTime > 0 && testMusic.duration > 90""", arg=title)
            page.evaluate("""async () => {
                const game = await import('./wimpeltal.js');
                testMusic.currentTime = 31;
                game.siegeMusic(true);
            }""")
            page.wait_for_function("""testMusic.loop && testMusic.src.endsWith('/burgwacht.mp3') &&
                testMusic.duration > 420 && testMusic.currentTime > 0 && !testMusic.paused""")
            page.evaluate("""async () => (await import('./wimpeltal.js')).siegeMusic(false)""")
            page.wait_for_function("""!testMusic.loop && testMusic.src.endsWith('/talwind.mp3') &&
                testMusic.currentTime >= 31 && testMusic.currentTime < 44 && !testMusic.paused""")
            music.uncheck()
            page.wait_for_function("testMusic.paused")
            music.check()
            page.wait_for_function("!testMusic.paused")
            music_volume = page.evaluate("testMusic.volume")
            assert music_volume > 0
            esc()
            menu.wait_for(state="visible")
            choose("profile")
            avatars = page.locator(".game-profile .avatar-picker button")
            avatars.first.hover()
            page.wait_for_timeout(550)
            assert avatars.first.get_attribute("aria-label")
            assert not avatars.first.get_attribute("title")
            assert page.locator("#game-hint").is_hidden()
            avatars.last.focus()
            page.wait_for_timeout(650)
            assert page.locator("#game-hint").is_hidden()
            avatars.last.press("Enter")
            assert avatars.last.get_attribute("aria-pressed") == "true"
            assert page.evaluate("localStorage.getItem('wimpeltal.avatar')") == "17"
            esc()
            menu.wait_for(state="visible")
            choose("new")
            slots = page.locator("#touch-setup nav button[aria-pressed]")
            slots.first.wait_for()
            siege = page.locator(".setup-tribock:not(.setup-ships)")
            assert siege.get_attribute("aria-pressed") == "false"
            for slot, value in ((1, 1), (0, -1), (0, 2)):
                assert not page.evaluate("([s,v])=>DotNet.invokeMethod('Wimpeltal.Web','EditSetup',s,'tribock',v)", [slot, value])
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')[0].tribock") is False
            siege.click()
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers').every(p=>p.tribock===true)")
            for _ in range(5-slots.count()):
                page.locator("#touch-setup nav button:not([aria-pressed])").click()
            assert slots.count() == 5
            settings = page.locator("#touch-setup .player-settings input[type=range]")
            slots.first.click()
            assert settings.count() == 1
            assert not page.locator("#touch-setup .avatar-picker").count()
            settings.first.fill("22")
            slots.nth(1).click()
            assert all(p["values"][1] % 2 == 0 for p in page.evaluate(
                "DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')")[1:])
            settings.first.fill("19")
            settings.last.fill("85")
            slots.last.click()
            assert settings.count() == 2
            assert page.locator("#touch-setup section").evaluate("s => s.scrollHeight <= s.clientHeight + 1")
            settings.first.fill("27")
            settings.last.fill("55")
            settings.last.press("ArrowRight")
            assert not page.locator("#touch-setup section > button").count()
            assert not page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','EditSetup',4,'copy',0)")
            slots.nth(1).click()
            assert settings.evaluate_all("items => items.map(el => el.value)") == ["19", "85"]
            slots.last.click()
            assert settings.evaluate_all("items => items.map(el => el.value)") == ["27", "60"]
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')[4].values") == [17, 24]
            assert page.locator("#touch-setup label b").last.inner_text() == "60"
            slots.first.click()
            assert settings.input_value() == "22"
            assert siege.get_attribute("aria-pressed") == "true"
            page.locator("#setup-less:enabled").click()
            page.locator("#setup-less:disabled").wait_for()
            for _ in range(3):
                assert page.locator("#setup-more").is_enabled()
                page.locator("#setup-more").click()
                page.wait_for_timeout(100)
            assert page.locator("#setup-more").is_disabled()
            assert siege.get_attribute("aria-pressed") == "true"
            siege.click()
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')[0].tribock") is False
            size = page.locator("#setup-value")
            expected = {'de': 'Sehr gross', 'en': 'Very large', 'it': 'Molto grande', 'fr': 'Très grande', 'es': 'Muy grande', 'nl': 'Zeer groot'}[lang]
            assert size.inner_text().endswith(expected)
            assert size.get_attribute("title") == size.get_attribute("aria-label")
            assert not any(c.isdigit() for c in size.inner_text())
            assert page.evaluate("localStorage.getItem('wimpeltal.avatar')") == "17"
            snap("setup")
            # Compare the sample heads in the actual BGRA atlas artwork.
            # Both gold sizes need enough light to stand apart from iron.
            page.evaluate("""async () => {
                const {landscapePixels} = await import("./wimpeltal.js");
                function brightness(id) {
                    const p=landscapePixels(id,8,9);
                    let light=0, alpha=0;
                    for (let i=0; i<32*19*4; i+=4) {
                        light+=p[i+3]*(.2126*p[i+2]+.7152*p[i+1]+.0722*p[i]);
                        alpha+=p[i+3];
                    }
                    return light/alpha;
                }
                for (const id of [104,105])
                    if (!(brightness(id) > brightness(id+2)+45)) throw Error("Gold sign too close to iron");
            }""")
            # The sawn log must fit the hand layer all the way to the shoulder.
            page.evaluate("""async () => {
                const {cargoPixels,landscapePixels} = await import("./wimpeltal.js");
                const width = 40*4, height = 24*4;
                for (let phase=0; phase<=7; phase++) {
                    const pixels = cargoPixels(6,12,phase/7,width,height);
                    let count=0;
                    for(let i=3;i<pixels.length;i+=4) {
                        if(pixels[i]<10) continue;
                        const x=(i>>2)%width, y=Math.floor(i/(4*width));
                        if (!x || x===width-1 || !y || y===height-1) throw Error("Cropped timber lift "+phase);
                        count++;
                    }
                    if(count<1150) throw Error("Incomplete log "+phase);
                }
                const stump=landscapePixels(618,42,40);
                const log=landscapePixels(88,42,40);
                let changed=0;
                for(let i=3;i<log.length;i+=4) if(log[i]>180 && !stump[i]) changed++;
                if(changed<300) throw Error("Missing cut log");
            }""")
            # The same head layer is used for walking, turns and the planting
            # stance. Check its BGRA pixels independently of the current roster.
            page.evaluate("""async () => {
                const {foresterPixels} = await import("./wimpeltal.js");
                for (const woman of [false,true]) for (let d=0; d<12; d++) {
                    const pixels = foresterPixels(d,woman);
                    let hair=0, cape=0;
                    for (let i=0; i<pixels.length; i+=4) {
                        const y = Math.floor(i/256);
                        if (pixels[i+3] < 160) continue;
                        if (y < 23 && pixels[i+2] > pixels[i+1]+20) hair++;
                        if (y > 33 && pixels[i+1] > pixels[i+2]+15) cape++;
                    }
                    if (pixels.length !== 64*52*4 || hair < 180 || cape < 130)
                        throw Error("Forester hair or green cape missing " + [woman,d,hair,cape]);
                }
            }""")
            # Walking and work animations share these directional uniforms.
            page.evaluate("""async () => {
                const {tradePixels} = await import("./wimpeltal.js");
                const jobs = "Dig Build Fell CutStone Saw Hungry Smelt FishRight Feed Butcher Sow Mill Bake Forge".split(" ");
                for (let d=0; d<12; d++) {
                    const seen = new Set();
                    for (const job of jobs) {
                        const pixels = tradePixels(job,d);
                        let top=0, chest=0, hash=0;
                        for (let i=0;i<pixels.length;i+=4) {
                            if (pixels[i+3]<160) continue;
                            const y=Math.floor(i/256), x=(i/4)%64;
                            if (!x || !y || x===63 || y===63) throw Error("Clipped garment " + [job,d]);
                            if (y<28) top++;
                            if (y>=38) chest++;
                            hash = Math.imul(hash,31) + pixels[i] + 256*pixels[i+1] + 65536*pixels[i+2];
                        }
                        if (pixels.length!==64*64*4 || top<190 || chest<60 || seen.has(hash))
                            throw Error("Missing or duplicate outfit " + [job,d,top,chest]);
                        seen.add(hash);
                    }
                }
            }""")
            # Exercise every squirrel pose independently of forest density.
            # Mirroring must stay within the same cell, with clear guard pixels.
            page.evaluate("""async () => {
                const { createSquirrel } = await import("./squirrel.js");
                const seen = new Set();
                const draw = createSquirrel((id,w,h,d,rgba) => {
                    if (w !== 23*h || h !== 16*d) throw Error("squirrel atlas");
                    for (let i=0; i<w*h; i++) {
                        if ((i%h===0 || i%h===h-1 || i<w || i>=w*(h-1)) && rgba[i*4+3])
                            throw Error("squirrel pose clipped");
                    }
                }, (id,n,height,batch) => {
                    if (n !== 2 || batch[15] !== batch[31]) throw Error("squirrel shadow");
                    seen.add(Math.min(batch[20],batch[20]+batch[24])/16);
                });
                for (const dir of [-1,1]) {
                    seen.clear();
                    for (let i=0; i<240; i++) draw(i/100, 100, 100, 2, dir, .05, 400);
                    if (seen.size !== 16 || !seen.has(0) || !seen.has(15))
                        throw Error("missing squirrel pose");
                    for (let i=0; i<2400; i++) draw(i/1000, 100, 100, 2, dir, .05, 400, true);
                    if (seen.size !== 22 || !seen.has(21)) throw Error("missing nibble pose");
                }
            }""")
            uploaded = page.evaluate("atlasSizes")
            assert uploaded and all(
                0 < max(w, h) <= limit and size == w*h*4 for w,h,size,limit in uploaded
            ), uploaded
            print(name, "atlases", len(uploaded), "largest", max(max(a[:2]) for a in uploaded))
            source = Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot"
            retired = {"people.webp", "women-settlers.webp"}
            assets = sorted({p.name for p in source.glob("*.webp")} - retired)
            if not sys.argv[1].startswith(("http://", "https://")):
                release = Path(sys.argv[1])
                packaged = {p.relative_to(release).as_posix() for p in release.rglob("*.webp")}
                assert set(assets) <= packaged, set(assets) - packaged
                assert not (retired & packaged), retired & packaged
                assets = sorted(packaged)
            dimensions = page.evaluate("""async files => Promise.all(files.map(async file => {
                const img = new Image();
                img.src = file;
                await img.decode();
                return [file, img.naturalWidth, img.naturalHeight];
            }))""", assets)
            assert all(min(w, h) > 0 for _,w,h in dimensions)
            print(name, "decoded images", len(dimensions))
            assert page.locator("#tools, #menu-back, #fullscreen").count() == 0
            assert page.locator("#touch-setup section > button").count() == 0
            page.locator("#setup-close").click()
            menu.wait_for(state="visible")
            choose("new")
            add = page.locator("#touch-setup nav button:not([aria-pressed])")
            if not add.count():
                slots.nth(1).click()
                page.locator("#touch-setup header button").last.click()
            add.click()
            page.keyboard.press("Tab")
            menu.wait_for(state="visible")
            choose("missions")
            page.locator("#setup-more").click()
            page.locator("#setup-less:enabled").click()
            page.locator("#setup-less:disabled").wait_for()
            assert not siege.count()
            assert not page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','EditSetup',0,'tribock',1)")
            page.keyboard.press("Escape")
            menu.wait_for(state="visible")
            choose("missions")
            launch()
            if test_storage:
                canvas.press("F11")
                page.wait_for_function(
                    "document.fullscreenElement === document.querySelector('#stage')"
                )
                page.evaluate("""() => {
                    // New names use add, confirmed replacements use put.
                    const store = IDBObjectStore.prototype;
                    const {add,put} = store;
                    for (const method of [add,put]) {
                        store[method.name] = function(...args) {
                            Object.assign(store, {add,put});
                            const request = method.apply(this, args);
                            request.onsuccess = () => this.transaction.abort();
                            return request;
                        };
                    }
                }""")
                canvas.press("F5")
                page.locator("#stage:fullscreen #save-status.error").wait_for(
                    state="visible"
                )
                snap("storage-error")
                canvas.press("F5")
                page.wait_for_function("""() => {
                    const text = document.querySelector('#save-status:not(.error)')?.textContent;
                    return text && !text.endsWith('…');
                }""")
                canvas.press("F11")
                page.wait_for_function("!document.fullscreenElement")
                print(name, "storage retry, abort and recovery passed", flush=True)
            snap("hud")
            assert hud("sites").get_attribute("aria-pressed") == "true"
            for first, second in (("left", "right"), ("right", "left")):
                for target in (hud("sites"), hud("map"), canvas):
                    target.hover()
                    page.mouse.down(button=first)
                    page.mouse.down(button=second)
                    page.mouse.up(button=second)
                    page.mouse.up(button=first)
                    page.wait_for_timeout(350)
                    assert hud("sites").get_attribute("aria-pressed") == "true"
                    assert hud("map").get_attribute("aria-pressed") == "false"
                    assert hud("sites").is_visible()
            hud("sites").click()
            page.locator('[data-hud=sites][aria-pressed=false]').wait_for()
            hud("sites").click()
            page.locator('[data-hud=sites][aria-pressed=true]').wait_for()
            canvas.focus()
            for shortcut, button, expected in [
                ("b", "sites", "false"),
                ("m", "map", "true"),
            ]:
                for _ in range(4):
                    page.keyboard.down(shortcut)
                page.keyboard.up(shortcut)
                page.locator(
                    f'[data-hud={button}][aria-pressed="{expected}"]'
                ).wait_for()
                page.keyboard.press(shortcut)
                page.locator(
                    f'[data-hud={button}][aria-pressed="{expected}"]'
                ).wait_for(state="detached")
            # The clock runs on until the castle stands.
            assert hud("pause").is_disabled()
            for key in ("p", "Space"):
                page.keyboard.press(key)
                page.wait_for_timeout(200)
                assert hud("play").get_attribute("aria-pressed") == "true", key
            assert not page.locator("#letter").is_visible()
            assert not hud("messages").get_attribute("aria-keyshortcuts")
            hud("stats").click()
            snap("stats")
            click("ShowPlayerStatistics")
            snap("report")
            check_report()
            page.keyboard.press("Shift+Tab")
            assert page.locator("#game-menus").is_visible()
            page.evaluate("document.activeElement.blur()")
            page.keyboard.press("Tab")
            page.locator("#game-menus").wait_for(state="hidden")
            page.wait_for_function("document.activeElement === document.getElementById('game')")
            hud("stats").click()
            click("ShowSettlerStats")
            snap("people")
            assert page.locator(".workforce:visible > div").count() == 18
            page.locator(".castle-army:visible canvas").first.hover()
            page.locator("#game-hint:visible").wait_for(timeout=3000)
            assert "1/5" in page.locator("#game-hint").inner_text()
            assert page.locator("[data-hub=people]:visible .castle-army > div").count() == 5
            assert page.locator("[data-hub=people]:visible").evaluate("""panel => {
                const sum = selector => [...panel.querySelectorAll(selector)]
                    .reduce((value,n) => value + Number(n.textContent),0);
                const soldiers = sum(".castle-army div strong"), workers = sum(".workforce strong");
                return soldiers === sum(".castle-army h3 strong") &&
                    workers === sum(".civilian-jobs h3 strong") &&
                    workers + soldiers + sum(".realm-archers div strong") === sum("footer strong") &&
                    [0,3].includes(panel.querySelectorAll(".realm-archers:not([hidden]) div").length);
            }""")
            assert page.locator("[data-hub=statistics] .hub-cards").evaluate_all(
                'groups => groups.map(group => group.querySelectorAll("button").length)'
            ) == [3, 3]
            assert page.locator("[data-hud=settlement]").count() == 0
            assert hud("stats").get_attribute("aria-keyshortcuts") == "4" and hud("military").get_attribute("aria-keyshortcuts") == "5"
            assert page.locator("[data-hub=statistics] [data-endgame=chronicle]").count() == 1
            assert page.locator("[data-action=ShowIdleAndPotentialSettlerStats]").count() == 0
            assert page.locator("[data-hub=people] footer strong").inner_text().isdigit()
            esc()
            assert page.locator("[data-action=ShowResourceStats]").count() == 0
            hud("map").click()
            mini = page.locator("#minimap")
            mini.wait_for(state="visible")
            snap("map")
            assert mini.locator("button,select,h2").count() == 0
            assert (
                mini.bounding_box()["y"] + mini.bounding_box()["height"]
                < page.locator("#game-hud").bounding_box()["y"]
            )
            assert hud("map").bounding_box()["x"] > hud("fast").bounding_box()["x"]
            mini.click(position={"x": 55, "y": 44})
            assert mini.is_visible() and hud("stats").is_visible()
            mini.click(
                position={
                    "x": mini.bounding_box()["width"] / 2,
                    "y": mini.bounding_box()["height"] / 2,
                }
            )
            page.keyboard.press("m")
            mini.wait_for(state="hidden")
            hud("game").click()
            snap("game-menu")
            tiles = page.locator('[data-hub=game] .hub-cards button').evaluate_all(
                "b => b.map(x => x.dataset.action || x.dataset.endgame || x.className)")
            assert tiles == ["ShowOptions", "ShowSave", "ShowQuit"], tiles
            assert page.locator('[data-hub=statistics] .hub-cards').evaluate_all(
                'groups => groups.map(group => Array.from(group.children, x => x.dataset.action || x.dataset.endgame || x.className))'
            ) == [["ShowFoodDistribution", "ShowTransportPriorities", "guide-link"],
                  ["ShowSettlerStats", "ShowPlayerStatistics", "chronicle"]]
            esc()
            hud("stats").click()
            page.locator("[data-hub=statistics] .guide-link").click()
            page.locator("#production-guide").wait_for()
            page.keyboard.press("Tab")
            assert page.locator("#production-guide").count() == 0
            assert page.locator("[data-hub=statistics] .guide-link:focus").count() == 1
            esc()
            hud("game").click()
            click("ShowOptions")
            page.locator(".game-options:visible #game-volume").wait_for()
            assert page.locator(".game-options .guide-link").count() == 0
            graphics = page.locator("#game-graphics")
            for preset, speed in (("medium","4"),("high","8"),("low","4"),("auto","")):
                assert canvas.is_visible(), "The running game must stay visible behind its settings"
                graphics.select_option(preset)
                esc()
                if speed != "":
                    page.wait_for_function("""speed => {
                        const b = document.querySelector("[data-hud=fast]");
                        return speed ? !b.hidden && b.dataset.factor === speed &&
                            !b.textContent && b.querySelector("svg").getBoundingClientRect().width > 0 : b.hidden;
                    }""", arg=speed)
                    hud("game").click()
                    click("ShowOptions")
                    graphics.wait_for()
            hud("military").click()
            snap("knights")
            assert page.locator(".knights .auto-training, .knights .castle-guard, .knights summary, #recruit-rate, [data-action=ShowKnightLevel], [data-hub=garrison]").count() == 0
            page.locator(".knights [data-page=troops]").click()
            click("SetCombatModeStrong")
            page.locator('[data-action=SetCombatModeStrong][aria-pressed=true]').wait_for()
            assert page.locator(".army-ranks:visible > div").count() == 5
            snap("knights-troops")
            # The first mission does not know recruiting orders and swaps yet.
            assert page.locator(".knights [data-page=recruit]").is_hidden()
            page.locator(".knights [data-page=guard]").click()
            assert page.locator(".knight-swap:visible").count() == 0
            sliders = page.locator(".garrison .post-settings input[type=range]")
            assert sliders.count() == 2 and page.locator(".garrison table").count() == 0
            assert page.locator(".post-zones button").count() == 3
            assert not page.locator(".garrison footer button, .knights footer button").count()
            before = [control.input_value() for control in sliders.all()]
            sliders.first.press("Home")
            assert [control.input_value() for control in sliders.all()] == ["0", "0"]
            sliders.last.press("End")
            assert [control.input_value() for control in sliders.all()] == ["4", "4"]
            sliders.first.fill(before[0])
            sliders.last.fill(before[1])
            esc()
            hud("stats").click()
            click("ShowTransportPriorities")
            snap("transport")
            rows = page.locator(".priority-order > li")
            assert rows.count() == 17
            assert page.locator("[data-action=ShowInventoryPriorities],[data-action=ShowPlanksAndSteelDistribution],[data-action=ShowCoalAndWheatDistribution]").count() == 0
            first_good = rows.first.get_attribute("data-good")
            # Every part of the row is draggable, including an arrow without a second click.
            for selector in (":scope > span", "canvas", ".priority-down"):
                rows.first.locator(selector).drag_to(rows.nth(2))
                assert rows.nth(2).get_attribute("data-good") == first_good
                rows.nth(2).locator(".priority-grip").press("Home")
            handle = rows.first.locator(".priority-grip")
            handle.press("End")
            assert rows.last.get_attribute("data-good") == first_good
            rows.last.locator(".priority-grip").press("Home")
            assert rows.first.get_attribute("data-good") == first_good
            esc()
            print(name, "HUD & dialogs", missing, errors)

            # Pick a legal location using the game's own tile classification.
            def locate(keys, dist=0, avoid=()):
                return page.evaluate(
                    """([keys,d,avoid])=>{
                    for(let r=d;r<232;r+=12) for(let a=0;a<6.28;a+=.22){
                        const x=Math.round(480+r*Math.cos(a)), y=Math.round(290+r*Math.sin(a));
                        // A click on an existing survey pin cancels that order.
                        if (avoid.some(([u,v]) => Math.hypot(x-u,y-v) < 90)) continue;
                        // Stay away from tile edges. The pointer is rounded to CSS
                        // pixels by Playwright before applying the viewer transform.
                        const key=(dx,dy)=>DotNet.invokeMethod("Wimpeltal.Web","TooltipKey",x+dx,y+dy);
                        const center=key(0,0);
                        if(keys.includes(center) && key(-3,0)===center && key(3,0)===center &&
                           key(0,-3)===center && key(0,3)===center) return [x,y];
                    }
                }""",
                    [keys, dist, avoid],
                )

            castle = locate(["BuildCastle"])
            print("start", castle)
            canvas.click(position=point(*castle))
            page.wait_for_timeout(200)
            assert hud("secondary").is_hidden()
            assert hud("secondary").get_attribute("data-action-code") == "DestroyInactive"
            deposits = page.locator("#founding-deposits")
            assert deposits.is_visible() and deposits.locator(".mine-sign").count() == 4
            assert deposits.locator(".site-ore > div > div[style*='width']").count() == 4
            assert deposits.locator("button").count() == 0
            build = hud("build")
            assert build.evaluate("b=>getComputedStyle(b).animationName") == "lesson-pulse"
            page.emulate_media(reduced_motion="reduce")
            assert build.evaluate("b=>getComputedStyle(b).animationName === 'none' && getComputedStyle(b).outlineStyle === 'solid'")
            page.emulate_media(reduced_motion="no-preference")
            snap("before-hq")
            assert hud("home").is_hidden()
            assert page.locator("#game-hud [data-hud=home]").count() == 0
            assert page.locator("#game-hud [data-hud=messages]").count() == 0
            assert page.locator("#mail-dock [data-hud=messages]").count() == 1
            check_mail(page)
            if page.locator("#game-hud").get_attribute("data-castle") == "false":
                hud("build").click()
            page.locator("[data-castle=true]").wait_for(state="visible")
            assert deposits.is_hidden()
            assert build.evaluate("b=>getComputedStyle(b).animationName") == "none"
            snap("castle")
            canvas.focus()
            for shortcut, button, expected in [
                ("p", "pause", "true"),
                ("Space", "pause", "true"),
            ]:
                for _ in range(4):
                    page.keyboard.down(shortcut)
                page.keyboard.up(shortcut)
                page.locator(
                    f'[data-hud={button}][aria-pressed="{expected}"]'
                ).wait_for()
                page.keyboard.press(shortcut)
                page.locator(
                    f'[data-hud={button}][aria-pressed="{expected}"]'
                ).wait_for(state="detached")
            assert hud("fast").locator("svg").is_visible()
            assert not hud("fast").text_content()
            for key in ["pause", "play", "fast", "play"]:
                hud(key).click()
                page.wait_for_timeout(120)
                assert hud(key).get_attribute("aria-pressed") == "true", key
                page.wait_for_function("paused => testMusic.paused === paused", arg=key == "pause")
                assert page.evaluate("testMusic.playbackRate === 1 && !testMusic.muted")
                assert page.evaluate("testMusic.volume") == music_volume
            canvas.focus()
            page.keyboard.press("Tab")
            assert page.locator("#game-menus").is_hidden() and page.locator("#letter").is_hidden()
            assert hud("play").get_attribute("aria-pressed") == "true"
            page.keyboard.down("Tab")
            page.locator('[data-hud=fast][aria-pressed=true]').wait_for()
            page.keyboard.down("Tab")
            page.keyboard.up("Tab")
            page.locator('[data-hud=play][aria-pressed=true]').wait_for()
            canvas.focus()
            hud("survey").click()
            assert hud("survey").get_attribute("aria-pressed") == "true"
            assert canvas.evaluate("c => getComputedStyle(c).cursor") == "zoom-in"
            hud("survey").click()
            assert hud("survey").get_attribute("aria-pressed") == "false"
            assert canvas.evaluate("c => getComputedStyle(c).cursor") != "zoom-in"
            hud("survey").click()
            canvas.press("Escape")
            assert hud("survey").get_attribute("aria-pressed") == "false"
            # Centre on the actual entrance after levelling has changed the
            # height of the founding tile. The roof overlaps surveyable land.
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','HudAction','home')")
            page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',480,320) === 'Castle'")
            canvas.click(position=point(480, 320))
            page.locator("[data-hub=local-stocks]:visible .castle-guard").wait_for()
            snap("stocks-live")
            assert page.locator(".stock-groups:visible [data-good] strong").count() == 17
            assert page.locator(".stock-groups:visible [data-good='26'] canvas").is_visible()
            # Mission 1 keeps the two locked archery rows hidden.
            assert page.locator(".stock-groups:visible [data-bow-stock]:visible").count() == 0
            assert page.locator(".stock-groups:visible canvas:visible").evaluate_all(
                "icons => icons.length === 17 && icons.every(i => Math.abs(i.clientWidth-i.clientHeight) <= 1)"
            )
            assert any(int(n) > 0 for n in page.locator(".stock-groups:visible [data-good] strong").all_inner_texts())
            # Blocking goods comes with a later mission.
            assert page.locator(".stock-groups:visible [data-good='12']").is_disabled()
            esc()
            if hud("sites").get_attribute("aria-pressed") != "true":
                hud("sites").click()
            page.locator("[data-hud=sites][aria-pressed=true]").wait_for()
            pos = locate(["BuildLarge", "BuildSmall"], 96)
            assert pos
            extra = []
            for radius in (142, 188, 132):
                site = locate(["BuildLarge", "BuildSmall"], radius, [pos, *extra])
                assert site
                extra.append(site)
            fourth = extra.pop()
            print("building", pos)
            # Even a rejected target ends targeting.
            hud("map").click()
            mini.wait_for(state="visible")
            hud("survey").click()
            canvas.click(position=point(480,320))
            for tool in ("sites", "survey"):
                page.locator(f"[data-hud={tool}][aria-pressed=false]").wait_for()
            assert mini.is_visible() and hud("map").get_attribute("aria-pressed") == "true"
            hud("map").click()
            mini.wait_for(state="hidden")
            assert not page.locator("#game.surveying").count()
            assert page.locator(".survey-marker").count() == 0
            print(name, "invalid survey", page.locator("#survey-hint").inner_text())
            hud("survey").click()
            canvas.click(position=point(*pos))
            page.locator(".survey-marker").wait_for(state="visible")
            print(name, "survey", page.locator("#survey-hint").text_content())
            snap("survey")
            assert hud("survey").get_attribute("aria-pressed") == "false"
            # A second order requires deliberate reselection. Pause to test
            # the limit before any worker can finish or leave the inventory.
            hud("pause").click()
            markers = page.locator(".survey-marker")
            for index, site in enumerate(extra, 1):
                hud("survey").click()
                canvas.click(position=point(*site))
                markers.nth(index).wait_for(state="visible")
            ids = markers.evaluate_all("nodes => nodes.map(n => n.dataset.worker)")
            hud("survey").click()
            canvas.click(position=point(*fourth))
            assert hud("survey").get_attribute("aria-pressed") == "false"
            assert markers.evaluate_all("nodes => nodes.map(n => n.dataset.worker)") == ids
            markers.last.click()
            assert markers.evaluate_all("nodes => nodes.map(n => n.dataset.worker)") == ids[:-1]
            markers.last.press("Enter")
            assert markers.count() == 1
            hud("fast").click()
            page.locator(".survey-marker[data-state=sampling]").first.wait_for(timeout=55000)
            snap("sampling")
            page.locator(".survey-marker").first.wait_for(state="detached", timeout=90000)
            hud("play").click()
            print(name, "Geologist reached site and sampled")
            hud("sites").click()
            page.locator("[data-hud=sites][aria-pressed=true]").wait_for()
            pos = locate(["BuildLarge","BuildSmall"], 96)
            canvas.click(position=point(*pos))
            page.wait_for_timeout(250)
            if not page.locator("[data-hub=construction]").is_visible():
                hud("build").click()
            snap("build")
            assert page.locator("[data-build=ToolMaker],[data-build=Boatbuilder]").count() == 0
            tabs = page.locator(".build-tabs button")
            if tabs.count() == 3:
                assert "Sawmill" in tabs.nth(1).get_attribute("data-choices")
                choices = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','ConstructionChoices')").split(",")
                initial = tabs.last if "frontier" in choices else tabs.nth(1)
                assert initial.get_attribute("aria-pressed") == "true"
            else:
                assert tabs.first.get_attribute("aria-pressed") == "true"
            panel = page.locator("[data-hub=construction]")
            bounds = panel.bounding_box()
            tab_bounds = tabs.first.bounding_box()
            for i in range(tabs.count()):
                tabs.nth(i).click()
                snap("tab" + str(i))
                blank = panel.locator("[data-build] canvas").evaluate_all("""icons => icons.filter(icon => {
                    const data = icon.getContext("2d").getImageData(0,0,icon.width,icon.height).data;
                    let solid = 0;
                    for (let j=3;j<data.length;j+=4) if (data[j]>128) solid++;
                    return solid < data.length * .005;
                }).map(c=>c.closest("[data-build]").dataset.build)""")
                assert not blank, blank
                assert panel.bounding_box() == bounds
                assert tabs.first.bounding_box() == tab_bounds
            tabs.last.click()
            page.locator("[data-build=Hut]").hover()
            page.wait_for_timeout(450)
            snap("military")
            assert page.locator("#game-hint").is_visible()
            hut = page.locator("[data-build=Hut]")
            if hut.get_attribute("aria-disabled") != "true":
                hut.click()
                hud("stats").wait_for(state="visible")
                snap("placed")
            else:
                esc()
            hud("stats").click()
            click("ShowPlayerStatistics")
            snap("report")
            check_report()
            page.keyboard.press("Shift+Tab")
            assert page.locator("#game-menus").is_visible()
            page.evaluate("document.activeElement.blur()")
            page.keyboard.press("Tab")
            page.locator("#game-menus").wait_for(state="hidden")
            page.wait_for_function("document.activeElement === document.getElementById('game')")
            hud("stats").click()
            click("ShowSettlerStats")
            snap("population")
            esc()
            canvas.hover(position=point(480, 300))
            for _ in range(8):
                page.mouse.wheel(0, -110)
                page.wait_for_timeout(80)
            snap("zoom")
            assert page.evaluate("testMusic.volume") == music_volume
            assert (
                page.evaluate(
                    "document.querySelector('#game').getContext('webgl2').getError()"
                )
                == 0
            )
            for overwrite in (False, True):
                hud("game").click()
                click("ShowSave")
                page.locator("#slot-name").fill("Test 34")
                page.locator("#slot-write").click()
                if overwrite:
                    page.locator("#slot-cancel").wait_for()
                    page.keyboard.press("Tab")
                    page.locator("#slot-overwrite").wait_for(state="hidden")
                    assert page.locator("#slot-name").input_value() == "Test 34"
                    page.locator("#slot-write").click()
                    page.locator("#slot-overwrite").click()
                page.locator("[data-hub=save]").wait_for(state="hidden")
            hud("game").click()
            click("ShowSave")
            page.locator('[data-hub=save] .playing [data-slot="Test 34"]').click()
            page.locator("[data-hub=save]").wait_for(state="hidden")
            hud("game").click()
            click("ShowQuit")
            # An acknowledged overwrite permits direct exit. Loading that
            # same file must not be mistaken for another manual save.
            menu.wait_for(state="visible")
            assert not page.locator("[data-hub=quit]").is_visible()
            choose("load")
            page.locator('[data-hub=load] button[data-slot="Test 34"]').click()
            page.locator("#game-hud[data-castle=true]").wait_for()
            hud("game").click()
            click("ShowQuit")
            page.locator("#save-leave").wait_for()
            snap("quit")
            click("CloseBox")
            hud("game").click()
            click("ShowQuit")
            # Two clicks in one event loop turn must not lift the save lock.
            assert page.evaluate("""() => {
                const b = document.querySelector("#save-leave");
                b.click(); b.click();
                return b.closest("[data-hub=quit]").getAttribute("aria-busy");
            }""") == "true"
            page.wait_for_timeout(1200)
            snap("left")
            print("quit", menu.is_visible(), errors, missing)
            assert menu.is_visible() and not errors and not missing
            check_watches("quit")
            choose("load")
            snap("load")
            slot = page.locator('[data-hub=load] button[data-slot="Test 34"]')
            slot.wait_for()
            assert slot.evaluate('''s => Math.abs(s.querySelector("b").getBoundingClientRect().left -
                s.querySelector("small").getBoundingClientRect().left) < 1''')
            slot.click()
            page.locator("#game-hud[data-castle=true]").wait_for()
            hud("game").click()
            click("ShowQuit")
            click("QuitConfirm")
            menu.wait_for(state="visible")
            choose("missions")
            launch()
            hud("game").click()
            click("ShowQuit")
            click("QuitConfirm")
            menu.wait_for(state="visible")
            print(name, "discard & return passed")
            menu.locator("[data-menu=tutorial]").click()
            page.locator("#tutorial-guide").wait_for(state="visible")
            assert page.locator("#tutorial-guide button").inner_text().startswith("1/5")
            assert deposits.is_hidden()
            canvas.click(position=point(*locate(["BuildCastle"])))
            page.locator("[data-hud=build].lesson-target[data-action-code=BuildCastle]").wait_for()
            assert deposits.is_visible()
            assert page.locator("#guide-body h3 canvas").evaluate("""c => {
                const button = document.querySelector('[data-hud=build][data-icon=home] canvas');
                if (!button || c.width !== button.width || c.height !== button.height) return false;
                const pixels = v => v.getContext("2d").getImageData(0,0,c.width,c.height).data;
                const target = pixels(button);
                return pixels(c).every((v,i) => v === target[i]);
            }""")
            page.locator(".lesson-target:visible").first.wait_for(timeout=15000)
            assert page.locator(".lesson-target:visible").first.evaluate(
                "b => matchMedia('(prefers-reduced-motion: reduce)').matches || getComputedStyle(b).animationName.includes('lesson-pulse')"
            )
            assert not page.locator("#save-status").inner_text()
            snap("tutorial")
            assert not errors and not missing
            check_watches("tutorial")
            assert page.locator("#tools, #menu-back, #fullscreen").count() == 0
            canvas.press("F11")
            page.wait_for_function("document.fullscreenElement?.id === 'stage'")
            page.wait_for_timeout(300)
            assert canvas.evaluate("""canvas => {
                const box = canvas.getBoundingClientRect();
                return Math.abs(box.top) < 1 && Math.abs(box.left) < 1 &&
                    Math.abs(box.bottom-innerHeight) < 1 && Math.abs(box.right-innerWidth) < 1 &&
                    getComputedStyle(canvas).objectFit === "cover";
            }"""), "Fullscreen clips the game"
            snap("fullscreen")
            page.evaluate("document.exitFullscreen()")
            if test_storage:
                # An actual browser restart with the same isolated profile,
                # without carrying over the in-memory WASM filesystem.
                stack.close()
                page = start()
                page.on("pageerror", lambda error: errors.append(str(error)))
                page.goto(harness.diagnose(url), wait_until="domcontentloaded")
                # A new process must decode the atlases and compile WASM
                # before the load button is available, even on slow hosts.
                page.locator("#front-menu").wait_for(state="visible", timeout=90000)
                assert abs(page.evaluate("Number(localStorage['wimpeltal.musicVolume'])") - .30) < .001
                page.locator("#front-menu [data-menu=load]").click()
                page.locator('[data-hub=load] button[data-slot="Test 34"]').click()
                page.locator("#game-hud[data-castle=true]").wait_for()
                snap("restart")
                assert not errors, errors
                check_watches("restart")
                print(name, "IndexedDB reload after restart passed")
                # An interrupted game loaded from a named save must resume
                # without creating, replacing or removing any named slot.
                names = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SaveNames')")
                page.evaluate("""async () => {
                    window.dispatchEvent(new Event("pagehide"));
                    const db = await new Promise((resolve,reject) => {
                        const request = indexedDB.open("wimpeltal-recovery");
                        request.onsuccess = () => resolve(request.result);
                        request.onerror = () => reject(request.error);
                    });
                    await new Promise((resolve,reject) => {
                        const tx = db.transaction("game");
                        const data = tx.objectStore("game").get("snapshot");
                        tx.oncomplete = () => data.result?.length ? resolve() : reject(Error("No snapshot"));
                        tx.onabort = () => reject(tx.error);
                    });
                    db.close();
                }""")
                stack.close()
                page = start()
                page.on("pageerror", lambda error: errors.append(str(error)))
                page.goto(harness.diagnose(url), wait_until="domcontentloaded")
                page.locator("#front-menu [data-menu=resume]").click(timeout=90000)
                page.locator("#game-hud[data-castle=true]").wait_for()
                assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SaveNames')") == names
                assert not errors, errors
                check_watches("autosave restart")
                print(name, "autosave after browser restart passed")

    for browser_name in wanted:
        watches.clear()
        test_browser(browser_name)
        check_watches(browser_name)
