using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // A farm fits on a small patch of low meadow. All land within reach is
    // hill meadow, as in the match where this farmer never left his house.
    static Scenario HillFarm(out Building farm)
    {
        var scene = new Scenario((map, tiles) =>
        {
            uint home = map.Position(36, 24);
            for (uint i = 0; i < 169; i++)
            {
                uint p = map.PositionAddSpirally(home, i);
                tiles[p].TypeUp = tiles[p].TypeDown = Map.Terrain.Grass2;
            }
            tiles[home].TypeUp = tiles[home].TypeDown = Map.Terrain.Grass1;
            tiles[map.MoveLeft(home)].TypeDown = tiles[map.MoveUp(home)].TypeUp = Map.Terrain.Grass1;
            tiles[map.MoveUpLeft(home)].TypeUp = tiles[map.MoveUpLeft(home)].TypeDown = Map.Terrain.Grass1;
        });
        farm = scene.PlaceReady(36, 24, Building.Type.Farm);
        scene.LinkToCastle(farm);
        return scene;
    }

    static int Crops(Game game, uint home) => Enumerable.Range(7, 32).Count(i =>
        Serf.IsCrop(game.Map.GetObject(game.Map.PositionAddSpirally(home, (uint)i))));

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void FarmAmongHillsSowsTheHillMeadowAlsoAfterLoading(bool current)
    {
        var scene = HillFarm(out var farm);
        var game = scene.Game;
        try
        {
            game.RulesV51 = current;
            uint home = farm.Position;
            scene.Advance(300, () => Crops(game, home) > 0);
            Assert.IsNotNull(farm.AssignedWorker);
            // Online rooms from before rule 51 replay the idle farmer.
            Assert.AreEqual(current, Crops(game, home) > 0);
            if (!current)
            {
                Assert.AreEqual(Serf.State.PlanningFarming, farm.AssignedWorker.SerfState);
                return;
            }
            game = ReloadGame(game);
            uint end = game.GameTime + 5400;
            int peak = 0;
            while (game.GameTime < end)
            {
                game.Update();
                peak = System.Math.Max(peak, Crops(game, home));
            }
            Assert.IsTrue(peak >= 5, $"Only {peak} fields.");
            Assert.IsTrue(game.GetPlayer(0).RecentProduction(Resource.Type.Wheat) > 0);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FarmWithLowMeadowLeavesTheHillsAlone()
    {
        var scene = new Scenario((map, tiles) =>
        {
            uint far = map.Position(39, 24);
            for (uint i = 0; i < 7; i++)
                tiles[map.PositionAddSpirally(far, i)].TypeUp = Map.Terrain.Grass2;
        });
        try
        {
            var map = scene.Map;
            uint home = scene.PlaceReady(36, 24, Building.Type.Farm).Position;
            Assert.IsFalse(Serf.NeedsHills(map, home));
            // Full fields are not missing land. Only roads and houses are.
            for (uint i = 7; i < 39; i++) map.SetObject(map.PositionAddSpirally(home, i), Map.Object.Seeds1, -1);
            Assert.IsFalse(Serf.NeedsHills(map, home));
            for (uint i = 7; i < 39; i++) map.SetObject(map.PositionAddSpirally(home, i), Map.Object.Stub, -1);
            Assert.IsTrue(Serf.NeedsHills(map, home));
        }
        finally { scene.Game.Close(); }
    }
}
