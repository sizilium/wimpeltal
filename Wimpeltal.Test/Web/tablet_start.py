"""Check the release URL with tablet hints. This does not measure physical RAM or iPadOS."""
import os
import sys
from playwright.sync_api import sync_playwright
from touch_gestures import make_swipe
import harness

# Memory budgets in MiB at the main menu, per browser and tablet profile
# (cores 4 = small iPad on Lite / eco start, cores 6 = larger iPad).
# wasm = peak WebAssembly linear memory, rgba = sum of all RGBA texture
# allocations (width x height x 4). Budget = value measured on the 2.3.76
# package (2026-12-15, this PC, emulated hints only) plus about 25 %, so a
# regression of that size, and certainly a doubling, fails. When a change is
# meant to cost memory, re-measure and update this table on purpose.
BUDGETS = {
    # (browser, cores): (wasm MiB, rgba MiB)   measured 2.3.76 wasm / rgba
    ("chrome", 4): (300, 68),      # 238.5 / 54.0
    ("chrome", 6): (360, 185),     # 286.3 / 148.0
    ("firefox", 4): (300, 68),     # 238.5 / 54.0
    ("firefox", 6): (360, 185),    # 286.3 / 148.0
    ("webkit", 4): (390, 68),      # 312.6 (311.4 on a second run) / 54.0
    ("webkit", 6): (470, 185),     # 376.4 / 148.0
}


def check_ipad(page, name, installed):
    q = page.locator
    q("[data-hud=game]").tap()
    q("[data-action=ShowOptions]").tap()
    q(".game-options:visible").wait_for()
    assert q(".game-options input[type=checkbox]").nth(2).is_hidden()
    assert q(".ipad-install").is_visible() == (not installed)
    q(".game-options:visible .hub-close").tap()
    page.evaluate("""() => {
        const invoke = DotNet.invokeMethod;
        window.panY = 0;
        DotNet.invokeMethod = function(assembly, method, ...args) {
            if (method === 'TouchPan') panY += args[1];
            return invoke.call(this, assembly, method, ...args);
        };
    }""")
    swipe = make_swipe(page, page.context.new_cdp_session(page) if name == "chrome" else None)
    for w,h in [(768,1024),(1024,768)]:
        page.set_viewport_size({"width": w, "height": h})
        page.wait_for_function("""([w,h]) => innerWidth === w && innerHeight === h &&
            ['stage','game'].every(id => {
            const r = document.getElementById(id).getBoundingClientRect();
            return !r.x && !r.y && r.width === innerWidth && r.height === innerHeight;
        })""", arg=[w,h])
        page.wait_for_function("document.elementFromPoint(innerWidth/2,90)?.id === 'game'")
        # Wait for the orientation resize event to finish cancelling any previous drag.
        page.evaluate("new Promise(resolve => requestAnimationFrame(()=>requestAnimationFrame(()=>resolve())))")
        before = page.evaluate("panY")
        swipe(w//2, 90, 0, 220)
        assert page.evaluate("panY") > before, (w, before, page.evaluate("panY"))
        assert page.evaluate("!document.fullscreenElement && !scrollY && document.documentElement.classList.contains('window-fit')")
        assert q("#game-hud").is_visible()


def check(browser, url, name, cores, start_only=False):
    mini = cores == 4
    size = {"width": 768, "height": 1024} if mini else {"width": 834, "height": 1194}
    android = os.getenv("WIMPELTAL_TEST_ANDROID") == "1"
    small_gpu = android and os.getenv("WIMPELTAL_TEST_2048") == "1"
    options = {}
    if android:
        options["user_agent"] = "Mozilla/5.0 (Linux; Android 8.1; Tablet) AppleWebKit/537.36 Chrome/119"
    page = browser.new_page(has_touch=True, viewport=size, screen=size, device_scale_factor=2, locale="de-CH", **options)
    requests = []
    page.on("request", lambda r: requests.append(r.url))
    watch = harness.Guard(page)
    errors, messages = watch.errors, watch.console
    # Missing Web Audio on some WebKit builds must not consume the first
    # tap on "New game". Also exercise a host that refuses new contexts.
    if cores == 4:
        page.add_init_script("window.AudioContext = window.webkitAudioContext = undefined;")
    elif name == "chrome":
        page.add_init_script("""window.AudioContext = class {
            constructor() { throw new DOMException("Audio unavailable", "NotSupportedError"); }
        };""")
    init = """
        Object.defineProperty(navigator, "platform", {value: CORES === 4 ? "MacIntel" : "iPad"});
        Object.defineProperty(navigator, "maxTouchPoints", {value: 5});
        Object.defineProperty(navigator, "standalone", {value: CORES === 6});
        Object.defineProperty(navigator, "deviceMemory", {value: undefined});
        Object.defineProperty(navigator, "hardwareConcurrency", {value: CORES});
        const probe = window.tabletProbe = {wasmMiB: 0, atlas: 0, rgbaMiB: 0};
        const memory = WebAssembly.Memory.prototype, grow = memory.grow;
        memory.grow = function(...args) {
            const previous = grow.apply(this, args);
            probe.wasmMiB = Math.max(probe.wasmMiB, this.buffer.byteLength / 1048576);
            return previous;
        };
        const gl = WebGL2RenderingContext.prototype, upload = gl.texImage2D;
        gl.texImage2D = function(...args) {
            if (args.length >= 9) probe.atlas = Math.max(probe.atlas, args[3], args[4]);
            if (args.length >= 9 && args[6] === this.RGBA) probe.rgbaMiB += args[3] * args[4] * 4 / 1048576;
            return upload.apply(this, args);
        };
    """.replace("CORES", str(cores))
    if android:
        init = init.replace('"MacIntel"', '"Linux armv8l"').replace("value: undefined", "value: 2")
        init += """{
            delete CanvasRenderingContext2D.prototype.roundRect;
            const gl = WebGL2RenderingContext.prototype, get = gl.getParameter;
            gl.getParameter = function(p) { return p === this.MAX_TEXTURE_SIZE ? CAP : get.call(this,p); };
        }""".replace("CAP", "2048" if small_gpu else "4096")
    if small_gpu:
        # Reject oversized uploads even on the desktop driver. Verify the
        # actual bytes on the GPU, including the duplicated filter borders.
        init += """{
            const proto = WebGL2RenderingContext.prototype, storage = proto.texStorage3D, image3 = proto.texImage3D,
                  write = proto.texSubImage3D, image = proto.texImage2D;
            const probe = window.tabletProbe;
            probe.checked = probe.mismatches = 0;
            proto.texImage2D = function(...a) {
                const max = a.length === 6 ? Math.max(a[5].width,a[5].height) : Math.max(a[3],a[4]);
                if (max > 2048) throw Error("oversized texture " + max);
                return image.apply(this,a);
            };
            proto.texStorage3D = function(target,levels,format,w,h,n) {
                if (Math.max(w,h)>2048) throw Error("oversized page");
                probe.atlas = Math.max(probe.atlas,w,h);
                probe.rgbaMiB += w*h*n/262144;
                probe.pages = n;
                return storage.apply(this,arguments);
            };
            proto.texImage3D = function(target,level,format,w,h,n) {
                if (Math.max(w,h)>2048) throw Error("oversized image");
                probe.atlas = Math.max(probe.atlas,w,h);
                probe.rgbaMiB += w*h*n/262144;
                return image3.apply(this,arguments);
            };
            proto.texSubImage3D = function(target,l,x,y,z,w,h,d,fmt,type,data,offset=0) {
                write.apply(this,arguments);
                const stride = this.getParameter(this.UNPACK_ROW_LENGTH) || w;
                const prev = this.getParameter(this.READ_FRAMEBUFFER_BINDING);
                const fb = this.createFramebuffer();
                this.bindFramebuffer(this.READ_FRAMEBUFFER,fb);
                this.framebufferTextureLayer(this.READ_FRAMEBUFFER,this.COLOR_ATTACHMENT0,
                    this.getParameter(this.TEXTURE_BINDING_2D_ARRAY),0,z);
                const out = new Uint8Array(w*h*4);
                this.readPixels(x,y,w,h,fmt,type,out);
                this.bindFramebuffer(this.READ_FRAMEBUFFER,prev);
                this.deleteFramebuffer(fb);
                probe.checked += out.length;
                for(let r=0;r<h;r++) for(let i=0;i<w*4;i++)
                    if(out[r*w*4+i]!==data[offset+r*stride*4+i]) probe.mismatches++;
            };
        }"""
    page.add_init_script(init)
    fault = os.getenv("WIMPELTAL_FAIL_PLATE") if mini else None
    if fault:
        assert fault in ("trades", "civic", "blank", "read")
        page.add_init_script("""{
            const proto = CanvasRenderingContext2D.prototype, draw = proto.drawImage;
            proto.drawImage = function(image, ...args) {
                if ("PLATE" === "blank" && image.width === 1254 && this.canvas.width === 836 && !window.plateFailed) {
                    window.plateFailed = true;
                    window.lostCopy = this.canvas;
                    return;
                }
                if ("PLATE" === "read" && image.width === 836 && this.canvas.width === 96 && !window.plateFailed) {
                    window.plateFailed = true;
                    window.lostCopy = image;
                    window.lostPreview = this.canvas;
                    throw new DOMException("simulated icon failure", "InvalidStateError");
                }
                if (image.src?.includes("buildings-PLATE.webp") && this.canvas.width === 1254) {
                    window.plateFailed = true;
                    throw new DOMException("simulated plate failure", "InvalidStateError");
                }
                return draw.call(this, image, ...args);
            };
        }""".replace("PLATE", fault))
    if mini:
        # Simulate a late loss of the three compact building canvases after
        # the WebGL upload. The separately drawn pigs must not mask a blank pen.
        page.add_init_script("""window.addEventListener('wimpeltal-ready', () => {
            const proto = CanvasRenderingContext2D.prototype, draw = proto.drawImage;
            proto.drawImage = function(image,...args) {
                if (image instanceof HTMLCanvasElement && image.width === 836 && image.height === 836) return;
                return draw.call(this,image,...args);
            };
        })""")
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    if page.locator("meta[name=lite-runtime]").count():
        # A package that announces the lite runtime must actually ship it;
        # checked first so the failure names the cause instead of a stalled start.
        lite = page.request.get(url + "lite/_framework/blazor.boot.json")
        assert lite.ok, ("lite runtime announced but lite/ missing", lite.status)
    try:
        page.locator("#front-menu:visible, #startup-error:visible").first.wait_for(timeout=90000)
        assert page.locator("#front-menu").is_visible(), messages[-6:]
    except Exception:
        print(name, cores, errors, page.evaluate("window.tabletProbe"), page.locator("body").inner_text()[:300])
        raise
    def verify_runtime():
        # A release package (build.json written by Publish-Web.ps1) must offer Lite;
        # a plain developer build may lack it, but then it is not a release.
        info = page.request.get(url + "build.json")
        if info.ok and info.json().get("release"):
            assert page.locator("meta[name=lite-runtime]").count(), "release package without lite runtime"
        if page.locator("meta[name=lite-runtime]").count():
            # A package that announces the lite runtime must actually ship it.
            lite = page.request.get(url + "lite/_framework/blazor.boot.json")
            assert lite.ok, ("lite runtime announced but lite/ missing", lite.status)
            native = [s for s in requests if "dotnet.native." in s and s.endswith(".wasm")]
            folder = ("/_framework/tablet/" if page.locator("meta[name=tablet-runtime]").count() and page.evaluate("wimpeltalDevice.ipad") else "/lite/_framework/")
            assert len(native) == 1 and folder in native[0], (folder, native)
            assert any("workers-turn.webp" in s for s in requests) != mini

    # The menu is interactive before the last textures are uploaded.
    # Measure atlas size and memory only after the actual first game frame.
    page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0", timeout=90000)
    verify_runtime()
    if os.getenv("WIMPELTAL_WARM") == "1":
        watch.check("warm")
        requests.clear()
        harness.reload(page)
        page.locator("#front-menu").wait_for(timeout=90000)
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0", timeout=90000)
        print(name, "reload passed", flush=True)
    plate = "civic" if fault in ("blank", "read") else fault
    # With ?diagnose=1 the trace exists on any host and port (formerly only on port 8080).
    trace = page.evaluate("""(JSON.parse(localStorage.getItem('wimpeltal.trace:' +
        new URL('.', document.baseURI).pathname)) || []).slice(-1)[0]?.text ?? null""")
    assert trace is not None or os.environ.get("WIMPELTAL_TEST_PLAIN") == "1", "diagnostics trace missing although ?diagnose=1 is set"
    if trace is not None:
        raw = [line for line in trace.splitlines() if "raw plate " in line]
        if fault:
            assert len(raw) == 1 and "buildings-" + plate + ".webp InvalidStateError" in raw[0], raw
        else:
            assert not raw, raw
        assert "error promise" not in trace, trace[-500:]
    if fault:
        assert page.evaluate("window.plateFailed === true")
        assert len([s for s in requests if "buildings-" + plate + ".webp" in s]) == 1
        if fault in ("blank", "read"):
            assert page.evaluate("lostCopy.width === 0 && lostCopy.height === 0")
        if fault == "read":
            assert page.evaluate("lostPreview.width === 0 && lostPreview.height === 0")
    metrics = page.evaluate("window.tabletProbe")
    if page.locator("meta[name=lite-runtime]").count():
        # A cache hit on reload may skip the network entirely.
        native = [s for s in requests if "dotnet.native." in s and s.endswith(".wasm")]
        assert len(native) <= 1 and all("/lite/_framework/" in s or "/_framework/tablet/" in s for s in native), native
        assert page.evaluate("document.documentElement.dataset.lite === 'true'")
        assert page.evaluate("document.documentElement.dataset.lowBoot === 'true'") == mini
    print(name, cores, metrics, flush=True)
    # The old desktop atlas path grew linear memory to 1.5–2 GiB before play.
    wasm_budget, rgba_budget = BUDGETS[(name, cores)]
    assert 0 < metrics["wasmMiB"] <= wasm_budget, ("WebAssembly memory over budget", metrics, wasm_budget)
    assert 0 < metrics["rgbaMiB"] <= rgba_budget, ("texture memory over budget", metrics, rgba_budget)
    assert 0 < metrics["atlas"] <= (2048 if small_gpu else 4096), metrics
    if small_gpu:
        assert metrics["pages"] >= 2 and metrics["checked"] > 20*1048576 and metrics["mismatches"] == 0, metrics
        assert page.evaluate("""() => {
            const gl = document.querySelector('#game').getContext('webgl2');
            return gl.getParameter(gl.UNPACK_ROW_LENGTH) === 0 && gl.getError() === gl.NO_ERROR;
        }""")
    if start_only:
        watch.check(f"{name} {cores}")
        page.close()
        return
    page.locator("[data-menu=new]").tap()
    page.locator("#touch-start").tap()
    icons = page.locator("#production-guide [data-chain] > span > canvas")
    icons.first.wait_for(state="attached")
    missing = icons.evaluate_all("""icons => icons.filter(icon => {
        const pixels = icon.getContext('2d').getImageData(0,0,icon.width,icon.height).data;
        let solid = 0;
        for(let i=3;i<pixels.length;i+=4) if(pixels[i]>128) solid++;
        return solid < icon.width*icon.height*.06;
    }).map(c=>c.closest('[data-chain]').dataset.chain)""")
    assert not missing, missing
    page.locator("#production-guide header button").tap()
    page.locator("#game-hud").wait_for()
    fast = page.locator("[data-hud=fast]")
    fast.wait_for()
    assert fast.locator("svg").is_visible() and not fast.text_content()
    assert fast.get_attribute("data-factor") == "4"
    fast.tap()
    page.locator('[data-hud=fast][aria-pressed=true]').wait_for()
    page.locator("[data-hud=play]").tap()
    page.locator('[data-hud=play][aria-pressed=true]').wait_for()
    if not android:
        check_ipad(page, name, cores == 6)
    page.locator("[data-hud=stats]").tap()
    page.locator(".game-menu:visible").first.wait_for()
    watch.check(f"{name} {cores}")
    page.close()


if len(sys.argv) < 2:
    harness.fail_usage("tablet_start.py <url|package folder> [chrome|firefox|webkit ...]")
names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
with harness.package_url(sys.argv[1]) as base, sync_playwright() as playwright:
  for name in names:
    with harness.browser(playwright, name) as browser:
        # Repeat cold starts in new contexts to catch intermittent WebKit
        # failures during pose packing, then exercise play and gestures.
        attempts = max(1, int(os.environ.get("WIMPELTAL_COLD_STARTS", "1")))
        for attempt in range(attempts):
            for cores in ((4,) if os.getenv("WIMPELTAL_TEST_ANDROID") == "1" else (4, 6)):
                check(browser, base, name, cores, start_only=attempt < attempts-1)
