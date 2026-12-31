"""Actual scheduler, fresh matches, reloading, shared profile and language switches."""
from playwright.sync_api import sync_playwright
from advisor_matrix import WEB, HTML, SETUP
import harness


def check(browser, url):
    context = browser.new_context()
    page = context.new_page()
    guard = harness.Guard(page)
    page.route("**/history.html", lambda r: r.fulfill(content_type="text/html", body=HTML))
    page.clock.install(time="2026-01-01T00:00:00Z")
    page.clock.pause_at("2026-01-01T00:01:00Z")
    def open_game(lang):
        page.goto(url+"history.html")
        page.evaluate("""async () => {
            const a=await import('./advisor.js');
            a.rememberWelcome();
            a.setAdvisorEnabled(true);
        }""")
        # Captions count even when audio is unavailable, as in headless WebKit.
        page.evaluate(SETUP.replace("new OfflineAudioContext(1, 1, 48000)", "null")
                      .replace("()=>({audio,volumeNode:null})", "()=>null"), lang)

    def scene(i,expected):
        page.evaluate("rows=>newScene([rows,''])",[
            f"lumberjack,{1000+i},99,-1,0,-1,-1,None",
            "tavern,1509,50,-1,0,-1,-1,None"])
        page.clock.fast_forward(75000)
        page.clock.fast_forward(6000)
        page.locator('#advisor[data-key="'+expected+'"]:visible').wait_for(timeout=4500)
        assert page.evaluate("checked.at(-1)[1]")==expected

    open_game("de")
    scene(0,"lumberjack")
    scene(1,"lumberjack")
    open_game("en")
    scene(2,"lumberjack")
    open_game("de")
    scene(3,"tavern")
    counts = """async () => {
        const h=(await import('./advice-history.js')).adviceHistory();
        return Object.fromEntries(Object.entries(h).map(([k,v])=>[k,v.length]));
    }"""
    assert page.evaluate(counts)==dict(lumberjack=3,tavern=1,welcome=1)
    # Bridge advice bypasses normal ranking. It still respects the same cap.
    for i in range(4):
        page.evaluate("i=>newScene([[], 'bridgeWait,'+(144+i)])",i)
        page.clock.fast_forward(35000)
        if i<3:
            page.locator('#advisor[data-key="bridgeWait"]:visible').wait_for(timeout=4000)
        else:
            assert page.evaluate("checked.length")==0
    assert page.evaluate(counts)["bridgeWait"]==3
    # Race for the last spot in two tabs, with a different topic in flight too.
    show = """async key => (await import('./save-sync.js')).offerAdvice(key,()=>true)"""
    assert page.evaluate(show,"farm") and page.evaluate(show,"farm")
    other = page.context.new_page()
    other.goto(url+"history.html")
    page.evaluate("()=>{window.result=("+show+")('farm')}")
    second = other.evaluate(show,"farm")
    assert int(page.evaluate("result"))+int(second)==1
    assert other.evaluate(show,"attack")
    other.close()
    open_game("en")
    assert page.evaluate(counts)["farm"]==3 and page.evaluate(counts)["attack"]==1
    # Discovering the setting before the tip suppresses it across games and languages.
    def warehouse():
        page.evaluate("newScene([['balanceTip,4294967295,0,-1,0,-1,-1,None'],''])")
        page.clock.fast_forward(75000)
        page.clock.fast_forward(6000)
    page.evaluate("window.dispatchEvent(new Event('wimpeltal-stock-shared'))")
    open_game("de")
    warehouse()
    assert page.locator("#advisor").is_hidden() and page.evaluate(counts)["balanceTip"]==1
    assert not page.evaluate(show,"balanceTip")
    page.evaluate("async()=> (await import('./storage.js')).leaveProfile()")
    open_game("de")
    scene(5,"lumberjack")
    assert page.evaluate(counts)==dict(lumberjack=1,welcome=1)
    warehouse()
    card=page.locator('#advisor[data-key="balanceTip"]:visible')
    card.wait_for(timeout=4500)
    assert "Gleichmässig verteilen" in card.inner_text()
    assert page.locator("#advisor-arrow").is_hidden() and page.evaluate("checked.length")==0
    page.evaluate("window.dispatchEvent(new Event('wimpeltal-stock-shared'))")
    assert card.is_hidden()
    open_game("en")
    warehouse()
    assert page.locator("#advisor").is_hidden() and page.evaluate(counts)["balanceTip"]==1
    guard.check("advisor lifetime")
    context.close()


if __name__=="__main__":
    with harness.serve(WEB) as base,sync_playwright() as pw:
        for name in ("chrome","firefox","webkit"):
            with harness.browser(pw,name) as browser:
                check(browser,base)
                print(name,"3 total, alternate tip, bridge, second tab, new profile OK",flush=True)
