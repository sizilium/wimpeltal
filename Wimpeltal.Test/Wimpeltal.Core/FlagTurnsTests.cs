using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

// Rule 65: a house and the goods passing its flag take the free places in turn.
public partial class MilitaryPatrolTests
{
    static (Scenario S, Building Mine, Flag Flag) CrowdedMine(bool rules = true)
    {
        var s = new Scenario();
        s.Game.RulesV65 = rules;
        var mine = s.PlaceReady(28, 24, Works.CoalMine);
        s.LinkToCastle(mine);
        s.Advance(300, () => mine.HasSerf);
        var flag = s.Game.GetFlag(mine.FlagIndex);
        while (flag.FreeSlots > 0) Assert.IsTrue(flag.DropResource(Good.Stone, s.Castle.FlagIndex));
        return (s, mine, flag);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void HouseAndPassingGoodsTakeTurnsAtAFullFlag(bool rules)
    {
        var (s, _, flag) = CrowdedMine(rules);
        s.Game.RulesV74 = false;
        void Free()
        {
            Good good = Good.None; uint destination = 0;
            int slot = Enumerable.Range(0, Global.FLAG_MAX_RES_COUNT).First(i => flag.GetResourceAtSlot(i) != Good.None);
            flag.PickUpResource((uint)slot, ref good, ref destination);
        }
        flag.HouseGoodWaits();
        Free();
        Assert.AreEqual(rules, flag.HouseNext);
        Assert.IsTrue(flag.DropResource(Good.Coal, s.Castle.FlagIndex));
        flag.HouseGoodPlaced();
        flag.HouseGoodWaits();
        Free();
        Assert.IsFalse(flag.HouseNext, "The house was last, a passing good is next.");
        Assert.IsTrue(flag.DropResource(Good.Stone, s.Castle.FlagIndex));
        Free();
        Assert.AreEqual(rules, flag.HouseNext);
        Free();
        Assert.IsFalse(flag.HouseNext, "Two free places need no order.");
        s.Game.Close();
    }

    // Rule 74: no turns for a workshop. Its good goes before everything that passes.
    [TestMethod]
    public void AFinishedGoodAlwaysGoesFirst()
    {
        var (s, _, flag) = CrowdedMine();
        Good good = Good.None;
        uint destination = 0;
        for (int i = 0; i < 3; i++)
        {
            flag.HouseGoodWaits();
            Assert.IsTrue(flag.PickUpResource(0, ref good, ref destination));
            Assert.IsTrue(flag.HouseNext);
            Assert.IsTrue(flag.DropResource(Good.Coal, s.Castle.FlagIndex));
            flag.HouseGoodPlaced();
            Assert.IsFalse(flag.HouseNext);
        }
        s.Game.Close();
    }

    // A lumberjack rests while his logs lie around, and Jost does not advise a faster carrier towards a full flag.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ALumberjackRestsWhileHisLogsPileUp(bool rules)
    {
        var s = new Scenario();
        s.Game.RulesV74 = rules;
        var saw = s.PlaceReady(28, 24, Works.Sawmill);
        s.LinkToCastle(saw);
        var hut = s.PlaceReady(34, 24, Works.Lumberjack);
        s.LinkBuildings(saw, hut);
        s.Advance(600, () => hut.HasSerf);
        var (flag, next) = (s.Game.GetFlag(hut.FlagIndex), s.Game.GetFlag(saw.FlagIndex));
        Assert.IsFalse(flag.LogsPileUp());
        for (int i = 0; i < 3; i++) Assert.IsTrue(flag.DropResource(Good.Lumber, s.Castle.FlagIndex));
        Assert.AreEqual(rules, flag.LogsPileUp(), "Three logs at his own flag.");
        Good good = Good.None; uint destination = 0;
        for (int i = 0; i < 3; i++) flag.PickUpResource((uint)i, ref good, ref destination);
        Assert.IsFalse(flag.LogsPileUp());
        while (next.FreeSlots > 0) Assert.IsTrue(next.DropResource(Good.Stone, s.Castle.FlagIndex));
        Assert.IsFalse(flag.LogsPileUp(), "Other goods fill the next flag.");
        for (int i = 0; i < 4; i++) { next.PickUpResource((uint)i, ref good, ref destination); Assert.IsTrue(next.DropResource(Good.Lumber, s.Castle.FlagIndex)); }
        Assert.AreEqual(rules, flag.LogsPileUp(), "The next flag is full of logs.");
        s.Game.Close();
    }

    // A carrier who exchanges goods never frees a place. While the house waits he only fetches.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheCarrierComesWithEmptyHandsWhileTheHouseWaits(bool rules)
    {
        var (s, mine, flag) = CrowdedMine();
        s.Game.RulesV74 = rules;
        flag.Update();
        s.Advance(60, () => flag.HasOutgoingPickup(Direction.Right) || Enumerable.Range(0, 6).Any(d => flag.HasPath((Direction)d) && flag.HasOutgoingPickup((Direction)d)));
        while (flag.FreeSlots > 0) Assert.IsTrue(flag.DropResource(Good.Stone, s.Castle.FlagIndex));
        var road = Enumerable.Range(0, 6).Select(d => (Direction)d).First(d => flag.HasPath(d) && flag.HasOutgoingPickup(d));
        var gate = flag.GetOtherEndFlag(road);
        var back = flag.GetOtherEndDirection(road);
        Assert.IsFalse(gate.LeavesGoodFor(back, true), "Nobody waits.");
        flag.HouseGoodWaits();
        Assert.AreEqual(rules, gate.LeavesGoodFor(back, true));
        Assert.AreEqual(rules, gate.LeavesGoodFor(back, false), "He puts his load down where there is room.");
        while (gate.FreeSlots > 0) Assert.IsTrue(gate.DropResource(Good.Bread, mine.FlagIndex));
        Assert.IsFalse(gate.LeavesGoodFor(back, false), "Without room he exchanges, or the road would stop.");
        s.Game.Close();
    }

    // Both ends full, both houses waiting, one carrier and nobody to help him: the road must not stop.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ARoadBetweenTwoFullFlagsGoesOnWhileBothHousesWait(bool rules)
    {
        var s = new Scenario();
        s.Game.RulesV74 = rules;
        var near = s.PlaceReady(28, 24, Works.CoalMine);
        var far = s.PlaceReady(34, 24, Works.CoalMine);
        s.LinkToCastle(near); s.LinkBuildings(near, far);
        s.Advance(900, () => near.HasSerf && far.HasSerf);
        s.Advance(60);
        var (gate, end) = (s.Game.GetFlag(near.FlagIndex), s.Game.GetFlag(far.FlagIndex));
        while (end.FreeSlots > 0) Assert.IsTrue(end.DropResource(Good.Coal, s.Castle.FlagIndex));
        while (gate.FreeSlots > 0) Assert.IsTrue(gate.DropResource(Good.Bread, far.FlagIndex));
        int Count(Flag flag, Good good) => Enumerable.Range(0, 8).Count(i => flag.GetResourceAtSlot(i) == good);
        bool moved = false;
        s.Advance(600, () =>
        {
            gate.HouseGoodWaits();
            end.HouseGoodWaits();
            foreach (var kind in new[] { Serf.Type.Generic, Serf.Type.Transporter })
                for (int i = 0; i < 50 && s.Castle.Inventory.HasSerf(kind) && s.Castle.Inventory.CallOutSerf(kind) is { } idle; i++) s.Game.DeleteSerf(idle);
            return moved = Count(end, Good.Coal) <= 6;
        });
        Assert.IsTrue(moved);
        s.Game.Close();
    }

    [TestMethod]
    public void FlagTurnSurvivesSaveAndSnapshotAndEndsWithTheHouse()
    {
        var (s, _, flag) = CrowdedMine();
        flag.HouseGoodPlaced();
        flag.HouseGoodWaits();
        Assert.AreEqual(3u, flag.Turn);
        using var buffer = new MemoryStream();
        GameSave.Write(buffer, s.Game);
        buffer.Position = 0;
        var copy = HeadlessGame.Load(buffer);
        Assert.AreEqual(3u, copy.GetFlag(flag.Index).Turn);
        copy.Close();
        Assert.IsFalse(flag.RestoreTurn(4));
        flag.UnlinkBuilding();
        Assert.AreEqual(0u, flag.Turn);
        s.Game.Close();

        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, ruleset: 65);
        OnlineMatch host = Create(0), guest = Create(1);
        host.Apply(0, [1, host.Sites[0]]);
        host.Advance(100);
        var gate = host.Game.Flags.First(f => f.Index != 0);
        Assert.IsTrue(gate.RestoreTurn(3));
        string marked = host.Checksum();
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
        Assert.AreEqual(3u, guest.Game.GetFlag(gate.Index).Turn);
        Assert.AreEqual(marked, guest.Checksum());
        gate.RestoreTurn(0);
        Assert.AreNotEqual(marked, host.Checksum());
        host.Game.Close();
        guest.Game.Close();
    }

    [TestMethod]
    public void AdvisorExplainsAMegaJamOnlyWhenSeveralFlagsInARowAreFull()
    {
        var s = new Scenario();
        var last = s.PlaceReady(28, 24, Works.Residence);
        var middle = s.PlaceReady(32, 24, Works.Residence);
        var mine = s.PlaceReady(36, 24, Works.CoalMine);
        s.LinkToCastle(last);
        s.LinkBuildings(last, middle);
        s.LinkBuildings(middle, mine);
        s.Advance(300, () => mine.HasSerf);
        s.Castle.Inventory.SetCountOf(Good.Coal, 60);
        void Fill(Building b)
        {
            var flag = s.Game.GetFlag(b.FlagIndex);
            while (flag.FreeSlots > 0) Assert.IsTrue(flag.DropResource(Good.Coal, s.Castle.FlagIndex));
            flag.Update();
        }
        Fill(mine);
        Fill(middle);
        Assert.IsTrue(Advice(s).Any(h => h.Key == "pauseMine"));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "megaJam"));
        Fill(last);
        Assert.AreEqual(mine.Position, Advice(s).Single(h => h.Key == "megaJam").Position);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "pauseMine"));
        Assert.IsTrue(mine.SetMinePaused(true));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "megaJam"));
        s.Game.Close();
    }
}
