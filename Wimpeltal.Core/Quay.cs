using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Where a house at the sea has its water: the berth of a harbour or the place where
// a new ship floats, and the ground that the jetty, the slip and the workers need.
internal sealed class SeaSite
{
    internal uint Water;
    // Of a ship: along the shore at a harbour, inland on the slip of a yard.
    internal int Course;
    // On which side of the slip the house stands, seen from the sea: -1 or 1.
    internal int Side;
    internal List<uint> Ground = [];
}

public partial class Game
{
    // Sea level in steps of height, and how far the ground may rise beside the slip.
    uint SeaLevel => Map.GetHeight(0);
    static readonly int[] SlipRise = [1, 1, 2, 4, 6];

    // The nearest water with free ground in between. Without a player: whoever owns the land.
    internal SeaSite PlanSeaHouse(uint position, Building.Type type, Player player, Building self = null) =>
        !Map.Island ? null : type == Building.Type.Shipyard ? PlanSlip(position, player, self) : PlanJetty(position, player, self);

    internal uint SeaFront(uint position, Player player, Building self = null) => PlanJetty(position, player, self)?.Water ?? Ship.None;

    internal bool CanBuildSeaHouse(uint position, Building.Type type, Player player) => SeafaringUnlocked &&
        CanBuildLarge(position) && !Map.IsQuay(position) && !Map.IsQuay(Map.MoveDownRight(position)) &&
        PlanSeaHouse(position, type, player) != null;

    // Why it cannot stand here: 1 no sea near, 2 only shallow water, 3 too near a yard, 4 too near a harbour,
    // 5 no room on the way to the water; 0 it can, or the site itself is too small.
    internal int SeaHouseObstacle(uint position, Building.Type type, Player player)
    {
        if (!CanBuildLarge(position) || CanBuildSeaHouse(position, type, player)) return 0;
        bool sea = false, deep = false;
        for (uint i = 1; i < 91 && !deep && Map.Island; i++)
        {
            uint at = Map.PositionAddSpirally(position, i);
            sea |= Map.IsSalt(at) && Map.IsInWater(at);
            deep |= Map.IsDeep(at) && Map.WatersAt(at) == Map.LargestWaters;
        }
        if (!deep) return sea ? 2 : 1;
        if (SeaPlaces.Count == 0 || (type == Building.Type.Shipyard ? PlanSlip(position, player, null, true) : PlanJetty(position, player, null, true)) == null) return 5;
        var near = SeaPlaces.MinBy(p => (Map.Distance(p.Water, position), p.House));
        return near.Kind == Building.Type.Shipyard ? 3 : 4;
    }

    // Alone: as if no other harbour or yard were there.
    bool FreeWater(uint water, Building self, bool alone = false) => Map.IsDeep(water) && Map.WatersAt(water) == Map.LargestWaters &&
        (alone || !SeaPlaces.Exists(p => p.House != (self?.Index ?? 0) && Map.Distance(p.Water, water) < 4));

    // Nothing stands or is used here that could not make room. The beach may still belong to nobody.
    bool FreeForQuay(uint at, uint door, Player player, Building self, bool alone = false)
    {
        if (Map.IsInWater(at)) return true;
        return at != door && Map.GetObject(at) is not (Map.Object.Flag or >= Map.Object.SmallBuilding and <= Map.Object.Castle) && Map.Paths(at) == 0 &&
            (alone || !Map.IsQuay(at) || self != null && Map.Quays[at] == self.Index) && !OccupiedByTribock(at) &&
            (player == null || !Map.HasOwner(at) || Map.GetOwner(at) == player.Index);
    }

    SeaSite PlanJetty(uint position, Player player, Building self, bool alone = false)
    {
        if (!Map.Island) return null;
        SeaSite best = null;
        int nearest = int.MaxValue;
        // Three to five fields away: the quay needs room in front of the house.
        for (uint i = 19; i < 91; i++)
        {
            uint water = Map.PositionAddSpirally(position, i);
            if (!FreeWater(water, self, alone)) continue;
            var (x, y) = Map.GroundStep(position, water);
            int away = x * x + y * y;
            // The house hides what lies behind it. Prefer the side that everybody sees.
            if (y < 0) away += away / 4;
            if (away >= nearest || JettyGround(position, water, player, self, alone) is not { } ground) continue;
            int outward = Towards(Map, position, water), course = (outward + (outward < 3 ? 1 : 2)) % 6;
            // No berth without a lane beside it.
            if (LaneOf(position, water, course) == Ship.None) continue;
            nearest = away;
            best = new SeaSite { Water = water, Ground = ground, Course = course };
        }
        return best;
    }

    // The fields under the jetty. Null: something is in the way.
    List<uint> JettyGround(uint position, uint water, Player player, Building self, bool alone = false)
    {
        var ground = new List<uint>();
        uint door = Map.MoveDownRight(position);
        var (lx, ly) = Map.GroundStep(position, water);
        for (uint at = position; at != water;)
        {
            // Straight on: the neighbour next to the line that brings us nearer.
            uint best = Ship.None;
            long off = long.MaxValue;
            for (int d = 0; d < 6; d++)
            {
                uint next = Map.Move(at, (Direction)d);
                if (Map.Distance(next, water) >= Map.Distance(at, water)) continue;
                var (x, y) = Map.GroundStep(position, next);
                long side = Math.Abs((long)x * ly - (long)y * lx);
                if (side < off) { off = side; best = next; }
            }
            if (best == Ship.None) return null;
            at = best;
            if (at == water || Map.IsInWater(at)) continue;
            if (!FreeForQuay(at, door, player, self, alone)) return null;
            ground.Add(at);
        }
        return ground;
    }

    // The slip runs beside the house, two rows away, so that the shed never covers the ship.
    SeaSite PlanSlip(uint position, Player player, Building self, bool alone = false)
    {
        SeaSite best = null;
        int lowest = int.MaxValue;
        for (int inland = 0; inland < 6; inland++)
            for (int side = -1; side <= 1; side += 2)
                for (int far = 2; far <= 3; far++)
                {
                    var aside = Beside(inland, side).Reverse();
                    uint axis = Map.Move(Map.Move(position, aside), aside);
                    for (int i = 0; i < far; i++) axis = Map.Move(axis, ((Direction)inland).Reverse());
                    var (x, y) = Map.GroundStep(axis, position);
                    var (dx, dy) = Map.GroundStep(axis, Map.Move(axis, (Direction)inland));
                    // The bow lies about 125 from the floating place, the shed beside it.
                    int along = (x * dx + y * dy) / (dy == 0 ? 32 : 36), cost = Math.Abs(along - 125);
                    // Seen from the front, the house stands behind the ship.
                    if (y > 0) cost += 30;
                    if (cost >= lowest || SlipGround(position, axis, inland, side, player, self, alone) is not { } ground) continue;
                    lowest = cost;
                    best = new SeaSite { Water = axis, Course = inland, Side = side, Ground = ground };
                }
        return best;
    }

    static Direction Beside(int course, int side) => (Direction)((course + side + 6) % 6);

    List<uint> SlipGround(uint position, uint water, int inland, int side, Player player, Building self, bool alone = false)
    {
        if (!FreeWater(water, self, alone)) return null;
        var ground = new List<uint>();
        uint door = Map.MoveDownRight(position), at = Map.Move(water, (Direction)inland);
        for (int step = 2; step <= 5; step++)
        {
            at = Map.Move(at, (Direction)inland);
            // The stern hangs over the beach, the bow stands on firm ground.
            if (step > 3 && Map.IsInWater(at)) return null;
            foreach (uint field in new[] { at, Map.Move(at, Beside(inland, side)), Map.Move(at, Beside(inland, -side)) })
            {
                if (field == position || !FreeForQuay(field, door, player, self, alone)) return null;
                if (Map.IsInWater(field)) continue;
                if (Map.GetHeight(field) > SeaLevel + SlipRise[step - 1] + (field == at ? 0 : 1)) return null;
                ground.Add(field);
            }
        }
        return ground;
    }

    internal void OpenSeaPlace(Building house)
    {
        if (!IsSeaHouse(house.BuildingType) || SeaPlaceOf(house.Index) != null) return;
        var site = PlanSeaHouse(house.Position, house.BuildingType, GetPlayer(house.Player), house) ??
            PlanSeaHouse(house.Position, house.BuildingType, null, house);
        if (site == null) return;
        foreach (uint at in site.Ground)
        {
            Map.Quays[at] = house.Index;
            // Trees and stones make room for the workers.
            if (Map.GetObject(at) != Map.Object.None) Map.SetObject(at, Map.Object.None, -1);
        }
        // The shed is open on all sides: no tree grows through its benches.
        if (house.BuildingType == Building.Type.Shipyard)
            for (uint i = 1; i < 7; i++)
                if (Map.PositionAddSpirally(house.Position, i) is var at && Map.GetObject(at) is > Map.Object.Flag and not (>= Map.Object.SmallBuilding and <= Map.Object.Castle))
                    Map.SetObject(at, Map.Object.None, -1);
        SeaPlaces.Add(new SeaPlace { House = house.Index, Kind = house.BuildingType, Water = site.Water, Course = site.Course, Side = site.Side, Ground = site.Ground });
    }

    void MarkQuays()
    {
        Map.Quays.Clear();
        foreach (var place in SeaPlaces)
            foreach (uint at in place.Ground) Map.Quays[at] = place.House;
    }

    // Only for the first saves of the test version, which did not keep these fields.
    List<uint> GroundOf(SeaPlace place, Building house) => (place.Kind == Building.Type.Harbour
        ? JettyGround(house.Position, place.Water, null, house)
        : SlipGround(house.Position, place.Water, place.Course, place.Side, null, house)) ?? [];
}
