"""One device alone: a lost upload reply, or a save and a deletion during an
upload, must never look like a second device. Real endpoint, real IndexedDB."""
from pathlib import Path
import sys
import tempfile
from playwright.sync_api import sync_playwright
import harness

SETUP = """async()=>{
    window.store = await import("./storage.js");
    window.client = await import("./save-sync.js");
    const {recoverySlot} = await import("./recovery.js");
    // A save the service accepts; the minute tells the states apart.
    window.state = minute => new TextEncoder().encode("[game 0]\\n  minute = "+minute+"\\n[map 0]\\n[player 0]\\n");
    window.minute = bytes => bytes && +/minute = (\\d+)/.exec(new TextDecoder().decode(bytes))[1];
    window.write = m => store.withSaves("readwrite",s=>s.put(state(m),"Dorf.save"));
    window.slots = () => store.readSaves(minute);
    window.menu = true;
    window.lose = window.during = null;
    const real = window.fetch;
    window.fetch = async (url,options) => {
        const op = options?.body && JSON.parse(options.body);
        const response = await real(url,options);
        if (op?.op==="put" && op.name===lose) { lose=null; throw new TypeError("reply lost"); }
        if (op?.op==="put" && during) { const act=during; during=null; await act(); }
        return response;
    };
    window.resume = recoverySlot((op,data)=>{
        if (op==="ResumeGame") { window.loaded=minute(data); return true; }
        return state(current);
    }, present=>window.offered=present, ()=>{});
    await resume.init(4);
    client.initSync(()=>{},()=>menu && !resume.current,new Set(),resume);
    await client.syncNow();
}"""

def check(browser, url):
    context = browser.new_context()
    def launch():
        page = context.new_page()
        page.set_default_timeout(15000)
        page.goto(url+"storage.js")
        page.evaluate(SETUP)
        return page
    sync = "async()=>{for(let i=0;i<3;i++) await client.syncNow(); return client.syncStatus()}"
    page = launch()
    page.evaluate("()=>client.connect()")
    page.evaluate("()=>write(1)")
    assert page.evaluate(sync)=="done"

    # Saved again while the first upload was still running.
    page.evaluate("()=>{ menu=false; during=()=>write(3); return write(2); }")
    status = page.evaluate(sync)
    page.evaluate("()=>{ menu=true; }")
    page.evaluate(sync)
    result = page.evaluate("()=>slots()")
    assert result=={"Dorf.save":3} and status=="done", ("saved during upload",status,result)

    # The service stored the upload, the reply got lost, play went on.
    page.evaluate("()=>{ menu=false; lose='Dorf.save'; return write(4); }")
    page.evaluate("()=>client.syncNow()")
    page.evaluate("()=>write(5)")
    status = page.evaluate(sync)
    page.evaluate("()=>{ menu=true; }")
    page.evaluate(sync)
    result = page.evaluate("()=>slots()")
    assert result=={"Dorf.save":5} and status=="done", ("reply lost",status,result)

    # Deleted while its own upload was running: it stays deleted.
    page.evaluate("""()=>{ during=()=>store.withSaves("readwrite",s=>{
        s.delete("Dorf.save"); s.put(Date.now(),["sync-delete","Dorf.save"]); }); return write(6); }""")
    page.evaluate(sync)
    result = page.evaluate("()=>slots()")
    assert result=={}, ("deleted during upload",result)

    # Fortsetzen: lost checkpoint reply, the game goes on, the tab is closed.
    page.evaluate("async()=>{ window.current=10; resume.begin(); await client.syncCurrentGame(); }")
    page.evaluate("async()=>{ lose='@resume'; current=11; await client.syncCurrentGame(); }")
    page.evaluate("async()=>{ current=60; await client.syncCurrentGame(); }")
    page.close()
    page = launch()
    page.evaluate(sync)
    assert page.evaluate("()=>offered && resume.resume()")
    assert page.evaluate("()=>loaded")==60, ("continue",page.evaluate("()=>loaded"))
    assert page.evaluate("()=>slots()")=={}

    # Two devices with real competing edits still keep both versions.
    page.evaluate("async()=>{ resume.finish(); await new Promise(r=>setTimeout(r,100)); await write(20); }")
    page.evaluate(sync)
    other = browser.new_context()
    second = other.new_page()
    second.goto(url+"storage.js")
    second.evaluate(SETUP)
    second.evaluate("pin=>client.connect(pin)",page.evaluate("()=>client.pair()"))
    other.set_offline(True)
    second.evaluate("()=>write(21)")
    second.evaluate("()=>client.syncNow()")
    page.evaluate("()=>write(22)")
    page.evaluate(sync)
    other.set_offline(False)
    second.evaluate(sync)
    page.evaluate(sync)
    for p in (page,second):
        assert sorted(p.evaluate("()=>slots()").values())==[21,22]
    context.close()
    other.close()

names = sys.argv[1:] or ["chrome","firefox"]
with tempfile.TemporaryDirectory() as tmp, sync_playwright() as p:
    for name in names:
        with harness.serve(harness.ROOT/"Wimpeltal.Web/wwwroot",sync_db=Path(tmp)/(name+".db")) as url, harness.browser(p,name) as browser:
            check(browser,url)
            print(name,"lost reply, save and deletion during upload passed")
