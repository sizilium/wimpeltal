using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TwoArenasShareFiveHutsWithoutDoubleBookings()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            scene.AddCastleGarrison(1);
            for (int zone = 0; zone < 4; ++zone)
                scene.Defender.SetKnightOccupation(zone, 0x41);
            Building Hut(uint x) => scene.AddTower(x, 24, 3, Building.Type.Hut);
            var huts = new[] { Hut(28), Hut(32), Hut(40), Hut(48), Hut(52) };
            var a = scene.PlaceReady(36, 24, Building.Type.TrainingArena);
            var b = scene.PlaceReady(44, 24, Building.Type.TrainingArena);
            var last = scene.Castle;
            foreach (var post in new[] { huts[0], huts[1], a, huts[2], b, huts[3], huts[4] })
            {
                scene.LinkBuildings(last, post);
                last = post;
            }
            uint[] departures = new uint[5];
            int[] visits = new int[5];
            bool bothActive = false;
            uint end = game.GameTime + 900;
            while (game.GameTime < end)
            {
                game.Update();
                bothActive |= a.ArenaParticipantCount + b.ArenaParticipantCount == 4;
                for (int i = 0; i < huts.Length; ++i)
                {
                    Assert.IsTrue(huts[i].ArenaReservedKnights <= 1);
                    Assert.IsTrue(huts[i].KnightCount >= 2);
                    if (departures[i] == huts[i].LastArenaDeparture) continue;
                    departures[i] = huts[i].LastArenaDeparture;
                    ++visits[i];
                }
            }
            Assert.IsTrue(bothActive);
            System.Console.WriteLine("Training visits per hut " + string.Join(", ", visits));
            foreach (int count in visits) Assert.IsTrue(count >= 2);
            var loaded = ReloadGame(game);
            try
            {
                foreach (var hut in huts)
                    Assert.AreEqual(hut.LastArenaDeparture, loaded.GetBuilding(hut.Index).LastArenaDeparture);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArenaPlanningRequiresConnectedTraineesAndProtectsFront()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var owner = scene.Defender;
            scene.AddCastleGarrison(3);
            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
            owner.SetAIIntelligence(29);
            Assert.IsFalse(owner.UsesArenaStrategy);
            owner.SetAIIntelligence(30);
            Assert.IsTrue(owner.UsesArenaStrategy);
            game.BalanceRulesV6 = false;
            Assert.IsFalse(owner.UsesArenaStrategy);
            game.BalanceRulesV6 = true;
            var a = scene.AddTower(30, 24, 2);
            var b = scene.AddTower(36, 24, 2);
            a.ThreatLevel = b.ThreatLevel = Building.Interior;
            scene.LinkToCastle(a);
            bool Pair() => AIStateCheckNeededBuilding.HasTrainingPair(game, owner);
            Assert.IsFalse(scene.Castle.CanSupplyTraining(), "Elite cannot train");
            Assert.IsFalse(Pair(), "A disconnected post cannot contribute");
            scene.LinkBuildings(a, b);
            Assert.IsTrue(Pair());
            owner.SetKnightOccupation(Building.Front, 0x10);
            owner.SetKnightOccupation(Building.Interior, 0x10);
            a.ThreatLevel = Building.Front;
            Assert.IsFalse(Pair(), "Two defenders must stay on the front");
            var arena = scene.PlaceReady(40, 24, Building.Type.TrainingArena);
            scene.LinkBuildings(b, arena);
            game.GetSerf(scene.Castle.FirstKnight).SerfType = Serf.Type.Knight1;
            Assert.IsTrue(Pair());
            scene.Advance(90, () => arena.ArenaParticipantCount > 0);
            Assert.AreEqual(2, arena.ArenaParticipantCount, $"castle={owner.HasCastle} emergency={owner.EmergencyProgramActive} guards={owner.CastleKnights}/{a.KnightCount}/{b.KnightCount} pair={Pair()} threat={a.ThreatLevel}/{b.ThreatLevel}");
            Assert.AreEqual(0u, a.ArenaReservedKnights);
            Assert.AreEqual(1u, b.ArenaReservedKnights);
            Assert.AreEqual(1u, scene.Castle.ArenaReservedKnights);
            Assert.IsFalse(Pair());
        }
        finally { game.Close(); }
    }
}
