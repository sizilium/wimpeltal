using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void CustomTribockStartsOnMediumAndSurvivesRematchAndReload(bool enabled)
    {
        var setup = UI.GameInitBox.NewCustomGame();
        Assert.AreEqual(4u, setup.MapSize);
        Assert.AreEqual(false, setup.CustomTribock);
        setup.CustomTribock = enabled;
        var preset = setup.CopyCustomSetup();
        setup.CustomTribock = !enabled;
        var game = preset.CopyCustomSetup().Instantiate(null, null, new Wimpeltal.Random(Scenario.Seed));
        try
        {
            Assert.AreEqual(4u, game.Map.Size);
            Assert.AreEqual(enabled, game.TrebuchetUnlocked);
            var copy = ReloadGame(game);
            try
            {
                Assert.AreEqual(enabled, copy.CustomTribock);
                Assert.AreEqual(enabled, copy.TrebuchetUnlocked);
                Assert.AreEqual(VictoryCondition.Castle, copy.CustomVictory);
            }
            finally { copy.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockStoneFlagCanBeConnectedAfterPlacement()
    {
        var s = new Scenario();
        try
        {
            foreach (var tile in s.Map.Geometry) s.Map.SetOwner(tile, 0);
            uint pos = s.Map.Position(29,25);
            var game = s.Game;
            game.CustomTribock = false;
            Assert.IsFalse(game.SiegeOrder(s.Defender,11,pos,1));
            Assert.IsFalse(s.Map.HasFlag(pos));
            game.CustomTribock = true;
            Assert.IsTrue(UI.PopupBox.ConstructionChoices(game,pos,s.Defender).Contains(",StoneFlag"));
            Assert.IsFalse(game.SiegeOrder(s.Invader,11,pos,1));
            Assert.IsTrue(game.SiegeOrder(s.Defender,11,pos,1));
            Assert.IsFalse(game.SiegeOrder(s.Defender,11,pos,1));
            s.Advance(10);
            Assert.AreEqual(1, game.Depots.Count);
            Assert.AreEqual(0, game.Depots[0].Stones);
            var road = new Road();
            road.Start(s.Map.Position(25,25));
            for (int i=0; i<4; ++i) road.Extend(s.Map,Direction.Right);
            Assert.IsTrue(game.BuildRoad(road,s.Defender));
            s.Advance(300,()=>game.Depots[0].Stones>0);
            Assert.IsTrue(game.Depots[0].Stones>0);
            var loaded = ReloadGame(game);
            try { Assert.AreEqual(pos,loaded.Depots[0].Position); }
            finally { loaded.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockRoadShortcutRequiresNearbyWorkingWagon()
    {
        var s = NeighbourFlagScene();
        try
        {
            uint gate = s.Map.Position(29,25);
            Assert.IsFalse(s.Game.CanConvertSupplyFlag(s.Defender,gate));
            var wagon = EngineInField(s,0,36,0);
            Assert.IsFalse(s.Game.CanConvertSupplyFlag(s.Defender,gate));
            wagon.Position = s.Map.Position(35,25);
            Assert.IsTrue(s.Game.CanConvertSupplyFlag(s.Defender,gate));
            wagon.Phase = SiegePhase.Burning;
            Assert.IsFalse(s.Game.CanConvertSupplyFlag(s.Defender,gate));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomTribockBlocksYardDepotAndDirectOrders()
    {
        var scene = NeighbourFlagScene();
        var game = scene.Game;
        try
        {
            scene.PlaceReady(24, 30, Building.Type.Fortress);
            uint gate = scene.Map.Position(29, 25);
            uint yard = scene.Map.MoveUpLeft(gate);
            Assert.IsTrue(game.CanBuildTribock(scene.Defender, yard));
            Assert.IsTrue(game.CanDepot(scene.Defender, gate));
            game.CustomTribock = false;
            Assert.IsFalse(game.CanBuildTribock(scene.Defender, yard));
            Assert.IsFalse(game.CanDepot(scene.Defender, gate));
            Assert.IsFalse(game.SiegeOrder(scene.Defender, 0, yard, 0));
            Assert.IsFalse(game.SiegeOrder(scene.Defender, 11, gate, 0));
            Assert.IsFalse(game.HasSiegeHistory);
            game.CustomTribock = true;
            Assert.IsTrue(game.SiegeOrder(scene.Defender, 0, yard, 0));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomTribockDisabledStopsBothComputerPlayersAfterReload()
    {
        // Both opponents start a yard at minute 30 in the paired enabled
        // scenario SiegeTrialsAiKeepsAnExitAsTheTownGrows.
        var original = HeadlessGame.Create("2467715887436237");
        original.CustomTribock = false;
        var game = ReloadGame(original);
        original.Close();
        try
        {
            game.SetSpeed(10);
            while (game.GameTime < 1890) game.Update();
            foreach (var player in game.Players)
            {
                Assert.IsTrue(player.IsAI && player.HasCastle);
                Assert.IsFalse(game.PlanSiegeBuilding(player));
            }
            Assert.IsFalse(game.HasSiegeHistory);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomTribockLeavesCampaignRulesIntact()
    {
        foreach (var number in new[] { 12, GameInfo.TribockMission, 13 })
        {
            var info = GameInfo.GetMission((uint)number - 1);
            info.CustomTribock = number == 12;
            var game = info.Instantiate(null, null, new Wimpeltal.Random(Scenario.Seed));
            try
            {
                Assert.IsNull(game.CustomTribock);
                Assert.AreEqual(number != 12, game.TrebuchetUnlocked);
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(57, true, false)]
    [DataRow(58, false, true)]
    [DataRow(59, false, false)]
    [DataRow(59, true, true)]
    public void CustomTribockCoopChoiceAppliesOnlyFromRule59(int rule, bool requested, bool active)
    {
        OnlineMatch Start(int seat) => OnlineMatch.Create(seat, Scenario.Seed, null, null, 2, 2, 5,
            ruleset: rule, coop: true, tribock: requested, characters: requested ? [20, 0] : [0, 0]);
        var host = Start(0);
        var guest = Start(1);
        try
        {
            foreach (var match in new[] { host, guest })
            {
                var game = match.Game;
                if (rule < 59) Assert.IsNull(game.CustomTribock);
                else Assert.AreEqual(requested, game.CustomTribock);
                Assert.AreEqual(active, game.TrebuchetUnlocked);
                Assert.AreEqual(rule >= 59, game.CoopDepotRules);
                Assert.AreEqual(rule < 59 ? PlayerFace.Frollin : requested ? PlayerFace.TribockFan : PlayerFace.None,
                    game.GetPlayer(2).StrategyFace);
            }
            host.Advance(500);
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
            host.Advance(1500);
            guest.Advance(1500);
            Assert.AreEqual(host.Checksum(), guest.Checksum());
            Assert.AreEqual(active, guest.Game.TrebuchetUnlocked);
            Assert.AreEqual(rule >= 59 && requested, guest.Game.GetPlayer(2).AI.SiegePlanner);
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomTribockKeepsOlderEnginesAndRejectsContradictorySaves()
    {
        var scene = new Scenario();
        try
        {
            EngineInField(scene, 0, 29, 0);
            using var data = new MemoryStream();
            GameSave.Write(data, scene.Game);
            data.Position = 0;
            var loaded = HeadlessGame.Load(data);
            try
            {
                Assert.IsNull(loaded.CustomTribock);
                Assert.IsTrue(loaded.TrebuchetUnlocked);
                Assert.AreEqual(1, loaded.Tribocks.Count);
            }
            finally { loaded.Close(); }
            var original = Encoding.ASCII.GetString(data.ToArray());
            foreach (var setting in new[] { "0", "2", "-1" })
            {
                var invalid = original.Replace("map.size = ", $"tribock = {setting}\nmap.size = ");
                using var stream = new MemoryStream(Encoding.ASCII.GetBytes(invalid));
                Assert.ThrowsExactly<InvalidDataException>(() => GameSave.Load(stream));
            }
        }
        finally { scene.Game.Close(); }
    }
}
