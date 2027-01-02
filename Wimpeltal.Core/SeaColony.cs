using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal;

// What a rival builds on an island that lives by its ships: a post, mines, and who fells,
// cuts and fishes there. Workshops stay at home.
internal static partial class SeaStrategy
{
    static int PostsWanted(View v) => 1 + v.Taste.Posts + v.Skill / 20 + (int)(v.Now / (60 * Minute));

    static bool Settle(View v, Building shore)
    {
        if (v.Shuns(ShoreKey + 0x800000 + shore.Index)) return false;
        int isle = v.Isle(shore);
        var here = v.Houses.Where(b => v.Isle(b) == isle).ToList();
        if (here.Count(b => !b.IsDone) >= SitesAtOnce(v.Skill)) return false;
        var land = OwnLand(v, isle);
        foreach (var type in Wishes(v, here, land, isle))
            // The first post takes a board and a stone that came along with the first ship.
            if ((type == Works.Hut && here.All(b => !b.IsMilitary(false)) || v.Mind.HasResourcesForBuilding(type, 2, 1)) && Site(v, here, land, type) is { } site && BuildAt(v, site, type)) return true;
        // Nothing to do here for now.
        v.Shun(ShoreKey + 0x800000 + shore.Index, 2);
        return false;
    }

    // A stock on the quay over there. Without it every site waits for a voyage of its own,
    // and the ship sails with two boards. Nothing of it is taken from a realm that has little itself.
    static void Provide(View v, Building shore)
    {
        bool busy = v.Houses.Exists(b => !b.IsDone && v.Isle(b) == v.Isle(shore)) || !v.Shuns(ShoreKey + 0x800000 + shore.Index);
        int boards = !busy ? 2 : v.Stock(Good.Plank) < 6 ? 4 : 4 + v.Skill / 8, stones = !busy ? 1 : v.Stock(Good.Stone) < 6 ? 2 : 2 + v.Skill / 12;
        var place = v.Game.SeaPlaceOf(shore.Index);
        Stock(v, place, Good.Plank, boards);
        Stock(v, place, Good.Stone, stones);
    }

    // How often a stock was asked for, for the tests.
    [System.ThreadStatic] internal static int StockOrders;

    // The harbour counts in pairs. An odd number would be asked for again at every review.
    static void Stock(View v, SeaPlace place, Good good, int count)
    {
        count = (count + 1) & ~1;
        if (place.Wanted[(int)good] == count) return;
        StockOrders++;
        v.Order(7, place.House, (uint)good, (uint)count);
    }

    static IEnumerable<Works> Wishes(View v, List<Building> here, List<uint> land, int isle)
    {
        int Count(Works type) => here.Count(b => b.BuildingType == type);
        int posts = here.Count(b => b.IsMilitary(false));
        bool mayPost = v.Mind.CanExpand && v.Mind.BelowMilitaryLimit && here.All(b => !b.IsMilitary(false) || b.HasKnight()) && IdleKnights(v, isle) > 0;
        if (FoeOn(v, isle) != null)
        {
            foreach (var type in FrontWishes(here, mayPost)) yield return type;
            yield break;
        }
        if (posts == 0)
        {
            if (mayPost) yield return Works.Hut;
            yield break;
        }
        // What the realm has no mine for comes first, then what there is least of.
        if (v.Mind.KnowsMinerals)
            foreach (var mine in new[] { Works.CoalMine, Works.IronMine, Works.GoldMine, Works.StoneMine }
                .OrderBy(m => v.Player.GetTotalBuildingCount(m)).ThenBy(m => (int)m == (int)Works.GoldMine && v.Taste.Ore > 3 ? -1 : 0))
                if (Count(mine) == 0 && v.Player.GetTotalBuildingCount(mine) < 2 + v.Now / (40 * Minute)) yield return mine;
        if (Count(Works.Lumberjack) == 0) yield return Works.Lumberjack;
        if (Count(Works.Stonecutter) == 0) yield return Works.Stonecutter;
        if (mayPost && posts < PostsWanted(v))
            yield return v.Player.StrategyFace == PlayerFace.Rasparuk && posts > 0 && Count(Works.Tower) == 0 ? Works.Tower : Works.Hut;
        if (Count(Works.Lumberjack) != 0 && Count(Works.Forester) == 0) yield return Works.Forester;
        if (Count(Works.Fisher) == 0) yield return Works.Fisher;
    }

    static uint? Site(View v, List<Building> here, List<uint> land, Works type)
    {
        var map = v.Map;
        var best = new List<(int Score, uint At)>();
        foreach (uint at in land)
        {
            if (!v.Game.CanBuildBuilding(at, type, v.Player)) continue;
            int score = Yield(v, here, type, at);
            if (score > 0) best.Add((score, at));
        }
        var routes = v.Mind.LinkRoutes(type);
        foreach (var (_, at) in best.OrderByDescending(b => b.Score).ThenBy(b => b.At).Take(8))
            if (v.Mind.CanLinkBuildingSite(at, type, routes)) return at;
        return null;
    }

    static int Yield(View v, List<Building> here, Works type, uint at)
    {
        var map = v.Map;
        int Around(uint places, Func<uint, bool> counts)
        {
            int n = 0;
            for (uint i = 1; i < places; i++) if (counts(map.PositionAddSpirally(at, i))) n++;
            return n;
        }
        switch (type)
        {
            case Works.Hut or Works.Tower:
                if (PostNear(v, at, 4)) return 0;
                int isle = map.IsleAt(at);
                int gain = 0;
                for (uint i = 0; i < 217; i++)
                    if (map.PositionAddSpirally(at, i) is var p && map.IsleAt(p) == isle && (!map.HasOwner(p) || map.GetOwner(p) != v.Player.Index))
                        gain += IsRock(map, p) ? 1 + v.Taste.Ore : 2;
                int front = FoeOn(v, isle) == null ? 0 : FrontYield(v, at);
                return front == 0 && here.Exists(b => b.IsMilitary(false)) && gain < 24 ? 0 : 1 + gain + 4 * front;
            case Works.CoalMine: return Ore(Map.Minerals.Coal);
            case Works.IronMine: return Ore(Map.Minerals.Iron);
            case Works.GoldMine: return Ore(Map.Minerals.Gold);
            case Works.StoneMine: return Ore(Map.Minerals.Stone);
            case Works.Lumberjack: return Enough(Around(127, p => map.GetObject(p) is >= Map.Object.Tree0 and <= Map.Object.Pine7), 6);
            case Works.Stonecutter: return Enough(Around(91, map.HasStonecuttingAccess), 1);
            case Works.Forester:
                return here.Exists(b => b.BuildingType == Works.Lumberjack && map.Distance(b.Position, at) <= 5)
                    ? Enough(Around(91, p => map.GetObject(p) == Map.Object.None && !map.IsInWater(p)), 20) : 0;
            case Works.Fisher: return Enough(Around(61, p => map.IsInWater(p) && map.GetResourceFish(p) > 0), 4);
            default: return 0;
        }

        int Ore(Map.Minerals mineral) => (int)AI.GetMineralAmountForMine(map, at, mineral) is var amount && amount >= 30 ? amount : 0;
        static int Enough(int n, int least) => n >= least ? n : 0;
    }
}
