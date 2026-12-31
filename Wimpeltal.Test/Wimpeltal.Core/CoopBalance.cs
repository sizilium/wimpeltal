using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

// Only the test runner supplies decision makers for the human seats. Keep
// their ordinary player flags, resources, rules and initial castle choices.
[TestClass, DoNotParallelize]
public class CoopBalance
{
    [TestMethod, TestCategory("CoopSimulation")]
    public void ActiveTeammates()
    {
        var spec = Environment.GetEnvironmentVariable("WIMPELTAL_COOP_RUN");
        if (string.IsNullOrEmpty(spec)) Assert.Inconclusive("Use coop_balance.py to select the comparison.");
        var args = spec.Split(',');
        string seed = args[0];
        int n = int.Parse(args[1]), size = int.Parse(args[2]), rules = int.Parse(args[3]);
        int minutes = int.Parse(args[4]), swap = int.Parse(args[5]);
        int[] skills = args.Skip(6).Select(int.Parse).ToArray();
        var match = OnlineMatch.Create(0, seed, null, null, n, n, size,
            Enumerable.Repeat(20, n * 2).ToArray(), skills, rules, coop: true);
        Assert.IsNotNull(match, spec);
        var game = match.Game;
        using var file = new StreamWriter(Environment.GetEnvironmentVariable("WIMPELTAL_COOP_LOG")) { AutoFlush = true };
        void Log(object value) => file.WriteLine(JsonSerializer.Serialize(value));
        try
        {
            var stats = AIMatchStats.Enable(game);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            PlayerFace[] faces = [PlayerFace.Frollin, PlayerFace.Kallina, PlayerFace.KingRolph, PlayerFace.CountAldaba];
            var humans = game.Players.Where(p => match.IsHumanSeat((int)p.Index)).ToArray();
            foreach (var p in humans)
            {
                int seat = (int)p.Index;
                int role = (seat + swap) % n;
                uint site = match.Sites[role];
                if (swap >= n)
                {
                    uint front = match.PreferredSite((uint)(role+n));
                    site = game.Map.Geometry.Where(x => game.Map.Distance(front,x) >= 13 && game.CanBuildCastle(x,p))
                        .OrderBy(x => game.Map.Distance(front,x)).First();
                }
                Assert.IsTrue(match.Apply(seat, [1, site]));
                p.AI = new AI(p, PlayerInfo.Create(p.Index, faces[seat], 30, 20));
            }
            HashSet<uint> sent = [], received = [];
            for (int next = 10; next <= minutes; next = Math.Min(minutes, next + (next == 10 ? 20 : 30)))
            {
                while (game.GameTime < next * 60 && game.WinningPlayer < 0)
                {
                    match.Advance(1);
                    foreach (var p in humans)
                        if (p.HasCastle && game.WinningPlayer < 0) p.AI.Update(game);
                    stats.Observe(game);
                    foreach (var c in game.Caravans)
                    {
                        if (sent.Add(c.Id) || (c.Delivered && received.Add(c.Id)))
                            Log(new { t = game.GameTime, c.Owner, c.Recipient, c.Id, c.Delivered,
                                goods = c.Load.Select(x => x.ToString()) });
                    }
                }
                Log(new { t = game.GameTime, elapsedMs = elapsed.ElapsedMilliseconds, memory = GC.GetTotalMemory(false), winner = game.WinningPlayer, players = game.Players.Select(p =>
                {
                    var a = stats.For(p.Index);
                    var buildings = game.GetPlayerBuildings(p).Where(b => b.IsDone && !b.IsBurning).ToArray();
                    return new { p.Index, castle = game.StandingCastle(p) != null, p.LandArea, p.TotalKnightCount, workers = game.GetPlayerSerfs(p).Count() - p.TotalKnightCount,
                        buildings = buildings.Length, shops = buildings.Count(b => b.BuildingType == Building.Type.Merchant),
                        p.Persona.LetterCount, p.Persona.LastLetter,
                        a.AlliedAttacks, a.AlliedPatrols, a.TradeDelivered, a.ReturnDelivered,
                        goods = a.Production.Values.Sum(), a.Recruits, a.AttacksIssued, a.KnightsSent, a.CastleConquests, a.Conquests,
                        owned = buildings.GroupBy(b => b.BuildingType).ToDictionary(g => g.Key.ToString(), g => g.Count()),
                        stock = game.TradeStock(p.Index) };
                })});
                if (next == minutes || game.WinningPlayer >= 0) break;
            }
        }
        finally { game.Close(); }
    }
}
