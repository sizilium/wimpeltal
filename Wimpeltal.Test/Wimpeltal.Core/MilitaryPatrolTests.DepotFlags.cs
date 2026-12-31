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
            var marker = new Tribock.Obstruction();
            Assert.IsNull(t.Path(end,marker));
            Assert.AreEqual(tree,marker.Tile);
            map.SetObject(tree,Map.Object.Stub,-1);
            Assert.IsNotNull(t.Path(end));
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
