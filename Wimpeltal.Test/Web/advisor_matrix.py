"""Exercise every spoken key through the real web scheduler and advisor panel.

Set WIMPELTAL_ADVISOR_TRACE to a fresh log, run the Advisor tests, then run
py -E -X utf8 Wimpeltal.Test/Web/advisor_matrix.py TestResults/advisor-candidates.log TestResults/advisor-matrix en

Uses C# snapshots, mock profile, game API and menu controls. The browser requests
and decodes the real MP3s. Playback completion and elapsed time are simulated.
"""
import csv
from html import escape
import json
import os
from pathlib import Path
import sys
import time

from playwright.sync_api import sync_playwright
import harness


WEB = Path(__file__).resolve().parents[2] / "Wimpeltal.Web" / "wwwroot"
BRIDGES = ("bridgePlan", "bridgeWait", "bridgeOne", "bridgeWork")
STORIES = tuple(f"story{i}" for i in range(1, 6))
SWAPS = ("swapInland", "swapBorder", "swapFront")
MENU = ("military", "guard", "watch", "reserve", "stagger", *SWAPS)

# Only the controls addressed by the advisor. Keep the actual advisor styles,
# captions, portrait, guide arrows and rendering code intact.
HTML = """<!doctype html><meta charset=utf-8>
<link rel=stylesheet href="tutorial.css"><link rel=stylesheet href="advisor.css">
<style>
[hidden] {display:none!important}
body {margin:0; background:#182e27; font:16px sans-serif; color:#fff1d2}
#stage {--top:0px;--left:0px;--right:0px;position:relative; height:100vh;container-type:inline-size}
#game-hud {position:absolute;bottom:40px;left:25px}
#game-hud:has(~ #game-menus:not([hidden])) {display:none}
#game-menus {padding:40px 18px}
#game-menus button,#game-hud button {position:relative;padding:10px;background:#325343;
    border:1px solid #cfa660;border-radius:6px;color:inherit}
.knight-swap {margin:40px 0}
.post-settings label {display:block;padding:18px 4px}
input[type=range] {width:96%;accent-color:#ffc766}
</style>
<main id="stage">
  <div id="game-hud"><button data-hud="military">⚔</button><button data-hud="stats">▤</button></div>
  <div id="game-menus" hidden>
    <div data-hub="knights" class="knights">
      <button data-page="guard">🛡</button>
      <div class="knight-swap"><button data-zone="2">⚔</button>
      <button data-zone="1">⚑</button><button data-zone="0">♜</button></div>
      <div class="garrison"><div class="post-settings">
      <label><input type="range" min="0" max="4" value="3"></label>
      <label><input type="range" min="0" max="4" value="1"></label></div></div>
    </div>
  </div>
</main>"""

SETUP = """async lang => {
    document.documentElement.lang = lang;
    document.documentElement.dir = lang === "ar" ? "rtl" : "ltr";
    const advisor = await import("./advisor.js");
    const decoder = new OfflineAudioContext(1, 1, 48000);
    const audio = {
        decodeAudioData: data => decoder.decodeAudioData(data),
        createBufferSource: () => ({
            connect() {},
            start() {
                let peak = 0, power = 0;
                for (let i=0; i<this.buffer.numberOfChannels; ++i) {
                    for (const x of this.buffer.getChannelData(i)) {
                        peak = Math.max(peak, Math.abs(x));
                        power += x*x;
                    }
                }
                this.levels = [peak, Math.sqrt(power / (this.buffer.length * this.buffer.numberOfChannels))];
                window.clip = this;
            },
            stop() { if (window.clip === this) window.clip = null; }
        })
    };
    const q = sel => document.querySelector(sel);
    const menu = q("#game-menus"), guard = q("[data-page=guard]");
    q("[data-hud=military]").onclick = () => menu.hidden = false;
    guard.onclick = () => guard.setAttribute("aria-pressed","true");
    for (const b of menu.querySelectorAll("[data-zone]")) b.onclick = () => b.disabled = true;
    let session = 0, rows, crossing, done;
    window.completed = next => { done = true; rows = next; };
    window.newScene = ([data, bridge, siege]) => {
        rows = data;
        done = false;
        crossing = bridge;
        window.checked = [];
        menu.hidden = true;
        guard.setAttribute("aria-pressed","false");
        for (const b of menu.querySelectorAll("[data-zone]")) b.disabled = false;
        advisor.advisorState(++session, 1, true, false, siege);
        if (bridge) queueMicrotask(() => advisor.bridgeQuestion());
        return Date.now();
    };
    function invoke(method,...args) {
        switch(method) {
            case "AdvisorListening": break;
            case "ClearAdvice": done = false; break;
            case "AdvisorUnderAttack": return !!window.incoming;
            case "AdvisorSites": return rows.length;
            case "AdvisorHints": return rows;
            case "SiegeAdvice": {
                const [key,p,,,subject] = rows[0].split(",");
                return args[0] === (key==="tribockTip"?1:2) ? [key,p,subject] : null;
            }
            case "MissionReminder": return null;
            case "AdvisorProgress": return done ? 1 : 0;
            case "BridgeAdvice": return crossing;
            case "PointAdvice": case "VisitAdvice":
                checked.push([method,...args]);
                return [crossing ? crossing + ",0,-1,0,-1" : "",...rows].some(row => {
                    const [key,p,,zone,subject,end] = row.split(",");
                    return key === args[0] && +p === args[1] && +zone === args[2]
                        && +subject === args[3] && +end === args[4];
                });
            default: throw Error(method);
        }
    }
    const icon = type => {
        const canvas = document.createElement("canvas");
        canvas.dataset.resource = type;
        return canvas;
    };
    advisor.installAdvisor(q("#stage"),invoke,()=>{},()=>({audio,volumeNode:null}),icon);
}"""


def display(row):
    fields = row.split(",")
    return "expandResource" if fields[0] == "expand" and int(fields[6]) >= 0 else fields[0]


def scenarios(log):
    # Preserve the entire ranked list, even when the requested tip is not first.
    best, roads = {}, {}
    for line in log.read_text(encoding="utf-8-sig").splitlines():
        scene, second, body = line.split("|")
        if not body:
            continue
        rows = [row for row in body.split(";") if row.split(",")[0] not in ("cursorTip", "stockTip", "balanceTip")
                and not (row.startswith("expand,") and row.endswith(",Stonecutter"))]  # caption only
        if len(rows) == 1 and body.startswith("road,"):
            roads.setdefault(body.split(",")[1], rows)
        for index, row in enumerate(rows):
            key = display(row)
            if key == "rotate":
                key = SWAPS[int(row.split(",")[3])]
            if key not in best or (index, len(rows)) < (best[key][0], len(best[key][3])):
                best[key] = (index, scene, int(second), rows)
    assert len(roads) >= 3, "Need three different flags"
    return best, list(roads.values())[:3]


def check(page, url, cases, roads, labels, out, lang):
    guard = harness.Guard(page)
    page.route("**/matrix.html", lambda r: r.fulfill(content_type="text/html", body=HTML))
    page.add_init_script("""localStorage.setItem('wimpeltal.settings.advisor',
        JSON.stringify({value:true, rev:0}))""")
    requests = []
    page.on("request", lambda r: requests.append(r.url.removeprefix(url)) if "/audio/advisor/" in r.url else None)
    page.clock.install(time="2026-01-01T00:00:00Z")
    page.clock.pause_at("2026-01-01T00:01:00Z")
    page.goto(url + "matrix.html")
    page.evaluate(SETUP, lang)
    q = page.locator
    tick = page.clock.fast_forward
    results = {}
    heard = 0

    def begin(rows, bridge="", siege=0):
        # Each example represents a different settlement and a fresh player.
        if results:
            page.evaluate("localStorage.removeItem('wimpeltal.jost.history')")
            page.reload()
            page.evaluate(SETUP, lang)
        if siege == 2:
            page.evaluate("""async () => (await import("./advice-history.js")).rememberOnce("tribockTip")""")
        return page.evaluate("args => newScene(args)", [rows, bridge, siege])

    def record(key, target="#advisor", *, row="", rank="", button=False):
        nonlocal heard
        # The clock is paused. Wait for real network and decoding to finish.
        until = time.monotonic() + 4
        while not page.evaluate("!!window.clip") and time.monotonic() < until:
            page.wait_for_timeout(20)
        expected = f"audio/advisor/{lang}/{key}.mp3"
        assert requests[heard:] == [expected], (scene, key, requests[heard:], page.evaluate("checked"))
        duration = page.evaluate("window.clip?.buffer.duration")
        assert duration and duration > .4, (key, duration)
        peak, rms = page.evaluate("clip.levels")
        assert peak > .001 and rms > .0001, (key, peak, rms)
        heard += 1
        element = q(target)
        assert element.is_visible(), (key, target)
        if not button:
            assert element.locator("span").inner_text() == labels[key], key
            if target == "#advisor":
                assert element.get_attribute("data-key") == key
                assert element.evaluate("a=>a.scrollWidth <= a.clientWidth + 1 && a.scrollHeight <= a.clientHeight + 1")
        if key not in results:
            args = row.split(",")[1:] if row else [""] * 7
            p, priority, zone, subject, end, resource, resource_type = args
            shot = f"{key}.png"
            page.evaluate("() => document.querySelector('#advisor img').decode()")
            # The stage here only represents a menu. Frame the card or the
            # highlighted control, including its arrow, instead of blank map space.
            frame = element.evaluate("""el => {
                const r = el.getBoundingClientRect();
                const label = el.parentElement.querySelector("label.jost-target");
                const y = Math.max(0, (label || el).getBoundingClientRect().top - 35);
                return {x:0, y, width:innerWidth, height:Math.min(innerHeight,r.bottom+15) - y};
            }""")
            page.screenshot(path=out / shot, clip=frame)
            results[key] = dict(key=key, language=lang, scene=scene, gameSeconds=second, rank=rank,
                                shownSeconds=(page.evaluate("Date.now()") - start) / 1000, position=p,
                                priority=priority, zone=zone, subject=subject, end=end, resource=resource,
                                resourceType=resource_type, mp3=expected, decodedSeconds=round(duration, 3),
                                peak=round(peak, 5), rms=round(rms, 5), screenshot=shot, text=labels[key])
        page.evaluate("() => {const c=window.clip; window.clip=null; c.onended()}")

    def visit(row):
        key, p, _, zone, subject, end, _, resource_type = row.split(",")
        if display(row) == "expandResource":
            assert q("#advisor-destination.resource canvas").get_attribute("data-resource") == resource_type
        q("[data-advisor=show]").dispatch_event("click")
        expected = [key, int(p), int(zone), int(subject), int(end)]
        assert page.evaluate("checked.slice(-2)") == [["PointAdvice", *expected], ["VisitAdvice", *expected]], row
        assert q("#advisor.compact").is_visible()

    def guide(row):
        for key, sel in (("military", "[data-hud=military]"), ("guard", "[data-page=guard]")):
            target = sel + ".jost-target"
            record(key, target, row=row, button=True)
            q(target).dispatch_event("click")
            tick(400)
        if display(row) == "garrison":
            for i, key in enumerate(("watch", "reserve")):
                assert q(".post-settings label").nth(i).evaluate("l=>l.classList.contains('jost-target')")
                record(key, ".jost-note", row=row)
                if i == 0:
                    tick(22000)
        else:
            zone = int(row.split(",")[3])
            target = f".knight-swap [data-zone='{zone}'].jost-target"
            record(SWAPS[zone], target, row=row, button=True)
            q(target).dispatch_event("click")
            tick(400)
            record("stagger", ".jost-note", row=row)

    # A new profile sees one introduction. The original issue must still be checked afterwards.
    _, scene, second, rows = cases["lumberjack"]
    start = begin(rows)
    tick(75000)
    tick(6000)
    record("welcome")
    tick(500)
    record("lumberjack", row=rows[0], rank=1)
    visit(rows[0])
    for case, (index, scene, second, rows) in sorted(cases.items()):
        if case == "lumberjack":
            continue
        start = begin(rows)
        urgent = rows[0].startswith("cancel")
        tick(40000 if urgent else 75000)
        assert q("#advisor").is_hidden()
        tick(8000 if urgent else 6000)
        for i, row in enumerate(rows[:index + 1]):
            if i:
                # The last panel expires, its arrow lingers, then the scheduler
                # picks the next eligible problem after the ordinary cooldown.
                for delay in (32000, 14000, 64000, 6000):
                    tick(delay)
            record(display(row), row=row, rank=i + 1)
        visit(row)
        if case in SWAPS or case == "garrison":
            guide(row)

    for key in BRIDGES:
        scene, second = "BridgeAdvice / bank.save", ""
        start = begin([], f"{key},2772")
        tick(34000)
        assert q("#advisor").is_hidden()
        tick(1000)
        row = f"{key},2772,0,-1,0,-1,-1,None"
        record(key, row=row)
        visit(row)

    # The engine and depot have a separate scheduler, outside the ordinary hint list.
    for stage, key in enumerate(("tribockTip", "depotTip"), 1):
        scene, second = key, ""
        row = f"{key},2772,80,-1,15,-1,-1,None"
        start = begin([row], siege=stage)
        tick(75000)
        tick(6000)
        record(key, row=row)
        visit(row)

    # A fifth real tip unlocks the one-time settings reminder. Stories and
    # clicks within a menu tour do not count as settlement advice.
    scene, second = "Fünfter Tipp", ""
    start = begin(cases["lumberjack"][3])
    page.evaluate("""async () => {
        const h = await import("./advice-history.js");
        for (const key of ["farm","road","stonecutter","fisher","story1","guard","military","watch"])
            h.rememberOnce(key);
        if (h.settingsReminderDue()) throw Error("settings reminder too early");
    }""")
    tick(75000)
    tick(6000)
    record("lumberjack")
    page.evaluate("completed([])")
    tick(32000)
    assert q("#advisor").is_hidden()
    tick(500)
    tick(78000)
    record("tipSettings")
    assert q("#advisor-arrow").is_hidden()
    assert page.evaluate("""async () => {
        const h = await import("./advice-history.js");
        return !h.settingsReminderDue() && !h.adviceAvailable("tipSettings");
    }""")
    tick(35000)
    tick(360000)
    q("#advisor[data-key=story2]").wait_for(timeout=4000)
    record("story2")
    page.evaluate("localStorage.removeItem('wimpeltal.jost.story')")

    scene, second = "Ruhephase", ""
    start = begin([])
    for i, key in enumerate(STORIES):
        if i:
            tick(35000)
            tick(865000)
        else:
            tick(360000)
        record(key)

    # A bonus never gets a map pin or competes with an incoming attack.
    scene, second = "Late game", 5400
    start = begin(["cursorTip,4294967295,2,-1,0,-1,-1,None", "stockTip,4294967295,1,-1,0,-1,-1,None",
                   "balanceTip,4294967295,0,-1,0,-1,-1,None"])
    page.evaluate("window.incoming=true")
    tick(75000)
    tick(6000)
    assert q("#advisor").is_hidden() and len(requests) == heard
    page.evaluate("window.incoming=false")
    tick(6000)
    tick(6000)
    record("cursorTip")
    assert q("#advisor-arrow").is_hidden() and page.evaluate("checked.length") == 0
    tick(35000)
    tick(160000)
    tick(6000)
    assert q("#advisor").is_hidden()
    tick(410000)
    tick(6000)
    record("stockTip")
    tick(35000)
    tick(565000)
    tick(6000)
    record("balanceTip")
    assert q("#advisor-arrow").is_hidden() and page.evaluate("checked.length") == 0
    assert page.evaluate("""async () => {
        const h = await import("./advice-history.js");
        return !h.adviceAvailable("cursorTip") && !h.adviceAvailable("stockTip") && !h.adviceAvailable("balanceTip");
    }""")

    # One spoken explanation. Both subsequent gaps in this session must get a
    # smaller portrait, the full accessible name, a working visit and no MP3.
    start = begin(roads[0])
    tick(75000)
    tick(6000)
    record("road")
    for i, rows in enumerate(roads[1:], 1):
        page.evaluate("rows=>completed(rows)", rows)
        for delay in (400, 500, 44100, 6000):
            tick(delay)
        badge = q("#advisor.marker-only")
        badge.wait_for(timeout=2000)
        assert badge.bounding_box()["width"] < 135 and badge.locator("span").is_hidden()
        assert badge.locator("[data-advisor=close]").is_visible()
        assert badge.locator("[data-advisor=show]").get_attribute("aria-label") == labels["road"]
        page.screenshot(path=out / f"silent-road-{i}.png")
        visit(rows[0])
        assert len(requests) == heard and not page.evaluate("!!window.clip")

    # One reminder after the cooldown. The priority has not worsened, so no
    # third reading, however long the player neglects this same problem.
    for key, minutes in (("lumberjack", 10), ("farm", 18)):
        _, scene, second, rows = cases[key]
        assert len(rows) == 1
        start = begin(rows)
        tick(75000)
        tick(6000)
        record(key)
        for delay in (32000, 14000, minutes * 60000 - 98000, 6000):
            tick(delay)
        assert q("#advisor").is_hidden() and len(requests) == heard
        tick(46000)
        tick(6000)
        record(key)
        for delay in (32000, 14000, 1800000, 6000):
            tick(delay)
        assert q("#advisor").is_hidden() and len(requests) == heard
    guard.check("advisor matrix")
    assert set(labels) == results.keys(), set(labels) ^ results.keys()
    assert len(requests) == heard
    print(lang, len(results), "unique lines,", heard, "decoded clips,", len(cases) - 2, "world tips")
    return results


def write_report(results, out):
    with (out / "matrix.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=next(iter(results.values())).keys(), delimiter=";")
        writer.writeheader()
        writer.writerows(results.values())
    cards = []
    for key, item in results.items():
        src = WEB / item["mp3"]
        try:
            audio = Path(os.path.relpath(src, out)).as_posix()
        except ValueError:  # Test output and sources on different drives.
            audio = src.as_uri()
        position = f' · Feld {item["position"]}' if item["position"] else ""
        text = escape(item["text"])
        extra = f'<p dir="auto">{text}</p>' if key in ("military", "guard", *SWAPS) else ""
        cards.append(f'<figure><figcaption>{escape(key)}{position}</figcaption>'
                     f'<img src="{item["screenshot"]}" alt="{text}">{extra}'
                     f'<audio controls preload="none" src="{escape(audio)}"></audio></figure>')
    (out / "index.html").write_text(
        '<!doctype html><html lang="de"><meta charset="utf-8"><title>Jost</title>'
        '<meta name="viewport" content="width=device-width, initial-scale=1">'
        '<style>body{background:#f2eee4;color:#193529;font:16px system-ui;margin:2vw}main{display:grid;'
        'grid-template-columns:repeat(auto-fit,minmax(min(345px,100%),1fr));gap:16px}figure{margin:0;'
        'display:flex;flex-direction:column;background:#182e27;color:#fff1d2;border-radius:12px;overflow:hidden}'
        'img{width:100%}figcaption,figure p{margin:12px 16px 0}figcaption{color:#ffda8b;font-weight:bold}'
        'audio{width:calc(100% - 24px);margin:auto 12px 12px;padding-top:12px}</style>'
        f'<h1>Jost · {len(cards)} Hinweise</h1><p>Aufnahmen im Testfenster mit simulierten Menüs. '
        'Die <a href="matrix.csv">Tabelle</a> enthält die Spielszenen und Ziele.</p>'
        '<main>' + "".join(cards) + '</main></html>', encoding="utf-8")


if __name__ == "__main__":
    log, out = map(Path, sys.argv[1:3])
    lang = sys.argv[3] if len(sys.argv) > 3 else "en"
    cases, roads = scenarios(log)
    labels = json.loads((WEB / f"advisor-{lang}.json").read_text(encoding="utf-8-sig"))
    for control in ("close", "show"):
        del labels[control]
    wanted = (set(cases) - set(SWAPS)) | {"rotate", "welcome", "tipSettings", "cursorTip", "stockTip", "balanceTip", "tribockTip", "depotTip", "tribockGoods", "tribockTrees",
        "seaHarbour", "seaCoast", "seaSite", "seaYard", "seaOrder", "seaWaitBoards", "seaWaitSteel", "seaLaunch", "seaFirst", "seaVoyage", "seaVoyageShip", "seaVoyageStone", "seaBump", "seaBeyond", "seaFull", "seaEmpty", "seaQueue", "seaAlly", "seaStranded", "seaLand", "seaTribock", *MENU, *STORIES, *BRIDGES}
    assert wanted == labels.keys() and set(SWAPS) <= cases.keys(), wanted ^ labels.keys()
    out.mkdir(exist_ok=True, parents=True)
    with harness.serve(WEB) as base, sync_playwright() as pw, harness.browser(pw, "chrome") as browser:
        page = browser.new_page(viewport=dict(width=390, height=440), reduced_motion="reduce")
        try:
            write_report(check(page, base, cases, roads, labels, out, lang), out)
        except Exception:
            page.screenshot(path=out / "failure.png")
            raise
