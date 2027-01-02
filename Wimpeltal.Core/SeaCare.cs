using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Damaged ships go home first, and nobody lies or lands where an engine of a foe can hit him.
internal static partial class SeaStrategy
{
    const int CareSkill = 15;
    const uint CareKey = 0xF8000000;

    // How many engines of foes throw as far as this water. Everybody can see where they stand.
    internal static int EnginesOver(Game game, uint owner, IEnumerable<uint> waters)
    {
        int count = 0;
        List<uint> tiles = null;
        foreach (var t in game.Tribocks)
        {
            if (!t.Built || t.Burning || game.AreAllies(t.Owner, owner)) continue;
            tiles ??= waters.ToList();
            if (tiles.Exists(at => t.CanFireFrom(t.Position, at, true))) count++;
        }
        return count;
    }

    // For the routes of a rival who thinks ahead: null where no engine of a foe reaches the sea. People steer themselves.
    internal static HashSet<uint> WaterUnderFire(Game game, uint owner)
    {
        if (game.Tribocks.Count == 0 || game.GetPlayer(owner) is not { IsAI: true } player || player.AISkill < CareSkill) return null;
        HashSet<uint> water = null;
        foreach (var t in game.Tribocks)
        {
            if (!t.Built || t.Burning || game.AreAllies(t.Owner, owner)) continue;
            for (int y = -12; y <= 12; y++)
                for (int x = Math.Max(-12, y - 12); x <= Math.Min(12, y + 12); x++)
                    if (game.Map.PositionAdd(t.Position, x, y) is var at && game.Map.IsDeep(at) && t.CanFireFrom(t.Position, at, true)) (water ??= []).Add(at);
        }
        return water;
    }

    static bool UnderFire(View v, uint water) => v.Skill >= CareSkill && water < v.Map.TileCount && EnginesOver(v.Game, v.Player.Index, [water]) > 0;

    // The course in steps of a few fields, from where the ship is now.
    static IEnumerable<uint> Course(Map map, Ship ship)
    {
        uint at = ship.Position;
        yield return at;
        foreach (uint next in ship.Route)
        {
            int dx = map.DistanceX(at, next), dy = map.DistanceY(at, next), parts = map.Distance(at, next) / 4 + 1;
            for (int i = 1; i <= parts; i++) yield return map.PositionAdd(at, dx * i / parts, dy * i / parts);
            at = next;
        }
    }

    // A sound ship survives one stone, a damaged one none. Two engines close a strait.
    static bool TooRisky(View v, Ship ship) =>
        v.Skill >= CareSkill && v.Game.Tribocks.Count != 0 && EnginesOver(v.Game, v.Player.Index, Course(v.Map, ship)) > (ship.Damage > 0 ? 0 : 1);

    static void CareForShips(View v)
    {
        if (v.Skill < CareSkill) return;
        foreach (var ship in v.Ships)
        {
            if (!ship.Built || ship.Landing || ship.Helm || ship.Phase is not (ShipPhase.Anchored or ShipPhase.Sailing)) continue;
            // Whoever is on an errand decides there. Only a damaged one breaks it off.
            bool hurt = ship.Damage > 0;
            if (v.TaskOf(ship) is { } task && !(hurt && ship.Phase == ShipPhase.Sailing && task.Errand != SeaErrand.Found)) continue;
            if (!hurt && !(ship.Phase == ShipPhase.Anchored && UnderFire(v, ship.Position))) continue;
            var haven = v.Houses.Find(b => b.IsOpenHarbour && v.Isle(b) == v.Home && v.Game.SeaPlaceOf(b.Index) is { } p && !UnderFire(v, p.Water));
            if (haven == null || ship.House == haven.Index || v.Shuns(CareKey + ship.Index)) continue;
            v.Shun(CareKey + ship.Index, 5);
            v.Order(9, ship.Index, haven.Index);
        }
    }
}
