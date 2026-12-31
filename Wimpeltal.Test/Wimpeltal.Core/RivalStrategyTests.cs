using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;
using B = Wimpeltal.Building.Type;
using Planner = Wimpeltal.AIStates.AIStateCheckNeededBuilding;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    public void RivalPlansRespectReservesAndTheLegacyRule()
    {
        var scene = new Scenario();
        try
        {
            var p = scene.Defender;
            foreach (bool modern in new[] { false, true })
            for (int n = 1; n <= 10; n++)
            {
                scene.Game.RulesV55 = modern;
                var face = (PlayerFace)n;
                p.InitView(PlayerInfo.PlayerColors[0], face);
                var ai = new AI(p, PlayerInfo.Create(0, face, 40, 30));
                uint tower = 20, fort = 30;
                ai.ApplyCampaignDefences(ref tower, ref fort);
                Assert.AreEqual(modern && face == PlayerFace.Rasparuk ? 4u : 20u, tower);
                Assert.AreEqual(modern && face == PlayerFace.Frollin, Planner.HutRetrySeconds(p, ai) < 90);
                Assert.AreEqual(modern && face == PlayerFace.Frollin, Planner.AllowsExtraHutSite(p));
                Assert.AreEqual(modern && face == PlayerFace.KumpyOnefinger, Planner.WantsEarlySmelter(p, 1, 4));
                Assert.IsFalse(Planner.WantsEarlySmelter(p, 0, 5));
                Assert.IsFalse(Planner.WantsEarlySmelter(p, 1, 3));
                Assert.AreEqual(modern && face == PlayerFace.Kallina, Planner.WantsFishingHut(p, 1, 7 * Global.TICKS_PER_MIN));
                Assert.IsFalse(Planner.WantsFishingHut(p, 2, 7 * Global.TICKS_PER_MIN));
                int chance = RivalStrategy.AttackChance(p, 30);
                Assert.AreEqual(modern && face == PlayerFace.LadyAmalie, chance < 30);
                Assert.AreEqual(modern && face == PlayerFace.HomenDoublehorn, chance > 30);
            }
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod]
    [DataRow(12)]
    [DataRow(25)]
    public void FrollinKeepsTheCampaignSiteLimit(int number)
    {
        var info = GameInfo.GetMission((uint)number - 1);
        var game = info.Instantiate(null, null, new Wimpeltal.Random(info.RandomBase));
        try
        {
            var rival = game.Players.Single(p => p.Face == PlayerFace.Frollin);
            Assert.IsNotNull(game.Project);
            Assert.IsFalse(Planner.AllowsExtraHutSite(rival));
            Assert.AreEqual(75, Planner.HutRetrySeconds(rival, rival.AI));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(PlayerFace.KumpyOnefinger, B.GoldSmelter)]
    [DataRow(PlayerFace.Rasparuk, B.Tower)]
    [DataRow(PlayerFace.Frollin, B.Hut)]
    [DataRow(PlayerFace.Kallina, B.Fisher)]
    [DataRow(PlayerFace.HomenDoublehorn, B.None)]
    public void OnlyTheFourBuildersPlanAnExtraTrade(PlayerFace face, object trade)
    {
        Assert.AreEqual((B)trade, Planner.CampaignPreference(face));
    }

    sealed class PeacefulBuilder : AI
    {
        internal PeacefulBuilder(Player player)
            : base(player, PlayerInfo.Create(0, PlayerFace.LadyAmalie, 40, 30)) => CanAttack = false;
    }

    [TestMethod]
    [DataRow(6, PlayerFace.Rasparuk)]
    [DataRow(9, PlayerFace.HomenDoublehorn)]
    [DataRow(12, PlayerFace.KumpyOnefinger)]
    [DataRow(14, PlayerFace.Kallina)]
    [DataRow(15, PlayerFace.Frollin)]
    public void CampaignProfilesRespectTheOpeningTruce(int mission, PlayerFace face)
    {
        var info = GameInfo.GetMission((uint)mission - 1);
        var game = info.Instantiate(null, null, new Wimpeltal.Random(info.RandomBase));
        try
        {
            var blue = game.GetPlayer(0);
            var site = Enumerable.Range(0, 37).Select(i => game.Map.PositionAddSpirally(0, (uint)i))
                .First(p => game.CanBuildCastle(p, blue));
            Assert.IsTrue(game.BuildCastle(site, blue));
            blue.AI = new PeacefulBuilder(blue);
            void Advance(uint minute)
            {
                while (game.GameTime < minute * 60 && game.WinningPlayer < 0)
                {
                    game.Update();
                    if (game.WinningPlayer < 0) blue.AI.Update(game);
                }
            }
            var p = game.Players.Single(x => x.Face == face);
            var stats = AIMatchStats.Enable(game);
            Advance(30);
            Assert.AreEqual(0, stats.For(p.Index).AttacksIssued);
            switch (face)
            {
                case PlayerFace.Rasparuk:
                    Assert.IsTrue(p.GetCompletedBuildingCount(B.Tower) > 0);
                    return;
                case PlayerFace.KumpyOnefinger:
                    // The random draw decides between 27 and 39 minutes.
                    Advance(45);
                    Assert.IsTrue(stats.For(p.Index).Production.ContainsKey("GoldBar"));
                    return;
                case PlayerFace.Kallina:
                    Assert.IsTrue(p.GetCompletedBuildingCount(B.Fisher) > 0);
                    return;
                case PlayerFace.Frollin:
                    Assert.IsTrue(p.GetTotalBuildingCount(B.Hut) >= 2);
                    return;
            }
            Advance(45);
            Assert.IsFalse(RivalStrategy.CanManFront(p.AI, p));
            Assert.AreEqual(0, stats.For(p.Index).AttacksIssued);
            Advance(70);
            Assert.IsTrue(RivalStrategy.CanManFront(p.AI, p));
            Assert.IsTrue(stats.For(p.Index).AttackChecks > 0);
            game.RulesV55 = false;
            Assert.IsFalse(RivalStrategy.CanManFront(p.AI, p));
        }
        finally { game.Close(); }
    }

    // Mirror the tempting building between the two equally distant posts.
    // Both targets must be attackable and the sent knights actually leave.
    [TestMethod, DoNotParallelize]
    [DataRow(PlayerFace.Kallina, (byte)B.Baker)]
    [DataRow(PlayerFace.KingRolph, (byte)B.Sawmill)]
    [DataRow(PlayerFace.CountAldaba, (byte)B.Stock)]
    [DataRow(PlayerFace.CountAldaba, (byte)B.Residence)]
    [DataRow(PlayerFace.Sollok, (byte)B.None)]
    [DataRow(PlayerFace.Balduin, (byte)B.None)]
    public void RivalTargetTrials(PlayerFace face, byte building)
    {
        var trade = (B)building;
        string output = Environment.GetEnvironmentVariable("WIMPELTAL_LETTER_OUTPUT");
        if (!string.IsNullOrEmpty(output)) Directory.CreateDirectory(output);
        foreach (bool modern in new[] { false, true })
        {
            int hits = 0;
            for (int run = 0; run < 20; run++)
            {
                var s = new Scenario();
                var g = s.Game;
                try
                {
                    g.RulesV55 = modern;
                    var p = s.Defender;
                    s.Advance((uint)run);
                    p.InitView(PlayerInfo.PlayerColors[0], face);
                    p.SetAIIntelligence(40);
                    var info = PlayerInfo.Create(p.Index, face, 40, 30);
                    var ai = new AI(p, info);
                    var fort = s.AddTower(24, 29, 6);
                    s.Map.SetOwner(fort.Position, p.Index);
                    for (int zone = 0; zone < 4; zone++) p.SetKnightOccupation(zone, 0x40);
                    uint delta = (uint)(6 + run / 2 % 5);
                    var left = s.AddTower(24 - delta, 24, 1, B.Hut, s.Invader);
                    var right = s.AddTower(24 + delta, 24, 1, B.Hut, s.Invader);
                    foreach (var b in new[] { left, right })
                    {
                        b.ThreatLevel = Building.Front;
                        s.Map.SetOwner(b.Position, s.Invader.Index);
                        Assert.IsTrue(p.CanAttackBuilding(b));
                    }
                    bool west = (run % 2) == 0;
                    var chosen = west ? left : right;
                    uint start = g.GameTime;
                    if (trade != B.None)
                    {
                        var business = s.PlaceReady(s.Map.PositionColumn(chosen.Position), run < 10 ? 21u : 27u, trade);
                        business.Player = s.Invader.Index;
                        Assert.AreEqual(modern, RivalStrategy.Favoured(p, chosen));
                        new AIStateAttack().Update(ai, g, p, info, 1);
                    }
                    else
                    {
                        if (face == PlayerFace.Sollok)
                        {
                            RivalStrategy.LostPost(p, west ? right : left);
                            RivalStrategy.LostPost(p, chosen);
                        }
                        else RivalStrategy.LostLand(p, chosen);
                        p.AI = ai;
                        var stats = AIMatchStats.Enable(g);
                        s.Advance(120, () => stats.For(p.Index).AttacksIssued > 0);
                        Assert.AreEqual(modern ? 1 : 0, stats.For(p.Index).QuickCounters);
                        Assert.AreEqual(modern && face == PlayerFace.Sollok ? 1u : 0u, s.Invader.Persona.LetterCount);
                    }
                    bool sent = fort.KnightCount < 6 && p.BuildingToAttack > 0;
                    bool hit = sent && p.BuildingToAttack == chosen.Index;
                    if (!string.IsNullOrEmpty(output))
                        File.AppendAllText(Path.Combine(output, $"{face}-{trade}-{modern}.csv"), $"{run},{sent},{hit},{g.GameTime-start}\n");
                    if (trade != B.None || modern) Assert.IsTrue(sent, $"{face} {run}");
                    if (hit) hits++;
                }
                finally { g.Close(); }
            }
            if (modern) Assert.IsTrue(hits >= 15, $"{face}: {hits}");
            else if (trade == B.None) Assert.AreEqual(0, hits);
        }
    }

    [TestMethod]
    public void AGrudgeCannotBreakPeaceOrFollowAReplacementPost()
    {
        var s = new Scenario();
        try
        {
            var p = s.Defender;
            p.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Sollok);
            var target = s.AddTower(32, 24, 1, B.Hut, s.Invader);
            target.ThreatLevel = Building.Front;
            var reserve = s.AddTower(24, 29, 6);
            s.Map.SetOwner(reserve.Position, p.Index);
            RivalStrategy.LostPost(p, target);
            Assert.AreNotEqual(0u, p.Persona.LostAt);
            RivalStrategy.Respond(new IntroAI(p, PlayerInfo.Create(0, p.Face, 40, 30)), p);
            Assert.AreEqual(6u, reserve.KnightCount);
            RivalStrategy.Forget(s.Game, target.Position);
            Assert.AreEqual(0u, p.Persona.LostAt);
            Assert.AreEqual(0u, s.Invader.Persona.LetterCount);
        }
        finally { s.Game.Close(); }
    }
}

