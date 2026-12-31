"""Point at the published worker wwwroot and a headless --save-to fixture."""
import sys
import threading
from pathlib import Path

from playwright.sync_api import sync_playwright

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from serve_web import preview

with preview(sys.argv[1]) as server, sync_playwright() as p:
    threading.Thread(target=server.serve_forever, daemon=True).start()
    browser = p.chromium.launch(channel="chrome")
    page = browser.new_page()
    page.on("console", lambda m: print(m.text[:300]) if m.type=="error" else None)
    page.route("**/__fixture", lambda route: route.fulfill(body=Path(sys.argv[2]).read_bytes()))
    page.goto(f"http://127.0.0.1:{server.server_port}/worker.js")
    result = page.evaluate("""async () => {
        const save = await (await fetch("__fixture")).arrayBuffer();
        const worker = new Worker("./worker.js",{type:"module"});
        function receive() {
            return new Promise((resolve,reject)=>{
                const timeout=setTimeout(()=>reject(Error("Worker timeout")),60000);
                worker.onerror=e=>{ clearTimeout(timeout); reject(Error(e.message)); };
                worker.onmessage=e=>{ clearTimeout(timeout); resolve(e.data); };
            });
        }
        const {ready} = await receive();
        worker.postMessage({save},[save]);
        const {time,load}=await receive();
        let buffer=new ArrayBuffer(65536),cpu=0,latency=0,end;
        for(let i=0;i<300;i++) {
            const start=performance.now();
            worker.postMessage({ticks:1,buffer},[buffer]);
            const reply=await receive();
            buffer=reply.buffer;
            if (i>=50) {
                cpu+=reply.cpu;
                latency+=performance.now()-start-reply.cpu;
            }
            end=reply.time;
        }
        worker.terminate();
        return {ready,load,time,end,msPerTick:cpu/250,overhead:latency/250};
    }""")
    assert result["end"] > result["time"], result
    print(result)
    browser.close()
    server.shutdown()
