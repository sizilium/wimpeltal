using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// Co-op between islands. No donkey gets there, so an empty ship takes along what the merchant would
// send. What a partner lacks and what can be spared is decided by the same rule as on land.
internal static partial class SeaStrategy
{
    const uint GiftKey = 0xF3000000, ShipKey = 0xF7000000, GiftTime = 25 * Minute;
    const int LeastGift = 3;

    static Good[] GiftFor(View v, uint house)
    {
        if (v.Game.GetBuilding(house) is not { } there || v.Game.GetPlayer(there.Player) is not { } ally) return [];
        var mine = v.Game.TradeStock(v.Player.Index);
        var load = CoopStrategy.Pack(v.Game, v.Player, ally, v.Skill, mine).load.ToList();
        // A ship carries twice what a donkey does: whatever lies here in plenty and is scarce over there.
        var theirs = CoopStrategy.ProjectedStock(v.Game, ally);
        foreach (var good in plenty.OrderBy(g => theirs[(int)g]))
        {
            int spare = mine[(int)good] - Plenty, lacking = Scarce - theirs[(int)good];
            if (load.Contains(good)) continue;
            for (int n = Math.Min(Math.Min(spare, lacking) / 2, 6); n > 0 && load.Count < Ship.Hold; n--) load.Add(good);
        }
        return load.ToArray();
    }

    const int Plenty = 14, Scarce = 12;
    static readonly Good[] plenty = [Good.Stone, Good.Plank, Good.Coal, Good.IronOre, Good.Steel, Good.GoldBar, Good.Fish, Good.Bread, Good.Meat];

    static bool HasPartner(View v) => v.Game.TeamPlanning && v.Skill >= 12 && v.Game.Players.Any(p => CoopStrategy.Partner(v.Game, v.Player, p) && HomeIsle(p) != v.Home);

    // The harbours of partners on their own islands, where this ship may call.
    static IEnumerable<Building> PartnerQuays(View v, Ship ship) => v.Game.SeaPlaces.OrderBy(p => p.House)
        .Where(p => v.Game.GetBuilding(p.House) is { } there && there.Player != v.Player.Index && v.Game.OpenHarbour(p.House, v.Player.Index) &&
            v.Game.GetPlayer(there.Player) is { } ally && CoopStrategy.Partner(v.Game, v.Player, ally) &&
            v.Map.IsleAt(there.Position) == HomeIsle(ally) && v.Map.WatersAt(p.Water) == v.Map.WatersAt(ship.Position))
        .Select(p => v.Game.GetBuilding(p.House));

    // A standing route to a partner. What goes aboard follows what is lacking there and can be spared here.
    static bool Trade(View v, Ship ship, Building home)
    {
        if (!HasPartner(v) || v.Shores.Count() == 0 && WantsColony(v) || v.Player.EmergencyProgramActive) return false;
        uint key = ShipKey + ship.Index;
        if (ship.Gives && v.Shuns(key)) return true;
        var quay = PartnerQuays(v, ship).Select(b => (b, load: GiftFor(v, b.Index).Length)).Where(o => o.load >= LeastGift)
            .OrderByDescending(o => o.load).ThenBy(o => o.b.Index).Select(o => o.b).FirstOrDefault();
        // Nobody lacks anything just now: the old route without a load, until somebody does.
        quay ??= ship.Gives ? v.Game.GetBuilding(ship.Partner) : null;
        if (quay == null || (!ship.Gives || ship.Partner != quay.Index) && !v.Order(3, ship.Index, home.Index, quay.Index)) return false;
        v.Shun(key, 4);
        var load = new int[Ship.Goods];
        int room = Ship.Hold;
        foreach (var goods in GiftFor(v, quay.Index).GroupBy(g => g))
        {
            int count = Math.Min(goods.Count() + 1 & ~1, room);
            load[(int)goods.Key] = count;
            room -= count;
        }
        for (uint good = 0; good < Ship.Goods; good++) if (ship.Gift[good] > load[good]) v.Order(5, ship.Index, good, (uint)load[good]);
        for (uint good = 0; good < Ship.Goods; good++) if (ship.Gift[good] < load[good]) v.Order(5, ship.Index, good, (uint)load[good]);
        return true;
    }

    static bool SendGift(View v, Building home)
    {
        var game = v.Game;
        if (!game.TeamPlanning || v.Shuns(GiftKey) || v.Player.EmergencyProgramActive || v.Player.FightingAtGate(v.Player.CastlePosition)) return false;
        // One that comes home empty or lies there. A colony keeps at least one ship.
        if (v.Ships.Count(s => Supplies(v, s)) < 2 && v.Shores.Any(b => b.IsDone) ||
            (v.Ships.Find(s => s.Built && !s.Gives && s.House == home.Index && s.Loaded == 0 && s.Damage == 0 && !s.Landing && s.Phase is ShipPhase.Docked or ShipPhase.Sailing) ??
            // Where the stores are full the next load is always aboard already. It goes ashore again.
            v.Ships.Find(s => Supplies(v, s) && s.House == home.Index && s.Loaded == s.Cargo.Sum() && s.Damage == 0 && !s.Landing && s.Phase == ShipPhase.Docked)) is not { } ship) return false;
        v.Shun(GiftKey, 3);
        foreach (var there in PartnerQuays(v, ship).ToList())
        {
            if (GiftFor(v, there.Index).Length < LeastGift || ship.Auto && !v.Order(4, ship.Index, 0)) continue;
            if (ship.Phase == ShipPhase.Docked)
                for (uint good = 0; good < Ship.Goods; good++) if (ship.Plan[good] != 0) v.Order(5, ship.Index, good, 0);
            v.Plan.Tasks.Add(new SeaTask { Ship = ship.Index, Errand = SeaErrand.Gift, Goal = there.Index, Since = v.Now });
            return true;
        }
        return false;
    }

    static void Gift(View v, Ship ship, SeaTask task, Building home)
    {
        if (ship.Phase is ShipPhase.Launching or ShipPhase.Sailing) return;
        uint waited = v.Now - task.Since;
        bool docked = ship.Phase == ShipPhase.Docked, there = docked && ship.House == task.Goal, here = docked && home != null && ship.House == home.Index;
        if (home != null && waited < GiftTime && v.Game.OpenHarbour(task.Goal, v.Player.Index))
        {
            if (there && ship.Loaded != 0) { Ashore(); return; }
            if (here && ship.Loaded != 0 && ship.Plan.Sum() == 0 && waited < 5 * Minute) return;
            if (here && ship.Plan.Sum() == 0 && ship.Loaded == 0 && waited < 15 * Minute)
            {
                var load = GiftFor(v, task.Goal);
                if (load.Length >= LeastGift)
                {
                    foreach (var goods in load.GroupBy(g => g)) v.Order(5, ship.Index, (uint)goods.Key, (uint)goods.Count());
                    // The time for loading counts from here.
                    task.Since = v.Now;
                    return;
                }
            }
            else if (here && ship.Loaded < ship.Plan.Sum() && waited < 5 * Minute) return;
            else if (!there && ship.Loaded > (here ? 1 : 0))
            {
                if (docked || ship.House != task.Goal) v.Order(9, ship.Index, task.Goal);
                return;
            }
            else if (!docked && ship.Loaded == 0 && waited < 12 * Minute)
            {
                if (ship.House != home.Index) v.Order(9, ship.Index, home.Index);
                return;
            }
        }
        // Back to its own route.
        v.Shun(GiftKey, 8);
        EndErrand(v, task);
        if (docked) Ashore();
        if (home != null) GiveRoutes(v, home);

        void Ashore()
        {
            for (uint good = 0; good < Ship.Goods; good++)
                if (ship.Plan[good] != 0) v.Order(5, ship.Index, good, 0);
        }
    }
}
