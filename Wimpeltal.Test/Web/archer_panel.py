"""Source-level touch tests of the archer panel. The engine feed is simulated."""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def run(browser, name, url, out, touch=True):
    page = browser.new_page(has_touch=touch, viewport={"width": 320, "height": 568})
    page.goto(url + "garrison.css")
    page.set_content('<!doctype html><div id="game-menus"></div>')
    for sheet in ["wimpeltal", "hud", "distribution", "construction", "garrison", "workplace", "mobile"]:
        page.add_style_tag(url=url + sheet + ".css")
    page.evaluate("""async () => {
        const {prepareArchers} = await import('./bow-post.js');
        const {localize,browserText} = await import('./language.js');
        const {installHints} = await import('./construction.js');
        installHints(document.createElement('canvas'),document.body,()=>[],()=>'',de=>de);
        const {bowyerSheet} = await import('./bowyer.js');
        window.sampleSheet = async (file,n) => {
            const image=new Image();
            image.src="./"+file+".webp";
            await image.decode();
            const w=Math.floor(image.width/n),h=Math.floor(image.height/n);
            const canvas=document.createElement("canvas");
            canvas.width=image.width;
            canvas.height=image.height;
            const context=canvas.getContext("2d");
            context.drawImage(image,0,0);
            if (file==="goods") {
                const {removePaper}=await import("./sheet-grid.js");
                const raw=context.getImageData(0,0,image.width,image.height);
                removePaper(raw.data, image.width, image.height);
                context.putImageData(raw,0,0);
            }
            return {image:canvas,cells:Array.from({length:n*n},(_,i)=>[i%n*w,Math.floor(i/n)*h,w,h])};
        };
        const sheets = {9:await sampleSheet('goods',5),15:{cells:[]},24:await bowyerSheet()};
        window.orders = [];
        window.mount = (lang, post) => {
            localize(lang);
            document.querySelector('#game-menus').innerHTML = '<section class="game-menu ' +
                (post ? 'defenders' : 'stocks') + '"><footer></footer></section>';
            window.state = [31,1,-1,0,0,86,135,255,0,0,0,0,0,post ? 2 : 14,post ? 1 : 10];
            const invoke = (method,menu,...args) => {
                if (menu === 'archer-priority') {
                    orders.push([menu,...args]);
                    state[20] = args[1];
                    return true;
                }
                if (menu !== 'archers') throw new Error(menu);
                if (method === 'DistributionValues') return state;
                orders.push(args);
                return true;
            };
            window.mountStocks = () => {
                window.refresh = prepareArchers(document.querySelector('footer'),sheets,browserText,invoke);
                refresh();
            };
            mountStocks();
        }
    }""")
    panel = page.locator(".bow-post")
    if not touch:
        page.evaluate("mount('de',true);state[2]=100;state[3]=3;refresh()")
        info, tip = panel.locator(".bow-info"), page.locator("#game-hint")
        info.hover()
        tip.wait_for(timeout=2500)
        page.mouse.move(1, 1)
        tip.wait_for(state="hidden", timeout=2500)
        page.evaluate("""async () => {
            const {prepareStocks,stockCounts} = await import('./distribution.js');
            const {bowyerSheet} = await import('./bowyer.js');
            const sheets = {9:{cells:[]},10:{cells:[]},21:{cells:[]},24:await bowyerSheet()};
            prepareStocks(document.querySelector('#game-menus'),sheets,(de,en)=>en);
            window.updateStock = stockCounts;
            updateStock(Array(30).fill(0),[],false);
        }""")
        amounts = page.locator("[data-bow-stock]:visible strong")
        assert amounts.all_text_contents() == ["0","0"]
        page.evaluate("updateStock([...Array(28).fill(0),1,5],[],false)")
        assert amounts.all_text_contents() == ["1","5"]
        page.evaluate("updateStock([...Array(29).fill(0),3],[],true)")
        assert amounts.all_text_contents() == ["0","3"]
        page.evaluate("updateStock(Array(27).fill(0),[],false)")
        assert amounts.count() == 0
        page.close()
        return
    for lang in "de en it fr es nl pt pl tr sv zh hi ar".split():
        for post in (True, False):
            page.evaluate("([lang,p])=>mount(lang,p)", [lang, post])
            assert panel.locator("button[data-bow]:visible").count() == 1
            assert panel.locator("button[data-bow]:visible .bow-item").all_text_contents() == (["2","1"] if post else ["14","10"])
            info, tip = panel.locator(".bow-info"), page.locator("#game-hint")
            assert tip.is_hidden()
            info.tap()
            assert tip.is_visible() and tip.inner_text()
            assert tip.evaluate("p=>p.getBoundingClientRect().bottom <= innerHeight+1")
            page.touchscreen.tap(1,1)
            assert tip.is_hidden()
            assert panel.evaluate("p=>p.scrollWidth <= p.clientWidth+1")
            bounds = panel.locator("button[data-bow]:visible").bounding_box()
            assert bounds["height"] >= 44, (lang, post, bounds)
            if lang == "de" and post:
                panel.locator("button[data-bow]:visible").tap()
                assert page.evaluate("orders.pop()") == [31, 0]
            page.evaluate("state[2]=0;state.push(state[13]-1,state[14],0,0,0,0);refresh()")
            stock = panel.locator(".bow-reserve .workplace-store")
            rows = stock.locator(".stock-units")
            wood, stone = (2,1) if post else (14,10)
            assert rows.count() == 2 and rows.first.locator(":scope > canvas").count() == 1
            assert rows.first.locator(".stock-missing").count() == wood - 1
            assert rows.last.locator(".stock-missing").count() == stone
            assert "/" not in stock.inner_text()
            page.evaluate("state[17]=1;state[18]=1;state[19]=1;refresh()")
            assert "→" not in panel.locator(".bow-reserve").inner_text()
            assert stock.locator(".stock-missing").count() == wood + stone - 1
            assert not panel.locator(".bow-builder").count()
            assert panel.evaluate("p=>p.scrollWidth <= p.clientWidth+1")
            page.evaluate("state[19]=2;refresh()")
            assert panel.locator(".bow-builder canvas").is_visible()
            if lang == "de":
                panel.screenshot(path=out / f"{name}-annex-{'post' if post else 'castle'}.png")
            page.evaluate("state[15]=state[16]=state[17]=state[18]=0;refresh()")
            assert not stock.locator(".stock-missing").count()
            assert stock.locator("canvas").count() == wood + stone
            priority = panel.locator(".site-priority input")
            assert priority.is_visible() and not priority.is_checked()
            if lang == "de":
                panel.locator(".site-priority").tap()
                assert page.evaluate("orders.pop()") == ["archer-priority",31,1]
                assert priority.is_checked()
                priority.tap()
                assert page.evaluate("orders.pop()") == ["archer-priority",31,0]
            page.evaluate("state[20]=-1;refresh()")
            assert not priority.count()
            page.evaluate("state[20]=1;state[2]=50;refresh()")
            assert priority.is_checked()
            assert not panel.locator("progress").count() and "%" not in panel.locator("strong").first.inner_text()
            assert not panel.locator("button[data-bow]:visible").count()
            count = panel.locator("strong .guard-occupancy")
            assert not count.count()
            places = 2 if post else 4
            page.evaluate("n=>{state.splice(15);state[2]=100;state[3]=n;refresh()}", places)
            assert not priority.count()
            assert not panel.locator('[data-bow="1"]').count()
            assert count.inner_text() == f"0 / {places}"
            page.evaluate("state[4]=-1;state[11]=1;state[12]=1;refresh()")
            assert not panel.locator(".bow-time, .bow-roster canvas").count()
            if post:
                assert panel.locator(".bow-reserve .stock-units").all_inner_texts() == ["—", "—"]
            else:
                items = panel.locator(".bow-reserve .bow-item")
                assert items.all_inner_texts() == ["0", "0"]
                assert items.locator("canvas").count() == 2
                assert all(item.get_attribute("aria-label") for item in items.all())
            assert not panel.locator("button[data-bow]:visible").count()
            page.evaluate("state[8]=state[10]=1;state[11]=state[12]=0;refresh()")
            if post:
                assert [x.locator("canvas").count() for x in panel.locator(".bow-reserve .stock-units").all()] == [1, 1]
            else:
                assert items.all_inner_texts() == ["1", "1"]
            assert not panel.locator(".bow-time, .bow-roster canvas").count()
            page.evaluate("state[4]=45;state[8]=state[10]=0;refresh()")
            assert not panel.locator(".bow-time, .bow-roster canvas").count()
            assert count.inner_text() == f"0 / {places}"
            assert "1–4" not in panel.inner_text() and "2–3" not in panel.inner_text()
            page.evaluate("state[4]=0;state.push(0,0,18,0,40,1,3,0,3,50);if(state[3]===4)state.push(2,6,0,0,60,0,5,0,0,40);refresh()")
            assert panel.locator(".bow-roster canvas").count() == places
            assert count.inner_text() == f"{places} / {places}"
            if lang == "de":
                assert panel.evaluate("""p=>{
                    const icons=[...p.querySelectorAll('.bow-roster canvas')];
                    state[17]--;refresh();
                    return new Set(icons.map(c=>c.toDataURL())).size===Math.min(3,state[3]) &&
                        icons.every((c,i)=>p.querySelectorAll('.bow-roster canvas')[i]===c);
                }""")
            roster = panel.locator(".bow-roster").inner_text()
            assert panel.locator(".bow-roster > div").last.locator("small").last.is_hidden() == (places == 4)
            assert "Schützenturm" not in roster
            assert "%" not in roster and "★" not in roster
            assert [s[-3:] for s in panel.locator(".bow-roster b").all_text_contents()] == ["0/6","3/6","6/6","5/6"][:places]
            icons = panel.locator(".bow-roster canvas")
            sizes = icons.evaluate_all("list => list.map(c=>c.getBoundingClientRect().toJSON())")
            assert all(r["width"] >= 32 and abs(r["width"] - sizes[0]["width"]) < 1 and
                       abs(r["y"] - sizes[0]["y"]) < 1 for r in sizes), (lang,post,sizes)
            assert panel.locator(".reload-clock").is_visible()
            assert "s" not in roster
            assert panel.locator(".bow-roster > div").first.get_attribute("aria-label").endswith(" s")
            # Outbound and returning archers are absent until they reach the gate.
            page.evaluate("state[18]=2;state[23]=1;if(state[3]===4)state[28]=state[33]=2;refresh()")
            assert not panel.locator(".bow-roster canvas").count()
            assert count.inner_text() == f"0 / {places}" and count.is_visible()
            assert panel.locator('[data-bow="2"]').is_visible()
            page.evaluate("state[18]=0;if(state[3]===4)state[28]=state[33]=0;refresh()")
            assert panel.locator(".bow-roster canvas").count() == places - 1
            assert count.inner_text() == f"{places-1} / {places}"
            assert "3/6" not in panel.locator(".bow-roster").inner_text()
            page.evaluate("state[23]=3;refresh()")
            for width, height in [(568,320), (320,568)]:
                page.set_viewport_size({"width":width, "height":height})
                assert panel.evaluate("p=>p.scrollWidth <= p.clientWidth+1"), (lang, post, width)
                assert count.evaluate("c=>c.getClientRects().length===1 && getComputedStyle(c).direction==='ltr'")
            if lang == "de" and post:
                page.wait_for_timeout(510)
                panel.locator(".bow-roster > div").first.tap()
                assert "Nachladen" in tip.inner_text()
                panel.locator(".bow-roster > div").first.focus()
                page.keyboard.press("Shift+Tab")
                tip.wait_for(timeout=2000)
                assert "Schützen helfen" in tip.inner_text()
                page.keyboard.press("Escape")
                assert tip.is_hidden()
                panel.locator("button[data-bow]:visible").tap()
                assert page.evaluate("orders.pop()") == [31, 2]
                page.screenshot(path=out / f"{name}-archer-panel.png")
            page.evaluate("state[1]=0;refresh()")
            assert panel.locator("button[data-bow]:visible").is_disabled()
            page.evaluate("state=[31,1,-1,0,0,86,135,255,0,20,0,0,0,state[13],state[14],1,3,0,0,50];refresh()")
            assert not panel.locator("button[data-bow]:visible").count()
            assert info.is_hidden() and tip.is_hidden()
            assert not count.count()
            assert "20 s" in panel.locator(".bow-hint.fire").inner_text()
            assert "3/6" in panel.locator(".bow-roster").inner_text()
            assert "%" not in panel.locator(".bow-roster").inner_text()
            if lang == "de":
                assert "Wartet auf Wiederaufbau" in panel.locator(".bow-roster > div").first.get_attribute("aria-label")
                assert "Wartet auf Wiederaufbau" not in panel.locator(".bow-roster").inner_text()
            page.evaluate("state[9]=0;refresh()")
            assert panel.locator("[data-bow='0']").is_visible()
            page.evaluate("state[2]=100;state[3]=1;refresh()")
            assert count.inner_text() == "1 / 1"
            label = panel.locator(".bow-roster > div").first.get_attribute("aria-label")
            assert "2/3" in label
            assert "%" not in label + panel.locator(".bow-roster").inner_text()
            page.evaluate("state=[];refresh()")
            assert panel.is_hidden()
    page.add_style_tag(url=url + "site.css")
    page.evaluate("""async () => {
        const {prepareSite} = await import("./site.js");
        const {archerPortrait} = await import("./archery.js");
        const {localize} = await import("./language.js");
        localize("de");
        const host = document.querySelector("#game-menus");
        host.replaceChildren();
        window.plan = [1,4,6,1,202,51,30,0,6,2,4];
        prepareSite("attack",host,{0:{cells:[]}},de=>de,()=>plan);
        if (host.querySelector(".attack-support canvas").toDataURL() !==
            archerPortrait("rgb(202,51,30)").toDataURL()) throw Error("attacker colour");
    }""")
    support = page.locator(".attack-support")
    assert support.locator("canvas").count() == 2
    assert not support.locator("button").count()
    assert support.locator("canvas").nth(1).get_attribute("aria-label").endswith("3/3")
    page.evaluate("plan.splice(7,4,1,3)")
    page.wait_for_function("document.querySelector('.attack-support').textContent.includes('3/6')")
    assert support.locator("canvas").count() == 1
    page.evaluate("plan.length=7")
    support.wait_for(state="hidden")
    page.evaluate("""async () => {
        const {prepareSite} = await import("./site.js");
        const {localize,browserText} = await import("./language.js");
        const sheets = {0:await sampleSheet("buildings-civic",3)};
        window.orders = [];
        window.attack = lang => {
            localize(lang);
            window.plan = [1,3,6,1,202,51,30,-1, 0,6,41,1, 2,4,59,0];
            prepareSite("attack",document.querySelector("#game-menus"),sheets,browserText,(method,menu,id,on) => {
                if (menu !== "attack") throw Error(menu);
                if (method === "DistributionValues") return plan;
                orders.push([id,on]);
                if (!id) {
                    plan[1] = on;
                    plan[11] = 1;
                    plan[15] = +(on > 3);
                } else if (id === 41 || id === 59) plan[id===41 ? 11 : 15] = on;
                else throw Error(id);
                return true;
            });
        };
        attack("de");
    }""")
    panel = page.locator(".site-menu[data-hub=attack]")
    one, two = support.locator("[data-archer='41']"), support.locator("[data-archer='59']")
    picked = support.locator("button[aria-pressed=true]")
    assert picked.count() == 1 and one.get_attribute("aria-pressed") == "true"
    assert "✓" in one.evaluate("b => getComputedStyle(b, '::after').content")
    two.tap()
    assert picked.count() == 2
    one.tap()
    assert picked.count() == 1 and page.evaluate("orders") == [[59,1],[41,0]]
    two.press("Space")
    assert not picked.count() and two.evaluate("b => document.activeElement === b")
    two.press("Enter")
    assert picked.count() == 1 and two.evaluate("b => document.activeElement === b")
    page.evaluate("plan[13]=2")
    page.wait_for_function("document.querySelector('[data-archer=\"59\"]').textContent.includes('2/6')")
    assert two.evaluate("b => document.activeElement === b")
    slider = page.locator("#attack-count")
    slider.press("ArrowRight")
    assert picked.count() == 2 and page.evaluate("orders.at(-1)") == [0,4]
    slider.press("ArrowLeft")
    assert picked.count() == 1 and one.get_attribute("aria-pressed") == "true"
    for lang in "de en it fr es nl pt pl tr sv zh hi ar".split():
        page.evaluate("lang=>attack(lang)", lang)
        assert panel.evaluate("p=>p.scrollWidth <= p.clientWidth+1"), lang
        assert support.locator("button").evaluate_all("""buttons => buttons.length === 2 && buttons.every(b =>
            b.getBoundingClientRect().height >= 44 && b.scrollWidth <= b.clientWidth+1)"""), lang
        if lang in ("de","ar"):
            page.screenshot(path=out / f"{name}-attack-{lang}.png")
    page.evaluate("plan.length=8")
    support.wait_for(state="hidden")
    assert not support.locator("button").count()
    page.evaluate("""async () => {
        const {prepareSite} = await import("./site.js");
        const {prepareWorkplace} = await import("./workplace.js");
        document.documentElement.lang = "de";
        prepareSite(null);
        const host = document.querySelector("#game-menus");
        host.replaceChildren();
        window.work = [9,30,19,2,1,61,1,2,0,1,2,6,1,11,0];
        const {bowyerSheet} = await import('./bowyer.js');
        const sheets = {15:{cells:[]},24:await bowyerSheet()};
        sheets[0]=await sampleSheet('buildings-civic',3);
        sheets[9]=await sampleSheet('goods',5);
        prepareWorkplace("workplace",host,sheets,de=>de,method=>method === "DistributionValues" ? work : null);
    }""")
    workshop = page.locator(".workplace:visible")
    for width in (320, 390, 1280, 2005):
        page.set_viewport_size({"width":width,"height":740})
        assert workshop.locator("h2").inner_text() == "Bogenmacherei"
        assert workshop.locator("h2").evaluate("""h=>h.offsetHeight <= parseFloat(getComputedStyle(h).lineHeight)+1
            && h.scrollWidth <= h.clientWidth+1"""), width
        assert workshop.evaluate("p=>p.scrollWidth <= p.clientWidth+1")
    page.set_viewport_size({"width":320,"height":568})
    assert not workshop.locator(".bow-delivery,.bow-clock,.ordered,progress").count()
    formulas = workshop.locator(".bow-formula")
    assert formulas.count() == 2
    assert formulas.evaluate_all("rows=>rows.map(r=>r.textContent)") == ["+→","→"]
    assert formulas.evaluate_all("rows=>rows.map(r=>[r.firstChild,r.lastChild].map(c=>c.querySelectorAll('canvas').length))") == [[2,1],[1,3]]
    assert formulas.first.get_attribute("aria-current") == "true"
    # Only the inputs appear on the shelf, even with both products in stock.
    counted = "rows => rows.map(r => r.querySelectorAll('canvas').length).join()"
    stored = lambda n: page.wait_for_function(
        "n => [...document.querySelectorAll('.workplace .stock-units')].map(r => r.querySelectorAll('canvas').length).join() === n",
        arg=n, timeout=3500)
    shelf = workshop.locator(".workplace-store .stock-units")
    assert shelf.evaluate_all(counted) == "1,0"
    assert shelf.first.get_attribute("aria-label") == "Holz · 1"
    assert shelf.nth(1).get_attribute("aria-label") == "Stahl · 0" and shelf.nth(1).inner_text() == "—"
    assert workshop.locator(".workplace-hero h3").inner_text() == "Besetzt"
    assert "Liefert Bögen" not in workshop.inner_text()
    workshop.locator(".bow-info").tap()
    assert "Liefert Bögen" in page.locator("#game-hint").inner_text()
    assert "Liefert Bögen" not in workshop.inner_text()
    page.touchscreen.tap(1,1)
    assert page.locator("#game-hint").is_hidden()
    assert workshop.evaluate("p=>p.scrollWidth <= p.clientWidth+1")
    page.screenshot(path=out / f"{name}-bowyer-panel.png")
    # Refresh the live stocks during a legacy courier's return, then while idle.
    page.evaluate("work[4]=2;work[5]=12;work[10]=0;work[14]=1")
    stored("1,1")
    assert not workshop.locator(".bow-delivery,.ordered").count()
    assert formulas.last.get_attribute("aria-current") == "true"
    page.evaluate("work[4]=0;work[5]=0;work[10]=-1;work[7]=3")
    page.wait_for_function("!document.querySelector('.bow-formula.working')", timeout=3500)
    stored("1,1")
    assert not workshop.locator(".bow-delivery,.ordered").count()
    assert formulas.count() == 2 and not workshop.locator(".bow-formula.working").count()
    # A worker on the way is a status, not a clickable portrait or a search action.
    page.evaluate("work[2]=0;work[3]=1")
    workshop.locator("h3").filter(has_text="Personal angefordert").wait_for(state="attached", timeout=3500)
    assert not workshop.locator("footer button:visible").count()
    page.close()
    print(name, "archer panel touch controls, thirteen languages, portrait and landscape passed")


if __name__ == "__main__":
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as p, harness.serve(Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot") as url:
        for name in harness.browsers(sys.argv[2:]):
            with harness.browser(p, name) as browser:
                run(browser, name, url, out, touch=False)
                run(browser, name, url, out)
