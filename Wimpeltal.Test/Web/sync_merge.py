"""Exercise sync logic against the real Python endpoint with isolated device storage."""
import base64
import gzip
from pathlib import Path
import tempfile
from playwright.sync_api import sync_playwright
import harness

def check(browser):
    def device():
        page = browser.new_page()
        page.goto(url+"storage.js")
        page.evaluate("""async()=>{
            window.store = await import("./storage.js");
            window.client = await import("./save-sync.js");
            client.initSync(()=>{},()=>true,new Set());
        }""")
        return page

    def write(page,version):
        data = gzip.decompress((harness.ROOT/f"Wimpeltal.Test/Fixtures/Saves/format-{version}.save.gz").read_bytes())
        page.evaluate("""async data=>store.withSaves("readwrite",s=>
            s.put(Uint8Array.from(atob(data),c=>c.charCodeAt(0)),"Ort.save"))""",base64.b64encode(data).decode())
        return len(data)

    def slots(page):
        return page.evaluate("()=>store.readSaves(b=>b.length)")
    def sync(page):
        return page.evaluate("async()=>{await client.syncNow();return client.syncStatus()}")

    a, b = device(),device()
    v1 = write(a,1)
    a.evaluate("()=>client.connect()")
    pin = a.evaluate("()=>client.pair()")
    b.evaluate("pin=>client.connect(pin)",pin)
    assert slots(b)=={"Ort.save":v1}
    b.context.set_offline(True)
    v2 = write(b,2)
    assert sync(b)=="offline"
    v3 = write(a,3)
    assert sync(a)=="done"
    b.context.set_offline(False)
    sync(b)
    sync(a)
    assert slots(a)==slots(b) and sorted(slots(a).values())==sorted([v2,v3])
    a.evaluate("""()=>store.withSaves("readwrite",s=>{
        s.delete('Ort.save'); s.put(Date.now(),["sync-delete","Ort.save"]);
    })""")
    sync(a)
    sync(b)
    assert slots(a)==slots(b) and list(slots(a).values())==[v2]
    # A newer offline save must win by its creation time in both directions.
    def save(page, version, moment):
        data = gzip.decompress((harness.ROOT/f"Wimpeltal.Test/Fixtures/Saves/format-{version}.save.gz").read_bytes())
        assert page.evaluate("""async ([data,time])=>{
            const bytes=Uint8Array.from(atob(data),c=>c.charCodeAt(0));
            const name="Furt.save", current=(await store.readSaves(b=>b))[name];
            if(!await store.commitSave(name,bytes,current,new Set(),time)) throw Error("commit");
            return client.syncSaved(name,bytes);
        }""",[base64.b64encode(data).decode(),moment]) == page.evaluate("navigator.onLine")
        return len(data)

    before = slots(a)
    clock = a.evaluate("Date.now()-60000")
    save(a, 1, clock)
    sync(b)
    for offset, local, remote, latest in [(1000,3,2,3),(2000,1,2,2)]:
        b.context.set_offline(True)
        save(b, local, clock+offset+local)
        save(a, remote, clock+offset+remote)
        b.context.set_offline(False)
        sync(b)
        sync(a)
        assert slots(a)==slots(b)=={**before, "Furt.save":{2:v2,3:v3}[latest]}, (slots(a),slots(b))
    a.close()
    b.close()

with tempfile.TemporaryDirectory() as tmp, harness.serve(harness.ROOT/"Wimpeltal.Web/wwwroot",sync_db=Path(tmp)/"sync.db") as url, sync_playwright() as p:
    for name in ("chrome","firefox"):
        with harness.browser(p,name) as browser:
            check(browser)
            print(name,"latest named saves, offline conflict and deletion passed")

