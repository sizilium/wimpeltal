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
