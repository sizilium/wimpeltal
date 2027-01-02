"""Exercise authenticated private games through the actual save service."""

from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
import io
import json
from pathlib import Path
import sqlite3
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from Hosting import save_sync

ORIGIN = "https://spiel.example"
VERSION = "2.3.128"
BUILD = "[1,13]"


class RoomTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.path = Path(temp.name) / "test.db"
        self.service = save_sync.Service(self.path, ORIGIN)
        self.now = 1750000000.0
        clock = patch.object(save_sync.time, "time", side_effect=lambda: self.now)
        clock.start()
        self.addCleanup(clock.stop)
        self.host, self.guest, self.other = [self.call(None, 201, op="create")["code"] for _ in range(3)]

    def call(self, player, status=200, **data):
        raw = json.dumps(data).encode()
        env = dict(
            REQUEST_METHOD="POST",
            CONTENT_TYPE="application/json",
            HTTP_ORIGIN=ORIGIN,
            HTTP_AUTHORIZATION="Bearer " + (player or ""),
            CONTENT_LENGTH=str(len(raw)),
        )
        env["wsgi.input"] = io.BytesIO(raw)
        actual, result = self.service.handle(env)
        if status is None:
            return actual
        self.assertEqual(status, actual)
        return result

    def multi(self, player, action, status=200, **data):
        data.setdefault("version", VERSION)
        if action not in ("host", "join"):
            data.setdefault("room", self.room)
        return self.call(player, status, op="multi", action=action, **data)

    def create(self):
        result = self.multi(self.host, "host")
        self.room, self.invite = result["room"], result["code"]
        return result

    def start(self):
        self.create()
        self.multi(self.guest, "join", code=self.invite)
        return self.multi(self.host, "start")

    def test_siege_commands_require_current_rules(self):
        from Hosting.rooms import valid_command
        for order in ("[39,0,111,0]", "[39,3,1,999]", "[39,11,249,0]", "[39,9,1,3,1,14]"):
            self.assertTrue(valid_command(order, ruleset=58))
            self.assertFalse(valid_command(order, ruleset=57))
        for bad in ("[39,1]", "[39,14,1,0]", "[39,15,1,0]", "[39,9,1,2,2,14]", "[39,11,1,0,0]"):
            self.assertFalse(valid_command(bad, ruleset=58))
        self.assertFalse(valid_command("[39,14,1,1]", ruleset=60))
        self.assertTrue(valid_command("[39,14,1,1]", ruleset=61))
        for order in ("[39,17,2,341]", "[39,18,2,0]"):
            self.assertFalse(valid_command(order, ruleset=62))
            self.assertTrue(valid_command(order, ruleset=63))
        self.assertFalse(valid_command("[39,16,2,341]", ruleset=63))

    def test_sea_commands(self):
        from Hosting.rooms import valid_command
        good = ("0,7,0,0", "1,7,3000,0", "2,7,0,0", "3,7,4,9", "4,7,0,0", "5,7,31,12", "5,7,32,8", "5,7,33,12", "5,7,34,12",
                "6,7,0,0", "7,4,31,16", "8,7,1,0", "9,7,4,0", "10,7,3000,0", "11,7,0,0", "12,7,3,127", "13,7,3000,0", "14,7,0,0")
        for order in good:
            self.assertTrue(valid_command(f"[40,{order}]", ruleset=73), order)
            self.assertTrue(valid_command(f"[40,{order}]", True, 73), order)
            self.assertFalse(valid_command(f"[40,{order}]", ruleset=72), order)
        for order in ("0,7,0", "0,7,0,0,0", "15,7,0,0", "13,7,3000,1", "14,7,1,0", "0,0,0,0", "1,7,3000,1", "2,7,1,0", "3,7,4,4", "3,7,0,4", "3,7,4,0",
                      "5,7,31,13", "5,7,32,9", "5,7,35,1", "7,4,32,1", "7,4,1,17", "8,7,2,0", "9,7,0,0", "10,7,4294967295,0",
                      "12,7,4,0", "12,7,3,128"):
            self.assertFalse(valid_command(f"[40,{order}]", ruleset=73), order)
        # A trebuchet that lies in wait for a ship.
        self.assertTrue(valid_command("[39,19,3,2]", ruleset=73))
        self.assertFalse(valid_command("[39,19,3,2]", ruleset=72))
        self.assertTrue(valid_command("[39,20,3,1]", ruleset=73))
        self.assertFalse(valid_command("[39,20,3,1]", ruleset=72))
        self.assertFalse(valid_command("[39,21,3,1]", ruleset=73))

    def test_profile_and_access(self):
        status, response = self.service.handle(dict(REQUEST_METHOD="GET", QUERY_STRING="providers"))
        self.assertEqual((status, response["multiplayer"]), (200, 1))
        self.multi(None, "host", 401)
        self.now += 2  # Let the failed authentication cooldown expire.
        self.call(self.host, op="list", progress=dict(v=1, name="Léa", nameRev=0, avatar=17, avatarRev=0))
        host = self.create()
        self.assertRegex(host["seed"], r"^[1-8]{16}$")
        self.assertRegex(host["code"], r"[A-Z]")
        self.assertEqual(host["players"], [dict(name="Léa", avatar=17, online=True)])
        self.assertEqual(self.create(), host)
        self.multi(self.host, "join", 409, code=self.invite)
        self.multi(self.guest, "start", 404)
        self.multi(self.host, "start", 409)
        self.multi(self.guest, "join", 409, code=self.invite, version="1.2.3")
        guest = self.multi(self.guest, "join", code=self.invite.lower())
        self.assertNotIn(self.host, json.dumps(guest))
        self.assertEqual(guest["seat"], 1)
        self.assertEqual(guest, self.multi(self.guest, "join", code=self.invite))
        self.multi(self.guest, "start", 403)
        self.multi(self.other, "join", 409, code=self.invite)
        self.multi(self.other, "chat", 404, id="a", text="Oops")
        self.multi(self.other, "leave", 404)
        pin = self.call(self.guest, op="pair")["pin"]
        paired = self.call(None, 201, op="join", pin=pin)["code"]
        self.assertEqual(self.multi(paired, "poll", room=None)["seat"], 1)
        self.assertEqual(self.multi(self.host, "start")["phase"], "playing")

    def test_chat(self):
        self.start()
        msg = dict(id="msg1", text="Hallo 🍻")
        self.multi(self.host, "chat", **msg)
        self.assertEqual(self.multi(self.host, "chat", **msg)["chat"], [dict(seat=0, **msg)])
        self.assertEqual(self.multi(self.guest, "poll")["chat"], [dict(seat=0, **msg)])
        self.assertNotIn("chat", self.multi(self.guest, "poll", lastChat="0:msg1"))
        self.assertEqual(self.multi(self.guest, "poll", lastChat="1:msg1")["chat"], [dict(seat=0, **msg)])
        for text in [" ", "x" * 241, 5, "\u202eHallo", "a\x00b", "\ud800"]:
            self.multi(self.host, "chat", 400, text=text, id="bad")
        for i in range(9):
            self.multi(self.host, "chat", id=str(i), text="Hi")
        self.multi(self.host, "chat", 429, id="blocked", text="Hi")
        for i in range(50):
            self.now += 5
            self.multi(self.guest, "chat", id="new" + str(i), text=str(i))
        chat = self.multi(self.host, "poll")["chat"]
        self.assertEqual(len(chat), 40)
        self.assertEqual(chat[-1]["text"], "49")

    def test_clock_order_and_replay(self):
        self.start()
        batch = dict(batchId="t1", commands=[BUILD])
        self.multi(self.host, "poll", **batch)
        self.multi(self.host, "poll", **batch)
        self.multi(self.guest, "poll", **batch)
        self.now += 1
        result = self.multi(self.host, "poll")
        self.assertEqual(result["events"], [[1, 0, BUILD], [2, 1, BUILD]])
        self.assertEqual(result["seq"], 2)
        self.assertEqual(result["tick"], 50)
        self.assertEqual(self.multi(self.guest, "poll", seq=1)["events"], [[2, 1, BUILD]])
        self.now += 10
        self.assertEqual(self.multi(self.host, "poll")["tick"], 300)
        self.now += 4
        self.assertEqual(self.multi(self.guest, "poll")["tick"], 300)
        self.now += 2
        self.service = save_sync.Service(self.path, ORIGIN)
        self.assertEqual(self.multi(self.guest, "poll")["tick"], 350)
        self.assertEqual(self.multi(self.host, "start")["tick"], 350)

    def test_exact_tick_boundaries(self):
        self.start()
        origin = self.now
        for tick in range(1, 51):
            self.now = origin + tick / 50
            self.assertEqual(self.multi(self.host, "poll")["tick"], tick)

    def test_one_minute_shared_ip(self):
        self.start()
        origin = self.now
        fourth = self.call(None, 201, op="create")["code"]
        other = self.multi(self.other, "host")
        self.multi(fourth, "join", code=other["code"])
        self.multi(self.other, "start", room=other["room"])
        for i in range(1, 188):
            self.now = origin + i * 0.320
            for player in (self.host, self.guest, self.other, fourth):
                room = self.room if player in (self.host, self.guest) else other["room"]
                self.assertEqual(self.multi(player, "poll", room=room)["tick"], i * 16)
        self.call(self.host, op="login")

    def test_lifecycle(self):
        self.start()
        self.multi(self.guest, "chat", id="1", text="privat")
        self.assertEqual(self.multi(self.host, "leave")["phase"], "closed")
        self.assertEqual(self.multi(self.guest, "poll")["phase"], "closed")
        self.now += 121
        self.multi(self.guest, "poll", 404)
        self.start()
        self.now += 1801
        self.multi(self.guest, "poll", 404)

    def test_resume_preview_and_upgrade(self):
        self.start()
        self.now += 4
        preview = self.call(self.host, op="multi", action="poll", version="next", peek=True)
        self.assertEqual(preview, dict(room=self.room, version=VERSION, phase="playing"))
        self.now += 2
        game = self.multi(self.guest, "poll")
        self.assertFalse(game["players"][0]["online"])
        self.assertEqual(game["tick"], 250)
        self.multi(self.other, "poll", 404, peek=True)
        self.multi(self.host, "poll", 409, version="next")
        self.assertEqual(self.multi(self.host, "leave", version="next")["phase"], "closed")
        self.assertEqual(self.multi(self.host, "host", version="next")["version"], "next")

    def test_other_device_must_resume_explicitly(self):
        self.create()
        self.multi(self.guest, "join", code=self.invite)
        pin = self.call(self.guest, op="pair")["pin"]
        tablet = self.call(None, 201, op="join", pin=pin)["code"]
        # Retries can recover the correct waiting seat, never switch roles.
        self.assertEqual(self.multi(tablet, "host", 409)["error"], "active")
        self.assertEqual(self.multi(tablet, "join", code=self.invite)["seat"], 1)
        self.assertEqual(self.multi(self.host, "host")["seat"], 0)
        self.multi(self.host, "start")
        self.now += 10
        self.assertEqual(self.multi(self.host, "poll")["tick"], 250)
        for player in (self.host, tablet):
            self.assertEqual(self.multi(player, "host", 409)["error"], "active")
        self.assertEqual(self.multi(tablet, "join", 409, code=self.invite)["error"], "active")
        self.assertEqual(self.multi(tablet, "poll", 409, waitingOnly=True)["error"], "active")
        self.now += 1
        paused = self.multi(self.host, "poll")
        self.assertFalse(paused["players"][1]["online"])
        self.assertEqual(paused["tick"], 250)
        self.assertEqual(self.multi(tablet, "poll")["seat"], 1)
        self.now += 1
        self.assertEqual(self.multi(self.host, "poll")["tick"], 300)

    def test_concurrent_join(self):
        self.create()

        def join(player):
            return self.multi(player, "join", None, code=self.invite)

        with ThreadPoolExecutor(2) as pool:
            self.assertCountEqual(pool.map(join, [self.guest, self.other]), [200, 409])

    def test_commands_acknowledged_without_retroactive_actions(self):
        self.start()
        self.now += 0.5
        batch = dict(batchId="a", commands=[BUILD])
        first = self.multi(self.host, "poll", **batch)
        self.assertEqual(first["events"], [[25, 0, BUILD]])
        second = self.multi(self.guest, "poll", **batch)
        self.assertEqual(second["events"], first["events"])
        self.now += 0.5
        for player in (self.host, self.guest):
            self.assertEqual(self.multi(player, "poll", seq=1)["events"], [[26, 1, BUILD]])

    def test_commands(self):
        self.start()
        for cmd in [
            "{}",
            "[1]",
            "[26,0]",
            "[1,true]",
            "[1,-1]",
            "[1,-0]",
            "[1,0]" + " " * 6140,
            "[1,4294967296]",
            "[1,1.0]",
            json.dumps([1] * 513),
            [1, 2],
        ]:
            self.multi(self.guest, "poll", 400, batchId="bad", commands=[cmd])
        self.multi(self.host, "poll", 400, batchId="bad", commands=[BUILD] * 17)
        for n in range(9):
            self.multi(self.host, "poll", batchId=str(n), commands=[BUILD] * 16)
        self.now += 0.5
        page = self.multi(self.guest, "poll")
        self.assertEqual((page["seq"], page["tick"]), (128, 8))
        page = self.multi(self.guest, "poll", seq=128)
        self.assertEqual((page["seq"], page["tick"]), (144, 25))
        self.now += 1801
        self.multi(self.guest, "poll", 404)
        with closing(sqlite3.connect(self.path)) as db:
            for table in ("rooms", "messages", "events", "batches", "digests"):
                self.assertFalse(db.execute("SELECT * FROM " + table).fetchone())

    def test_digest(self):
        self.start()
        for i in range(6):
            self.now += 4
            self.multi(self.host, "poll")
            self.multi(self.guest, "poll")
        first = dict(tick=500, hash="abc")
        second = dict(tick=1000, hash="xyz")
        self.multi(self.guest, "poll", digest=first)
        self.multi(self.guest, "poll", digest=second)
        self.multi(self.host, "poll", digest=first)
        self.assertFalse(self.multi(self.host, "poll", digest=first)["desync"])
        result = self.multi(self.host, "poll", digest=dict(tick=1000, hash="abc"))
        self.assertTrue(result["desync"])
        self.now += 4
        other = self.multi(self.guest, "poll")
        self.assertTrue(other["desync"])
        self.assertEqual(other["phase"], "closed")
        self.assertEqual(result["tick"], other["tick"])
