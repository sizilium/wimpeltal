"""Emulate iOS viewport panning and the floating keyboard accessory strip."""

IPHONE = ("Mozilla/5.0 (iPhone; CPU iPhone OS 26_0 like Mac OS X) "
          "AppleWebKit/605.1.15 Version/26.0 Mobile/15E148 Safari/604.1")


IPAD = ("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) "
        "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.0 Safari/605.1.15")


def check_early(page, field):
    """Before any keyboard is reported the field must already sit in the upper part."""
    if page.evaluate("matchMedia('(pointer:coarse)').matches"):
        page.wait_for_timeout(80)
        box = field.bounding_box()
        size = page.viewport_size
        limit = max(260, size["height"] * (.42 if size["width"] > size["height"] else .5))
        assert box["y"] >= 0 and box["y"] + box["height"] <= limit, (box, size)


def check_tap(page, field):
    """A real press focuses the field and moves the form under the finger. Its
    click must not reach the backdrop, which would close the dialog."""
    page.evaluate("document.activeElement.blur()")
    page.wait_for_timeout(700)
    field.scroll_into_view_if_needed()
    box = field.bounding_box()
    page.mouse.move(box["x"] + box["width"] / 2, box["y"] + box["height"] / 2)
    page.mouse.down()
    page.wait_for_timeout(60)
    page.mouse.up()
    check_early(page, field)
    page.wait_for_timeout(400)
    assert field.is_visible() and field.evaluate("el => el === document.activeElement"), "The tap closed the dialog."


def check_keyboard(page, selector, *, late_pan=False, snapshot=None):
    field = page.locator(selector)
    check_tap(page, field)
    field.focus()
    value = field.input_value()
    # Reproduce a page left scrolled by the system, even though the game
    # normally has no document scroll range.
    style = page.add_style_tag(content="html {overflow-y:auto!important;} body::after {content: ''; position:absolute; top:calc(100vh + 130px); height:1px;}")
    page.evaluate("scrollTo(0, 90)")

    def resize(top, scale):
        page.evaluate("""([top, scale]) => {
            const vv = visualViewport;
            Object.defineProperties(vv, {
                height: {value: innerHeight > 500 ? 385 : innerHeight > 350 ? 210 : 173, configurable:true},
                offsetTop: {value: top, configurable:true},
                scale: {value: scale, configurable:true}
            });
            vv.dispatchEvent(new Event('resize'));
            vv.dispatchEvent(new Event('scroll'));
        }""", [top, scale])

    def visible():
        page.wait_for_function("""s => {
            const field = document.querySelector(s), r = field.getBoundingClientRect(), v = visualViewport;
            const safe = v.offsetTop + v.height - (v.height > 300 ? 80 : 56);
            const controls = [field];
            if (s === "#mp-input") controls.push(document.querySelector("#mp-send"));
            return document.activeElement === field && controls.every(el => {
                const b = el.getBoundingClientRect();
                return b.top >= v.offsetTop && b.bottom <= safe &&
                    [b.top+4,b.bottom-4].every(y => document.elementFromPoint(b.x+b.width/2,y) === el);
            });
        }""", arg=selector, timeout=3500)
        assert field.input_value() == value

    try:
        resize(32, 1)
        visible()
        if late_pan:
            resize(80, 1.015)
            page.wait_for_timeout(650 if selector == "#mp-input" else 160)
            # The system may scroll the *form* after its last viewport event.
            field.evaluate("""f => {
                const panel=f.closest('.game-menu');
                if (f.id === "mp-input") panel.scrollTop = 0;
                else panel.scrollTop -= panel.getBoundingClientRect().bottom - f.getBoundingClientRect().bottom + 45;
            }""")
            visible()
            field.press("End")
            if snapshot:
                page.screenshot(path=snapshot, mask=[page.locator(".save-sync code")])
            field.blur()
            page.wait_for_timeout(800)
            page.evaluate("scrollTo(0, 100)")
    finally:
        page.evaluate("""() => {
            if (document.activeElement.id !== "mp-code") document.activeElement.blur();
            const v = visualViewport;
            delete v.height;
            delete v.offsetTop;
            delete v.scale;
            v.dispatchEvent(new Event('resize'));
        }""")
    page.wait_for_function("""() => !scrollY && !scrollX && !document.querySelector('#stage').scrollTop""", timeout=3000)
    style.evaluate("el=>el.remove()")
    if selector == "#mp-code":
        assert field.evaluate("el=>el === document.activeElement")
        field.blur()


def check_unreported(page):
    """A keyboard the browser never reports (iPad fullscreen), or a real one: the
    dialog keeps its size, and the field stays in the upper part while it is used,
    also when the system moves the form later on."""
    q = page.locator
    size = lambda s: q(s).evaluate("el => [el.offsetWidth, el.offsetHeight]")
    top = lambda s: q(s).evaluate("el => Math.round(el.getBoundingClientRect().top)")
    for selector, dialog in (("#profile-name", ".game-profile"), (".save-sync input", ".game-profile")):
        page.evaluate("document.activeElement.blur()")
        page.wait_for_timeout(700)
        before, place = size(dialog), top(dialog)
        for _ in range(2):
            q(selector).focus()
            page.wait_for_timeout(1400)
            assert size(dialog) == before, (selector, before, size(dialog))
            check_early(page, q(selector))
            shut = q(dialog + " .hub-close")
            box = shut.bounding_box()
            assert box["y"] >= 0 and shut.evaluate("b => { const r=b.getBoundingClientRect(); return b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)); }"), box
            q(selector).evaluate("""f => {
                f.closest('.game-menu').scrollTop = 9999;
                f.closest('#game-menus').scrollTop = 200;
                document.querySelector('#stage').scrollTop = 120;
            }""")
            page.wait_for_timeout(500)
            check_early(page, q(selector))
            page.evaluate("document.activeElement.blur()")
            page.wait_for_timeout(700)
            assert top(dialog) == place and not q(".keyboard-open").count(), (selector, place, top(dialog))


def check_closing(page, selector, dialog):
    """Closing the keyboard brings the dialog back to its place and size, with and without the focus."""
    field = page.locator(selector)
    box = lambda: page.locator(dialog).evaluate("el => { const r = el.getBoundingClientRect(); return [r.x, r.y, r.width, r.height].map(Math.round); }")
    keyboard = lambda open: page.evaluate("""open => {
        if (open) Object.defineProperty(visualViewport, 'height', {value: innerHeight * .5, configurable: true});
        else delete visualViewport.height;
        visualViewport.dispatchEvent(new Event('resize'));
    }""", open)
    page.evaluate("document.activeElement.blur()")
    page.wait_for_timeout(700)
    before = box()
    for _ in range(2):
        field.tap()
        page.wait_for_timeout(200)
        keyboard(True)
        page.wait_for_timeout(700)
        assert box() != before, "The dialog did not move for the keyboard."
        keyboard(False)
        page.wait_for_timeout(900)
        assert field.evaluate("el => el === document.activeElement")
        assert box() == before and not page.locator(".keyboard-open").count(), (before, box())
    field.tap()
    page.wait_for_timeout(300)
    assert box() != before
    page.locator(dialog + " h2").first.evaluate("el => el.click()")
    page.wait_for_timeout(700)
    assert box() == before and not field.evaluate("el => el === document.activeElement"), (before, box())


def profile(browser, url, out, name, installed):
    page = browser.new_page(has_touch=True, viewport=dict(width=402, height=812), locale="de",
                            user_agent=IPHONE if installed else None)
    if installed:
        page.add_init_script("Object.defineProperty(navigator,'standalone',{value:true})")
    q = page.locator
    page.goto(url, wait_until="domcontentloaded")
    q("[data-menu=profile]").tap(timeout=120000)
    if installed:
        assert page.evaluate("document.documentElement.classList.contains('window-fit')")
    q("#profile-name").fill("Mira")
    check_keyboard(page, "#profile-name")
    check_keyboard(page, ".save-sync input")
    q("[data-sync=restore]").tap()
    check_keyboard(page, ".save-sync input")
    q("[data-sync=create]").tap()
    q("#friend-query").fill("Wald")
    check_keyboard(page, "#friend-query", late_pan=True, snapshot=out / f"{name}-search.png")
    q(".game-profile .hub-close").tap()
    q("#mp-open").tap()
    q("#mp-code").fill("AB")
    check_keyboard(page, "#mp-code")
    page.set_viewport_size(dict(width=667, height=320))
    check_keyboard(page, "#mp-code")
    q("#mp-close").tap()
    q("#front-menu").wait_for()
    page.close()
    print(name, "profile, pairing, recovery, search and room code passed", flush=True)


def tablet(browser, url, out, name):
    """iPad, landscape and portrait: every text field, also while saving a match."""
    page = browser.new_page(has_touch=True, is_mobile=name != "firefox", viewport=dict(width=1180, height=820),
                            locale="de", user_agent=IPAD)
    q = page.locator
    page.goto(url, wait_until="domcontentloaded")
    q("[data-menu=profile]").tap(timeout=120000)
    q("#profile-name").fill("Mira")
    for width, height in ((1180, 820), (820, 1180)):
        page.set_viewport_size(dict(width=width, height=height))
        check_keyboard(page, "#profile-name")
        check_keyboard(page, ".save-sync input")
    # From here on the field moves only once a keyboard was reported, so this is a page of its own.
    other = browser.new_page(has_touch=True, is_mobile=name != "firefox", viewport=dict(width=1180, height=820),
                             locale="de", user_agent=IPAD)
    other.goto(url, wait_until="domcontentloaded")
    other.locator("[data-menu=profile]").tap(timeout=120000)
    check_unreported(other)
    check_closing(other, ".save-sync input", ".game-profile")
    other.close()
    q("[data-sync=create]").tap()
    q("#friend-query").wait_for()
    for width, height in ((820, 1180), (1180, 820)):
        page.set_viewport_size(dict(width=width, height=height))
        check_keyboard(page, "#friend-query")
    q(".game-profile .hub-close").tap()
    q("#mp-open").tap()
    q("#mp-code").fill("AB")
    check_keyboard(page, "#mp-code")
    # A pan left over from the last keyboard must not push the form down.
    page.evaluate("Object.defineProperty(visualViewport,'offsetTop',{value:200,configurable:true}); visualViewport.dispatchEvent(new Event('scroll'))")
    page.wait_for_timeout(100)
    q("#mp-code").focus()
    page.evaluate("""() => {
        Object.defineProperty(visualViewport,'height',{value:400,configurable:true});
        visualViewport.dispatchEvent(new Event('resize'));
    }""")
    page.wait_for_timeout(700)
    box = q("#mp-code").bounding_box()
    # Visible both when 200 is the real pan and when it is a leftover.
    assert box["y"] >= 200 and box["y"] + box["height"] <= 400, box
    page.screenshot(path=out / f"{name}-tablet-code.png")
    page.evaluate("() => { const v=visualViewport; document.activeElement.blur(); delete v.height; delete v.offsetTop; v.dispatchEvent(new Event('resize')); }")
    page.close()
    print(name, "tablet fields passed", flush=True)


if __name__ == "__main__":
    from pathlib import Path
    import sys
    import tempfile
    import harness
    from playwright.sync_api import sync_playwright

    package, out = map(Path, sys.argv[1:3])
    out.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], supported=("chrome", "firefox", "webkit")):
            with tempfile.TemporaryDirectory() as tmp, harness.serve(package, sync_db=Path(tmp)/"db") as url:
                with harness.browser(pw, name) as browser:
                    profile(browser, url, out, name, installed=name != "firefox")
                    tablet(browser, url, out, name)
