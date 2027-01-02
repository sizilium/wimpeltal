"""Mission selection in the browser (2.3.77, package M1: K2, K7).

    py -X utf8 mission_select.py <url|package folder> <screenshot folder> [chrome|firefox ...]

Checks, per screen size (phone, landscape, desktop):
- the last played mission survives a new page and browsing without starting;
- older profiles fall back to the newest unlock or the mission after the
  highest win among the free missions. A new player starts at mission 1;
- the card shows subtitle, briefing and every opponent with its description;
  a won mission shows its record (pennants, best time);
- the list of all missions is one tap away, shows locked missions as locked
  and a second tap shows a mission;
- touch controls keep their place, desktop dialogs fit the selected content,
  every control is at least 44 px, nothing scrolls sideways;
- the close button leads back to the main menu.

WIMPELTAL_TEST_LANGUAGE (default de) picks the language. Each case runs in
its own browser context, so IndexedDB starts empty.
"""
import os
import re
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

if len(sys.argv) < 3:
    harness.fail_usage("mission_select.py <url|package folder> <screenshot folder> [chrome|firefox ...]")
url, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
LANG = os.environ.get("WIMPELTAL_TEST_LANGUAGE", "de")
LOCALES = {"de": "de-CH", "en": "en-GB", "it": "it-IT", "fr": "fr-FR", "es": "es-ES", "nl": "nl-NL",
           "pt": "pt-BR", "pl":"pl-PL", "tr":"tr-TR", "sv":"sv-SE"}
VIEWS = {"phone": (390, 844), "landscape": (844, 390), "desktop": (1280, 800)}
chosen = os.environ.get("WIMPELTAL_SELECT_VIEWS", "phone,landscape,desktop").split(",")

SEED = """([unlocked, records]) => new Promise((resolve, reject) => {
    const open = indexedDB.open("wimpeltal.campaign");
    open.onupgradeneeded = () => open.result.createObjectStore("progress");
    open.onsuccess = () => {
        const t = open.result.transaction("progress", "readwrite");
        const store = t.objectStore("progress");
        store.put(unlocked, "unlocked");
        for (const [n, record] of records) store.put(record, "mission:" + n);
        t.oncomplete = () => { open.result.close(); resolve(); };
        t.onerror = reject;
    };
})"""


def start(browser, view, unlocked=None, records=()):
    width, height = VIEWS[view]
    touch = view != "desktop"
    context = browser.new_context(has_touch=touch, viewport={"width": width, "height": height},
                                  device_scale_factor=2 if touch else 1, locale=LOCALES[LANG])
    page = context.new_page()
    page.set_default_timeout(15000)
    watch = harness.Guard(page)
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    page.locator("#front-menu").wait_for(timeout=90000)
    if unlocked:
        page.evaluate(SEED, [unlocked, [list(r) for r in records]])
        watch.check("seed")
        page.close()
        page = context.new_page()
        page.set_default_timeout(15000)
        watch = harness.Guard(page)
        page.goto(harness.diagnose(url), wait_until="domcontentloaded")
        page.locator("#front-menu").wait_for(timeout=90000)
    tap = (lambda el: el.tap()) if touch else (lambda el: el.click())
    return context, page, watch, tap


def open_missions(page, tap):
    tap(page.locator("#front-menu [data-menu=missions]"))
    page.locator("#touch-setup .mission-card").wait_for()


# The identities in the order of the campaign. The player reads the place.
ORDER = [*range(1, 13), 1202, 13, 1301, *range(14, 33)]


def selection(page):
    # "# 3 / 34" on small screens, "Missionen · 3 / 34" on large ones.
    return ORDER[int(re.search(r"(\d+)\s*/", page.locator("#setup-value").inner_text()).group(1)) - 1]


def wait_selection(page, n):
    page.wait_for_function("n => document.querySelector('#setup-value').textContent.replace(/^\\D*/,'').startsWith(n+' /')", arg=ORDER.index(n) + 1)


def fixed(page):
    return page.evaluate("""() => ["#setup-less","#setup-more","#setup-close","#touch-start"].map(s => {
        const r = document.querySelector(s).getBoundingClientRect();
        return [s, Math.round(r.x), Math.round(r.y), Math.round(r.width), Math.round(r.height)];
    })""")


def check_layout(page, label):
    problems = page.locator("#touch-setup").evaluate("""panel => {
        const found = [];
        if (document.documentElement.scrollWidth > innerWidth) found.push("page scrolls sideways");
        const section = panel.querySelector("section");
        const last = section.lastElementChild;
        if (innerWidth >= 1000 && last && section.getBoundingClientRect().bottom - last.getBoundingClientRect().bottom > 18)
            found.push("unused space under mission content");
        if (innerWidth >= 1024 && innerHeight >= 768 && section.scrollHeight > section.clientHeight + 1)
            found.push("unnecessary desktop scrollbar");
        if (section.scrollWidth > section.clientWidth + 1) found.push("list scrolls sideways");
        for (const el of panel.querySelectorAll("button")) {
            if (!el.getClientRects().length) continue;
            const r = el.getBoundingClientRect();
            if (r.height < 44 || r.width < 44) found.push(`${el.getAttribute("aria-label") || el.textContent} ${Math.round(r.width)}x${Math.round(r.height)}`);
        }
        return found;
    }""")
    assert not problems, (label, problems)


def shot(page, name, view, case):
    page.screenshot(path=str(out / f"{name}-{LANG}-{view}-{case}.png"))


def case_new_player(browser, name, view):
    context, page, watch, tap = start(browser, view)
    try:
        q = page.locator
        open_missions(page, tap)
        assert selection(page) == 1
        card = q("#touch-setup .mission-card")
        info = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','MissionInfo',1)")
        assert card.locator("strong").inner_text() == info["subtitle"]
        story, about = card.locator(".mission-story"), q("#touch-setup article .info-dot")
        briefing = q("#touch-setup .mission-briefing:not(.mission-rule)")
        assert briefing.is_visible() and story.get_attribute("aria-expanded") == "false"
        assert info["briefing"].startswith(briefing.inner_text()) and briefing.inner_text()
        assert story.locator(".story-more").is_visible() and card.locator(".mission-rule").is_hidden()
        shot(page, name, view, "preview")
        tap(story.locator(".story-more b"))
        assert story.get_attribute("aria-expanded") == "true"
        tap(story)
        assert card.locator(".mission-rule").is_hidden()
        tap(story)
        assert briefing.inner_text() == info["briefing"]
        assert q("#touch-setup .mission-rule").inner_text() == info["goals"]["rule"]
        assert about.count() == 1 and q("#touch-setup article small").is_hidden()
        tap(about)
        goals = card.locator(".mission-goals")
        assert goals.locator("li span").all_inner_texts() == [g["label"] for g in info["goals"]["items"]]
        assert goals.locator("li b").all_inner_texts() == [str(g["target"]) for g in info["goals"]["items"]]
        assert not q("#touch-setup .mission-record").count()
        rows = q("#touch-setup article")
        assert rows.count() == 2
        assert rows.nth(1).locator("small").inner_text() == info["opponents"][0]["description"]
        title = rows.nth(1).locator("strong")
        assert title.inner_text().strip() == info["opponents"][0]["name"]
        assert title.locator(".player-mark[role=img]").count() == 1
        check_layout(page, "card")
        shot(page, name, view, "new-card")
        positions = fixed(page)

        toggle = q("#touch-setup .mission-list-toggle")
        tap(toggle)
        tiles = q("#touch-setup .mission-list button")
        tiles.first.wait_for()
        assert info["missions"] == 32 and tiles.count() == 34
        assert tiles.evaluate_all("list => list.map(b => +b.dataset.mission)") == ORDER
        assert tiles.evaluate_all("list => list.map(b => parseInt(b.textContent))") == [*range(1, 35)]
        assert toggle.get_attribute("aria-expanded") == "true"
        assert goals.count() == 0
        locked = tiles.evaluate_all("list => list.map(b => b.classList.contains('locked'))")
        assert locked == [False] * 5 + [True] * 29, locked
        assert q("#touch-setup .mission-list [aria-current=true]").inner_text().startswith("1")
        check_layout(page, "list")
        if view != "desktop":
            assert fixed(page) == positions, "list mode moved the fixed controls"
        shot(page, name, view, "new-list")

        # Second tap: an open mission.
        tap(tiles.nth(2))
        wait_selection(page, 3)
        q("#touch-setup .mission-goals").wait_for()
        assert q("#touch-start").is_enabled()
        # A locked one can be shown; it cannot be started.
        tap(q("#touch-setup .mission-list-toggle"))
        tap(q("#touch-setup .mission-list button").nth(11))
        wait_selection(page, 12)
        assert q("#touch-start").is_disabled()
        assert q("#touch-setup article").count() == 3
        check_layout(page, "locked")
        if view != "desktop":
            assert fixed(page) == positions, ("a locked mission moved the fixed controls", positions, fixed(page))
        shot(page, name, view, "locked")
        assert not page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','ChooseMenu','start')")

        # A long list should show the selected tile and the way back together.
        tap(toggle)
        tap(tiles.last)
        wait_selection(page, 32)
        tap(toggle)
        for item in (toggle, tiles.last):
            assert item.evaluate("""e=>{
                const s=e.closest("section").getBoundingClientRect(), r=e.getBoundingClientRect();
                return r.top >= s.top-1 && r.bottom <= s.bottom+1;
            }""")
        tap(tiles.nth(11))
        wait_selection(page, 12)
        assert q("#touch-setup section").evaluate("s=>s.scrollTop===0")

        # The choice stays within the page; close leads to the main menu.
        tap(q("#setup-close"))
        q("#front-menu").wait_for()
        open_missions(page, tap)
        assert selection(page) == 12
        if view == "desktop":
            for n in range(11, 0, -1):
                tap(q("#setup-less"))
                wait_selection(page, n)
                check_layout(page, f"mission {n}")
            for n in ORDER[1:]:
                tap(q("#setup-more"))
                wait_selection(page, n)
                check_layout(page, f"mission {n}")
                icons = q(".mission-goals li canvas")
                assert icons.count() == q(".mission-goals li").count() > 0
                if n > 1000:
                    assert icons.count() == {1202: 1, 1301: 3}[n]
                elif n == 32:
                    assert icons.count() == 2 and not q(".mission-goals li.landmark").count()
                elif n >= 5:
                    assert q(".mission-goals li.landmark canvas").count() == (5 if n == 31 else 1)
            shot(page, name, view, "last-mission")
            page.keyboard.press("Escape")
            q("#front-menu").wait_for()
        watch.check(f"{name} {view} new player")
        print(name, view, "new player passed", flush=True)
    finally:
        context.close()


def case_stone_ring(browser, name, view):
    # Campaign completed on an older device. Launch the new finale directly.
    context, page, watch, tap = start(browser, view, 31, [(31, {"won": True, "best": 9600})])
    try:
        q = page.locator
        open_missions(page, tap)
        wait_selection(page, 32)
        info, trait = page.evaluate("""() => {
            const call = (method, ...args) => DotNet.invokeMethod('Wimpeltal.Web', method, ...args);
            return [call('MissionInfo',32),call('SetupCharacters').find(t => t.value === 20)];
        }""")
        assert q("#touch-setup .mission-card strong").inner_text() == info["subtitle"]
        assert len(info["opponents"]) == 1 and info["opponents"][0]["description"] == trait["description"]
        tap(q("#touch-setup .mission-story"))
        assert q("#touch-setup .mission-story .mission-briefing").inner_text() == info["briefing"]
        assert q("#touch-setup .mission-rule").inner_text() == info["goals"]["rule"]
        assert q("#touch-setup .mission-goals li").count() == 2
        assert q("#touch-setup .mission-goals li.landmark").count() == 0
        shot(page, name, view, "stone-ring")
        tap(q("#touch-start"))
        page.locator("#production-guide").wait_for(timeout=60000)  # the world is still being made
        tap(q("#production-guide header button"))
        q("#game-hud").wait_for(timeout=90000)
        data = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')")
        assert data["mission"] == 32 and data["subtitle"] == info["subtitle"]
        assert data["rivals"][0]["description"] == trait["description"]
        assert [item["key"] for item in data["goals"]["items"]] == ["Castles", "Strongholds"]
        watch.check(f"{name} {view} stone ring")
        shot(page, name, view, "stone-ring-start")
        print(name, view, "stone ring passed", flush=True)
    finally:
        context.close()


def case_first_voyage(browser, name, view):
    # A campaign from before the mission that is already past its place: it is simply open.
    won = {"won": True, "best": 4000, "pennants": 1}
    context, page, watch, tap = start(browser, view, 16, [(n, won) for n in (*range(1, 16), 1202)])
    try:
        q = page.locator
        open_missions(page, tap)
        tap(q("#touch-setup .mission-list-toggle"))
        tiles = q("#touch-setup .mission-list button")
        tiles.first.wait_for()
        state = dict(zip(ORDER, tiles.evaluate_all("list => list.map(b => [b.classList.contains('locked'), !!b.children.length])")))
        assert not state[1301][0] and not state[16][0] and state[17][0], state
        shot(page, name, view, "voyage-list")
        tap(q('#touch-setup [data-mission="1301"]'))
        wait_selection(page, 1301)
        assert not q("#touch-setup .mission-record").count(), "the record of another mission"
        assert q("#touch-setup .mission-goals li canvas").count() == 3
        assert q("#touch-setup article").count() == 2
        shot(page, name, view, "voyage-card")
        tap(q("#touch-start"))
        q("#production-guide").wait_for(timeout=60000)
        assert q("#production-guide [data-chain=Harbour]").count() == 1, "the first voyage needs the ships in its guide"
        tap(q("#production-guide footer > button"))
        q("#game-hud").wait_for(timeout=90000)
        data = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')")
        assert data["mission"] == 1301
        assert [(g["key"], g["target"]) for g in data["goals"]["items"]] == [("ShipLaunched", 1), ("HarbourFounded", 1), ("StoneShipped", 12)]
        page.wait_for_timeout(9000)
        shot(page, name, view, "voyage-start")
        watch.check(f"{name} {view} first voyage")
        print(name, view, "first voyage passed", flush=True)
    finally:
        context.close()


def case_last_played(browser, name, view):
    context, page, watch, tap = start(browser, view)
    try:
        open_missions(page, tap)
        tap(page.locator("#touch-setup .mission-list-toggle"))
        tap(page.locator("#touch-setup .mission-list button").nth(3))
        wait_selection(page, 4)
        tap(page.locator("#touch-start"))
        page.locator("#production-guide").wait_for(timeout=60000)  # the world is still being made
        tap(page.locator("#production-guide header button"))
        page.locator("#game-hud").wait_for(timeout=60000)
        watch.check("mission start")
        # Open a fresh tab on the same device. Looking at a different
        # mission without playing it must not replace the active mission.
        for n in range(2):
            page = context.new_page()
            page.goto(harness.diagnose(url), wait_until="domcontentloaded")
            page.locator("#front-menu").wait_for(timeout=90000)
            open_missions(page, tap)
            assert selection(page) == 4, selection(page)
            if not n:
                tap(page.locator("#setup-less"))
                wait_selection(page, 3)
                tap(page.locator("#setup-close"))
                page.close()
        print(name, view, "last played passed", flush=True)
    finally:
        context.close()


def case_progress(browser, name, view):
    records = [(n, {"won": True, "best": 3600 + 60 * n, "pennants": n % 4}) for n in range(1, 12)]
    context, page, watch, tap = start(browser, view, 12, records)
    try:
        q = page.locator
        open_missions(page, tap)
        assert selection(page) == 12
        assert not q("#touch-setup .mission-record").count()
        tap(q("#touch-setup .mission-list-toggle"))
        tiles = q("#touch-setup .mission-list button")
        tiles.first.wait_for()
        assert tiles.nth(10).locator(".result-pennants i.won").count() == 11 % 4
        assert tiles.nth(12).get_attribute("class") == "locked"
        assert not tiles.nth(11).locator(".result-pennants").count()
        shot(page, name, view, "progress-list")
        tap(tiles.nth(10))
        wait_selection(page, 11)
        line = q("#touch-setup .mission-record")
        line.wait_for()
        assert line.locator(".result-pennants i.won").count() == 3
        assert "1:11:00" in line.inner_text()
        check_layout(page, "record")
        shot(page, name, view, "progress-record")
        watch.check(f"{name} {view} progress")
        # A new page is a page start: back to the newest open mission. (A reload of a
        # running game counts as an interruption for the crash diagnostics.)
        page.close()
        page = context.new_page()
        page.set_default_timeout(15000)
        watch = harness.Guard(page)
        page.goto(harness.diagnose(url), wait_until="domcontentloaded")
        page.locator("#front-menu").wait_for(timeout=90000)
        open_missions(page, tap)
        assert selection(page) == 12
        watch.check(f"{name} {view} progress, new page")
        print(name, view, "progress passed", flush=True)
    finally:
        context.close()


def case_opens_at(browser, name, view, unlocked, won, expected, label, last=None):
    records = [(n, {"won": True, "best": 4000, "pennants": 1}) for n in won]
    context, page, watch, tap = start(browser, view, unlocked, records)
    try:
        if last is not None:
            page.evaluate('''n => localStorage.setItem('wimpeltal.settings.lastMission',
                JSON.stringify({value:n, rev:1, dirty:false}))''', last)
        open_missions(page, tap)
        assert selection(page) == expected, (label, selection(page))
        watch.check(f"{name} {view} {label}")
        print(name, view, label, "passed", flush=True)
    finally:
        context.close()


def case_old_store(browser, name, view):
    # An older store holds only the frontier, no wins.
    case_opens_at(browser, name, view, 9, (), 9, "older store")
    # A newer device can have a bookmark before its unlocks arrive.
    case_opens_at(browser, name, view, 5, (1,), 2, "locked bookmark", last=25)
    case_opens_at(browser, name, view, 5, (1,), 2, "invalid bookmark", last=-4)
    # Only free mission 5 won: mission 6 is the newest open one.
    case_opens_at(browser, name, view, 6, (5,), 6, "frontier after a free mission")
    case_opens_at(browser, name, view, 5, (3,), 4, "older profile with out-of-order win")
    # Free missions 1 and 2 won: the first free one not won yet.
    case_opens_at(browser, name, view, 5, (1, 2), 3, "first free mission not won")


names = harness.browsers(sys.argv[3:])
with harness.package_url(url) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            for view in chosen:
                case_first_voyage(browser, name, view)
                case_new_player(browser, name, view)
                case_stone_ring(browser, name, view)
                case_last_played(browser, name, view)
                case_progress(browser, name, view)
                case_old_store(browser, name, view)
print("mission selection passed", flush=True)
