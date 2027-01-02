"""Compare the waiting room before/after changing seats and team size."""
from pathlib import Path
import sys
import tempfile

from playwright.sync_api import expect, sync_playwright
import harness
from multi_four import RULESET, exchange, player


def check_pending_lobby(host, name, out):
    # Hold a real configure request between tap and reply. Final screenshots alone
    # missed the two to four frames where iOS hid the arrows and moved every row.
    host.set_viewport_size(dict(width=874, height=402))
    panel = host.locator("#mp-panel")
    island = panel.locator(".setup-island button").nth(1)
    waiting = []

    def hold(route):
        data = route.request.post_data_json
        if data and data.get("op") == "multi" and data.get("action") == "configure":
            waiting.append(route)
        else:
            route.fallback()

    def release():
        # A poll already in flight can precede the settings request.
        for _ in range(200):
            if waiting:
                break
            host.wait_for_timeout(25)
        assert len(waiting) == 1
        return exchange(host, "configure", waiting.pop().continue_)

    def appearance():
        return panel.evaluate("""p => [p.scrollTop, ...Array.from(
            p.querySelectorAll('button,select,input[type=range]')).filter(n => n.getClientRects().length && !n.matches('.setup-ships')).map(n => {
            const {x,y,width,height} = n.getBoundingClientRect();
            const {appearance,backgroundColor,opacity} = getComputedStyle(n);
            // Buttons intentionally change colour on hover and selection.
            // The ships switch of the one-island world shares the row of the goals.
            const goal = n.matches('.setup-victory button');
            return [n.id,!goal && x,y,!goal && width,height,appearance,n.matches("select") && backgroundColor,opacity,n.disabled];
        })]""")

    host.route("**/save-sync", hold)
    before = appearance()
    island.tap()
    expect(panel).to_have_attribute("aria-busy", "true")
    host.wait_for_timeout(100)
    assert appearance() == before, (name, before, appearance())
    # Raw touch also exercises the input lock. A locator tap would auto-wait.
    box = panel.locator(".setup-rivers button").first.bounding_box()
    host.touchscreen.tap(box["x"]+box["width"]/2, box["y"]+box["height"]/2)
    host.screenshot(path=out / f"{name}-pending.png", mask=[host.locator("#mp-share")])
    reply = release()
    assert reply["island"] == 1 and reply["rivers"] == 1
    expect(island).to_have_attribute("aria-pressed", "true")
    expect(panel).not_to_have_attribute("aria-busy", "true")
    assert appearance() == before, (name, before, appearance())
    # Switching back with Enter must not send Tab to the invite field below the fold.
    other = panel.locator(".setup-island button").first
    other.press("Enter")
    expect(panel).to_have_attribute("aria-busy", "true")
    host.keyboard.press("Tab")
    expect(panel).to_be_focused()
    assert appearance() == before
    assert release()["island"] == 0
    host.unroute("**/save-sync", hold)
    expect(other).to_be_focused()


def check(browser, url, name, out):
    errors = []
    host = player(browser, url, 0, errors)
    q = host.locator
    assert q("#mp-open").get_attribute("title") is None
    expect(q("#mp-open")).to_have_attribute("data-tip", "Jeder gegen jeden · Koop gegen KI")

    def contacts(route):
        data = route.request.post_data_json
        if data and data.get("op") == "friends" and data.get("action") == "list":
            route.fulfill(json=dict(friends=[dict(name="Mira", id="local-friend", avatar=3)],
                                    incoming=[], outgoing=[], sent=[], invites=[], results=[]))
        else:
            route.continue_()

    def select(key, value):
        control = q("#mp-" + key)
        expect(control).to_be_enabled()
        return exchange(host, "configure", lambda: control.select_option(str(value)))

    def measure(mode, n=2):
        sizes = {}
        for width, height in [(402, 812), (390, 844), (320, 568), (667, 320), (1024, 768)]:
            host.set_viewport_size(dict(width=width, height=height))
            for seat in (0, n, n-1, 2*n-1):
                button = q("#mp-players button").nth(seat)
                button.tap()
                expect(button).to_have_attribute("aria-pressed", "true")
                assert q("#mp-skill").is_visible() == (seat >= n)
                metrics = q("#mp-panel").evaluate("""p => {
                    const box = n => n.getBoundingClientRect(), v = p.querySelector('#mp-values');
                    const {height, top} = box(p);
                    const inputs = [...v.querySelectorAll("input")];
                    return [top, height, p.scrollHeight, box(v).height,
                            p.scrollWidth - p.clientWidth,
                            Math.min(...inputs.map(i => box(i).height))];
                }""")
                sizes.setdefault(width, []).append(metrics)
                if width == 402 and seat in (0, n):
                    host.screenshot(path=out / f"{name}-{mode}-{seat}.png", mask=[q("#mp-share")])
        print(name, mode, {w: [m[3] for m in values[:2]] for w, values in sizes.items()}, flush=True)
        return sizes

    host.route("**/save-sync", contacts)
    initial = exchange(host, "host", q("#mp-create").tap)
    assert (initial["ruleset"],initial["mapSize"],initial["island"],initial["rivers"],initial["victory"],initial["tribock"]) == (RULESET,4,0,1,0,False)
    expect(q("#mp-map option")).to_have_count(5)
    rules = q("#mp-rules")
    assert rules.locator("button").evaluate_all("""bs=>bs.length===9 && bs.every(b=>
        !b.textContent.trim() && b.dataset.tip && b.getAttribute('aria-label')===b.dataset.tip)""")
    check_pending_lobby(host, name, out)
    assert select("map",7)["mapSize"] == 7
    assert select("map",4)["mapSize"] == 4
    if q("#mp-ai").input_value() != "2":
        select("ai", 2)
    assert exchange(host,"configure",rules.locator(".setup-island button").nth(2).tap)["island"] == 2
    assert exchange(host,"configure",rules.locator(".setup-island button").nth(1).tap)["island"] == 1
    assert exchange(host,"configure",rules.locator(".setup-rivers button").last.tap)["rivers"] == 2
    assert exchange(host,"configure",rules.locator(".setup-victory button").last.tap)["victory"] == 1
    q("#mp-players button").nth(2).tap()
    expect(q("#mp-character option")).to_have_count(11)
    expect(q("#mp-character")).to_have_value("0")
    toggle = rules.locator(".setup-tribock:not(.setup-ships)")
    assert exchange(host,"configure",toggle.tap)["tribock"]
    response = select("character",20)
    assert response["characters"] == [20,0]
    response = exchange(host,"configure",q("#mp-next").tap)
    assert response["faces"] == [6,5] and response["characters"] == [20,0]
    q("#mp-traits .info-dot").tap()
    expect(q("#mp-traits .character-description")).to_be_visible()
    host.set_viewport_size(dict(width=320,height=568))
    host.screenshot(path=out/f"{name}-fan.png",mask=[q("#mp-share")])
    if name == "chrome":
        # Change both the browser strings and the live WASM portrait catalogue.
        for lang in "en fr it nl es pt pl sv tr zh hi ar de".split():
            host.evaluate("""async lang=>{
                const {withLanguage} = await import('./language.js');
                await new Promise(done=>withLanguage(lang,()=>{
                    DotNet.invokeMethod('Wimpeltal.Web','ApplyProfileOptions',Array(9).fill(-1),lang);
                    done();
                }));
            }""",lang)
            expect(q("html")).to_have_attribute("lang",lang)
            expect(q("#mp-character")).to_have_value("20")
            expect(q("#mp-character option")).to_have_count(12)
            assert q("#mp-panel").evaluate("""p=>{
                const s=p.querySelector('#mp-character'), style=getComputedStyle(s);
                const ctx=document.createElement('canvas').getContext('2d');
                ctx.font=style.font;
                const width=s.clientWidth-parseFloat(style.paddingLeft)-parseFloat(style.paddingRight)-21;
                return p.scrollWidth<=p.clientWidth+1 &&
                    [...s.options].every(o=>o.text && ctx.measureText(o.text).width<=width) &&
                    [...p.querySelectorAll('#mp-rules button,#mp-next')].every(b=>b.getAttribute('aria-label'));
            }"""),lang
    q("#mp-players button").last.tap()
    assert select("character",3)["characters"] == [20,3]
    response = exchange(host,"configure",toggle.tap)
    assert response["characters"] == [0,3] and not response["tribock"]
    expect(q("#mp-character option")).to_have_count(11)
    expect(q("#mp-character")).to_have_value("3")
    select("character",0)
    q("#mp-friends .friends-list button").first.wait_for(timeout=12000)
    classic = measure("classic")
    response = exchange(host, "configure", q("#mp-coop").tap)
    assert (response["island"],response["rivers"],response["victory"],response["faces"]) == (1,2,1,[6,5])
    expect(q("#mp-coop")).to_have_attribute("aria-pressed", "true")
    coop = measure("coop")
    assert select("humans", 4)["mapSize"] == 7
    expect(q("#mp-map")).to_be_disabled()
    expect(q("#mp-map option")).to_have_text(["Riesig"])
    expect(q("#mp-players button")).to_have_count(8)
    large = measure("large", 4)
    for rows in large.values():
        assert all(max(column)-min(column) <= 1 for column in zip(*rows)), rows
        assert all(r[4] <= 1 and r[5] >= 43.99 for r in rows), rows
    assert select("humans", 3)["mapSize"] == 5
    expect(q("#mp-map")).to_be_enabled()
    assert select("map", 6)["mapSize"] == 6
    assert select("humans", 2)["mapSize"] == 5
    expect(q("#mp-map")).to_have_value("5")
    assert select("map", 6)["mapSize"] == 6
    q("#mp-players button").first.tap()
    reply = exchange(host, "configure", lambda: q("#mp-supplies").fill("40"))
    assert reply["mapSize"] == 6 and reply["supplies"][0] == 30
    for width in classic:
        rows = classic[width] + coop[width]
        for column in zip(*rows):
            assert max(column) - min(column) <= 1, (name, width, rows)
        for top, height, content, controls, overflow, touch in rows:
            assert controls <= 74 and overflow <= 1 and touch >= 43.99, (name, width, rows)
    assert not errors, errors
    print(name, "stable panel, automatic and explicit map selection passed", flush=True)


if __name__ == "__main__":
    package, out = map(Path, sys.argv[1:3])
    out.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], supported=("chrome","firefox","webkit")):
            with tempfile.TemporaryDirectory() as tmp, harness.serve(package, sync_db=Path(tmp)/"db") as url:
                with harness.browser(pw, name) as browser:
                    check(browser, url, name, out)
