"""Touch layout of live build menus with a simulated engine feed."""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def run(browser, name, url, out):
    page = browser.new_page(has_touch=True, viewport={"width": 844, "height": 390})
    page.goto(url + "workplace.css")
    page.set_content('<!doctype html><html class="touch-ui"><main><div id="stage" style="height:100dvh"><div id="game-menus"></div></div></main>')
    for sheet in ("wimpeltal", "hud", "distribution", "garrison", "siege", "workplace", "construction", "mobile"):
        page.add_style_tag(url=url + sheet + ".css")
    page.evaluate("""async () => {
        const {prepareConstruction} = await import("./construction.js");
        const {localize, browserText} = await import("./language.js");
        const {sheetNames, sheetGrid, removePaper, cropGrid} = await import("./sheet-grid.js");
        const {sprite} = await import("./construction.js");
        const {bowyerSheet} = await import("./bowyer.js");
        const sheets = {24:await bowyerSheet()};
        for (const i of [0,1,2,7,9,10,18,21]) {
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
        for(const i of [17,23]) sheets[i]={cells:[]};
        const host = document.querySelector("#game-menus");
        window.mount = (lang, options) => {
            localize(lang);
            host.replaceChildren();
            window.orders=[];
            prepareConstruction(host,sheets,browserText,(method,...args) => {
                if (method === "ConstructionChoices") return options + ",Hut,Tower,TrainingArena,Fortress,Bowyer,Flag";
                orders.push([method,...args]);
            });
        };
    }""")
    panel = page.locator(".game-menu.construction")
    grid = panel.locator(".build-grid")
    def open_panel(lang, choices="large,fortressSiege,siege:full,StoneFlag", tab=2):
        page.evaluate("args=>mount(...args)", [lang, choices])
        if tab is not None:
            panel.locator(".build-tabs button").nth(tab).tap(timeout=3000)

    for w,h in [(390,844),(320,568),(844,390),(568,320),(1024,768)]:
        page.set_viewport_size({"width":w,"height":h})
        for lang in "de en it fr es nl pt pl tr sv zh hi ar".split():
            open_panel(lang)
            fort=grid.locator("[data-build=Fortress]")
            cart=grid.locator("[data-build=Tribock]")
            assert fort.locator(".fortress-bonus").count()==1
            assert cart.get_attribute("aria-disabled")=="true"
            assert cart.get_attribute("data-tip").split(" · ")[-1] in fort.get_attribute("aria-label")
            if lang=="de":
                page.wait_for_timeout(240)
                assert "Ein Tribock je fertiger Burg" in fort.get_attribute("data-tip")
                page.screenshot(path=out/f"{name}-military-{w}.png")
            f,t=fort.bounding_box(),cart.bounding_box()
            pair=grid.locator(".siege-pair").bounding_box()
            assert abs(f["x"]-pair["x"])<1 and abs(f["width"]-pair["width"])<1 and f["y"]<t["y"]
            assert (grid.locator("[data-action='Build:StoneFlag']").bounding_box()["x"] > t["x"]) == (lang!="ar"),(lang,w)
            assert grid.evaluate("g=>g.scrollWidth<=g.clientWidth+1"),(w,h,lang)
        open_panel("de", "large,siege:full")
        assert "Hauptburg und Lager" in cart.get_attribute("data-tip")
        assert not fort.locator(".fortress-bonus").count()
        open_panel("de", "large")
        assert not cart.count() and not fort.locator(".fortress-bonus").count()
        for choices,tab in [("small",1),("large",2),("mine",None)]:
            open_panel("de",choices+",StoneFlag,fortressSiege,siege:123",tab)
            assert grid.locator("[data-action='Build:StoneFlag']").count()==1
        open_panel("de","large,fortressSiege,siege:123")
        cart.tap(timeout=3000)
        assert page.evaluate("orders")==[["SiegeAction",0,123,0]]
    page.close()


if __name__ == "__main__":
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as p, harness.serve(Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot") as url:
        for name in harness.browsers(sys.argv[2:]):
            with harness.browser(p, name) as browser:
                run(browser, name, url, out)
                print(name, "build choices passed")
