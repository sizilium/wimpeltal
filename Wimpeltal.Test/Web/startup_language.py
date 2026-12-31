"""Exercise the hosted language configuration without changing the live server."""
import sys
from playwright.sync_api import sync_playwright
import harness

if len(sys.argv) != 3:
    harness.fail_usage("startup_language.py <url|package folder> <chrome|firefox|webkit>")
[name] = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw, harness.browser(pw, name) as browser:
    page = browser.new_page(locale="de-CH", viewport={"width": 390, "height": 844}, has_touch=True)
    watch = harness.Guard(page)
    page.set_default_timeout(90000)
    config = '{"language":"fr"}'
    page.route("**/game-config.json", lambda route: route.fulfill(content_type="application/json", body=config))

    def start(language, query=""):
        page.goto(url + query, wait_until="domcontentloaded")
        page.locator("#front-menu").wait_for()
        assert page.locator("html").get_attribute("lang") == language
        assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',10,10) !== undefined")

    # Populate the older profile before the first boot initializes the new audio channels.
    page.goto(url + "game-config.json")
    page.evaluate("localStorage.setItem('siedler.musicVolume','0.25')")
    start("fr")
    assert page.locator("[data-menu=new]").inner_text().strip().lower() == "nouvelle partie"
    assert page.evaluate("localStorage.getItem('wimpeltal.language')") is None
    page.locator("[data-menu=options]").tap()
    page.locator("#game-language").tap()
    assert page.locator("#language-list [role=option] svg").count() == 14
    assert page.locator("#language-list svg").evaluate_all("""icons =>
        icons.every(i => i.getBoundingClientRect().width >= 20 && i.children.length > 0)
        && new Set(icons.map(i => i.innerHTML)).size === icons.length""")
    page.keyboard.press("End")
    assert page.locator("#language-list [value=ar]:focus").count()
    page.keyboard.press("Escape")
    assert page.locator("#language-list").is_hidden()
    assert page.locator("#game-language").is_visible()
    page.locator("#game-language").tap()
    page.locator("#language-list [value=nl]").tap()
    page.locator("html[lang=nl]").wait_for()
    assert page.locator("#game-language svg").inner_html() == page.locator("#language-list [value=nl] svg").inner_html()
    start("it", "?lang=it")
    assert page.evaluate("localStorage.getItem('wimpeltal.language')") == "nl"
    start("nl")
    page.locator("[data-menu=options]").tap()
    page.locator("#game-language").tap()
    assert page.locator("#language-list [role=option] svg").count() == 14
    page.locator("#language-list [value=system]").tap()
    page.locator("html[lang=fr]").wait_for()
    config = "{ invalid"
    start("de", "?lang=invalid")
    # Use this isolated origin to exercise the actual earlier IndexedDB layout.
    assert page.evaluate("""async () => {
        const {readPreference, readSaves, withSaves} = await import("./storage.js");
        if (readPreference("musicVolume") !== "0.25") throw Error("Earlier music preference lost");
        localStorage.setItem("wimpeltal.musicVolume","0.75");
        if (readPreference("musicVolume") !== "0.75") throw Error("Current music preference ignored");
        await new Promise((resolve,reject) => {
            const req = indexedDB.open("siedler",1);
            req.onupgradeneeded = () => req.result.createObjectStore("saves");
            req.onerror = () => reject(req.error);
            req.onsuccess = () => {
                const tx = req.result.transaction("saves","readwrite");
                tx.objectStore("saves").put(new Uint8Array([4]), "Old.save");
                tx.objectStore("saves").put(new Uint8Array([5]), "Shared.save");
                tx.oncomplete = () => { req.result.close(); resolve(); };
                tx.onabort = () => reject(tx.error);
            };
        });
        const before = await readSaves(bytes => bytes[0]);
        await withSaves("readwrite", s => s.put(new Uint8Array([9]), "Shared.save"));
        const after = await readSaves(bytes => bytes[0]);
        return before["Old.save"] === 4 && before["Shared.save"] === 5 &&
            after["Old.save"] === 4 && after["Shared.save"] === 9;
    }""")
    watch.check(name)
    print(name, "server default, manual choice, temporary link, fallback and earlier profile passed")
