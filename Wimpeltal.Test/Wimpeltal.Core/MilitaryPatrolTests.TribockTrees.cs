using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false, true)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(true, false)]
    public void TribockClearsTreesInOrderAndReturnsWithTimber(bool stop, bool current)
    {
        var s = new Scenario();
        Game loaded = null;
        try
        {
            s.Game.RulesV64 = current;
            var limit = current ? 1 : 2;
            var t = SiegeAlarmCrew(s);
            var map = s.Map;
            uint[] trees = [map.Position(33,25),map.Position(32,27),map.Position(30,24),map.Position(33,23)];
            for (int i=0;i<trees.Length;i++)
                map.SetObject(trees[i],i%2==0 ? Map.Object.Tree0 : Map.Object.Pine0,-1);
            if (current && !stop && Environment.GetEnvironmentVariable("WIMPELTAL_TREE_SCENE") is { Length: > 0 } path)
            {
                s.Game.SetSpeed(1);
                using var file = new MemoryStream();
                GameSave.Write(file,s.Game);
                File.WriteAllBytes(path,file.ToArray());
                s.Game.SetSpeed(10);
            }
            bool Order(uint tile) => s.Game.SiegeOrder(s.Defender,17,t.Index,tile);
            s.Game.RulesV63=false;
            Assert.IsFalse(Order(trees[0]));
            s.Game.RulesV63=true;
            Assert.IsFalse(Order(Global.INVALID_MAPPOS));
            Assert.IsFalse(Order(t.Position));
            Assert.IsFalse(s.Game.SiegeOrder(s.Invader,17,t.Index,trees[0]));
            Assert.IsTrue(Order(trees[0]));
            Assert.IsFalse(Order(trees[0]));
            Assert.IsTrue(Order(trees[1]));
            Assert.IsTrue(Order(trees[2]));
            Assert.IsTrue(Order(trees[3]));
            Assert.IsTrue(Order(trees[3])); // tap a waiting tree again
            Assert.IsFalse(t.TreeQueue.Contains(trees[3]));
            Assert.IsFalse(t.StartRoute(map.Position(29,25)));
            s.Advance(12,()=>t.ActiveCutters==limit);
            Assert.AreEqual(limit,t.ActiveCutters,PartyStatus(s));
            CollectionAssert.AreEquivalent(trees[..limit],t.ActiveTrees.ToArray());
            CollectionAssert.AreEqual(trees[limit..3],t.TreeQueue);
            if (stop)
            {
                Assert.IsTrue(t.CanStopCutting);
                Assert.IsTrue(s.Game.SiegeOrder(s.Defender,18,t.Index,0));
                Assert.IsFalse(t.CanStopCutting);
                Assert.AreEqual(0,t.TreeQueue.Count);
                s.Advance(120,()=>!t.CuttingTrees);
                Assert.IsFalse(t.CuttingTrees,PartyStatus(s));
                Assert.AreEqual(Map.Object.Tree0,map.GetObject(trees[2]));
                Assert.IsTrue(t.StartRoute(map.Position(29,25)));
                return;
            }

            s.Advance(50,()=>s.Game.Serfs.Any(k=>k.SerfState==Serf.State.Logging));
            Assert.IsTrue(s.Game.Serfs.Any(k=>k.SerfState==Serf.State.Logging),PartyStatus(s));
            loaded=ReloadGame(s.Game);
            var wagon=loaded.Tribocks.Single();
            CollectionAssert.AreEqual(trees[limit..3],wagon.TreeQueue);
            Assert.AreEqual(limit,wagon.ActiveCutters);
            loaded.Resume();
            loaded.SetSpeed(10);
            bool carried=false,ground=false;
            for (int i=0;i<4000 && wagon.CuttingTrees;i++)
            {
                loaded.Update();
                Assert.IsTrue(wagon.ActiveCutters <= limit);
                Assert.IsTrue(loaded.Serfs.Count(k=>k.SerfState==Serf.State.Logging && k.SiegeTask!=null) <= 2);
                carried |= loaded.Serfs.Any(k=>k.CarryingSiegeLog);
                ground |= loaded.FadingLogs.Any(log=>loaded.Map.Distance(log.Position,wagon.Position)>=2);
            }
            Assert.IsTrue(carried);
            Assert.IsTrue(ground);
            Assert.IsFalse(wagon.CuttingTrees);
            Assert.AreEqual(2,wagon.Guards);
            Assert.AreEqual(Map.Object.Pine0,loaded.Map.GetObject(trees[3]));
            foreach (uint tree in trees[..3])
                Assert.IsTrue(loaded.Map.GetObject(tree) is not (>=Map.Object.Tree0 and <=Map.Object.Pine7));
            Assert.IsTrue(wagon.StartRoute(loaded.Map.Position(29,25)));
        }
        finally { loaded?.Close(); s.Game.Close(); }
    }

    [TestMethod]
    public void SwordCutsTakeLongerEvenAcrossClockWrap()
    {
        const ushort start=65000;
        Assert.AreEqual(3072,Serf.SwordWorkTicks(start,3560));
        int fine=0;
        for(int i=0;i<4096;i++) fine+=Serf.SwordWorkTicks((ushort)(start+i),(ushort)(start+i+1));
        Assert.AreEqual(3072,fine);
    }
}
