"""Touch layout of live workplace panels with a simulated engine feed."""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def run(browser, name, url, out):
    page = browser.new_page(has_touch=True, viewport={"width": 844, "height": 390})
    page.route("**/__menus", lambda route: route.fulfill(content_type="text/html; charset=utf-8", body="<!doctype html>"))
    page.goto(url + "__menus")
    page.set_content('<!doctype html><html class="touch-ui"><meta charset="utf-8"><main><div id="stage"><div id="game-menus"></div></div></main>')
    for sheet in ("wimpeltal", "hud", "distribution", "garrison", "siege", "site", "production-guide", "workplace", "construction", "mobile"):
        page.add_style_tag(url=url + sheet + ".css")
    page.evaluate("""async () => {
        const dom = new DOMParser().parseFromString(await (await fetch("./index.html")).text(),"text/html");
        document.querySelector("#game-menus").replaceChildren(...dom.querySelector("#game-menus").children);
        const {prepareSite} = await import("./site.js");
        const {prepareDistribution} = await import("./distribution.js");
        const {guideTitle} = await import("./production-guide.js");
        const {installBack} = await import("./menu-back.js");
        const {prepareWorkplace, wagonSite} = await import("./workplace.js");
        const {localize, browserText} = await import("./language.js");
        const {sheetNames, sheetGrid, removePaper, cropGrid} = await import("./sheet-grid.js");
        const {sprite} = await import("./construction.js");
        const {bowyerSheet} = await import("./bowyer.js");
        const sheets = {24:await bowyerSheet()};
        for (const i of [0,1,2,7,9,15,21]) {
            const image = new Image();
            image.src = sheetNames[i];
            await image.decode();
            const canvas = document.createElement("canvas");
            canvas.width = image.width;
            canvas.height = image.height;
            const c = canvas.getContext("2d");
            c.drawImage(image,0,0);
            const raw = c.getImageData(0,0,image.width,image.height);
            if (i === 9) {
                removePaper(raw.data,image.width,image.height);
                c.putImageData(raw,0,0);
            }
            const cells = cropGrid(canvas,...sheetGrid(i),false,(x,y) =>
                ({pixels:raw.data,stride:image.width,offset:(y*image.width+x)*4}));
            sheets[i] = {image:canvas,cells};
        }
        const host = document.querySelector("#game-menus");
        window.mount = (lang, sample) => {
            localize(lang);
            const data = {
                carrier:[0,0,1,1], carrierFull:[0,0,1,0], carrierAdvanced:[0,0,1,3], carrierHelper:[0,0,1,4], carrierFastHelper:[0,0,1,5],
                home:[1,25,0,0], arena:[2,26,0,2,1,4,37,15],
                tavern:[7,28,0,4,4,0,240,3,1,76,5,125,6,12,7,180],
                attack:[1,3,6,1,202,51,30,-1,0,6,41,1,2,4,59,0,1,5,86,1],
                directions:[0,1,1], flag:[1,1,1,5,6,7,9,10,11,12,29],
                rations:[100,20,30,40,50,60],
                siege: [3,wagonSite,4,1,7,2,4,11,1,1,37,0],
                waiting: [3,22,0,0,7,0,5,9,0,5,37,0],
                levelling: [3,22,3,0,7,1,4,9,3,2,-1,0],
                mine: [4,7,10,48,27,3,37,0,0,0],
                weapons: [5,20,17,2,12,2,11,4,0,120],
                fuel: [6,18,11,2,37,1,12,0,10,3,6,1,7,2],
                bowyer: [9,30,19,2,1,61,1,2,0,1,2,6,1,11,2],
            }[sample];
            window.orders = [];
            prepareWorkplace(null);
            prepareSite(null);
            for (const p of host.children) p.hidden=true;
            host.querySelector(".guide-link span").textContent=guideTitle();
            let menu=sample;
            const invoke = () => data;
            if (["attack","directions","flag"].includes(menu)) prepareSite(menu,host,sheets,browserText,invoke);
            else if(menu==="rations") prepareDistribution(menu,host,sheets,browserText,invoke);
            else if(data) {
                menu="workplace";
                prepareWorkplace("workplace",host,sheets,browserText,(method,menu,index,value) => {
                    if (method === "DistributionValues") return data;
                    if (method === "SetDistributionValue") {
                        orders.push([index,value]);
                        data[data.indexOf(index)+1] = value;
                        return true;
                    }
                });
            }
            const panel = host.querySelector("[data-hub="+menu+"]");
            panel.hidden=false;
            installBack(panel,menu,invoke);
            if (menu!=="flag" && (menu!=="workplace" || sample.startsWith("carrier"))) return;
            const remove = document.createElement("button");
            remove.dataset.action = "RequestDemolition";
            remove.append(sprite(sheets,7,6),browserText("Abreissen","Demolish"));
            panel.append(remove);
        };
    }""")
    panel = page.locator(".game-menu:visible")
    for width, height in ((844,390), (568,320), (667,285), (480,320), (320,568)):
        page.set_viewport_size({"width":width,"height":height})
        page.evaluate("""notch => {
            document.body.style.setProperty("--left",notch ? "44px" : "0px");
            document.body.style.setProperty("--right",notch ? "44px" : "0px");
            document.body.style.setProperty("--bottom",notch ? "21px" : "0px");
        }""", width == 844)
        for lang in "de en it fr es nl pt pl tr sv zh hi ar".split():
            samples = "siege waiting levelling mine weapons fuel bowyer".split()
            if width == 320:
                samples = ["siege"]
            else:
                samples.extend("arena home carrier tavern attack directions flag rations game quit statistics".split())
            samples.extend(["carrierFull", "carrierAdvanced", "carrierHelper", "carrierFastHelper"])
            for sample in samples:
                page.evaluate("args=>mount(...args)", [lang, sample])
                if lang == "de" or (lang == "ar" and sample == "siege"):
                    page.screenshot(path=out / f"{name}-{sample}-{lang}-{width}.png")
                size = panel.evaluate("p=>[p.clientWidth,p.scrollWidth,p.clientHeight,p.scrollHeight]")
                assert size[1] <= size[0]+1 and size[3] <= size[2]+1, (width, lang, sample, size)
                if sample.startswith("carrier"):
                    assert panel.locator("[data-action=PromoteCarrier]:visible").count() == int(sample == "carrier")
                    assert panel.locator(".workplace-bonus:visible").count() == int(sample != "carrierHelper")
                    if sample == "carrierAdvanced":
                        assert not panel.locator(".workplace-bonus ~ p").count()
                    if lang == "de":
                        content = panel.inner_text()
                        if sample == "carrierAdvanced":
                            assert "Fortgeschrittener Träger" in content
                        if sample.endswith("Helper"):
                            assert "Aushilfe" in content and "Wohnhaus" not in content and "ausbilden" not in content
                        if sample == "carrierFull":
                            assert "freies Wohnhaus im Wegenetz" in content
                if sample == "flag":
                    assert panel.locator(".site-goods > span").count() == 8
                    assert panel.locator(".flag-depot").evaluate("""b => {
                        const box = b.getBoundingClientRect();
                        return b.contains(document.elementFromPoint(box.right-8,box.bottom-8));
                    }""")
                if sample == "rations":
                    assert panel.locator("input:visible").count() == 6
                if sample == "siege":
                    assert panel.locator(".stock-missing").count() == 5
                    assert panel.locator(".workplace-art").evaluate("""art => {
                        const face = art.lastChild.getBoundingClientRect();
                        const wagon = art.firstChild.getBoundingClientRect();
                        return face.width > 32 && face.width < wagon.width*.6 && face.top < wagon.bottom;
                    }""")
                    if lang in ("de", "ar"):
                        priority = panel.locator(".site-priority")
                        assert priority.bounding_box()["height"] >= 44
                        assert panel.locator("[data-action=RequestDemolition]").bounding_box()["height"] >= 44
                        priority.tap()
                        assert page.evaluate("orders") == [[37,1]]
                        priority.tap()
                        assert page.evaluate("orders") == [[37,1],[37,0]]
    page.close()


if __name__ == "__main__":
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as p, harness.serve(Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot") as url:
        for name in harness.browsers(sys.argv[2:], supported=harness.BROWSERS):
            with harness.browser(p, name) as browser:
                run(browser, name, url, out)
                print(name, "workplace touch layout passed")
