"""Private match regression checks with distinct authenticated profiles."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
import sqlite3
import unittest

from Hosting import save_sync, test_rooms, test_friends


class PartyTests(unittest.TestCase):
    call = test_rooms.RoomTests.call
    def multi(self, player, action, status=200, **kw):
        kw.setdefault("multiSeats", 4)
        kw.setdefault("playerSettings", 1)
        if action in ("configure","start") and "lobbyRevision" not in kw and player == self.host:
            kw["lobbyRevision"] = self.multi(player, "poll")["lobbyRevision"]
        return test_rooms.RoomTests.multi(self, player, action, status, **kw)

    friends = test_friends.FriendTests.friends
    register = test_friends.FriendTests.register

    def setUp(self):
        test_rooms.RoomTests.setUp(self)
        self.fourth = self.call(None, 201, op="create")["code"]
        self.fifth = self.call(None, 201, op="create")["code"]
        self.people = [self.host, self.guest, self.other, self.fourth]
        for i, player in enumerate(self.people):
            self.register(player, f"player{i}")

    def host_room(self, humans=4, ai=0, size=4):
        room = self.multi(self.host, "host", humans=humans, ai=ai, mapSize=size)
        self.room = room["room"]
        self.invite = room["code"]
        return room

    def start(self, humans=4, ai=0, size=4):
        game = self.host_room(humans, ai, size)
        for player in self.people[1:humans]:
            self.multi(player, "join", code=game["code"])
        return self.multi(self.host, "start")

    def test_ruleset_survives_upgrade_and_resave(self):
        for expected, options in [(1, {}), (2, dict(ai=1)), (3, dict(ai=1, skills=[0])),
                                  (4, dict(ai=1, maxRuleset=4)), (5, dict(ai=1, maxRuleset=5)),
                                  (6, dict(ai=1, maxRuleset=6)), (7, dict(ai=1, maxRuleset=7)),
                                  (8, dict(ai=1, maxRuleset=8)), (9, dict(ai=1, maxRuleset=9)),
                                  (10, dict(ai=1, maxRuleset=10)), (11, dict(ai=1, maxRuleset=11))]:
            with self.subTest(expected=expected):
                self.now += 301  # Use a fresh room creation window for each replay version.
                game = self.multi(self.host, "host", **options)
                self.room = game["room"]
                self.assertEqual(game["ruleset"], expected)
                if expected >= 4:
                    self.multi(self.guest, "join", 409, code=game["code"], maxRuleset=expected-1)
                key = f"save{expected}"
                for suffix in ("a", "b"):
                    guest = self.multi(self.guest, "join", code=game["code"], maxRuleset=11)
                    self.assertEqual(guest["ruleset"], expected)
                    self.assertFalse(guest["coop"])
                    self.assertEqual(self.multi(self.host, "start", maxRuleset=11,
                                               lobbyRevision=guest["lobbyRevision"])["ruleset"], expected)
                    saves = self.multi(self.host, "save", id=key+suffix, name=key+suffix, maxRuleset=11)["saves"]
                    self.assertEqual(next(s["ruleset"] for s in saves if s["id"] == key+suffix), expected)
                    self.multi(self.host, "leave")
                    if suffix == "a":
                        if expected >= 4:
                            self.multi(self.host, "load", 409, id=key+suffix, maxRuleset=expected-1)
                        game = self.multi(self.host, "load", id=key+suffix, maxRuleset=11)
                        self.room = game["room"]

    def test_player_settings(self):
        for bad in [dict(supplies=[1]), dict(supplies=[20, 20, True]), dict(supplies=[1, -1, 20]),
                    dict(supplies=[1.5, 0, 30]), dict(skills=[41]), dict(skills=[]),
                    dict(skills=[30.0]), dict(skills=[False]), dict(skills=None)]:
            self.multi(self.host, "host", 400, ai=1, **bad)
        self.multi(self.host, "host", 409, supplies=[0, 40], playerSettings=None)
        game = self.multi(self.host, "host", ai=2, supplies=[0, 40, 8, 12], skills=[1, 40])
        self.room = game["room"]
        self.assertEqual(game["skills"], [1, 40])
        self.assertEqual(game["supplies"], [0, 40, 8, 12])
        self.multi(self.guest, "join", 409, code=game["code"], playerSettings=None)
        self.multi(self.guest, "join", code=game["code"])
        self.multi(self.guest, "configure", 403, skills=[20, 20])
        self.multi(self.host, "configure", 400, skills=[1, 50])
        updated = self.multi(self.host, "configure", humans=3, ai=1)
        self.assertEqual((updated["supplies"], updated["skills"]), ([0, 40, 20, 8], [1]))
        self.multi(self.other, "join", code=game["code"])
        changed = self.multi(self.host, "configure", supplies=[0, 40, 11, 8])
        self.assertEqual(changed["lobbyRevision"], 4)
        self.multi(self.host, "start", 409, lobbyRevision=3)
        self.multi(self.guest, "leave")
        self.assertEqual(self.multi(self.other, "poll")["supplies"], [0, 11, 20, 8])
        updated = self.multi(self.host, "configure", humans=2, ai=2)
        self.assertEqual((updated["supplies"], updated["skills"]), ([0, 11, 8, 20], [1, 30]))
        self.multi(self.host, "start")
        self.multi(self.host, "configure", 409, skills=[0, 0])
        saved = self.multi(self.host, "save", id="custom", name="custom")["saves"][0]
        self.assertEqual((saved["ruleset"], saved["supplies"], saved["skills"]), (3, [0, 11, 8, 20], [1, 30]))
        self.multi(self.host, "leave")
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        self.multi(self.host, "load", 409, id="custom", playerSettings=None)
        restored = self.multi(self.host, "load", id="custom")
        self.room = restored["room"]
        self.multi(self.host, "configure", 409, skills=[0, 1])
        self.multi(self.other, "join", code=restored["code"])
        self.multi(self.other, "leave")
        self.multi(self.other, "join", code=restored["code"])
        start = self.multi(self.host, "start")
        self.assertEqual((start["supplies"], start["skills"]), ([0, 11, 8, 20], [1, 30]))

    def test_return_to_defaults(self):
        game = self.multi(self.host, "host", ai=1, skills=[0])
        self.room = game["room"]
        self.multi(self.host, "configure", skills=[30])
        self.multi(self.guest, "join", code=game["code"], playerSettings=None)
        self.multi(self.host, "start")
        self.assertEqual(self.multi(self.host, "save", id="s", name="default")["saves"][0]["ruleset"], 2)

    def test_setup(self):
        for bad in [dict(humans=True), dict(humans=1), dict(humans=5),
                    dict(humans=3, ai=2), dict(ai=False), dict(ai=-1),
                    dict(mapSize=2), dict(mapSize=6), dict(mapSize=3.0)]:
            self.multi(self.host, "host", 400, **bad)
        self.host_room()
        self.multi(self.guest, "join", code=self.invite)
        self.multi(self.guest, "configure", 403, humans=2, ai=1, mapSize=3)
        self.multi(self.host, "configure", 400, humans=2, ai=3, mapSize=3)
        self.multi(self.host, "start", 409)
        self.multi(self.other, "join", code=self.invite)
        self.multi(self.host, "configure", 409, humans=2, ai=1, mapSize=3)
        self.multi(self.host, "configure", humans=3, ai=1, mapSize=5)
        self.multi(self.host, "start")
        self.multi(self.host, "configure", 409, humans=3)
        game = self.multi(self.other, "poll")
        self.assertEqual((game["humans"], game["ai"], game["mapSize"]), (3, 1, 5))
        self.assertEqual(len(game["players"]), 3)

    def test_invites_and_lobby_changes(self):
        self.host_room()
        for i, player in enumerate(self.people[1:], 1):
            peer = self.friends(self.host, "search", query=f"player{i}")["results"][0]["id"]
            self.friends(self.host, "request", id=peer)
            host = self.friends(player)["incoming"][0]["id"]
            self.friends(player, "accept", id=host)
            self.friends(self.host, "invite", id=peer)
        for player in self.people[1:]:
            self.assertEqual(self.friends(player, "join", id=host)["code"], self.invite)
            self.multi(player, "join", code=self.invite)
            self.assertFalse(self.friends(player)["invites"])
        self.multi(self.other, "chat", 400, id="dm", text="no", to=0)
        self.multi(self.other, "chat", id="public", text="old")
        self.multi(self.guest, "leave")
        self.assertEqual(self.multi(self.other, "poll")["seat"], 1)
        self.assertEqual(self.multi(self.fourth, "poll")["seat"], 2)
        with ThreadPoolExecutor(2) as pool:
            results = list(pool.map(lambda p: self.multi(p, "join", None, code=self.invite),
                                    [self.guest, self.fifth]))
        self.assertCountEqual(results, [200, 409])
        self.assertEqual(self.multi(self.host, "start")["chat"], [])

    def test_lobby_revision_and_stale_leave(self):
        game = self.host_room(2)
        self.assertEqual(game["lobbyRevision"], 0)
        for action in ("configure","start"):
            reply = test_rooms.RoomTests.multi(self, self.host, action, 409, multiSeats=4)
            self.assertEqual(reply["error"],"stale")
        joined = self.multi(self.guest, "join", code=self.invite)
        self.assertEqual(joined["lobbyRevision"], 1)
        self.assertEqual(self.multi(self.guest, "join", code=self.invite)["lobbyRevision"], 1)
        self.multi(self.guest, "leave", waitingOnly=True)
        self.assertEqual(self.multi(self.host, "poll")["lobbyRevision"], 2)
        self.multi(self.other, "join", code=self.invite)
        for action in ("start", "configure"):
            response = self.multi(self.host, action, 409, lobbyRevision=1, mapSize=3)
            self.assertEqual(response["error"], "stale")
        room = self.multi(self.host, "configure", lobbyRevision=3, mapSize=5)
        self.assertEqual(room["lobbyRevision"], 4)
        self.assertEqual(self.multi(self.host, "configure", lobbyRevision=4, mapSize=5)["lobbyRevision"], 4)
        self.assertEqual(self.multi(self.host, "start", 409, lobbyRevision=3)["error"], "stale")
        self.multi(self.host, "start", lobbyRevision=4)
        for player in (self.host, self.other):
            self.assertEqual(self.multi(player, "leave", 409, waitingOnly=True)["error"], "active")
            self.assertEqual(self.multi(player, "poll")["phase"], "playing")
        self.assertEqual(self.multi(self.host, "leave")["phase"], "closed")

    def test_chat_and_pause(self):
        self.start()
        self.multi(self.host, "chat", text="public", id="a")
        for recipient in (True, -1, None, 2, 4):
            self.multi(self.other, "chat", 400, text="dm", id="test", to=recipient)
        for _ in range(2):
            self.multi(self.other, "chat", text="dm", id="b", to=0)
        public = dict(id="a", seat=0, text="public")
        dm = dict(id="b", seat=2, text="dm", to=0)
        for i, player in enumerate(self.people):
            visible = [public, dm] if i in (0, 2) else [public]
            self.assertEqual(self.multi(player, "poll")["chat"], visible)
            self.assertEqual("chat" in self.multi(player, "poll", lastChat="0:a"), i in (0, 2))
        self.now += 4
        for player in self.people[:3]:
            self.multi(player, "poll")
        self.now += 2
        for player in self.people[:3]:
            game = self.multi(player, "poll")
            self.assertFalse(game["players"][3]["online"])
            self.assertEqual(game["tick"], 250)
        self.now += 1
        self.assertEqual(self.multi(self.fourth, "poll")["tick"], 250)
        self.now += 1
        self.assertEqual(self.multi(self.host, "poll")["tick"], 300)

    def test_private_history_isolated(self):
        self.start()
        self.multi(self.host, "chat", id="public", text="hello")
        for i in range(42):
            self.now += 1
            self.multi(self.guest, "chat", id=str(i), to=3, text="private")
        self.assertEqual(self.multi(self.other, "poll")["chat"], [dict(id="public", text="hello", seat=0)])
        messages = self.multi(self.fourth, "poll")["chat"]
        self.assertEqual(len(messages), 40)
        # A delayed retry must not repost an evicted DM.
        self.multi(self.guest, "chat", id="0", to=3, text="private")
        self.assertEqual(messages, self.multi(self.fourth, "poll")["chat"])

    def test_shared_ip(self):
        self.host_room()
        self.multi(self.guest, "join", 409, code=self.invite, multiSeats=None)
        for player in self.people[1:]:
            self.multi(player, "join", code=self.invite)
        self.multi(self.host, "start")
        origin = self.now
        for frame in range(1, 377):
            self.now = origin + frame * .320
            for player in self.people:
                game = self.multi(player, "poll")
                self.assertEqual(game["tick"], frame * 16)
                self.assertTrue(all(p["online"] for p in game["players"]))

    def test_digest(self):
        self.start()
        for _ in range(3):
            self.now += 4
            for player in self.people:
                self.multi(player, "poll")
        self.multi(self.guest, "poll", digest=dict(tick=500, hash="abc"))
        game = self.multi(self.fourth, "poll", digest=dict(tick=500, hash="def"))
        self.assertTrue(game["desync"])
        self.multi(self.host, "save", 409, id="s", name="bad")

    def test_replay_by_original_seat(self):
        for humans in (4, 3, 2):
            game = self.start(humans, 4-humans, 5)
            key = str(humans)
            self.now += 1
            guest = self.people[humans-1]
            self.multi(guest, "poll", commands=[test_rooms.BUILD], batchId="c")
            self.now += 8
            saved = self.multi(self.host, "save", id=key, name="ok")["saves"][0]
            self.assertEqual((saved["tick"], saved["ruleset"]), (250, 2))
            self.assertEqual(len(saved["guests"]), humans-1)
            self.multi(self.host, "leave")
            self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
            self.multi(self.host, "load", 409, id=key, multiSeats=None)
            room = self.multi(self.host, "load", id=key, multiSeats=4)
            self.room = room["room"]
            self.assertEqual(len(room["reservations"]), humans-1)
            self.assertEqual(room["seed"], game["seed"])
            self.multi(self.host, "configure", 409, humans=2)
            self.multi(self.fifth, "join", 403, code=room["code"])
            for i in reversed(range(1, humans)):
                self.multi(self.host, "start", 409)
                peer = self.multi(self.people[i], "join", code=room["code"])
                self.assertEqual(peer["seat"], i)
            self.multi(self.host, "delete", id=key)
            self.multi(guest, "leave")
            self.multi(self.host, "start", 409)
            self.assertEqual(self.multi(guest, "join", code=room["code"])["seat"], humans-1)
            replay = self.multi(self.host, "start")
            self.assertEqual(replay["events"], [[50, humans-1, test_rooms.BUILD]])
            self.assertEqual((replay["humans"], replay["ai"], replay["mapSize"]), (humans, 4-humans, 5))
            self.multi(self.host, "leave")

    def test_upgrade_in_place(self):
        self.start(2, 0, 3)
        self.now += 1
        self.multi(self.host, "save", id="s", name="old")
        # Reconstruct pre-upgrade SQLite layout without changing existing rows.
        with closing(sqlite3.connect(self.path)) as db, db:
            for table, fields in (("rooms", "third fourth third_seen fourth_seen humans ai mapSize lobbyRevision player_setup coop"),
                                  ("mp_restored", "third fourth"), ("messages", "recipient"),
                                  ("mp_saves", "third fourth humans ai mapSize player_setup coop")):
                for field in fields.split():
                    db.execute(f"DROP INDEX IF EXISTS rooms_by_{field}")
                    db.execute(f"ALTER TABLE {table} DROP COLUMN {field}")
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        self.assertEqual(self.multi(self.guest, "poll")["tick"], 50)
        self.multi(self.host, "leave")
        restored = self.multi(self.host, "load", id="s")
        self.assertFalse(restored["coop"])
        self.assertEqual((restored["humans"], restored["ai"], restored["mapSize"]), (2, 0, 3))
        self.assertEqual((restored["supplies"], restored["skills"]), ([20, 20], []))
