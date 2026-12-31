using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Tribock StartExitTestYard(Scenario s)
    {
        foreach (uint tile in s.Map.Geometry) s.Map.SetOwner(tile, s.Defender.Index);
        s.PlaceReady(24, 30, Building.Type.Fortress);
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 0, s.Map.Position(30, 25), 0));
        return s.Game.Tribocks.Single();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockExitRecognizesAPocketAndAnIndirectWayOut()
    {
        var s = new Scenario();
        try
        {
            var map = s.Map;
            var yard = StartExitTestYard(s);
            Assert.IsFalse(s.Game.TribockTrapped(yard));
            foreach (uint tile in map.Geometry)
                if (map.Distance(tile, yard.Position) == 3)
                    map.SetObject(tile, Map.Object.Stone, -1);
            var goal = map.Position(39, 25);
            Assert.IsNotNull(yard.Path(map.MoveRight(yard.Position)));
            Assert.IsNull(yard.Path(goal));
            var before = s.Game.SiegeData();
            Assert.IsTrue(s.Game.TribockTrapped(yard));
            CollectionAssert.AreEqual(before, s.Game.SiegeData());

            uint gap = map.Position(30, 22);
            map.SetObject(gap, Map.Object.Stub, -1);
            Assert.IsTrue(yard.Path(goal).Contains(gap));
            Assert.IsFalse(s.Game.TribockTrapped(yard));
            var passing = new Tribock(s.Game, 2, 1, map.MoveUp(gap)) { Phase = SiegePhase.Moving, To = gap };
            s.Game.Tribocks.Add(passing);
            Assert.IsNull(yard.Path(goal));
            Assert.IsFalse(s.Game.TribockTrapped(yard));
            s.Game.Tribocks.Remove(passing);
            map.SetObject(gap, Map.Object.None, -1);
            s.PlaceReady(30, 21, Building.Type.Lumberjack);
            Assert.IsNull(yard.Path(goal));
            Assert.IsTrue(s.Game.TribockTrapped(yard));
            yard.Phase = SiegePhase.Idle;
            Assert.IsFalse(s.Game.TribockTrapped(yard));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockExitChecksLargeAreasAndAllowsLongDetoursToTheFront()
    {
        var s = new Scenario();
        try
        {
            var yard = StartExitTestYard(s);
            var map = s.Map;
            var enemy = s.AddTower(58, 25, 1, owner: s.Invader);
            foreach (var tile in map.Geometry)
                if (map.Distance(yard.Position, tile) == 13)
                    map.SetObject(tile, Map.Object.Stone0, -1);
            Assert.IsNotNull(yard.Path(map.Position(42, 25)));
            Assert.IsNull(yard.FiringRoute(enemy.Position, _ => 0));
            var advice = s.Game.LocalTribockAdvice;
            Assert.IsNull(advice.Check(s.Game, s.Defender, TribockAdvice.Yard, 0));
            Assert.IsTrue(advice.CheckingExit);
            Assert.AreEqual("tribockTrapped", advice.Check(s.Game, s.Defender, TribockAdvice.Yard, 0)?.Key);
            Assert.IsFalse(advice.CheckingExit);
            // The gap is on the far side of the basin.
            map.SetObject(map.Position(30, 12), Map.Object.None, -1);
            Assert.IsNotNull(yard.Path(map.Position(50, 25)));
            Assert.IsFalse(s.Game.TribockTrapped(yard));
            map.SetObject(map.Position(30, 12), Map.Object.Stone0, -1);
            s.AddTower(52, 25, 1, owner: s.Invader);
            Assert.IsFalse(s.Game.TribockTrapped(yard));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockExitLooksPastTheFirstBendInANarrowGully()
    {
        var s = new Scenario();
        try
        {
            var yard = StartExitTestYard(s);
            var map = s.Map;
            for (uint x = 29; x <= 39; x++)
                for (uint y = 24; y <= 26; y++)
                    if (y != 25 || x == 29 || x == 39)
                        map.SetObject(map.Position(x, y), Map.Object.Stone0, -1);
            Assert.IsNotNull(yard.Path(map.Position(38, 25)));
            Assert.IsTrue(s.Game.TribockTrapped(yard));
            map.SetObject(map.Position(39, 25), Map.Object.None, -1);
            Assert.IsFalse(s.Game.TribockTrapped(yard));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((byte)Map.Terrain.Water0)]
    [DataRow((byte)Map.Terrain.Tundra0)]
    [DataRow((byte)Map.Terrain.Grass1)]
    public void TribockExitChecksTerrainAndBothPartsOfABridge(byte type)
    {
        var terrain = (Map.Terrain)type;
        var s = new Scenario((map, tiles) => tiles[map.Position(32, 25)].TypeDown = terrain);
        try
        {
            var map = s.Map;
            var yard = StartExitTestYard(s);
            uint first = map.MoveRight(yard.Position), gap = map.MoveRight(first);
            foreach (uint tile in map.Geometry)
                if (map.Distance(tile, yard.Position) == 2 && tile != gap)
                    map.SetObject(tile, Map.Object.Stone0, -1);
            Assert.AreEqual(terrain != Map.Terrain.Grass1, s.Game.TribockTrapped(yard));
            if (terrain != Map.Terrain.Grass1) return;
            var bridge = new Bridge { Start = first, End = map.MoveRight(gap), Progress = 100 };
            map.BridgeEdges.Add((first, Direction.Right), bridge);
            Assert.IsTrue(s.Game.TribockTrapped(yard));
            map.BridgeEdges.Clear();
            map.BridgeDecks.Add(gap, bridge);
            Assert.IsTrue(s.Game.TribockTrapped(yard));
            map.BridgeDecks.Clear();
            Assert.IsFalse(s.Game.TribockTrapped(yard));
        }
        finally { s.Game.Close(); }
    }
}
