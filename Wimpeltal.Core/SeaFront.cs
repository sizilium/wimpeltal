using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal;

// Who is a foe over there, a foothold on his island, and the defence of the own coast.
internal static partial class SeaStrategy
{
    static IEnumerable<Player> Foes(View v) => v.Game.Players.Where(p => p.HasCastle && !v.Game.AreAllies(p.Index, v.Player.Index)).OrderBy(p => p.Index);

    // Whose castle stands on this island. Everybody can see that.
    static Player FoeOn(View v, int isle) => Foes(v).FirstOrDefault(p => v.Map.IsleAt(p.CastlePosition) == isle);

    // Posts beside a conquered harbour: room for an army, and the nearer to the border the better.
    static int FrontYield(View v, uint at)
    {
        int nearest = int.MaxValue, isle = v.Map.IsleAt(at);
        foreach (var b in v.Game.Buildings)
            if (b.Index != 0 && !b.IsBurning && b.IsMilitary() && !v.Game.AreAllies(b.Player, v.Player.Index) && v.Map.IsleAt(b.Position) == isle)
                nearest = Math.Min(nearest, v.Map.Distance(at, b.Position));
        return nearest == int.MaxValue ? 0 : Math.Max(0, 60 - 2 * nearest);
    }

    static IEnumerable<Works> FrontWishes(List<Building> here, bool mayPost)
    {
        int posts = here.Count(b => b.IsMilitary(false)), towers = here.Count(b => b.BuildingType == Works.Tower);
        if (mayPost && posts < 6) yield return posts > 0 && towers < posts ? Works.Tower : Works.Hut;
        if (mayPost && posts < 4) yield return Works.Hut;
        if (posts > 1 && here.All(b => b.BuildingType != Works.Lumberjack)) yield return Works.Lumberjack;
        if (posts > 1 && here.All(b => b.BuildingType != Works.Stonecutter)) yield return Works.Stonecutter;
    }

    // Beds that are still empty in the posts beside a foe.
    static int EmptyBeds(View v, int isle) => v.Houses.Where(b => b.IsDone && b.IsMilitary(false) && v.Isle(b) == isle)
        .Sum(b => Math.Max(0, (b.BuildingType == Works.Hut ? 3 : b.BuildingType == Works.Tower ? 6 : 12) - (int)b.KnightCount));

    // ---- The own coast ----
    const int GuardSkill = 15, EngineSkill = 30, GuardReach = 7, FortressMinute = 140;
    // As far as the map knows its rings.
    const uint Around = 295;
    const uint CoastKey = 0xF5000000;

    // A harbour without a post beside it falls to the first who lands there.
    static bool GuardCoast(View v)
    {
        if (v.Shuns(CoastKey)) return v.Now >= (FortressMinute - 30) * Minute && v.Mind.CanExpand && GuardWaters(v);
        if (v.Skill < GuardSkill || !v.Mind.CanExpand || !v.Mind.BelowMilitaryLimit ||
            v.Now < (uint)(120 - v.Skill) * Minute || v.Game.GetFreeKnightCount(v.Player) < 3) return false;
        v.Shun(CoastKey, 4);
        foreach (var harbour in v.Houses.Where(b => b.BuildingType == Works.Harbour && b.IsDone))
        {
            if (v.Houses.Exists(b => b.IsMilitary() && v.Map.Distance(b.Position, harbour.Position) <= GuardReach)) continue;
            if (v.Isle(harbour) != v.Home && IdleKnights(v, v.Isle(harbour)) == 0) continue;
            var type = v.Skill >= EngineSkill && v.Mind.HasResourcesForBuilding(Works.Tower, 4, 4) ? Works.Tower : Works.Hut;
            if (!v.Mind.HasResourcesForBuilding(type, 3, 2)) return false;
            int tried = 0;
            for (uint i = 7; i < 169 && tried < 6; i++)
            {
                uint at = v.Map.PositionAddSpirally(harbour.Position, i);
                if (!v.Map.HasOwner(at) || v.Map.GetOwner(at) != v.Player.Index || !v.Game.CanBuildBuilding(at, type, v.Player)) continue;
                tried++;
                if (BuildAt(v, at, type)) return true;
            }
        }
        return GuardWaters(v);
    }

    static bool OwnLandNear(View v, uint water)
    {
        for (uint i = 7; i < 271; i++)
            if (v.Map.PositionAddSpirally(water, i) is var at && v.Map.HasOwner(at) && v.Map.GetOwner(at) == v.Player.Index) return true;
        return false;
    }

    // A hostile ship that passes the own coast, and the place where an engine would reach it. Everybody sees all ships.
    // The narrower the water, the surer the next one comes the same way.
    static (Ship Prey, uint Site)? Passage(View v, bool free)
    {
        foreach (var ship in v.Game.Ships.Where(s => s.Afloat && OwnLandNear(v, s.Position) && !v.Game.AreAllies(s.Owner, v.Player.Index))
            .OrderBy(s => v.Map.RoomAt(s.Position)).ThenBy(s => s.Index))
        {
            // One is enough for the same waters.
            if (v.Game.Tribocks.Exists(t => t.Owner == v.Player.Index && !t.Burning && v.Map.Distance(t.Position, ship.Position) <= 12)) continue;
            if (!free) return (ship, None);
            for (uint i = 61; i < Around; i++)
                if (v.Map.PositionAddSpirally(ship.Position, i) is var at && v.Map.IsleAt(at) == v.Home && v.Game.CanBuildTribock(v.Player, at)) return (ship, at);
        }
        return null;
    }

    // The best have an engine for it: where hostile ships pass, otherwise at the harbour.
    // The smelter serves its yard first, there is never any steel in store.
    static bool GuardWaters(View v)
    {
        if (v.Skill < EngineSkill || v.HomeHarbour is not { } home || v.Game.SeaPlaceOf(home.Index) is not { } place) return false;
        var yard = v.Game.SiegeBuilding;
        if (!v.Houses.Exists(b => b.BuildingType == yard))
        {
            // The fortress stands by the harbour, where it guards the coast as well.
            if (!v.Game.TrebuchetUnlocked || v.Now < (Passage(v, false) != null ? FortressMinute - 30 : FortressMinute) * Minute || v.Stock(Good.Plank) < 10 || v.Stock(Good.Stone) < 14 || !v.Mind.HasResourcesForBuilding(yard)) return false;
            int tried = 0;
            for (uint i = 7; i < Around && tried < 6; i++)
            {
                uint at = v.Map.PositionAddSpirally(home.Position, i);
                if (!v.Map.HasOwner(at) || v.Map.GetOwner(at) != v.Player.Index || !v.Game.CanBuildBuilding(at, yard, v.Player)) continue;
                tried++;
                if (BuildAt(v, at, yard)) return true;
            }
            return false;
        }
        if (!v.Game.CanAddTribock(v.Player) || v.Stock(Good.Plank) < 10 || v.Stock(Good.Stone) < 12 || v.Player.GetCompletedBuildingCount(Works.SteelSmelter) == 0 || v.Game.GetFreeKnightCount(v.Player) < 8) return false;
        if (Passage(v, true) is { } way && Engine(v, way.Site)) return true;
        // For a while it looks out for the lanes of the others. Then the own harbour will do.
        if (v.Now / (10 * Minute) % 2 == 0 ||
            v.Game.Tribocks.Exists(t => t.Owner == v.Player.Index && !t.Burning && v.Map.Distance(t.Position, place.Water) <= 12)) return false;
        for (uint i = 61; i < Around; i++)
            if (v.Map.PositionAddSpirally(place.Water, i) is var at && v.Game.CanBuildTribock(v.Player, at) && Engine(v, at)) return true;
        return false;
    }

    static bool Engine(View v, uint at)
    {
        if (!v.Game.SiegeOrder(v.Player, 0, at, 0)) return false;
        v.Game.SiegeOrder(v.Player, 20, v.Game.Tribocks[^1].Index, 1);
        // Otherwise the smiths take every bar, and it is never finished.
        v.Game.SiegeOrder(v.Player, 14, v.Game.Tribocks[^1].Index, 1);
        if (v.Game.GetFlagAtPosition(v.Map.MoveDownRight(at)) is { } flag && (v.Map.Paths(flag.Position) & 0x3f) == 0) v.Mind.LinkFlag(flag);
        return true;
    }

    // An engine on the shore has its work there, even if it cannot drive anywhere.
    internal static bool OnWatch(Tribock t)
    {
        var map = t.World.Map;
        if (!Sails(t.World)) return false;
        for (uint i = 37; i < 217; i++)
            if (map.PositionAddSpirally(t.Position, i) is var at && map.IsDeep(at) && map.WatersAt(at) == map.LargestWaters) return true;
        return false;
    }

    // Every engine in reach takes aim at a foe's ship. One at anchor is hit best, then the nearest.
    static void ShootAtShips(View v)
    {
        if (v.Skill < GuardSkill) return;
        // The prey is gone for good, and another ship comes along.
        foreach (var t in v.Game.Tribocks)
            if (t.Owner == v.Player.Index && t.LiesInWait && v.Game.Ships.Find(s => s.Index == t.Prey) is { } gone && !t.InSight(gone) && v.Game.Ships.Exists(t.InSight))
                v.Game.SiegeOrder(v.Player, 4, t.Index, 0);
        foreach (var t in v.Game.Tribocks)
            if (t.Owner == v.Player.Index && t.Built && t.Prey == 0 && t.Stones > 0 && t.Phase is SiegePhase.Idle or SiegePhase.Ready &&
                v.Game.Ships.Where(t.InSight).OrderBy(s => s.Speed > 0).ThenBy(s => v.Map.Distance(s.Position, t.Position)).ThenBy(s => s.Index).FirstOrDefault() is { } ship)
                v.Game.SiegeOrder(v.Player, 19, t.Index, ship.Index);
    }
}
