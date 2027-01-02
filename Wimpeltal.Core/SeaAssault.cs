using System;
using System.Linq;

namespace Wimpeltal;

// War across the sea. A strong and warlike rival fills a ship with knights, lands beside a house of
// the enemy that it can take, goes on to the next one from there, and comes home when it gets too hot.
internal static partial class SeaStrategy
{
    // The first minute of a landing, 0 for characters that leave others alone.
    internal static int AssaultMinute(PlayerFace face) => face switch
    {
        PlayerFace.HomenDoublehorn => 90,
        PlayerFace.Sollok => 100,
        PlayerFace.Rasparuk or PlayerFace.Frollin => 120,
        _ => 0
    };

    const int AssaultSkill = 30, LeastParty = 4, KnightsAtHome = 6;
    const uint AssaultKey = 0xF4000000, HouseKey = 0xF6000000, AssaultTime = 40 * Minute;
    // Until then weak realms are left in peace.
    const uint Truce = 180 * Minute;

    static bool FitToFight(View v, Player foe) => v.Now >= Truce ||
        (foe.IsAI ? foe.AISkill >= 15 : foe.TotalKnightCount * 5 >= v.Player.TotalKnightCount * 2);

    // Knights that can go without leaving the castle bare.
    static int Spare(View v) => Math.Min(Ship.Hold, v.Game.GetFreeKnightCount(v.Player) - KnightsAtHome);

    static bool Warlike(View v) => AssaultMinute(v.Player.StrategyFace) is > 0 and var minute && v.Skill >= AssaultSkill && v.Mind.CanAttack &&
        v.Now >= minute * Minute && !v.Player.EmergencyProgramActive && !v.Player.CastleUnderSiege && !v.Player.FightingAtGate(v.Player.CastlePosition);

    static int Defenders(Game game, Building house)
    {
        int inside = house.BuildingType == Building.Type.Harbour && !house.IsColonySite ? game.StoredDefender(house) == null ? 0 : 2 : house.AvailablePatrolKnights;
        // The neighbours come to help.
        foreach (var b in game.Buildings)
            if (b.Index != 0 && b != house && b.Player == house.Player && b.IsDone && !b.IsBurning && b.IsMilitary() && game.Map.Distance(b.Position, house.Position) <= 8)
                inside += Math.Max(0, b.AvailablePatrolKnights - 1) / 2;
        return inside;
    }

    static bool Winnable(View v, Building house, int men) => Defenders(v.Game, house) is var defenders && men >= defenders + 2 &&
        AIStrategy.WorthRisk(v.Skill * v.Skill, v.Player.KnightMorale, men, defenders, house.BuildingType == Building.Type.Castle ? 22 : 0);

    // A harbour is worth most: it opens the whole island. A castle ends the war.
    static int Prize(View v, Building house, uint from) => (house.BuildingType switch
    {
        Building.Type.Castle => 60,
        Building.Type.Harbour => 50,
        Building.Type.Fortress => 30,
        Building.Type.Tower => 22,
        _ => 15
    }) - 4 * Defenders(v.Game, house) - v.Map.Distance(from, house.Position) / 4;

    // Farther inland nobody marches from a boat.
    internal static bool NearTheSea(Map map, uint at) => map.IsleAt(at) is >= 0 and var isle &&
        Array.Exists(map.ShoreOf(isle), p => map.Distance(p, at) <= Game.LandingMarch);

    static Building ChooseTarget(View v, uint from, int men, int reach)
    {
        Building best = null;
        int most = int.MinValue;
        foreach (var b in v.Game.Buildings)
        {
            if (b.Index == 0 || v.Game.HostileHouse(b.Index, v.Player.Index) == null || v.Map.IsleAt(b.Position) == v.Home || v.Map.Distance(from, b.Position) > reach ||
                v.Shuns(HouseKey + b.Index) || !FitToFight(v, v.Game.GetPlayer(b.Player)) || !Winnable(v, b, men)) continue;
            int prize = Prize(v, b, from);
            if (prize <= most || !NearTheSea(v.Map, b.Position)) continue;
            (most, best) = (prize, b);
        }
        return best;
    }

    static bool SendAssault(View v, Building home)
    {
        if (!Warlike(v) || v.Shuns(AssaultKey) || Spare(v) < LeastParty) return false;
        // One that comes home empty or lies there. Goods on board go ashore first.
        var ship = v.Ships.Find(s => s.Built && s.House == home.Index && !s.Landing && s.Damage == 0 && s.Settlers == 0 &&
            (s.Phase == ShipPhase.Docked || s.Phase == ShipPhase.Sailing && s.Loaded == 0));
        if (ship == null) return false;
        v.Shun(AssaultKey, 1);
        if (ChooseTarget(v, v.Player.CastlePosition, Spare(v), int.MaxValue) is not { } target) { v.Shun(AssaultKey, 5); return false; }
        // Without a beach in reach of the house nobody lands there.
        if (v.Game.PlanLanding(ship, target.Position) is not { } plan || UnderFire(v, plan.Water)) { v.Shun(HouseKey + target.Index, 60); return false; }
        if (ship.Auto && !v.Order(4, ship.Index, 0)) return false;
        v.Plan.Tasks.Add(new SeaTask { Ship = ship.Index, Errand = SeaErrand.Assault, Goal = target.Index, Since = v.Now });
        return true;
    }

    static void Assault(View v, Ship ship, SeaTask task, Building home)
    {
        if (ship.Phase is ShipPhase.Launching || ship.Beaching == 1) return;
        uint waited = v.Now - task.Since;
        int men = ship.Troops.Count + ship.Party.Count;
        var target = v.Game.HostileHouse(task.Goal, v.Player.Index);
        bool docked = ship.Phase == ShipPhase.Docked, here = docked && (home != null ? ship.House == home.Index : v.Houses.Exists(b => b.Index == ship.House));

        if (ship.Beaching == 2)
        {
            if (ship.Recall) return;
            if (ship.Assaults)
            {
                // Too few are left for what is waiting there.
                if (ship.MenAshore && (men < 2 || target != null && men < Defenders(v.Game, target)))
                {
                    v.Shun(HouseKey + task.Goal, 25);
                    v.Order(14, ship.Index, 0);
                    task.Goal = 0;
                }
                // Nobody is left to come back.
                else if (!ship.MenAshore && men == 0) { v.Shun(HouseKey + task.Goal, 25); GoHome(); }
                return;
            }
            if (ship.MenAshore) return;
            // Taken. From here to the next house, as long as enough are left.
            if (task.Goal != 0 && waited < AssaultTime && men >= LeastParty &&
                ChooseTarget(v, ship.Shore, men, Game.LandingMarch) is { } next && v.Order(13, ship.Index, next.Position)) { task.Goal = next.Index; return; }
            GoHome();
            return;
        }
        if (here)
        {
            // Back again, or the target is gone: everybody ashore.
            if (task.Goal == 0 || target == null || home == null || waited > 8 * Minute)
            {
                if (ship.KnightsWanted != 0) v.Order(5, ship.Index, Ship.Knights, 0);
                if (ship.ArchersWanted != 0) v.Order(5, ship.Index, Ship.Bows, 0);
                if (men + (home != null ? ship.Archers : 0) != 0 && waited < AssaultTime + 20 * Minute) return;
                v.Shun(AssaultKey, 12 - v.Skill / 8);
                EndErrand(v, task);
                if (home != null) GiveRoutes(v, home);
                return;
            }
            for (uint good = 0; good < Ship.Goods; good++)
                if (ship.Plan[good] != 0) v.Order(5, ship.Index, good, 0);
            if (ship.KnightsWanted == 0)
            {
                // No more than the house needs, and a few archers behind them.
                int needed = Math.Min(Ship.Hold, Defenders(v.Game, target) * 3 / 2 + 5), archers = Math.Min(3, ship.ArchersNear(home).Count());
                int knights = Math.Min(Math.Min(needed, Ship.Hold - archers), Spare(v));
                if (knights < LeastParty || !v.Order(5, ship.Index, Ship.Knights, (uint)knights)) { task.Goal = 0; return; }
                if (archers > 0) v.Order(5, ship.Index, Ship.Bows, (uint)archers);
                task.Since = v.Now;
                return;
            }
            if (ship.Troops.Count < ship.KnightsWanted && waited < 4 * Minute) return;
            if (men < LeastParty || !Winnable(v, target, men) || !v.Order(13, ship.Index, target.Position))
            {
                v.Shun(HouseKey + task.Goal, 20);
                task.Goal = 0;
            }
            return;
        }
        if (ship.Phase == ShipPhase.Sailing)
        {
            // On the way there and the house has changed hands or got a strong garrison.
            if (ship.Shore != Ship.None && task.Goal != 0 && (target == null || TooRisky(v, ship) || men < Defenders(v.Game, target))) { v.Shun(HouseKey + task.Goal, 20); GoHome(); }
            return;
        }
        if (men > 0 && target != null && waited < AssaultTime && v.Order(13, ship.Index, target.Position)) return;
        // Called back from over there to take the knights aboard.
        if (men == 0 && target != null && waited < 8 * Minute) { Steer(); return; }
        GoHome();

        void GoHome()
        {
            task.Goal = 0;
            if (home == null && men == 0) EndErrand(v, task);
            Steer();
        }

        void Steer()
        {
            // The harbour at home is gone: any other own one takes the men.
            var haven = home ?? v.Houses.Find(b => b.IsOpenHarbour);
            if (haven != null && (docked || ship.House != haven.Index || ship.Beaching != 0)) v.Order(9, ship.Index, haven.Index);
        }
    }
}
