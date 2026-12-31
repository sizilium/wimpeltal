using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TutorialLeadsToRocksOutsideTheTerritory()
    {
        var scene = new Scenario();
        try
        {
            var (game, map, player) = (scene.Game, scene.Map, scene.Defender);
            Assert.AreEqual(0, game.TutorialStone(player).State, "nothing to aim at without rocks");
            uint rock = map.Position(46, 24);
            map.SetObject(rock, Map.Object.Stone0, -1);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_TUTORIAL_SAVE") is { } path)
            {
                var hut = scene.PlaceReady(28, 24, Building.Type.Lumberjack);
                scene.LinkToCastle(hut);
                scene.LinkBuildings(hut, scene.PlaceReady(32, 24, Building.Type.Sawmill));
                typeof(Game).GetField("tutorialLevel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(game, GameInfo.IntroductionLevel);
                Assert.IsTrue(GameStore.Instance.Save(path, game));
            }
            var (state, site) = game.TutorialStone(player);
            Assert.AreEqual(1, state);
            Assert.IsTrue(game.CanBuildMilitary(site, player));
            Assert.IsTrue(game.CanBuildBuilding(site, Building.Type.Hut, player));
            Assert.IsLessThan(map.Distance(scene.Castle.Position, rock), map.Distance(site, rock));

            Assert.IsTrue(game.BuildBuilding(site, Building.Type.Hut, player));
            Assert.AreEqual(2, game.TutorialStone(player).State, "the hut is on its way");
            game.DemolishBuilding(site, player);
            Assert.AreEqual(1, game.TutorialStone(player).State);

            map.SetObject(map.PositionAdd(site, 2, 0), Map.Object.Stone0, -1);
            Assert.AreEqual(0, game.TutorialStone(player).State, "rock in reach of a site");
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void ARoadReplacesStubble(bool current)
    {
        var scene = new Scenario();
        try
        {
            var (game, map) = (scene.Game, scene.Map);
            game.RulesV60 = current;
            uint start = map.MoveDownRight(scene.Castle.Position);
            uint tile = map.MoveDownRight(start);
            map.SetObject(tile, Map.Object.FieldExpired, -1);
            uint end = map.MoveDownRight(tile);
            Assert.IsTrue(game.BuildFlag(end, scene.Defender));
            var road = new Road();
            road.Start(start);
            road.Extend(map, Direction.DownRight);
            road.Extend(map, Direction.DownRight);
            Assert.IsTrue(game.BuildRoad(road, scene.Defender));
            Assert.AreEqual(current ? Map.Object.None : Map.Object.FieldExpired, map.GetObject(tile));
        }
        finally { scene.Game.Close(); }
    }
}
