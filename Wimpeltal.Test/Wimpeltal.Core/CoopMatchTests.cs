using System;
using System.Linq;
using Wimpeltal.AIStates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class CoopMatchTests
{
    const string Seed = "8667715887436237";

    // Choose exposed, legal human sites to observe attacks after the
    // normal AI opening truce. Keep all human seats otherwise idle.
    [TestMethod, TestCategory("CoopSimulation")]
    public void ThreeFrontsAfterTheOpeningTruce()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_COOP_MINUTES"), out int minutes) || minutes <= 0)
            Assert.Inconclusive("Set WIMPELTAL_COOP_MINUTES to run the extended team simulation.");
        var match = OnlineMatch.Create(0, Seed, null, null, 3, 3, 6,
            [5, 5, 5, 40, 40, 40], [40, 40, 40], 11, coop: true);
        var game = match.Game;
        var stats = AIMatchStats.Enable(game);
        try
        {
            foreach (var human in game.Players.Where(p => !p.IsAI))
            {
                uint start = match.PreferredSite(human.Index + 3);
                var site = game.Map.Geometry.Where(pos => game.Map.Distance(start, pos) >= 11 &&
                    game.CanBuildCastle(pos, human)).OrderBy(pos => game.Map.Distance(start, pos)).First();
                Assert.IsTrue(match.Apply((int)human.Index, [1, site]));
            }
            for (int minute = 1; minute <= minutes && game.WinningPlayer < 0; minute++)
            {
                while (game.GameTime < 60 * minute && game.WinningPlayer < 0)
                {
                    match.Advance(1);
                    stats.Observe(game);
                }
                if (minute % 10 != 0 && minute != minutes && game.WinningPlayer < 0) continue;
                foreach (var p in game.Players.Where(p => p.IsAI))
                {
                    var counts = stats.For(p.Index);
                    Console.WriteLine($"{minute}m seat {p.Index}: {game.GetPlayerBuildings(p).Count()} buildings, " +
                        $"{counts.Production.Values.Sum()} goods, {counts.AttacksIssued} attacks, " +
                        $"{counts.KnightsSent} knights sent, {counts.CastleConquests} castles taken.");
                    Assert.IsFalse(game.IsRealmEliminated(p));
                    Assert.IsFalse(game.Buildings.Any(b => p.CanAttackBuilding(b) && game.GetPlayer(b.Player).IsAI));
                    if (minute >= 30) Assert.IsTrue(counts.Production.Count > 0);
                }
            }
            if (minutes >= 120) Assert.IsTrue(stats.For(5).KnightsSent > 0);
            if (minutes >= 300) Assert.IsTrue(game.WinningPlayer >= 0);
            if (game.WinningPlayer >= 0) Assert.IsTrue(game.HasWon(game.GetPlayer(5)));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OnlyEnemiesTriggerFrontsAndAttackOrders()
    {
        var match = OnlineMatch.Create(0, Seed, null, null, 2, 2, 5, ruleset: 11, coop: true);
        var game = match.Game;
        try
        {
            Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
            Assert.IsTrue(match.Apply(1, [1, match.Sites[1]]));
            match.Advance(10000);
            var ai = game.GetPlayer(2);
            var target = game.StandingCastle(game.GetPlayer(1));
            var partner = game.GetPlayer(0);
            var search = new AIStateAttack();
            Assert.AreEqual(-1, search.GetTargetPlayer(ai.AI, game, ai.Index, [3]));
            Assert.AreEqual(1, search.GetTargetPlayer(ai.AI, game, ai.Index, [1, 3]));

            // Adjacent allies do not raise a border alarm. On a shared front,
            // both players have land in range but only the opponent may attack.
            game.Map.SetOwner(game.Map.PositionAddSpirally(target.Position, 31), partner.Index);
            target.UpdateMilitaryFlagState();
            Assert.AreEqual((uint)Building.Interior, target.ThreatLevel);
            game.Map.SetOwner(game.Map.PositionAddSpirally(target.Position, 32), ai.Index);
            target.UpdateMilitaryFlagState();
            Assert.AreEqual((uint)Building.Front, target.ThreatLevel);
            Assert.IsTrue(ai.CanAttackBuilding(target));
            Assert.IsFalse(partner.CanAttackBuilding(target));
            Assert.IsFalse(partner.PrepareAttack(target.Position));
            Assert.IsFalse(match.Apply(0, [11, target.Position, target.Index, 4]));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FriendlyExpansionLeavesThePartnersFlagAndTerritoryIntact()
    {
        var terrain = new Map(new MapGeometry(3), null);
        terrain.InitTiles(new FlatGrassMapGenerator(terrain));
        var game = new Game(terrain, new global::Wimpeltal.Random(Seed)) { IsCoop = true };
        try
        {
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            for (uint i = 0; i < 4; i++)
                game.InsertPlayer(i, 20, 20).InitView(PlayerInfo.PlayerColors[i], i < 2 ? PlayerFace.You : PlayerFace.Frollin);
            game.InitKnights();
            var map = game.Map;
            var partner = game.GetPlayer(1);
            Assert.IsTrue(game.BuildCastle(map.Position(24, 24), partner));
            uint flag = map.Position(31, 24);
            Assert.IsTrue(game.BuildFlag(flag, partner));
            var border = game.GetFlagAtPosition(flag);
            uint area = partner.LandArea;
            Assert.IsTrue(game.BuildCastle(map.Position(34, 24), game.GetPlayer(0)));
            Assert.AreEqual(area, partner.LandArea);
            Assert.AreSame(border, game.GetFlagAtPosition(flag));
            Assert.AreEqual(partner.Index, map.GetOwner(flag));
            Assert.IsFalse(game.DemolishFlag(flag, game.GetPlayer(0)));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AIChoosesAReplacementIfAHumanSettledAtItsSuggestedSite()
    {
        var match = OnlineMatch.Create(0, Seed, null, null, 3, 3, 6, ruleset: 11, coop: true);
        var game = match.Game;
        try
        {
            uint taken = match.PreferredSite(5);
            Assert.IsTrue(match.Apply(0, [1, taken]));
            match.Advance(12000);
            Assert.AreEqual(taken, game.GetPlayer(0).CastlePosition);
            Assert.IsTrue(game.Players.Where(p => p.IsAI).All(p => p.HasCastle && p.CastlePosition != taken));
            Assert.IsTrue(match.Apply(1, [1, match.Sites[1]]));
            Assert.IsTrue(match.Apply(2, [1, match.Sites[2]]));
            Assert.IsTrue(game.Players.All(p => game.StandingCastle(p) != null));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OnlyBalancedRoomsUseTheNewTeamRules()
    {
        OnlineMatch Start(int humans, int ai, int size, int rules = 11, bool coop = true) =>
            OnlineMatch.Create(0, Seed, null, null, humans, ai, size, ruleset: rules, coop: coop);
        Assert.IsNull(Start(1, 1, 5));
        Assert.IsNull(Start(2, 2, 4));
        Assert.IsNull(Start(2, 2, 5, 10));
        Assert.IsNull(Start(2, 3, 6));
        Assert.IsNull(Start(3, 2, 6));
        Assert.IsNull(Start(3, 3, 5));
        Assert.IsNull(Start(3, 3, 7));
        Assert.IsNull(Start(4, 4, 6));
        Assert.IsNull(Start(4, 4, 6, 14));
        Assert.IsNull(Start(4, 4, 7, 13));
        Assert.IsNull(Start(4, 4, 8, 14));
        Assert.IsNull(Start(3, 3, 7, 14));
        Assert.IsNull(Start(4, 4, 7, 14, false));
        Assert.IsNull(Start(3, 3, 6, coop: false));
        Assert.IsNull(Start(2, 2, 6, coop: false));
        var rival = Start(2, 2, 5, coop: false);
        try
        {
            Assert.IsFalse(rival.Game.IsCoop);
            Assert.IsFalse(rival.Game.AreAllies(0, 1));
            Assert.IsFalse(rival.Game.AreAllies(2, 3));
            Assert.AreEqual(5, rival.Game.PlayerLimit);
            Assert.Throws<WimpeltalException>(() => rival.Game.InsertPlayer(5, 40, 40));
        }
        finally { rival.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2, 5, Seed)]
    [DataRow(2, 6, "1234567812345678")]
    [DataRow(3, 6, Seed)]
    [DataRow(3, 5, Seed)]
    [DataRow(3, 5, "1234567812345678")]
    [DataRow(4, 7, Seed)]
    [DataRow(4, 7, "3275146268173542")]
    public void TeamSitesAndReplayAgreeAcrossSeats(int humans, int size, string seed)
    {
        int[] supplies = Enumerable.Range(17, 2 * humans).ToArray();
        int[] skills = Enumerable.Range(26, humans).ToArray();
        OnlineMatch Start(int seat) => OnlineMatch.Create(seat, seed, null, null,
            humans, humans, size, supplies, skills, humans == 3 && size == 5 ? 32 : humans == 4 ? 14 : 11, coop: true);
        var host = Start(0);
        Assert.IsNotNull(host);
        var partner = Start(humans - 1);
        try
        {
            var game = host.Game;
            Assert.IsTrue(game.IsCoop);
            Assert.AreEqual(humans * 2, game.PlayerCount);
            CollectionAssert.AreEqual(host.Sites, partner.Sites);
            Assert.AreEqual(humans, host.Sites.Length);
            Assert.IsFalse(host.IsHumanSeat(humans));
            Assert.IsFalse(host.Apply(humans, [19, 1]));
            Assert.IsFalse(game.AreAllies(0, uint.MaxValue));
            for (int seat = humans - 1; seat >= 0; seat--)
            {
                Assert.IsTrue(host.Apply(seat, [1, host.Sites[seat]]));
                Assert.IsTrue(partner.Apply(seat, [1, partner.Sites[seat]]));
            }
            for (int i = 1; i < humans; i++)
                Assert.IsNotNull(game.TradePath(game.Map.MoveDownRight(host.Sites[0]),
                    game.Map.MoveDownRight(host.Sites[i])));
            host.Advance(12000);
            for (int i = 0; i < 2400; i++) partner.Advance(5);
            Assert.AreEqual(host.Checksum(), partner.Checksum());
            foreach (var p in game.Players)
            {
                Assert.AreEqual(p.Index >= humans, p.IsAI);
                Assert.AreEqual((uint)supplies[p.Index], p.InitialSupplies);
                Assert.IsNotNull(game.StandingCastle(p));
                if (p.IsAI)
                {
                    Assert.AreEqual((uint)skills[p.Index - humans], p.GetPlayerInfo().Intelligence);
                    Assert.IsTrue(game.GetPlayerBuildings(p).Any(b => b.Index > 0 && b.BuildingType != Building.Type.Castle));
                }
                foreach (var other in game.Players.Where(q => q != p))
                {
                    bool allied = p.IsAI == other.IsAI;
                    Assert.AreEqual(allied, game.AreAllies(p.Index, other.Index));
                    Assert.IsTrue(game.Map.Distance(p.CastlePosition, other.CastlePosition) >= (allied ? 18 : 36));
                }
            }
            Assert.AreEqual(game.PlayerCount, game.Players.Select(p => (p.Color.Red, p.Color.Green, p.Color.Blue)).Distinct().Count());
            Assert.AreEqual(-1, game.WinningPlayer);
        }
        finally { host.Game.Close(); partner.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void SideWinsOnceEveryOpposingCastleFalls(bool humanVictory)
    {
        var match = OnlineMatch.Create(0, Seed, null, null, 3, 3, 6, ruleset: 11, coop: true);
        var game = match.Game;
        void Lose(uint seat)
        {
            var player = game.GetPlayer(seat);
            Assert.IsTrue(game.DemolishBuilding(player.CastlePosition, player));
            game.PlayerDefeated(seat);
        }
        try
        {
            for (int i = 0; i < 3; i++) Assert.IsTrue(match.Apply(i, [1, match.Sites[i]]));
            match.Advance(10000);
            var human = game.GetPlayer(0);
            var ally = game.GetPlayer(1);
            var castle = game.StandingCastle(ally);
            game.OccupyEnemyBuilding(castle, human.Index);
            Assert.IsFalse(castle.IsBurning);
            Assert.IsFalse(match.Apply(0, [11, castle.Position, castle.Index, 5]));
            Assert.IsFalse(match.Apply(0, [3, game.Map.PositionAddSpirally(castle.Position, 13)]));
            Assert.AreEqual(game.Players.Where(p => p.IsAI).Sum(p => (long)p.TotalMilitaryScore),
                (long)game.GetEnemyScore(human));
            Lose(0);
            Assert.IsTrue(game.IsDefeatPending(human));
            Assert.IsFalse(match.Apply(0, [19, 1]));
            Assert.AreEqual(-1, game.WinningPlayer);
            Lose(3);
            Lose(humanVictory ? 4u : 1u);
            Assert.AreEqual(-1, game.WinningPlayer);
            Lose(humanVictory ? 5u : 2u);
            Assert.IsTrue(game.IsGameEndPending);
            Assert.IsFalse(game.IsDefeatPending(human));
            Assert.IsFalse(game.IsRealmEliminated(game.GetPlayer((uint)game.WinningPlayer)));
            foreach (var player in game.Players) Assert.AreEqual(humanVictory != player.IsAI, game.HasWon(player));
            Assert.IsFalse(match.Apply(1, [19, 1]));
        }
        finally { game.Close(); }
    }
}
