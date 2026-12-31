"""Verify the actual save notifications against a disposable local sync service."""
from pathlib import Path
import sys
import tempfile
from playwright.sync_api import sync_playwright
import harness


def check(browser, url):
    ctx = browser.new_context(viewport={"width":390, "height":844}, has_touch=True,
                              is_mobile=True, locale="de-CH", service_workers="allow")
    ctx.add_init_script("localStorage.setItem('wimpeltal.productionGuideSeen','1')")
    page = ctx.new_page()
    page.set_default_timeout(20000)
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    page.locator("#front-menu").wait_for(timeout=90000)
    page.evaluate("""async()=>{
        window.client=await import("./save-sync.js");
        await client.connect();
    }""")
    page.locator("html[data-offline=ready]").wait_for(state="attached", timeout=180000)
    page.locator("[data-menu=new]").tap()
    page.locator("#touch-start").tap()
    try:
        page.locator("[data-hud=game]").wait_for(timeout=40000)
    except Exception:
        print(page.locator("body").inner_text()[-500:])
        raise
    for online, name in [(True,"Tal"),(False,"Berg")]:
        ctx.set_offline(not online)
        page.locator("[data-hud=game]").tap()
        page.locator("[data-hub=game] [data-action=ShowSave]").tap()
        page.locator("#slot-name").fill(name)
        page.locator("#slot-write").tap()
        page.locator("[data-hub=save]").wait_for(state="hidden")
        message = "Spielstand lokal und in der Cloud gespeichert" if online else "Spielstand lokal gespeichert"
        try:
            page.wait_for_function("msg=>document.querySelector('#save-status').textContent===msg", arg=message)
        except Exception:
            print(page.evaluate("client.syncStatus()"),page.locator("body").inner_text()[-300:])
            raise
        assert page.evaluate("""async name=>{
            const store=await import("./storage.js");
            return (await store.readSaves(b=>b.length))[name+".save"]>0;
        }""",name)
        if not online:
            page.wait_for_function("()=>client.syncStatus()==='offline'")
            assert page.locator("#save-status").text_content() == message
    # After an offline restart, the named slot must still be playable.
    ctx.new_cdp_session(page).send("Network.clearBrowserCache")
    page.reload(wait_until="domcontentloaded")
    page.locator("#front-menu [data-menu=load]").tap(timeout=90000)
    page.locator('[data-slot="Berg"]').tap(timeout=60000)
    page.locator("[data-hud=game]").wait_for(timeout=40000)
    assert not page.evaluate("navigator.onLine")
    page.evaluate("async()=>{window.client=await import('./save-sync.js')}")
    ctx.set_offline(False)
    page.wait_for_function("()=>['done','partial'].includes(client.syncStatus())")
    assert page.evaluate("()=>client.syncStatus()") in ("done","partial")
    pin = page.evaluate("()=>client.pair()")
    other = browser.new_page()
    other.goto(url+"storage.js")
    assert other.evaluate("""async pin=>{
        const client=await import("./save-sync.js"), store=await import("./storage.js");
        client.initSync(()=>{},()=>true,new Set());
        await client.connect(pin);
        return Object.keys(await store.readSaves(b=>b.length)).sort();
    }""",pin)==["Berg.save","Tal.save"]
    other.close()
    ctx.close()


with tempfile.TemporaryDirectory() as tmp, harness.serve(Path(sys.argv[1]),sync_db=Path(tmp)/"sync.db") as url, sync_playwright() as p:
    with harness.browser(p,"chrome") as browser:
        check(browser,url)
        print("chrome local and cloud confirmations, offline save and reconnection passed")
