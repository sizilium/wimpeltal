"""Check independent opponent traits on the narrowest supported phone."""
import sys
from playwright.sync_api import sync_playwright
import harness


def check(page, url, lang):
    page.goto(url + "?lang=" + lang, wait_until="domcontentloaded")
    q = page.locator
    q("[data-menu=new]").tap()
    assert q("html").get_attribute("lang") == lang
    opponents = q(".player-settings nav button")
    opponents.nth(1).tap()
    picker = q("#setup-character")
    assert picker.input_value() == "0"
    assert q(".setup-character label + #setup-character").count() == 1
    labels = picker.locator("option").all_text_contents()
    assert len(set(labels)) == 11 and all(labels), (lang, labels)
    picker.select_option("5")
    q("#setup-next").tap()
    assert picker.input_value() == "5"
    q(".setup-character .info-dot").tap()
    assert q(".character-description").is_visible()
    # Reserve the native arrow and measure every choice with the actual UI font.
    clipped = picker.evaluate("""s => {
        const style = getComputedStyle(s), ctx = document.createElement('canvas').getContext('2d');
        ctx.font = style.font;
        const width = s.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - 21;
        return [...s.options].map(o => o.text).filter(t => ctx.measureText(t).width > width);
    }""")
    assert not clipped, (lang, clipped)
    assert q(".setup-character label").evaluate("l => l.scrollWidth <= l.clientWidth + 1 && l.clientHeight < 32")
    if opponents.count() < 4:
        opponents.last.tap()
    opponents.nth(2).tap()
    assert picker.input_value() == "0"
    picker.select_option("5")
    opponents.nth(1).tap()
    assert picker.input_value() == "5"
    print(lang, "OK", flush=True)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw, harness.browser(pw, "chrome") as browser:
        page = browser.new_page(viewport={"width": 320, "height": 640}, is_mobile=True, has_touch=True,
                                service_workers="block")
        page.set_default_timeout(60000)
        page.add_init_script("localStorage.setItem('wimpeltal.graphics','low')")
        for code in sys.argv[2:] or "de en fr it nl es pt pl sv tr zh hi ar".split():
            check(page, url, code)
