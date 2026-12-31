"""Play confirmed service commands through the C# engine at different delivery cadences."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from Hosting import test_party_stress, save_sync, test_rooms


def run(args, humans, ai, size, seed, coop=False, trade=False, ruleset=13, bridge=False):
    service = test_party_stress.PartyStressTests()
    service.setUp()
    try:
        seats = range(humans)
        send = service.send
        planning = trade and ruleset >= 12
        config = dict(humans=humans, ai=ai, mapSize=size, coop=coop,
                      supplies=[0, 40, 12, 27, 10, 22, 15, 36][:humans+ai], skills=[40, 0, 30, 25][:ai])
        if trade:
            config.update(supplies=[20] * 4, skills=[30, 30])
        # Fix the map only. Profiles, room keys and invite codes remain ephemeral.
        import secrets
        original = secrets.choice
        digits = iter(seed)
        with patch.object(secrets, "choice", lambda pool: next(digits) if pool == "12345678" else original(pool)):
            # Negotiate a legacy room through the public API, then use current
            # clients throughout, including when loading that room's saves.
            initial = test_rooms.RoomTests.multi(
                service, service.people[0], "host", version="2.3.170", maxRuleset=ruleset,
                multiSeats=4, playerSettings=1, **config)
        service.room = initial["room"]
        for i in seats[1:]:
            send(i, "join", code=initial["code"])
        send(0, "start", lobbyRevision=humans-1)

        def replay(player, chunk):
            events = []
            while True:
                page = send(player, "poll", seq=len(events))
                service.assertEqual(page["seat"], player)
                service.assertEqual(page["seq"], len(events) + len(page["events"]))
                events.extend(page["events"])
                if not page["events"]:
                    break
            body = {k: page[k] for k in (*config, "seat", "seed", "tick", "ruleset")}
            service.assertEqual(body["ruleset"], ruleset)
            service.assertEqual({k: body[k] for k in config}, config)
            body.update(chunk=chunk, events=events)
            result = subprocess.run([args.dotnet, args.dll, "online-replay"],
                                    input=json.dumps(body), text=True, stdout=subprocess.PIPE, check=True)
            state = json.loads(result.stdout)
            service.assertEqual(state["applied"], len(events))
            service.assertEqual(state["coop"], coop)
            service.assertEqual(len(state["players"]), humans + ai)
            return state

        def save_and_reload(key, tick):
            checkpoint = dict(id=key, name=key, tick=tick)
            send(0, "save", **checkpoint)
            service.service = save_sync.Service(service.path, test_rooms.ORIGIN)
            saves = send(0, "save", **checkpoint)["saves"]  # lost acknowledgement
            saved, = [s for s in saves if s["id"] == key]
            service.assertEqual((saved["tick"], saved["ruleset"]), (tick, ruleset))
            before = replay(0, 1)
            service.assertEqual(before["tick"], tick)
            send(0, "leave")
            loaded = send(0, "load", id=key)
            service.room = loaded["room"]
            for seat in reversed(seats[1:]):
                send(seat, "join", code=loaded["code"])
            restored = send(0, "start", lobbyRevision=humans-1)
            service.assertEqual(restored["chat"], [])
            for seat in seats:
                service.assertEqual(replay(seat, (200, 7, 5000, 23)[seat]), before)
            return before

        def check_stock_including_refund(trade_state, expected_stock):
            # The next plank may already be on the road when the stop is
            # confirmed. Only a physical unit in the sender's network counts.
            actual = [row[:] for row in trade_state["stock"]]
            returning = trade_state["inTransit"][0][7]
            service.assertIn(returning, (0, 1) if planning else (0,))
            actual[0][7] += returning
            service.assertEqual(actual, expected_stock)

        if bridge:
            # Legal setup for a supplied river bank on seed 2576638844855422.
            # The guest owns the castle flag (1) and the supply bank (2).
            setup = ["[1,446]"]
            if ruleset < 31:
                setup.append("[4,575,2,1,0]")
            send(1, "poll", batchId="banks", commands=setup)
            order = "[31,575,2,961,1,1,0]" if ruleset >= 31 else "[30,705,2,0,2]"
            for _ in range(2):
                send(1, "poll", batchId="bridge", commands=[order])
            for step in range(1, 66):
                service.now += 4
                for seat in seats:
                    send(seat, "poll", seq=0)
                # Two planks from rule 57 can finish this crossing before tick 2000.
                if step == (7 if ruleset >= 57 else 10):
                    state = save_and_reload("building", step * 200)
                    service.assertEqual(len(state["bridges"]), 1)
                    service.assertGreater(state["bridges"][0]["progress"], 0)
                    service.assertLess(state["bridges"][0]["progress"], 100)
            state = save_and_reload("crossing", 13000)
            span, = state["bridges"]
            service.assertEqual((span["start"], span["owner"], span["progress"]), (705, 1, 100))
            send(1, "poll", batchId="remove", commands=["[30,705,2,1,2]"])
            service.now += 2
            service.assertEqual(save_and_reload("bank", 13100)["bridges"], [])
            print("Coop bridge built by guest, restored during and after construction, then removed.", flush=True)
            return

        sites = replay(0, 1)["sites"]
        for i in seats:
            send(i, "poll", batchId="found", commands=[f"[1,{sites[i]}]"])
        if trade:
            # Legal sites and land roads on this seed, as in CoopTradeTests.
            # Found both castles first, then use the stalls' assigned indices.
            service.assertEqual(sites, [126, 2567])
            send(0, "poll", batchId="build", commands=["[2,383,29]", "[4,255,0,1,2]"])
            send(1, "poll", batchId="build", commands=["[2,2697,29]", "[4,2696,0,1,0]"])
        expected = humans * 61 + (5 if trade else 0) + (2 if planning else 0)
        ship = 124 if planning else 149
        # Simulate ten minutes, several seats delivering commands at the same clock edge.
        for step in range(1, 151):
            if trade and step == ship:
                stock = replay(0, 200)["trade"]["stock"]
            service.now += 4
            if trade and step == ship:
                command = 27 if planning else 26
                for _ in range(2):  # Drop the acknowledgement of the six planks.
                    send(0, "poll", batchId="ship", commands=[f"[{command},3,383,4,2697,7,7,7,7,7,7]"])
            if planning and step == 148:
                # The first load is walking. Cancel only future loads, then
                # send a stone back on the visitor after the local porter arrives.
                for _ in range(2):
                    send(0, "poll", batchId="stop", commands=["[28,3,383]"])
                    send(1, "poll", batchId="back", commands=["[26,4,2697,3,383,9]"])
            for i in seats:
                if step % 5:
                    send(i, "poll", seq=0)
                    continue
                order = dict(batchId=f"cmd{step}", commands=[
                    f"[20,{(step+i) % (3 if ruleset >= 42 else 2)}]", f"[23,{i},{step*200+i}]"])
                if ruleset >= 53 and step == 20:
                    order["commands"].append(f"[38,{1 + i % 2}]")
                    expected += 1
                send(i, "poll", **order)
                send(i, "poll", **order)  # lost acknowledgement
            if planning and step == 132:
                loading = save_and_reload("loading", 26400)["trade"]
                service.assertEqual(loading["cargo"], [])
                order, = loading["orders"]
                service.assertTrue(order["repeat"])
                service.assertEqual(order["goods"], [7] * 6)
                service.assertGreater(order["inTransit"], 0)
                service.assertGreater(order["received"], 0)
                service.assertEqual(loading["inTransit"][0][7], order["inTransit"])
                service.assertEqual(stock[0][7] - loading["stock"][0][7], order["inTransit"] + order["received"])
        send(0, "chat", id="note", text="ready", to=humans-1)
        # Catch up from zero during the outage, following real server cursors.
        cursors = [0] * humans
        for _ in range(3):
            service.now += 3
            for i in seats[:-1]:
                page = send(i, "poll", seq=cursors[i])
                service.assertEqual(page["seq"], cursors[i] + len(page["events"]))
                cursors[i] = page["seq"]
        service.assertEqual(page["seq"], expected)
        service.assertEqual(page["tick"], 30250)
        service.assertFalse(page["players"][-1]["online"])
        before = save_and_reload("freeze", page["tick"])
        service.assertEqual(before["applied"], expected)
        service.assertTrue(all(p["HasCastle"] for p in before["players"]))
        if trade:
            service.assertEqual(before["trade"]["trips"], [dict(id=1, owner=0, backhaul=False, goods=[7] * 6)])
            stock[0][7] -= 6
            if planning:
                stock[1][9] -= 1
                order, = before["trade"]["orders"]
                service.assertEqual((order["owner"], order["recipient"], order["repeat"]), (1, 0, False))
                service.assertEqual(order["goods"], [9])
            check_stock_including_refund(before["trade"], stock)
            stock[1][7] += 6
            for step in range(1, 31):
                service.now += 4
                for seat in seats:
                    send(seat, "poll", seq=expected)
                if planning and step == 5:
                    back = save_and_reload("backhaul", 31250)["trade"]
                    service.assertEqual(back["orders"], [])
                    service.assertEqual(back["trips"], [dict(id=1, owner=0, backhaul=True, goods=[9])])
                    check_stock_including_refund(back, stock)
                    stock[0][9] += 1
            result = replay(0, 77)
            service.assertEqual(result, replay(1, 1000))
            service.assertEqual(result["trade"]["cargo"], [])
            service.assertEqual(result["trade"]["orders"], [])
            service.assertEqual(result["trade"]["inTransit"][0][7], 0)
            service.assertEqual(result["trade"]["stock"], stock)
            print(f"Rule {ruleset}: six planks delivered once" + (", one stone returned." if planning else "."), flush=True)
        print("coop" if coop else "classic", humans, ai, size, before["tick"], before["applied"], before["hash"], flush=True)
    finally:
        service.doCleanups()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dll")
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    for humans, ai, size in [(2,0,3), (2,1,4), (2,2,5), (3,0,5), (3,1,3), (4,0,4)]:
        run(args, humans, ai, size, "8667715887436237")
    for ruleset in (29, 30, 31, *range(43, 58)):
        run(args, 2, 2, 5, "2576638844855422", coop=True, ruleset=ruleset, bridge=True)
    for ruleset in (11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33):
        run(args, 2, 2, 5, "8667715887436237", coop=True, trade=True, ruleset=ruleset)
    for ruleset in range(32, 58):
        run(args, 3, 3, 5, "8667715887436237", coop=True, ruleset=ruleset)
    run(args, 4, 4, 7, "8667715887436237", coop=True, ruleset=14)
    for humans, size in [(2, 6), (3, 6)]:
        run(args, humans, humans, size, "8667715887436237", coop=True)
