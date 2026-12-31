using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleFireIgnoresReplayAndReportsFirstLiveTick()
    {
        var match = OnlineMatch.Create(1, Scenario.Seed, null, null, ruleset: 57);
        try
        {
            for (int i = 0; i < 2; ++i) Assert.IsTrue(match.Apply(i, [1, match.Sites[i]]));
            var owners = new List<uint>();
            match.Game.CastleCaughtFire += owners.Add;
            match.ReplayUntil = 1;
            Assert.IsTrue(match.Game.GetBuildingAtPosition(match.Sites[0]).BurnUp());
            Assert.AreEqual(0, owners.Count);
            match.Advance(1);
            Assert.IsTrue(match.Game.GetBuildingAtPosition(match.Sites[1]).BurnUp());
            CollectionAssert.AreEqual(new[] { 1u }, owners);
        }
        finally { match.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleFireReportsOriginalOwnerOnceAndNeverOnReload()
    {
        var scene = new Scenario();
        var owners = new List<uint>();
        scene.Game.CastleCaughtFire += owners.Add;
        var fort = scene.AddTower(30, 24, 1, Building.Type.Fortress, scene.Invader);
        Assert.IsTrue(fort.BurnUp());
        Assert.IsFalse(fort.BurnUp());
        CollectionAssert.AreEqual(new[] { scene.Invader.Index }, owners);

        var game = ReloadGame(scene.Game);
        game.CastleCaughtFire += owners.Add;
        var ruins = game.GetBuildingAtPosition(fort.Position);
        Assert.IsTrue(ruins.IsBurning);
        Assert.IsFalse(ruins.BurnUp());
        game.Update();
        Assert.AreEqual(1, owners.Count);
        Assert.IsTrue(game.GetBuildingAtPosition(scene.Castle.Position).BurnUp());
        CollectionAssert.AreEqual(new[] { scene.Invader.Index, scene.Defender.Index }, owners);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleFireIgnoresOtherHousesAnnexesAndUnstartedSites()
    {
        var scene = new Scenario();
        int calls = 0;
        scene.Game.CastleCaughtFire += _ => ++calls;
        var site = scene.Game.PlaceBuilding(scene.Map.Position(30, 24), Building.Type.Fortress, scene.Defender);
        Assert.IsTrue(site.Dismantle(true, null));
        Assert.IsTrue(scene.PlaceReady(34, 24, Building.Type.Tower).BurnUp());
        Assert.IsTrue(scene.PlaceReady(38, 24, Building.Type.Hut).BurnUp());
        Assert.IsTrue(scene.PlaceReady(42, 24, Building.Type.Sawmill).BurnUp());
        ArmCastle(scene, 1);
        scene.Castle.ReceiveFireArrow(0);
        Assert.AreEqual(0, calls);
    }
}
