"""Deterministic transport faults against the authenticated service and real SQLite.

The wall clock, packet delivery order and dropped responses are simulated.
This checks the ordered replay stream, not the engine's execution of commands.
"""
import random
import unittest

from Hosting import rooms, save_sync, test_parties, test_rooms


class PartyStressTests(unittest.TestCase):
    setUp = test_parties.PartyTests.setUp
    register = test_parties.PartyTests.register
    call = test_rooms.RoomTests.call

    def send(self, seat, action, status=200, **data):
        return test_rooms.RoomTests.multi(
            self, self.people[seat], action, status, version="2.3.170", maxRuleset=rooms.RULESET,
            multiSeats=4, playerSettings=1, **data
        )

    def check_setup(self, packet):
        self.assertEqual({k: packet[k] for k in self.setup}, self.setup)

    def read_stream(self, seat, tick, restored=False):
        # Fetch from a cold cursor, even after reconnecting. No page may
        # split a command batch or silently omit its final instructions.
        seq = 0
        while True:
            packet = self.send(seat, "poll", seq=seq)
            self.assertEqual(packet["seat"], seat)
            self.assertEqual(packet["phase"], "playing")
            self.assertFalse(packet["desync"])
            self.assertEqual(packet["seed"], self.seed)
            self.check_setup(packet)
            self.assertEqual([p["name"] for p in packet["players"]],
                             [f"player{i}" for i in self.seats])
            expected_chat = [] if restored else [
                m for m in self.chat if "to" not in m or seat in (m["seat"], m["to"])
            ]
            self.assertEqual(packet["chat"], expected_chat)
            end = packet["seq"]
            self.assertLessEqual(end, len(self.events))
            self.assertEqual(end - seq, len(packet["events"]))
            self.assertEqual(packet["events"], self.events[seq:end])
            if end == len(self.events):
                self.assertEqual(packet["tick"], tick)
                break
            self.assertGreater(end, seq)
            self.assertLess(self.events[end-1][0], self.events[end][0])
            self.assertEqual(packet["tick"], self.events[end-1][0])
            seq = end

    def burst(self, turn, tick):
        # Eight batches of thirteen cross the 128-event page boundary on
        # subsequent rounds. Two simultaneous submissions on each clock edge
        # force a one-tick offset. Arrival order differs from creation order.
        order = list(range(8))
        self.rng.shuffle(order)
        delayed = []
        for index, batch in enumerate(order):
            if index % 2 == 0:
                self.now += .5
            seat = (batch + turn) % len(self.seats)
            namespace = turn * 1000 + batch * 100
            body = dict(batchId=f"b{turn}_{batch}", commands=[
                f"[1,{namespace + offset}]" for offset in range(13)
            ])
            self.send(seat, "poll", **body)  # drop the reply after commit
            when = tick + 25 * (1 + index // 2) + index % 2
            self.events.extend([when, seat, cmd] for cmd in body["commands"])
            delayed.append((seat, body))
        self.now += 1
        self.rng.shuffle(delayed)
        for seat, body in delayed:
            self.send(seat, "poll", **body)

    def messages(self, turn, sender):
        for private in (False, True):
            data = dict(id=f"m{turn}_{int(private)}", text=f"note {turn} {private}")
            if private:
                data["to"] = (sender + 1) % len(self.seats)
            self.send(sender, "chat", **data)
            self.send(sender, "chat", **data)
            self.chat.append(dict(seat=sender, **data))

    def outage(self, turn, offline, tick):
        # Start with identical heartbeats. One seat now vanishes for 9–18s.
        for seat in self.seats:
            self.send(seat, "poll", seq=len(self.events))
        periods = self.rng.randint(3, 6)
        for period in range(1, periods+1):
            self.now += 3
            for seat in self.seats:
                if seat != offline:
                    packet = self.send(seat, "poll", seq=len(self.events))
                    self.assertEqual(packet["tick"], tick + min(3 * period, 5) * 50)
                    self.assertEqual(packet["players"][offline]["online"], period == 1)
            if period == 2 and offline != 0:
                save = dict(id=f"s{turn}", name=f"Checkpoint {turn}", tick=tick + 250)
                self.send(0, "save", **save)  # ACK lost, process restarts
                self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
            if period == 3 and offline != 0:
                saved = self.send(0, "save", **save)["saves"]
                self.assertEqual(len(saved), 1)
                self.assertEqual(saved[0]["id"], save["id"])
                self.assertEqual(saved[0]["tick"], tick + 250)
                self.check_setup(saved[0])
                self.snapshots.append((save["id"], tick + 250, self.events.copy()))
        self.assertEqual(self.send(offline, "poll", seq=len(self.events))["tick"], tick + 250)
        self.now += 1
        for seat in self.seats:
            self.read_stream(seat, tick + 300)

    def restore(self, key, tick, events):
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        waiting = self.send(0, "load", id=key)
        self.room = waiting["room"]
        self.check_setup(waiting)
        self.assertEqual(waiting["chat"], [])
        test_rooms.RoomTests.multi(self, self.fifth, "join", 403, code=waiting["code"],
                                   version="2.3.170", maxRuleset=rooms.RULESET, multiSeats=4, playerSettings=1)
        for seat in reversed(self.seats[1:]):
            self.assertEqual(self.send(seat, "join", code=waiting["code"])["seat"], seat)
        self.send(0, "start", lobbyRevision=len(self.seats)-1)
        self.events = events
        for seat in self.seats:
            self.read_stream(seat, tick, restored=True)
        self.now += 1
        for seat in self.seats:
            self.read_stream(seat, tick + 50, restored=True)
        self.send(0, "leave")

    def series(self, index, humans, ai, size, supplies, skills, coop=False):
        self.rng = random.Random(13900 + index)
        self.seats = range(humans)
        self.events, self.chat, self.snapshots = [], [], []
        self.setup = dict(humans=humans, ai=ai, mapSize=size, supplies=supplies, skills=skills, coop=coop)
        game = self.send(0, "host", **self.setup)
        self.room, self.seed = game["room"], game["seed"]
        for seat in self.seats[1:]:
            self.send(seat, "join", code=game["code"])
        self.send(0, "start", lobbyRevision=humans-1)
        for turn, offline in enumerate(list(self.seats) * 2):
            self.burst(turn, turn * 450)
            self.messages(turn, offline)
            self.outage(turn, offline, turn * 450 + 150)
        self.send(0, "leave")
        # Every save replaced the one before. The last one can be loaded again and again.
        for _ in range(2):
            self.restore(*self.snapshots[-1])
        self.send(0, "delete", id=self.snapshots[-1][0])
        self.assertEqual(self.send(0, "saves")["saves"], [])

    def test_2_humans_0_ai(self):
        self.series(0, 2, 0, 3, [0, 40], [])

    def test_2_humans_1_ai(self):
        self.series(1, 2, 1, 4, [40, 0, 1], [0])

    def test_2_humans_2_ai(self):
        self.series(2, 2, 2, 5, [7, 17, 39, 25], [40, 1])

    def test_3_humans_0_ai(self):
        self.series(3, 3, 0, 5, [20, 20, 20], [])

    def test_3_humans_1_ai(self):
        self.series(4, 3, 1, 3, [1, 39, 40, 0], [27])

    def test_4_humans_0_ai(self):
        self.series(5, 4, 0, 4, [40, 30, 10, 0], [])

    def test_coop_4_humans_4_ai(self):
        self.series(7, 4, 4, 7, [40, 30, 10, 0, 5, 12, 23, 34], [0, 20, 40, 13], coop=True)

    def test_coop_3_humans_3_ai(self):
        self.series(6, 3, 3, 6, [40, 30, 10, 0, 5, 12], [0, 20, 40], coop=True)
