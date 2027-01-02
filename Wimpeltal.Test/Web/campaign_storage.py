"""Run the actual campaign module with isolated IndexedDB databases."""
from pathlib import Path
import sys
import threading
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root))
from serve_web import Handler, preview

Handler.log_message = lambda *args: None
with preview(root / "Wimpeltal.Web/wwwroot") as server, sync_playwright() as pw:
    threading.Thread(target=server.serve_forever, daemon=True).start()
    for engine in ("chrome", "firefox", "webkit"):
        browser = pw.chromium.launch(channel="chrome") if engine == "chrome" else getattr(pw,engine).launch()
        context = browser.new_context()

        def setup(build):
            page = context.new_page()
            page.goto(f"http://127.0.0.1:{server.server_port}/game-config.json")
            page.evaluate("async id => { window.c = await import('/campaign.js?v='+id) }", build)
            return page

        a, b = setup(1), setup(1)
        for page in (a, b):
            assert page.evaluate("c.restoreCampaign({})") == 5
        assert a.evaluate("c.recordVictory(3,30)") == 5
        assert a.evaluate("c.recordVictory(6,30)") == 5
        assert a.evaluate("Promise.all([c.recordVictory(5,30),c.recordVictory(5,30)])") == [6,6]
        assert a.evaluate("c.recordVictory(6,30)") == 7
        assert b.evaluate("c.recordVictory(5,30)") == 7
        a.close()
        b.close()
        new = setup(2)
        assert new.evaluate("c.restoreCampaign({})") == 7
        assert new.evaluate("c.recordVictory(7,7)") == 7
        context.close()
        context = browser.new_context()
        legacy = setup(3)
        limit = legacy.evaluate(r"""async () => {
            function save(level, winner=0, type=0) {
                return new TextEncoder().encode("[game 0]\n  game_type = "+type+"\n  mission_level = "+level+
                    "\n  winning_player = "+winner+"\n  winner_by_castles = 1\n[save_end 0]\n  complete = 1\n");
            }
            return c.restoreCampaign({"old.save":save(4),"loss.save":save(5,1),
                "custom.save":save(5,0,2),"later.save":save(7),"unfinished.save":save(5,-1)});
        }""")
        assert limit == 6
        new = setup(4)
        assert new.evaluate("c.restoreCampaign({})") == 6
        # An older save from mission 5 may already have been deleted.
        assert new.evaluate(r"""c.restoreCampaign({"six.save":new TextEncoder().encode(
            "[game 0]\n  game_type = 0\n  mission_level = 5\n  winning_player = 0\n  winner_by_castles = 1\n[save_end 0]\n  complete = 1\n")})""") == 7
        context.close()

        # 2.3.77: mission records (won, best time, pennants) in the same store.
        # A database written by an older version holds only "unlocked": it
        # keeps that frontier exactly and gets no invented wins.
        context = browser.new_context()
        old = context.new_page()
        old.goto(f"http://127.0.0.1:{server.server_port}/game-config.json")
        old.evaluate("""() => new Promise((resolve, reject) => {
            const request = indexedDB.open("wimpeltal.campaign");
            request.onupgradeneeded = () => request.result.createObjectStore("progress");
            request.onsuccess = () => {
                const tx = request.result.transaction("progress", "readwrite");
                tx.objectStore("progress").put(9, "unlocked");
                tx.oncomplete = () => { request.result.close(); resolve(); };
                tx.onerror = reject;
            };
        })""")
        page = setup(5)
        assert page.evaluate("c.restoreCampaign({})") == 9
        assert page.evaluate("[...c.missionRecords().keys()]") == []
        assert page.evaluate("c.missionRecord(3)") is None
        assert page.evaluate("c.campaignCompleted(31)") is False
        limits = [600, 1200, 1800]
        # A replay of an open mission stores a record but does not move the frontier.
        done = page.evaluate("l => c.recordWin(3,31,1500,l)", limits)
        assert done["unlocked"] == 9 and done["opened"] == 0 and done["first"] is True, done
        assert done["record"] == {"won": True, "best": 1500, "pennants": 1}, done
        # Best time is the minimum, pennants the maximum; a slower win changes nothing.
        done = page.evaluate("l => c.recordWin(3,31,2500,l)", limits)
        assert done["record"] == {"won": True, "best": 1500, "pennants": 1} and not done["newBest"], done
        done = page.evaluate("l => c.recordWin(3,31,500,l)", limits)
        assert done["record"] == {"won": True, "best": 500, "pennants": 3} and done["newBest"], done
        assert done["previousBest"] == 1500, done
        # The frontier mission opens the next one; a locked mission is refused.
        done = page.evaluate("l => c.recordWin(9,31,4000,l)", limits)
        assert done["opened"] == 10 and done["unlocked"] == 10 and done["record"]["pennants"] == 0, done
        assert page.evaluate("l => c.recordWin(12,31,100,l)", limits).get("locked") is True
        assert page.evaluate("c.missionRecord(12)") is None
        for level in (1, 2, 4):
            page.evaluate("([n,l]) => c.recordWin(n,31,900,l)", [level, limits])
        assert page.evaluate("c.unlockedMissions()") == 10
        assert sorted(page.evaluate("[...c.missionRecords().keys()]")) == [1, 2, 3, 4, 9]
        # A second page of the same profile reads the same records.
        other = setup(6)
        assert other.evaluate("c.restoreCampaign({})") == 10
        assert other.evaluate("c.missionRecord(3)") == {"won": True, "best": 500, "pennants": 3}
        # Mission 31 completes the campaign once all earlier ones are open.
        for level in range(10, 31):
            if level == 12:
                assert other.evaluate("l => c.recordWin(1202,31,100,l)", limits)["locked"]
            if level == 13:
                done = other.evaluate("l => c.recordWin(1202,31,515,l)", limits)
                assert done["unlocked"] == 13 and not done["completed"] and not done["opened"]
                assert other.evaluate("c.missionRecord(13)") is None
                assert page.evaluate("c.restoreCampaign({})") == 13
                assert page.evaluate("c.missionRecord(1202).best") == 515
            if level == 14:
                # The second side mission comes into a campaign that is already past it.
                done = other.evaluate("l => c.recordWin(1301,31,1000,l)", limits)
                assert done["unlocked"] == 14 and not done["completed"] and not done["opened"]
                assert other.evaluate("c.missionRecord(14)") is None
            other.evaluate("([n,l]) => c.recordWin(n,31,1000,l)", [level, limits])
        assert other.evaluate("c.unlockedMissions()") == 31
        last = other.evaluate("l => c.recordWin(31,31,700,l)", limits)
        assert last["completed"] is True and last["opened"] == 0 and last["unlocked"] == 31, last
        assert other.evaluate("c.campaignCompleted(31)") is True
        # Numbers are identities, the player reads the place. 2801 is not there yet.
        assert other.evaluate("c.missionOrder()") == [*range(1, 13), 1202, 13, 1301, *range(14, 33)]
        assert other.evaluate("[12,1202,13,1301,14,32].map(c.missionLabel)") == ["12", "13", "14", "15", "16", "34"]
        assert other.evaluate("[c.openedWith(13), c.openedWith(14), c.openedWith(15)]") == [[1202, 13], [1301, 14], [15]]
        assert other.evaluate("[c.missionAfter(13), c.missionAfter(1301), c.missionAfter(32)]") == [1301, 14, 0]
        # Reopen an old profile. Unlock the new mission without repeating 31.
        page = setup(7)
        assert page.evaluate("c.restoreCampaign({})") == 32
        assert page.evaluate("c.missionRecord(31).best") == 700
        assert not page.evaluate("c.campaignCompleted(32)")
        last = page.evaluate("l => c.recordWin(32,32,800,l)", limits)
        assert last["completed"] and last["opened"] == 0 and last["unlocked"] == 32
        assert page.evaluate("c.recordVictory(32,32)") == 32
        context.close()
        context = browser.new_context()
        synced = setup(8)
        assert synced.evaluate("c.mergeCampaign({unlocked:31,wins:{}})")
        assert synced.evaluate("c.unlockedMissions()") == 31
        assert synced.evaluate("c.mergeCampaign({unlocked:31,wins:{31:{won:true}}})")
        assert synced.evaluate("c.unlockedMissions()") == 32
        assert synced.evaluate("c.missionRecord(32)") is None
        # What an earlier version stored: every record stays with its mission.
        assert synced.evaluate("c.mergeCampaign({unlocked:20,wins:{13:{won:true,best:70},14:{won:true,best:80},1202:{won:true,best:90}}})")
        assert synced.evaluate("[13,1202,1301,14].map(n => c.missionRecord(n)?.best ?? 0)") == [70, 90, 0, 80]
        context.close()
        context = browser.new_context()
        fresh = setup(9)
        assert fresh.evaluate("c.mergeCampaign({unlocked:31,wins:{}})")
        opened = fresh.evaluate("l => c.recordWin(31,32,500,l)", limits)
        assert not opened["completed"] and opened["opened"] == 32
        browser.close()
        print(engine, "campaign migration, repeated victory, concurrent tabs and upgrade passed", flush=True)
        print(engine, "mission records: old store kept, best time, pennants, locked refused, completed", flush=True)
    server.shutdown()
