"""Multiplayer snapshots replay only confirmed events, never profile saves or chat."""

import sqlite3
from contextlib import closing
import unittest

from Hosting import test_rooms, save_sync


class SnapshotTests(unittest.TestCase):
    setUp = test_rooms.RoomTests.setUp
    multi = test_rooms.RoomTests.multi
    call = test_rooms.RoomTests.call
    create = test_rooms.RoomTests.create
    start = test_rooms.RoomTests.start

    def save(self, status=200, **kw):
        args = {"id": "abc", "name": "Test", **kw}
        return self.multi(self.host, "save", status, **args)

    def test_daily_expiry_drops_shared_save_but_keeps_sso_host(self):
        self.start()
        self.now += 1
        self.multi(self.guest, "poll", commands=["[1,42]"], batchId="g")
        self.now += 10
        self.assertTrue(self.save()["saves"])
        with closing(sqlite3.connect(self.path)) as db, db:
            db.execute("INSERT INTO identities VALUES (?,?,?)", ("google", b"host", save_sync.identity(self.host)))
            self.assertGreater(db.execute("SELECT COUNT(*) FROM mp_events").fetchone()[0], 0)
        # Both players were last active between eight and twelve months ago.
        self.now += 250 * 86400
        self.assertEqual(self.multi(self.host, "saves")["saves"], [])
        self.call(self.guest, 401, op="list")
        with closing(sqlite3.connect(self.path)) as db:
            self.assertEqual(db.execute("SELECT COUNT(*) FROM mp_events").fetchone()[0], 0)
            self.assertEqual(db.execute("PRAGMA foreign_key_check").fetchall(), [])

    def test_transfer_keeps_seats_and_replay(self):
        with closing(sqlite3.connect(self.path)) as db,db:
            db.execute("INSERT INTO identities VALUES (?,?,?)", ("google", b"new", save_sync.identity(self.other)))
        self.start()
        self.now+=1
        self.multi(self.guest,"poll",commands=["[1,42]"],batchId="g")
        self.now+=10
        saved=self.save()
        self.call(self.other,409,op="transfer",source=self.host)
        self.multi(self.host,"leave")
        self.call(self.other,op="transfer",source=self.host)
        self.assertEqual(self.multi(self.other,"saves")["saves"],saved["saves"])
        loaded=self.multi(self.other,"load",id="abc")
        self.assertEqual(loaded["phase"],"waiting")
        self.room=loaded["room"]
        self.multi(self.guest,"join",code=loaded["code"])
        self.assertTrue(self.multi(self.other,"start")["events"])
        with closing(sqlite3.connect(self.path)) as db:
            self.assertFalse(db.execute("PRAGMA foreign_key_check").fetchall())

    def test_separate_and_reserved(self):
        first = self.start()
        self.now += 1
        self.multi(self.guest, "poll", commands=["[1,42]"], batchId="g")
        self.multi(self.guest, "chat", text="secret", id="c")
        self.now += 10
        snap = self.save()
        self.assertEqual(snap["saves"][0]["tick"], 250)
        self.assertNotIn("secret", str(snap))
        self.assertFalse(self.call(self.host, op="list")["slots"])
        self.multi(self.guest, "save", 403, name="Mine", id="abc")
        self.assertFalse(self.multi(self.guest, "saves")["saves"])
        self.multi(self.guest, "delete", 404, id="abc")
        self.multi(self.guest, "load", 404, id="abc")
        self.multi(self.host, "load", 409, id="abc")
        self.multi(self.host, "leave")
        self.now += 1810
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        self.assertEqual(self.save(), snap)
        loaded = self.multi(self.host, "load", id="abc")
        self.assertEqual(loaded, self.multi(self.host, "load", id="abc"))
        self.room = loaded["room"]
        self.assertNotEqual(first["room"], self.room)
        self.assertEqual(first["seed"], loaded["seed"])
        self.assertEqual(
            (loaded["phase"], loaded["seq"], loaded["events"], loaded["tick"], loaded["chat"]),
            ("waiting", 0, [], 0, []),
        )
        self.multi(self.other, "join", 403, code=loaded["code"])
        self.multi(self.guest, "join", code=loaded["code"])
        self.assertFalse(self.multi(self.host, "delete", id="abc")["saves"])
        self.save(409)
        resumed = self.multi(self.host, "start")
        self.assertEqual((resumed["tick"], resumed["events"]), (250, [[50, 1, "[1,42]"]]))
        self.now += 1
        self.assertEqual(self.multi(self.guest, "poll")["tick"], 300)

    def test_match_has_one_save_even_after_loading(self):
        def play():
            for _ in range(3):
                self.now += 4
                self.multi(self.host, "poll")
                self.multi(self.guest, "poll")
        self.start()
        play()
        self.save()
        play()
        again = self.save(id="second", name="Later")["saves"]
        self.assertEqual([(s["id"], s["name"], s["tick"]) for s in again], [("second", "Later", 1200)])
        # The delayed retry of the first save cannot bring it back.
        self.save(409)
        self.multi(self.host, "leave")
        loaded = self.multi(self.host, "load", id="second")
        self.room = loaded["room"]
        self.multi(self.guest, "join", code=loaded["code"])
        self.multi(self.host, "start")
        play()
        third = self.save(id="third", name="Later")["saves"]
        self.assertEqual([s["id"] for s in third], ["third"])
        self.assertGreater(third[0]["tick"], 1200)
        self.multi(self.host, "leave")
        self.start()
        self.now += 10
        self.assertEqual(len(self.save(id="other")["saves"]), 2)
        with closing(sqlite3.connect(self.path)) as db:
            self.assertFalse(db.execute("PRAGMA foreign_key_check").fetchall())

    def test_world_needs_two_reports_and_follows_the_save(self):
        import base64
        data = base64.b64encode(b"\x1f\x8bworld").decode()
        self.start()
        self.now += 1
        self.multi(self.guest, "poll", commands=["[1,42]"], batchId="g")
        for _ in range(4):
            self.now += 4
            self.multi(self.host, "poll")
            self.multi(self.guest, "poll")
        self.multi(self.host, "world", 404)
        ask = dict(tick=500, hash="abc")
        self.assertEqual(self.multi(self.host, "world", **ask), {"ready": False})
        self.multi(self.host, "poll", digest=ask)
        # One player alone can never put a world into the room.
        self.assertEqual(self.multi(self.host, "world", data=data, **ask), {"ready": False})
        self.multi(self.host, "world", 404)
        self.multi(self.guest, "poll", digest=ask)
        self.assertEqual(self.multi(self.host, "world", **ask), {"ready": True})
        self.assertEqual(self.multi(self.host, "world", tick=500, hash="other"), {"ready": False})
        for bad in (dict(ask, data="x"), dict(ask, data=base64.b64encode(b"plain").decode()), dict(ask, data=5),
                    dict(ask, tick=501), dict(ask, tick=True), dict(ask, hash="/")):
            self.multi(self.host, "world", 400, **bad)
        self.multi(self.other, "world", 404)
        self.assertEqual(self.multi(self.guest, "world", data=data, **ask), {"world": 500})
        self.assertEqual(self.multi(self.host, "world", **ask), {"world": 500})
        self.assertEqual(self.multi(self.host, "poll")["world"], 500)
        loaded = self.multi(self.host, "world")
        self.assertEqual(loaded, dict(tick=500, hash="abc", seq=1, data=data))
        # A save from before that tick does not take it, a later one does.
        for key, tick, status in (("early", 499, 404), ("abc", None, 200)):
            self.save(id=key, **({} if tick is None else {"tick": tick}))
            self.multi(self.host, "leave")
            room = self.multi(self.host, "load", id=key)
            self.room = room["room"]
            self.multi(self.guest, "join", code=room["code"])
            started = self.multi(self.host, "start")
            self.assertGreaterEqual(started["restored"], 499)
            got = self.multi(self.host, "world", status)
            if status == 200:
                self.assertEqual(got, loaded)
                continue
            for _ in range(3):
                self.now += 4
                self.multi(self.host, "poll")
                self.multi(self.guest, "poll")
            for seat in (self.host, self.guest):
                self.multi(seat, "poll", digest=ask)
            self.assertEqual(self.multi(self.guest, "world", data=data, **ask), {"world": 500})
            loaded["seq"] = self.multi(self.host, "world")["seq"]
        self.multi(self.host, "leave")
        self.assertEqual(self.multi(self.host, "delete", id="abc")["saves"], [])
        with closing(sqlite3.connect(self.path)) as db:
            self.assertEqual(db.execute("SELECT count(*) FROM mp_worlds").fetchone(), (0,))
            self.assertFalse(db.execute("PRAGMA foreign_key_check").fetchall())

    def test_clock_waits_until_everybody_has_loaded(self):
        self.start()
        self.now += 4
        self.multi(self.guest, "poll")
        self.save()
        self.multi(self.host, "leave")
        room = self.multi(self.host, "load", id="abc")
        self.room = room["room"]
        self.multi(self.guest, "join", code=room["code"])
        started = self.multi(self.host, "start", loading=True)
        held = started["tick"]
        self.assertEqual([p.get("loading") for p in started["players"]], [True, True])
        for _ in range(5):
            self.now += 2
            self.assertEqual(self.multi(self.host, "poll", loading=False)["tick"], held)
            waiting = self.multi(self.guest, "poll", loading=True)
            self.assertEqual(waiting["tick"], held)
            self.assertEqual([p.get("loading") for p in waiting["players"]], [None, True])
        self.now += 1
        # The wait itself is never made up for.
        self.assertEqual(self.multi(self.guest, "poll", loading=False)["tick"], held)
        self.now += 1
        ready = self.multi(self.host, "poll", loading=False)
        self.assertEqual(ready["tick"], held + 50)
        self.assertFalse(any("loading" in p for p in ready["players"]))
        self.multi(self.host, "poll", 400, loading=1)

    def test_save_moves_on_to_a_world_right_after_it(self):
        import base64
        data = base64.b64encode(b"\x1f\x8bworld").decode()
        self.start()
        for i in range(3):
            self.now += 3
            self.multi(self.host, "poll", commands=[f"[1,{i}]"], batchId=f"b{i}")
            self.multi(self.guest, "poll")
        saved = self.save()["saves"][0]["tick"]
        self.assertLess(saved, 500)
        self.now += 2
        self.multi(self.guest, "poll", commands=["[1,42]"], batchId="g")
        self.now += 2
        self.multi(self.host, "poll")
        ask = dict(tick=500, hash="abc")
        for seat in (self.host, self.guest):
            self.multi(seat, "poll", digest=ask)
        self.multi(self.host, "world", data=data, **ask)
        self.assertEqual(self.multi(self.host, "saves")["saves"][0]["tick"], 500)
        with closing(sqlite3.connect(self.path)) as db:
            events = db.execute("SELECT seq,tick FROM events WHERE tick<=500 ORDER BY seq").fetchall()
            self.assertEqual(db.execute("SELECT seq,tick FROM mp_events ORDER BY seq").fetchall(), events)
            self.assertEqual(db.execute("SELECT seq FROM mp_saves").fetchone()[0], len(events))
            self.assertEqual(db.execute("SELECT tick FROM mp_worlds").fetchone(), (500,))
        self.multi(self.host, "leave")
        self.assertEqual(self.multi(self.host, "load", id="abc")["phase"], "waiting")

    def test_first_replay_completes_an_old_save(self):
        import base64
        data = base64.b64encode(b"\x1f\x8bworld").decode()
        self.start()
        for _ in range(4):
            self.now += 4
            self.multi(self.host, "poll")
            self.multi(self.guest, "poll")
        self.save()
        self.multi(self.host, "leave")
        for again in (False, True):
            room = self.multi(self.host, "load", id="abc")
            self.room = room["room"]
            self.multi(self.guest, "join", code=room["code"])
            started = self.multi(self.host, "start")
            self.assertEqual(started.get("world", 0), 500 if again else 0)
            for seat in (self.host, self.guest):
                self.multi(seat, "poll", digest=dict(tick=500, hash="abc"))
            self.assertEqual(self.multi(self.guest, "world", tick=500, hash="abc", data=data), {"world": 500})
            self.multi(self.host, "leave")

    def test_offline_cutoff(self):
        self.create()
        self.save(409)
        self.multi(self.guest, "join", code=self.invite)
        self.multi(self.host, "start")
        self.now += 3
        self.multi(self.host, "poll", commands=["[1,12]"], batchId="h")
        self.now += 4
        self.multi(self.guest, "leave")
        self.now += 20
        self.save(400, tick=301)
        self.save(400, tick=-1)
        self.save(400, tick=True)
        self.save(400, name=" ")
        self.assertEqual(self.save(tick=149)["saves"][0]["tick"], 149)
        self.assertEqual(self.save(tick=149)["saves"][0]["tick"], 149)
        loaded = self.multi(self.host, "load", id="abc")
        self.room = loaded["room"]
        self.multi(self.guest, "join", code=loaded["code"])
        self.assertFalse(self.multi(self.host, "start")["events"])

    def test_limits(self):
        self.start()
        self.save(id="1")
        with closing(sqlite3.connect(self.path)) as db, db:
            columns = [r[1] for r in db.execute("PRAGMA table_info(mp_saves)")]
            copy = ",".join(dict(id="id||?", seed="?").get(c, c) for c in columns)
            for i in range(31):
                db.execute(f"INSERT INTO mp_saves({','.join(columns)}) SELECT {copy} FROM mp_saves WHERE id='1'",
                           (f"x{i}", f"{i:016}"))
        # A full list still takes the match that is already in it.
        self.save(id="2")
        with closing(sqlite3.connect(self.path)) as db, db:
            db.execute("UPDATE mp_saves SET seed='another' WHERE id='2'")
        self.save(507)
        self.multi(self.host, "leave")
        with closing(sqlite3.connect(self.path)) as db, db:
            db.execute("UPDATE mp_saves SET ruleset=99")
        self.multi(self.host, "load", 409, id="2")

    def test_cutoff_is_immutable(self):
        self.start()
        self.now += 1
        self.assertEqual(self.save()["saves"][0]["tick"], 50)
        result = self.multi(self.guest, "poll", commands=["[1,7]"], batchId="g")
        self.assertEqual(result["events"], [])
        self.now += 1
        self.assertEqual(self.multi(self.host, "poll")["events"], [[51, 1, "[1,7]"]])

    def test_original_guests_are_invited_without_being_friends(self):
        from Hosting import test_friends

        friends = test_friends.FriendTests.friends.__get__(self)
        register = test_friends.FriendTests.register.__get__(self)
        register(self.host, "Freya")
        register(self.guest, "Hilde")
        self.start()
        self.save()
        self.multi(self.host, "leave")
        lobby = self.multi(self.host, "load", id="abc")
        self.room = lobby["room"]
        guest = lobby["reservations"][0]
        self.assertTrue(guest["invited"])
        host = friends(self.guest)["invites"][0]["id"]
        # Dismissed: the host sees it and may ask again, nobody else may.
        friends(self.guest, "dismiss", id=host)
        self.assertFalse(self.multi(self.host, "poll")["reservations"][0]["invited"])
        friends(self.host, "invite", id=guest["id"])
        self.assertTrue(self.multi(self.host, "poll")["reservations"][0]["invited"])
        friends(self.guest, "invite", 409, id=host)
        code = friends(self.guest, "join", id=host)["code"]
        joined = self.multi(self.guest, "join", code=code)
        self.assertNotIn("invited", joined["reservations"][0])
        self.assertFalse(friends(self.guest)["invites"])

    def test_auto_invite_and_concurrent_replay(self):
        from concurrent.futures import ThreadPoolExecutor
        from Hosting import test_friends

        self.friends = test_friends.FriendTests.friends.__get__(self)
        self.register = test_friends.FriendTests.register.__get__(self)
        test_friends.FriendTests.pair(self)
        self.start()
        for i in range(9):
            self.multi(self.host, "poll", commands=["[2,100,7]"] * 16, batchId=str(i))
        self.now += 1
        with ThreadPoolExecutor(2) as pool:
            saved = list(pool.map(lambda _: self.save(), range(2)))
        self.assertEqual(saved[0], saved[1])
        self.assertEqual(len(saved[1]["saves"]), 1)
        self.multi(self.host, "leave")
        with ThreadPoolExecutor(2) as pool:
            rooms = list(pool.map(lambda _: self.multi(self.host, "load", id="abc"), range(2)))
        self.assertEqual(rooms[0], rooms[1])
        self.assertEqual(rooms[0]["reserved"]["id"], self.g)
        self.assertEqual(self.friends(self.guest)["invites"][0]["id"], self.h)
        self.room = rooms[0]["room"]
        self.multi(self.guest, "join", code=rooms[0]["code"])
        self.assertEqual(self.multi(self.host, "start")["seq"], 128)
        self.assertEqual(self.multi(self.host, "load", 409, id="abc")["error"], "active")
        end = self.multi(self.host, "poll", seq=128)
        self.assertEqual((end["seq"], end["tick"]), (144, 50))
