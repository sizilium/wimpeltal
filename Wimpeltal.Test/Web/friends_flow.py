"""Friend requests, invitations and a two-player game against a private temporary service.

Run py -E -X utf8 Wimpeltal.Test/Web/friends_flow.py publish/web OUTPUT chrome firefox
"""
from pathlib import Path
import sys
import tempfile

from playwright.sync_api import expect, sync_playwright

import harness


PROFILE = "[data-menu=profile]"
CLOSE = ".game-profile .hub-close"
DIGEST = "DotNet.invokeMethod('Wimpeltal.Web','MultiplayerDigest')"
HOST = "Jörg von der Mühle"
GUEST = "Míla <b>Flink</b>"


def play(browser, name, url, out):
    errors = []

    def profile(label, avatar, width, height, locale):
        page = browser.new_page(has_touch=True, viewport=dict(width=width, height=height), locale=locale)
        page.on("pageerror", lambda e: errors.append(type(e).__name__))
        page.set_default_timeout(30000)
        page.goto(url, wait_until="domcontentloaded")
        q = page.locator
        q(PROFILE).wait_for(timeout=120000)
        assert not q("#mp-open").is_visible(), "local-only player sees multiplayer"
        q(PROFILE).tap()
        assert not q("#friend-query").is_visible()
        # The profile button may already be visible during the first load of world art.
        q("#profile-name").wait_for(timeout=120000)
        q("#profile-name").fill(label)
        q(".avatar-picker button").nth(avatar).tap()
        q("[data-sync=create]").tap()
        q(".save-sync code").wait_for()
        q("#friend-query").wait_for()
        expect(q(".game-profile .friends > small").first).to_be_hidden()
        q(CLOSE).tap()
        q("#mp-open").wait_for()
        return page

    def friend(page, action, group=".friends"):
        scope = "" if group.startswith("#mp-") else ".game-profile "
        return page.locator(f"{scope}{group} [data-friend={action}]")

    def fits(page, selector=".game-profile .friends"):
        panel = page.locator(selector)
        panel.wait_for()
        assert panel.evaluate("el => el.scrollWidth <= el.clientWidth + 1"), selector
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth + 1")

    def screenshot(page, title):
        page.screenshot(path=out / f"{name}-{title}.png", mask=[
            page.locator(".save-sync"), page.locator("#mp-share"), page.locator("#mp-code")])

    a = profile(HOST, 17, 1180, 760, "de")
    b = profile(GUEST, 8, 390, 844, "fr")
    # The first list fetch after opening the profile may fail. Recovery
    # must reach this view even if the server still has the same empty list.
    def lose_list(route):
        body = route.request.post_data_json
        if body and body.get("op") == "friends" and body.get("action") == "list":
            route.abort()
        else:
            route.continue_()
    a.route("**/save-sync", lose_list)
    a.locator(PROFILE).click()
    warning = a.locator(".game-profile .friends-status")
    warning.wait_for()
    a.unroute("**/save-sync", lose_list)
    a.evaluate("window.dispatchEvent(new Event('online'))")
    expect(warning).to_have_text("", timeout=6000)
    name_field = a.locator("#profile-name")
    name_field.fill("   ")
    a.locator("#friend-query").fill("MÍ")
    expect(name_field).to_have_attribute("aria-invalid","true")
    name_field.fill(HOST)
    assert name_field.evaluate("n => n.validity.valid")
    assert not name_field.get_attribute("aria-invalid")
    a.locator("#friend-query").press("Enter")
    a.locator(".game-profile .friends-status").wait_for()
    assert not friend(a, "request").count()
    with a.expect_response(lambda r: r.url.endswith("/save-sync") and r.request.method == "POST"
                           and r.request.post_data_json.get("action") == "search") as response:
        a.locator("#friend-query").fill("MÍL")
    cards = response.value.json()["results"]
    assert len(cards) == 1 and set(cards[0]) == {"id", "name", "avatar"}
    assert cards[0]["name"] == GUEST and cards[0]["avatar"] == 8
    result = a.locator(".friends-results")
    expect(result).to_contain_text(GUEST)
    assert not result.locator("bdi b").filter(has_text="Flink").count()
    friend(a, "request", ".friends-results").click()
    expect(a.locator(".friends-outgoing")).to_contain_text(GUEST)
    expect(a.locator("#friend-query")).to_have_value("")
    assert not friend(a, "invite").is_visible()
    b.locator(PROFILE).tap()
    expect(b.locator(".friends-incoming")).to_contain_text(HOST)
    friend(b, "accept", ".friends-incoming").tap()
    for page, peer in ((a, GUEST), (b, HOST)):
        expect(page.locator(".game-profile .friends-list")).to_contain_text(peer, timeout=30000)
        expect(friend(page, "invite", ".friends-list")).to_have_count(1)
        assert not friend(page, "accept").count()
        expect(page.locator(".game-profile .friends-list canvas")).to_have_count(1)
        fits(page)
    print(name, "profiles, search and acceptance passed", flush=True)

    # First invite directly from the desktop profile. The guest dismisses it.
    friend(a, "invite", ".friends-list").click()
    a.locator("#mp-share").wait_for()
    expect(a.locator("#mp-friends .friend-row small")).to_have_count(1)
    b.bring_to_front()
    b.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
    friend(b, "join", ".friends-invites").wait_for()
    expect(b.locator(".game-profile .friends-invites")).to_contain_text(HOST)
    friend(b, "dismiss", ".friends-invites").tap()
    friend(b, "join").wait_for(state="hidden")
    a.locator("#mp-leave").click()
    a.locator("#mp-overlay").wait_for(state="hidden")
    b.locator(CLOSE).tap()
    print(name, "profile invitation dismissed", flush=True)

    # Reverse the roles. A new page load must restore the relationship.
    b.reload(wait_until="domcontentloaded")
    b.locator("#mp-open").tap(timeout=120000)
    friend(b, "invite", "#mp-setup .friends-list").wait_for(timeout=120000)
    assert not b.locator("#mp-setup .friends :is(input,[data-friend=remove])").count()
    fits(b, "#mp-setup .friends")
    if name == "chrome":
        friend(b, "invite", "#mp-setup .friends-list").tap()
    else:
        b.locator("#mp-create").tap()
        friend(b, "invite", "#mp-lobby .friends-list").tap()
    b.locator("#mp-share").wait_for()
    copy = b.locator("#mp-copy")
    expect(copy).to_have_accessible_name("Copier")
    assert not copy.inner_text().strip() and copy.locator("svg rect").count() == 1
    if name == "chrome":
        b.context.grant_permissions(["clipboard-write"])
        b.evaluate("navigator.clipboard.writeText = async s => window.copiedCode = s")
        copy.tap()
        expect(copy.locator("svg rect")).to_have_count(0)
        assert b.evaluate("window.copiedCode") == b.locator("#mp-share").input_value()
        expect(copy.locator("svg rect")).to_have_count(1)
    b.set_viewport_size(dict(width=844, height=390))
    b.wait_for_function("innerWidth>innerHeight")
    fits(b, "#mp-lobby")
    screenshot(b, "lobby")
    a.locator("#mp-open").click()
    join = friend(a, "join", "#mp-setup .friends-invites")
    join.wait_for()
    expect(a.locator("#mp-setup .friends-invites")).to_contain_text(GUEST)
    assert not a.locator("#mp-setup .friends-list .friend-row").count()
    join.scroll_into_view_if_needed()
    screenshot(a, "invitation")
    join.click()
    for p in (a, b):
        expect(p.locator("#mp-players")).to_contain_text(HOST, timeout=30000)
        expect(p.locator("#mp-players")).to_contain_text(GUEST)
    b.locator("#mp-start").tap()
    for p, seat in ((a, 1), (b, 0)):
        p.locator("#mp-chat-toggle").wait_for()
        assert p.evaluate(DIGEST)["seat"] == seat
        p.locator("[data-hud=build]").tap()
    for p in (a, b):
        p.wait_for_function(DIGEST+".players.every(x=>x.castle)")
    print(name, "lobby invitation, join and both castles passed", flush=True)
    # Opening an invitation on a second device cannot take over the guest's
    # running seat. Use an isolated copy of this test account in memory.
    with browser.new_context(storage_state=a.context.storage_state(), has_touch=True,
                             viewport=dict(width=820, height=1024)) as tablet:
        other = tablet.new_page()
        other.goto(url, wait_until="domcontentloaded")
        other.locator(PROFILE).tap(timeout=120000)
        friend(other, "invite", ".friends-list").tap(timeout=120000)
        other.locator("#mp-resume").wait_for()
        assert other.evaluate(DIGEST) is None
        other.locator("#mp-close").tap()
    print(name, "invitation on second device leaves running seat alone", flush=True)
    a.locator("#mp-chat-toggle").click()
    if not a.locator("#mp-leave").is_visible():
        a.locator("#mp-more").click()
    a.locator("#mp-leave").click()
    a.locator("#mp-confirm").click()
    # The remaining player acknowledges the end-of-match notice.
    b.locator("#mp-close").tap()
    for p in (a, b):
        p.locator("#front-menu").wait_for()
        p.locator("#mp-overlay").wait_for(state="hidden")
        assert p.evaluate(DIGEST) is None
        p.locator(PROFILE).tap()
        friend(p, "remove", ".friends-list").wait_for()
        assert not friend(p, "join").count()
    b.set_viewport_size(dict(width=390, height=844))
    remove = friend(b, "remove", ".friends-list")
    remove.scroll_into_view_if_needed()
    screenshot(b, "friends")
    remove.tap()
    friend(b, "cancel").tap()
    remove.tap()
    friend(b, "confirm").tap()
    for p in (a, b):
        friend(p, "invite", ".friends-list").wait_for(state="hidden")
        assert not friend(p, "remove").count()
        p.locator(CLOSE).tap()
    assert not errors, errors
    print(name, "removal propagated to both profiles", flush=True)


if __name__ == "__main__":
    target, out = map(Path, sys.argv[1:3])
    out.mkdir(exist_ok=True, parents=True)
    with sync_playwright() as pw:
        for name in sys.argv[3:] or ["chrome", "firefox"]:
            with tempfile.TemporaryDirectory() as tmp, \
                    harness.serve(target, sync_db=Path(tmp)/"db") as url, \
                    harness.browser(pw, name) as browser:
                play(browser, name, url, out)
