"""Touch-test the castle stock choices with a live menu and a mock StoreData.

Usage: python stock_sharing.py Wimpeltal.Web/wwwroot <screenshots> [chrome firefox webkit]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness


SETUP = """async () => {
    const {prepareStocks, stockCounts} = await import("./distribution.js");
    const {localize, browserText, withLanguage} = await import("./language.js");
    const {sheetNames, sheetGrid, removePaper} = await import("./sheet-grid.js");
    const {bowyerSheet} = await import("./bowyer.js");
    const sheets = [];
    for (const i of [9,10,14,15,21]) {
        const source = new Image();
        source.src = sheetNames[i];
        await source.decode();
        const image = document.createElement("canvas");
        image.width = source.width;
        image.height = source.height;
        const ctx = image.getContext("2d");
        ctx.drawImage(source,0,0);
        if (i === 9) {
            const raw = ctx.getImageData(0,0,image.width,image.height);
            removePaper(raw.data,image.width,image.height);
            ctx.putImageData(raw,0,0);
        }
        const [cols,rows] = sheetGrid(i), w = image.width/cols, h = image.height/rows;
        sheets[i] = {image, cells:Array.from({length:cols*rows},(_,k)=>[k%cols*w,Math.floor(k/cols)*h,w,h])};
    }
    sheets[24] = await bowyerSheet();
    window.events = 0;
    window.orders = [];
    window.addEventListener("wimpeltal-stock-shared", () => window.events++);
    function invoke(call, name, id, mode) {
        if (name !== "stores") throw Error(name);
        if (call === "DistributionValues") return window.store;
        if (call !== "SetDistributionValue") throw Error(call);
        orders.push([id,mode]);
        if ((!store[0] && !store[2]) || mode === 1 && !store[0] || mode === 2 && !store[2]) return false;
        store[1] = (store[1] & ~(1<<id)) | ((mode===1)<<id);
        store[3] = (store[3] & ~(1<<id)) | ((mode===2)<<id);
        return true;
    }
    window.refresh = state => {
        window.store = state;
        stockCounts(Array(30).fill(123), [3,1,0,0,0,-1], false);
    };
    window.show = lang => new Promise(resolve => withLanguage(lang, () => {
        localize(lang);
        prepareStocks(document.querySelector("#game-menus"), sheets, browserText, invoke);
        refresh([1,0,1,0]);
        resolve();
    }));
    return show("de");
}"""


def check(browser, url, name, out):
    page = browser.new_page(viewport={"width": 320, "height": 568}, has_touch=True)
    page.set_default_timeout(5000)
    page.route("**/__stocks", lambda route: route.fulfill(content_type="text/html", body="""
        <!DOCTYPE html><meta charset="utf-8">
        <link rel="stylesheet" href="wimpeltal.css"><link rel="stylesheet" href="distribution.css">
        <link rel="stylesheet" href="garrison.css"><link rel="stylesheet" href="mobile.css">
        <div id="game-menus"></div>"""))
    page.goto(url + "__stocks")
    page.evaluate(SETUP)
    q = page.locator
    coal = q("[data-good='12']")
    arrows = q("[data-bow-stock='2']")
    choices = q(".stock-options button")
    page.evaluate("refresh([1,0])")
    for blocked in ("true", "false"):
        coal.tap()
        assert coal.get_attribute("aria-pressed") == blocked and not choices.count()
    page.evaluate("refresh([1,0,1,0])")
    coal.tap()
    assert choices.all_text_contents() == ["Aufnehmen", "Sperren", "Gleichmässig verteilen"]
    coal.tap()
    assert not choices.count() and page.evaluate("orders") == [[12, 1], [12, 0]]
    for before, after in ((0, 2), (2, 1), (1, 2), (2, 0)):
        coal.tap()
        assert choices.nth(before).get_attribute("aria-pressed") == "true"
        choices.nth(after).tap()
        assert page.evaluate("orders.at(-1)") == [12, after]
        assert q(".stock-groups .blocked").count() == int(after == 1)
        assert q(".stock-groups .shared").count() == int(after == 2)
    assert page.evaluate("events") == 4
    arrows.tap()
    choices.nth(2).tap()
    assert page.evaluate("orders.at(-1)") == [29, 2]
    arrows.tap()
    page.evaluate("refresh([1,0,0,0])")
    assert not choices.count() and not q(".stock-groups .shared").count()
    page.evaluate("refresh([0,0,0,0])")
    assert coal.is_disabled()
    # A completed warehouse can unlock sharing before the campaign teaches blocking.
    page.evaluate("refresh([0,0,1,0])")
    coal.tap()
    assert q(".stock-options button:visible").all_text_contents() == ["Aufnehmen", "Gleichmässig verteilen"]
    choices.nth(2).tap()
    assert coal.evaluate("r => r.classList.contains('shared')")
    coal.tap()
    choices.nth(0).tap()
    assert not q(".stock-groups .shared").count()
    coal.press("Enter")
    assert choices.nth(0).evaluate("b => document.activeElement === b")
    page.keyboard.press("Escape")
    assert not choices.count() and coal.evaluate("b => document.activeElement === b")
    for lang in "de en it fr es nl pt pl tr sv zh hi ar".split():
        page.evaluate("lang => show(lang)", lang)
        coal.tap()
        caption = choices.nth(2).text_content()
        assert caption and (caption == "Distribute evenly") == (lang == "en"), (lang, caption)
        assert choices.evaluate_all("""items => items.length === 3 && items.every(item => {
            const box = item.getBoundingClientRect();
            return box.height >= 44 && box.top >= 0 && box.bottom <= innerHeight &&
                item.scrollWidth <= item.clientWidth + 1;
        })"""), lang
        assert q(".stocks").evaluate("p => p.scrollWidth <= p.clientWidth + 1"), lang
        if lang in ("de", "ar"):
            page.screenshot(path=out / f"{name}-{lang}-choices.png")
        choices.nth(2).tap()
    page.evaluate("show('de')")
    for w, h in ((320, 568), (568, 320), (768, 1024), (1024, 768)):
        page.set_viewport_size({"width": w, "height": h})
        page.evaluate("refresh([1,128,1,4096])")
        coal.tap()
        page.screenshot(path=out / f"{name}-shared-{w}.png")
        assert q(".stocks").evaluate("p => p.scrollWidth <= p.clientWidth + 1")
        choices.nth(2).press("Escape")
        assert not choices.count()
    page.close()
    print(name, "castle stock choices OK", flush=True)


if __name__ == "__main__":
    folder = Path(sys.argv[2])
    folder.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as address, sync_playwright() as pw:
        for engine in harness.browsers(sys.argv[3:], supported=harness.BROWSERS):
            with harness.browser(pw, engine) as current:
                check(current, address, engine, folder)
