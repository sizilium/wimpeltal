"""Display every seat of 3 vs 3 and 4 vs 4 matches, including the last castle and report.

py -E -X utf8 Wimpeltal.Test/Web/coop_realms.py <package> <screenshots> chrome firefox

Feed a deterministic opening through the public replay API without waiting
for real time. Separate room tests cover profiles, the lobby and transport.
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright

import harness


def run(browser, name, url, out, n):
    name += f"-{n}v{n}"
    p = browser.new_page(has_touch=True, viewport=dict(width=390, height=844), locale="de")
    p.add_init_script("localStorage.setItem('wimpeltal.productionGuideSeen','1')")
    guard = harness.Guard(p)
    p.set_default_timeout(30000)
    q = p.locator

    def call(method, *args):
        return p.evaluate("args => DotNet.invokeMethod('Wimpeltal.Web', ...args)", [method, *args])

    try:
        p.goto(url, wait_until="domcontentloaded")
        # The setup opens the rendering surface, same as a lobby start.
        q("[data-menu=new]").tap(timeout=120000)
        q("#touch-start").wait_for()
        p.wait_for_function("() => performance.getEntriesByName('wimpeltal-world').length > 0", timeout=90000)
        args = [n-1, "8667715887436237", n, n, n+3, [20] * (2*n), list(range(26,26+n)), 14 if n==4 else 11]
        assert not call("MultiplayerStartPlayers", *args)
        assert call("MultiplayerStartCoop", *args)
        digest = call("MultiplayerDigest")
        assert digest["coop"] and digest["seat"] == n-1 and len(digest["sites"]) == n
        for seat, site in enumerate(digest["sites"]):
            assert call("MultiplayerStep", seat, f"[1,{site}]")
        for ticks in (5000, 5000, 2000):
            assert call("MultiplayerStep", -1, str(ticks))
        current = call("MultiplayerDigest")
        players = current["players"]
        assert len(players) == 2*n and all(player["castle"] for player in players)
        assert all(player["buildings"] > 1 for player in players[n:]), players
        assert not call("MultiplayerStep", 2*n-1, "[19,1]")
        profiles = call("RivalProfiles")["rivals"]
        assert [r["slot"] for r in profiles if r["ally"]] == list(range(n-1))
        assert profiles[-1]["color"] == ("rgb(248,241,235)" if n==4 else "rgb(255,147,45)")
        q("[data-hud=map]").tap()
        q("#minimap").wait_for()
        rows = 256 if n==4 else 128
        origin, near = digest["sites"][-1], players[-1]["flagSite"]
        assert near < 256 * rows
        dy = ((near // 256 - origin // 256 + rows//2) % rows) - rows//2
        assert call("VisitMapTile", (near - origin + 128 - dy // 2) % 256, dy + rows//2)
        p.wait_for_timeout(500)
        p.screenshot(path=out / f"{name}-last-castle.png")
        q("[data-hud=map]").tap()
        q("[data-hud=stats]").tap()
        q("[data-hub=statistics] [data-action=ShowPlayerStatistics]").tap()
        report = q("[data-hub=report]:visible")
        buttons = report.locator(".report-teams button")
        buttons.last.wait_for()
        assert buttons.count() == 2*n
        shapes = buttons.locator(".player-mark").evaluate_all("marks=>marks.map(m=>m.dataset.mark)")
        assert shapes == ["circle", "square", "triangle", "diamond", "cross", "star", "shield", "crown"][:2*n], shapes
        assert len(set(report.locator("svg path").evaluate_all(
            "paths=>paths.map(path=>path.getAttribute('stroke-dasharray'))"))) == 2*n
        p.screenshot(path=out / f"{name}-teams.png")
        for seat in (0, 2*n-1):
            buttons.nth(seat).tap()
            profile = report.locator(".realm-profile:visible")
            profile.wait_for()
            assert ("Verbündeter" in profile.inner_text()) == (seat == 0)
            assert profile.locator(".player-mark").get_attribute("data-slot") == str(seat)
            report.locator(".menu-back").tap()
        p.set_viewport_size(dict(width=844, height=390))
        buttons.last.tap()
        p.screenshot(path=out / f"{name}-last-profile.png")
        report.locator(".hub-close").tap()
        assert call("MultiplayerDigest")["hash"] == current["hash"]
        print(name, current["hash"], shapes, flush=True)
        return current["hash"]
    finally:
        guard.check(name)
        p.close()


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    checksums = {3:set(),4:set()}
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            with harness.browser(pw, name) as browser:
                for n in (4,3):
                    checksums[n].add(run(browser, name, url, out, n))
    assert all(len(hashes)==1 for hashes in checksums.values()), checksums
