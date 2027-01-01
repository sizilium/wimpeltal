using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    public void TribockMarksARealRemovableBarrierWithoutChangingThePath()
    {
        var s = new Scenario();
        try
        {
            var t = EngineInField(s, 0, 36, 0);
            var map = s.Map;
            var tree = map.MoveRight(t.Position);
            var end = map.MoveRight(map.MoveRight(tree));
            foreach (var dir in DirectionCycleCW.CreateDefault())
                map.SetObject(map.Move(t.Position, dir),Map.Object.Stone,-1);
            map.SetObject(tree, Map.Object.Tree0,-1);
            var marks = new System.Collections.Generic.List<(uint Tile, Tribock.BarrierKind Kind)>();
            Assert.IsNull(t.SensibleRoute(end, marks));
            CollectionAssert.AreEqual(new[] { (tree, Tribock.BarrierKind.Tree) }, marks);
            map.SetObject(tree,Map.Object.Stub,-1);
            Assert.IsNotNull(t.Path(end));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    public void AGoodCommanderRepairsOnlyAfterTheSiege()
    {
        foreach (int skill in new[] { 20, 40 })
        {
            var s = new Scenario();
            try
            {
                var t = GuardedWagon(s, 2);
                var tower = s.AddTower(38, 24, 6, owner: s.Invader);
                s.Map.SetOwner(tower.Position, 1);
                s.Invader.InitView(PlayerInfo.PlayerColors[1], PlayerFace.KumpyOnefinger);
                s.Invader.AI = new AI(s.Invader, PlayerInfo.Create(1, PlayerFace.KumpyOnefinger, (uint)skill, 20));
                s.Invader.SetAIIntelligence((uint)skill);
                Assert.IsTrue(t.CanFireAt(tower.Position), "Not a siege");
                t.Stones = 0;
                Assert.IsFalse(s.Game.WaitsWithRepairs(tower), "An empty wagon is no siege");
                t.Stones = 1;
                tower.Strike(t.Index);
                s.Game.PlanRepairs();
                bool waits = skill >= 30;
                Assert.AreEqual(waits, s.Game.WaitsWithRepairs(tower));
                Assert.AreEqual(waits ? -1 : 0, tower.RepairProgress);
                s.Game.Tribocks.Clear();
                s.Game.PlanRepairs();
                Assert.AreEqual(0, tower.RepairProgress);
                Assert.AreEqual(1, s.Game.Repairs.Count);
                // Orders not yet begun are taken back when the wagon returns.
                s.Game.Tribocks.Add(t);
                s.Game.PlanRepairs();
                Assert.AreEqual(waits ? 0 : 1, s.Game.Repairs.Count);
                s.Game.RulesV70 = false;
                Assert.IsFalse(s.Game.WaitsWithRepairs(tower));
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod]
    public void TribockRefusesAHugeDetourAndShowsEverythingInTheWay()
    {
        var s = new Scenario();
        try
        {
            var t = EngineInField(s, 0, 36, 0);
            var map = s.Map;
            // Two walls with a tree in each. The only way round is far out at their ends.
            uint first = map.PositionAdd(t.Position, 1, 2), second = map.PositionAdd(t.Position, 2, 4);
            var end = map.PositionAdd(t.Position, 3, 6);
            foreach (var middle in new[] { first, second })
                for (int x = -14; x <= 14; x++)
                {
                    uint at = map.PositionAdd(middle, x, 0);
                    if (map.GetObject(at) == Map.Object.None) map.SetObject(at, x == 0 ? Map.Object.Tree0 : Map.Object.Stone, -1);
                }
            Assert.IsTrue(t.Path(end) is { Count: > 20 }, "The detour has to exist");
            var marks = new System.Collections.Generic.List<(uint Tile, Tribock.BarrierKind Kind)>();
            Assert.IsNull(t.SensibleRoute(end, marks));
            CollectionAssert.AreEqual(new[] { (first, Tribock.BarrierKind.Tree), (second, Tribock.BarrierKind.Tree) }, marks);
            map.SetObject(first, Map.Object.Stub, -1);
            map.SetObject(second, Map.Object.Stub, -1);
            marks.Clear();
            Assert.IsTrue(t.SensibleRoute(end, marks) is { Count: 6 });
            Assert.AreEqual(0, marks.Count);
            // The gap closes while he is under way: he stops in front of it and
            // does not turn round.
            Assert.IsTrue(t.StartRoute(end));
            map.SetObject(second, Map.Object.Stone, -1);
            for (int i = 0; i < 20000 && t.Phase == SiegePhase.Moving; i++) t.Update(2, false);
            Assert.AreEqual(SiegePhase.Idle, t.Phase);
            Assert.IsTrue(map.Distance(t.Position, second) <= 2, "Turned round");
            map.SetObject(second, Map.Object.Stub, -1);
            Assert.IsTrue(t.StartRoute(end));
            s.Game.RulesV70 = false;
            map.SetObject(second, Map.Object.Stone, -1);
            for (int i = 0; i < 20000 && t.Phase == SiegePhase.Moving; i++) t.Update(2, false);
            Assert.AreEqual(end, t.Position);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Hut)]
    [DataRow((int)Building.Type.Castle)]
    [DataRow((int)Building.Type.Sawmill)]
    public void DepotFlagCanServeAHouseAndKeepItsStonesAcrossSave(int kind)
    {
        var type = (Building.Type)kind;
        var s = new Scenario();
        var game = s.Game;
        try
        {
            foreach (var tile in s.Map.Geometry) s.Map.SetOwner(tile, 0);
            var house = type == Building.Type.Castle ? s.Castle : s.PlaceReady(28,24,type);
            if (house != s.Castle) s.LinkToCastle(house);
            var flag = game.GetFlag(house.FlagIndex);
            s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 12);
            var before = s.Castle.Inventory.GetCountOf(Resource.Type.Stone);
            Assert.IsTrue(before >= Tribock.Capacity);
            game.RulesV64 = false;
            Assert.IsFalse(game.CanDepot(s.Defender,flag.Position));
            game.RulesV64 = true;
            Assert.IsFalse(game.SiegeOrder(s.Invader,11,flag.Position,0));
            Assert.IsTrue(game.SiegeOrder(s.Defender,11,flag.Position,0));
            Assert.IsFalse(game.SiegeOrder(s.Defender,11,flag.Position,0));
            s.Advance(360,()=> game.Depots.Single().Stones == Tribock.Capacity);
            Assert.AreEqual(Tribock.Capacity,game.Depots.Single().Stones);
            Assert.AreEqual(before-Tribock.Capacity,s.Castle.Inventory.GetCountOf(Resource.Type.Stone));
            var copy = ReloadGame(game);
            try
            {
                var depot = copy.Depots.Single();
                Assert.AreEqual(Tribock.Capacity,depot.Stones);
                Assert.AreEqual(house.Index,copy.GetFlag(depot.Flag).Building.Index);
                Assert.IsTrue(copy.SiegeOrder(copy.GetPlayer(0),12,depot.Position,0));
                Assert.IsTrue(copy.GetFlag(depot.Flag).HasBuilding);
            }
            finally { copy.Close(); }
        }
        finally { game.Close(); }
    }
}
