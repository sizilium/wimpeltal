"""End of a game in the browser (2.3.77, package M2): every result button once.

    py -X utf8 result_flow.py <url|package folder> <fixture folder> <screenshot folder> [chrome|firefox ...]

The fixture folder holds the saves the C# tests export with WIMPELTAL_END_DIR:
  Victory.save, Defeat.save   free game, two realms   (MilitaryPatrolTests)
  Reminder.save               optional: mission at 89:59 (MissionGoalTests)
  Watch.save                  three realms, the human castle is gone (EndOfGameFixtureTests)
  m5/Victory.save             the same victory as mission 5 (WIMPELTAL_END_MISSION=5)
  m31/Victory.save            optional former finale (WIMPELTAL_END_MISSION=31)
  m32/Victory.save            final victory (WIMPELTAL_RING_END=<fixture folder>/m32 in StoneRingTests)
  Hint.save                   optional: a game with two open beginner mistakes whose
                              hints were sent but not read (BeginnerHintsTests); since
                              2.3.77 hint letters are not stored in a save

WIMPELTAL_TEST_LANGUAGE (default de) picks the language; German keeps the
exact text checks, the others check layout, sizes and the button set.
WIMPELTAL_RESULT_VIEWS limits the screen sizes (phone,landscape,desktop).
Each case runs in its own browser context, so IndexedDB starts empty.
"""
import base64
import os
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

if len(sys.argv) < 4:
    harness.fail_usage("result_flow.py <url|package folder> <fixture folder> <screenshot folder> [chrome|firefox ...]")
url, fixtures, folder = sys.argv[1:4]
fixtures = Path(fixtures)
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
LANG = os.environ.get("WIMPELTAL_TEST_LANGUAGE", "de")
LOCALES = {"de": "de-CH", "en": "en-GB", "it": "it-IT", "fr": "fr-FR", "es": "es-ES", "nl": "nl-NL"}
GERMAN = LANG == "de"
VIEWS = {"phone": (390, 844), "landscape": (844, 390), "desktop": (1280, 800)}
chosen = os.environ.get("WIMPELTAL_RESULT_VIEWS", "phone,landscape,desktop").split(",")

ENGINE = "Wimpeltal.Web"
# Start of the letters HintNoRoad and HintUnreachableMilitary (Strings*.resx).
HINTS = {
    "de": ("keinen Weg zur Burg", "Ritter erreichen ein Militärgebäude nicht"),
    "en": ("has no road to your castle", "Knights cannot reach a military building"),
    "fr": ("aucun chemin vers le château", "Un poste militaire est isolé"),
    "it": ("non ha strade verso il castello", "Un edificio militare è isolato"),
    "es": ("no tiene camino al castillo", "Un edificio militar está aislado"),
    "nl": ("geen weg naar het kasteel", "Een militair gebouw is onbereikbaar"),
}


def open_save(browser, save, view, campaign=None, stall=False, message_level=None, script=None):
    width, height = VIEWS[view]
    touch = view != "desktop"
    context = browser.new_context(has_touch=touch, viewport={"width": width, "height": height},
                                  device_scale_factor=2 if touch else 1, locale=LOCALES[LANG])
    page = context.new_page()
    page.set_default_timeout(15000)
    if script: page.add_init_script(script)
    watch = harness.Guard(page)
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    page.locator("#front-menu").wait_for(timeout=90000)
    page.evaluate("""([encoded, campaign]) => new Promise((resolve, reject) => {
        const request = indexedDB.open("wimpeltal", 1);
        request.onsuccess = () => {
            const tx = request.result.transaction("saves", "readwrite");
            tx.objectStore("saves").put(Uint8Array.from(atob(encoded), c => c.charCodeAt(0)), "Arena.save");
            tx.onerror = reject;
            tx.oncomplete = () => {
                if (!campaign) return resolve();
                const open = indexedDB.open("wimpeltal.campaign");
                open.onupgradeneeded = () => open.result.createObjectStore("progress");
                open.onsuccess = () => {
                    const t = open.result.transaction("progress", "readwrite");
                    t.objectStore("progress").put(campaign, "unlocked");
                    t.oncomplete = () => { open.result.close(); resolve(); };
                    t.onerror = reject;
                };
            };
        };
    })""", [base64.b64encode(save.read_bytes()).decode(), campaign])
    harness.reload(page)
    q = page.locator
    q("#front-menu").wait_for(timeout=90000)
    tap = (lambda el: el.tap()) if touch else (lambda el: el.click())
    if message_level is not None:
        tap(q("#front-menu [data-menu=options]"))
        q("#game-messages").select_option(str(message_level))
        tap(q(".game-options:visible header button").last)
    if stall:
        # The campaign database never answers (seen in older Safari versions: open neither
        # succeeds nor fails). The request object exists, its events never come.
        page.evaluate("""() => {
            const open = IDBFactory.prototype.open;
            IDBFactory.prototype.open = function (name, ...rest) {
                return name === "wimpeltal.campaign" ? {} : open.call(this, name, ...rest);
            };
        }""")
    tap(q("#front-menu [data-menu=load]"))
    # On a cold run the save list can appear while the game is still loading.
    slot = q('[data-hub=load] button[data-slot="Arena"]')
    (slot.tap if touch else slot.click)(timeout=90000)
    if message_level is not None:
        q("[data-hud=game]").wait_for(timeout=60000)
        return context, page, q("[data-hud=messages]"), watch, tap
    if save.stem == "Victory":
        page.evaluate("""() => {
            const button = key => document.querySelector('[data-hud="'+key+'"]');
            if (button("map")?.getClientRects().length) {
                button("map").click();
                DotNet.invokeMethod("Wimpeltal.Web","VisitMapTile",56,32);
                button("map").click();
            }
        }""")
    result = q("[data-hub=result]:visible")
    result.or_(q("#startup-error:visible")).wait_for(timeout=45000)
    assert result.is_visible(), watch.problems()
    if not stall:
        page.wait_for_function("document.querySelector('[data-hub=result]').getAttribute('aria-busy') !== 'true'")
    return context, page, result, watch, tap


def check_layout(page, result, label, way_out=True):
    """No sideways scrolling, every control at least 44 px, the way out reachable."""
    problems = result.evaluate("""dialog => {
        const found = [];
        if (dialog.scrollWidth > dialog.clientWidth + 1) found.push("dialog scrolls sideways");
        if (document.documentElement.scrollWidth > innerWidth) found.push("page scrolls sideways");
        for (const el of dialog.querySelectorAll("button, summary")) {
            if (!el.getClientRects().length) continue;
            const r = el.getBoundingClientRect();
            if (r.height < 44 || r.width < 44) found.push(`${el.textContent.trim()} ${Math.round(r.width)}x${Math.round(r.height)}`);
        }
        const h2 = dialog.querySelectorAll("h2");
        if (h2.length !== 1) found.push(h2.length + " headings");
        return found;
    }""")
    assert not problems, (label, problems)
    if not way_out:
        return
    quit_button = result.locator("[data-action=QuitConfirm]")
    quit_button.scroll_into_view_if_needed()
    assert quit_button.is_visible(), label


def choices(result):
    return result.locator("footer button:visible").evaluate_all("list => list.map(b => b.dataset.action || b.textContent)")


def check_fold_visible(fold):
    """Wait for the game's own scroll, including the sticky choices in landscape."""
    fold.page.wait_for_function("""fold => {
        const panel = fold.closest(".game-menu");
        const top = panel.getBoundingClientRect().top + panel.clientTop;
        const footer = panel.querySelector(":scope > footer");
        const bottom = Math.min(top + panel.clientHeight, footer?.getBoundingClientRect().top ?? Infinity);
        const rect = fold.getBoundingClientRect();
        const padding = parseFloat(getComputedStyle(panel).paddingTop);
        return rect.top >= top - 1 && (rect.bottom <= bottom + 1 || rect.top <= top + padding + 1);
    }""", arg=fold.element_handle(), timeout=4000)


def check_chronicle(result, tap, kinds):
    """The chronicle fold lists the events seen since loading, newest first."""
    facts = result.locator(".result-facts tbody th").evaluate_all(
        "rows => rows.map(r => r.querySelectorAll('.player-mark[role=img]').length)")
    assert facts and all(m == 1 for m in facts), facts
    fold = result.locator(".result-fold").nth(1)
    tap(fold.locator("summary"))
    fold.locator(".chronicle li").first.wait_for()
    check_fold_visible(fold)
    found = fold.locator(".chronicle li").evaluate_all("list => list.map(li => li.dataset.kind)")
    for kind in kinds:
        assert kind in found, (kinds, found)
    marks = fold.locator(".chronicle li[style*='--team']").evaluate_all(
        "rows => rows.map(r => r.querySelectorAll('.player-mark[role=img]').length)")
    assert marks and all(m == 1 for m in marks), marks
    texts = fold.locator(".chronicle li span").all_inner_texts()
    assert all(t.strip() for t in texts), texts
    assert not fold.locator(".chronicle-go").count(), "No jumps from the result page."
    if GERMAN:
        assert any("ist ausgeschieden" in t or "Ihre Burg ist gefallen" in t for t in texts), texts


def case_hint(browser, name, view):
    """Hints are not stored in a save (2.3.77, I1): after loading, the open
    mistakes are hinted again, one by one, the first one PersistSeconds (240
    game seconds) after loading, the next GapSeconds (300) later."""
    width, height = VIEWS[view]
    touch = view != "desktop"
    context = browser.new_context(has_touch=touch, viewport={"width": width, "height": height},
                                  device_scale_factor=2 if touch else 1, locale=LOCALES[LANG])
    page = context.new_page()
    page.set_default_timeout(15000)
    if script: page.add_init_script(script)
    watch = harness.Guard(page)
    q = page.locator
    tap = (lambda el: el.tap()) if touch else (lambda el: el.click())
    try:
        page.goto(harness.diagnose(url), wait_until="domcontentloaded")
        q("#front-menu").wait_for(timeout=90000)
        page.evaluate("""encoded => new Promise((resolve, reject) => {
            const request = indexedDB.open("wimpeltal", 1);
            request.onsuccess = () => {
                const tx = request.result.transaction("saves", "readwrite");
                tx.objectStore("saves").put(Uint8Array.from(atob(encoded), c => c.charCodeAt(0)), "Arena.save");
                tx.oncomplete = resolve;
                tx.onerror = reject;
            };
        })""", base64.b64encode((fixtures / "Hint.save").read_bytes()).decode())
        harness.reload(page)
        q("#front-menu").wait_for(timeout=90000)
        tap(q("#front-menu [data-menu=load]"))
        tap(q('[data-hub=load] button[data-slot="Arena"]'))
        mail = q("#mail-dock [data-hud=messages]")
        letter = q("#letter")
        q('[data-hud="game"]').wait_for()
        page.wait_for_timeout(1500)
        # Read what the save brings, before the game moves on: no hint letter.
        loaded = []
        for _ in range(10):
            if not page.evaluate("""() => {
                const b = document.querySelector('#mail-dock [data-hud=messages]');
                return !!(b && !b.hidden && !b.disabled && b.getClientRects().length);
            }"""):
                break
            tap(mail)
            q("#letter:visible").wait_for()
            loaded.append(letter.inner_text().replace("\n", " "))
            tap(letter.locator("button"))
            page.wait_for_function("document.querySelector('#letter').hidden")
        assert not any(h in t for t in loaded for h in HINTS[LANG]), ("a hint came out of the save", loaded)
        if q('[data-hud="fast"]').is_visible():
            tap(q('[data-hud="fast"]'))

        def read_until_any(texts, seconds):
            """Open letters as they come until one carries one of texts."""
            seen = []
            for _ in range(20):
                page.wait_for_function("""() => {
                    const b = document.querySelector('#mail-dock [data-hud=messages]');
                    return b && !b.hidden && !b.disabled && b.getClientRects().length;
                }""", timeout=seconds * 1000)
                tap(mail)
                q("#letter:visible").wait_for()
                body = letter.inner_text()
                seen.append(body)
                if any(t in body.replace("\n", " ") for t in texts):
                    return body
                tap(letter.locator("button"))
                page.wait_for_function("document.querySelector('#letter').hidden")
            raise AssertionError((texts, seen))

        # Either open mistake may be hinted first; the other follows a gap later.
        found = {}
        for _ in range(2):
            body = read_until_any(HINTS[LANG], 420)
            key = next(i for i, h in enumerate(HINTS[LANG]) if h in body.replace("\n", " "))
            assert key not in found, ("the same hint twice", found, body)
            found[key] = page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','Chronicle').now")
            shot(page, name, view, "hint-" + str(len(found)))
            tap(letter.locator("button"))
            page.wait_for_function("document.querySelector('#letter').hidden")
        a, b = sorted(found.values())
        assert b - a >= 280, ("hints came together", found)
        watch.check(name + " hint")
    finally:
        context.close()
    print(name, view, LANG, "no hint from the save, both hints again after loading, one by one passed", flush=True)


def game_info(page):
    return page.evaluate("""() => ({
        rivals: DotNet.invokeMethod("Wimpeltal.Web", "RivalProfiles"),
        chronicle: DotNet.invokeMethod("Wimpeltal.Web", "Chronicle"),
        result: DotNet.invokeMethod("Wimpeltal.Web", "ResultInfo")})""")


def shot(page, name, view, case):
    page.screenshot(path=str(out / f"{name}-{LANG}-{view}-{case}.png"))


def text(de, other=None):
    return de if GERMAN else other


def case_watch(browser, name, view):
    context, page, result, watch, tap = open_save(browser, fixtures / "Watch.save", view, script=SOUND_LOG)
    try:
        q = page.locator
        assert result.get_attribute("data-result") == "watch"
        assert not page.evaluate("castleCalls.length"), "A fire already in the save must not sound again."
        if GERMAN:
            assert result.locator("h2").inner_text() == "Niederlage"
            assert "Ihre Burg ist gefallen" in result.inner_text()
        assert not result.locator("[role=status]").count()
        buttons = choices(result)
        assert buttons == ["CloseBox", "QuitConfirm"], buttons
        check_layout(page, result, "watch")
        shot(page, name, view, "watch")
        # The facts and the course stay out of the watch notice; the chronicle folds.
        tap(result.locator("[data-action=CloseBox]"))
        page.wait_for_function("document.querySelector('#game-menus').hidden")
        start = game_info(page)["chronicle"]["now"]
        page.wait_for_function("t => DotNet.invokeMethod('Wimpeltal.Web','Chronicle').now > t + 2", arg=start, timeout=30000)
        shot(page, name, view, "watching")
        # Watching (2.3.77, I1): no map orders any more. Build and the site list
        # are gone from the bar, a tap on the map opens no build menu, and the
        # game still runs, can go fast and its menu still opens.
        assert q("#game-hud").get_attribute("data-watching") == "true"
        assert not q('[data-hud="build"]').is_visible() and not q('[data-hud="sites"]').is_visible()
        assert not q('[data-hud="survey"]').is_visible() and not q('[data-hud="home"]').is_visible()
        box = q("#game").bounding_box()
        tap(q("#game")) if not box else (page.touchscreen.tap if view != "desktop" else page.mouse.click)(
            box["x"] + box["width"] / 2, box["y"] + box["height"] / 2)
        page.wait_for_timeout(600)
        assert page.evaluate("document.querySelector('#game-menus').hidden"), "a menu opened from the map"
        if q('[data-hud="fast"]').is_visible():
            tap(q('[data-hud="fast"]'))
            now = game_info(page)["chronicle"]["now"]
            page.wait_for_function("t => DotNet.invokeMethod('Wimpeltal.Web','Chronicle').now > t + 4", arg=now, timeout=30000)
            tap(q('[data-hud="play"]')) if q('[data-hud="play"]').is_visible() else None
        # The game menu no longer duplicates the statistics routes.
        tap(q('[data-hud="game"]'))
        game = q("[data-hub=game]:visible")
        game.wait_for()
        assert game.locator("[data-endgame], [data-action=ShowPlayerStatistics]").count() == 0
        shot(page, name, view, "game-menu")
        tap(game.locator(".hub-close"))
        tap(q("[data-hud=stats]"))
        stats = q("[data-hub=statistics]:visible")
        stats.wait_for()
        tiles = stats.locator("[data-action=ShowPlayerStatistics], [data-endgame=chronicle]")
        assert tiles.count() == 2
        for tile in tiles.all():
            box = tile.bounding_box()
            assert box["height"] >= 44 and box["width"] >= 44, box
        # The same label rule as mobile_smoke.check_labels, now with eight tiles.
        wrapped = page.evaluate("""() => [...document.querySelectorAll('.hub-cards button span')].filter(el => {
            if (!el.clientWidth) return false;
            const range = document.createRange();
            range.selectNodeContents(el);
            return range.getClientRects().length > 1 || el.scrollWidth > el.clientWidth + 1;
        }).map(el => el.textContent)""")
        assert not wrapped, (view, wrapped)
        overflow = page.evaluate("""() => [...document.querySelectorAll('.game-menu:not([hidden]), .hub-cards')]
            .filter(n => n.clientWidth > 0 && n.scrollWidth > n.clientWidth + 3).map(n => n.className)""")
        assert not overflow, (view, overflow)
        shot(page, name, view, "statistics")
        tap(stats.locator("[data-action=ShowPlayerStatistics]"))
        panel = q("[data-hub=report]:visible")
        teams = panel.locator(".report-teams button")
        teams.first.wait_for()
        assert teams.count() == 3 and panel.locator(".realm-tabs").is_hidden()
        info = game_info(page)["rivals"]
        assert len(info["rivals"]) == 2 and all(not r["eliminated"] for r in info["rivals"]), info
        keys = set(info["rivals"][0])
        assert keys == {"name", "portrait", "color", "slot", "description", "human", "skill", "supplies",
                        "ally", "eliminated", "winner", "goals", "land", "buildings", "military"}, keys
        # Same readout as the setup and the mission card (touch-setup.js): skill is the
        # engine value times 2.5, supplies the engine value plus 10.
        for rival in info["rivals"]:
            team = teams.nth(rival["slot"])
            tap(team)
            profile = panel.locator(".realm-profile:visible")
            profile.wait_for()
            assert profile.locator("h3").inner_text().strip() == rival["name"]
            facts = profile.locator(".realm-facts .realm-meter b").all_inner_texts()
            assert len(facts) == (3 if rival["human"] else 5), (rival, facts)
            assert all(value.endswith("%") for value in facts[:3]), facts
            if not rival["human"]:
                assert facts[3:] == [str(int(rival["skill"] * 2.5 + 0.5)), str(10 + rival["supplies"])], (rival, facts)
                supplies = profile.locator(".realm-facts [role=meter]").last
                assert supplies.evaluate("""m => ['min','max','now'].map(k => +m.getAttribute('aria-value'+k))
                    .concat(parseFloat(m.querySelector('i').style.width))""") == [
                    10, 50, 10 + rival["supplies"], 2.5 * rival["supplies"]]
            check_layout(page, panel, "rivals", False)
            shot(page, name, view, f"rival-{rival['slot']}")
            tap(panel.locator(".menu-back"))
            team.wait_for()
        tap(panel.locator(".menu-back"))
        tap(stats.locator("[data-endgame=chronicle]"))
        panel = q("[data-hub=chronicle]:visible")
        panel.wait_for()
        assert panel.locator(".chronicle-note").count() == 0
        assert panel.locator(".chronicle").is_visible()
        # Player marks (item 9, 2.3.77 I1): every line of a realm carries its mark.
        marks = panel.locator(".chronicle li[style*='--team']").evaluate_all(
            "rows => rows.map(r => r.querySelectorAll('.player-mark[role=img]').length)")
        assert all(m == 1 for m in marks), marks
        check_layout(page, panel, "chronicle", False)
        shot(page, name, view, "chronicle")
        tap(panel.locator(".hub-close"))
        page.wait_for_function("document.querySelector('#game-menus').hidden")
        watch.check(name + " watch")
    finally:
        context.close()
    print(name, view, LANG, "defeat, keep watching, rivals and chronicle passed", flush=True)


def case_reminder(browser, name, view, level):
    context, page, mail, watch, tap = open_save(browser, fixtures / "Reminder.save", view, message_level=level)
    try:
        if level:
            mail.wait_for(timeout=20000)
            if view == "desktop":
                assert mail.get_attribute("aria-keyshortcuts") == "Tab"
                canvas = page.locator("#game")
                canvas.focus()
                count = mail.get_attribute("data-count")
                page.keyboard.down("Tab")
                page.keyboard.down("Tab")
                page.locator("[data-hud=fast][aria-pressed=true]").wait_for()
                page.keyboard.up("Tab")
                page.locator("[data-hud=play][aria-pressed=true]").wait_for()
                assert page.locator("#letter").is_hidden() and mail.get_attribute("data-count") == count
                page.keyboard.press("Tab")
            else:
                tap(mail)
            letter = page.locator("#letter.mission-reminder")
            letter.wait_for(timeout=5000)
            assert "0/26" in letter.inner_text()
            assert letter.evaluate("el => el.scrollWidth <= el.clientWidth + 1")
            if view == "desktop":
                page.keyboard.press("Tab")
                letter.wait_for(state="hidden")
        else:
            page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','Chronicle').now >= 5402", timeout=25000)
            assert not mail.is_visible() and mail.get_attribute("data-count") == "0"
        watch.check(name + " mission reminder")
    finally:
        context.close()


def case_replay(browser, name, view):
    context, page, result, watch, tap = open_save(browser, fixtures / "Victory.save", view)
    try:
        if not page.evaluate("matchMedia('(prefers-reduced-motion: reduce)').matches"):
            page.locator(".victory-sky").wait_for(timeout=4000)
        assert result.locator(".result-fold").count() == 2
        fold = result.locator(".result-fold").nth(1)
        tap(fold.locator("summary"))
        slider = result.locator(".realm-replay input")
        slider.wait_for()
        check_fold_visible(fold)
        # Opening the chronicle plays it. Reduced motion keeps the last picture.
        if not page.evaluate("matchMedia('(prefers-reduced-motion: reduce)').matches"):
            page.wait_for_function("() => { const r = document.querySelector('.realm-replay input'); return +r.value < +r.max; }", timeout=4000)
        event = fold.locator(".chronicle-event").last
        tap(event)
        assert event.get_attribute("aria-current") == "true"
        assert fold.locator(".realm-replay output").inner_text() == event.locator("time").inner_text()
        shot(page, name, view, "combined-chronicle")
        assert int(slider.get_attribute("max")) > 0
        for end in ("min", "max"):
            slider.evaluate("(e, key) => { e.value=e[key]; e.dispatchEvent(new Event('input')) }", end)
            assert slider.input_value() == slider.get_attribute(end)
        assert result.locator(".realm-replay canvas").bounding_box()["width"] >= 100
        check_layout(page, result, "replay")
        watch.check(name + " replay")
    finally:
        context.close()


SOUND_LOG = """window.shows = []; window.castleCalls = []; const start = AudioBufferSourceNode.prototype.start;
AudioBufferSourceNode.prototype.start = function (...a) {
    // Only the two new signals play a 2 s / 32 kHz sample at its native pitch.
    if (this.buffer?.length === 64000 && this.buffer.sampleRate === 32000 && this.playbackRate.value === 1) {
        const wave = this.buffer.getChannelData(0);
        let crossings = 0;
        for (let i = 1; i < wave.length; i++) if (wave[i-1] < 0 && wave[i] >= 0) crossings++;
        const call = {time:performance.now(), kind:crossings < 550 ? "drums" : "brass"};
        castleCalls.push(call);
        const begin = this.context.currentTime;
        this.addEventListener("ended", () => call.duration = this.context.currentTime - begin);
    }
    if (this.buffer?.duration > 5 && this.buffer.duration < 10)
        shows.push([performance.now(), Math.round(this.buffer.duration * 10) / 10, a[1] ?? 0]);
    return start.apply(this, a); };"""


def case_sound(browser, name, view):
    """First the short castle signal, then the victory page with its fanfare and shells."""
    context, page, result, watch, tap = open_save(browser, fixtures / "Victory.save", view, script=SOUND_LOG)
    try:
        page.wait_for_timeout(11000)
        shows = page.evaluate("shows")
        fanfares = [s for s in shows if s[1] < 7]
        shells = [s for s in shows if s[1] > 9]
        assert len(fanfares) == 1, shows
        calls = page.evaluate("castleCalls")
        assert len(calls) == 1 and calls[0]["kind"] == "brass" and calls[0].get("duration", 0) > 1.8, calls
        assert fanfares[0][0] - calls[0]["time"] >= 9500, (calls, fanfares)
        assert len(shells) >= 8 and shells[-1][0] - shells[0][0] > 8000, shows
        assert {round(s[2] / 2.4, 3) for s in shells} <= {0, 1, 2, 3}, shows
        tap(result.locator("button[data-action=QuitConfirm]"))
        result.wait_for(state="hidden")
        page.wait_for_timeout(300)
        page.evaluate("shows.length = 0")
        page.wait_for_timeout(4000)
        assert not page.evaluate("shows.length") and not page.locator(".victory-sky").count()
        watch.check(name + " victory sound")
    finally:
        context.close()
    print(name, view, "sound:", len(fanfares), "fanfare,", len(shells), "shells", flush=True)


def case_defeat(browser, name, view):
    context, page, result, watch, tap = open_save(browser, fixtures / "Defeat.save", view, script=SOUND_LOG)
    try:
        assert result.get_attribute("data-result") == "defeat"
        page.wait_for_function("castleCalls[0]?.duration > 0", timeout=6000)
        calls = page.evaluate("castleCalls")
        assert len(calls) == 1 and calls[0]["kind"] == "drums" and calls[0]["duration"] > 1.8, calls
        assert not page.locator(".victory-sky").count() and result.locator(".result-fold").count() == 2
        if GERMAN:
            assert result.locator("h2").inner_text() == "Niederlage"
            assert "hat gewonnen." in result.locator(".result-lead").inner_text()
        assert not result.locator("[role=status]").count()
        # A loaded free game has no seed to repeat: only the way out.
        assert choices(result) == ["QuitConfirm"], choices(result)
        rows = result.locator(".result-facts tbody tr")
        assert rows.count() == 2
        # The course of all realms, in the realm report's style.
        tap(result.locator(".result-fold summary").first)
        result.locator(".report-chart .report-teams button").first.wait_for()
        check_fold_visible(result.locator(".result-fold").first)
        assert result.locator(".report-chart .report-teams button").count() == 2
        check_chronicle(result, tap, ["lost", "out", "winner"])
        result.locator(".realm-replay canvas").wait_for()
        assert result.locator(".realm-replay canvas").bounding_box()["width"] >= 100
        event = result.locator(".chronicle li button").first
        tap(event)
        assert result.locator(".realm-replay output").inner_text() == event.locator("time").inner_text()
        check_layout(page, result, "defeat")
        shot(page, name, view, "defeat")
        tap(result.locator("[data-action=QuitConfirm]"))
        page.locator("#front-menu").wait_for()
        watch.check(name + " defeat")
    finally:
        context.close()
    print(name, view, LANG, "defeat with facts and course passed", flush=True)


def case_victory(browser, name, view, button):
    context, page, result, watch, tap = open_save(browser, fixtures / "m5" / "Victory.save", view)
    try:
        assert result.get_attribute("data-result") == "victory"
        if GERMAN:
            assert result.locator("h2").inner_text() == "Sieg"
            assert "Mission 6 freigeschaltet" in result.locator("[role=status]").inner_text()
        else:
            assert result.locator("[role=status]").count() == 1
        assert result.locator(".result-pennants i").count() == 3
        buttons = choices(result)
        assert len(buttons) == 4 and buttons[-1] == "QuitConfirm", buttons
        check_layout(page, result, "victory")
        if button == "next":
            shot(page, name, view, "victory")
            check_chronicle(result, tap, ["won", "out", "winner"])
            check_layout(page, result, "victory with chronicle")
            shot(page, name, view, "victory-chronicle")
        labels = {"next": text("Nächste Mission", None), "continue": text("Weiterspielen", None),
                  "again": text("Nochmals", None)}
        if button == "quit":
            tap(result.locator("[data-action=QuitConfirm]"))
            page.locator("#front-menu").wait_for()
            tap(page.locator("#front-menu [data-menu=missions]"))
            page.wait_for_function("document.querySelector('#setup-value').textContent.includes('6 /')")
        else:
            target = result.locator("footer button:visible").nth({"next": 0, "continue": 1, "again": 2}[button]) \
                if not GERMAN else result.locator("footer button", has_text=labels[button])
            tap(target)
            page.wait_for_function("document.querySelector('#game-menus').hidden")
            assert page.locator("#front-menu").is_hidden()
            if button == "continue":
                start = game_info(page)["chronicle"]["now"]
                page.wait_for_function("t => DotNet.invokeMethod('Wimpeltal.Web','Chronicle').now > t + 2",
                                       arg=start, timeout=30000)
                assert game_info(page)["result"] is None
                # The chronicle in Statistics jumps to the captured castle.
                tap(page.locator('[data-hud="stats"]'))
                tap(page.locator("[data-hub=statistics] [data-endgame=chronicle]"))
                panel = page.locator("[data-hub=chronicle]:visible")
                panel.wait_for()
                assert panel.locator(".chronicle li[data-kind=won]").count() == 1
                shot(page, name, view, "chronicle-entries")
                tap(panel.locator(".chronicle li[data-kind=won] .chronicle-go"))
                page.wait_for_function("document.querySelector('#game-menus').hidden")
            else:
                mission = 6 if button == "next" else 5
                page.wait_for_function(
                    "m => DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')?.mission === m", arg=mission, timeout=30000)
                assert game_info(page)["chronicle"]["from"] <= 5
                shot(page, name, view, "after-" + button)
                if button == "next":
                    # Mission 6 has competing objectives. Check the other route
                    # into each opponent profile, including its return destination.
                    tap(page.locator("[data-hud=stats]"))
                    tap(page.locator("[data-hub=statistics] [data-action=ShowPlayerStatistics]"))
                    report = page.locator("[data-hub=report]:visible")
                    race = report.locator(".realm-race")
                    race.wait_for()
                    data = game_info(page)["rivals"]
                    faces = race.locator("button.realm-face")
                    assert faces.count() == len(data["rivals"]) > 0
                    goals = data["goals"]["items"]
                    assert goals[0]["key"].startswith("Monument")
                    assert race.locator(".realm-objective canvas").count() == len(goals)
                    maxima = race.locator("[role=meter]").evaluate_all(
                        "bars => bars.map(b => Number(b.getAttribute('aria-valuemax')))")
                    assert maxima == [goal["target"] for goal in goals for _ in range(faces.count() + 1)]
                    shot(page, name, view, "mission-race")
                    tap(race.locator("summary"))
                    race.locator("details[open] small").wait_for()
                    check_fold_visible(race.locator("details"))
                    for index, rival in enumerate(data["rivals"]):
                        face = faces.nth(index)
                        face.evaluate("b => b.scrollIntoView({block:'center'})")
                        before = report.evaluate("panel => panel.scrollTop")
                        tap(face)
                        profile = report.locator(".realm-profile:visible")
                        profile.wait_for()
                        assert profile.locator("h3").inner_text().strip() == rival["name"]
                        tap(report.locator(".menu-back"))
                        race.wait_for()
                        assert report.locator(".report-chart").is_hidden()
                        assert face.evaluate("b => b === document.activeElement")
                        assert abs(report.evaluate("panel => panel.scrollTop") - before) <= 1
                    tap(report.locator(".hub-close"))
                    page.locator("#game-menus").wait_for(state="hidden")
        watch.check(name + " victory " + button)
    finally:
        context.close()
    print(name, view, LANG, "victory:", button, "passed", flush=True)


def case_stalled_storage(browser, name, view):
    # Web review round 2, item 2: a campaign database that never answers must not lock the
    # result page. After the time limit the note offers "Try again" and every button works.
    context, page, result, watch, tap = open_save(browser, fixtures / "m5" / "Victory.save", view, stall=True)
    try:
        assert result.get_attribute("data-result") == "victory"
        assert result.get_attribute("aria-busy") == "true", "The stub did not stall the campaign database."
        page.wait_for_function(
            "document.querySelector('[data-hub=result]').getAttribute('aria-busy') !== 'true'", timeout=12000)
        assert result.locator("[role=status] button").count() == 1, result.locator("[role=status]").inner_text()
        check_layout(page, result, "victory, progress not saved")
        tap(result.locator("[data-action=QuitConfirm]"))
        page.locator("#front-menu").wait_for()
        watch.check(name + " stalled campaign storage")
    finally:
        context.close()
    print(name, view, LANG, "stalled campaign storage passed", flush=True)


CAMPAIGN_END = {
    "de": "Die letzte Mission ist gewonnen. Wimpeltal dankt Ihnen.",
    "en": "The last mission is won. Wimpeltal thanks you.",
    "it": "L’ultima missione è vinta. Wimpeltal ti ringrazia.",
    "fr": "La dernière mission est gagnée. Wimpeltal vous remercie.",
    "es": "La última misión está ganada. Wimpeltal te da las gracias.",
    "nl": "De laatste missie is gewonnen. Wimpeltal dankt je.",
}


def case_previous_finale(browser, name, view):
    context, page, result, watch, tap = open_save(browser, fixtures / "m31" / "Victory.save", view, campaign=31)
    try:
        assert not result.locator(".result-complete").count()
        assert "32" in result.locator("[role=status]").inner_text()
        tap(result.locator("footer button:visible").first)
        page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')?.mission === 32")
        watch.check(name + " previous finale")
        shot(page, name, view, "after-31")
    finally:
        context.close()
    print(name, view, LANG, "mission 31 opens mission 32", flush=True)


def case_campaign_end(browser, name, view):
    context, page, result, watch, tap = open_save(browser, fixtures / "m32" / "Victory.save", view, campaign=32)
    try:
        complete = result.locator(".result-complete")
        complete.wait_for()
        # Only "unlocked" is seeded: missions before 32 need not have been
        # won (a player from 2.3.76 has no win records), so the page must not
        # claim that all missions are won (R3-Web item 2).
        said = complete.inner_text()
        assert CAMPAIGN_END[LANG] in said and "32" not in said, (LANG, said)
        assert not result.locator("[role=status]").count(), "Mission 32 opens nothing."
        buttons = choices(result)
        assert len(buttons) == 3, buttons  # keep playing, again, main menu
        check_layout(page, result, "campaign end")
        shot(page, name, view, "campaign-complete")
        watch.check(name + " campaign end")
    finally:
        context.close()
    print(name, view, LANG, "campaign complete after mission 32 passed", flush=True)


names = harness.browsers(sys.argv[4:], supported=("chrome", "firefox"))
with harness.package_url(url) as url, sync_playwright() as p:
    for name in names:
        with harness.browser(p, name) as browser:
            for view in chosen:
                if (fixtures / "Hint.save").is_file() and view == chosen[0]:
                    case_hint(browser, name, view)
                case_watch(browser, name, view)
                if (fixtures / "Reminder.save").is_file():
                    case_reminder(browser, name, view, 0 if view == "landscape" else 1)
                case_replay(browser, name, view)
                case_defeat(browser, name, view)
                case_sound(browser, name, view)
                case_victory(browser, name, view, "next")
                if view == chosen[0]:
                    for button in ("continue", "again", "quit"):
                        case_victory(browser, name, view, button)
                    if (fixtures / "m31" / "Victory.save").is_file():
                        case_previous_finale(browser, name, view)
                    case_campaign_end(browser, name, view)
                    case_stalled_storage(browser, name, view)
