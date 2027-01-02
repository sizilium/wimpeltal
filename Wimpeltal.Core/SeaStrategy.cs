using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal;

// What a rival has in mind at sea. Everything else is read from the world at every review.
internal sealed class SeaPlan
{
    internal uint Owner, Next;
    // The island at home is not enough. Among many small ones that goes without saying.
    internal bool Called;
    // The island looked at, how far along its coast, and the best landing place there so far.
    internal int Isle = -1, Cursor, Score;
    internal uint Best = Ship.None;
    internal readonly List<SeaTask> Tasks = [];
    // Places, islands and houses that did not work out, and until when they are left alone.
    internal readonly List<(uint What, uint Until)> Shunned = [];
}

internal enum SeaErrand : byte { Found, Knights, Gift, Assault }

// An errand that a ship is sent on by hand. All other ships follow their routes.
internal sealed class SeaTask
{
    internal uint Ship, Goal, Since;
    internal SeaErrand Errand;
}

// Rivals at sea: yard, harbour, ship, a colony, and what it needs. They give the same
// orders as a player, pay the same and see the same. Further errands, such as a landing
// of troops, are added as a SeaErrand with a method of its own.
internal static partial class SeaStrategy
{
    const uint None = Ship.None;
    const uint Minute = 60;

    // How a character takes to the sea. Start and number of colonies; what it looks for ashore.
    internal readonly record struct Taste(int Delay, int Colonies, int Posts, int Ore = 2, int Wood = 2, int Stone = 2, int Room = 2, int Foes = 2);

    internal static Taste TasteOf(PlayerFace face) => face switch
    {
        // Peace and trade: early and far from everybody.
        PlayerFace.LadyAmalie => new(-2, 1, 1, Foes: 4),
        PlayerFace.Kallina => new(-3, 1, 1, Room: 3),
        PlayerFace.CountAldaba => new(-2, 1, 1, Room: 4),
        PlayerFace.KingRolph => new(-1, 1, 1, Wood: 4, Stone: 4),
        PlayerFace.KumpyOnefinger => new(-1, 0, 1, Ore: 5),
        // More posts on every shore.
        PlayerFace.Frollin => new(0, 0, 3),
        PlayerFace.Rasparuk => new(0, 0, 2, Stone: 3),
        PlayerFace.Balduin => new(1, 0, 2, Foes: 3),
        // Looks for a neighbour rather than for peace.
        PlayerFace.HomenDoublehorn => new(3, 0, 2, Foes: 0),
        PlayerFace.Sollok => new(2, 0, 2, Foes: 1),
        _ => new(0, 0, 1)
    };

    // ---- How often, when and how much, by skill ----
    internal static uint ReviewEvery(int skill) => (uint)(20 - skill * 3 / 10);
    // The first minute in which a rival thinks of the sea at all.
    internal static int FirstMinute(int skill, PlayerFace face) => Math.Max(6, (skill >= 20 ? 28 - skill / 2 : 44 - skill * 8 / 5) + TasteOf(face).Delay);
    internal static int MostColonies(int skill, PlayerFace face, uint seconds) => skill < 10 ? 1 :
        Math.Min(5, 1 + skill / 20 + TasteOf(face).Colonies + (int)(seconds / (90 * Minute)));
    static int SitesAtOnce(int skill) => skill >= 30 ? 3 : skill >= 15 ? 2 : 1;

    // On one island for all nobody needs a ship to get anywhere.
    internal static bool Sails(Game game) => game.SeafaringUnlocked && game.Map.Isles.Count > 1;

    internal static int HomeIsle(Player player) => player.Game.Map.IsleAt(player.CastlePosition);

    // The ordinary planner thinks of the castle's island. Colonies have their own, below.
    internal static IEnumerable<Building> AtHome(Player player, IEnumerable<Building> houses)
    {
        if (!Sails(player.Game) || !player.HasCastle) return houses;
        int home = HomeIsle(player);
        return houses.Where(b => b.Index != 0 && player.Game.Map.IsleAt(b.Position) == home);
    }

    internal static bool OnHomeIsle(Player player, uint at) => !Sails(player.Game) || !player.HasCastle || player.Game.Map.IsleAt(at) == HomeIsle(player);

    internal static bool Called(Player player) => player.Game.Map.Geometry.Archipelago || player.Game.SeaPlans.Exists(p => p.Owner == player.Index && p.Called);

    // On a large island with everything on it nobody needs the sea. Only a real want counts:
    // no iron, no coal, no gold that is asked for, no stones, or hardly a free field left.
    const int FirstWant = 45;
    static bool InWant(AI mind, Game game, Player player, int home)
    {
        if (game.GameTime < FirstWant * Minute) return false;
        var missing = mind.GetMissingMineral(game);
        var map = game.Map;
        int free = 0, stones = 0;
        bool hope = missing == Map.Minerals.None || mind.HasMineralInTerritory(game, missing);
        foreach (uint at in map.Isles[home].Tiles)
        {
            if (map.HasOwner(at) && map.GetOwner(at) != player.Index) continue;
            if (!map.HasOwner(at))
            {
                free++;
                // The weaker ones only see that there are mountains.
                hope |= mind.KnowsMinerals ? map.GetResourceType(at) == missing && map.GetResourceAmount(at) != 0 : IsRock(map, at);
            }
            if (map.GetObject(at) is >= Map.Object.Stone0 and <= Map.Object.Stone7) stones++;
        }
        return !hope || free < 60 || stones == 0 && game.GetResourceAmountInInventories(player, Good.Stone) < 10 &&
            player.GetTotalBuildingCount(Works.StoneMine) == 0;
    }

    static SeaPlan PlanOf(Game game, uint owner)
    {
        foreach (var plan in game.SeaPlans)
            if (plan.Owner == owner) return plan;
        var fresh = new SeaPlan { Owner = owner, Called = game.Map.Geometry.Archipelago };
        game.SeaPlans.Add(fresh);
        return fresh;
    }

    // One look at the realm, made once per review.
    sealed class View
    {
        internal AI Mind;
        internal Game Game;
        internal Player Player;
        internal SeaPlan Plan;
        internal int Skill, Home;
        internal Taste Taste;
        internal List<Building> Houses;
        internal List<Ship> Ships;
        internal Map Map => Game.Map;
        internal uint Now => Game.GameTime;
        internal int Isle(Building b) => Map.IsleAt(b.Position);
        internal int Stock(Good good) => (int)Game.GetResourceAmountInInventories(Player, good);
        internal Building HomeHarbour => Houses.Find(b => b.BuildingType == Works.Harbour && b.IsDone && Isle(b) == Home);
        internal IEnumerable<Building> Shores => Houses.Where(b => b.BuildingType == Works.Harbour && Isle(b) != Home);
        internal SeaTask TaskOf(Ship ship) => Plan.Tasks.Find(t => t.Ship == ship.Index);
        internal bool Shuns(uint what) => Plan.Shunned.Exists(s => s.What == what);
        internal void Shun(uint what, int minutes)
        {
            Plan.Shunned.RemoveAll(s => s.What == what);
            if (Plan.Shunned.Count < 200) Plan.Shunned.Add((what, Now + (uint)minutes * Minute));
        }
        internal bool Order(uint action, uint id, uint value, uint extra = 0) => Game.SeaOrder(Player, action, id, value, extra);
    }

    // Keys for things that are no place on the map.
    const uint IsleKey = 0xF0000000, TradeKey = 0xF1000000, ShoreKey = 0xF2000000;

    static View Look(AI mind, Game game, Player player) => new()
    {
        Mind = mind, Game = game, Player = player, Plan = PlanOf(game, player.Index), Skill = player.AISkill, Home = HomeIsle(player),
        Taste = TasteOf(player.StrategyFace),
        Houses = game.GetPlayerBuildings(player).Where(b => b.Index != 0 && !b.IsBurning).OrderBy(b => b.Index).ToList(),
        Ships = game.Ships.Where(s => s.Owner == player.Index && s.Phase != ShipPhase.Sinking).ToList()
    };

    internal static void Update(AI mind, Game game, Player player)
    {
        if (!player.IsAI || !player.HasCastle || !Sails(game)) return;
        int skill = player.AISkill;
        // The shores of one island at a time, long before anybody asks for them.
        if (!game.Map.PrepareShores()) return;
        if (game.GameTime < FirstMinute(skill, player.StrategyFace) * Minute) return;
        var plan = PlanOf(game, player.Index);
        if (!plan.Called)
        {
            if (game.GameTime < plan.Next || HomeIsle(player) is not (>= 0 and var isle)) return;
            plan.Next = game.GameTime + 2 * Minute + player.Index;
            plan.Called = InWant(mind, game, player, isle);
            return;
        }
        if (plan.Isle >= 0) SearchOn(game, player, plan);
        if (game.GameTime < plan.Next) return;
        // Ships and houses in turn, never both in one step: an even time is one for the ships.
        bool ships = plan.Next % 2 == 0;
        plan.Next = game.GameTime + ReviewEvery(skill) / 2;
        if (plan.Next % 2 == 0 == ships) plan.Next++;
        plan.Shunned.RemoveAll(s => s.Until <= game.GameTime);
        var v = Look(mind, game, player);
        if (v.Home < 0) return;
        // Ships at sea are looked after in any case. New plans wait for quiet times.
        if (ships) { ShootAtShips(v); SteerShips(v); return; }
        if (player.EmergencyProgramActive || player.CastleUnderSiege || player.FightingAtGate(player.CastlePosition)) return;
        if (!BasicsDone(v))
        {
            // Full stores lie idle while the sawmill is being built. Who knows the sea looks after its coast by then.
            if (skill >= 20 && game.GameTime < 40 * Minute && v.Houses.Exists(b => b.BuildingType == Works.Sawmill) &&
                v.Stock(Good.Plank) >= 16 && v.Stock(Good.Stone) >= 10) BuildSeaHouses(v);
            return;
        }
        if (Smelter(v) || Timber(v)) return;
        if (BuildSeaHouses(v)) return;
        if (GuardCoast(v)) return;
        OrderShip(v);
        Stage(v);
        foreach (var shore in v.Shores.ToList())
        {
            // Already while it is being built: then what is left aboard goes ashore there and not home again.
            Provide(v, shore);
            if (shore.IsDone && Settle(v, shore)) return;
        }
    }

    static bool BasicsDone(View v) =>
        v.Player.GetCompletedBuildingCount(Works.Sawmill) > 0 && v.Player.GetCompletedBuildingCount(Works.Lumberjack) > 0 &&
        (v.Player.GetCompletedBuildingCount(Works.Stonecutter) > 0 || v.Stock(Good.Stone) >= 12) &&
        (v.Player.GetCompletedBuildingCount(Works.Hut) > 0 || !v.Mind.CanExpand);

    // One feller does not provide for a fleet and for two islands. Boards are what every rival runs
    // out of first, while stones pile up: a feller more when the store is empty, and a forester for each.
    static bool Timber(View v)
    {
        int Here(Works type) => v.Houses.Count(b => b.BuildingType == type && v.Isle(b) == v.Home);
        bool Underway(Works type) => v.Houses.Exists(b => b.BuildingType == type && !b.IsDone && v.Isle(b) == v.Home);
        bool Try(Works type)
        {
            if (Underway(type) || v.Shuns(TradeKey + (uint)type) || !v.Mind.HasResourcesForBuilding(type)) return false;
            v.Shun(TradeKey + (uint)type, 10 - v.Skill / 6);
            v.Mind.PushState(v.Mind.CreateState(AI.State.BuildBuilding, type));
            return true;
        }
        int fellers = Here(Works.Lumberjack), logs = v.Stock(Good.Lumber);
        int most = Math.Min(5, 1 + v.Skill / 15 + (int)(v.Now / (40 * Minute)));
        // The boards of the first ship come before everything that only pays later.
        if (!v.Ships.Exists(s => s.Built) && Venturing(v.Player)) return fellers < Math.Min(most, 3) && logs < 6 && Try(Works.Lumberjack);
        if (logs >= 10 && v.Stock(Good.Plank) < 20 && Here(Works.Sawmill) < 2 && fellers > 2) return Try(Works.Sawmill);
        if (fellers > 1 && Here(Works.Forester) < fellers && Try(Works.Forester)) return true;
        return fellers < most && logs < 6 && v.Stock(Good.Plank) < 12 + v.Skill / 2 && Try(Works.Lumberjack);
    }

    // Ore and coal pile up, and the next ship waits for its steel: any place at home will do for the first smelter.
    static bool Smelter(View v)
    {
        const Works type = Works.SteelSmelter;
        if (v.Houses.Exists(b => b.BuildingType == type) || v.Shuns(TradeKey + (uint)type) || v.Stock(Good.Steel) >= 3 || v.Stock(Good.IronOre) < 5 ||
            v.Stock(Good.Coal) < 5 || !v.Mind.HasResourcesForBuilding(type)) return false;
        v.Shun(TradeKey + (uint)type, 4);
        int tried = 0;
        foreach (uint at in OwnLand(v, v.Home).OrderBy(p => v.Map.Distance(v.Player.CastlePosition, p)).ThenBy(p => p))
        {
            if (!v.Game.CanBuildBuilding(at, type, v.Player)) continue;
            if (BuildAt(v, at, type)) return true;
            if (++tried == 8) break;
        }
        return false;
    }

    // A post of its own on another island.
    static bool Settled(Game game, Player player)
    {
        int home = HomeIsle(player);
        foreach (var b in game.Buildings)
            if (b.Index != 0 && b.Player == player.Index && b.IsDone && !b.IsBurning && b.IsMilitary(false) && game.Map.IsleAt(b.Position) != home) return true;
        return false;
    }

    // On the way to the first colony. Bows and their galleries wait that long, because
    // they take the boards and the steel of the ship. Not for ever: a rival that gets nowhere goes on as usual.
    internal static bool Venturing(Player player)
    {
        var game = player.Game;
        if (!player.IsAI || !Sails(game) || !player.HasCastle || player.EmergencyProgramActive || !Called(player)) return false;
        uint first = (uint)FirstMinute(player.AISkill, player.StrategyFace) * Minute;
        return game.GameTime >= first && game.GameTime < first + 90 * Minute && !Settled(game, player);
    }

    // Boards and stones that the next step at sea needs. Other new sites leave them alone.
    internal static (uint Planks, uint Stones) Reserve(AI mind, Player player, Works type)
    {
        var game = player.Game;
        if (!player.IsAI || !Sails(game) || !player.HasCastle || player.EmergencyProgramActive || !Called(player) ||
            type is Works.Sawmill or Works.Lumberjack or Works.Stonecutter or Works.Forester or Works.Harbour or Works.Shipyard ||
            type is Works.Hut or Works.SteelSmelter && player.GetCompletedBuildingCount(type) == 0 ||
            game.GameTime < FirstMinute(player.AISkill, player.StrategyFace) * Minute) return (0, 0);
        int home = HomeIsle(player);
        if (!Venturing(player)) return ForShores(game, player, home);
        bool yard = false, harbour = false, colony = false;
        foreach (var place in game.SeaPlaces)
            if (game.GetBuilding(place.House) is { IsBurning: false } b && b.Player == player.Index)
            {
                if (place.Kind == Works.Harbour && game.Map.IsleAt(b.Position) != home) colony = true;
                else if (place.Kind == Works.Harbour) harbour = true;
                else yard = true;
                // Diggers and builders are few. The next one free goes to the coast, not to one more hut.
                if (!b.IsDone && !b.HasSerf && player.AISkill >= 30 && game.Map.IsleAt(b.Position) == home) return (99, 99);
            }
        var ship = game.Ships.Find(s => s.Owner == player.Index && s.Phase != ShipPhase.Sinking);
        // One road leads out of the castle. While the ship waits for its boards, or is being equipped, a few other sites at a time are enough.
        if ((type != Works.Hut || game.Map.Geometry.Archipelago) && !colony && ShipWaits(ship) &&
            game.Buildings.Count(b => b.Index != 0 && b.Player == player.Index && !b.IsDone && !b.IsBurning && !Game.IsSeaHouse(b.BuildingType)) >= 5) return (99, 99);
        int planks = (yard ? 0 : 4) + (harbour ? 0 : 4) + (ship == null ? Ship.Boards : ship.Works?.Boards ?? 0) + 6 - (ship?.Cargo[(int)Good.Plank] ?? 0);
        if (ship is { Built: true, Damage: > 0, Mend: 0 }) planks += Ship.MendBoards;
        int stones = (yard ? 0 : 3) + (harbour ? 0 : 4) + 4 - (ship?.Cargo[(int)Good.Stone] ?? 0);
        // The first colony stands: now its first post.
        if (colony) (planks, stones) = (6, 4);
        // What the sites under way have not fetched yet is already spent.
        foreach (var site in game.Buildings)
            if (site.Index != 0 && site.Player == player.Index && !site.IsDone && !site.IsBurning)
            {
                planks += (int)Player.GetMaterialsToDeliver(site, 0);
                stones += (int)Player.GetMaterialsToDeliver(site, 1);
            }
        // The weaker ones do not plan that far ahead.
        int share = 40 + player.AISkill * 3 / 2;
        return ((uint)Math.Max(0, planks * share / 100), (uint)Math.Max(0, stones * share / 100));
    }

    // From the first board for its hull until it leaves with everything on board.
    static bool ShipWaits(Ship ship) => ship != null && (ship.Works?.Boards ?? 0) != 1 &&
        (ship.Works != null ? ship.Works.Boards > 1 : ship.Phase != ShipPhase.Sailing || ship.Cargo[(int)Good.Plank] < Game.FoundingPlanks);

    // No other site goes first while the first ship waits for its boards or its load.
    internal static bool ShipFirst(Player player) => player.AISkill >= 20 && Venturing(player) &&
        player.Game.Ships.Exists(s => s.Owner == player.Index && ShipWaits(s));

    // What the sites on other islands still wait for. New ones at home leave it alone: nobody over there can help himself.
    static (uint Planks, uint Stones) ForShores(Game game, Player player, int home)
    {
        int planks = 0, stones = 0;
        foreach (var site in game.Buildings)
            if (site.Index != 0 && site.Player == player.Index && !site.IsDone && !site.IsBurning && game.Map.IsleAt(site.Position) != home)
            {
                planks += (int)Player.GetMaterialsToDeliver(site, 0);
                stones += (int)Player.GetMaterialsToDeliver(site, 1);
            }
        foreach (var ship in game.Ships)
            if (ship.Owner == player.Index) planks += ship.Works?.Boards ?? (ship.Damage > 0 && ship.Mend == 0 ? Ship.MendBoards : 0);
        int share = 40 + player.AISkill * 3 / 2;
        return ((uint)(Math.Min(planks, 10) * share / 100), (uint)(Math.Min(stones, 8) * share / 100));
    }

    // ---- Yard and harbour ----
    // How far a hut moves the border.
    const int Reach = 8;

    static bool BuildSeaHouses(View v)
    {
        bool harbour = v.Houses.Exists(b => b.BuildingType == Works.Harbour && v.Isle(b) == v.Home);
        bool yard = v.Houses.Exists(b => b.BuildingType == Works.Shipyard);
        // A yard is only missed while there is a ship to build.
        if (yard || v.Ships.Count >= v.Game.ShipLimit(v.Player)) yard = true;
        if (harbour && yard) return false;
        // The yard first: its ship takes as long again. Strong rivals start both sites at once, the others one after the other.
        if (v.Skill < 20 && v.Houses.Exists(b => Game.IsSeaHouse(b.BuildingType) && !b.IsDone && v.Isle(b) == v.Home)) return false;
        foreach (var type in new[] { Works.Shipyard, Works.Harbour })
        {
            if (type == Works.Harbour ? harbour : yard) continue;
            if (!v.Mind.HasResourcesForBuilding(type) || v.Shuns(TradeKey + (uint)type)) continue;
            // A yard needs a flat and straight shore. The harbour must not take the only one near.
            uint keep = type == Works.Harbour && !yard && v.Now < 45 * Minute ? CoastGoal(v, Works.Shipyard) : None;
            for (int i = 0; i < 3 && CoastPlot(v, type, keep) is { } plot; i++)
            {
                if (BuildAt(v, plot, type)) return true;
                // The house itself bars the way to its door. The next place.
                v.Shun(plot, 15);
            }
            if (TowardsTheSea(v, type, keep)) return true;
            // A ship without a harbour is of no use to anybody.
            v.Shun(TradeKey + (uint)type, v.Skill >= 20 || v.Ships.Count > 0 ? 1 : 3);
        }
        return false;
    }

    static List<uint> OwnLand(View v, int isle)
    {
        var land = new List<uint>();
        foreach (uint at in v.Map.Isles[isle].Tiles)
            if (v.Map.HasOwner(at) && v.Map.GetOwner(at) == v.Player.Index) land.Add(at);
        return land;
    }

    static uint? CoastPlot(View v, Works type, uint keep)
    {
        var routes = v.Mind.LinkRoutes(type);
        uint castle = v.Player.CastlePosition;
        int tried = 0;
        foreach (uint at in OwnLand(v, v.Home).Where(v.Map.IsShore).OrderBy(p => v.Map.Distance(castle, p)).ThenBy(p => p))
        {
            if (v.Shuns(at) || keep != None && v.Map.Distance(at, keep) < Reach || !v.Game.CanBuildBuilding(at, type, v.Player)) continue;
            if (v.Mind.CanLinkBuildingSite(at, type, routes)) return at;
            // Such places are rare. One more bend of the road is no reason to look for months for another.
            if (tried < 4 && LongRoad(v, at, routes) != null) return at;
            if (++tried == 10) break;
        }
        return null;
    }

    // Ordinary houses are linked over nine fields at most. A yard or a harbour is worth twice that.
    const int LongWay = 18;

    static Road LongRoad(View v, uint at, Flag.InventoryRoutes routes)
    {
        uint door = v.Map.MoveDownRight(at);
        Road best = null;
        long least = long.MaxValue;
        foreach (var (flag, cost) in v.Game.GetPlayerFlags(v.Player).Where(f => f.Position != door && v.Map.Distance(f.Position, door) <= LongWay)
            .OrderBy(f => v.Map.Distance(f.Position, door)).ThenBy(f => f.Index).Select(f => (f, routes.Cost(f))).Where(f => f.Item2 != uint.MaxValue).Take(6))
            if (Pathfinder.FindShortestPath(v.Map, door, flag.Position, maxLength: LongWay, blockedPosition: at, landOnly: true) is { Valid: true } road && cost + road.Cost < least)
                (best, least) = (road, cost + road.Cost);
        return best;
    }

    // One carrier for the whole way would be too slow.
    static bool LinkFar(View v, uint at, Works type)
    {
        uint door = v.Map.MoveDownRight(at);
        if (LongRoad(v, at, v.Mind.LinkRoutes(type)) is not { } road || !v.Game.BuildRoad(road, v.Player)) return false;
        uint here = door;
        int since = 0;
        foreach (var step in road.Directions.Reverse().ToArray())
        {
            here = v.Map.Move(here, step);
            if (++since >= 2 && v.Game.CanBuildFlag(here, v.Player) && v.Game.BuildFlag(here, v.Player)) since = 0;
        }
        return true;
    }

    // The nearest place beyond the border where such a house really fits. Steep shores are of no use.
    static uint CoastGoal(View v, Works type, uint keep = None)
    {
        var posts = v.Houses.Where(b => b.BuildingType == Works.Castle || b.IsMilitary(false)).Select(b => b.Position).ToList();
        int tried = 0;
        foreach (uint at in v.Map.ShoreOf(v.Home).Where(p => Beyond(p) && !v.Shuns(p) && (keep == None || v.Map.Distance(p, keep) >= Reach)).OrderBy(p => posts.Min(b => v.Map.Distance(b, p))).ThenBy(p => p))
        {
            uint door = v.Map.MoveDownRight(at);
            // Trees and rocks are in the way of a house and of its flag.
            if (!Bare(at) || !Bare(door) || v.Map.IsInWater(door) || !v.Game.CanBuildLarge(at)) continue;
            if (v.Game.CanBuildSeaHouse(at, type, v.Player)) return at;
            if (++tried == 60) break;
        }
        return None;

        bool Bare(uint at) => Map.MapSpaceFromObject[(int)v.Map.GetObject(at)] == Map.Space.Open;
        // Right at the own border there is no building either.
        bool Beyond(uint at) => !v.Map.HasOwner(at) || v.Map.GetOwner(at) == v.Player.Index && !v.Game.CanPlayerBuild(at, v.Player) && v.Map.Paths(at) == 0;
    }

    // No plot at the coast yet: a hut that brings the border around one.
    static bool TowardsTheSea(View v, Works type, uint keep)
    {
        if (!v.Mind.CanExpand || !v.Mind.BelowMilitaryLimit || v.Game.GetFreeKnightCount(v.Player) < 1 ||
            v.Player.GetIncompleteBuildingCount(Works.Hut) > v.Skill / 15 ||
            // This hut is a step of the same plan. What is kept for yard and harbour may be spent on it.
            (v.Skill >= 15 || v.Ships.Count > 0 || v.Houses.Exists(b => Game.IsSeaHouse(b.BuildingType)) ? v.Stock(Good.Plank) < 4 || v.Stock(Good.Stone) < 3 : !v.Mind.HasResourcesForBuilding(Works.Hut))) return false;
        uint goal = CoastGoal(v, type, keep);
        if (goal == None) return false;
        var land = OwnLand(v, v.Home);
        int Off(uint p) => Math.Abs(v.Map.Distance(goal, p) - Reach / 2);
        // One is on its way there already. A second one beside it would bring the coast no nearer.
        int best = v.Houses.Where(b => b.BuildingType == Works.Hut && !b.IsDone).Select(b => v.Map.Distance(b.Position, goal) < Reach ? 0 : Off(b.Position) - 2).DefaultIfEmpty(int.MaxValue).Min();
        int tried = 0;
        // Near enough to take the place, and not upon it.
        foreach (uint at in land.Where(p => Off(p) < best).OrderBy(Off).ThenBy(p => p))
        {
            if (!v.Game.CanBuildBuilding(at, Works.Hut, v.Player) || PostNear(v, at, 3)) continue;
            if (BuildAt(v, at, Works.Hut)) return true;
            if (++tried == 6) break;
        }
        return false;
    }

    static bool PostNear(View v, uint at, int far) => v.Houses.Exists(b => b.IsMilitary(false) && v.Map.Distance(b.Position, at) <= far);

    static bool BuildAt(View v, uint at, Works type)
    {
        if (!v.Mind.CanLinkBuildingSite(at, type) && (!Game.IsSeaHouse(type) || LongRoad(v, at, v.Mind.LinkRoutes(type)) == null) ||
            !v.Game.BuildBuilding(at, type, v.Player)) return false;
        uint door = v.Map.MoveDownRight(at);
        if (v.Game.GetFlagAtPosition(door) is { } flag && (v.Map.Paths(door) & 0x3f) != 0 && flag.FindNearestInventoryForSerf() != -1 ||
            v.Game.GetFlagAtPosition(door) is { } loose && (v.Mind.LinkFlag(loose) || Game.IsSeaHouse(type) && LinkFar(v, at, type))) return true;
        v.Game.DemolishBuilding(at, v.Player);
        if (v.Map.Paths(door) == 0) v.Game.DemolishFlag(door, v.Player);
        return false;
    }

    // ---- Ships ----
    // A route counts as long as both its harbours stand.
    static bool Supplies(View v, Ship ship) => ship.Built && ship.Auto && !ship.Unrouted &&
        v.Game.OpenHarbour(ship.Home, v.Player.Index) && v.Game.OpenHarbour(ship.Partner, v.Player.Index);

    static void OrderShip(View v)
    {
        if (v.Game.ShipObstacle(v.Player) != 0 || v.Ships.Exists(s => !s.Built)) return;
        int shores = v.Shores.Count(b => b.IsDone);
        bool first = v.Ships.Count == 0;
        // No ship before there is a quay for it in sight. It would only ride at anchor, and its boards are missed at the harbour.
        if (first && v.Skill < 20 && !v.Houses.Exists(b => b.BuildingType == Works.Harbour && v.Isle(b) == v.Home)) return;
        // One ship supplies every shore, one more looks for the next.
        int wanted = shores + (WantsColony(v) || HasPartner(v) ? 1 : 0);
        if (v.Ships.Count >= Math.Max(1, wanted)) return;
        // Steel is always short. It comes to the yard like to any other site that is waiting for it.
        if (!first && v.Stock(Good.Plank) < 6) return;
        var yard = v.Game.SeaPlaces.Find(p => v.Game.GetBuilding(p.House)?.Player == v.Player.Index && v.Game.YardFree(p));
        if (yard == null || !v.Order(0, yard.House, 0)) return;
        // Without the first ship the realm stays alone on its island, without the second on two.
        if (v.Skill >= 15 && v.Ships.Count < 2) v.Order(8, v.Game.Ships[^1].Index, 1);
    }

    // What the next colony needs lies on the quay before its ship is launched.
    static void Stage(View v)
    {
        if (v.Skill < 15 || v.HomeHarbour is not { } home || v.Game.SeaPlaceOf(home.Index) is not { } place) return;
        // Until that ship has left. Otherwise everything would be carried back inland in between.
        bool soon = WantsColony(v) && v.Ships.Exists(s => !Supplies(v, s)) && !v.Plan.Tasks.Exists(t => t.Errand == SeaErrand.Found && t.Goal != 0);
        int boards = soon && !v.Ships.Exists(s => s.Works is { } w && w.Boards > v.Skill / 10) ? Game.FoundingPlanks + 1 : 0, stones = soon ? Game.FoundingStones + 1 : 0;
        Stock(v, place, Good.Plank, boards);
        Stock(v, place, Good.Stone, stones);
    }

    internal static int ColonyCount(Game game, Player player)
    {
        int home = HomeIsle(player);
        return game.SeaPlaces.Where(p => p.Kind == Works.Harbour && game.GetBuilding(p.House) is { IsBurning: false } b && b.Player == player.Index)
            .Select(p => game.Map.IsleAt(game.GetBuilding(p.House).Position)).Where(i => i >= 0 && i != home).Distinct().Count();
    }

    static bool WantsColony(View v)
    {
        int colonies = ColonyCount(v.Game, v.Player);
        if (colonies >= MostColonies(v.Skill, v.Player.StrategyFace, v.Now)) return false;
        // The last one shall stand on its own feet first.
        return v.Shores.All(h => h.IsDone && v.Houses.Exists(b => b.IsMilitary(false) && b.HasKnight() && v.Isle(b) == v.Isle(h)));
    }

    static void SteerShips(View v)
    {
        v.Plan.Tasks.RemoveAll(t => !v.Ships.Exists(s => s.Index == t.Ship));
        if (v.HomeHarbour is not { } home)
        {
            // Nowhere to load. What is on its way carries on.
            foreach (var task in v.Plan.Tasks.ToList()) RunErrand(v, v.Ships.Find(s => s.Index == task.Ship), task, null);
            return;
        }
        foreach (var task in v.Plan.Tasks.ToList()) RunErrand(v, v.Ships.Find(s => s.Index == task.Ship), task, home);
        CareForShips(v);
        if (v.Plan.Tasks.Count != 0)
        {
            // The others do not wait for it, and nobody keeps the quay from it.
            GiveRoutes(v, home);
            ClearQuay(v, home);
            return;
        }
        if (SendKnights(v, home) || SendAssault(v, home) || SendGift(v, home)) return;
        var begun = v.Shores.FirstOrDefault(b => v.Game.Stranded(b.Position, v.Player.Index) != null);
        if (begun == null && !WantsColony(v)) { GiveRoutes(v, home); return; }
        // A ship without a route, or one more than there are shores.
        var ready = v.Ships.Where(s => s.Built && s.Phase is ShipPhase.Anchored or ShipPhase.Docked && !s.Landing).OrderBy(s => s.Damage > 0).ToList();
        int shores = v.Shores.Count(b => b.IsDone);
        var founder = ready.Find(s => !Supplies(v, s)) ?? (v.Ships.Count(s => Supplies(v, s)) > shores || begun != null ? ready.Find(s => s.Loaded == 0) : null);
        if (founder == null || !founder.CanFound && (v.Shuns(TradeKey) ||
            v.Stock(Good.Plank) + founder.Cargo[(int)Good.Plank] < Game.FoundingPlanks + 1 ||
            v.Stock(Good.Stone) + founder.Cargo[(int)Good.Stone] < Game.FoundingStones ||
            v.Game.GetFreeKnightCount(v.Player) + founder.Troops.Count < 2))
        {
            GiveRoutes(v, home);
            return;
        }
        // Where to? The search takes a while and goes on between the reviews.
        if (begun == null && v.Plan.Best == None)
        {
            if (v.Plan.Isle < 0) StartSearch(v, founder);
            return;
        }
        if (founder.Auto && !v.Order(4, founder.Index, 0)) return;
        v.Plan.Tasks.Add(new SeaTask { Ship = founder.Index, Errand = SeaErrand.Found, Since = v.Now });
        RunErrand(v, founder, v.Plan.Tasks[^1], home);
    }

    // A ship that nobody needs for an errand supplies the shore with the fewest ships.
    static void GiveRoutes(View v, Building home)
    {
        // What a partner gets is looked through on the way as well, so that it lies on the quay when the ship comes home.
        foreach (var ship in v.Ships.Where(s => s.Gives && v.TaskOf(s) == null && s.Phase == ShipPhase.Sailing).ToList()) Trade(v, ship, home);
        // Two for one shore are too many while a partner waits for goods.
        bool Twice(Ship ship) => HasPartner(v) && Supplies(v, ship) && ship.House == home.Index && ship.Phase == ShipPhase.Docked && ship.Loaded == 0 &&
            v.Ships.Exists(s => s.Index < ship.Index && Supplies(v, s) && s.Partner == ship.Partner);
        foreach (var ship in v.Ships.Where(s => s.Built && (!Supplies(v, s) || Twice(s)) && s.Phase is ShipPhase.Anchored or ShipPhase.Docked && !s.Landing && v.TaskOf(s) == null).ToList())
        {
            var shore = v.Shores.Where(b => v.Game.OpenHarbour(b.Index, v.Player.Index))
                .OrderBy(b => v.Ships.Count(s => Supplies(v, s) && s.Partner == b.Index)).ThenBy(b => b.Index).FirstOrDefault();
            // Every shore has its ship: this one serves a partner.
            if ((shore == null || v.Ships.Exists(s => Supplies(v, s) && s.Partner == shore.Index)) && Trade(v, ship, home)) continue;
            if (shore != null) v.Order(3, ship.Index, home.Index, shore.Index);
            else if (ship.Phase == ShipPhase.Anchored && ship.House == 0) v.Order(9, ship.Index, home.Index);
        }
    }

    // A ship with nothing to do lies at the quay that another one waits for: out to the roads.
    static void ClearQuay(View v, Building home)
    {
        if (v.Game.SeaPlaceOf(home.Index) is not { } quay || v.Ships.Find(s => s.Index == quay.Ship) is not { Phase: ShipPhase.Docked } idler ||
            v.TaskOf(idler) != null || idler.Landing) return;
        // One that only waits for goods keeps its place a little longer.
        if (idler.Mend > 0) return;
        int patience = Supplies(v, idler) || idler.Damage > 0 ? 2 * Ship.Patience : 0;
        if (!v.Ships.Exists(s => s.House == home.Index && s.Phase == ShipPhase.Anchored && s.Stay >= patience)) return;
        for (uint i = 127; i < 271; i += 5)
            if (v.Map.PositionAddSpirally(quay.Water, i) is var at && v.Map.RoomAt(at) > 2 && v.Map.WatersAt(at) == v.Map.WatersAt(quay.Water) &&
                v.Order(1, idler.Index, at)) return;
    }

    static void EndErrand(View v, SeaTask task) => v.Plan.Tasks.Remove(task);

    static void RunErrand(View v, Ship ship, SeaTask task, Building home)
    {
        switch (task.Errand)
        {
            case SeaErrand.Found: Found(v, ship, task, home); break;
            case SeaErrand.Knights: Ferry(v, ship, task, home); break;
            case SeaErrand.Assault: Assault(v, ship, task, home); break;
            case SeaErrand.Gift: Gift(v, ship, task, home); break;
        }
    }

    // ---- A new colony ----
    static void Found(View v, Ship ship, SeaTask task, Building home)
    {
        // The harbour stands, and the ship supplies it from now on.
        if (ship.Auto) { ForgetSearch(v.Plan); EndErrand(v, task); return; }
        if (ship.Landing || ship.Landfall != None || ship.Phase is ShipPhase.Launching or ShipPhase.Sailing) return;
        bool atHome = home != null && ship.Phase == ShipPhase.Docked && ship.House == home.Index;
        uint waited = v.Now - task.Since;
        if (atHome && !ship.Equipping && !ship.CanFound)
        {
            // One board less and one stone more: that is the first post over there, without a second voyage.
            if (!v.Order(11, ship.Index, 0))
            {
                if (waited > 12 * Minute) { EndErrand(v, task); v.Shun(TradeKey, 5); }
                return;
            }
            // The time for loading begins at the quay, not on the way there.
            task.Since = v.Now;
            if (v.Skill < 15) return;
            v.Order(5, ship.Index, (uint)Good.Plank, (uint)Game.FoundingPlanks + 1);
            v.Order(5, ship.Index, (uint)Good.Stone, (uint)Game.FoundingStones + 1);
            return;
        }
        // The carpenter needs a bar of steel. Whoever smelts waits for it a while longer.
        uint most = ship.Damage > 0 && v.Skill >= CareSkill && v.Player.GetCompletedBuildingCount(Works.SteelSmelter) > 0 ? 20u : 10u;
        bool ready = ship.CanFound && ship.Mend == 0 && (!atHome || waited > most * Minute || waited > 4 * Minute && ship.Damage == 0 && !RestComes(v, ship, home) ||
            ship.Troops.Count >= ship.KnightsWanted && ship.Cargo[(int)Good.Plank] >= ship.Plan[(int)Good.Plank] &&
            ship.Cargo[(int)Good.Stone] >= ship.Plan[(int)Good.Stone] && ship.Settlers >= ship.SettlersWanted && ship.Damage == 0);
        if (!ready)
        {
            if (!atHome && home != null && (ship.Phase != ShipPhase.Anchored || ship.House != home.Index)) v.Order(9, ship.Index, home.Index);
            // Somebody else needs the quay more.
            if (waited > (most + 2) * Minute) { EndErrand(v, task); v.Shun(TradeKey, 5); }
            return;
        }
        if (v.Shores.FirstOrDefault(b => v.Game.Stranded(b.Position, v.Player.Index) != null) is { } begun)
        {
            if (v.Order(10, ship.Index, begun.Position)) return;
            v.Shun(begun.Position, 10);
        }
        if (v.Plan.Best == None)
        {
            if (v.Plan.Isle < 0) StartSearch(v, ship);
            return;
        }
        uint goal = v.Plan.Best;
        if (v.Order(10, ship.Index, goal)) { task.Goal = goal; v.Shun(goal, 15); return; }
        // Taken, overgrown or out of reach by now.
        v.Shun(goal, 30);
        ForgetSearch(v.Plan);
    }

    // What the ship still lacks lies on the quay already or is on its way there.
    static bool RestComes(View v, Ship ship, Building home)
    {
        foreach (var good in new[] { Good.Plank, Good.Stone })
            if (ship.Cargo[(int)good] < ship.Plan[(int)good] &&
                (home.Inventory?.GetCountOf(good) > 0 || v.Game.Incoming(home.FlagIndex, good) > 0)) return true;
        return false;
    }

    static void ForgetSearch(SeaPlan plan)
    {
        plan.Isle = -1;
        plan.Cursor = plan.Score = 0;
        plan.Best = None;
    }

    static void StartSearch(View v, Ship ship)
    {
        ForgetSearch(v.Plan);
        var map = v.Map;
        bool ore = LacksOre(v);
        int best = int.MinValue, choice = -1;
        foreach (var isle in map.Isles)
        {
            if (isle.Id == v.Home || v.Shuns(IsleKey + (uint)isle.Id) || v.Shores.Any(b => v.Isle(b) == isle.Id) ||
                map.ShoreOf(isle.Id).Length == 0) continue;
            int free = 0, foreign = 0, rock = 0, near = int.MaxValue;
            // Every third field tells enough.
            for (int i = 0; i < isle.Tiles.Length; i += 3)
            {
                uint at = isle.Tiles[i];
                if (map.HasOwner(at))
                {
                    if (map.GetOwner(at) != v.Player.Index) foreign++;
                    continue;
                }
                free++;
                if (IsRock(map, at)) rock++;
                near = Math.Min(near, map.Distance(at, v.Player.CastlePosition));
            }
            if (free < 30) continue;
            int score = Math.Min(free, 400) * v.Taste.Room / 4 + Math.Min(rock, 80) * v.Taste.Ore * (ore ? 3 : 1) / 2 -
                near * 3 - (foreign == 0 ? 0 : (60 + Math.Min(foreign, 200)) * v.Taste.Foes);
            // Beside a foreign castle only if there is nothing else.
            if (FoeOn(v, isle.Id) != null) score -= 2000;
            // A beginner does not weigh things so carefully.
            score += v.Game.AIRandomInt() % (10 + (40 - v.Skill) * 6);
            if (score > best) (best, choice) = (score, isle.Id);
        }
        if (choice >= 0) v.Plan.Isle = choice;
        else v.Shun(TradeKey, 5);
    }

    static bool IsRock(Map map, uint at) => map.TypeUp(at) is >= Map.Terrain.Tundra0 and <= Map.Terrain.Snow0;

    static bool LacksOre(View v) => v.Mind.GetMissingMineral(v.Game) != Map.Minerals.None ||
        v.Player.GetTotalBuildingCount(Works.CoalMine) == 0 || v.Player.GetTotalBuildingCount(Works.IronMine) == 0;

    // A few places per call, so that no match ever stops for it.
    const int PlacesAtOnce = 10;
    static void SearchOn(Game game, Player player, SeaPlan plan)
    {
        var map = game.Map;
        var shore = map.ShoreOf(plan.Isle);
        var taste = TasteOf(player.StrategyFace);
        for (int n = 0; n < PlacesAtOnce; n++)
        {
            if (plan.Cursor >= shore.Length)
            {
                // Nothing on this island: the next one.
                if (plan.Best == None) plan.Shunned.Add((IsleKey + (uint)plan.Isle, game.GameTime + 20 * Minute));
                plan.Isle = -1;
                plan.Cursor = 0;
                return;
            }
            uint at = shore[plan.Cursor++];
            if (map.HasOwner(at) || plan.Shunned.Exists(s => s.What == at) || game.PlanFounding(at, player) is not { } site ||
                map.WatersAt(site.Water) != map.LargestWaters || player.AISkill >= CareSkill && EnginesOver(game, player.Index, [site.Water]) > 0) continue;
            int score = LandingScore(game, player, at, taste);
            if (plan.Best != None && score <= plan.Score) continue;
            plan.Best = at;
            plan.Score = score;
        }
    }

    // What lies around a landing place, as everybody can see it.
    internal static int LandingScore(Game game, Player player, uint at, Taste taste)
    {
        var map = game.Map;
        int rock = 0, wood = 0, stone = 0, room = 0, foes = 0, isle = map.IsleAt(at);
        for (uint i = 0; i < 271; i++)
        {
            uint p = map.PositionAddSpirally(at, i);
            if (map.IsleAt(p) != isle) continue;
            if (map.HasOwner(p))
            {
                if (!game.AreAllies(map.GetOwner(p), player.Index)) foes++;
                continue;
            }
            var thing = map.GetObject(p);
            if (IsRock(map, p)) rock++;
            else if (thing is >= Map.Object.Tree0 and <= Map.Object.Pine7) wood++;
            else if (map.HasStonecuttingAccess(p)) stone++;
            else if (thing == Map.Object.None) room++;
        }
        return Math.Min(rock, 60) * taste.Ore + Math.Min(wood, 30) * taste.Wood + Math.Min(stone, 10) * 4 * taste.Stone +
            Math.Min(room, 150) * taste.Room / 2 - foes * taste.Foes * 2;
    }

    // ---- Knights for the posts over there ----
    static int IdleKnights(View v, int isle) => v.Game.UnassignedKnights(v.Player.Index)
        .Count(k => v.Game.Inventories.FirstOrDefault(s => s.Index == k.IdleInStockInventoryIndex) is { } store &&
            v.Game.GetBuilding(store.Building) is { } b && v.Isle(b) == isle);

    // Rule 75: every harbour over there names the men it needs, and the ships on their routes bring them:
    // enough for the empty posts and a few in the harbour itself, more where a rival lives on the same island.
    static void ManShores(View v)
    {
        int free = v.Game.GetFreeKnightCount(v.Player);
        foreach (var shore in v.Shores.Where(b => b.IsDone))
        {
            int isle = v.Isle(shore);
            var posts = v.Houses.Where(b => b.IsMilitary(false) && v.Isle(b) == isle).ToList();
            bool front = FoeOn(v, isle) != null;
            int wanted = posts.Count(b => !b.HasKnight()) + (posts.Count < PostsWanted(v) ? 1 : 0) + 1 + v.Skill / 20 + (front ? EmptyBeds(v, isle) : 0);
            Want(shore, 0, free < 3 ? 0 : Math.Min(SeaPlace.MostMen(0), wanted));
            Want(shore, 1, Math.Min(SeaPlace.MostMen(1), posts.Count(b => b.SeatFree) * 2 + (front && posts.Exists(b => b.BowCapacity > 0) ? 2 : 0)));
        }

        void Want(Building shore, int kind, int count)
        {
            if (kind == 0) count = (count + 1) & ~1;
            if (v.Game.SeaPlaceOf(shore.Index).Garrison[kind] != count) v.Order(7, shore.Index, (uint)(Ship.Knights + kind), (uint)count);
        }
    }

    static bool SendKnights(View v, Building home)
    {
        if (v.Game.RulesV75) { ManShores(v); return false; }
        if (v.Game.GetFreeKnightCount(v.Player) < 3) return false;
        foreach (var shore in v.Shores.Where(b => b.IsDone))
        {
            int isle = v.Isle(shore), waiting = v.Houses.Count(b => b.IsMilitary(false) && v.Isle(b) == isle && !b.HasKnight());
            int posts = v.Houses.Count(b => b.IsMilitary(false) && v.Isle(b) == isle);
            bool front = FoeOn(v, isle) != null;
            int wanted = waiting + (posts < PostsWanted(v) ? 1 : 0) + (front ? EmptyBeds(v, isle) : 0);
            if (wanted == 0 || IdleKnights(v, isle) >= wanted || v.Shuns(ShoreKey + shore.Index)) continue;
            // The ship that lies at home anyway and goes there next. Otherwise one that waits over there with an empty hold.
            var ship = v.Ships.Find(s => Supplies(v, s) && s.Partner == shore.Index && s.Damage == 0 && s.Phase == ShipPhase.Docked && s.House == home.Index);
            bool fetch = ship == null;
            ship ??= v.Ships.Find(s => Supplies(v, s) && s.Partner == shore.Index && s.Damage == 0 && s.Phase is ShipPhase.Docked or ShipPhase.Anchored && s.Loaded == 0);
            if (ship == null || !v.Order(4, ship.Index, 0)) continue;
            if (fetch ? !v.Order(9, ship.Index, home.Index) : !Muster(v, ship, shore, wanted, front)) { v.Order(3, ship.Index, home.Index, shore.Index); continue; }
            v.Plan.Tasks.Add(new SeaTask { Ship = ship.Index, Errand = SeaErrand.Knights, Goal = shore.Index, Since = v.Now });
            return true;
        }
        return false;
    }

    // First ashore with what came from over there. Otherwise it would travel to and fro and take the place of the knights.
    static bool Muster(View v, Ship ship, Building shore, int wanted, bool front)
    {
        var there = v.Game.SeaPlaceOf(shore.Index);
        int kept = ship.Settlers;
        for (int good = 0; good < Ship.Goods; good++)
        {
            if (ship.Cargo[good] == 0) continue;
            int lacking = Math.Max(0, there.Wanted[good] - (int)(shore.Inventory?.GetCountOf((Good)good) ?? 0)), keep = Math.Min(ship.Cargo[good], lacking);
            if (keep != ship.Cargo[good]) v.Order(5, ship.Index, (uint)good, (uint)keep);
            kept += keep;
        }
        int count = Math.Min(Math.Min(Ship.Hold - kept, front ? Math.Min(10, wanted + 1) : 2 + v.Skill / 20), v.Game.GetFreeKnightCount(v.Player) - 1);
        return count > 0 && v.Order(5, ship.Index, Ship.Knights, (uint)count);
    }

    static void Ferry(View v, Ship ship, SeaTask task, Building home)
    {
        uint waited = v.Now - task.Since;
        bool open = v.Game.OpenHarbour(task.Goal, v.Player.Index);
        if (ship.Phase is ShipPhase.Launching or ShipPhase.Sailing) return;
        if (open && ship.Phase == ShipPhase.Docked && ship.House == task.Goal)
        {
            if (ship.Troops.Count != 0)
            {
                if (ship.KnightsWanted != 0) v.Order(5, ship.Index, Ship.Knights, 0);
                return;
            }
            Back();
            return;
        }
        if (!open || waited > 15 * Minute) { Back(); return; }
        // It was fetched from over there and has to take them aboard first.
        if (home != null && ship.Phase == ShipPhase.Docked && ship.House == home.Index && ship.KnightsWanted == 0 && ship.Troops.Count == 0)
        {
            int isle = v.Isle(v.Game.GetBuilding(task.Goal));
            bool front = FoeOn(v, isle) != null;
            if (v.Game.GetFreeKnightCount(v.Player) < 3 || !Muster(v, ship, v.Game.GetBuilding(task.Goal), front ? 1 + EmptyBeds(v, isle) : 1, front)) Back();
            else task.Since = v.Now;
            return;
        }
        if (home != null && ship.Phase == ShipPhase.Docked && ship.House == home.Index && ship.Troops.Count < ship.KnightsWanted && waited < 90) return;
        if (ship.Troops.Count == 0) { Back(); return; }
        if (ship.Phase != ShipPhase.Anchored || ship.House != task.Goal) v.Order(9, ship.Index, task.Goal);

        void Back()
        {
            v.Shun(ShoreKey + task.Goal, 4);
            if (!open || home == null || !v.Order(3, ship.Index, home.Index, task.Goal))
                if (home != null && ship.Phase == ShipPhase.Anchored) v.Order(9, ship.Index, home.Index);
            EndErrand(v, task);
        }
    }

    // For measurements without a picture.
    internal static string Describe(Game game, Player player) => game.SeaPlans.Find(p => p.Owner == player.Index) is not { } plan ? "-" :
        $"isle{plan.Isle} cur{plan.Cursor} best{(plan.Best == None ? "-" : plan.Best)} shun{plan.Shunned.Count} " +
        string.Join(",", plan.Tasks.Select(t => $"{t.Errand}:{t.Ship}>{t.Goal}@{t.Since / 60}"));
}

internal partial class Map
{
    uint[][] shores;

    // Land from which a house reaches water that carries ships. From the ground alone, so it never changes.
    internal uint[] ShoreOf(int isle)
    {
        shores ??= new uint[Isles.Count][];
        return shores[isle] ??= Isles[isle].Tiles.Where(IsShore).ToArray();
    }

    // True once all of them are known. Until then every call looks at one more island.
    internal bool PrepareShores()
    {
        for (int i = 0; i < Isles.Count; i++)
            if (shores?[i] == null) { ShoreOf(i); return false; }
        return true;
    }

    internal bool IsShore(uint position)
    {
        if (IsInWater(position)) return false;
        for (uint i = 19; i < 91; i++)
            if (PositionAddSpirally(position, i) is var at && IsDeep(at) && WatersAt(at) == LargestWaters) return true;
        return false;
    }
}

public partial class Game
{
    internal readonly List<SeaPlan> SeaPlans = [];
}
