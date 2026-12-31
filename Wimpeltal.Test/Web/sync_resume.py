"""Exercise interrupted and concurrent Fortsetzen sessions with the real IndexedDB adapter."""
import base64
import gzip
from pathlib import Path
import tempfile
from playwright.sync_api import sync_playwright
import harness

def check(browser):
    def launch(context):
        p=context.new_page()
        p.goto(url+"storage.js")
        p.set_default_timeout(10000)
        p.evaluate("""async()=>{
            window.store = await import("./storage.js");
            window.client = await import("./save-sync.js");
            const {recoverySlot} = await import("./recovery.js");
            window.resume = recoverySlot((op,data)=>{
                if (op==="ResumeGame") { window.loaded=data.length; return true; }
                return window.save;
            }, present=>window.offered=present, ()=>window.bad=true);
            await resume.init(4);
            client.initSync(()=>{},()=>!resume.current,new Set(),resume);
            await client.syncNow();
        }""")
        return p

    def flush(p, version):
        data = gzip.decompress((harness.ROOT/f"Wimpeltal.Test/Fixtures/Saves/format-{version}.save.gz").read_bytes())
        p.evaluate("""async data=>{
            window.save=Uint8Array.from(atob(data),c=>c.charCodeAt(0));
            resume.begin();
            await client.syncCurrentGame();
        }""",base64.b64encode(data).decode())
        return len(data)
    def load(p,size):
        assert p.evaluate("()=>offered && resume.resume()")
        assert p.evaluate("loaded")==size

    x,y=browser.new_context(),browser.new_context()
    a,b=launch(x),launch(y)
    a.evaluate("()=>client.connect()")
    v1=flush(a,1)
    b.evaluate("pin=>client.connect(pin)",a.evaluate("()=>client.pair()"))
    load(b,v1)
    y.set_offline(True)
    v2=flush(b,2)
    b.close()
    v4=flush(a,4)
    a.close()
    y.set_offline(False)
    b=launch(y)
    assert b.evaluate("()=>!!client.credential()")
    assert b.evaluate("async()=>Object.values(await store.readSaves(v=>v.length))")==[v2]
    load(b,v4)
    b.evaluate("""async()=>{
        resume.finish();
        await new Promise(resolve=>setTimeout(resolve,100));
        await client.syncNow();
    }""")
    a=launch(x)
    assert not a.evaluate("offered")
    assert a.evaluate("async()=>Object.values(await store.readSaves(v=>v.length))")==[v2]
    x.close()
    y.close()

with tempfile.TemporaryDirectory() as tmp, harness.serve(harness.ROOT/"Wimpeltal.Web/wwwroot",sync_db=Path(tmp)/"sync.db") as url, sync_playwright() as p:
    for name in ("chrome","firefox"):
        with harness.browser(p,name) as browser:
            check(browser)
            print(name,"resume offline, branch recovery, finish passed")

