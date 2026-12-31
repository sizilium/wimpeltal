"""Run against a published directory and a --save-to fixture, never a user profile."""
import argparse
import json
import sys
import threading
import time
from pathlib import Path

from playwright.sync_api import sync_playwright

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from functools import partial
from serve_web import Handler, Server
import harness

# Memory budgets in MiB per profile, checked with --budget after the frame benchmark.
# heap = peak WebAssembly linear memory, rgba = cumulative RGBA texture definitions
# (width x height x 4), both as printed in the last line of this script.
# Values: measured on the 2.3.76 package with the format-1 fixture
# (Wimpeltal.Test/Fixtures/Saves/format-1.save.gz, gunzipped) on 2026-12-15,
# plus about 25 %. A regression of that size, and certainly a doubling, fails.
# Re-measure and change on purpose when a change is meant to cost memory.
BUDGETS = {
    # profile: (heap MiB, rgba MiB)   measured 2.3.76: heap / rgba
    # Same memory ceiling as the six-core tablet in tablet_start.py.
    "chrome-medium": (360, 185),
    "firefox-medium": (360, 185),
    "chrome-high": (620, 395),     # 494.8 / 315.1
    "chrome-weak": (300, 68),      # 238.5 / 54.0
    "firefox-high": (620, 395),    # 494.8 / 315.1
    "firefox-weak": (300, 68),     # 238.5 / 54.0
}


class ReleaseHandler(Handler):
    def send_head(self):
        path = Path(self.translate_path(self.path))
        encoded = Path(str(path) + ".br")
        if ("br" not in self.headers.get("Accept-Encoding", "") or "Range" in self.headers
                or not path.is_file() or not encoded.is_file()):
            return super().send_head()
        self.remaining = None
        self.send_response(200)
        self.send_header("Content-Type", self.guess_type(str(path)))
        self.send_header("Content-Encoding", "br")
        self.send_header("Vary", "Accept-Encoding")
        self.send_header("Content-Length", str(encoded.stat().st_size))
        self.end_headers()
        return encoded.open("rb")




parser = argparse.ArgumentParser()
parser.add_argument("web")
parser.add_argument("save", type=Path)
parser.add_argument("--check-cache", action="store_true")
parser.add_argument("--check-resident", action="store_true",
                    help="Verify reuse of non-terrain instance buffers on a populated map")
devices = parser.add_mutually_exclusive_group()
devices.add_argument("--weak", action="store_true")
devices.add_argument("--android-2048", action="store_true",
                     help="Two-core Android tablet with a 2048-pixel WebGL texture limit")
devices.add_argument("--medium-phone", action="store_true",
                     help="402 x 874 touch screen, DPR 3, six cores, unknown RAM (emulation only)")
parser.add_argument("--process-memory", action="store_true",
                    help="Also sample private renderer and GPU memory via Chrome CDP and psutil")
parser.add_argument("--firefox", action="store_true")
parser.add_argument("--budget", action="store_true",
                    help="Fail when peak WASM memory or RGBA texture memory exceeds the profile budget")
parser.add_argument("--frames", default=100, type=int)
parser.add_argument("--boost-seconds", type=int, default=0,
                    help="Exercise fast-forward and camera motion before the frame benchmark")
parser.add_argument("--screens", type=Path)
parser.add_argument("--checkpoint-samples", type=int, default=0,
                    help="Time the synchronous part of N recovery checkpoints (engine snapshot and IndexedDB put)")
parser.add_argument("--throttle", type=float, default=0,
                    help="Chrome CPU throttling rate for the checkpoint samples (emulation, e.g. 4 or 6)")
parser.add_argument("--resave-sha", action="store_true",
                    help="Only load the save from the menu and print the SHA-256 of the engine's immediate checkpoint bytes")
parser.add_argument("--slots", type=int, default=1,
                    help="Populate the temporary profile with multiple independent copies of the save")
parser.add_argument("--graphics", choices=["low", "medium", "high"],
                    help="Simulate a manual graphics choice on the selected device")
args = parser.parse_args()
if args.graphics and args.budget:
    parser.error("The profile budgets apply to the default graphics choice only")
args.weak = args.weak or args.android_2048
if not 1 <= args.slots <= 100:
    parser.error("Use 1 to 100 temporary save slots")
if args.frames < 50:
    parser.error("Use at least 50 frames for a complete camera sample.")
server = Server(("127.0.0.1", 0), partial(ReleaseHandler, directory=args.web))
threading.Thread(target=server.serve_forever, daemon=True).start()
url = f"http://127.0.0.1:{server.server_port}/"
with sync_playwright() as p:
    kind, options = harness.engine(p, "firefox" if args.firefox else "chrome")
    browser = kind.launch(**options)
    page = browser.new_page(has_touch=args.weak or args.medium_phone, locale="de-CH",
        user_agent="Mozilla/5.0 (Linux; Android 8.1; Tablet) AppleWebKit/537.36 Chrome/119" if args.android_2048 else
                   "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148 Safari/604.1"
                   if args.medium_phone else None,
        device_scale_factor=3 if args.medium_phone else 1,
        viewport={"width":1024,"height":768} if args.android_2048 else
                 {"width":402,"height":874} if args.medium_phone else
                 {"width":390,"height":844} if args.weak else {"width":960,"height":640})
    harness.use_mill(page)
    # Total renderer CPU time across threads is a load proxy, not battery power.
    cdp = None if args.firefox else browser.new_browser_cdp_session()
    def process_memory(label):
        if not args.process_memory:
            return
        if not cdp:
            parser.error("--process-memory requires Chrome")
        import psutil
        totals = {"renderer": 0, "GPU": 0}
        for proc in cdp.send("SystemInfo.getProcessInfo")["processInfo"]:
            if proc["type"] not in totals:
                continue
            try:
                totals[proc["type"]] += psutil.Process(proc["id"]).memory_full_info().uss
            except psutil.NoSuchProcess:
                continue
        print("Private MiB", label, {k: round(v / 1048576, 1) for k,v in totals.items()}, flush=True)

    def renderer_cpu():
        if cdp:
            return sum(s["cpuTime"] for s in cdp.send("SystemInfo.getProcessInfo")["processInfo"]
                       if s["type"] == "renderer")
        return 0
    page.set_default_timeout(90000)
    watch = harness.Guard(page)
    if args.weak:
        page.add_init_script("""Object.defineProperty(navigator, 'deviceMemory', {value:2});
            Object.defineProperty(navigator, 'hardwareConcurrency', {value:2});""")
    if args.android_2048:
        page.add_init_script("""{
            const api = WebGL2RenderingContext.prototype, query = api.getParameter;
            api.getParameter = function(key) {
                return key === this.MAX_TEXTURE_SIZE ? 2048 : query.call(this,key);
            };
            for (const method of ["texImage3D","texStorage3D"]) {
                const original = api[method];
                api[method] = function(target,level,format,w,h,n) {
                    if (w>2048 || h>2048) throw Error("Oversized texture page");
                    rgbaMiB += w*h*n/262144;
                    if (atlasLog.length<64) atlasLog.push([w,h,peakHeapMiB,n]);
                    return original.apply(this,arguments);
                };
            }
        }""")
    if args.medium_phone:
        page.add_init_script("""Object.defineProperty(navigator, 'deviceMemory', {value:undefined});
            Object.defineProperty(navigator, 'hardwareConcurrency', {value:6});""")
    page.route("**/__fixture", lambda route: route.fulfill(body=args.save.read_bytes()))
    page.goto(url+"game-config.json")  # Firefox downloads a .webmanifest instead of opening it
    page.evaluate("""async ([graphics, slots]) => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics", graphics);
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite",store=>{
            store.put(save, "Fixture.save");
            for (let n=1; n<slots; n++) store.put(save, "Fixture-"+n+".save");
        });
    }""",[args.graphics or ("auto" if args.weak or args.medium_phone else "high"),args.slots])
    page.add_init_script("""performance.setResourceTimingBufferSize(2000);
        window.peakHeapMiB = 0;
        const gl=WebGL2RenderingContext.prototype, upload=gl.bufferData;
        window.current=null;
        const bind = gl.bindVertexArray, draw = gl.drawArraysInstanced;
        const resident = new WeakSet();
        let vao, changed;
        gl.bindVertexArray = function(value) {
            vao = value;
            changed = false;
            return bind.apply(this,arguments);
        };
        gl.drawArraysInstanced = function(mode,first,count,instances) {
            if (window.current && !changed && resident.has(vao)) current.reused += instances * 64;
            return draw.apply(this,arguments);
        };
        gl.bufferData = function(target,data,usage,start,length) {
            if(target===this.ARRAY_BUFFER && ArrayBuffer.isView(data)) {
                const bytes = length ? length*data.BYTES_PER_ELEMENT : data.byteLength;
                if (window.current) current.bytes+=bytes;
                if (usage===this.DYNAMIC_DRAW && vao) {
                    resident.add(vao);
                    changed = true;
                }
                if(window.current && usage===this.STATIC_DRAW) current.terrain+=bytes;
            }
            return upload.apply(this,arguments);
        };

        const grow = WebAssembly.Memory.prototype.grow;
        WebAssembly.Memory.prototype.grow = function(...args) {
            const result = grow.apply(this, args);
            peakHeapMiB = Math.max(peakHeapMiB, this.buffer.byteLength / 1048576);
            return result;
        };
        window.rgbaMiB = 0;
        window.atlasLog = [];
        const image = WebGL2RenderingContext.prototype.texImage2D;
        WebGL2RenderingContext.prototype.texImage2D = function(...args) {
            if (args.length === 9 && args[6] === this.RGBA && args[7] === this.UNSIGNED_BYTE)
            {
                rgbaMiB += args[3] * args[4] / 262144;
                if (atlasLog.length < 64) atlasLog.push([args[3], args[4], peakHeapMiB]);
            }
            return image.apply(this, args);
        };""")
    start = time.perf_counter()
    page.goto(url,wait_until="domcontentloaded")
    page.locator("#front-menu [data-menu=load]").wait_for()
    print("ResourceTiming body bytes", page.evaluate("""() => {
        const resources=performance.getEntriesByType("resource");
        return ["encodedBodySize","decodedBodySize"].map(
            key => resources.reduce((total,r)=>total+r[key],0));
    }"""))
    process_memory("menu")
    print("menu seconds",round(time.perf_counter()-start,2),flush=True)
    if args.resave_sha:
        # F5 (2.3.77): the checkpoint writer must give the same bytes as
        # before. Load the save and take the snapshot in the same task, before
        # any frame can advance the game, then hash it in the page.
        result = page.evaluate("""async () => {
            const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
            if (!DotNet.invokeMethod("Wimpeltal.Web", "ResumeGame", save)) throw Error("ResumeGame refused the save");
            const t0 = performance.now();
            const bytes = DotNet.invokeMethod("Wimpeltal.Web", "RecoverySnapshot");
            const ms = performance.now() - t0;
            if (!bytes || !bytes.length) throw Error("no recovery snapshot (needs a human player outside the tutorial)");
            const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
            return [bytes.length, [...digest].map(b => b.toString(16).padStart(2, "0")).join(""), ms];
        }""")
        print(json.dumps(dict(resave=dict(bytes=result[0], sha256=result[1], firstSnapshotMs=round(result[2], 1)))), flush=True)
        browser.close()
        sys.exit(0)
    page.locator("#front-menu [data-menu=load]").click()
    page.locator('[data-slot="Fixture"]').wait_for()
    assert page.locator('[data-slot^="Fixture"]').count() == args.slots
    page.locator('[data-slot="Fixture"]').click()
    page.locator("#game-hud").wait_for()
    page.wait_for_timeout(2000)
    print("running",page.locator("#game-hud").inner_text().replace("\n"," "),flush=True)
    process_memory("loaded")
    if args.checkpoint_samples:
        # F5 (2.3.77): recovery.js calls RecoverySnapshot inside the frame
        # callback. This is the stall one checkpoint adds to that frame.
        throttle = None
        if args.throttle:
            if not cdp:
                parser.error("--throttle requires Chrome")
            throttle = page.context.new_cdp_session(page)
            throttle.send("Emulation.setCPUThrottlingRate", {"rate": args.throttle})
        samples = page.evaluate("""async (n) => {
            const db = await new Promise((res, rej) => { const r = indexedDB.open("performance-scratch", 1);
                r.onupgradeneeded = () => r.result.createObjectStore("game");
                r.onsuccess = () => res(r.result); r.onerror = () => rej(r.error); });
            const rows = [];
            for (let i = 0; i < n; i++) {
                await new Promise(r => setTimeout(r, 300));
                const t0 = performance.now();
                const bytes = DotNet.invokeMethod("Wimpeltal.Web", "RecoverySnapshot");
                const t1 = performance.now();
                if (!bytes || !bytes.length) throw Error("no recovery snapshot (needs a human player outside the tutorial)");
                const tx = db.transaction("game", "readwrite");
                tx.objectStore("game").put(bytes, "snapshot");
                const t2 = performance.now();
                await new Promise(r => tx.oncomplete = r);
                rows.push([t1 - t0, t2 - t1, bytes.length]);
            }
            db.close();
            return rows;
        }""", args.checkpoint_samples)
        if throttle:
            throttle.send("Emulation.setCPUThrottlingRate", {"rate": 1})
            throttle.detach()
        snap = sorted(r[0] for r in samples)
        put = sorted(r[1] for r in samples)
        print(json.dumps(dict(checkpoint=dict(throttle=args.throttle or 1, bytes=samples[0][2],
              snapshotMedianMs=round(snap[len(snap) // 2], 1), snapshotMaxMs=round(snap[-1], 1),
              putMedianMs=round(put[len(put) // 2], 1)))), flush=True)
    if args.boost_seconds:
        boost = page.locator("[data-hud=fast]")
        boost.click()
        page.locator('[data-hud=fast][aria-pressed=true]').wait_for()
        # A GC stall could freeze the entire WASM thread after only a few pans.
        # Check simulation progress via a bounded DOM wait on each sample.
        clock = page.locator("#game-hud time").first
        last = clock.text_content(timeout=10000)
        for step in range(0, args.boost_seconds, 3):
            page.wait_for_timeout(1000 * min(3, args.boost_seconds - step))
            now = clock.text_content(timeout=10000)
            assert now != last, ("simulation stalled", now, step)
            last = now
            if step % 15 == 12:
                process_memory(step + 3)
            print("boost", now, "WASM MiB", page.evaluate("peakHeapMiB"), flush=True)
            page.evaluate("n=>DotNet.invokeMethod('Wimpeltal.Web','TouchPan',n%2?95:-75,34)",step)
        page.locator("[data-hud=play]").click()
        page.locator('[data-hud=play][aria-pressed=true]').wait_for()
    if args.screens:
        args.screens.mkdir(exist_ok=True,parents=True)
    page.evaluate("""() => {
        const original = DotNet.invokeMethod;
        DotNet.invokeMethod = function(app,name,...params) {
            if(name!=="Frame" || !window.batch || batch.rows.length>=batch.limit)
                return original.call(this,app,name,...params);
            const start=performance.now();
            window.current={quality:params[0],bytes:0,reused:0,terrain:0,time:start};
            if((batch.dx || batch.dy) && !original.call(this,app,"TouchPan",batch.dx,batch.dy))
                throw Error("camera refused motion");
            const result=original.call(this,app,name,...params);
            current.ms=performance.now()-start;
            batch.rows.push(current);
            window.current=null;
            return result;
        };
    }""")
    for label,dx,dy in [("stationary",0,0),("pan",3,0),("reverse",-3,0),("diagonal",1.5,2.25)]:
        if label == "diagonal":
            page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','TouchZoom',480,320,480,320,1.173)")
        cpu_start = renderer_cpu()
        wall_start = time.perf_counter()
        page.evaluate("([dx,dy,n])=>{window.batch={rows:[],dx,dy,limit:n}}",[dx,dy,args.frames])
        page.wait_for_function("batch.rows.length>=batch.limit")
        duration = time.perf_counter() - wall_start
        cpu = round((renderer_cpu() - cpu_start) * 1000 / duration, 1) if cdp else None
        rows = page.evaluate("batch.rows")
        expected = ["low", "medium", "high"].index(args.graphics) if args.graphics else (
            0 if args.weak else 1 if args.medium_phone else 2)
        assert all(r["quality"] == expected for r in rows)
        if args.check_cache and label != "stationary":
            assert 0 < sum(r["terrain"] > 0 for r in rows) < args.frames // 2, label
        if args.check_resident and label == "stationary":
            assert any(r["reused"] for r in rows), "No resident sprite batches reused"
        if args.screens:
            page.screenshot(path=args.screens/f"{label}.png")
        def mean(key):
            return round(sum(row[key] for row in rows)/len(rows),2)
        elapsed = rows[-1]["time"]-rows[0]["time"]
        intervals = sorted(b["time"] - a["time"] for a, b in zip(rows, rows[1:]))
        print(json.dumps(dict(scene=label,rendererCpuMsPerSecond=cpu,quality=mean("quality"),ms=mean("ms"),
              p95=round(sorted(r["ms"] for r in rows)[int(.95*len(rows))],2),
              intervalP95=round(intervals[int(.95 * len(intervals))], 2),
              fps=round(1000*(len(rows)-1)/elapsed,2),bytes=mean("bytes"),reused=mean("reused"),terrain=mean("terrain"),
              uploads=sum(r["terrain"]>0 for r in rows))),flush=True)
    process_memory("end")
    print("Atlas dimensions and WASM MiB", page.evaluate("atlasLog"), flush=True)
    heap, rgba = page.evaluate("[peakHeapMiB,rgbaMiB]")
    print("Observed WASM growth peak and cumulative RGBA texture definitions (MiB)", [heap, rgba])
    profile = ("firefox" if args.firefox else "chrome") + ("-weak" if args.weak else "-medium" if args.medium_phone else "-high")
    if args.budget:
        heap_budget, rgba_budget = BUDGETS[profile]
        assert heap_budget and rgba_budget, f"no budget recorded for {profile}"
        print("budget", profile, {"heap": [round(heap, 1), heap_budget], "rgba": [round(rgba, 1), rgba_budget]}, flush=True)
        assert 0 < heap <= heap_budget, ("WASM memory over budget", profile, heap, heap_budget)
        assert 0 < rgba <= rgba_budget, ("RGBA texture memory over budget", profile, rgba, rgba_budget)
    watch.check(profile)
    browser.close()
server.shutdown()
