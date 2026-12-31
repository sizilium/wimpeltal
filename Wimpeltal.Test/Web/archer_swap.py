"""Exercise the guards page of a running game with a simulated swap status.

Usage: py -X utf8 archer_swap.py <unbundled web package> <screenshots> [chrome firefox]
"""
import gzip
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness
from advisor import OBSERVE


def check(browser, url, folder):
    folder.mkdir(parents=True, exist_ok=True)
    source = Path(__file__).resolve().parents[1] / "Fixtures/Saves/format-7.save.gz"
    page = browser.new_page(viewport=dict(width=1280, height=800), has_touch=True, locale="de-CH")
    page.set_default_timeout(12000)
    guard = harness.Guard(page)
    q = page.locator
    page.route("**/__fixture", lambda route: route.fulfill(body=gzip.decompress(source.read_bytes())))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        const {withSaves} = await import("./storage.js");
        const bytes = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        await withSaves("readwrite", store => store.put(bytes,"Watch.save"));
    }""")
    page.add_init_script(OBSERVE)
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q("[data-hub=load] [data-slot=Watch]").tap(timeout=90000)
    q("[data-hud=pause]").tap(timeout=30000)
    page.evaluate("""() => {
        window.flags = 8;
        window.orders = [];
        const engine = DotNet.invokeMethod;
        DotNet.invokeMethod = function (assembly, method, menu, ...args) {
            if (method === "SetDistributionValue" && menu === "knights" && args[0] === 7) {
                orders.push(args);
                flags |= args[1] === 3 ? 16 : 1 << args[1];
                return true;
            }
            const result = engine.apply(this, arguments);
            if (method === "DistributionValues" && menu === "knights") result[2] = flags;
            return result;
        };
    }""")
    panel = q("[data-hub=knights]:visible")
    sheet = panel.locator("[data-sheet=guard]")
    knights = sheet.locator(".knight-swap button")
    swap = sheet.locator(".archer-swap .watch-swap")
    info = sheet.locator(".archer-swap .info-mark")

    def snap(name):
        page.wait_for_timeout(300)
        page.screenshot(path=folder / f"{name}.png")

    def layout(label):
        assert sheet.evaluate("s=>s.scrollWidth <= s.clientWidth + 1"), label
        assert swap.evaluate("""b=>b.offsetHeight>=44 && b.scrollWidth<=b.clientWidth+1 &&
            b.querySelectorAll('canvas').length===2"""), label
        assert info.evaluate("b=>b.offsetWidth>=44 && b.offsetHeight>=44"), (label, info.bounding_box())
        assert knights.count() == 3

    q("[data-hud=military]").tap()
    panel.locator("[data-page=guard]").tap()
    snap("desktop")
    layout("desktop")
    assert swap.inner_text().endswith("Alle Schützen ablösen")
    for w, h in ((768, 1024), (568, 320), (320, 568)):
        page.set_viewport_size(dict(width=w, height=h))
        if w == 320:
            sheet.evaluate("s=>s.scrollTop=0")
            snap("phone-top")
        swap.scroll_into_view_if_needed()
        snap(f"guards-{w}")
        layout(w)
    info.tap()
    assert q("#game-hint:visible").inner_text() == info.get_attribute("data-tip")
    snap("help")
    page.touchscreen.tap(16, 12)
    swap.tap()
    assert page.evaluate("orders") == [[7, 3]]
    assert swap.is_disabled() and not sheet.locator(".knight-swap button:disabled").count()
    assert swap.locator("i").evaluate("i=>getComputedStyle(i).animationName") == "knight-swap"
    snap("busy")
    page.wait_for_function("voices.some(v=>v.file==='wachtausch' && v.ended)")
    clips = page.evaluate("voices.filter(v=>v.file==='wachtausch')")
    assert len(clips) == 1 and clips[0]["duration"] > .1, clips
    print(folder.name, "drum", clips, flush=True)
    page.emulate_media(reduced_motion="reduce")
    assert swap.locator("i").evaluate("i=>getComputedStyle(i).animationName") == "none"
    page.emulate_media(reduced_motion="no-preference")
    knights.first.tap()
    assert page.evaluate("orders.at(-1)") == [7, 2]
    assert sheet.locator(".knight-swap button:disabled").count() == 1
    page.evaluate("flags = 8 | 32")
    sheet.locator(".archer-swap button:disabled:not(.busy)").wait_for()
    assert not sheet.locator(".knight-swap button:disabled").count()
    snap("no-reserve")
    page.evaluate("flags = 0")
    swap.wait_for(state="hidden")
    assert knights.first.is_visible()
    page.evaluate("flags = -1")
    knights.first.wait_for(state="hidden")
    assert not swap.is_visible()
    page.evaluate("flags = 8")
    swap.wait_for()
    swap.press("Enter")
    assert page.evaluate("orders") == [[7, 3], [7, 2], [7, 3]]
    page.evaluate("flags = 8")
    for code in "it fr es nl pt pl tr sv zh hi ar en".split():
        panel.locator(".hub-close").tap()
        page.evaluate("""async lang => {
            const {localize, withLanguage} = await import("./language.js");
            return new Promise(done => withLanguage(lang, () => { localize(lang); done(); }));
        }""", code)
        q("[data-hud=military]").tap()
        panel.locator("[data-page=guard]").tap()
        swap.scroll_into_view_if_needed()
        layout(code)
        assert ("Relieve all archers" in swap.text_content()) == (code == "en"), code
        assert info.get_attribute("data-tip").startswith("Castle reserves") == (code == "en"), code
        if code in ("ar", "fr", "hi"):
            snap(code)
    guard.check("archer swap")
    page.close()
    print(folder.name, "archer swap, three independent knight zones and 13 languages OK", flush=True)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as address, sync_playwright() as pw:
        for engine in harness.browsers(sys.argv[3:]):
            with harness.browser(pw, engine) as current:
                check(current, address, Path(sys.argv[2]) / engine)
