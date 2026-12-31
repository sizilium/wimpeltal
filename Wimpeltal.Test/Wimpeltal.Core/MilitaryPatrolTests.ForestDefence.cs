using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static (Tribock wagon, GameState clock) ForestPass(Scenario s)
    {
        var wagon = WagonBeforeAi(s, 2);
        wagon.Position = s.Map.Position(44, 25);
        foreach (var order in wagon.Party) order.Knight.Position = wagon.Position;
        var clock = (GameState)typeof(Game).GetField("state",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s.Game);
        clock.GameTime = 3600;
        for (uint y = 13; y <= 37; y++)
            if (y != 25) s.Map.SetObject(s.Map.Position(38, y), Map.Object.Stone0, -1);
        s.Map.SetObject(s.Map.Position(37, 24), Map.Object.Stone0, -1);
        s.Map.SetObject(s.Map.Position(39, 26), Map.Object.Stone0, -1);
        return (wagon, clock);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ForestDefenceNeedsAnActualPassAndALateCleverOpponent()
    {
        var s = new Scenario();
        try
        {
            var (wagon, clock) = ForestPass(s);
            uint home = s.Map.Position(33, 24), pass = s.Map.Position(38, 25);
            int Spot() => ForestDefence.PlantingSpot(s.Defender, home);
            Assert.AreEqual(pass, s.Map.PositionAddSpirally(home, (uint)Spot()));
            Assert.AreEqual(Map.Object.None, s.Map.GetObject(pass));
            clock.GameTime = 3599;
            Assert.AreEqual(0, Spot());
            clock.GameTime++;
            s.Defender.SetAIIntelligence(35);
            Assert.AreEqual(0, Spot());
            s.Defender.SetAIIntelligence(36);
            Assert.IsTrue(Spot() > 0);
            s.Game.RulesV63 = false;
            Assert.AreEqual(0, Spot());
            s.Game.RulesV63 = true;
            s.Game.CustomTribock = false;
            Assert.AreEqual(0, Spot());
            s.Game.CustomTribock = true;
            wagon.Owner = 0;
            Assert.AreEqual(0, Spot());
            wagon.Owner = 1;
            var own = EngineInField(s, 0, 29, 0);
            own.Route.Add(pass);
            Assert.AreEqual(0, Spot());
            own.Route.Clear();
            Assert.IsTrue(Spot() > 0);
            s.Map.AddPath(pass, Direction.Right);
            Assert.AreEqual(0, Spot());
            s.Map.DeletePath(pass, Direction.Right);
            s.Map.SetObject(s.Map.Position(38, 27), Map.Object.None, -1);
            Assert.AreEqual(0, Spot(), "Another nearby opening is just as useful.");
            for (uint y = 13; y <= 37; y++)
                s.Map.SetObject(s.Map.Position(38, y), Map.Object.None, -1);
            Assert.AreEqual(0, Spot());
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ForestDefenceBuildsOnlyWithReservesAndAConnection()
    {
        var s = new Scenario();
        try
        {
            ForestPass(s);
            var lumberjack = s.PlaceReady(30, 24, Building.Type.Lumberjack);
            s.LinkToCastle(lumberjack);
            s.PlaceReady(24, 19, Building.Type.Sawmill);
            s.PlaceReady(26, 19, Building.Type.Bowyer);
            var info = PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 20);
            var ai = new AI(s.Defender, info);
            for (uint x = 29; x <= 36; x++)
                for (uint y = 19; y <= 30; y++)
                    s.Map.SetOwner(s.Map.Position(x, y), 0);
            s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 30);
            s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 1);
            Assert.AreEqual(Global.INVALID_MAPPOS, ForestDefence.Site(ai, s.Defender));
            s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 40);
            var site = ForestDefence.Site(ai, s.Defender);
            Assert.AreNotEqual(Global.INVALID_MAPPOS, site);
            Assert.IsTrue(ai.CanLinkBuildingSite(site, Building.Type.Forester));
            var check = ai.CreateState(AI.State.CheckNeededBuilding);
            ai.PushState(check);
            check.Update(ai, s.Game, s.Defender, info, 1);
            var works = s.Game.GetBuildingAtPosition(site);
            Assert.AreEqual(Building.Type.Forester, works?.BuildingType, check.NextState?.GetType().Name);
            Assert.IsFalse(works.IsDone);
            check.NextState.Update(ai, s.Game, s.Defender, info, 1);
            Assert.IsTrue(s.Game.GetFlag(works.FlagIndex).LandPaths > 0);
            Assert.AreEqual(Global.INVALID_MAPPOS, ForestDefence.Site(ai, s.Defender));
            Assert.IsTrue(ForestDefence.PlantingSpot(s.Defender, site) > 0);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ForestDefenceUsesTheNormalForesterAndHisWalkToThePass()
    {
        var s = new Scenario();
        try
        {
            var home = s.PlaceReady(33, 24, Building.Type.Forester);
            s.LinkToCastle(home);
            var (wagon, _) = ForestPass(s);
            uint pass = s.Map.Position(38, 25);
            var before = wagon.FiringRoute(s.Castle.Position, _ => 0);
            CollectionAssert.Contains(before, pass);
            s.Advance(300, () => home.AssignedWorker?.SerfState == Serf.State.FreeWalking);
            Assert.AreEqual(Serf.State.FreeWalking, home.AssignedWorker?.SerfState);
            s.Defender.AI = new AI(s.Defender, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 20));
            var copy = ReloadGame(s.Game);
            try
            {
                copy.SetSpeed(10);
                uint limit = copy.GameTime + 120;
                while (copy.GameTime < limit && copy.Map.GetObject(pass) == Map.Object.None)
                    copy.Update();
                Assert.IsTrue(copy.Map.GetObject(pass) is Map.Object.NewTree or Map.Object.NewPine);
            }
            finally { copy.Close(); }
            s.Advance(300, () => home.AssignedWorker?.SerfState == Serf.State.Planting);
            Assert.AreEqual(pass, home.AssignedWorker?.Position);
            Assert.AreEqual(Map.Object.None, s.Map.GetObject(pass));
            s.Advance(10, () => s.Map.GetObject(pass) != Map.Object.None);
            Assert.IsTrue(s.Map.GetObject(pass) is Map.Object.NewTree or Map.Object.NewPine);
            Assert.IsTrue(wagon.FiringRoute(s.Castle.Position, _ => 0)?.Count >= before.Count + 6);
        }
        finally { s.Game.Close(); }
    }
}
