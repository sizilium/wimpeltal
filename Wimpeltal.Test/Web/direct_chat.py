"""Direct messages between two connected friends in the profile and in play.

py -E -X utf8 Wimpeltal.Test/Web/direct_chat.py publish/web OUTPUT chrome firefox
"""
from pathlib import Path
import sys
import tempfile

from playwright.sync_api import expect, sync_playwright

import harness
from friends_flow import CLOSE, DIGEST, HOST, PROFILE
from keyboard_viewport import IPHONE


PORTRAIT = "#profile-friends .friend-row button.friend-chat"
DIALOG = "#direct-overlay[open]"
ALERT = "#mail-dock #direct-alert"
GAME = "[data-hud=game]"
GUEST = "Míla Flink"


def keyboard(page):
    """Pan the visual viewport after a real touch. Keep input and Send reachable."""
    try:
        for top in (24, 76):
            page.evaluate("""top => {
                const v = visualViewport;
                Object.defineProperties(v, {
                    height: {value: 245, configurable: true},
                    offsetTop: {value: top, configurable: true}
                });
                v.dispatchEvent(new Event('resize'));
                v.dispatchEvent(new Event('scroll'));
            }""", top)
            page.wait_for_function("""() => {
                const v = visualViewport;
                return document.activeElement.id === 'direct-input' &&
                    ['direct-input', 'direct-send'].every(id => {
                        const el = document.getElementById(id), r = el.getBoundingClientRect();
                        return r.top >= v.offsetTop && r.bottom <= v.offsetTop + v.height - 60 &&
                            el.contains(document.elementFromPoint(r.x+r.width/2, r.y+r.height/2));
                    });
            }""", timeout=3500)
    finally:
        page.evaluate("""() => {
            const v = visualViewport;
            delete v.height;
            delete v.offsetTop;
            v.dispatchEvent(new Event('resize'));
        }""")


def play(browser, name, url, out):
    guards = []
    unexpected = []

    def missing(response):
        if response.status != 404:
            return
        # Both new profiles check for an existing room before hosting or joining.
        if response.url.endswith("/save-sync") and response.request.method == "POST":
            data = response.request.post_data_json
            if data.get("action") == "poll" and data.get("peek"):
                return
        unexpected.append(response.url.split("?")[0])

    def profile(label, avatar, phone=False):
        size = dict(width=320, height=568) if phone else dict(width=1024, height=768)
        p = browser.new_page(has_touch=True, viewport=size, locale="de",
                             user_agent=IPHONE if phone else None)
        guards.append(harness.Guard(p, allow=["Failed to load resource:.*404"]))
        p.on("response", missing)
        p.set_default_timeout(30000)
        p.goto(url, wait_until="domcontentloaded")
        q = p.locator
        q(PROFILE).tap(timeout=120000)
        q("#profile-name").fill(label, timeout=120000)
        assert not q(PORTRAIT).count()
        q(".avatar-picker button").nth(avatar).tap()
        q("[data-sync=create]").tap()
        q(".save-sync code").wait_for()
        q("#friend-query").wait_for()
        q(CLOSE).tap()
        q("#mp-open").wait_for()
        return p

    def shot(p, label):
        p.screenshot(path=out / f"{name}-{label}.png", mask=[
            p.locator(".save-sync code"), p.locator("#mp-share"), p.locator("#mp-code")])

    def fits(p, selector):
        assert p.locator(selector).evaluate("e => e.scrollWidth <= e.clientWidth + 1"), selector
        assert p.evaluate("document.documentElement.scrollWidth <= innerWidth + 1")

    def check_chat(p, peer):
        q = p.locator
        expect(q(DIALOG)).to_contain_text(peer)
        expect(q("#direct-input")).to_be_visible()
        expect(q("#direct-send")).to_be_visible()
        assert not q("#mp-place:visible, .mp-jump:visible").count()
        fits(p, DIALOG)

    def message(p, text, own=False):
        bubble = p.locator("#direct-log p").filter(has_text=text)
        expect(bubble).to_have_count(1, timeout=30000)
        assert bubble.evaluate("p => p.classList.contains('mp-own')") == own

    def send(p, text, pan=False):
        field = p.locator("#direct-input")
        field.tap()
        expect(field).to_be_focused()
        p.keyboard.insert_text(text)
        if pan:
            keyboard(p)
        p.locator("#direct-send").tap()
        message(p, text, own=True)
        expect(field).to_have_value("")

    a = profile(HOST, 17)
    b = profile(GUEST, 8, phone=True)
    qa, qb = a.locator, b.locator
    qa(PROFILE).tap()
    qa("#friend-query").fill("Míla")
    qa(".friends-results [data-friend=request]").wait_for()
    assert not qa(PORTRAIT).count()
    qa(".friends-results [data-friend=request]").tap()
    qa(".friends-outgoing .friend-row").wait_for()
    qb(PROFILE).tap()
    qb(".friends-incoming [data-friend=accept]").wait_for()
    assert not qb(PORTRAIT).count()
    qb(".friends-incoming [data-friend=accept]").tap()
    for p in (a, b):
        button = p.locator(PORTRAIT)
        expect(button).to_have_attribute("data-online", "true", timeout=30000)
        button.scroll_into_view_if_needed()
        expect(button).to_be_in_viewport(ratio=.95)
        assert button.evaluate("""button => {
            const dot = getComputedStyle(button, '::after');
            const [r, g, b] = dot.backgroundColor.match(/[0-9]+/g).map(Number);
            return dot.content !== 'none' && parseFloat(dot.width) >= 8 && g > r && g > b;
        }""")
        fits(p, "#profile-friends")
        shot(p, "friends-phone" if p == b else "friends-tablet")

    # Names and messages are never markup. The direct chat offers no map action.
    qa(PORTRAIT + " canvas").tap()
    check_chat(a, GUEST)
    greeting = "Hallo <b>Míla</b>!"
    send(a, greeting)
    expect(qb(PORTRAIT)).to_have_attribute("data-unread", "1", timeout=30000)
    shot(b, "unread")
    qb(PORTRAIT + " canvas").tap()
    check_chat(b, HOST)
    message(b, greeting)
    assert not qb("#direct-log b").count()
    token = "[map 900 12 16]"
    qb("#direct-input").fill(token)
    qb("#direct-send").tap()
    expect(qb("#direct-panel [role=status]")).to_contain_text("Nur Text")
    expect(qb("#direct-input")).to_have_value(token)
    qb("#direct-input").fill("")
    send(b, "Guten Morgen!", pan=True)
    message(a, "Guten Morgen!")
    for p in (a, b):
        assert not p.locator("#direct-log button").count()
        p.locator("#direct-title").tap()
    shot(b, "profile-chat")
    qb("#direct-back").tap()
    expect(qb(DIALOG)).to_be_hidden()
    expect(qb(PORTRAIT)).to_be_in_viewport(ratio=.95)
    assert not qb(PORTRAIT).get_attribute("data-unread")
    qb(CLOSE).tap()
    print(name, "online, unread, direct text, touch keyboard and Back passed", flush=True)

    # A friend in the front menu can reach a player in a separate solo game.
    qb("[data-menu=new]").tap()
    qb("#touch-start").tap()
    qb("#production-guide footer > button").tap(timeout=90000)
    qb(GAME).wait_for()
    expect(qb(ALERT)).to_be_hidden()
    send(a, "Am Fluss?")
    qb(ALERT).wait_for()
    expect(qb(DIALOG)).to_be_hidden()
    shot(b, "solo-alert")
    qb(ALERT).tap()
    check_chat(b, HOST)
    message(b, "Am Fluss?")
    shot(b, "solo-chat")
    send(b, "Ja, an der Mühle.")
    message(a, "Ja, an der Mühle.")
    qb("#direct-close").tap()
    expect(qb(ALERT)).to_be_hidden()
    expect(qb(GAME)).to_be_visible()
    qb(GAME).tap()
    qb("#direct-open").wait_for()
    shot(b, "solo-menu")
    qb("#direct-open").tap()
    qb("#direct-list .friend-chat").wait_for()
    shot(b, "solo-list")
    qb("#direct-list .friend-chat").tap()
    check_chat(b, HOST)
    message(b, "Ja, an der Mühle.", own=True)
    qb("#direct-back").tap()
    qb("#direct-list .friend-chat").wait_for()
    qb("#direct-close").tap()
    qb("[data-action=ShowQuit]:visible").tap()
    qb("[data-action=QuitConfirm]:visible").tap()
    qb(PROFILE).wait_for()
    print(name, "solo alert, reply, list and return to game menu passed", flush=True)

    # The same two people share a match. Both channels must remain separate.
    qa("#direct-back").tap()
    qa("#profile-friends [data-friend=invite]").tap()
    qa("#mp-share").wait_for()
    qb(PROFILE).tap()
    # An invitation replaces the regular row but retains the friend's portrait.
    qb("#profile-friends .friends-invites .friend-chat").tap()
    check_chat(b, HOST)
    message(b, "Ja, an der Mühle.", own=True)
    qb("#direct-back").tap()
    qb("#profile-friends [data-friend=join]").tap()
    expect(qa("#mp-players")).to_contain_text(GUEST, timeout=30000)
    qa("#mp-start").tap()
    for p in (a, b):
        p.locator("#mp-chat-toggle").wait_for(timeout=90000)
        p.locator("[data-hud=build]").tap()
    a.wait_for_function(DIGEST + ".players.every(player => player.castle)")
    qa("#mp-chat-toggle").tap()
    expect(qa("#mp-place")).to_be_visible()
    assert not qa("#mp-log p").count()
    qa("#mp-input").fill("Nur im Spiel")
    qa("#mp-send").tap()
    expect(qb("#mp-log")).to_contain_text("Nur im Spiel", timeout=30000)
    # Keep the keyboard open when tapping Close on a letterboxed tablet.
    expect(qa("#mp-input")).to_be_focused()
    qa("#mp-close").tap()
    qa(GAME).tap()
    qa("#direct-open").tap()
    qa("#direct-list .friend-chat").tap()
    check_chat(a, GUEST)
    expect(qa("#direct-log")).not_to_contain_text("Nur im Spiel")
    send(a, "Nur unter Freunden")
    qb(ALERT).wait_for()
    shot(b, "match-alert")
    qb(ALERT).tap()
    check_chat(b, HOST)
    message(b, "Nur unter Freunden")
    expect(qb("#direct-log")).not_to_contain_text("Nur im Spiel")
    send(b, "Verstanden")
    message(a, "Verstanden")
    shot(a, "match-chat")
    qb("#direct-close").tap()
    qb("#mp-chat-toggle").tap()
    expect(qb("#mp-place")).to_be_visible()
    expect(qb("#mp-log p")).to_have_count(1)
    expect(qb("#mp-log")).to_contain_text("Nur im Spiel")
    shot(b, "room-chat")
    assert not unexpected, unexpected
    for guard in guards:
        guard.check(name)
    print(name, "room chat and direct messages stay separate in a live match", flush=True)


if __name__ == "__main__":
    package, output = map(Path, sys.argv[1:3])
    output.mkdir(exist_ok=True, parents=True)
    with sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], supported=harness.BROWSERS):
            with tempfile.TemporaryDirectory() as tmp, \
                    harness.serve(package, sync_db=Path(tmp)/"db") as url, \
                    harness.browser(pw, name) as browser:
                play(browser, name, url, output)
