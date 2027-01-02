using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;
using Kind = Wimpeltal.Building.Type;

namespace Wimpeltal;

// Planning only. The actual order uses the same stock, carrier queue, load
// limit, walking path and travel times as a human trade. Skill is 0..40.
internal static class CoopStrategy
{
    internal static uint ReviewInterval(int skill) => (uint)(145 - 3 * skill);
    // Later than this, even a simple partner often has no boards left to
    // build a receiving post. Vary the planning horizon more than the opening.
    internal static int OpeningMinute(int skill) => 36 - 2 * skill / 5;

    // Only committed assaults count. A player preview can change attack
    // scratch fields on just one client, even while the game is paused.
    internal static Dictionary<Building, int> FrontPriorities(Game game, Player self, Building[] candidates, int effort)
    {
        if (!game.TeamPlanning || !self.IsAI || effort < 20 * 20 || game.StandingCastle(self) == null)
            return null;
        var fronts = new List<(uint enemy, uint position, bool defend)>();
        foreach (var knight in game.Serfs)
        {
            if (knight.Player == self.Index || knight.ActiveAssault is not { } target) continue;
            if (game.AreAllies(self.Index, knight.Player))
                fronts.Add((target.Player, target.Position, false));
            else if (target.Player != self.Index && game.AreAllies(self.Index, target.Player))
                fronts.Add((knight.Player, target.Position, true));
        }
        foreach (var p in game.Players)
        {
            if (!Partner(game, self, p)) continue;
            var castle = game.StandingCastle(p);
            if (castle.DefensivePatrolActive || p.FightingAtGate(castle.Position))
                fronts.Add((uint.MaxValue, castle.Position, true));
        }
        if (fronts.Count == 0) return null;
        var ratings = new Dictionary<Building, int>();
        foreach (var b in candidates)
        {
            int best = 0;
            foreach (var (enemy, position, defend) in fronts)
            {
                if (enemy != b.Player && enemy != uint.MaxValue) continue;
                int distance = game.Map.Distance(b.Position, position);
                if (!defend && distance == 0) { best = -12; break; }
                best = Math.Max(best, (defend ? 24 : 16) - distance);
            }
            if (best != 0) ratings[b] = Math.Sign(best) * AIStrategy.Scale(effort, Math.Abs(best));
        }
        return ratings;
    }

    internal static bool Partner(Game game, Player self, Player other) =>
        other != self && other.IsAI && game.AreAllies(self.Index, other.Index) && game.StandingCastle(other) != null;

    // No donkey crosses the sea. Partners on another island trade by ship, see SeaGift.cs.
    static bool ByLand(Game game, Player self, Player other) => !SeaStrategy.Sails(game) ||
        SeaStrategy.HomeIsle(self) == SeaStrategy.HomeIsle(other);

    internal static bool PlanPost(Game game, Player p, int skill)
    {
        if (!game.TeamPlanning || !p.IsAI || game.GameTime < OpeningMinute(skill) * 60 ||
            game.StandingCastle(p) == null || p.EmergencyProgramActive || p.FightingAtGate(p.CastlePosition) ||
            p.GetTotalBuildingCount(Kind.Merchant) != 0 || p.GetCompletedBuildingCount(Kind.Lumberjack) == 0 ||
            p.GetCompletedBuildingCount(Kind.Sawmill) == 0 || p.GetCompletedBuildingCount(Kind.Hut) == 0 ||
            !game.Players.Any(other => Partner(game, p, other) && ByLand(game, p, other))) return false;
        var (wood, stone) = Commitments(game, p);
        return p.AI.HasResourcesForBuilding(Kind.Merchant, wood + 6, stone + 3);
    }

    static (uint boards, uint stones) Commitments(Game game, Player p)
    {
        uint boards = 0, stones = 0;
        foreach (var b in game.Buildings)
        {
            if (b.Player != p.Index || b.IsDone || b.IsBurning) continue;
            boards += Player.GetMaterialsToDeliver(b, 0);
            stones += Player.GetMaterialsToDeliver(b, 1);
        }
        return (boards, stones);
    }

    internal static int[] ProjectedStock(Game game, Player p)
    {
        var stock = game.TradeStock(p.Index);
        foreach (var order in game.TradeOrders)
            if (order.Recipient == p.Index && !order.Paused)
                foreach (var good in order.Load) ++stock[(int)good];
        foreach (var trip in game.Caravans)
            if (trip.Recipient == p.Index && !trip.Returning || trip.Backhaul && trip.Owner == p.Index)
                foreach (var good in trip.Load) ++stock[(int)good];
        foreach (var ship in game.Ships)
            if (ship.Gives && game.GetBuilding(ship.Partner).Player == p.Index)
                for (int good = 0; good < stock.Length; good++) stock[good] += ship.Cargo[good];
        return stock;
    }

    static int Food(int[] stock) => stock[(int)Good.Bread] + stock[(int)Good.Meat] + stock[(int)Good.Fish];
    static readonly Good[] meals = [Good.Fish, Good.Meat, Good.Bread];

    // Compare needs after pending deliveries. Never take construction
    // materials promised to a work site or leave the donor with a new deficit.
    internal static (int score, Good[] load) Pack(Game game, Player self, Player ally, int skill, int[] available)
    {
        var stock = ProjectedStock(game, ally);
        var (ownWood, ownStone) = Commitments(game, self);
        var (needWood, needStone) = Commitments(game, ally);
        var offers = new List<(int priority, Good good, int count)>();
        bool Has(Kind kind) => ally.GetCompletedBuildingCount(kind) > 0;
        bool atRisk = ally.FightingAtGate(ally.CastlePosition) || game.StandingCastle(ally)?.DefensivePatrolActive == true;
        int prediction = skill / 12;
        void Offer(Good good, int target, int reserve, int priority)
        {
            int count = Math.Min(target - stock[(int)good], available[(int)good] - reserve);
            if (count > 0) offers.Add((priority, good, count));
        }
        int urgent = ally.EmergencyProgramActive ? 55 : 0;
        Offer(Good.Plank, Math.Min(6, (int)needWood + prediction), (int)ownWood + 8, 88 + urgent);
        Offer(Good.Stone, Math.Min(4, (int)needStone + prediction / 2), (int)ownStone + 5, 86 + urgent);
        if (Has(Kind.CoalMine) || Has(Kind.IronMine) || Has(Kind.GoldMine) || Has(Kind.StoneMine))
        {
            int mealsNeeded = Math.Min(1 + prediction - Food(stock), Food(available) - 5);
            foreach (var food in meals.OrderByDescending(g => available[(int)g]))
            {
                int count = Math.Min(mealsNeeded, available[(int)food]);
                if (count <= 0) continue;
                offers.Add((Food(stock) == 0 ? 91 : 65, food, count));
                mealsNeeded -= count;
            }
        }
        if (skill >= 12 && (Has(Kind.WeaponSmith) || Has(Kind.SteelSmelter) || Has(Kind.GoldSmelter)))
        {
            Offer(Good.Coal, 2 + prediction, 7, stock[(int)Good.Coal] == 0 ? 85 : 61);
            if (Has(Kind.WeaponSmith)) Offer(Good.Steel, 1 + prediction, 5, 74);
            if (Has(Kind.SteelSmelter) && stock[(int)Good.Steel] < 4)
                Offer(Good.IronOre, 1 + prediction, 5, 58);
        }
        if (skill >= 20 && Food(stock) == 0 && (Has(Kind.Mill) && Has(Kind.Baker) || Has(Kind.PigFarm) && Has(Kind.Butcher)))
            Offer(Good.Wheat, prediction, 5, 64);
        if (skill >= 26)
        {
            // Complete weapons sets already present at the receiving castle.
            int swords = stock[(int)Good.Sword], shields = stock[(int)Good.Shield];
            if (swords != shields)
                Offer(swords < shields ? Good.Sword : Good.Shield, Math.Max(swords, shields), 2, atRisk ? 135 : 82);
            if (ally.KnightMorale < AIStrategy.MoraleGoal(skill * skill) && Has(Kind.Hut))
            {
                if (available[(int)Good.GoldBar] > 3)
                    Offer(Good.GoldBar, 2, 3, atRisk ? 119 : 59);
                else if (stock[(int)Good.GoldBar] == 0)
                    Offer(Good.Beer, prediction, 4, atRisk ? 108 : 52);
            }
        }
        int capacity = Math.Min(Caravan.Capacity, 2 + skill / 7);
        var load = new List<Good>(capacity);
        int score = 0;
        foreach (var (priority, good, count) in offers.OrderByDescending(o => o.priority))
        {
            if (load.Count == capacity) break;
            if (load.Count == 0) score = priority;
            for (int j = 0; j < count && load.Count < capacity; ++j) load.Add(good);
        }
        return (score + load.Count, load.ToArray());
    }

    internal static bool Share(Game game, Player self, int skill)
    {
        if (!game.TeamPlanning || !self.IsAI || self.GetCompletedBuildingCount(Kind.Merchant) == 0 ||
            game.StandingCastle(self) == null || self.EmergencyProgramActive ||
            self.FightingAtGate(self.CastlePosition)) return false;
        var posts = game.Buildings.Where(game.ReadyMerchant).ToArray();
        var source = posts.FirstOrDefault(b => b.Player == self.Index && game.TradeOrderFor(b) == null &&
            !game.Caravans.Any(c => c.Source == b));
        if (source == null) return false;
        var stock = game.TradeStock(source);
        var options = new List<(int score, Building post, Good[] load)>();
        foreach (var post in posts)
        {
            var ally = game.GetPlayer(post.Player);
            if (!Partner(game, self, ally) || !ByLand(game, self, ally)) continue;
            var (score, load) = Pack(game, self, ally, skill, stock);
            // Only a partner in need is worth the risk of losing everything.
            if (load.Length == 0 || score < 130 && game.TradeExposed(source, post)) continue;
            options.Add((score - game.Map.Distance(source.Position, post.Position) / 6, post, load));
        }
        foreach (var (_, post, load) in options.OrderByDescending(o => o.score).ThenBy(o => o.post.Index))
            if (game.TryTrade(self, [26, source.Index, source.Position, post.Index, post.Position, .. load.Select(g => (uint)g)]))
                return true;
        return false;
    }
}
