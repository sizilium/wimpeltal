"""Cooperative rooms use two equal teams and the same authenticated human seats."""

import json
import unittest

from Hosting import save_sync, test_parties, test_rooms


class CoopTests(unittest.TestCase):
    call = test_rooms.RoomTests.call
    setUp = test_parties.PartyTests.setUp
    register = test_parties.PartyTests.register

    def multi(self, player, action, status=200, **data):
        data.setdefault("maxRuleset", 14)
        data.setdefault("version", "2.3.169")
        return test_parties.PartyTests.multi(self, player, action, status, **data)

    def test_mine_order_requires_rule_33(self):
        from Hosting.rooms import valid_command
        for coop in (False, True):
            for order in ("[32,18,0,0]", "[32,18,451,1]"):
                self.assertTrue(valid_command(order, coop, 33))
                self.assertFalse(valid_command(order, coop, 32))
            for bad in ("[32,0,1,1]", "[32,1,1]", "[32,1,1,0,1]", "[32,1,1,2]", "[32,1,-1,0]"):
                self.assertFalse(valid_command(bad, coop, 33))

    def test_saved_match_takes_over_the_current_rules(self):
        def multi(player, action, status=200, **args):
            return self.multi(player, action, status, maxRuleset=31, **args)
        room = multi(self.host, "host", coop=True)
        self.room = room["room"]
        joined = multi(self.guest, "join", code=room["code"])
        multi(self.host, "start", lobbyRevision=joined["lobbyRevision"])
        self.now += 1
        multi(self.host, "poll", 400, batchId="a", commands=["[32,18,451,1]"])
        for bad in ("[33,35]", "[33,41]", "[33,43]", "[33,37,1]"):
            multi(self.host, "poll", 400, batchId="b", commands=[bad])
        multi(self.host, "poll", batchId="c", commands=["[33,39]"])
        multi(self.guest, "poll", batchId="d", commands=["[32,18,451,1]"])

    def test_paged_rejoin_keeps_original_delivery_cutoff(self):
        room = self.multi(self.host, "host", coop=True, humans=3, mapSize=6)
        self.room = room["room"]
        for player in self.people[1:3]:
            self.multi(player, "join", code=room["code"])
        self.multi(self.host, "start")
        for n in range(9):
            self.multi(self.host, "poll", batchId=str(n), commands=["[1,13]"] * 16)
        self.now += 0.5
        first = self.multi(self.guest, "poll")
        self.assertEqual((first["seq"], first["tick"]), (128, 8))
        last = self.multi(self.guest, "poll", seq=first["seq"])
        self.assertEqual((last["seq"], last["tick"]), (144, 25))
        self.assertEqual(first["replayUntil"], last["tick"])
        self.assertNotIn("replayUntil", last)

    def test_cached_roster_preserves_timeline_and_private_chat(self):
        room = self.multi(self.host, "host", coop=True, humans=3, mapSize=6)
        self.room = room["room"]
        for player in self.people[1:3]:
            self.multi(player, "join", code=room["code"])
        self.multi(self.host, "start")
        # A first poll, a different seat or an older browser always gets the full room.
        first = self.multi(self.host, "poll", roster="")
        tag = first["roster"]
        self.assertEqual(self.multi(self.guest, "poll", roster=tag)["seat"], 1)
        self.assertEqual(self.multi(self.host, "poll")["players"], first["players"])
        self.now += 1
        small = self.multi(self.host, "poll", roster=tag, speed=4)
        self.assertEqual(small, dict(delta=True, tick=50, seq=0, events=[], speed=4))
        self.assertLess(len(json.dumps(small)) * 4, len(json.dumps(first)))
        self.multi(self.guest, "chat", id="a", text="private", to=2)
        self.assertNotIn("chat", self.multi(self.host, "poll", roster=tag))
        self.multi(self.guest, "chat", id="b", text="visible", to=0)
        self.now += 1
        move = dict(roster=tag, batchId="test", commands=["[1,13]"])
        # Lost acknowledgement, same batch. Reconstruct the same snapshot as a full poll.
        self.multi(self.host, "poll", **move)
        again = self.multi(self.host, "poll", **move)
        self.assertTrue(again.pop("delta"))
        self.assertEqual(first | again, self.multi(self.host, "poll", roster=""))
        self.assertEqual(again["events"], [[250, 0, "[1,13]"]])
        self.assertEqual([m["text"] for m in again["chat"]], ["visible"])
        self.assertNotIn("chat", self.multi(self.host, "poll", roster=tag, lastChat="1:b"))
        self.call(self.guest, op="list", progress=dict(v=1, name="New", nameRev=1))
        changed = self.multi(self.host, "poll", roster=tag)
        self.assertEqual(changed["players"][1]["name"], "New")
        self.now += 6
        paused = self.multi(self.host, "poll", roster=changed["roster"])
        self.assertFalse(paused["players"][1]["online"])
        self.assertEqual(paused["speed"], 1)
        self.multi(self.guest, "poll")
        self.multi(self.other, "poll")
        resumed = self.multi(self.host, "poll", roster=paused["roster"])
        self.assertEqual(resumed["players"], changed["players"])
        self.multi(self.guest, "leave")
        self.assertEqual(self.multi(self.host, "poll", roster=resumed["roster"])["phase"], "closed")

    def test_compact_three_player_team(self):
        def request(action, status=200, **args):
            if action == "configure":
                args["lobbyRevision"] = request("poll")["lobbyRevision"]
            return self.multi(self.host, action, status, maxRuleset=33, **args)
        room = request("host", coop=True, humans=3)
        self.room = room["room"]
        self.assertEqual((room["mapSize"], room["ai"], room["ruleset"]), (5, 3, 33))
        request("configure", 400, mapSize=4)
        self.assertEqual(request("configure", mapSize=6)["mapSize"], 6)
        self.assertEqual(request("configure", skills=[10, 20, 30])["mapSize"], 6)
        self.assertEqual(request("configure", humans=4)["mapSize"], 7)
        self.assertEqual(request("configure", humans=3)["mapSize"], 5)

    def test_recruiting_and_knight_swaps_need_rule_39(self):
        from Hosting.rooms import valid_command
        for order, highest in ((35, 4), (36, 2)):
            for value in range(highest + 1):
                self.assertTrue(valid_command(f"[{order},{value}]", ruleset=39))
                self.assertFalse(valid_command(f"[{order},{value}]", ruleset=38))
            for bad in (f"[{order},{highest + 1}]", f"[{order},0,0]"):
                self.assertFalse(valid_command(bad, ruleset=39))

    def test_relieving_archers_needs_rule_56(self):
        from Hosting.rooms import valid_command
        for coop in (False, True):
            self.assertTrue(valid_command("[36,3]", coop, 56))
            self.assertFalse(valid_command("[36,3]", coop, 55))
            self.assertFalse(valid_command("[36,4]", coop, 56))

    def test_reserve_archers_need_rule_53(self):
        from Hosting.rooms import valid_command
        for coop in (False, True):
            for cmd in ("[38,0]", "[38,2]", "[38,23]"):
                self.assertTrue(valid_command(cmd, coop, 53))
                self.assertFalse(valid_command(cmd, coop, 52))
            for bad in ("[38,-1]", "[38,1,1]", "[38,2147483648]", "[38]"):
                self.assertFalse(valid_command(bad, coop, 53))

    def test_trade_partner_needs_coop_and_rule_39(self):
        from Hosting.rooms import valid_command
        self.assertTrue(valid_command("[37,3,383,1]", coop=True, ruleset=39))
        self.assertFalse(valid_command("[37,3,383,1]", coop=False, ruleset=39))
        self.assertFalse(valid_command("[37,3,383,1]", coop=True, ruleset=38))
        for bad in ("[37,3,383,8]", "[37,0,383,1]", "[37,3,383]"):
            self.assertFalse(valid_command(bad, coop=True, ruleset=39))

    def test_attack_accepts_optional_archers_from_rule_56(self):
        from Hosting.rooms import valid_command
        for coop in (False, True):
            self.assertTrue(valid_command("[11,75,1,3]", coop, 55))
            for order in ("[11,75,1,3,0]", "[11,75,1,3,1,17]"):
                self.assertTrue(valid_command(order, coop, 56))
                self.assertFalse(valid_command(order, coop, 55))
            self.assertFalse(valid_command("[11,75,1,3,1]", coop, 56))
            self.assertFalse(valid_command("[11,75,1,1,2,17,25]", coop, 56))

    def test_castle_zero_can_refuse_and_share_goods(self):
        from Hosting.rooms import valid_command
        for coop in (False, True):
            self.assertTrue(valid_command("[34,0,12,1]", coop, 38))
            self.assertFalse(valid_command("[34,0,12,2]", coop, 55))
            self.assertTrue(valid_command("[34,0,12,2]", coop, 56))
            for bad in ("[34,0,12,3]", "[34,0,32,2]", "[34,-1,12,2]", "[34,0,12]"):
                self.assertFalse(valid_command(bad, coop, 56))

    def test_bridge_order_requires_new_rules_and_valid_bank(self):
        from Hosting.rooms import valid_command
        order = "[31,575,2,961,1,1,0]"
        self.assertTrue(valid_command(order, ruleset=31))
        self.assertFalse(valid_command(order, ruleset=30))
        for bad in ("[31,575,2,961,1]", "[31,575,6,961,1,1,0]", "[31,575,2,961,0,1,0]", "[31,575,2,961,1,6]"):
            self.assertFalse(valid_command(bad, ruleset=31))
        for cmd in ("[30,2772,2,0,2]", "[30,3028,5,1,3]"):
            self.assertTrue(valid_command(cmd, ruleset=28))
            self.assertFalse(valid_command(cmd, ruleset=27))
        for cmd in ("[30,1,1,0]", "[30,1,6,0,2]", "[30,1,1,2,2]", "[30,1,1,0,0]"):
            self.assertFalse(valid_command(cmd, ruleset=28))

    def test_shared_speed_and_offline_cutoff(self):
        room = self.multi(self.host, "host", coop=True)
        self.room = room["room"]
        self.multi(self.guest, "join", code=room["code"])
        self.multi(self.host, "start")
        for bad in [2, 8, True, False, "4"]:
            self.multi(self.guest, "poll", 400, speed=bad)
        self.now += 1
        self.assertEqual(self.multi(self.guest, "poll", speed=4)["tick"], 50)
        self.now += 1
        saved = self.multi(self.host, "save", id="fast", name="Fast")["saves"][0]
        self.assertEqual(saved["tick"], 250)
        self.now += 1
        state = self.multi(self.host, "poll")
        self.assertEqual((state["tick"], state["speed"]), (450, 4))
        self.assertEqual(self.multi(self.host, "poll", speed=1)["tick"], 450)
        self.now += 1
        self.assertEqual(self.multi(self.guest, "poll", speed=4)["tick"], 500)
        self.now += 20
        state = self.multi(self.host, "poll")
        self.assertEqual((state["tick"], state["speed"]), (1300, 1))
        self.assertEqual(self.multi(self.guest, "poll")["tick"], 1300)
        self.now += 1
        self.assertEqual(self.multi(self.host, "poll")["tick"], 1350)
        self.multi(self.host, "leave")
        self.room = self.multi(self.host, "load", id="fast")["room"]
        loaded = self.multi(self.host, "poll")
        self.assertEqual(loaded["speed"], 1)

    def test_classic_speed_is_fixed(self):
        room = self.multi(self.host, "host", coop=False)
        self.room = room["room"]
        self.multi(self.guest, "join", code=room["code"])
        self.multi(self.host, "start")
        self.multi(self.host, "poll", 400, speed=4)
        self.now += 1
        self.assertEqual(self.multi(self.guest, "poll")["tick"], 50)

    def test_everybody_can_pause_and_go_on(self):
        for coop in (False, True):
            room = self.multi(self.host, "host", coop=coop)
            self.room = room["room"]
            self.multi(self.guest, "join", code=room["code"])
            self.multi(self.host, "start")
            self.now += 1
            held = self.multi(self.guest, "poll", speed=0)
            self.assertEqual((held["tick"], held["speed"]), (50, 0))
            for _ in range(4):
                self.now += 2
                self.assertEqual(self.multi(self.host, "poll")["tick"], 50)
                self.assertEqual(self.multi(self.guest, "poll")["speed"], 0)
            # An order given meanwhile waits, and a dropped device does not end the pause.
            self.assertEqual(self.multi(self.host, "poll", commands=["[1,7]"], batchId="x")["events"], [])
            self.now += 20
            self.assertEqual(self.multi(self.host, "poll")["speed"], 0)
            self.assertEqual(self.multi(self.guest, "poll")["tick"], 50)
            self.now += 1
            self.assertEqual(self.multi(self.host, "poll", speed=1)["tick"], 50)
            self.multi(self.guest, "poll")
            self.now += 1
            state = self.multi(self.guest, "poll")
            self.assertEqual(state["tick"], 100)
            self.assertEqual(state["events"], [[51, 0, "[1,7]"]])
            self.multi(self.host, "leave")

    def test_archery_orders(self):
        from Hosting.rooms import valid_command
        for coop in (False, True):
            self.assertTrue(valid_command("[2,5,30]", coop, 15))
            self.assertFalse(valid_command("[2,5,30]", coop, 14))
            for op in range(3):
                command = f"[29,5,80,{op}]"
                self.assertTrue(valid_command(command, coop, 15))
                self.assertFalse(valid_command(command, coop, 14))
            for command in ("[29,0,80,0]", "[29,5,80,3]", "[29,5,0]", "[29,5,80,1,2]"):
                self.assertFalse(valid_command(command, coop, 15))

    def test_rival_rules_are_fixed_when_the_room_opens(self):
        for rule in range(54, 72):
            self.now += 61  # Each room gets its own join rate-limit window.
            room = self.multi(self.host, "host", coop=True, maxRuleset=rule)
            self.room = room["room"]
            self.assertEqual(room["ruleset"], rule)
            if rule >= 55:
                self.multi(self.guest, "join", 409, maxRuleset=rule - 1, code=room["code"])
            joined = self.multi(self.guest, "join", maxRuleset=72, code=room["code"])
            self.assertEqual(joined["ruleset"], rule)
            self.multi(self.host, "leave", maxRuleset=72)

    def test_59_options_persist_and_follow_ai_seats(self):
        options = dict(rivers=2, victory=1, tribock=True, characters=[20, 7], faces=[3, 4])
        for invalid in [dict(rivers=3), dict(victory=False), dict(tribock=False),
                        dict(faces=[4, 4]), dict(characters=[15, 8])]:
            self.multi(self.host, "host", 400, coop=True, maxRuleset=61, **(options | invalid))
        room = self.multi(self.host, "host", coop=True, maxRuleset=61, **options)
        self.room = room["room"]
        for key, value in options.items():
            self.assertEqual(room[key], value)
        grown = self.multi(self.host, "configure", humans=3, ai=3, coop=True, maxRuleset=61, lobbyRevision=room['lobbyRevision'])
        self.assertEqual(grown["characters"], [20, 7, 0])
        self.assertEqual(grown["faces"][:2], [3, 4])
        self.assertEqual(len(set(grown["faces"])), 3)
        off = self.multi(self.host, "configure", tribock=False, maxRuleset=61, lobbyRevision=grown['lobbyRevision'])
        self.assertEqual(off["characters"], [0, 7, 0])
        self.assertEqual((off["victory"], off["rivers"]), (1, 2))

    def test_72_island_is_the_choice_of_the_host(self):
        for invalid in (2, -1, True, "1", None):
            self.multi(self.host, "host", 400, coop=True, maxRuleset=72, island=invalid)
        room = self.multi(self.host, "host", coop=True, maxRuleset=72)
        self.room = room["room"]
        self.assertEqual(room["island"], 0)
        chosen = self.multi(self.host, "configure", island=1, maxRuleset=72, lobbyRevision=room["lobbyRevision"])
        self.assertEqual(chosen["island"], 1)
        # Every other choice keeps it, and the guest sees it.
        grown = self.multi(self.host, "configure", humans=3, ai=3, coop=True, maxRuleset=72, lobbyRevision=chosen["lobbyRevision"])
        self.assertEqual(grown["island"], 1)
        joined = self.multi(self.guest, "join", maxRuleset=72, code=room["code"])
        self.assertEqual(joined["island"], 1)

    def test_73_offers_several_islands(self):
        self.multi(self.host, "host", 400, coop=True, maxRuleset=73, island=3)
        room = self.multi(self.host, "host", coop=True, maxRuleset=73, island=2)
        self.room = room["room"]
        self.assertEqual(room["island"], 2)

    def test_76_offers_the_island_with_ships(self):
        self.multi(self.host, "host", 400, coop=True, maxRuleset=76, island=4)
        room = self.multi(self.host, "host", coop=True, maxRuleset=76, island=3)
        self.room = room["room"]
        self.assertEqual(room["island"], 3)

    def test_76_harbour_guard_order(self):
        valid = save_sync.rooms.valid_command
        for raw, ok in (("[40,7,5,35,6]", True), ("[40,7,5,35,7]", False), ("[40,7,5,36,0]", False), ("[40,7,5,33,17]", True)):
            self.assertEqual(valid(raw, ruleset=76), ok)

    def test_older_rooms_have_no_island(self):
        room = self.multi(self.host, "host", coop=True, maxRuleset=71, island=1)
        self.room = room["room"]
        self.assertNotIn("island", room)

    def test_capabilities_and_limits(self):
        _, features = self.service.handle(dict(REQUEST_METHOD="GET", QUERY_STRING="providers"))
        self.assertEqual((features["multiSeats"], features["coopSeats"], features["maxRuleset"]), (4, 8, save_sync.rooms.RULESET))
        for bad in [dict(coop=1), dict(coop="true"), dict(coop=None), dict(humans=1),
                    dict(humans=5), dict(humans=4, mapSize=6), dict(humans=4, ai=3), dict(ai=1), dict(ai=3), dict(mapSize=4), dict(mapSize=7),
                    dict(humans=3, mapSize=5), dict(humans=3, ai=2),
                    dict(humans=3, skills=[0, 1]), dict(humans=3, supplies=[0]*5)]:
            self.multi(self.host, "host", 400, **{"coop": True, **bad})
        self.multi(self.host, "host", 409, coop=True, maxRuleset=10)
        old = self.multi(self.host, "host", maxRuleset=10)
        self.room = old["room"]
        self.multi(self.host, "configure", 409, coop=True)
        self.multi(self.host, "leave")
        new = self.multi(self.host, "host", coop=True)
        self.room = new["room"]
        self.assertEqual((new["humans"], new["ai"], new["mapSize"]), (2, 2, 5))
        self.multi(self.guest, "join", 409, maxRuleset=10, code=new["code"])
        self.multi(self.guest, "join", 409, maxRuleset=11, code=new["code"])
        self.multi(self.guest, "join", 409, maxRuleset=12, code=new["code"])
        self.multi(self.guest, "join", code=new["code"])
        self.multi(self.guest, "configure", 403, coop=False)
        self.multi(self.host, "configure", 400, ai=1)
        self.multi(self.host, "configure", 400, mapSize=4)
        self.multi(self.host, "configure", 400, coop=0)
        self.multi(self.host, "configure", mapSize=6)
        classic = self.multi(self.host, "configure", coop=False)
        self.assertEqual((classic["ai"], classic["mapSize"]), (2, 5))
        self.assertFalse(classic["coop"])
        self.multi(self.host, "configure", 400, mapSize=6)
        self.multi(self.host, "start")
        for cmd in ("[2,17,29]", "[26,1,17,2,22,7]"):
            self.multi(self.host, "poll", 400, batchId="bad", commands=[cmd])

    def test_large_team_requires_updated_clients(self):
        self.multi(self.host, "host", 409, coop=True, humans=4, maxRuleset=13)
        room = self.multi(self.host, "host", coop=True, humans=4, maxRuleset=14)
        self.room = room["room"]
        self.assertEqual((room["humans"], room["ai"], room["mapSize"], room["ruleset"]), (4, 4, 7, 14))
        self.multi(self.guest, "join", 409, maxRuleset=13, code=room["code"])
        for n in (3, 2, 4):
            room = self.multi(self.host, "configure", humans=n, maxRuleset=14)
            self.assertEqual((room["ai"], room["mapSize"]), (n, n+3))

    def test_switch_with_occupied_seats(self):
        room = self.multi(self.host, "host", humans=4, supplies=[1, 2, 3, 4])
        self.room = room["room"]
        for player in self.people[1:]:
            self.multi(player, "join", code=room["code"])
        full = self.multi(self.host, "configure", coop=True)
        self.assertEqual((full["humans"], full["ai"], full["mapSize"], full["supplies"]),
                         (4, 4, 7, [1, 2, 3, 4, 20, 20, 20, 20]))
        self.multi(self.host, "configure", 409, coop=True, humans=3)
        self.multi(self.guest, "leave")
        coop = self.multi(self.host, "configure", coop=True, humans=3)
        self.assertEqual((coop["mapSize"], coop["ai"], coop["supplies"]), (6, 3, [1, 3, 4, 20, 20, 20]))
        self.multi(self.host, "configure", skills=[1, 2, 3], supplies=[1, 3, 4, 5, 6, 7])
        self.multi(self.host, "configure", 409, humans=2)
        self.multi(self.fourth, "leave")
        small = self.multi(self.host, "configure", humans=2)
        self.assertEqual(small["mapSize"], 5)
        self.assertEqual((small["ai"], small["supplies"], small["skills"]), (2, [1, 3, 5, 6], [1, 2]))
        self.multi(self.host, "configure", mapSize=6)
        self.assertEqual(self.multi(self.host, "configure", skills=[20, 35])["mapSize"], 6)
        self.multi(self.host, "configure", mapSize=5)
        # A mode change alone also invalidates a concurrent start.
        classic = self.multi(self.host, "configure", coop=False)
        changed = self.multi(self.host, "configure", coop=True)
        self.assertEqual(changed["lobbyRevision"], classic["lobbyRevision"] + 1)
        self.multi(self.host, "start", 409, lobbyRevision=classic["lobbyRevision"])
        self.assertIs(self.multi(self.host, "start")["coop"], True)

    def test_repeat_is_only_accepted_in_new_coop_rooms(self):
        for coop, rules in [(True, 11), (False, 12)]:
            room = self.multi(self.host, "host", coop=coop, maxRuleset=rules)
            self.room = room["room"]
            self.multi(self.guest, "join", code=room["code"], maxRuleset=rules)
            self.multi(self.host, "start", maxRuleset=rules)
            for cmd in ["[27,1,17,2,22,7]", "[28,1,17]"]:
                self.multi(self.guest, "poll", 400, batchId="invalid", commands=[cmd], maxRuleset=rules)
            if coop:
                self.multi(self.guest, "poll", batchId="old", commands=["[26,1,17,2,22,7]"], maxRuleset=rules)
            self.multi(self.host, "leave", maxRuleset=rules)
            self.room = None

    def test_trade_and_restore(self):
        config = dict(coop=True, humans=3, ai=3, mapSize=6, supplies=[0, 1, 2, 3, 4, 40], skills=[0, 20, 40])
        room = self.multi(self.host, "host", **config)
        self.room = room["room"]
        for player in self.people[1:3]:
            self.multi(player, "join", code=room["code"])
        self.multi(self.fourth, "join", 409, code=room["code"])
        self.multi(self.host, "start")
        self.multi(self.host, "configure", 409, coop=False)
        for bad in ["[26,1,17,2,22]", "[26,1,17,2,22,1,2,3,4,5,6,7]", "[26,1,17,2,22,8]",
                    "[26,1,17,2,22,9,20]", "[26,1,17,2,22,27]", "[26,1,17,2,22,256]",
                    "[27,1,17,2,22]", "[27,1,17,2,22,1,2,3,4,5,6,7]", "[28,1]", "[28,1,17,7]"]:
            self.multi(self.guest, "poll", 400, batchId="bad", commands=["[2,17,29]", bad])
        self.now += 1
        commands = ["[2,17,29]", "[26,1,17,2,22,0]", "[26,1,17,2,22,7,7,9,24,25,26]",
                    "[27,1,17,2,22,7,9]", "[28,1,17]"]
        for _ in range(2):
            self.multi(self.other, "poll", batchId="trade", commands=commands)
        saved = self.multi(self.host, "save", id="s", name="team")["saves"][0]
        self.assertEqual({k: saved[k] for k in config}, config)
        self.multi(self.host, "leave")
        self.service = save_sync.Service(self.path, test_rooms.ORIGIN)
        self.multi(self.host, "load", 409, id="s", maxRuleset=10)
        loaded = self.multi(self.host, "load", id="s", coop=False)
        self.room = loaded["room"]
        self.multi(self.host, "configure", 409, coop=False)
        self.multi(self.fourth, "join", 403, code=loaded["code"])
        for seat in (2, 1):
            self.assertEqual(self.multi(self.people[seat], "join", code=loaded["code"])["seat"], seat)
        start = self.multi(self.host, "start")
        self.assertEqual({k: start[k] for k in config}, config)
        self.assertEqual(start["events"], [[50, 2, cmd] for cmd in commands])
        self.assertTrue(self.multi(self.host, "save", id="t", name="again")["saves"][0]["coop"])
