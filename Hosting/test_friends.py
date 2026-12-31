"""Authenticated profile discovery, contacts and multiplayer invitations."""

from Hosting import test_rooms, save_sync
import unittest
import sqlite3
from contextlib import closing
from concurrent.futures import ThreadPoolExecutor


class FriendTests(unittest.TestCase):
    setUp = test_rooms.RoomTests.setUp
    call = test_rooms.RoomTests.call
    multi = test_rooms.RoomTests.multi
    create = test_rooms.RoomTests.create

    def friends(self, who, action="list", status=200, **args):
        return self.call(who, status, op="friends", action=action, **args)

    def register(self, who, name):
        self.call(who, op="list", progress=dict(v=1, name=name, nameRev=0, avatar=14, avatarRev=0))

    def pair(self):
        self.register(self.host, "Freya")
        self.register(self.guest, "Hilde")
        self.g = self.friends(self.host, "search", query="hil")["results"][0]["id"]
        self.friends(self.host, "request", id=self.g)
        self.h = self.friends(self.guest)["incoming"][0]["id"]
        self.friends(self.guest, "accept", id=self.h)

    def test_directory(self):
        self.friends(None, "list", 401)
        self.register(self.host, "Straße")
        self.register(self.guest, "Strasse")
        self.friends(self.guest, "search", 400, query=" st ")
        self.assertFalse(self.friends(self.guest, "search", query="%%%")["results"])
        result = self.friends(self.guest, "search", query="RASSE")["results"]
        self.assertEqual(len(result), 1)
        pid = result[0]["id"]
        self.assertEqual(result, [dict(id=pid, name="Straße", avatar=14)])
        self.assertNotEqual(pid, self.call(self.host, op="list")["profile"])
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        self.assertEqual(self.friends(self.guest, "search", query="str")["results"], result)
        self.friends(self.host, "request", 400, id=pid)
        self.call(self.host, op="list", progress=dict(v=1, name="", nameRev=1))
        self.assertFalse(self.friends(self.guest, "search", query="str")["results"])
        self.friends(self.guest, "request", 404, id=pid)

    def test_requests(self):
        self.register(self.host, "Ulrich")
        self.register(self.guest, "Jane")
        g = self.friends(self.host, "search", query="Jane")["results"][0]["id"]
        self.friends(self.host, "request", id=g)
        h = self.friends(self.guest)["incoming"][0]["id"]
        self.friends(self.host, "accept", 409, id=g)
        self.friends(self.guest, "invite", 409, id=h)
        self.friends(self.guest, "decline", id=h)
        self.friends(self.host, "request", 429, id=g)
        self.now += 86401
        self.friends(self.host, "request", id=g)
        self.assertFalse(self.friends(self.host, "decline", id=g)["outgoing"])
        self.assertFalse(self.friends(self.guest)["incoming"])

    def test_invite(self):
        self.pair()
        self.friends(self.host, "invite", 409, id=self.g)
        self.create()
        self.assertEqual(self.friends(self.host, "invite", id=self.g)["sent"][0]["name"], "Hilde")
        self.assertEqual(self.friends(self.guest)["invites"][0]["id"], self.h)
        self.friends(self.other, "join", 409, id=self.h)
        self.assertEqual(self.friends(self.guest, "join", id=self.h)["code"], self.invite)
        self.multi(self.guest, "join", code=self.invite)
        self.assertFalse(self.friends(self.guest)["invites"])
        self.friends(self.guest, "join", 409, id=self.h)
        self.friends(self.guest, "remove", id=self.h)
        self.assertFalse(self.friends(self.host)["friends"])

    def test_invitation_revocation(self):
        self.pair()
        self.create()
        self.friends(self.host, "invite", id=self.g)
        self.friends(self.guest, "dismiss", id=self.h)
        self.friends(self.guest, "join", 409, id=self.h)
        self.friends(self.host, "invite", 429, id=self.g)
        self.now += 65
        self.friends(self.host, "invite", id=self.g)
        self.multi(self.host, "leave")
        self.assertFalse(self.friends(self.guest)["invites"])
        self.now += 65
        self.create()
        self.friends(self.host, "invite", id=self.g)
        self.friends(self.host, "remove", id=self.g)
        self.friends(self.guest, "join", 409, id=self.h)
        self.assertFalse(self.friends(self.guest)["invites"])

    def test_upgrade_and_concurrent_acceptance(self):
        self.register(self.host, "Jane")
        self.register(self.guest, "Julie")
        with closing(sqlite3.connect(self.path)) as db, db:
            db.execute("DELETE FROM directory")
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        g = self.friends(self.host, "search", query="Jul")["results"][0]["id"]
        h = self.friends(self.guest, "search", query="Jan")["results"][0]["id"]

        def send(pair):
            return self.call(pair[0], None, op="friends", action="request", id=pair[1])

        with ThreadPoolExecutor(2) as pool:
            self.assertCountEqual(pool.map(send, [(self.host, g), (self.guest, h)]), [200, 409])
        if self.friends(self.host)["incoming"]:
            self.friends(self.host, "accept", id=g)
        else:
            self.friends(self.guest, "accept", id=h)
        self.assertEqual(len(self.friends(self.host)["friends"]), 1)
        self.assertEqual(len(self.friends(self.guest)["friends"]), 1)

    def test_throttle(self):
        self.register(self.host, "Jane")
        for i in range(40):
            self.friends(self.guest, "search", query="jan")
        self.friends(self.guest, "search", 429, query="jan")
        self.now += 61
        self.friends(self.guest, "search", query="jan")

    def test_presence_only_for_friends_and_only_on_visible_heartbeat(self):
        status, flags = self.service.handle(dict(REQUEST_METHOD="GET", QUERY_STRING="providers"))
        self.assertEqual((status, flags["friends"], flags["directChat"]), (200, 1, 1))
        self.pair()
        self.assertFalse(self.friends(self.guest)["friends"][0]["online"])
        self.friends(self.host, presence=1)
        self.assertFalse(self.friends(self.guest, "messages", id=self.h)["online"])
        self.friends(self.host, presence=True)
        self.assertEqual(self.friends(self.guest)["friends"], [
            dict(id=self.h, name="Freya", avatar=14, online=True, unread=0)
        ])
        self.assertTrue(self.friends(self.guest, "messages", id=self.h)["online"])
        card = dict(id=self.h, name="Freya", avatar=14)
        self.assertEqual(self.friends(self.other, "search", query="fre")["results"], [card])
        self.register(self.other, "Margit")
        self.assertEqual(self.friends(self.other, "request", id=self.h)["outgoing"], [card])
        self.now += 34
        self.friends(self.host)
        self.call(self.host, op="list")
        self.assertTrue(self.friends(self.guest)["friends"][0]["online"])
        self.now += 1
        self.assertFalse(self.friends(self.guest, "messages", id=self.h)["online"])

    def test_chat_requires_live_friendship_and_cascades_on_removal(self):
        self.pair()
        self.register(self.other, "Margit")
        self.friends(self.other, "request", id=self.h)
        other = self.friends(self.host)["incoming"][0]["id"]
        message = dict(text="Hallo", nonce="a"*32)
        self.friends(self.host, "message", id=self.g, **message)
        self.friends(None, "messages", 401, id=self.h)
        self.now += 2
        for who, peer in [(self.other, self.g), (self.other, self.h), (self.host, other)]:
            for action, args in [("messages", {}), ("message", message), ("read", dict(through=1))]:
                self.assertEqual(self.friends(who, action, 409, id=peer, **args), dict(error="conflict"))
        self.assertEqual(self.friends(self.guest)["friends"][0]["unread"], 1)
        self.friends(self.guest, "remove", id=self.h)
        self.friends(self.host, "messages", 409, id=self.g)
        self.friends(self.guest, "message", 409, id=self.h, **message)
        self.friends(self.host, "read", 409, id=self.g, through=1)
        with closing(sqlite3.connect(self.path)) as db:
            self.assertFalse(db.execute("SELECT * FROM direct_messages").fetchall())
        self.friends(self.guest, "request", id=self.h)
        self.friends(self.host, "accept", id=self.g)
        self.assertEqual(self.friends(self.guest, "messages", id=self.h)["messages"], [])

    def test_private_chat_in_game_and_read_on_paired_device(self):
        self.pair()
        self.create()
        self.multi(self.other, "join", code=self.invite)
        self.multi(self.host, "start")
        pin = self.call(self.guest, op="pair")["pin"]
        paired = self.call(None, 201, op="join", pin=pin)["code"]
        text = "🍎" * 240
        reply = self.friends(self.host, "message", id=self.g, nonce="a"*32, text=text)
        self.assertEqual(reply, dict(messages=[dict(id=1, mine=True, text=text)], online=False))
        self.assertEqual(self.multi(self.other, "poll")["chat"], [])
        self.assertEqual(self.multi(self.host, "poll")["chat"], [])
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        self.assertEqual(self.friends(self.host, "message", id=self.g, nonce="A"*32, text=text), reply)
        self.assertEqual(self.friends(paired, "messages", id=self.h)["messages"],
                         [dict(id=1, mine=False, text=text)])
        self.friends(self.guest, "message", id=self.h, nonce="a"*32, text="  林  ")
        self.friends(self.host, "message", id=self.g, nonce="b"*32, text="ü")
        self.assertEqual(self.friends(self.guest)["friends"][0]["unread"], 2)
        seen = self.friends(paired, "read", id=self.h, through=2)
        self.assertEqual(seen["messages"], [dict(id=1, mine=False, text=text),
                                           dict(id=2, mine=True, text="林"),
                                           dict(id=3, mine=False, text="ü")])
        self.assertEqual(self.friends(self.guest)["friends"][0]["unread"], 1)
        self.assertEqual(self.friends(self.host)["friends"][0]["unread"], 1)
        self.friends(self.guest, "read", id=self.h, through=3)
        self.friends(paired, "read", id=self.h, through=1)
        self.assertEqual(self.friends(self.guest)["friends"][0]["unread"], 0)

    def test_simultaneous_retries_on_legacy_friendship(self):
        self.pair()
        with closing(sqlite3.connect(self.path)) as db, db:
            for table in ("direct_messages", "direct_chats", "friend_presence"):
                db.execute("DROP TABLE " + table)
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)

        def send(own):
            who, peer, text = (self.host, self.g, "A") if own else (self.guest, self.h, "B")
            return self.friends(who, "message", id=peer, nonce="f"*32, text=text)

        with ThreadPoolExecutor(4) as pool:
            list(pool.map(send, [True, False, True, False]))
        messages = self.friends(self.host, "messages", id=self.g)["messages"]
        self.assertEqual([msg["id"] for msg in messages], [1, 2])
        self.assertCountEqual([(msg["mine"], msg["text"]) for msg in messages], [(True, "A"), (False, "B")])
        for who in (self.host, self.guest):
            self.assertEqual(self.friends(who)["friends"][0]["unread"], 1)

    def test_chat_validation_and_throttle(self):
        self.pair()
        for text in [None, "", 42, "  ", "☃"*241, "\x00", "x\ud800", "x\u202e", "[map 2 3 4]", "[MAP 1 2 3]"]:
            self.friends(self.host, "message", 400, id=self.g, nonce="a"*32, text=text)
        for nonce in [None, 42, "x"*32, "1"*31, "1"*33]:
            self.friends(self.host, "message", 400, id=self.g, nonce=nonce, text="hi")
        self.friends(self.host, "message", 400, id=self.g, nonce="a"*32, text="hi", position=42)
        for i in range(10):
            self.friends(self.host, "message", id=self.g, nonce=f"{i:032x}", text="hi")
        self.friends(self.host, "message", id=self.g, nonce="0"*32, text="hi")
        self.friends(self.host, "message", 429, id=self.g, nonce="a"*32, text="hi")
        for through in [None, True, 0, 1.0, "1", 11, 2**64]:
            self.friends(self.guest, "read", 400, id=self.h, through=through)
        self.assertEqual(self.friends(self.guest)["friends"][0]["unread"], 10)
        self.now += 10
        self.friends(self.host, "message", id=self.g, nonce="a"*32, text="hi")

    def test_chat_cursor_tracks_arrivals_presence_and_expiry(self):
        self.pair()
        def poll(cursor=""):
            return self.friends(self.guest, "messages", id=self.h, cursor=cursor)
        empty = poll()
        self.assertEqual(empty["messages"], [])
        self.friends(self.host, "message", id=self.g, nonce="a"*32, text="Hallo")
        full = poll(empty["cursor"])
        self.assertEqual(full["messages"][0]["text"], "Hallo")
        self.friends(self.host, presence=True)
        self.assertEqual(poll(full["cursor"]), dict(cursor=full["cursor"], online=True))
        self.now += 86401
        self.assertEqual(poll(full["cursor"])["messages"], [])

    def test_chat_history_is_pair_local_bounded_and_expires(self):
        self.pair()
        self.register(self.other, "Margit")
        self.friends(self.other, "request", id=self.h)
        other = self.friends(self.host)["incoming"][0]["id"]
        self.friends(self.host, "accept", id=other)
        self.friends(self.host, "message", id=other, nonce="0"*32, text="privat")
        for i in range(101):
            self.now += 1
            self.friends(self.host, "message", id=self.g, nonce=f"{i:032x}", text=str(i))
        history = self.friends(self.host, "message", id=self.g, nonce="0"*32, text="0")["messages"]
        self.assertEqual(history, [dict(id=i+1, mine=True, text=str(i)) for i in range(1, 101)])
        self.assertEqual(self.friends(self.guest)["friends"][0]["unread"], 100)
        self.assertEqual(self.friends(self.other, "messages", id=self.h)["messages"],
                         [dict(id=1, mine=False, text="privat")])
        self.now += 86399
        self.assertEqual(self.friends(self.guest)["friends"][0]["unread"], 1)
        self.assertFalse(self.friends(self.other, "messages", id=self.h)["messages"])
        self.service.cleanup(self.now + 1)
        with closing(sqlite3.connect(self.path)) as db:
            self.assertFalse(db.execute("SELECT * FROM direct_messages").fetchall())
        self.now += 2
        self.assertFalse(self.friends(self.guest, "messages", id=self.h)["messages"])
        msg = self.friends(self.guest, "message", id=self.h, nonce="0"*32, text="neu")
        self.assertEqual(msg["messages"], [dict(id=102, mine=True, text="neu")])

    def test_transfer_keeps_friendship_and_discards_source_chat(self):
        self.pair()
        self.friends(self.host, presence=True)
        self.friends(self.host, "message", id=self.g, nonce="a"*32, text="Hallo")
        self.register(self.other, "Margit")
        with closing(sqlite3.connect(self.path)) as db, db:
            db.execute("INSERT INTO identities VALUES (?,?,?)", ("google", b"test", save_sync.identity(self.other)))
        self.call(self.other, op="transfer", source=self.host)
        self.friends(self.guest, "messages", 404, id=self.h)
        contact = self.friends(self.guest)["friends"][0]
        self.assertEqual((contact["name"], contact["online"], contact["unread"]), ("Margit", False, 0))
        self.assertFalse(self.friends(self.other, "messages", id=self.g)["messages"])
        self.friends(self.host, "messages", 401, id=self.g)
