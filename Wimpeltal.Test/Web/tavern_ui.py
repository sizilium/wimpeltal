"""Real menu art and touch layout with simulated live snapshots, no game or saved data."""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness

root = harness.ROOT / "Wimpeltal.Web" / "wwwroot"
shots = Path(sys.argv[1]) if len(sys.argv) > 1 else None
if shots:
    shots.mkdir(parents=True, exist_ok=True)

with harness.package_url(str(root)) as url, sync_playwright() as pw:
    for name in ("chrome", "firefox"):
        with harness.browser(pw, name) as browser:
            page = browser.new_page(has_touch=True, viewport={"width": 390, "height": 844})
            page.route("**/test.html", lambda route: route.fulfill(content_type="text/html",
                body='<html class="window-fit touch-ui"><body><main><div id="stage"><div id="game-menus"></div></div></main></body></html>'))
            page.goto(url.rstrip("/")+"/test.html")
            for css in ("wimpeltal", "hud", "garrison", "construction", "production-guide", "workplace", "mobile"):
                page.add_style_tag(url=css+".css")
            page.evaluate("""async () => {
                const {prepareWorkplace} = await import("./workplace.js");
                const {prepareKnights} = await import("./knights.js");
                const {showGuide} = await import("./production-guide.js");
                const {bowyerSheet} = await import("./bowyer.js");
                const {localize, browserText:t} = await import("./language.js");
                const {cropGrid,sheetGrid,sheetNames,removePaper} = await import("./sheet-grid.js");
                const {sprite,installHints} = await import("./construction.js");
                installHints(document.createElement("canvas"), document.querySelector("#stage"), () => [], () => "", t);
                const sheets = [], host = document.querySelector("#game-menus");
                sheets[24] = await bowyerSheet();
                for (const index of [0,1,2,5,7,9,10,14,15,17,18,21]) {
                    const image = new Image();
                    image.src = sheetNames[index];
                    await image.decode();
                    const c = document.createElement("canvas");
                    c.width=image.width; c.height=image.height;
                    const ctx=c.getContext("2d",{willReadFrequently:true});
                    ctx.drawImage(image,0,0);
                    if (index === 9) {
                        const raw = ctx.getImageData(0,0,c.width,c.height);
                        removePaper(raw.data,c.width,c.height);
                        ctx.putImageData(raw,0,0);
                    }
                    const cells=cropGrid(image,...sheetGrid(index),false,(x,y,w,h)=>({
                        pixels:ctx.getImageData(x,y,w,h).data, stride:w, offset:0
                    }));
                    sheets[index]={image:c,cells};
                }
                const cases = {
                    mine:[4,6,-9,88,27,3,0,1150],
                    brewery:[5,27,16,2,3,8,0,0],
                    tavern:[7,28,0,4,4,0,1200,8,5,40,-8,11,14,15,-16,8],
                    post:[2,8,1,1,8,123,8,12,1,-1,2,-2,3,-3,4,-4,5,-5,1,-1]
                };
                window.view = ([name,lang,stock]) => {
                    host.replaceChildren();
                    sheets.iconSize = innerWidth < 500 ? 96 : 192;
                    localize(lang);
                    const mode = name === "post" ? "defenders" : "workplace";
                    const read = (method,menu) => method === "SelectedMonument" ? null : menu === "archers" ? [] : stock ?? cases[name];
                    prepareWorkplace(mode,host,sheets,t,read);
                    prepareKnights(mode,host,t,read,sheets);
                    const panel = host.firstChild;
                    if (name === "brewery" && panel.textContent.includes("1 "+t("Korn","Grain")+" → 2 "+t("Bier","Beer")))
                        throw Error("Unexpected brewery recipe: "+lang);
                    if (panel.querySelectorAll(".beer-bonus").length !== (name === "mine" ? 1 : 0))
                        throw Error("Beer bonus icon: "+name);
                    const action = document.createElement("button");
                    action.dataset.action = "RequestDemolition";
                    action.append(sprite(sheets,7,6),t("Abreissen","Demolish"));
                    panel.append(action);
                    if (panel.scrollWidth > panel.clientWidth+1 || panel.offsetHeight > innerHeight)
                        throw Error("Panel overflow: "+name+"/"+lang+"/"+innerWidth);
                    const expect = (selector,count) => {
                        const icons = panel.querySelectorAll(selector);
                        if (icons.length !== count || [...icons].some(c=>!c.getContext("2d")
                            .getImageData(0,0,c.width,c.height).data.some((v,i)=>i%4===3 && v>128)))
                            throw Error(selector+" missing "+count+" visible sprites");
                    };
                    if (name === "post") {
                        const [kind,gold,away,,beer,,capacity,places,...ranks] = stock ?? cases.post;
                        expect(".roster > span > canvas:first-child",ranks.length);
                        expect(".roster .arena-away canvas",2 * away);
                        const count = panel.querySelector("#roster-title .guard-occupancy");
                        if (places !== [3,6,12][kind] || ranks.length > places ||
                            count.textContent !== (ranks.length-away)+" / "+places || count.getClientRects().length !== 1)
                            throw Error("Guard count: "+count.textContent);
                        expect(".post-beer > div canvas",beer);
                        expect(".post-beer canvas",beer);
                        expect(".post-gold canvas",gold);
                        const shelf = panel.querySelector(".post-supply");
                        const free = panel.querySelectorAll(".post-free span");
                        if (free.length !== Math.max(0,capacity-gold-beer) || shelf.textContent.trim() ||
                            shelf.scrollWidth > shelf.clientWidth+1) throw Error("Stock slots: "+stock);
                        for (const tile of shelf.querySelectorAll(".post-gold canvas,.post-beer canvas,.post-free span"))
                            if (tile.getBoundingClientRect().width < 15) throw Error("Unreadable slot: "+stock);
                        if (!beer) return;
                        const mugs = panel.querySelector(".post-beer");
                        if (mugs.textContent.trim() || /gold/i.test(mugs.getAttribute("aria-label")) || !mugs.getAttribute("aria-label").includes("2:03") ||
                            mugs.style.getPropertyValue("--beer-left") !== (123/900)+"turn") throw Error("Beer expiry");
                    } else {
                        expect(".stock-units canvas",name === "mine" ? 3 : 8);
                        if (name === "mine" && !panel.textContent.includes("19:10")) throw Error("Work bonus");
                        if (name === "mine" && !panel.textContent.includes(t("Nahrung","Food"))) throw Error("Mine food");
                        if (name === "tavern") {
                            expect(".tavern-guests canvas",4);
                            const hint = panel.querySelector(".bow-info").dataset.tip;
                            if (!hint.includes("20") || panel.textContent.includes(hint)) throw Error("Tavern hint");
                            if (!panel.textContent.includes(t("Bier","Beer"))) throw Error("Beer");
                        }
                    }
                    if (window.wimpeltalMissingText?.size) throw Error([...window.wimpeltalMissingText].join(","));
                };
                window.guide = () => showGuide(sheets);
            }""")
            for width, height in ((320, 568), (568, 320), (390, 844), (1366, 768)):
                page.set_viewport_size({"width": width, "height": height})
                for lang in ("it", "fr", "es", "nl", "pt", "pl", "tr", "sv", "zh", "hi", "ar", "en", "de"):
                    for kind in ("mine", "brewery", "post", "tavern"):
                        page.evaluate("args => view(args)", [kind, lang])
                        if shots and lang == "de":
                            page.screenshot(path=shots / f"{name}-{kind}-{width}.png")
                page.locator(".workplace .bow-info").tap()
                assert "20 Minuten" in page.locator("#game-hint").inner_text()
                page.locator(".tavern-guests span").first.tap()
                assert page.locator("#game-hint").inner_text() == "Holzfäller"
                page.keyboard.press("Escape")
                for kind,gold,beer,size,places,ranks in [
                    (0,0,0,2,3,[1]), (1,1,1,4,6,[2,-1,3,2]), (2,3,2,8,12,[4,-1,2,-3,5,4,3,-1]),
                    (2,0,8,8,12,[]), (2,8,8,8,12,[1,-1,2,-2,3,-3,4,-4,5,-5,1,-1])
                ]:
                    page.evaluate("args => view(args)", ["post","de",[kind,gold,0,int(len(ranks)>=8),beer,123,size,places,*ranks]])
                    if shots:
                        page.screenshot(path=shots / f"{name}-post-{width}-{gold}-{beer}.png")
                page.evaluate("guide()")
                assert page.locator("[data-chain=Brewery] small").inner_text() == "2 Bier"
                assert page.locator("[data-chain=garrison]").get_attribute("title") == "Jeder Posten verbraucht alle 15 Minuten ein Bier."
                beer = page.locator("[data-chain=beer]")
                assert beer.inner_text().strip() == "Bier"
                assert beer.locator("canvas").count() == 1
                beer.tap()
                assert set(page.locator("[data-chain]:not(.quiet)").evaluate_all(
                    "nodes => nodes.map(n=>n.dataset.chain)")) == {"Farm", "Brewery", "beer", "Tavern", "garrison"}
                page.locator("#production-guide nav button").nth(1).tap()
                if shots:
                    page.screenshot(path=shots / f"{name}-guide-{width}.png")
                page.locator("#production-guide header .menu-back").tap()
            page.evaluate("""() => {
                document.documentElement.dataset.ruleset = "4";
                document.documentElement.classList.add("multiplayer");
                guide();
            }""")
            assert page.locator("[data-chain=Brewery] small").inner_text() == "1 Bier"
            assert "3 Minuten" in page.locator("[data-chain=garrison]").get_attribute("title")
            assert not page.locator("[data-chain=Bowyer], [data-chain=archers]").count()
            print(name, "tavern, brewery, mine and garrison passed")
