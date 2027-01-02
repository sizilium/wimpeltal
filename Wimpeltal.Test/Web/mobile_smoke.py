"""Touchscreen regression checks with disposable Playwright browser contexts."""
import os
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
from mobile_audio import observe_audio, check_volume_controls
from mail_hud import check_mail, check_mail_position
from touch_gestures import make_swipe
import harness

if len(sys.argv) < 3:
    harness.fail_usage("mobile_smoke.py <url|package folder> <screenshot folder> [chrome|firefox ...]")
url, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
# The phone checks run in any of the six languages. German keeps the exact
# text assertions; the other languages check the same layout rules (wrapping,
# overflow, touch sizes) with their own, often longer, texts.
LANG = os.environ.get("WIMPELTAL_TEST_LANGUAGE", "de")
LOCALES = {"de": "de-CH", "en": "en-GB", "it": "it-IT", "fr": "fr-FR", "es": "es-ES", "nl": "nl-NL"}
if LANG not in LOCALES:
    harness.fail_usage(f"WIMPELTAL_TEST_LANGUAGE={LANG!r}; expected one of {', '.join(LOCALES)}")
LOCALE = LOCALES[LANG]
GERMAN = LANG == "de"
FLAG = {"de": "Fahne", "en": "flag", "it": "bandiera", "fr": "drapeau", "es": "bandera", "nl": "vlag"}[LANG]


def check_phone_help(browser, name):
    safari = "Mozilla/5.0 (iPhone; CPU iPhone OS 26_0 like Mac OS X) AppleWebKit/605.1.15 Version/26.0 Mobile/15E148 Safari/604.1"
    for profile, agent in [("safari", safari), ("installed", safari),
                           ("ios-chrome", safari.replace("Version/", "CriOS/")),
                           ("ipad", safari.replace("iPhone", "iPad"))]:
        page = browser.new_page(has_touch=True, viewport={"width":390,"height":844},
                                user_agent=agent, locale="de-CH")
        if profile == "installed":
            page.add_init_script("""Object.defineProperty(navigator,'standalone',{value:true});
                const OriginalContext = window.AudioContext;
                window.AudioContext = class extends OriginalContext {
                    constructor(...args) { super(...args); window.gameSound = this; }
                };""")
        page.goto(url,wait_until="domcontentloaded")
        q = page.locator
        q("#front-menu").wait_for(timeout=90000)
        hint = q(".iphone-tip")
        assert hint.is_visible() == (profile == "safari"), profile
        if profile in ("installed", "safari"):
            page.evaluate("() => { window.closeCalls = 0; window.close = () => ++window.closeCalls; }")
            q("[data-menu=quit]").tap()
            note = q("#quit-note")
            note.wait_for()
            assert page.evaluate("window.closeCalls === 1")
            text = note.inner_text()
            if profile == "installed":
                assert "App-Übersicht" in text and "Tab" not in text, text
                # Finishing startup and returning to the foreground must not wake the game.
                page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length", timeout=90000)
                page.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
                page.wait_for_timeout(350)
                assert not q("#valley-life").count()
                assert page.evaluate("window.gameSound?.state !== 'running'")
                page.screenshot(path=out / f"{name}-installed-quit.png")
                page.set_viewport_size({"width":568,"height":320})
                assert note.evaluate("""n => {
                    const box = n.getBoundingClientRect();
                    return box.top >= 0 && box.bottom <= document.querySelector('.game-credits').getBoundingClientRect().top;
                }""")
                page.set_viewport_size({"width":390,"height":844})
            else:
                assert "Tab" in text, text
            note.locator("button").tap()
            if profile == "installed":
                page.wait_for_function("window.gameSound?.state === 'running'")
                q("[data-menu=quit]").tap()
                page.wait_for_function("gameSound.state === 'suspended'")
                assert page.evaluate("window.closeCalls === 2")
                page.keyboard.press("Escape")
                page.wait_for_function("gameSound.state === 'running'")
        q("[data-menu=options]").tap()
        q("#game-volume").wait_for()
        guide = q(".iphone-guide")
        assert guide.is_visible() == (profile == "safari"), profile
        assert q(".ipad-install").is_visible() == (profile == "ipad")
        if profile == "safari":
            assert guide.evaluate("g => g.open")
            assert guide.locator("summary").inner_text() == "Im Vollbild spielen"
            assert guide.locator("li").count() == 3
            for width,height in ((568,320),(320,568)):
                page.set_viewport_size({"width":width,"height":height})
                assert guide.evaluate("g => g.scrollWidth <= g.clientWidth+1")
                guide.locator("summary").tap()
                guide.locator("summary").tap()
            guide.locator("button").tap()
            assert not guide.evaluate("g => g.open")
            q(".game-options .hub-close").tap()
            harness.reload(page)
            q("#front-menu").wait_for(timeout=90000)
            assert not hint.is_visible()
            q("[data-menu=options]").tap()
            guide.wait_for()
            assert not guide.evaluate("g => g.open")
            guide.locator("summary").tap()
            assert guide.locator("li").first.is_visible()
        page.close()
        print(name,profile,"passed",flush=True)


def check_coop_lobby(page, name):
    """Switch modes and rotate while a real private lobby is open."""
    from multi_four import exchange
    from playwright.sync_api import expect
    q = page.locator
    q("#mp-open").tap()
    exchange(page, "host", q("#mp-create").tap)
    exchange(page, "configure", q("#mp-coop").tap)
    expect(q("#mp-ai")).to_be_disabled()
    expect(q("#mp-map")).to_have_value("5")
    exchange(page, "configure", lambda: q("#mp-map").select_option("6"))
    exchange(page, "configure", lambda: q("#mp-humans").select_option("3"))
    expect(q("#mp-ai")).to_have_value("3")
    expect(q("#mp-map")).to_be_enabled()
    expect(q("#mp-map option")).to_have_count(3)
    expect(q("#mp-players button")).to_have_count(6)
    for width, height in ((320, 568), (568, 320)):
        page.set_viewport_size(dict(width=width, height=height))
        q("#mp-players button").last.tap()
        expect(q("#mp-skill")).to_be_enabled()
        assert q("#mp-panel").evaluate("p=>p.scrollWidth<=p.clientWidth+1")
        assert q("#mp-mode button").evaluate_all("buttons=>buttons.every(b=>b.getBoundingClientRect().height>=44)")
        page.screenshot(path=out / f"{name}-coop-{width}.png", mask=[q("#mp-share")])
    exchange(page, "configure", q("#mp-classic").tap)
    expect(q("#mp-players button")).to_have_count(4)
    expect(q("#mp-ai")).to_have_value("1")
    expect(q("#mp-map")).to_have_value("5")
    exchange(page, "leave", q("#mp-close").tap)
    q("#mp-overlay").wait_for(state="hidden")


def check_sync(browser, name):
    import base64
    import gzip
    def device(seed=False):
        page = browser.new_page(has_touch=True, viewport={"width":390,"height":844}, locale="de-CH")
        page.set_default_timeout(15000)
        page.goto(url+"LICENSE.txt")
        if seed:
            data = gzip.decompress((harness.ROOT / "Wimpeltal.Test/Fixtures/Saves/format-3.save.gz").read_bytes())
            page.evaluate("""async data=>{
                const {withSaves}=await import('./storage.js');
                await withSaves('readwrite',s=>s.add(Uint8Array.from(atob(data),c=>c.charCodeAt(0)),'Wiese.save'));
                const req=indexedDB.open("wimpeltal.campaign");
                req.onupgradeneeded=()=>req.result.createObjectStore("progress");
                const db=await new Promise(resolve=>req.onsuccess=()=>resolve(req.result));
                const tx=db.transaction("progress","readwrite"), progress=tx.objectStore("progress");
                progress.put(8,"unlocked");
                progress.put({won:true,best:155,pennants:2},"mission:7");
                await new Promise(resolve=>tx.oncomplete=resolve);
                db.close();
            }""", base64.b64encode(data).decode())
        page.goto(url,wait_until="domcontentloaded")
        q = page.locator
        q("#front-menu").wait_for(timeout=90000)
        assert q("#mp-open").is_hidden()
        q("[data-menu=profile]").tap()
        q(".game-profile").wait_for()
        if seed:
            q("#profile-name").fill("Rösli ÄÖÜ éñ")
            from keyboard_viewport import check_keyboard
            check_keyboard(page, "#profile-name")
            q(".avatar-picker button").last.tap()
        return page, q
    a, qa = device(True)
    qa(".save-sync").scroll_into_view_if_needed()
    a.screenshot(path=str(out / (name+"-sync.png")))
    qa("[data-sync=create]").tap()
    qa(".save-sync code").wait_for()
    pin = qa(".save-sync code").inner_text()
    assert len(pin.replace(" ","")) == 8 and pin.replace(" ","").isdigit()
    assert qa(".save-sync [role=status]").text_content()=="" and not qa(".save-sync [role=status]").is_visible()
    assert not qa("[data-sync=pair]").is_visible() and not qa("[data-sync=sync]").count()
    assert not qa("[data-sync=disconnect]").is_visible()
    qa(".save-sync details summary").tap()
    qa("[data-sync=show]").tap()
    backup = qa(".save-sync code").inner_text()
    assert len(backup.replace(" ","")) == 24 and not qa("[data-sync=show]").is_visible()
    qa(".save-sync details summary").tap()
    qa(".save-sync code").wait_for(state="detached")
    assert qa(".save-sync").evaluate("e=>e.scrollWidth<=e.clientWidth+1")
    b, qb = device()
    b.set_viewport_size({"width":568,"height":320})
    qb(".save-sync input").fill(pin)
    qb("[data-sync=join]").tap()
    qb("[data-sync=pair]").wait_for()
    assert qb(".save-sync [role=status]").text_content()=="" and not qb(".save-sync [role=status]").is_visible()
    assert not qb(".storage-note").count()
    assert qb("#profile-name").input_value()=="Rösli ÄÖÜ éñ"
    assert qb(".avatar-picker button").last.get_attribute("aria-pressed")=="true"
    qb(".game-profile .hub-close").tap()
    qb("[data-menu=missions]").tap()
    b.wait_for_function("document.querySelector('#setup-value').textContent.includes('8 /')")
    assert qb("#touch-start").is_enabled() and not qb(".mission-record").count()
    qb("#setup-less").tap()
    qb(".mission-record").wait_for()
    assert "02:35" in qb(".mission-record").inner_text() or "2:35" in qb(".mission-record").inner_text()
    b.screenshot(path=str(out / (name+"-campaign.png")))
    qb("#setup-close").tap()
    check_coop_lobby(b, name)
    qb("[data-menu=load]").tap()
    qb("[data-slot=Wiese]").tap()
    qb("#game-hud").wait_for(timeout=30000)
    # A real engine checkpoint must be available in another profile without
    # creating a visible named save first. A normal game exit would remove it.
    with b.expect_response(lambda r: r.url.endswith("/save-sync") and r.status==200 and
                           r.request.post_data_json.get("name")=="@resume" and
                           r.request.post_data_json.get("op")=="put", timeout=45000):
        b.wait_for_timeout(50)
    b.close()
    qa(".game-options:visible .hub-close").tap()
    qa("[data-menu=load]").tap()
    qa("[data-delete=Wiese]").tap()
    qa(".slot-drop:visible").tap()
    qa("[data-slot=Wiese]").wait_for(state="detached")
    qa(".save-slots:visible .hub-close").tap()
    qa("[data-menu=profile]").tap()
    qa(".save-sync details summary").tap()
    qa("[data-sync=disconnect]").tap()
    qa("[data-sync=cancel]").tap()
    qa(".save-sync details summary").tap()
    qa("[data-sync=disconnect]").tap()
    with a.expect_navigation(wait_until="domcontentloaded"):
        qa("[data-sync=confirm]").tap()
    qa("#front-menu").wait_for(timeout=120000)
    assert not qa("[data-menu=resume]").is_visible()
    qa("[data-menu=profile]").tap()
    assert qa("#profile-name").input_value()==""
    assert qa(".avatar-picker button").first.get_attribute("aria-pressed")=="true"
    qa(".save-sync input").fill(pin)
    qa("[data-sync=join]").tap()
    a.wait_for_function("document.querySelector('.save-sync [role=status]').textContent.includes('abgelaufen')")
    qa("[data-sync=restore]").tap()
    qa(".save-sync input").fill(backup)
    qa("[data-sync=join]").tap()
    qa("[data-sync=pair]").wait_for()
    assert qa(".save-sync [role=status]").text_content()=="" and not qa(".save-sync [role=status]").is_visible()
    qa(".game-options:visible .hub-close").tap()
    qa("[data-menu=resume]").tap()
    qa("#game-hud").wait_for(timeout=30000)
    assert not a.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SaveNames')")
    a.close()
    print(name, "paired, loaded, deleted, rejected reused PIN, restored with backup and resumed on first device", flush=True)


def check_tavern(browser, name):
    import base64
    import gzip
    page = browser.new_page(has_touch=True, viewport={"width":390,"height":844}, locale="de-CH")
    watch = harness.Guard(page)
    page.set_default_timeout(10000)
    page.goto(url+"LICENSE.txt")
    data = gzip.decompress((harness.ROOT/"Wimpeltal.Test/Fixtures/Saves/format-4.save.gz").read_bytes())
    page.evaluate("""async data=>{
        const {withSaves}=await import('./storage.js');
        await withSaves('readwrite',s=>s.add(Uint8Array.from(atob(data),c=>c.charCodeAt(0)),'Krug.save'));
    }""",base64.b64encode(data).decode())
    page.goto(url,wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q("#setup[hidden]").wait_for(state="attached", timeout=90000)
    q("[data-slot=Krug]").tap()
    q("[data-hud=pause]").tap()
    q("[data-hud=map]").tap()
    q("#minimap").wait_for()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',44,32)")
    q("[data-hud=map]").tap()
    page.wait_for_timeout(300)
    page.screenshot(path=str(out/f"{name}-inn-map.png"))
    page.touchscreen.tap(195,410)
    page.wait_for_timeout(400)
    guests = q(".workplace:visible .tavern-guests [role=img]")
    guests.first.wait_for()
    assert guests.count() == 4, guests.count()
    for w,h in ((390,844),(568,320)):
        page.set_viewport_size({"width":w,"height":h})
        guests.first.tap()
        assert guests.first.get_attribute("aria-label")
        panel = q(".workplace:visible")
        assert panel.evaluate("e=>e.scrollWidth<=e.clientWidth+1")
        page.screenshot(path=str(out/f"{name}-tavern-{w}.png"))
    q(".workplace:visible .hub-close").tap()
    q(".workplace:visible").wait_for(state="hidden")
    watch.check(name+" tavern")
    page.close()


def check(browser, name):
    if os.environ.get("WIMPELTAL_TAVERN_TEST"):
        check_tavern(browser, name)
        return
    if os.environ.get("WIMPELTAL_SYNC_TEST"):
        check_sync(browser, name)
        return
    if os.environ.get("WIMPELTAL_PHONE_HELP"):
        check_phone_help(browser, name)
        browser.close()
        return
    page = browser.new_page(has_touch=True, viewport={"width":390,"height":844},
                            device_scale_factor=2, locale=LOCALE)
    # Page errors, unexpected console errors and crash reports fail the run.
    watch = harness.Guard(page)
    if os.environ.get("WIMPELTAL_TEST_DESKTOP"):
        page.set_viewport_size({"width":1280, "height":800})
    page.set_default_timeout(12000)
    limited = os.environ.get("WIMPELTAL_TEST_WEAK") == "1"
    if limited:
        page.add_init_script("""
            Object.defineProperty(navigator, 'hardwareConcurrency', {value: 4});
            Object.defineProperty(navigator, 'deviceMemory', {value: 2});
            delete CanvasRenderingContext2D.prototype.roundRect;
            const gl = WebGL2RenderingContext.prototype, get = gl.getParameter;
            gl.getParameter = function(p) { return p === this.MAX_TEXTURE_SIZE ? 4096 : get.call(this,p); };
            const upload = gl.texImage2D;
            window.maxUpload = 0;
            gl.texImage2D = function(...args) {
                if (args.length >= 9) maxUpload = Math.max(maxUpload,args[3],args[4]);
                return upload.apply(this,args);
            };
        """)
    # Phone proxies with a private core count and no RAM hint must start
    # balanced. The optional Android profile also exercises the smaller runtime.
    android = os.environ.get("WIMPELTAL_TEST_ANDROID") == "1"
    if android:
        assert limited
        page.add_init_script("""Object.defineProperty(navigator, 'userAgent',
            {value:'Mozilla/5.0 (Linux; Android 8.1; Tablet) AppleWebKit/537.36 Chrome/119'});""")
    if limited:
        page.goto(url.rstrip("/") + "/diagnose.html")
        assert page.locator("#refresh").bounding_box()["height"] >= 44
        assert not page.evaluate("document.documentElement.scrollWidth > innerWidth")
        page.locator("#refresh").tap()
        assert page.locator("#copy").is_disabled()
    if os.environ.get("WIMPELTAL_END_SAVE"):
        page.on("console", lambda m: print(m.text[:2500],flush=True) if m.type == "error" else None)
    # The menu can start both output channels before the first gesture.
    observe_audio(page)
    # Opt-in diagnostics are on, so that any crash report would be caught.
    page.goto(harness.diagnose(url),wait_until="domcontentloaded")
    q = page.locator

    def check_labels():
        wrapped = page.evaluate("""() => [...document.querySelectorAll(
            '.hub-cards button span,.build-grid button span,.priority-order li > span'
        )].filter(el => {
            if (!el.clientWidth) return false;
            const range = document.createRange();
            range.selectNodeContents(el);
            return range.getClientRects().length > 1 || el.scrollWidth > el.clientWidth + 1;
        }).map(el => el.textContent)""")
        assert not wrapped, (name, page.viewport_size, wrapped)

    def snap(label):
        page.wait_for_timeout(270)
        page.screenshot(path=out/f"{name}-phone-{label}.png",scale="css")
        problems = page.evaluate("""() => [...document.querySelectorAll(
            '#game-hud, .game-menu:not([hidden]), .build-grid, .hub-cards, .priority-order, .hud-main'
        )].filter(n=>n.clientWidth>0 && n.scrollWidth > n.clientWidth + 3).map(n=>n.className || n.id)""")
        assert not problems, (label,problems)
        assert q("#tools, #menu-back, #fullscreen").count() == 0, (name,label)
        check_labels()

    cdp = page.context.new_cdp_session(page) if name == "chrome" else None

    swipe = make_swipe(page, cdp)

    def target(keys, start=0, north=False):
        # The camera is cropped to fill the phone, with the same centre as the logical view.
        return page.evaluate("""([names,start,north])=>{
          const scale = Math.max(innerWidth/960,innerHeight/640);
          for(let r=start;r<200;r+=north?4:8) for(let a=north?4.34:0;a<(north?5.1:6.28);a+=(north ? .04 : .17)){
            const x=Math.round(480+r*Math.cos(a)), y=Math.round(320+r*Math.sin(a));
            if(north && (Math.abs(x-480)>40 || y>=320))continue;
            const px = Math.round(innerWidth/2+(x-480)*scale);
            const py = Math.round(innerHeight/2+(y-320)*scale);
            if(px<25||px>innerWidth-25||py<85||py>innerHeight-130)continue;
            const at=(dx,dy)=>DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',x+dx,y+dy);
            const key=at(0,0);
            if(names.includes(key)&&[at(-3,0),at(3,0),at(0,-3),at(0,3)].every(v=>v===key))return [px,py];
          }
        }""", [keys,start,north])

    def hud(key):
        return q(f"[data-hud={key}]")

    try:
        q("#front-menu").wait_for(timeout=60000)
    except Exception:
        print(name, "startup errors", watch.problems(), flush=True)
        print(q("body").inner_text(timeout=3000)[-300:], flush=True)
        raise
    if os.environ.get("WIMPELTAL_MISSION_INTRO_TEST"):
        q("[data-menu=missions]").tap()
        for level in (5, 6, 31):
            q("#touch-setup .mission-list-toggle").tap()
            q(f'#touch-setup .mission-list [data-mission="{level}"]').tap()
            page.wait_for_function("n=>document.querySelector('#setup-value').textContent.includes(n+' /')",arg=level+2*(level>13))
            card = q("#touch-setup .mission-card")
            landmarks = card.locator("li.landmark")
            landmarks.first.wait_for()
            print(name, level, card.inner_text().split("\n"), flush=True)
            # One sentence is visible. The rule and landmark details are folded.
            assert card.locator("p:visible").count() == 0
            assert q("#touch-setup article small:visible").count() == 0
            landmarks.first.locator("button").tap()
            assert card.locator("p:visible").count() == 1
            for width, height in ((320,568),(568,320)):
                page.set_viewport_size({"width":width,"height":height})
                landmarks.first.scroll_into_view_if_needed()
                assert card.evaluate("p=>p.scrollWidth <= p.clientWidth+1")
                assert q("#touch-start").evaluate("p=>p.scrollWidth <= p.clientWidth+1")
                snap(f"introduction-{level}-{width}")
            landmarks.first.locator("button").tap()
            card.locator(".mission-story").tap()
            assert card.locator(".mission-rule").is_visible()
            assert card.evaluate("p=>p.scrollWidth <= p.clientWidth+1")
            snap(f"story-{level}")
        watch.check(name)
        browser.close()
        print(name, "mission introductions passed")
        return
    if os.environ.get("WIMPELTAL_ARCHERY_TEST"):
        # Free game. The first regular mission does not unlock archers yet.
        q("[data-menu=new]").tap()
        q("#touch-setup input[type=range]").first.fill("50")
        q("#touch-start").tap()
        q("#production-guide header button").tap()
        q("#game-hud").wait_for()
        page.wait_for_timeout(500)
        # A randomly generated coast may cover the whole central latitude.
        # Look for an actual buildable spot on both sides before giving up.
        coords = target(["BuildCastle"])
        for y in (32,16,48,8,56):
            if coords:
                break
            for x in (8,24,40,56):
                page.evaluate("([x,y])=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',x,y)", [x,y])
                page.wait_for_timeout(400)
                coords = target(["BuildCastle"])
                if coords:
                    break
        if not coords:
            snap("archery-no-site")
        assert coords
        page.touchscreen.tap(*coords)
        page.wait_for_timeout(650)
        if q("#game-hud").get_attribute("data-castle") == "false":
            hud("build").tap()
        q("#game-hud[data-castle=true]").wait_for()
        if hud("fast").is_visible():
            hud("fast").tap()
        hq = target(["Castle"])
        assert hq
        page.touchscreen.tap(*hq)
        extension = q(".stocks:visible .bow-post")
        # The stocks are accessible before the castle builder has finished.
        extension.wait_for(timeout=120000)
        build_tower = extension.locator("[data-bow='0']")
        assert build_tower.locator(".bow-item").all_text_contents() == ["14","10"]
        assert q(".stocks:visible [data-bow-stock] strong").all_text_contents() == ["0","0"]
        assert q(".stock-groups:visible canvas:visible").count() == 19
        # A tap blocks one good for this store, the next one takes it in again.
        coal = q(".stock-groups:visible [data-good='12']")
        assert coal.bounding_box()["height"] >= 43
        for blocked in ("true", "false"):
            coal.tap()
            q(f".stock-groups:visible [data-good='12'][aria-pressed={blocked}]").wait_for()
        assert build_tower.bounding_box()["height"] >= 44
        build_tower.tap()
        extension.locator("progress:visible").wait_for()
        assert extension.locator("[data-bow='3']").bounding_box()["height"] >= 44
        snap("archer-scaffold")
        train = extension.locator("[data-bow='1']")
        assert train.count() == 0
        page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','archers')[4] === -1", timeout=180000)
        snap("archer-ready")
        page.wait_for_timeout(500)
        assert extension.locator("[role=alert]").is_hidden(), q(".stocks:visible").inner_text()
        assert not extension.locator(".bow-time, .bow-roster canvas").count()
        snap("archer-training")
        assert not train.is_visible()
        assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','archers')[4] === -1")
        q(".stocks:visible .hub-close").tap()
        if hud("sites").get_attribute("aria-pressed") != "true":
            hud("sites").tap()
        site = target(["BuildSmall"],70) or target(["BuildLarge"],70)
        assert site
        page.touchscreen.tap(*site)
        page.wait_for_timeout(700)
        if not q("[data-hub=construction]").is_visible():
            hud("build").tap()
        q(".build-tabs button").last.tap()
        workshop = q("[data-build=Bowyer][data-action='Build:Bowyer']")
        assert abs(workshop.bounding_box()["width"] - q("[data-build=Hut]").bounding_box()["width"]) < 1
        workshop.scroll_into_view_if_needed()
        snap("bowyer-choice")
        workshop.tap()
        q("[data-action-code=DestroySite]").wait_for()
        watch.check(name)
        browser.close()
        print(name, "castle tower, unfulfilled training order and bowyer construction passed")
        return
    if os.environ.get("WIMPELTAL_MAIL_POSITION"):
        for w,h in ((390,844),(568,320),(1280,800)):
            page.set_viewport_size({"width":w,"height":h})
            check_mail_position(page)
        browser.close()
        print(name, "mail position passed")
        return
    if android:
        assert page.evaluate("document.documentElement.dataset.lite === 'true'")
        runtime = page.evaluate("""() => performance.getEntriesByType('resource')
            .map(e => e.name).filter(url => url.includes('dotnet.native') && url.endsWith('.wasm'))""")
        assert len(runtime) == 1 and "/lite/_framework/" in runtime[0], runtime
    # MilitaryPatrolTests exports isolated saves when given these same paths.
    # Run each scenario separately in a disposable browser profile.
    ending = os.environ.get("WIMPELTAL_END_SAVE")
    scene = os.environ.get("WIMPELTAL_SCENE_SAVE")
    fortress = os.environ.get("WIMPELTAL_FORTRESS_SAVE")
    fuel = os.environ.get("WIMPELTAL_FUEL_SAVE")
    merge = os.environ.get("WIMPELTAL_MERGE_SAVE")
    bowyer = os.environ.get("WIMPELTAL_BOWYER_SAVE")
    if fixture := ending or scene or fortress or fuel or merge or bowyer or os.environ.get("WIMPELTAL_ARENA_SAVE"):
        if scene:
            page.add_init_script("""
                window.fireWrites = [];
                window.hutCurve = false;
                const proto = WebGL2RenderingContext.prototype;
                const upload = proto.bufferData, draw = proto.drawArraysInstanced;
                let fire = false;
                proto.bufferData = function(target, data, usage, offset, size) {
                    fire = false;
                    if (target === this.ARRAY_BUFFER && data instanceof Uint8Array) {
                        const f = new Float32Array(data.buffer, data.byteOffset, (size || data.length)/4);
                        for(let i=11; i<f.length; i+=16) {
                            if(f[i]===11) fire=true;
                            if(f[i]>=8 && f[i]<9 && f[i+1]<0 && f[i+2]===0 &&
                               f[i+3]<0 && f[i+4]===20) window.hutCurve=true;
                        }
                    }
                    return upload.apply(this,arguments);
                };
                proto.drawArraysInstanced = function() {
                    if (fire) fireWrites.push(this.getParameter(this.DEPTH_WRITEMASK));
                    fire = false;
                    return draw.apply(this,arguments);
                };
            """)
        import base64
        print(name, q("#version").inner_text(), flush=True)
        page.evaluate("""encoded => new Promise((resolve,reject) => {
            const request = indexedDB.open("wimpeltal",1);
            request.onsuccess = () => {
                const tx = request.result.transaction("saves","readwrite");
                tx.objectStore("saves").put(Uint8Array.from(atob(encoded), c=>c.charCodeAt(0)), "Arena.save");
                tx.oncomplete = resolve;
                tx.onerror = reject;
            };
        })""",base64.b64encode(Path(fixture).read_bytes()).decode())
        harness.reload(page)
        q("#front-menu").wait_for(timeout=60000)
        q("#front-menu [data-menu=load]").tap()
        q('[data-hub=load] button[data-slot="Arena"]').tap()
        if ending:
            if Path(ending).stem == "Victory":
                page.evaluate("""() => {
                    const button = key => document.querySelector('[data-hud="'+key+'"]');
                    if (button("map").getClientRects().length) {
                        button("map").click();
                        DotNet.invokeMethod("Wimpeltal.Web","VisitMapTile",56,32);
                        button("map").click();
                    }
                }""")
            result = q('[data-hub=result]:visible')
            result.or_(q("#startup-error:visible")).wait_for(timeout=45000)
            snap("result")
            assert result.is_visible(), watch.problems()
            expected = "Sieg" if Path(ending).stem == "Victory" else "Niederlage"
            assert result.locator("h2").inner_text() == expected
            campaign = os.environ.get("WIMPELTAL_END_MISSION") == "5"
            if campaign and expected == "Sieg":
                note = result.locator("[role=status]")
                note.wait_for()
                page.wait_for_function("document.querySelector('[data-hub=result]').getAttribute('aria-busy') !== 'true'")
                assert "Mission 6 freigeschaltet" in note.inner_text(), note.inner_text()
            else:
                assert not result.locator("[role=status]").count()
            result.locator("[data-action=QuitConfirm]").tap()
            q("#front-menu").wait_for()
            if campaign:
                harness.reload(page)
                q("#front-menu").wait_for(timeout=60000)
                q("[data-menu=missions]").tap()
                q("#touch-setup .mission-card").wait_for()
                frontier = 6 if expected == "Sieg" else 5
                for level in range(2,8):
                    q("#touch-setup .mission-list-toggle").tap()
                    tiles = q("#touch-setup .mission-list button")
                    tiles.first.wait_for()
                    if level == 2:
                        locked = tiles.evaluate_all("list => list.map(b => b.classList.contains('locked'))")
                        assert locked == [False]*frontier + [True]*(34-frontier), locked
                    tiles.nth(level-1).tap()
                    page.wait_for_function("n=>document.querySelector('#setup-value').textContent.replace(/^\\D*/,'').startsWith(n+' /')",arg=level)
                    assert q("#touch-start").is_enabled() == (level <= frontier)
                q("#setup-close").tap()
            watch.check(name)
            browser.close()
            print(name, expected, "passed")
            return
        hud("pause").tap()
        hud("map").tap()
        q("#minimap").wait_for()
        def visit(x):
            assert page.evaluate("x=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',x,32)",x)
            page.wait_for_timeout(350)
        if bowyer:
            def open_post(x, panel):
                q("#minimap").wait_for()
                # The map overview centres the castle at (32,32) on this map.
                assert page.evaluate("x=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',x,32)", x + 8)
                page.wait_for_timeout(400)
                hud("map").tap()
                q("#minimap").wait_for(state="hidden")
                point = target(["Castle" if x == 24 else "Bowyer"])
                if not point:
                    snap(f"bowyer-target-{x}")
                page.touchscreen.tap(*(point or (195,422)))
                panel.wait_for()
            extension = q(".stocks:visible .bow-post")
            open_post(24, extension)
            train = extension.locator("[data-bow='1']")
            assert train.count() == 0
            assert not extension.locator(".bow-time, .bow-roster canvas").count()
            snap("bowyer-order")
            q(".stocks:visible .hub-close").tap()
            hud("fast" if hud("fast").is_visible() else "play").tap()
            hud("map").tap()
            workshop = q(".workplace:visible .workplace-store")
            open_post(30, workshop)
            assert workshop.locator(".stock-units").count() == 4
            assert q(".workplace:visible .bow-formula").count() == 2
            assert not q(".workplace:visible :is(.bow-delivery,.ordered,.bow-clock,.bow-output progress)").count()
            snap("bowyer-workshop")
            assert not workshop.locator("progress").count()
            q(".workplace:visible .bow-info").tap()
            q("#game-hint").wait_for()
            if GERMAN:
                assert "Liefert Bögen" in q("#game-hint").inner_text()
            assert q("#game-hint").evaluate("t=>t.getBoundingClientRect().bottom <= innerHeight+1")
            workshop.tap()
            page.wait_for_function("() => DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','workplace')[4] > 0",
                                   polling=500, timeout=120000)
            snap("bowyer-working")
            q(".workplace:visible .hub-close").tap()
            hud("map").tap()
            open_post(24, extension)
            avatar = extension.locator(".bow-roster > div").first
            avatar.wait_for(timeout=360000)
            assert "6/6" in avatar.inner_text()
            for width, height in ((320,568),(568,320)):
                page.set_viewport_size({"width":width, "height":height})
                avatar.scroll_into_view_if_needed()
                assert extension.evaluate("p=>p.scrollWidth <= p.clientWidth+1")
                snap(f"archer-ammo-{width}")
                avatar.tap()
                q("#game-hint").wait_for()
                assert "6/6" in q("#game-hint").inner_text()
                assert q("#game-hint").evaluate("t=>t.getBoundingClientRect().bottom <= innerHeight+1")
                extension.locator(".bow-reserve").tap()
            watch.check(name)
            browser.close()
            print(name, "connected bowyer, training and ammunition passed")
            return
        if merge:
            # WatchingAfterDefeatTests.GateMerge exports two separate road edges.
            shortcut = hud("merge")
            for x,y,context in ((29,25,False),(27,28,True)):
                assert page.evaluate("([x,y])=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',x,y)",[x,y])
                page.wait_for_timeout(350)
                hud("map").tap()
                shortcut.wait_for()
                cx,cy = page.viewport_size["width"]//2,page.viewport_size["height"]//2
                page.touchscreen.tap(cx+100,cy-100)
                shortcut.wait_for(state="hidden")
                if context:
                    page.mouse.click(cx,cy,button="right")
                    connect = q("[data-hub=flag] [data-action=MergePaths]")
                    connect.wait_for()
                    snap("merge-context")
                    connect.click()
                    connect.wait_for(state="hidden")
                else:
                    page.touchscreen.tap(cx,cy)
                    shortcut.wait_for()
                    assert not shortcut.text_content() and shortcut.get_attribute("aria-label")
                    assert shortcut.bounding_box()["width"] >= 44 and shortcut.bounding_box()["height"] >= 44
                    snap("merge-touch")
                    shortcut.tap()
                    shortcut.wait_for(state="hidden")
                    hud("map").tap()
                    q("#minimap").wait_for()
            watch.check(name)
            browser.close()
            print(name, "touch and context road connection passed")
            return
        if fuel:
            visit(36)
            hud("map").tap()
            toggle = q(".workplace:visible .wood-fuel input")
            for width, height, enabled in ((390,844,False),(568,320,True),(320,568,False)):
                page.set_viewport_size({"width":width,"height":height})
                page.wait_for_timeout(350)
                page.touchscreen.tap(width//2,height//2)
                toggle.wait_for()
                assert toggle.is_checked() == enabled
                label = q(".workplace:visible .wood-fuel")
                assert "4" in label.text_content()
                assert label.bounding_box()["height"] >= 44
                label.tap()
                assert toggle.is_checked() != enabled
                assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','workplace')[5]") == int(not enabled)
                snap(f"wood-fuel-{width}")
                demolish = q(".workplace:visible [data-action=RequestDemolition]")
                assert demolish.evaluate("""button => {
                    const box = button.closest(".workplace").getBoundingClientRect();
                    const r = button.getBoundingClientRect();
                    return r.height >= 44 && r.bottom <= box.bottom && box.bottom-r.bottom <= 34 &&
                           r.right <= box.right && box.right-r.right <= 34;
                }"""), (width,demolish.bounding_box())
                q(".workplace:visible .hub-close").tap()
            watch.check(name)
            print(name, "emergency fuel passed")
            return
        if fortress:
            visit(38)
            hud("map").tap()
            page.mouse.move(195,422)
            for _ in range(10):
                page.mouse.wheel(0,-120)
                page.wait_for_timeout(85)
            snap("fortress")
            page.touchscreen.tap(195,380)
            post = q(".defenders:visible")
            post.wait_for()
            snap("fortress-gold")
            assert post.locator(".roster canvas").count() == 8
            assert post.locator(".post-gold canvas:visible").count() == 3
            assert "Gold" not in post.inner_text()
            assert post.locator(".bow-post [data-bow='0']:visible").count() == 1
            assert post.evaluate("el=>el.scrollWidth <= el.clientWidth+1")
            watch.check(name)
            browser.close()
            print(name, "fortress guards and gold passed")
            return
        if scene:
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',38,33)")
            hud("map").tap()
            snap("side-road")
            page.mouse.move(195,422)
            for _ in range(9):
                page.mouse.wheel(0,-120)
                page.wait_for_timeout(80)
            snap("side-road-close")
            assert page.evaluate("hutCurve"), "Missing left detour on the diagonal approaching the hut"
            hud("map").tap()
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',42,33)")
            hud("map").tap()
            snap("fire")
            hud("map").tap()
            assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',46,33)")
            hud("map").tap()
            snap("butcher")
            hud("play").tap()
            for phase in range(6):
                snap(f"butcher-{phase}")
            # At this fixed zoom the window ends at y=433. The old portable
            # bench and worker moved on the street below it instead.
            from PIL import Image, ImageChops
            def pixels(image):
                channel = iter(image.tobytes())
                return zip(channel, channel, channel)
            window = (160, 395, 198, 429)
            with Image.open(out/f"{name}-phone-butcher.png") as still:
                reference = still.convert("RGB").crop(window)
            changes = []
            for phase in range(6):
                with Image.open(out/f"{name}-phone-butcher-{phase}.png") as frame:
                    rgb = frame.convert("RGB")
                    diff = ImageChops.difference(reference, rgb.crop(window))
                    changes.append(sum(max(pixel) > 55 for pixel in pixels(diff)))
                    # The cyan tunic must never extend below the counter.
                    street = rgb.crop((158, 443, 191, 468))
                    assert not any(r < 115 and g > 150 and b > 140 for r,g,b in pixels(street))
            assert max(changes) > 45, changes
            writes = page.evaluate("fireWrites")
            assert writes and not any(writes), writes[:10]
            watch.check(name)
            browser.close()
            print(name, "fire transparency passed")
            return
        visit(38)
        snap("tower")
        visit(42)
        hud("map").tap()
        snap("arena")
        page.evaluate("""() => {
            const invoke = DotNet.invokeMethod;
            window.clickTimes = [];
            window.addEventListener("mouseup",()=>window.releaseTime=performance.now(),true);
            DotNet.invokeMethod = function(assembly, method, ...args) {
                if(method==="Input" && args[0]===1) clickTimes.push(performance.now()-releaseTime);
                return invoke.call(this,assembly,method,...args);
            };
        }""")
        page.mouse.click(195,422)
        q(".workplace:visible").wait_for()
        latency = page.evaluate("clickTimes")
        print(name,"arena click dispatch (ms)",latency,flush=True)
        assert len(latency) == 1 and latency[0] < 250
        roster = q(".workplace:visible .arena-roster")
        snap("arrival")
        roster.wait_for()
        assert roster.locator("[data-knight='1'] canvas").count() == 1
        assert roster.locator("canvas").count() == 1
        page.set_viewport_size({"width":568,"height":320})
        ranks = q(".workplace:visible .arena-ranks button")
        def active_ranks():
            return ranks.evaluate_all("items => items.map(el => el.getAttribute('aria-pressed') === 'true')")
        assert active_ranks() == [True]*4
        assert ranks.locator("canvas").count() == 4
        assert ranks.evaluate_all('''buttons => new Set(buttons.map(button =>
            button.querySelector("canvas").toDataURL())).size === 4''')
        for i in range(4):
            box = ranks.nth(i).bounding_box()
            assert min(box["height"], box["width"]) >= 43.99, box
            ranks.nth(i).tap()
        assert active_ranks() == [False]*4
        ranks.nth(3).tap()
        assert active_ranks() == [False,False,False,True]
        assert ranks.evaluate_all("""buttons => buttons.every(button => {
            const r = button.getBoundingClientRect();
            return [r.left + 2, r.right - 2].every(x =>
                button.contains(document.elementFromPoint(x, r.top + r.height / 2)));
        })""")
        snap("arena-landscape")
        q(".workplace:visible .hub-close").tap()
        hud("play").tap()
        page.touchscreen.tap(284,160)
        roster.locator("canvas").nth(1).wait_for(timeout=45000)
        assert active_ranks() == [False,False,False,True]
        snap("duel")
        assert roster.locator("[data-knight][aria-label]").count() == 2
        q(".workplace:visible .hub-close").tap()
        snap("sparring")
        page.mouse.move(284,160)
        for _ in range(10):
            page.mouse.wheel(0,-120)
            page.wait_for_timeout(80)
        for phase in range(4):
            snap(f"sparring-close-{phase}")
        page.touchscreen.tap(284,160)
        roster.wait_for()
        roster.locator("canvas").first.wait_for(state="detached",timeout=20000)
        watch.check(name)
        browser.close()
        print(name, "arena portraits passed")
        return
    assert not q(".iphone-tip").count()
    snap("menu")
    # A user-opened tab may not permit window.close().
    page.evaluate("() => { window.originalClose=window.close; window.close=()=>window.closeRequested=true; }")
    q("[data-menu=quit]").tap()
    q("#quit-note").wait_for()
    assert page.evaluate("window.closeRequested")
    q("#quit-note button").tap()
    q("[data-menu=new]").wait_for()
    page.evaluate("() => { window.close=window.originalClose; }")
    assert q("[data-menu=resume]").is_hidden()
    assert page.title() == "Wimpeltal - back to the roots"
    for w,h in ((320,568), (568,320), (390,844)):
        page.set_viewport_size({"width":w,"height":h})
        snap(f"title-{w}")
        assert q("[data-menu=profile]").evaluate("""b => {
            const r = b.getBoundingClientRect();
            return r.width >= 48 && r.top >= 9 && innerWidth-r.right >= 9 &&
                b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2));
        }"""), (w,h)
        assert q("#title").evaluate("t => t.scrollWidth <= t.clientWidth + 1")
        assert q("#version").evaluate("""el => {
            const r = el.getBoundingClientRect();
            const link = document.querySelector(".game-credits a").getBoundingClientRect();
            return el.textContent.endsWith(" (sizilium)") && r.left > link.right &&
                   r.right <= innerWidth && r.right >= innerWidth - 24 &&
                   r.bottom <= innerHeight && r.bottom >= innerHeight - 36;
        }"""), (w,h)
        assert q(".game-credits a").evaluate_all("""links => links.length === 3 && links.every(a => {
            const r = a.getBoundingClientRect();
            return r.height >= 44 && r.bottom <= innerHeight && r.left >= 0 && r.right <= innerWidth &&
                   document.elementFromPoint(r.left+r.width/2,r.top+r.height/2) === a;
        })"""), (w,h)
    for width, height in [(667, 320), (390, 844)]:
        page.set_viewport_size({"width":width, "height":height})
        q('.game-credits a[href="./LICENSE.txt"]').tap()
        license_panel = q("#license-panel:visible")
        license_panel.wait_for(timeout=5000)
        license_panel.locator("pre").filter(has_text="GNU GENERAL PUBLIC LICENSE").wait_for()
        license_panel.locator("pre").evaluate("el => el.scrollTop = el.scrollHeight")
        assert license_panel.locator("pre").evaluate("el => el.scrollTop > 0 && el.scrollWidth <= el.clientWidth + 1")
        back = license_panel.locator(".menu-back")
        assert back.evaluate("""el => {
            const r=el.getBoundingClientRect();
            return r.width >= 44 && r.height >= 44 && el === document.elementFromPoint(r.x+22,r.y+22);
        }""")
        back.tap()
        # Native dialogs restore the menu in their asynchronous close event.
        q("#license-panel").wait_for(state="detached")
        q("#front-menu").wait_for()
    q("#news-link").tap()
    news = q("#news-panel")
    news.locator("li").first.wait_for()
    assert news.evaluate("e => e.scrollWidth <= e.clientWidth + 1")
    news.locator(".menu-back").tap()
    news.wait_for(state="detached")
    q("#front-menu").wait_for()
    privacy_panel = q("#privacy-panel")
    q("#privacy-link").tap()
    privacy_panel.locator("article h3").first.wait_for()
    assert privacy_panel.locator("article").get_attribute("lang") == page.locator("html").get_attribute("lang")
    privacy_panel.locator(".menu-back").tap()
    privacy_panel.wait_for(state="detached")
    q("#front-menu").wait_for()
    notice = browser.new_page(has_touch=True, viewport={"width":390,"height":844})
    notice.goto(q("#privacy-link").evaluate("a=>a.href"))
    notice.locator("main:visible h1").wait_for()
    assert notice.url.endswith("privacy.html#" + page.locator("html").get_attribute("lang"))
    assert notice.locator("main:visible").get_attribute("lang") == page.locator("html").get_attribute("lang")
    assert notice.locator("body").evaluate("e=>e.scrollWidth<=innerWidth")
    assert notice.locator("main:visible h1").evaluate("h=>h.getBoundingClientRect().top>=document.querySelector('header').getBoundingClientRect().bottom")
    notice.evaluate("window.scrollTo(0,document.body.scrollHeight)")
    back = notice.locator("header>a")
    assert back.evaluate("a=>a.getBoundingClientRect().top>=0 && a.offsetHeight>=44")
    back.tap()
    notice.locator("#front-menu").wait_for(timeout=90000)
    notice.close()
    assert q("[data-menu=new]").is_visible()
    def landscape():
        return q("#stage").evaluate("""stage => {
            const s = getComputedStyle(stage);
            return [stage.offsetWidth, stage.offsetHeight, s.backgroundImage, s.backgroundPosition, s.backgroundSize];
        }""")

    front = landscape()
    assert "menu-landscape" in front[2]
    q("[data-menu=options]").tap()
    q("#setup[hidden]").wait_for(state="attached", timeout=90000)
    q(".game-options:visible #game-volume").wait_for()
    assert landscape() == front
    check_volume_controls(page, swipe)
    messages = q("#game-messages")
    options = messages.locator("option").all_text_contents()
    assert options == ["Nur wichtige","Standard","Alle"] if GERMAN else len(set(options)) == 3 and all(options), options
    for value in (0, 1, 3):
        messages.select_option(str(value))
        assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','options')[3]") == value
    graphics = q("#game-graphics")
    assert graphics.input_value() == "auto"
    meter = q("#auto-quality")
    assert meter.is_visible() and meter.get_attribute("data-level") in ("0","1","2")
    if limited:
        assert meter.get_attribute("data-level") == "0"
    for preset in ("high", "medium", "low", "auto"):
        graphics.select_option(preset)
        assert meter.is_visible() == (preset == "auto")
        if preset == "auto":
            assert meter.get_attribute("aria-label") == graphics.locator("option").nth(
                int(meter.get_attribute("data-level"))+1).inner_text()
        assert page.evaluate("localStorage.getItem('wimpeltal.graphics')") == preset
    assert q("#game").is_hidden() and q("#mission-legend").is_hidden()
    q(".game-options:visible .hub-close").tap()
    q("#front-menu").wait_for()
    page.route("**/save-sync?providers", lambda route: route.fulfill(json={"available":["google","discord"]}))
    q("[data-menu=profile]").tap()
    codes = q(".profile-codes")
    codes.locator("summary").tap()
    field = codes.locator("input")
    field.fill("1234")
    assert codes.evaluate("""d => {
        const rows = [...d.querySelectorAll('button:not([hidden]), input')].map(e=>e.getBoundingClientRect());
        const input=d.querySelector('input'), style=getComputedStyle(input);
        const ctx=document.createElement('canvas').getContext('2d');
        ctx.font=style.fontSize+' '+style.fontFamily;
        return rows.length===4 && rows.every((r,i)=>r.height>=44 && Math.abs(r.width-d.clientWidth)<2 &&
            (!i || r.top-rows[i-1].bottom>=6)) &&
            ctx.measureText(input.placeholder).width+parseFloat(style.paddingLeft)+parseFloat(style.paddingRight)<=input.clientWidth;
    }""")
    field.fill("")
    codes.locator("[data-sync=restore]").tap()
    assert field.get_attribute("inputmode")=="text"
    codes.locator("summary").tap()
    page.unroute("**/save-sync?providers")
    avatars = q(".game-profile .avatar-picker button")
    avatars.first.wait_for()
    assert avatars.count() == 18
    assert len(set(avatars.locator("canvas").evaluate_all("cs => cs.map(c => c.toDataURL())"))) == 18
    avatar_names = avatars.evaluate_all("bs => bs.map(b => b.getAttribute('aria-label'))")
    assert all(avatar_names) and len(set(avatar_names)) == 18, avatar_names
    for index in range(18):
        choice = avatars.nth(index)
        choice.tap()
        assert choice.get_attribute("aria-pressed") == "true"
        assert q(".game-profile .avatar-picker [aria-pressed=true]").count() == 1
    chosen = avatars.last.locator("canvas").evaluate("c=>c.toDataURL()")
    snap("profile")
    q(".game-profile .hub-close").tap()
    q("#front-menu").wait_for()
    assert q("[data-menu=profile] canvas").evaluate("c=>c.toDataURL()") == chosen
    # AI players have an extra slider. Switching portraits must not move the
    # window or the shared controls, even when the roster scrolls vertically.
    q("[data-menu=new]").tap()
    setup = q("#touch-setup")
    players = setup.locator("nav button[aria-pressed]")
    players.nth(1).wait_for()
    assert landscape() == front
    if limited:
        assert players.locator("canvas").evaluate_all(
            "icons => icons.length >= 2 && icons.every(c => c.width === 96 && c.height === 96)")

    def setup_bounds():
        return [control.bounding_box() for control in (setup, q("#setup-more"), q("#touch-start"))]

    bounds = setup_bounds()
    assert q("#setup-less").inner_text()=="<" and q("#setup-more").inner_text()==">"
    siege = setup.locator(".setup-tribock:not(.setup-ships)")
    assert siege.get_attribute("aria-pressed") == "false"
    siege.tap()
    assert siege.get_attribute("aria-pressed") == "true"
    assert not setup.locator(".avatar-picker").count()
    assert chosen == players.first.locator("canvas").evaluate("c=>c.toDataURL()")
    for _ in range(5 - players.count()):
        setup.locator("nav button:not([aria-pressed])").tap()
        assert setup_bounds() == bounds
    assert players.count() == 5
    for w,h in ((1833,1195), (320,568), (568,320), (390,844)):
        page.set_viewport_size({"width":w,"height":h})
        bounds = setup_bounds()
        for i in (0,1,4,0):
            players.nth(i).tap()
            assert players.nth(i).get_attribute("aria-pressed") == "true"
            if i:
                assert not setup.locator(".avatar-picker").count()
                setup.locator("#setup-next").tap()
                skill = setup.locator("input[type=range]").nth(1)
                assert skill.get_attribute("max") == "100"
                supplies = setup.locator("input[type=range]").first
                assert supplies.get_attribute("min") == "10" and supplies.get_attribute("max") == "50"
                for value in (10, 30, 50):
                    supplies.fill(str(value))
                    assert setup.locator("label b").first.inner_text() == str(value)
                    assert page.evaluate("i=>DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')[i].values[0]",i) == value - 10
                for value in (0, 50, 100):
                    skill.fill(str(value))
                    assert setup.locator("label b").last.inner_text() == str(value)
                    assert page.evaluate("i=>DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')[i].values[1]",i) == value * 2 // 5
            assert setup.locator("input[type=range]").count() == (2 if i else 1), (name,w,h,i)
            assert setup_bounds() == bounds, (name,w,h,i,"setup moved")
            assert setup.locator(".setup-heading, .setup-size, .player-settings").evaluate_all(
                "rows => rows.every(row => row.scrollWidth <= row.clientWidth + 1)"
            ), (name,w,h,i,"setup overflow")
            assert setup.locator("section").evaluate("s => s.scrollWidth <= s.clientWidth"), (name,w,h,i)
            assert not setup.locator("section > button").count()
    limit = 4 if limited else 6
    names = {'de': ['Klein', 'Mittel', 'Gross', 'Sehr gross'], 'en': ['Small', 'Medium', 'Large', 'Very large'], 'it': ['Piccola', 'Media', 'Grande', 'Molto grande'], 'fr': ['Petite', 'Moyenne', 'Grande', 'Très grande'], 'es': ['Pequeño', 'Mediano', 'Grande', 'Muy grande'], 'nl': ['Klein', 'Middelgroot', 'Groot', 'Zeer groot']}[LANG]
    assert q("#setup-value").inner_text().endswith(names[1])
    assert siege.get_attribute("aria-pressed") == "true"
    q("#setup-less").tap()
    q("#setup-less:disabled").wait_for()
    assert q("#setup-value").inner_text().endswith(names[0])
    for size in range(4, limit + 1):
        q("#setup-more").tap()
        page.wait_for_function("n=>document.querySelector('#setup-value').textContent.endsWith(n)", arg=names[size - 3])
        assert q("#setup-value").get_attribute("aria-label").endswith(names[size - 3])
        assert q(".setup-size").evaluate("el => el.scrollWidth <= el.clientWidth")
    assert q("#setup-more").is_disabled()
    q("#setup-less").tap()
    q("#setup-more:enabled").wait_for()
    assert q("#setup-value").inner_text().endswith(names[limit - 4])
    assert siege.get_attribute("aria-pressed") == "true"
    siege.tap()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SetupPlayers')[0].tribock") is False
    q("#setup-close").tap()
    q("#front-menu").wait_for()
    front = landscape()
    q("[data-menu=missions]").tap()
    q("#touch-start").wait_for()
    assert landscape() == front
    snap("mission")
    assert not siege.count()
    goals = q("#touch-setup .mission-goals li")
    assert goals.count() == 3
    targets = goals.locator("b").all_inner_texts()
    assert q("#touch-setup article").count() >= 2
    assert q("#touch-setup article canvas").first.evaluate("c=>c.toDataURL()") == chosen
    assert q("#touch-setup article").evaluate_all("rows => rows.every((row,i) => row.querySelectorAll('span').length === (i ? 2 : 1))")
    mission_bounds = setup_bounds()
    for level in range(2, 7):
        q("#setup-more").tap()
        page.wait_for_function("n=>document.querySelector('#setup-value').textContent.includes(n+' /')",arg=level)
        assert q("#touch-start").is_disabled() == (level > 5)
    assert not page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','ChooseMenu','start')")
    for level in range(5, 0, -1):
        q("#setup-less").tap()
        page.wait_for_function("n=>document.querySelector('#setup-value').textContent.includes(n+' /')",arg=level)
        assert q("#touch-start").is_enabled()
    q("#setup-more").tap()
    page.wait_for_function("document.querySelector('#setup-value').textContent.includes('2 /')")
    assert setup_bounds() == mission_bounds
    q("#setup-less").tap()
    page.wait_for_function("document.querySelector('#setup-value').textContent.includes('1 /')")
    if cdp:
        q("#touch-setup article").last.scroll_into_view_if_needed()
        card = q("#touch-setup article").last.bounding_box()
        swipe(275,int(card["y"]+25),-165,0)
        assert "2 /" in q("#setup-value").inner_text()
        q("#setup-less").tap()
        page.wait_for_timeout(200)
    q("#touch-start").tap()
    guide = q("#production-guide")
    guide.wait_for()
    assert not q("#game-hud").is_visible()
    for width,height in ((320,568),(568,320),(390,844)):
        page.set_viewport_size({"width":width,"height":height})
        viewport = guide.locator(".chain-viewport")
        controls = guide.locator("nav button")
        controls.nth(1).tap()
        assert viewport.evaluate("v=>v.scrollWidth<=v.clientWidth+1 && v.scrollHeight<=v.clientHeight+1")
        controls.last.tap()
        controls.last.tap()
        assert viewport.evaluate("v=>v.scrollWidth>v.clientWidth || v.scrollHeight>v.clientHeight")
        assert guide.evaluate("el=>el.scrollWidth<=el.clientWidth+1 && el.scrollHeight<=el.clientHeight+1")
    swipe(245,320,-140,0,True)
    controls.nth(1).tap()
    snap("production-guide")
    guide.locator("[data-chain=Tavern]").tap()
    assert set(guide.locator("[data-chain]:not(.quiet)").evaluate_all(
        "nodes => nodes.map(n => n.dataset.chain)")) == {"Farm", "Brewery", "beer", "Tavern"}
    controls.nth(1).tap()
    guide.locator("[data-chain=CoalMine]").tap()
    assert guide.locator("[data-chain=CoalMine]").bounding_box()["width"] >= 95
    assert guide.locator("[data-chain=GoldSmelter].quiet").count() == 0
    assert guide.locator("[data-chain=Lumberjack].quiet").count() == 1
    controls.nth(1).tap()
    assert not guide.locator(".quiet").count()
    guide.locator("header button").tap()
    assert page.evaluate("localStorage.getItem('wimpeltal.productionGuideSeen')") == "1"
    q("#game-hud").wait_for()
    def check_speed():
        hud("game").wait_for()
        hud("pause").wait_for()
        menu = hud("game").bounding_box()
        for key in ("pause","play","fast"):
            rect = hud(key).bounding_box()
            if key == "fast" and rect:
                assert hud("fast").locator("svg").is_visible()
                assert not hud("fast").text_content()
            if key == "fast" and not rect:
                continue
            assert rect["y"] == menu["y"] and rect["x"] < menu["x"], (rect,menu)
            assert rect["height"] == rect["width"] == menu["height"] == menu["width"] == 44
    check_speed()
    if limited:
        assert hud("fast").is_visible() and hud("fast").get_attribute("data-factor") == "4"
        hud("fast").tap()
        q('[data-hud=fast][aria-pressed=true]').wait_for()
        hud("play").tap()
        q('[data-hud=play][aria-pressed=true]').wait_for()
        assert page.evaluate("0 < maxUpload && maxUpload <= 4096")
        if q("#compact-art").count():
            assert page.evaluate("""() => {
                const urls = performance.getEntriesByType("resource").map(r => new URL(r.name).pathname);
                return Object.keys(JSON.parse(document.querySelector("#compact-art").textContent)).every(file => {
                    const skip = file === "workers-turn.webp";
                    return urls.some(u=>u.endsWith("/compact/"+file)) !== skip &&
                        !urls.some(u=>u.endsWith("/"+file) && !u.endsWith("/compact/"+file));
                });
            }""")
        assert q("#game").evaluate("c => c.width < 310 && c.height === 640")
        assert q("#game").evaluate("c => c.getContext('webgl2').getError() === 0")
    # The clock runs on until the castle stands.
    assert hud("pause").is_disabled()
    snap("sites")
    coords = target(["BuildCastle"])
    assert coords
    page.touchscreen.tap(*coords)
    page.wait_for_timeout(650)
    if q("#game-hud").get_attribute("data-castle") == "false":
        hud("build").tap()
    q("#game-hud[data-castle=true]").wait_for()
    hud("pause").tap()
    q("[data-hud=pause][aria-pressed=true]").wait_for()
    hud("play").tap()
    q("[data-hud=play][aria-pressed=true]").wait_for()
    if hud("sites").get_attribute("aria-pressed") != "true":
        hud("sites").tap()
    snap("castle")
    hq = target(["Castle"])
    assert hq
    # Freeze recruitment and promotions while comparing both realm-wide views.
    hud("pause").tap()
    q("[data-hud=pause][aria-pressed=true]").wait_for()
    page.touchscreen.tap(*hq)
    ranks = q(".castle-army:visible")
    ranks.wait_for()
    assert q(".stocks:visible [data-action=ShowResourceDirections]").evaluate("""b=>{
        const close=b.parentElement.querySelector(".hub-close");
        return b.offsetHeight===close.offsetHeight && (innerWidth<=520 ||
            Math.abs(close.offsetLeft-b.offsetLeft-b.offsetWidth)<12);
    }""")
    assert ranks.locator("canvas").count() == 5
    assert ranks.locator("h3 strong").count() == 0
    values = [int(v) for v in ranks.locator("div strong").all_text_contents()]
    assert len(values) == 5 and sum(values) > 0, values
    labels = ranks.locator("span").all_text_contents()
    guard = q(".stocks:visible .castle-guard")
    guard.wait_for()
    assert q(".stocks:visible .bow-post").is_hidden()  # Mission 1
    assert q(".stocks:visible .realm-archers").is_hidden()
    goal = guard.locator(".guard-target")
    wanted = int(goal.inner_text())
    guard.locator("[data-action=IncreaseCastleKnights]").tap()
    page.wait_for_function("n => +document.querySelector('.guard-target').value === n", arg=wanted+1)
    guard.locator("[data-action=DecreaseCastleKnights]").tap()
    page.wait_for_function("n => +document.querySelector('.guard-target').value === n", arg=wanted)
    snap("castle-knights")
    ranks.locator("canvas").last.tap()
    q("#game-hint:visible").wait_for()
    assert labels[-1] in q("#game-hint").inner_text() and "5/5" in q("#game-hint").inner_text()
    assert q(".stocks:visible [data-action=RequestDemolition]").count() == 0
    q(".stocks:visible .hub-close").tap()
    q("#game-menus").wait_for(state="hidden")
    hud("stats").tap()
    q("[data-action=ShowSettlerStats]").tap()
    people = q("[data-hub=people]:visible")
    army = people.locator(".castle-army")
    army.wait_for()
    assert army.locator("canvas").count() == 5
    assert army.locator("span").all_text_contents() == labels
    assert [int(v) for v in army.locator("strong").all_text_contents()] == [sum(values), *values]
    civilians = people.locator(".workforce")
    assert civilians.locator("canvas").count() == 18
    if limited:
        assert people.locator(".castle-army canvas, .workforce canvas").evaluate_all("""icons => icons.every(c => {
            if (c.width !== 96 || c.height !== 96) return false;
            const rgba = c.getContext("2d").getImageData(0,0,c.width,c.height).data;
            return rgba.some((b,i) => i % 4 === 3 && b > 128);
        })""")
    assert not set(labels).intersection(civilians.locator("span").all_text_contents())
    workers = sum(int(v) for v in civilians.locator("strong").all_text_contents())
    assert int(people.locator(".civilian-jobs h3 strong").inner_text()) == workers
    assert int(people.locator("footer strong").inner_text()) == workers + sum(values)
    for w,h in ((320,568),(568,320),(390,844)):
        page.set_viewport_size({"width":w,"height":h})
        snap(f"settler-knights-{w}")
        assert army.locator("div").evaluate_all("rows => rows.every(r => r.scrollWidth <= r.clientWidth + 1)")
    people.locator(".hub-close").tap()
    hud("play").tap()
    q("[data-hud=play][aria-pressed=true]").wait_for()
    q("[data-hud=sites][aria-pressed=false]").wait_for()
    # Outside taps cancel the road preview and do not also open the building
    # or change the selected flag. A drag starting there stays a gesture.
    flag = target(["Flag"])
    assert flag
    page.touchscreen.tap(*flag)
    q("[data-action-code=BuildRoad]").wait_for()
    hud("build").tap()
    q("[data-action-code=BuildRoadStarred]").wait_for()
    page.touchscreen.tap(62,155)
    q("[data-action-code=BuildRoad]").wait_for()
    assert q("#game-menus").is_hidden()
    if hud("sites").get_attribute("aria-pressed") != "true":
        hud("sites").tap()
        q("[data-hud=sites][aria-pressed=true]").wait_for()
    panel = q("[data-hub=construction]")
    tabs = q(".build-tabs button")

    def open_site(site):
        assert site
        page.touchscreen.tap(*site)
        page.wait_for_timeout(700)
        if not panel.is_visible():
            hud("build").tap()
        panel.wait_for()

    # Large sites by the northern, unclaimed border. Only there the menu opens with the military tab.
    for radius in range(196, 60, -12):
        site = target(["BuildLarge"], radius, north=True)
        if not site:
            continue
        open_site(site)
        if tabs.last.get_attribute("aria-pressed") == "true":
            break
        panel.locator(".hub-close").tap()
        q("#game-menus").wait_for(state="hidden")
    assert tabs.count() == 3 and tabs.last.get_attribute("aria-pressed") == "true"
    assert panel.locator("[data-build=Tower][data-action]").is_visible()
    snap("frontier")
    for tab in (tabs.first, tabs.last, tabs.nth(1)):
        tab.tap()
        missing = panel.locator("[data-build]").evaluate_all("""buttons => buttons.filter(button => {
            const icon = button.querySelector("canvas");
            if (!icon) return true;
            const rgba = icon.getContext("2d").getImageData(0,0,icon.width,icon.height).data;
            let solid = 0;
            for(let i=3;i<rgba.length;i+=4) if(rgba[i]>128) solid++;
            return solid < icon.width*icon.height*.06;
        }).map(b=>b.dataset.build)""")
        assert not missing, missing
    assert panel.locator("[data-build=Sawmill]").is_visible()
    for building in ("Brewery", "Tavern"):
        choice = panel.locator(f"[data-build={building}][data-action='Build:{building}']")
        choice.scroll_into_view_if_needed()
        assert choice.bounding_box()["height"] >= 44
        assert choice.evaluate("b => b.scrollWidth <= b.clientWidth + 1")
    panel.locator(".hub-close").tap()
    q("#game-menus").wait_for(state="hidden")
    if hud("sites").get_attribute("aria-pressed") != "true":
        hud("sites").tap()
        q("[data-hud=sites][aria-pressed=true]").wait_for()
    open_site(target(["BuildLarge"],70) or target(["BuildSmall"],70))
    snap("build")
    bounds = panel.bounding_box()
    assert "Lumberjack" in tabs.first.get_attribute("data-choices")
    assert "Tower" in tabs.last.get_attribute("data-choices")
    if tabs.count() == 3:
        assert "Sawmill" in tabs.nth(1).get_attribute("data-choices")
        assert tabs.nth(1).get_attribute("aria-pressed") == "true"
        tabs.first.tap()
    else:
        assert tabs.first.get_attribute("aria-pressed") == "true"
    swipe(270, int(bounds["y"]+bounds["height"]*.47), -162, 1)
    assert q(".build-tabs button").nth(1).get_attribute("aria-pressed") == "true"
    swipe(95, int(bounds["y"]+bounds["height"]*.47), 165, 2)
    assert q(".build-tabs button").first.get_attribute("aria-pressed") == "true"
    tabs.last.tap()
    snap("military")
    assert bounds == panel.bounding_box()
    page.set_viewport_size({"width":844,"height":390})
    snap("landscape")
    page.set_viewport_size({"width":390,"height":844})
    q(".build-tabs button").first.tap()
    q("[data-build=Lumberjack]").tap()
    q("#game-menus").wait_for(state="hidden")
    # Placing the site selects its flag, before the first delivery.
    q("[data-action-code=DestroySite]").wait_for()
    hud("secondary").tap()
    assert FLAG.lower() in q("[data-hub=demolish]:visible h2").inner_text().lower()
    q("[data-hub=demolish]:visible [data-action=CloseBox]").tap()
    q("#game-menus").wait_for(state="hidden")
    q("[data-action-code=DestroySite]").wait_for()
    hud("secondary").tap()
    q("[data-hub=demolish]:visible [data-action=Demolish]").tap()
    q("#game-menus").wait_for(state="hidden")
    # Both a connected and a detached flag would still offer road construction.
    q("[data-action-code=BuildRoad]").wait_for(state="hidden")
    q("[data-action-code=DestroySite]").wait_for(state="hidden")
    if hud("sites").get_attribute("aria-pressed") != "true":
        hud("sites").tap()
        q("[data-hud=sites][aria-pressed=true]").wait_for()
    site = target(["BuildSmall"],70) or target(["BuildLarge"],70)
    assert site
    page.touchscreen.tap(*site)
    page.wait_for_timeout(700)
    if not panel.is_visible():
        hud("build").tap()
    panel.wait_for()
    q(".build-tabs button").first.tap()
    q("[data-build=Lumberjack]").tap()
    q("#game-menus").wait_for(state="hidden")
    page.touchscreen.tap(*site)
    q(".workplace:visible").wait_for()
    # Putting a site first comes with a later mission.
    assert q(".workplace:visible .site-priority").count() == 0
    snap("worksite")
    assert not q(".workplace-store strong").count()
    # An unconnected lumberjack site needs two planks and no stone.
    strip = q(".workplace:visible .stock-units")
    stock_label = strip.get_attribute("aria-label")
    assert strip.count() == 1 and (stock_label == "Bretter · Vor Ort 0 · Fehlt noch 2" if GERMAN
        else stock_label.count(" · ") == 2 and stock_label.endswith(" 2") and " 0 · " in stock_label), stock_label
    assert q(".workplace-store h3").count() == 0
    assert strip.locator(".stock-missing").count() == 2
    assert strip.locator("canvas").evaluate_all("""icons => icons.length === 2 && icons.every(icon => {
        const opacity = Number(getComputedStyle(icon).opacity);
        return opacity > 0 && opacity < .35 && icon.clientWidth > 0 &&
            getComputedStyle(icon.parentElement, "::after").borderTopStyle === "dashed" &&
            icon.getBoundingClientRect().top === icons[0].getBoundingClientRect().top;
    })""")
    q(".workplace [data-action=RequestDemolition]").tap()
    decision = q("[data-hub=demolish]:visible")
    decision.wait_for()
    assert FLAG.lower() in decision.locator("h2").inner_text().lower()
    snap("demolition")
    assert decision.locator("footer button").evaluate_all("buttons => buttons.length === 2 && buttons.every(b=>b.clientHeight>=42)")
    decision.locator("[data-action=CloseBox]").tap()
    q("#game-menus").wait_for(state="hidden")
    page.touchscreen.tap(*site)
    q(".workplace:visible").wait_for()
    q(".workplace:visible [data-action=RequestDemolition]").tap()
    decision.locator("[data-action=Demolish]").tap()
    q("#game-menus").wait_for(state="hidden")
    assert q("[data-action-code=DestroyBuilding]:visible").count() == 0
    page.set_viewport_size({"width":1024,"height":768})
    for key in ("survey", "map", "sites"):
        toggle = hud(key)
        if toggle.get_attribute("aria-pressed") == "true":
            toggle.tap()
        page.mouse.move(5, 5)
        toggle.evaluate("el=>el.blur()")
        def paint():
            return toggle.evaluate("""el=>{
                const c=getComputedStyle(el);
                return [c.backgroundImage,c.backgroundColor,c.borderTopColor,c.color]
            }""")
        page.wait_for_timeout(190)
        neutral = paint()
        toggle.tap()
        q(f"[data-hud={key}][aria-pressed=true]").wait_for()
        page.wait_for_timeout(190)
        active = paint()
        assert active != neutral, key
        toggle.tap()
        q(f"[data-hud={key}][aria-pressed=false]").wait_for()
        page.wait_for_timeout(190)
        assert paint() == neutral, (key, neutral, paint())
    page.set_viewport_size({"width":390,"height":844})
    # Moving the view must neither consume a selection nor dispatch a worker.
    if hud("sites").get_attribute("aria-pressed") != "true":
        hud("sites").tap()
    hud("map").tap()
    hud("survey").tap()
    assert q("#game.surveying").count() == 1
    assert "zoom-in" in q("#game").evaluate("el => getComputedStyle(el).cursor")
    hud("survey").tap()
    assert hud("survey").get_attribute("aria-pressed") == "false"
    assert not q("#game.surveying").count() and q("#survey-hint").is_hidden()
    assert not q(".survey-marker").count()
    hud("survey").tap()
    swipe(126,290,18,2)
    swipe(120,320,-8,0,True)
    for tool in ("sites", "map", "survey"):
        assert hud(tool).get_attribute("aria-pressed") == "true", tool
    assert q(".survey-marker").count() == 0
    # One tap sends one worker. The next tap on the same flag selects it.
    destination = target(["Flag"])
    assert destination
    page.touchscreen.tap(*destination)
    q(".survey-marker").wait_for(state="attached")
    for tool in ("sites", "survey"):
        q(f"[data-hud={tool}][aria-pressed=false]").wait_for()
    assert q("#minimap").is_visible() and hud("map").get_attribute("aria-pressed") == "true"
    hud("map").tap()
    q("#minimap").wait_for(state="hidden")
    assert not q("#game.surveying").count()
    assert hud("play").get_attribute("aria-pressed") == "true"
    page.touchscreen.tap(*destination)
    q("[data-action-code=BuildRoad]").wait_for()
    assert q(".survey-marker").count() == 1
    hud("pause").tap()
    pin = q(".survey-marker[data-state=paused]")
    pin.wait_for()
    bounds = pin.bounding_box()
    swipe(bounds["x"]+bounds["width"]/2, bounds["y"]+bounds["height"]/2,20,4)
    assert pin.count() == 1, "Dragging a search icon must not cancel"
    pin.tap()
    q(".survey-marker").wait_for(state="detached")
    assert q("#game-menus").is_hidden() and hud("pause").get_attribute("aria-pressed") == "true"
    hud("play").tap()
    hud("build").tap()
    q("[data-action-code=BuildRoadStarred]").wait_for()
    swipe(126,290,32,2)
    swipe(120,320,-10,0,True)
    assert hud("build").get_attribute("data-action-code") == "BuildRoadStarred"
    page.touchscreen.tap(62,155)
    q("[data-action-code=BuildRoad]").wait_for()
    page.set_viewport_size({"width":844,"height":390})
    check_speed()
    hud("game").tap()
    snap("game-menu")
    page.set_viewport_size({"width":320,"height":568})
    snap("game-portrait")
    assert not q("#menu-clock").is_hidden()
    assert not q("[data-hub=game] :is([data-endgame],[data-action=ShowPlayerStatistics])").count()
    for action in ("ShowOptions","ShowSave","ShowQuit"):
        q("[data-hub=game] [data-action="+action+"]").tap()
        q(".game-menu:visible .menu-back").tap()
        q("[data-hub=game]").wait_for()
    q("[data-action=ShowOptions]").tap()
    q(".game-options").wait_for()
    for preset, speed in (("medium",4),("high",8),("low",4),("auto",0)):
        graphics.select_option(preset)
        if speed:
            q(".game-menu:visible .hub-close").tap()
            expected = 4 if limited else speed
            page.wait_for_function("""expected => {
                const button = document.querySelector('[data-hud=fast]');
                return expected === 1 ? button.hidden :
                    !button.hidden && button.dataset.factor === String(expected) &&
                    !button.textContent && button.querySelector("svg").getBoundingClientRect().width > 0;
            }""", arg=expected)
            hud("game").tap()
            q("[data-action=ShowOptions]").tap()
            graphics.wait_for()
    q(".game-menu:visible .hub-close").tap()
    hud("stats").tap()
    snap("settlement")
    assert not q("[data-action=ShowKnightLevel]").count()
    q("[data-hub=statistics] .guide-link").tap()
    guide.locator(".menu-back").tap()
    assert q("[data-hub=statistics]").is_visible()
    q(".game-menu:visible .hub-close").tap()
    hud("military").tap()
    military = q(".knights:visible")
    military.wait_for()
    assert military.locator(".garrison .post-settings input").count() == 2
    assert not military.locator(".castle-guard, .auto-training").count()
    zones = military.locator(".post-zones button")
    assert zones.count() == 3
    zones.last.tap()
    assert zones.last.get_attribute("aria-pressed") == "true"
    # Swapping knights and recruiting orders come with later missions.
    assert not military.locator(".knight-swap:visible, [data-page=recruit]:visible").count()
    snap("military")
    for sheet in ("troops", "guard"):
        military.locator(f"[data-page={sheet}]").tap()
        military.locator(f"[data-sheet={sheet}]").wait_for()
        assert military.evaluate("e=>e.scrollWidth<=e.clientWidth+1"), sheet
        snap("military-" + sheet)
    military.locator(".hub-close").tap()
    hud("stats").tap()
    q("[data-hub=statistics]").wait_for()
    q("[data-action=ShowFoodDistribution]").tap()
    q("[data-hub=rations] .menu-back").tap()
    q("[data-hub=statistics]").wait_for()
    page.set_viewport_size({"width":844,"height":390})
    check_labels()
    assert not q("[data-action=ShowInventoryPriorities]").count()
    q("[data-action=ShowTransportPriorities]").tap()
    snap("transport")
    page.set_viewport_size({"width":360,"height":760})
    snap("transport-small")
    rows = q(".priority-order > li")
    def goods_order():
        return rows.evaluate_all("rows=>rows.map(r=>r.dataset.good)")
    before = goods_order()
    def move_row(source, target, hold):
        start = rows.nth(source).locator(":scope > span").bounding_box()
        end = rows.nth(target).locator(":scope > span").bounding_box()
        swipe(start["x"] + 5, start["y"] + start["height"]/2, 0, end["y"] - start["y"], hold=hold)
    move_row(1, 3, 300)
    assert goods_order()[3] == before[1], "Holding a row label must allow reordering"
    move_row(3, 1, 300)
    assert goods_order() == before
    move_row(3, 1, 0)
    assert goods_order() == before, "Scrolling must not reorder goods"
    if cdp:
        assert q(".priority-order").evaluate("list=>list.scrollTop > 0")
    q(".game-menu:visible .hub-close").tap()
    hud("stats").tap()
    check_labels()
    assert not q("[data-hub=food],[data-action=ShowFoodProductionCycle]").count()
    q("[data-hub=statistics] [data-action=ShowSettlerStats]").tap()
    q(".game-menu:visible .menu-back").tap()
    q("[data-hub=statistics] [data-action=ShowSettlerStats]:focus").wait_for()
    stats = q("[data-hub=statistics]:visible")
    stats.locator("[data-endgame=chronicle]").tap()
    chronicle = q("[data-hub=chronicle]:visible")
    chronicle.locator(".chronicle li[data-kind=castle]").wait_for()
    snap("chronicle")
    chronicle.locator(".menu-back").tap()
    stats.locator("[data-action=ShowPlayerStatistics]").tap()
    report = q("[data-hub=report]:visible")
    race = report.locator(".realm-race")
    race.wait_for()
    tabs = report.locator(".realm-tabs button")
    chart = report.locator(".report-chart")
    assert tabs.count() == 2 and tabs.first.get_attribute("aria-pressed") == "true" and chart.is_hidden()
    assert race.locator(".realm-objective canvas").count() == len(targets)
    live = race.locator(".realm-objective + [role=meter]")
    assert live.evaluate_all("rows => rows.map(row => row.getAttribute('aria-valuemax'))") == targets
    assert live.evaluate_all("rows => rows.every(r => r.scrollWidth <= r.clientWidth + 1)")
    race.locator("summary").tap()
    race.locator("details[open] p").wait_for()
    page.set_viewport_size({"width":320,"height":568})
    snap("report-objectives")
    race.locator("summary").tap()
    tabs.last.tap()
    chart.wait_for()
    assert tabs.last.get_attribute("aria-pressed") == "true" and race.is_hidden()
    page.set_viewport_size({"width":360,"height":760})
    snap("report")
    assert chart.locator(".report-teams button canvas").first.evaluate("c=>c.toDataURL()") == chosen
    assert chart.locator("svg path").count() >= 2
    assert chart.locator(".report-metrics button").count() == 4
    chart.locator(".report-metrics button").nth(1).tap()
    assert chart.locator(".report-metrics button").nth(1).get_attribute("aria-pressed") == "true"
    chart.locator(".report-teams button").first.tap()
    assert chart.locator(".report-teams button").first.get_attribute("aria-pressed") == "true"
    assert chart.evaluate("el => el.scrollWidth <= el.clientWidth + 1")
    rival = chart.locator(".report-teams button").nth(1)
    mark = rival.locator(".player-mark").get_attribute("data-mark")
    rival.tap()
    profile = report.locator(".realm-profile")
    profile.wait_for()
    assert profile.locator(".player-mark").get_attribute("data-mark") == mark
    assert profile.locator(".realm-facts [role=meter]").count() == 5
    assert chart.is_hidden() and race.is_hidden() and tabs.first.is_hidden()
    snap("report-rival")
    page.set_viewport_size({"width":844,"height":390})
    snap("report-rival-landscape")
    report.locator(".menu-back").tap()
    chart.wait_for()
    assert chart.locator(".report-metrics button").nth(1).get_attribute("aria-pressed") == "true"
    tabs.first.tap()
    race.wait_for()
    assert chart.is_hidden() and profile.is_hidden()
    snap("report-objectives-landscape")
    report.locator(".menu-back").tap()
    stats.locator(".hub-close").tap()
    page.set_viewport_size({"width":360,"height":760})
    # Record the actual camera rectangle rather than the dimensions of the
    # minimap itself. A fixed 960x640 frame showed hidden terrain on phones.
    q("#minimap canvas").last.evaluate("""c => {
        const ctx = c.getContext("2d");
        const map = DotNet.invokeMethod("Wimpeltal.Web", "RealmReplay");
        const shape = map.width * 32 / (map.height * 20);
        ctx.strokeRect = function(x, y, w, h) {
            c.cameraAspect = shape * (w/c.width) / (h/c.height);
            CanvasRenderingContext2D.prototype.strokeRect.call(this, x, y, w, h);
        };
    }""")
    hud("map").tap()
    q("#minimap").wait_for()
    page.wait_for_function("document.querySelector('#minimap canvas:last-child').cameraAspect < .56")
    page.set_viewport_size({"width":844,"height":390})
    page.wait_for_function("document.querySelector('#minimap canvas:last-child').cameraAspect > 1.04")
    mini = q("#minimap").bounding_box()
    bar = q("#game-hud").bounding_box()
    assert mini["x"] >= bar["x"] + bar["width"] + 6, (mini, bar)
    assert abs(mini["y"] + mini["height"] - bar["y"] - bar["height"]) < 2, (mini, bar)
    page.set_viewport_size({"width":360,"height":760})
    page.wait_for_function("document.querySelector('#minimap canvas:last-child').cameraAspect < .56")
    mini = q("#minimap").bounding_box()
    assert mini["y"] + mini["height"] < q("#game-hud").bounding_box()["y"]
    q("#minimap canvas").last.evaluate("c => delete c.getContext('2d').strokeRect")
    # Every staggered row must cover the right edge even between samples.
    assert q("#minimap canvas").first.evaluate("""c => {
        const edge = c.getContext('2d').getImageData(c.width-1,0,1,c.height).data;
        return edge.every((v,i) => i%4 !== 3 || v === 255);
    }""")
    snap("minimap")
    def camera():
        return q("#minimap canvas").last.evaluate("c => c.toDataURL()")
    before = camera()
    swipe(266,310,-151,40)
    assert before != camera() and q("#game-menus").is_hidden(), "Pan ignored or triggered a click"
    before = camera()
    swipe(122,300,-63,0,True)
    assert before != camera() and q("#game-menus").is_hidden(), "Pinch ignored or triggered a click"
    snap("zoom")
    if cdp:
        zoomed = camera()
        def fingers(kind, *points):
            cdp.send("Input.dispatchTouchEvent",{"type":kind,"touchPoints":[
                {"id":i+1,"x":x,"y":y} for i,(x,y) in enumerate(points)]})
            page.wait_for_timeout(45)
        # The overview tracks the centre tile. At high zoom a short drag
        # can move the world without changing that tile or the overlay.
        fingers("touchStart",(285,300))
        fingers("touchMove",(190,300))
        fingers("touchMove",(65,300))
        fingers("touchStart",(65,300),(255,300))
        fingers("touchEnd")
        page.wait_for_timeout(300)
        after_drag = camera()
        assert after_drag != zoomed
        fingers("touchStart",(160,300),(240,300))
        fingers("touchEnd")
        page.wait_for_timeout(300)
        assert camera() != after_drag, "Second contact during pan must not reset zoom"
    overview = q("#minimap canvas").first
    bounds = overview.bounding_box()
    # Mission 1 is an island: its map keeps the sea at the edge, the castle is not in the centre.
    castle_at = page.evaluate("""() => {
        const {width,height} = DotNet.invokeMethod("Wimpeltal.Web", "RealmReplay");
        const {cell} = DotNet.invokeMethod("Wimpeltal.Web", "Chronicle").entries.find(e => e.kind === "castle");
        return [(cell % width + .5) / width, (Math.floor(cell / width) + .5) / height];
    }""")
    overview.tap(position={"x":bounds["width"]*castle_at[0],"y":bounds["height"]*castle_at[1]})
    page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',480,320) === 'Castle'")
    overview.tap(position={"x":bounds["width"]*.85,"y":bounds["height"]*.5})
    assert q("#minimap").is_visible()
    home = hud("home")
    home.wait_for(state="visible")
    assert home.evaluate("""b => {
        const rect=b.getBoundingClientRect();
        return rect.width>=44 && rect.height>=44 && rect.left>=0 && rect.right<=innerWidth &&
            rect.bottom<=innerHeight && ["#game-hud","#minimap"].every(selector=>{
                const r=document.querySelector(selector).getBoundingClientRect();
                return rect.right<=r.left || rect.left>=r.right || rect.bottom<=r.top || rect.top>=r.bottom;
            });
    }"""), "Return to castle must remain outside the toolbar and minimap"
    home.tap()
    home.wait_for(state="hidden")
    assert q("#minimap").is_visible()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',480,320)") == "Castle"
    check_mail(page, touch=True, cdp=cdp)
    # First the in-game timer, then a background event. A following
    # transaction waits for the snapshot and revision to commit together.
    manual = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SaveNames')")
    before, after = page.evaluate("""async () => {
        const db = await new Promise((resolve,reject) => {
            const req = indexedDB.open("wimpeltal-recovery");
            req.onsuccess = () => resolve(req.result);
            req.onerror = () => reject(req.error);
        });
        function read() {
            return new Promise((resolve,reject) => {
                const tx = db.transaction("game");
                const store = tx.objectStore("game");
                const rev = store.get("revision"), bytes = store.get("snapshot");
                tx.oncomplete = () => resolve([rev.result, bytes.result?.length]);
                tx.onabort = () => reject(tx.error);
            });
        }
        const before = await read();
        Object.defineProperty(document, "hidden", {configurable:true,value:true});
        document.dispatchEvent(new Event("visibilitychange"));
        window.dispatchEvent(new Event("pagehide"));
        const after = await read();
        db.close();
        return [before,after];
    }""")
    assert before[0] and before[1] > 1024 and after[0] != before[0] and after[1] > 1024, (before, after)
    page.set_viewport_size({"width":390, "height":844})
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    try:
        q("#front-menu").wait_for(timeout=60000)
    except Exception:
        print(name, "startup errors", watch.problems(), flush=True)
        print(q("body").inner_text(timeout=3000)[-300:], flush=True)
        raise
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SaveNames')") == manual
    resume = q("[data-menu=resume]")
    resume.wait_for()
    for width, height in ((320,568), (568,320), (390,844)):
        page.set_viewport_size({"width":width, "height":height})
        snap(f"resume-{width}")
        box = resume.bounding_box()
        assert box["height"] >= 44 and box["y"] >= 0 and box["y"] + box["height"] <= height, box
    resume.tap()
    q("#game-hud[data-castle=true]").wait_for(timeout=30000)
    hud("game").tap()
    q('.hub-cards [data-action=ShowQuit]:visible').wait_for()
    assert page.evaluate("""() => {
        const bg = selector => getComputedStyle(document.querySelector(selector)).backgroundImage;
        const quit = bg('.hub-cards [data-action=ShowQuit]');
        return quit !== "none" && quit === bg('[data-menu=quit]');
    }""")
    q(".hub-cards [data-action=ShowQuit]:visible").tap()
    q("#save-leave").wait_for()
    q("[data-hub=quit] [data-action=CloseBox]").tap()
    hud("game").tap()
    q(".hub-cards [data-action=ShowSave]:visible").tap()
    q("#slot-name").fill("Touch cancel")
    from keyboard_viewport import check_keyboard
    check_keyboard(page, "#slot-name")
    q("[data-hub=save] .hub-close").tap()
    q("[data-hub=save]").wait_for(state="hidden")
    for action in ("sites", "map"):
        control = hud(action)
        previous = control.get_attribute("aria-pressed")
        control.tap()
        q(f'[data-hud={action}][aria-pressed={"false" if previous == "true" else "true"}]').wait_for()
        control.tap()
        q(f'[data-hud={action}][aria-pressed={previous}]').wait_for()
    # Keep the immediate-save-and-exit case free of intervening HUD actions.
    hud("game").tap()
    q(".hub-cards [data-action=ShowSave]:visible").tap()
    q("#slot-name").fill("Touch exit")
    q("#slot-write").tap()
    q("[data-hub=save]").wait_for(state="hidden")
    manual = sorted([*manual, "Touch exit"])
    hud("game").tap()
    q(".hub-cards [data-action=ShowQuit]:visible").tap()
    q("#front-menu").wait_for()
    assert q("[data-hub=quit]").is_hidden()
    resume.wait_for(state="hidden")
    harness.reload(page)
    try:
        q("#front-menu").wait_for(timeout=60000)
    except Exception:
        print(name, "startup errors", watch.problems(), flush=True)
        print(q("body").inner_text(timeout=3000)[-300:], flush=True)
        raise
    assert resume.is_hidden()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','SaveNames')") == manual
    print(name, "periodic snapshot, background, resume and explicit quit passed", flush=True)
    # The single introduction starts directly and follows live construction
    # orders even before the first building has been completed.
    q("[data-menu=tutorial]").tap()
    guide = q("#tutorial-guide")
    q("#tutorial-guide[data-job=Castle]").wait_for(timeout=90000)
    assert hud("build").get_attribute("data-action-code") != "BuildCastle"
    assert not q("#founding-deposits").is_visible()
    if LANG == "de":
        assert "Wähle einen Burgplatz" in guide.inner_text()
    coords = target(["BuildCastle"])
    assert coords
    page.touchscreen.tap(*coords)
    q("[data-hud=build].lesson-target[data-action-code=BuildCastle]").wait_for()
    assert hud("build").evaluate("b=>getComputedStyle(b,'::before').pointerEvents === 'none'")
    assert "Gold" in guide.inner_text()
    if hud("build").get_attribute("data-icon") == "home":
        assert hud("secondary").is_hidden()
        assert hud("secondary").get_attribute("data-action-code") == "DestroyInactive"
        deposits = q("#founding-deposits")
        assert deposits.is_visible() and deposits.locator(".mine-sign").count() == 4
        assert deposits.locator(".site-ore > div > div[style*='width']").count() == 4
        assert deposits.evaluate("e => getComputedStyle(e).pointerEvents === 'none'")
        assert q("#guide-body h3 canvas").evaluate("""c => {
            const button = document.querySelector('[data-hud=build] canvas');
            const data = c.getContext("2d").getImageData(0,0,c.width,c.height).data;
            let cloth = 0;
            for (let i=0;i<data.length*.12;i+=4)
                if (data[i+1]-data[i]>55 && data[i+2]-data[i]>55 && data[i+3]>100) cloth++;
            if (cloth <= 4 || c.width !== button.width || c.height !== button.height) return false;
            const target = button.getContext("2d").getImageData(0,0,c.width,c.height).data;
            return data.every((v,i) => v === target[i]);
        }""")
    assert guide.locator("button").inner_text().startswith("1/5")
    assert guide.locator("button").bounding_box()["height"] >= 44
    for width, height in ((320,568), (568,320), (768,1024), (1180,820), (390,844)):
        page.set_viewport_size({"width":width, "height":height})
        snap(f"tutorial-{width}")
        if q("#founding-deposits").is_visible():
            panel = q("#founding-deposits")
            assert panel.locator(".mine-sign:visible").count() == 0
            assert panel.locator(".site-ore canvas:visible").count() == 4
            assert panel.bounding_box()["height"] <= (80 if width < height and width <= 700 else 140)
            assert panel.evaluate("""panel => {
                const r = panel.getBoundingClientRect();
                const menu = document.querySelector('#mail-dock').getBoundingClientRect();
                const guide = document.querySelector('#tutorial-guide').getBoundingClientRect();
                return r.top >= menu.bottom + 6 && (r.top >= guide.bottom || r.left >= guide.right);
            }"""), (width, height, panel.bounding_box())
            assert panel.evaluate("e => e.scrollWidth <= e.clientWidth + 1")
            assert panel.bounding_box()["y"] + panel.bounding_box()["height"] < q("#game-hud").bounding_box()["y"]
        assert guide.evaluate("""g => {
            const r=g.getBoundingClientRect();
            return !g.contains(document.elementFromPoint(innerWidth/2,innerHeight/2)) &&
                g.scrollWidth<=g.clientWidth+1 && r.top>=0 && r.bottom<=innerHeight &&
                r.left>=0 && r.right<=innerWidth;
        }""")
    guide.locator("button").tap()
    assert q("#guide-body").is_hidden()
    guide.locator("button").tap()
    assert hud("pause").is_disabled()
    if hud("build").get_attribute("data-action-code") != "BuildCastle":
        coords = target(["BuildCastle"])
        assert coords
        page.touchscreen.tap(*coords)
        page.wait_for_timeout(500)
    if q("#game-hud").get_attribute("data-castle") == "false":
        hud("build").tap()
    q("#tutorial-guide[data-job=Lumberjack]").wait_for()
    assert guide.locator("button").inner_text().startswith("2/5")
    hud("pause").tap()
    q("[data-hud=play].lesson-target").wait_for()
    hud("play").tap()
    castle_flag = target(["Flag"])
    assert castle_flag
    if limited:
        assert hud("fast").is_visible() and hud("fast").get_attribute("data-factor") == "4"
        assert "8×" not in guide.inner_text()
    for job, radius, sizes, following in (
        ("Lumberjack", 70, ["BuildSmall"], "Sawmill"),
        ("Sawmill", 92, ["BuildLarge"], "Stonecutter"),
        ("Stonecutter", 92, ["BuildSmall", "BuildLarge"], "Hut"),
        ("Hut", 115, ["BuildSmall", "BuildLarge"], "done"),
    ):
        if hud("sites").get_attribute("aria-pressed") != "true":
            hud("sites").tap()
            q("[data-hud=sites][aria-pressed=true]").wait_for()
        site = target(sizes, radius)
        assert site, job
        page.touchscreen.tap(*site)
        page.wait_for_timeout(650)
        if not q("[data-hub=construction]").is_visible():
            hud("build").tap()
        marker = q("[data-hub=construction] .lesson-target:visible").first
        marker.wait_for()
        def centered_arrow():
            # The tab is replaced by the building as the target. Resolve it
            # again on each frame so a detached tab cannot pass or fail the check.
            page.wait_for_function("""job => {
                const panel = document.querySelector('[data-hub=construction]');
                const visible = button => button && button.clientWidth > 0;
                const item = panel?.querySelector('[data-build="' + job + '"]');
                const button = visible(item) ? item : panel?.querySelector('.build-tabs .lesson-target');
                if (!visible(button) || !button.classList.contains('lesson-target')) return false;
                const css = getComputedStyle(button, '::before');
                return Math.abs(parseFloat(css.left) + parseFloat(css.marginLeft) +
                    parseFloat(css.width)/2 - button.clientWidth/2) < 1;
            }""", arg=job, timeout=5000)
        centered_arrow()
        if not q(f"[data-build={job}]:visible").count():
            q(".build-tabs .lesson-target").tap()
            centered_arrow()
        q(f"[data-build={job}].lesson-target").tap()
        q("[data-action-code=BuildRoad].lesson-target").wait_for()
        assert guide.get_attribute("data-job") == job
        if job == "Lumberjack":
            snap("tutorial-road")
        hud("build").tap()
        q("[data-action-code=BuildRoadStarred]").wait_for()
        page.touchscreen.tap(*castle_flag)
        # On completion Jost moves into the chain dialog until it closes.
        q(f"#tutorial-guide[data-job={following}]").wait_for(state="attached" if following == "done" else "visible")
    chains = q("#production-guide")
    chains.wait_for()
    assert chains.locator("#chain-tip").is_visible()
    assert chains.locator("[data-chain=Sawmill][aria-pressed=true]").count() == 1
    assert chains.locator("[data-chain=Lumberjack]:not(.quiet)").count() == 1
    assert chains.locator("[data-chain=Farm].quiet").count() == 1
    snap("tutorial-chains")
    chains.locator("footer > button").tap()
    chains.wait_for(state="detached")
    q("#tutorial-guide[data-job=done]").wait_for()
    snap("tutorial-done")
    assert guide.locator("button").inner_text().startswith("5/5")
    if LANG == "de":
        assert "Jost" in guide.inner_text()
    if LANG in ("sv", "tr"):
        assert "Jost" not in guide.inner_text()
    if hud("fast").is_hidden():
        assert "8×" not in guide.inner_text() and "4×" not in guide.inner_text()
    else:
        assert hud("fast").locator("svg").is_visible() and not hud("fast").text_content()
        assert hud("fast").get_attribute("data-factor") + "×" in guide.inner_text()
    # Tablet widths exceed the phone breakpoint. The document must never
    # consume a downward drag on the map as scrolling or pull-to-refresh.
    page.set_viewport_size({"width":1024,"height":768})
    for button in page.locator(".hud-playback button:visible").all():
        bounds = button.bounding_box()
        assert bounds["width"] >= 44 and bounds["height"] >= 44, bounds
    assert page.evaluate("""() => [document.documentElement,document.body,
        document.querySelector('#stage')].every(el=>getComputedStyle(el).overscrollBehaviorY==="none")""")
    if page.evaluate("document.fullscreenEnabled"):
        hud("game").tap()
        q("[data-action=ShowOptions]").tap()
        q(".game-options input[type=checkbox]").nth(2).tap()
        page.wait_for_function("document.fullscreenElement === document.querySelector('#stage')")
        q(".game-options:visible .hub-close").tap()
        swipe(500,82,0,245)
        assert page.evaluate("document.fullscreenElement?.id === 'stage' && scrollY === 0")
        page.evaluate("document.exitFullscreen()")
    watch.check(name)
    browser.close()
    print(name, "touch, orientation and menu checks passed")


names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"),
                         reason="phone gestures are injected by Chrome CDP or Firefox DOM events; not wired for WebKit")
import contextlib
import tempfile
with contextlib.ExitStack() as stack, sync_playwright() as p:
    if os.environ.get("WIMPELTAL_SYNC_TEST"):
        db = Path(stack.enter_context(tempfile.TemporaryDirectory())) / "sync.db"
        url = stack.enter_context(harness.serve(url, sync_db=db))
    else:
        url = stack.enter_context(harness.package_url(url))
    for name in names:
        with harness.browser(p, name) as browser:
            if os.environ.get("WIMPELTAL_COOP_TOUCH"):
                # The co-op test uses a disposable touch page, including
                # portrait/landscape changes during a standing order.
                from coop_trade import play
                play(browser, name, url, out)
            check(browser, name)
