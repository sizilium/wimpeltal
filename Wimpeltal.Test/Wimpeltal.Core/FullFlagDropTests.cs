using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;
using System.Reflection;
using Wimpeltal;

namespace Wimpeltal.Test;

/// <summary>The flag in front of a house can fill up while the porter is already stepping out.</summary>
[TestClass, DoNotParallelize]
public class FullFlagDropTests
{
    [TestMethod]
    public void PorterCarriesTheLoadBackWhenTheFlagFilledUp()
    {
        var match = OnlineMatch.Create(0, "8667715887436237", null, null, 2, 2, 3, [30, 30, 30, 30], [35, 35], 71, false, 1, 1, true, [1, 2], [4, 5]);
        for (int seat = 0; seat < 2; seat++) match.Apply(seat, [1, match.Sites[seat]]);
        var drop = typeof(Serf).GetMethod("HandleSerfDropResourceOutState", BindingFlags.NonPublic | BindingFlags.Instance);
        int seen = 0;
        for (int tick = 0; tick < 60000 && seen < 3; tick++)
        {
            match.Advance(1);
            foreach (var porter in match.Game.Serfs.Where(s => s.SerfState == Serf.State.DropResourceOut).ToList())
            {
                var flag = match.Game.GetFlagAtPosition(porter.Position);
                if (flag?.Building?.Inventory is not { } store) continue;
                var load = porter.GetHeldResource(out _);
                while (flag.DropResource(Resource.Type.Stone, 0)) { }
                uint stock = store.GetCountOf(load), gold = match.Game.GoldTotal;
                drop.Invoke(porter, null);
                Assert.AreEqual(stock + 1, store.GetCountOf(load));
                Assert.AreEqual(gold, match.Game.GoldTotal);
                Assert.AreEqual(Serf.State.ReadyToEnter, porter.SerfState);
                seen++;
            }
        }
        Assert.AreEqual(3, seen);
        match.Advance(5000);
    }
}
