"""Normal startup ignores stale crash records and never creates new ones.

    py -X utf8 run_records.py <url|package folder> [chrome|firefox|webkit ...]

Old versions recorded tabs, locks and repeated crashes. Simulate those
records in isolated contexts. Exercise the real menu for saved preferences,
an embedded game, and a context lost while hidden.
"""
import os
import sys
from playwright.sync_api import sync_playwright
import harness

STUB = "window.Blazor={start:()=>new Promise(()=>{})}"
STATE = """() => ({safe: document.documentElement.dataset.safeBoot ?? null,
    reason: document.documentElement.dataset.safeReason ?? null,
    tab: (() => { try { return sessionStorage.getItem('wimpeltal.tab:' + location.pathname); } catch { return 'throws'; } })(),
    records: (() => { try { return Object.keys(localStorage).filter(k => k.startsWith('wimpeltal.run:')); } catch { return 'throws'; } })(),
    safeState: (() => { try { return JSON.parse(localStorage.getItem('wimpeltal.safeStart:' + location.pathname)); } catch { return 'throws'; } })()})"""


def decided(page):
    state = page.evaluate(STATE)
    assert state["safe"] is None and state["reason"] is None, state
    assert page.evaluate("typeof window.wimpeltalRun") == "undefined"
    return state


def stub_page(context, url, init=None):
    page = context.new_page()
    page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(content_type="application/javascript", body=STUB))
    if init:
        page.add_init_script(init)
    page.goto(url, wait_until="domcontentloaded")
    return page


def seed(context, url, script, arg=None):
    """Write storage of the game's origin from a blank same-origin page in a tab of its own."""
    page = context.new_page()
    page.route(url + "seed.html", lambda r: r.fulfill(content_type="text/html", body="<!doctype html><title>seed</title>"))
    page.goto(url + "seed.html")
    page.evaluate(script, arg)
    return page


def game_page(context, url, query=""):
    page = context.new_page()
    page.set_default_timeout(30000)
    page.goto(url + query, wait_until="domcontentloaded")
    page.locator("#front-menu").wait_for(timeout=150000)
    return page


def case_embed(browser, url, name):
    context = browser.new_context(viewport={"width": 1280, "height": 900})
    try:
        host = context.new_page()
        guard = harness.Guard(host)
        host.route(url + "host.html", lambda r: r.fulfill(content_type="text/html", body=
            "<!doctype html><title>office</title><body style='margin:0'>"
            "<div id=slot style='width:1200px;height:800px'></div></body>"))
        host.goto(url + "host.html")
        for round_ in range(3):
            host.evaluate("""src => { const f = document.createElement('iframe'); f.id = 'game';
                f.src = src; f.style.cssText = 'width:1200px;height:800px;border:0';
                document.querySelector('#slot').append(f); }""", url)
            frame = host.frame_locator("#game")
            frame.locator("#front-menu").wait_for(timeout=150000)
            state = host.frames[1].evaluate(STATE)
            assert state["safe"] is None, (name, "embed round", round_, state)
            host.wait_for_timeout(2500)
            host.evaluate("document.querySelector('#game').remove()")
            host.wait_for_timeout(800)
            left = host.evaluate("Object.keys(localStorage).filter(k => k.startsWith('wimpeltal.run:'))")
            assert left == [], (name, "record left after removing the iframe", round_, left)
        guard.check("embed")
        print(name, "embed: three iframe loads, no record left, no safe start", flush=True)
    finally:
        context.close()


def case_duplicate(browser, url, name):
    context = browser.new_context()
    try:
        a = stub_page(context, url)
        sa = decided(a)
        assert sa["tab"] is None and not sa["records"], sa
        # "Duplicate tab": the new tab starts with a copy of A's session storage.
        b = stub_page(context, url, "sessionStorage.setItem('wimpeltal.tab:' + location.pathname, 'copied')")
        sb = decided(b)
        assert sb["tab"] == "copied" and not sb["records"], sb
        print(name, "duplicate: old tab id ignored, no new records", flush=True)
    finally:
        context.close()


def case_twotabs(browser, url, name):
    context = browser.new_context()
    try:
        a = stub_page(context, url)
        decided(a)
        b = stub_page(context, url)
        sb = decided(b)
        assert sb["tab"] is None and not sb["records"], sb
        # Leave the page the way a tab is closed or navigated: Playwright's
        # close() in WebKit skips pagehide, which would look like a killed tab.
        a.goto("about:blank")
        a.close()
        c = stub_page(context, url)
        sc = decided(c)
        assert sc["safe"] is None, (name, "a closed tab counted as died", sc)
        print(name, "two tabs: no safe start", flush=True)
    finally:
        context.close()


LOCK_HOLDER = """name => new Promise(resolve => {
    navigator.locks.request(name, () => { resolve(); return new Promise(() => {}); });
})"""


def case_busy(browser, url, name):
    context = browser.new_context()
    try:
        holder = seed(context, url, """() => {}""")
        path = holder.evaluate("new URL(%r).pathname" % url)
        key = "wimpeltal.run:" + path + ":busy"
        holder.evaluate(LOCK_HOLDER, key)
        holder.evaluate("""([key]) => localStorage.setItem(key, JSON.stringify({t: Date.now() - 60000, p: 'art', h: 0, l: 1}))""", [key])
        page = stub_page(context, url)
        state = decided(page)
        assert state["safe"] is None, (name, "a busy live page counted as died", state)
        assert key in state["records"], state
        print(name, "busy: a live page with a 60 s old heartbeat is alive", flush=True)
    finally:
        context.close()


def case_killed(browser, url, name):
    context = browser.new_context()
    try:
        page = seed(context, url, """() => {}""")
        path = page.evaluate("new URL(%r).pathname" % url)
        # Own record of the page in this tab, killed 0.5 s ago (iOS reloads a
        # crashed tab at once); its lock went with it.
        page.evaluate("""path => {
            sessionStorage.setItem("wimpeltal.tab:" + path, "killed-tab");
            localStorage.setItem("wimpeltal.run:" + path + ":killed-tab", JSON.stringify({t: Date.now() - 500, p: "art", h: 0, l: 1}));
        }""", path)
        page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(content_type="application/javascript", body=STUB))
        page.goto(url, wait_until="domcontentloaded")
        state = decided(page)
        assert state["safeState"] is None and len(state["records"]) == 1, state
        print(name, "killed: stale tab record ignored", flush=True)
    finally:
        context.close()


def died_while_hidden(browser, url, name, record):
    """Like killed, but the record says the page was hidden when it went."""
    context = browser.new_context()
    try:
        page = seed(context, url, """() => {}""")
        path = page.evaluate("new URL(%r).pathname" % url)
        page.evaluate("""([path, record]) => {
            sessionStorage.setItem("wimpeltal.tab:" + path, "killed-tab");
            localStorage.setItem("wimpeltal.run:" + path + ":killed-tab", JSON.stringify(Object.assign({t: Date.now() - 500}, record)));
        }""", [path, record])
        page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(content_type="application/javascript", body=STUB))
        page.goto(url, wait_until="domcontentloaded")
        return page, decided(page)
    finally:
        context.close()


def case_desktop_exit(browser, url, name):
    # Desktop hosts can close without pagehide. Even repeated exits must
    # leave Auto and a saved High alone, including after a package change.
    for phase in ("menu", "game", "boot"):
        _, state = died_while_hidden(browser, url, name, dict(p=phase, h=0, l=1, v="previous"))
        assert state["safe"] is None and state["safeState"] is None, (name, phase, state)
    for phase in ("menu", "game"):
        _, state = died_while_hidden(browser, url, name, dict(p=phase, h=0, l=1))
        assert state["safe"] is None, (name, phase, state)
    context = browser.new_context()
    try:
        page = seed(context, url, "() => {}")
        page.add_init_script("""(() => {
            Object.defineProperty(navigator,"hardwareConcurrency",{value:16});
            Object.defineProperty(navigator,"deviceMemory",{value:8});
            const phase = localStorage.getItem("test.phase");
            if (phase) localStorage.setItem("wimpeltal.run:"+location.pathname+":old",
                JSON.stringify({p:phase,t:Date.now()-30000,h:0,l:1}));
        })()""")
        for phase, preference in (("menu","auto"),("game","high")):
            page.evaluate("phase => localStorage.setItem('test.phase', phase)", phase)
            page.goto(url,wait_until="domcontentloaded")
            page.locator("#front-menu").wait_for(timeout=150000)
            page.locator("[data-menu=options]").click()
            assert page.locator("#game-graphics").input_value()==preference, (preference,decided(page))
            if preference=="auto":
                assert page.locator("#auto-quality").get_attribute("data-level")=="2", (decided(page),page.locator("#auto-quality").get_attribute("data-level"))
                page.locator("#game-graphics").select_option("high")
            assert decided(page)["safeState"] is None, decided(page)
    finally:
        context.close()
    context = browser.new_context(user_agent="Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)",has_touch=True)
    try:
        page = stub_page(context,url,"""localStorage.setItem("wimpeltal.run:"+location.pathname+":old",
            JSON.stringify({p:"game",t:Date.now()-30000,h:0,l:1}))""")
        assert decided(page)["safeState"] is None, decided(page)
    finally:
        context.close()
    print(name, "desktop exit without pagehide passed", flush=True)


def case_hidden_death(browser, url, name):
    # The browser discards hidden pages to free memory (normal on phones):
    # that is not a crash of the game.
    _, state = died_while_hidden(browser, url, name, {"p": "game", "h": 1, "l": 1})
    assert state["safe"] is None and state["safeState"] is None, (name, "a page discarded while hidden counted as died", state)
    print(name, "hidden death: a page that went while hidden is no crash", flush=True)


def case_hidden_crash(browser, url, name):
    _, state = died_while_hidden(browser, url, name, {"p": "game", "h": 1, "l": 1, "f": "c"})
    assert state["safeState"] is None, state
    print(name, "hidden crash: ignored", flush=True)


def case_once(browser, url, name):
    context = browser.new_context()
    try:
        page = stub_page(context, url)
        page.evaluate("window.wimpeltalStartupFailed(new Error('test'))")
        page.locator("#retry-start").wait_for()
        assert not decided(page)["records"]
        page.locator("#retry-start").click()
        page.wait_for_load_state("domcontentloaded")
        assert not decided(page)["records"]
        print(name, "visible failure does not change the next start", flush=True)
    finally:
        context.close()


def case_expiry(browser, url, name):
    context = browser.new_context(viewport={"width": 1280, "height": 840})
    try:
        page = seed(context, url, "() => {}")
        path = page.evaluate("new URL(%r).pathname" % url)
        build = page.evaluate("""url => fetch(url).then(r => r.text()).then(t =>
            /<script[^>]*data-version="([^"]*)"/.exec(t)?.[1] ?? "")""", url)
        page.evaluate("""([path, build]) => {
            localStorage.setItem("wimpeltal.safeStart:" + path, JSON.stringify(
                {v:build,n:4,on:true,sticky:true,t:Date.now(),p:"boot"}));
            localStorage.setItem("wimpeltal.graphics","high");
            sessionStorage.setItem("wimpeltal.graphicsRetry:" + path, String(Date.now()));
            sessionStorage.setItem("wimpeltal.starting:" + path, String(Date.now()));
        }""", [path, build])
        for query in ("", "?lite=1", "?lite=0"):
            page.goto(url + query, wait_until="domcontentloaded")
            page.locator("#front-menu").wait_for(timeout=120000)
            state = decided(page)
            assert not state["records"] and state["safeState"]["n"] == 4, state
            assert page.evaluate("document.documentElement.dataset.lowBoot === 'true'") == (query == "?lite=1")
            page.locator("[data-menu=options]").click()
            assert page.locator("#game-graphics").input_value() == "high"
            assert not page.locator(".safe-start").count()
        print(name, "sticky crash state ignored on normal, forced lite and forced full starts", flush=True)
    finally:
        context.close()


def case_storage(browser, url, name):
    context = browser.new_context()
    context.add_init_script("""(() => { for (const k of ['localStorage','sessionStorage'])
        Object.defineProperty(window, k, {configurable:true, get(){ throw new DOMException('denied','SecurityError'); }}); })()""")
    try:
        for _ in range(2):
            page = stub_page(context, url)
            state = decided(page)
            assert state["safe"] is None, (name, "storage that throws", state)
            page.close()
        print(name, "storage throws: normal start twice", flush=True)
    finally:
        context.close()


def case_hidden(browser, url, name):
    context = browser.new_context(viewport={"width": 1280, "height": 800})
    try:
        page = game_page(context, url)
        page.wait_for_timeout(1000)
        page.evaluate("""() => { Object.defineProperty(document, 'hidden', {configurable:true, get: () => true});
            Object.defineProperty(document, 'visibilityState', {configurable:true, get: () => 'hidden'});
            document.dispatchEvent(new Event('visibilitychange')); }""")
        page.wait_for_timeout(300)
        page.evaluate("document.querySelector('#game').getContext('webgl2').getExtension('WEBGL_lose_context').loseContext()")
        page.wait_for_timeout(1500)
        harness.reload(page)
        page.locator("#front-menu").wait_for(timeout=150000)
        state = page.evaluate(STATE)
        assert state["safe"] is None, (name, "a context lost in the background led to a safe start", state)
        print(name, "hidden: context lost in the background, normal start afterwards", flush=True)
    finally:
        context.close()


CASES = {"embed": case_embed, "duplicate": case_duplicate, "twotabs": case_twotabs, "busy": case_busy,
         "exit": case_desktop_exit, "killed": case_killed, "once": case_once, "expiry": case_expiry, "storage": case_storage,
         "hidden": case_hidden, "hiddendeath": case_hidden_death, "hiddencrash": case_hidden_crash}

if __name__ == "__main__":
    if len(sys.argv) < 2:
        harness.fail_usage("run_records.py <url|package folder> [chrome|firefox|webkit ...]")
    names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
    only = [c for c in os.environ.get("WIMPELTAL_RUN_CASES", "").split(",") if c] or list(CASES)
    failures = []
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                for case in only:
                    try:
                        CASES[case](browser, url, name)
                    except Exception as error:  # report every case, fail at the end
                        failures.append((name, case, repr(error)[:600]))
                        print(name, case, "FAILED", repr(error)[:600], flush=True)
    if failures:
        raise SystemExit(f"{len(failures)} case(s) failed")
    print("run records passed", flush=True)
