using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    internal OnlineMatch Online { get; set; }

    // The lobby fixes the two equal teams for the whole replay. Independent
    // realms retain exclusive control over their own roads and economy.
    public bool IsCoop { get; internal init; }
    internal bool TeamPlanning { get; set; }
    internal bool PriorityTrade { get; set; }
    internal bool MiddleAttackRules { get; set; } = true;
    internal bool RulesV43 { get; set; } = true;
    internal bool RulesV44 { get; set; } = true;
    internal bool RulesV45 { get; set; } = true;
    internal bool RulesV46 { get; set; } = true;
    internal bool RulesV48 { get; set; } = true;
    internal bool RulesV49 { get; set; } = true;
    internal bool RulesV50 { get; set; } = true;
    internal bool RulesV51 { get; set; } = true;
    internal bool RulesV52 { get; set; } = true;
    internal bool RulesV53 { get; set; } = true;
    internal bool RulesV54 { get; set; } = true;
    internal bool RulesV55 { get; set; } = true;
    internal bool RulesV56 { get; set; } = true;
    internal bool RulesV57 { get; set; } = true;
    internal FastRoads FastRoads { get; } = new();
    internal bool RulesV47
    {
        get => Map?.WaterCrossings ?? true;
        set => Map.WaterCrossings = value;
    }
    internal bool RulesV33 { get; set; } = true;
    internal bool BurnSiteRules { get; set; } = true;
    internal bool MerchantFlagRules { get; set; } = true;
    uint TeamOf(uint seat) => IsCoop && seat < PlayerCount ? (seat < PlayerCount / 2 ? 0u : 1u) : seat;
    internal bool AreAllies(uint a, uint b) => TeamOf(a) == TeamOf(b);

    internal bool HasWon(Player player) =>
        WinningPlayer >= 0 && AreAllies(player.Index, (uint)WinningPlayer);
}

// All browsers execute the same ordered commands. Input only queues intentions.
// The relay supplies a seat independently of the command and owns the update clock.
internal sealed class OnlineMatch
{
    internal readonly int Seat;
    internal readonly Game Game;
    internal int InitialRivers { get; private init; } = 1;
    internal int Tick { get; private set; }
    internal int ReplayUntil { get; set; }
    internal bool CatchingUp { get; private set; }
    internal readonly List<uint[]> Pending = new();
    // Display the latest local selection even between sending a batch and
    // receiving it back. Only confirmed commands affect the simulation.
    readonly List<uint[]> arenaOrders = new();
    internal int DisplayedArenaRanks(Building arena)
    {
        for (int i = arenaOrders.Count - 1; i >= 0; --i)
            if (arenaOrders[i][1] == arena.Index && arenaOrders[i][2] == arena.Position)
                return (int)arenaOrders[i][3];
        return arena.ArenaRanks;
    }
    readonly List<uint> bowReserveOrders = new();
    internal int DisplayedBowReserveTarget(Player player) =>
        player.Index == Seat && bowReserveOrders.Count > 0
            ? Math.Min((int)bowReserveOrders[^1], player.BowReserveLimit) : player.BowReserveTarget;

    internal readonly uint[] Sites;
    readonly uint[] aiSites;
    internal uint PreferredSite(uint aiSeat) => aiSites[aiSeat - Sites.Length];
    internal event Action<Serf> SurveySent;
    internal event Action<string> SurveyFeedback;
    readonly List<uint> surveyReservations = new();
    readonly HashSet<uint> cancellations = new();

    internal Game.SurveyResult QueueSurvey(uint target)
    {
        var result = Game.OrderSurvey(Game.GetPlayer((uint)Seat), target, true, out _, spread: true,
            previewReservations: surveyReservations);
        if (result != Game.SurveyResult.Sent || Queue(9, target)) return result;
        surveyReservations.RemoveAt(surveyReservations.Count - 1);
        return Game.SurveyResult.Unavailable;
    }

    internal void QueueCancel(uint id)
    {
        if (cancellations.Add(id) && !Queue(12, id)) cancellations.Remove(id);
    }

    OnlineMatch(int seat, Game game, int humans)
    {
        Seat = seat;
        Game = game;
        game.Online = this;
        var map = game.Map;
        if (game.IsCoop)
        {
            var sites = CoopStart.Choose(game, humans);
            Sites = sites[..humans];
            aiSites = sites[humans..];
            return;
        }
        Sites = new uint[humans];
        for (uint seatIndex = 0; seatIndex < humans; ++seatIndex)
        {
            // Keep the original pair of opposite sites and spread extra seats
            // across the remaining quadrants of the wrapping map.
            uint center = map.Position(seatIndex is 1 or 2 ? map.Columns / 2 : 0,
                seatIndex is 1 or 3 ? map.Rows / 2 : 0);
            if (map.Geometry.Square)
            {
                // Four equal steps down the map that close at the seam. The
                // second seat is still opposite the first.
                int step = seatIndex switch { 1 => 2, 2 => 1, 3 => 3, _ => 0 };
                center = map.WrappedPosition(-step * (int)map.Columns / 4, step * (int)map.Rows / 4);
            }
            // The first two seats face each other across the island.
            if (map.Island) center = map.PicturePosition(seatIndex is 0 or 3 ? 27 : 73, seatIndex is 0 or 2 ? 27 : 73);
            if (seatIndex < game.HomeSites.Length) center = game.HomeSites[seatIndex];
            if (game.RulesV73 && game.HomeSites.Length == 0)
            {
                Sites[seatIndex] = StartSite.Near(game, center, game.GetPlayer(seatIndex), Sites[..(int)seatIndex]);
                continue;
            }
            Sites[seatIndex] = map.Geometry.Where(x => game.CanBuildCastle(x, game.GetPlayer(seatIndex)))
                .OrderBy(x => map.Distance(center, x)).DefaultIfEmpty(Global.INVALID_MAPPOS).First();
        }
    }

    internal bool IsHumanSeat(int seat) => seat >= 0 && seat < Sites.Length;

    // CLI experiments only. Reuse the normal AI roster validation and keep
    // the web entry point's human-seat and room restrictions unchanged.
    internal static OnlineMatch CreateHeadless(string seed, uint mapSize, IReadOnlyList<PlayerInfo> players)
    {
        if (players == null || players.Count is < 2 or > 4 || mapSize is < 3 or > 5)
            throw new ArgumentException("Online simulation requires 2–4 AIs and map size 3–5.");
        return new OnlineMatch(-1, HeadlessGame.Create(seed, mapSize, players), 0);
    }

    internal static OnlineMatch Create(int seat, string seed, Render.IRenderView view, Audio.IAudioInterface audio,
        int humans = 2, int ai = 0, int mapSize = 3, int[] supplies = null, int[] skills = null, int ruleset = 1,
        bool coop = false, int rivers = 1, int victory = 0, bool tribock = false,
        int[] characters = null, int[] faces = null, bool island = false, bool archipelago = false, bool ships = false)
    {
        if (ruleset is < 1 or > CurrentRuleset ||
            seat < 0 || seat >= humans || seed?.Length != 16 || seed.Any(c => c < '1' || c > '8')) return null;
        if (coop)
        {
            if (ruleset < 11 || humans < 2 || humans > (ruleset >= 14 ? 4 : 3) || ai != humans ||
                mapSize < (humans == 3 && ruleset >= 32 ? 5 : humans + 3) || mapSize > (humans == 4 || ruleset >= 59 ? 7 : 6)) return null;
        }
        else if (humans is < 2 or > 4 || ai is < 0 or > 2 || humans + ai > 4 || mapSize < 3 || mapSize > (ruleset >= 59 ? 7 : 5)) return null;
        if (ruleset >= 59 && (rivers is < 0 or > 2 || victory is < 0 or > 1 ||
            characters != null && (characters.Length != ai || characters.Any(v => (v < 0 || v > 10) && !(tribock && v == 20))) ||
            faces != null && (faces.Length != ai || faces.Distinct().Count() != ai || faces.Any(v => v is < 1 or > 10)))) return null;
        // Legacy replays have neither array. A configured replay requires an
        // exact seat assignment; missing values are never silently shifted.
        if (supplies != null || skills != null)
        {
            if (supplies?.Length != humans + ai || skills?.Length != ai ||
                supplies.Any(n => n is < 0 or > 40) || skills.Any(n => n is < 0 or > 40)) return null;
        }
        PlayerFace[] humanFaces = [PlayerFace.You, PlayerFace.Friend, PlayerFace.FriendMagenta, PlayerFace.FriendYellow];
        PlayerFace[] rivals = [PlayerFace.Frollin, PlayerFace.Kallina, PlayerFace.KingRolph, PlayerFace.CountAldaba];
        if (ruleset >= 59 && faces != null) rivals = Array.ConvertAll(faces,x=>(PlayerFace)x);
        var players = new PlayerInfo[humans + ai];
        for (int i = 0; i < players.Length; i++)
            players[i] = PlayerInfo.Create((uint)i, i < humans ? humanFaces[i] : rivals[i - humans],
                i < humans ? 40u : (uint)(skills?[i - humans] ?? 30), (uint)(supplies?[i] ?? 20));
        var info = new GameInfo(new Random(seed), (uint)mapSize, players);
        if (ruleset >= 59)
        {
            info.Rivers = (RiverAmount)rivers;
            info.CustomVictory = (VictoryCondition)victory;
            info.CustomTribock = tribock;
            info.Island = island;
            info.Archipelago = archipelago && ruleset >= 73;
            if (ruleset >= 76) info.CustomShips = ships;
            for(int i=0; i<ai; i++) info.GetPlayer((uint)(humans+i)).SelectedCharacter = (PlayerFace)(characters?[i] ?? 0);
        }
        // An explicit simulation seed also selects inline, deterministic AI searches.
        var game = info.Instantiate(view, audio, new Random(seed), coop, rivers: ruleset >= 28, fisheries: ruleset >= 30,
            longRivers: ruleset >= 31, moreRivers: ruleset >= 34, terrainV41: ruleset >= 41, longValleys: ruleset >= 59,
            richStone: ruleset >= 61, squareMap: ruleset >= 72);
        if (game == null) return null;
        game.MiddleAttackRules = ruleset >= 42;
        if (!game.MiddleAttackRules)
            foreach (var player in game.Players) player.AttackPriority = AttackOrder.Weakest;
        if (ruleset < 41)
            foreach (var player in game.Players) player.Recruiting = 2;
        game.StrategicAI = ruleset >= 4;
        game.BalanceRulesV5 = ruleset >= 5;
        game.BalanceRulesV6 = ruleset >= 6;
        game.BalanceRulesV7 = ruleset >= 7;
        game.BalanceRulesV8 = ruleset >= 8;
        game.TransportRulesV9 = ruleset >= 9;
        game.LandWalkRulesV10 = ruleset >= 10;
        game.TeamPlanning = coop && ruleset >= 12;
        game.PriorityTrade = coop && ruleset >= 32;
        game.RulesV33 = ruleset >= 33;
        game.BurnSiteRules = ruleset >= 35;
        game.MerchantFlagRules = ruleset >= 36;
        game.SupplyRules = ruleset >= 37;
        game.StoreRules = ruleset >= 38;
        game.RulesV39 = ruleset >= 39;
        game.RulesV40 = ruleset >= 40;
        game.RulesV41 = ruleset >= 41;
        game.RulesV43 = ruleset >= 43;
        game.RulesV44 = ruleset >= 44;
        game.RulesV45 = ruleset >= 45;
        game.RulesV46 = ruleset >= 46;
        game.RulesV47 = ruleset >= 47;
        game.RulesV48 = ruleset >= 48;
        game.RulesV49 = ruleset >= 49;
        game.RulesV50 = ruleset >= 50;
        game.RulesV51 = ruleset >= 51;
        game.RulesV52 = ruleset >= 52;
        game.RulesV53 = ruleset >= 53;
        game.RulesV54 = ruleset >= 54;
        game.RulesV55 = ruleset >= 55;
        game.RulesV56 = ruleset >= 56;
        game.RulesV57 = ruleset >= 57;
        game.RulesV58 = ruleset >= 58;
        game.CoopDepotRules = ruleset >= 59;
        game.RulesV60 = ruleset >= 60;
        game.RulesV61 = ruleset >= 61;
        game.RulesV62 = ruleset >= 62;
        game.DirectGrading = ruleset >= 62;
        game.RulesV63 = ruleset >= 63;
        game.RulesV64 = ruleset >= 64;
        game.RulesV65 = ruleset >= 65;
        game.RulesV66 = ruleset >= 66;
        game.RulesV67 = ruleset >= 67;
        game.RulesV68 = ruleset >= 68;
        game.RulesV69 = ruleset >= 69;
        game.RulesV70 = ruleset >= 70;
        game.RulesV71 = ruleset >= 71;
        game.RulesV73 = ruleset >= 73;
        game.RulesV74 = ruleset >= 74;
        game.RulesV75 = ruleset >= 75;
        game.RulesV76 = ruleset >= 76;
        game.RoadReliefRulesV13 = ruleset >= 13;
        game.BowRules = ruleset >= 15;
        game.BowFireRulesV16 = ruleset >= 16;
        game.BowCostRulesV17 = ruleset >= 17;
        game.HarvestRulesV18 = ruleset >= 18;
        game.AutoBowRulesV20 = ruleset >= 20;
        game.BowRulesV21 = ruleset >= 21;
        game.BowRulesV22 = ruleset >= 22;
        game.BowRulesV23 = ruleset >= 23;
        game.BowRulesV24 = ruleset >= 24;
        game.FarmerRulesV25 = ruleset >= 25;
        game.RulesV26 = ruleset >= 26;
        game.RulesV27 = ruleset >= 27;
        game.BridgeRules = ruleset >= 28;
        game.BridgePlanning = ruleset >= 29;
        game.BridgeApproaches = ruleset >= 31;
        game.ArcherPaceRules = ruleset >= 30;
        game.BoatRules = ruleset >= 30;
        game.AnnexOrdersV19 = ruleset >= 19;
        return new OnlineMatch(seat, game, humans) { InitialRivers = ruleset >= 59 ? rivers : 1 };
    }

    // A saved match keeps the rules it began with, because its orders are played
    // again from the start. The host's order 33 switches the current rules on from
    // one tick onwards: mines can rest, merchants reserve goods still to come. Only
    // from rule 31 on. Rules 41 and later (including bridge priority)
    // follow the original room even after a snapshot is restored.
    const int CurrentRuleset = 76;
    const int LatestLiveRules = 40;
    bool CanModernize => Game.BridgeApproaches && !Game.RulesV40;
    int nextModernize;
    internal void QueueCurrentRules()
    {
        if (Seat != 0 || !CanModernize || CatchingUp || Tick < nextModernize) return;
        nextModernize = Tick + 500;
        Queue(33, LatestLiveRules);
    }

    internal static void ApplyRules(Game game, uint ruleset)
    {
        game.RulesV33 = true;
        game.PriorityTrade = game.IsCoop;
        game.BurnSiteRules = true;
        game.MerchantFlagRules = true;
        game.SupplyRules = ruleset >= 37;
        game.StoreRules = ruleset >= 38;
        game.RulesV39 = ruleset >= 39;
        game.RulesV40 = ruleset >= 40;
    }

    int nextLegacyTraining;
    internal void QueueLegacyTraining()
    {
        if (Game.AutoBowRulesV20 || !Game.BowRules || CatchingUp || Tick < nextLegacyTraining) return;
        nextLegacyTraining = Tick + 150;
        foreach (var b in Game.GetPlayerBuildings(Game.GetPlayer((uint)Seat)))
            if (b.CanTrainBow) Queue(29,b.Index,b.Position,1);
    }

    internal bool HasRoomFor(int commands) => commands <= 256 - Pending.Count;

    internal bool Queue(params uint[] command)
    {
        if (!HasRoomFor(1)) return false;
        if (command is [38, var target])
        {
            if (!Game.RulesV53 || target > int.MaxValue) return false;
            bowReserveOrders.Add(target);
        }
        Pending.Add(command);
        if (command is [16, _, _, <= 15]) arenaOrders.Add(command);
        return true;
    }

    internal enum RoadEnd : uint { ExistingFlag, SplitRoad, NewFlag }

    internal bool QueueRoad(Road road, RoadEnd end)
    {
        if (road.Length is 0 or > Road.MaxLength) return false;
        uint dest = 0;
        bool water = false;
        if (Game.CanBuildRoad(road, Game.GetPlayer((uint)Seat), ref dest, ref water, true, end == RoadEnd.SplitRoad) != 1)
            return false;
        return Queue([4, road.StartPosition, (uint)end, ..road.Directions.Reverse().Select(d => (uint)d)]);
    }

    // The state comes from a snapshot of this tick, see MatchSnapshot.
    internal void Resume(int tick) => Tick = tick;

    internal void Advance(int count)
    {
        // Reconnect replays the same simulation ticks without drawing each historical frame.
        try
        {
            bool behind = false;
            for (int i = 0; i < count; ++i)
            {
                // Only the last pose in a batch reaches the screen.
                // All simulation ticks and orders still run in their original order.
                CatchingUp = (Game.IsCoop || count > 8) && i + 1 < count;
                if (Game.WinningPlayer < 0)
                {
                    behind = CatchingUp || !Game.PoseDue(count - i - 1, Game.GameSpeed);
                    Game.Update(draw: !behind);
                }
                Tick++;
            }
            // The match was decided within the batch. Show its last tick.
            CatchingUp = false;
            if (behind) Game.UpdateVisuals();
        }
        finally { CatchingUp = false; }
    }

    // Refuse stale targets and illegal actions at execution time even if the UI
    // found them valid while the command was still waiting for its turn.
    internal bool Apply(int seat, uint[] cmd)
    {
        if (!IsHumanSeat(seat) || cmd is not { Length: >= 2 and <= 512 } || Game.WinningPlayer >= 0) return false;
        if (seat == Seat && cmd is [16, _, _, _] && arenaOrders.Count > 0 &&
            cmd.AsSpan().SequenceEqual(arenaOrders[0])) arenaOrders.RemoveAt(0);
        if (seat == Seat && cmd is [38, var targetCount] && bowReserveOrders.Count > 0 &&
            bowReserveOrders[0] == targetCount) bowReserveOrders.RemoveAt(0);
        var p = Game.GetPlayer((uint)seat);
        if (!Game.TakesOrders(p)) return false;
        uint x = cmd[1];
        if (cmd[0] <= 11 && x >= Game.Map.TileCount) return false;
        if (cmd is [33, 36 or 37 or 38 or 39 or LatestLiveRules])
        {
            // 36 to 39 come from matches saved with versions 2.3.179 to 2.3.182.
            if (seat != 0 || !CanModernize || x == 36 && Game.MerchantFlagRules || x == 37 && Game.SupplyRules || x == 38 && Game.StoreRules || x == 39 && Game.RulesV39) return false;
            ApplyRules(Game, x);
            return true;
        }
        switch (cmd)
        {
            case [1, _]:
                return Game.BuildCastle(x, p);
            case [2, _, var kind] when kind <= (uint)Building.Type.Tavern && kind != (uint)Building.Type.Castle ||
                                       Game.IsCoop && kind == (uint)Building.Type.Merchant ||
                                       Game.BowRules && kind == (uint)Building.Type.Bowyer ||
                                       Game.SeafaringUnlocked && kind is (uint)Building.Type.Harbour or (uint)Building.Type.Shipyard:
                return Game.BuildBuilding(x, (Building.Type)kind, p);
            case [3, _]:
                return Game.BuildFlag(x, p);
            case [4, _, <= 2, _, ..] when cmd.Length <= Road.MaxLength + 3:
                var road = new Road();
                road.Start(x);
                foreach (uint d in cmd.AsSpan(3))
                    if (d >= 6 || !road.IsValidExtension(Game.Map, (Direction)d) ||
                        !road.Extend(Game.Map, (Direction)d)) return false;
                var end = (RoadEnd)cmd[2];
                if (end != RoadEnd.NewFlag)
                    return Game.BuildRoad(road, p, true, end == RoadEnd.SplitRoad);
                // A flag on bare ground and its approach are one command. A
                // stale request must neither orphan a flag nor split a new road.
                uint dest = 0;
                bool water = false;
                if (Game.CanBuildRoad(road, p, ref dest, ref water, true) != 1 ||
                    Game.Map.Paths(dest) != 0 || !Game.BuildFlag(dest, p)) return false;
                if (Game.BuildRoad(road, p, true)) return true;
                Game.DemolishFlag(dest, p);
                return false;
            case [5, _, var flagId]:
                return Game.GetFlagAtPosition(x)?.Index == flagId && Game.DemolishFlag(x, p);
            case [6, _, var buildingId]:
                return Game.GetBuildingAtPosition(x) is { BuildingType: not Building.Type.Castle } owned &&
                    owned.Index == buildingId && Game.DemolishBuilding(x, p);
            case [7, _]:
                return Game.DemolishRoad(x, p);
            case [8, _, var flagIndex, var buildingIndex, var effect]:
                var plan = FlagDemolition.Prepare(Game.GetFlagAtPosition(x), p, legacyCommand: true);
                return plan != null && plan.Flag.Index == flagIndex && plan.Target.Index == buildingIndex &&
                    (uint)plan.Action == effect && plan.Confirm(p);
            case [9, _]:
                var result = Game.OrderSurvey(p, x, true, out var worker, spread: true);
                if (seat == Seat)
                {
                    if (worker != null) SurveySent?.Invoke(worker);
                    // No reservations while replaying an earlier session.
                    if (surveyReservations.Count != 0)
                    {
                        surveyReservations.RemoveAt(0);
                        SurveyFeedback?.Invoke(worker == null ? result.ToString().ToLowerInvariant()
                            : worker.SurveyDestination == x ? "sent" : "nearby");
                    }
                }
                return result == Game.SurveyResult.Sent;
            case [10, _, var id]:
                var flag = Game.GetFlagAtPosition(x);
                return flag != null && flag.Index == id && flag.Player == p.Index && flag.MergeNearbyPaths();
            case [11, _, var target, > 0 and <= 100, ..]:
                if (cmd.Length > 4 && (!Game.RulesV56 || cmd[4] > cmd[3] || cmd[4] != cmd.Length - 5)) return false;
                if (Game.GetBuildingAtPosition(x) is not { } b || b.Index != target || Game.AreAllies(b.Player, p.Index)) return false;
                // A knight may leave his post while the order is on its way. The
                // others still march; earlier rules dropped the whole attack.
                if (Game.TransportRulesV9)
                {
                    if (!p.PrepareAttack(x, (int)cmd[3]) || p.TotalKnightsAttacking <= 0) return false;
                    p.StartAttack(cmd.Length == 4 ? null : cmd[5..]);
                    return true;
                }
                return Network.UserActionData.CreateAttackUserAction(0, Game, x, (int)cmd[3])
                    .ApplyToGame(Game, p.Index) == Network.ResponseType.Ok;
            case [12, _]:
                bool cancelled = Game.GetSerf(x)?.CancelSurvey(p) == true;
                if (seat == Seat && cancellations.Remove(x) && cancelled) SurveyFeedback?.Invoke("cancelled");
                return cancelled;
            case [13, _, var residence]:
                return Game.GetBuilding(residence) is { } home && Game.GetSerf(x)?.TryQueueCarrierPromotion(p, home) == true;
            case [39, _, var machineId, var arg, ..] when Game.RulesV58 &&
                (x <= (Game.RulesV61 ? 14u : 13u) || Game.RulesV63 && x is 17 or 18 || Game.RulesV73 && x is 19 or 20) &&
                (cmd.Length == 4 || x == 9 && cmd.Length <= 105 && cmd[4] == cmd.Length - 5):
                return Game.SiegeOrder(p,x,machineId,arg,cmd.Length == 4 ? null : cmd[5..]);
            case [40, <= 14, var shipId, var goal, var amount] when Game.RulesV73:
                return Game.SeaOrder(p, x, shipId, goal, amount);
            case [38, _] when Game.RulesV53 && p.HasCastle && x <= p.BowReserveLimit:
                p.SetBowReserveTarget((int)x);
                return true;
            case [37, _, var shopPos, var partner] when Game.RulesV39:
                return Game.ChooseTradePartner(p, x, shopPos, partner);
            case [36, 3] when Game.RulesV56:
                return p.SwapArchers();
            case [36, <= 2, var island] when Game.RulesV75:
                return p.SwapKnights(x, island);
            case [36, _] when Game.RulesV39:
                return p.SwapKnights(x);
            case [35, _] when Game.RulesV39:
                return p.RecruitOrder(x);
            case [34, _, var good, <= 2] when Game.StoreRules:
                return good < 32 && Game.GetInventory(x) is { } shelf && shelf.Player == p.Index &&
                    Game.SetGoodMode(shelf, (Resource.Type)good, (int)cmd[3]);
            case [32, _, var minePos, <= 1] when Game.RulesV33:
                return x != 0 && Game.GetBuilding(x) is { } mine && mine.Player == p.Index &&
                    mine.Position == minePos && mine.SetMinePaused(cmd[3] == 1);
            case [31, _, < 6, var farBank, var source, _, ..] when Game.BridgeApproaches &&
                cmd.Length <= Road.MaxLength + 5 && x < Game.Map.TileCount &&
                Game.GetFlagAtPosition(x)?.Index == source:
                var approach = new Road();
                approach.Start(x);
                foreach (uint step in cmd.AsSpan(5))
                    if (step >= 6 || !approach.IsValidExtension(Game.Map, (Direction)step) ||
                        !approach.Extend(Game.Map, (Direction)step)) return false;
                return Game.BuildApproach(approach, (Direction)cmd[2], farBank, p);
            case [30, _, var heading, var remove, var bank] when Game.BridgeRules && heading < 6 &&
                x < Game.Map.TileCount && Game.GetFlagAtPosition(x)?.Index == bank:
                return remove == 0 ? Game.BuildBridge(x, (Direction)heading, p)
                    : remove == 1 && Game.DemolishBridge(x, (Direction)heading, p);
            case [29, _, var location, var action] when Game.BowRules:
                if (x == 0 || Game.GetBuilding(x) is not { IsDone: true, IsBurning: false } post ||
                    post.Player != p.Index || post.Position != location || !post.IsMilitary()) return false;
                return action switch
                {
                    0 => post.TryBuildBowTower(),
                    1 => post.TryTrainBow(),
                    2 => post.TryRecallArchers(),
                    3 => post.CancelBowTower(),
                    _ => false
                };
            case [14, _]:
                return Game.GetBuilding(x)?.TrySendPatrol(p) == true;
            case [>= 15 and <= 17, _, var pos, var value]:
                if (Game.GetBuilding(x) is not { } site || site.Player != p.Index || site.Position != pos || site.IsBurning) return false;
                return cmd[0] switch
                {
                    15 => value <= 1 && site.SetConstructionPriority(value == 1),
                    16 => value <= 15 && site.SetArenaRanks((int)value),
                    _ => value <= 1 && site.SetWoodFuel(value == 1)
                };
            case [18, _, <= 4] when x < 2 * Building.GarrisonLevels.Length:
                var zone = Building.GarrisonLevels[(int)x / 2];
                bool high = x % 2 == 0;
                int now = (int)(p.GetKnightOccupation(zone) >> (high ? 4 : 0)) & 15;
                return p.ChangeKnightOccupation(zone, high, (int)cmd[2] - now);
            case [19, <= 1]:
                return x == 0 ? p.DecreaseCastleKnightsWanted() : p.IncreaseCastleKnightsWanted();
            case [20, <= 1]:
            case [20, 2] when Game.MiddleAttackRules:
                p.AttackPriority = (AttackOrder)x;
                return true;
            case [21, 0]:
                p.CycleKnights();
                return true;
            case [22, _, > 0] when p.CanPrioritizeGood(x):
                var goods = p.TransportOrder();
                if (cmd[2] > goods.Length) return false;
                int steps = Array.IndexOf(goods, (Resource.Type)x) + 1 - (int)cmd[2];
                for (int i = 0; i < Math.Abs(steps); i++)
                    p.MoveTransportItemPriority(steps > 0, false, p.GetFlagPriorities(), (Resource.Type)x);
                return true;
            case [22, _, <= 1, <= 1] when p.CanPrioritizeGood(x):
                p.MoveTransportItemPriority(cmd[2] == 1, cmd[3] == 1, p.GetFlagPriorities(), (Resource.Type)x);
                return true;
            case [23, <= 3, <= 65535]:
            case [23, <= 5, <= 65535] when Game.SupplyRules:
                switch (x)
                {
                    case 0: p.FoodStonemine = cmd[2]; break;
                    case 1: p.FoodCoalmine = cmd[2]; break;
                    case 2: p.FoodIronmine = cmd[2]; break;
                    case 3: p.FoodGoldmine = cmd[2]; break;
                    case 4: p.BeerTavern = cmd[2]; break;
                    case 5: p.BeerMilitary = cmd[2]; break;
                }
                return true;
            case [24, _, <= 1, var mode]:
                var inventory = Game.GetInventory(x);
                if (inventory == null || inventory.Player != p.Index || mode > 255 ||
                    (Inventory.Mode)mode is not (Inventory.Mode.In or Inventory.Mode.Stop or Inventory.Mode.Out)) return false;
                if (cmd[2] == 0) Game.SetInventoryResourceMode(inventory, (Inventory.Mode)mode);
                else Game.SetInventorySerfMode(inventory, (Inventory.Mode)mode);
                return true;
            case [25, 0]: p.ResetFlagPriority(); return true;
            case [25, 1]: p.ResetFoodPriority(); return true;
            case [26 or 27 or 28, ..] when Game.IsCoop: return Game.TryTrade(p, cmd);
            default: return false;
        }
    }

    // Diagnostic checksum excludes local camera, notifications, portrait and menu selections.
    internal string Checksum()
    {
        ulong hash = 14695981039346656037UL;
        void Add(uint n) => hash = unchecked((hash ^ n) * 1099511628211UL);
        Add(Game.SimulationTicks);
        if (Game.RulesV54)
            foreach (var (plot, phase) in Game.Map.WateredFields)
            {
                Add(plot); Add(phase); Add((uint)Game.Map.GetObject(plot));
            }
        if (Game.BridgeRules)
        {
            Add((uint)Game.Bridges.Count);
            foreach (var b in Game.Bridges)
            {
                Add(b.Start); Add(b.End); Add(b.Owner); Add((uint)b.Direction); Add((uint)b.Progress);
                b.ConstructionHash(Add);
                uint tile = b.Start;
                for (int step = 1; step < b.Length; ++step)
                {
                    tile = Game.Map.Move(tile, b.Direction);
                    Add(b.Occupant(Game.Map, tile)?.Index ?? 0);
                    Add(Game.Map.GetSerfIndex(tile));
                }
            }
        }
        if (Game.IsCoop)
        {
            Add((uint)Sites.Length);
            Game.HashTrade(Add);
        }
        for (int i = 0; i < 3; ++i) Add(Game.GetRandom().State[i]);
        foreach (var p in Game.Players)
        {
            Add(p.Index); Add(p.LandArea); Add(p.MilitaryScore); Add(p.CastlePosition);
            Add((uint)p.AttackPriority); Add(p.CastleKnightsWanted);
            Add(p.FoodStonemine); Add(p.FoodCoalmine); Add(p.FoodIronmine); Add(p.FoodGoldmine);
            if (Game.SupplyRules) { Add(p.BeerTavern); Add(p.BeerMilitary); }
            if (Game.RulesV39) { Add(p.Recruiting); Add(p.RecruitingPause); foreach (int left in p.Swaps) Add((uint)left); foreach (int part in p.IsleSwapData()) Add((uint)part); }
            if (Game.RulesV53)
            {
                Add((uint)p.bowReserveTarget);
                Add((uint)p.bowReserveCount);
                Add((uint)p.bowReserveSeconds);
                if (p.ReserveReload > 0) Add((uint)p.ReserveReload);
                if (p.ReliefsOnRoad > 0) Add((uint)p.ReliefsOnRoad);
                foreach (var kit in p.returnedBows)
                {
                    Add(kit.Experience);
                    Add((uint)kit.Spent);
                }
            }
            if (Game.RulesV55) p.Persona.Write(Add);
            foreach (var zone in Building.GarrisonLevels) Add(p.GetKnightOccupation(zone));
            for (int i = 0; i < p.TransportGoodsLimit; i++) Add((uint)p.GetFlagPriority((Resource.Type)i));
        }
        foreach (var b in Game.Buildings)
        {
            if (b.Index == 0) continue;
            Add(b.Index); Add(b.Player); Add(b.Position); Add((uint)b.BuildingType); Add(b.Progress);
            Add(b.ConstructionPriority ? 1u : 0u); Add(b.WoodFuel ? 1u : 0u); Add((uint)b.ArenaRanks);
            if (Game.RulesV33) { Add(b.MinePaused ? 1u : 0u); Add(b.LastArenaDeparture); Add(b.ArenaReservedKnights); }
            if (Game.RulesV47) Add(b.ReliefOrders);
            if (Game.RulesV54 && b.BuildingType == Building.Type.Farm) Add(b.WateringsLeft);
            if (Game.BowRules) b.HashArchers(Add);
            if (Game.RulesV43 && b.BuildingType is Building.Type.Bowyer or Building.Type.WeaponSmith)
                Add(b.SteelPriority);
            if (Game.BowRules && b.BuildingType == Building.Type.Bowyer)
                for (int slot = 0; slot < 2; slot++)
                {
                    Add(b.GetResourceCountInStock(slot));
                    Add((uint)b.GetRequestedInStock(slot));
                }
        }
        foreach (var flag in Game.Flags) { Add(flag.Index); Add(flag.Position); Add((uint)flag.Paths()); Add((uint)flag.ResourceCount); if (Game.RulesV65 && flag.Turn != 0) Add(flag.Turn); }
        foreach (var s in Game.Serfs)
        {
            Add(s.Index); Add(s.Position); Add((uint)s.SerfType); Add((uint)s.SerfState);
            if (Game.RulesV47) Add(s.SecondLoad);
            if (Game.RulesV53) Add(s.BowReinforcement ? 1u : 0u);
            if (s.BowRelief || s.BowEquipment != default)
            {
                Add(s.BowRelief ? 1u : 0u);
                Add(s.BowEquipment.Experience);
                Add((uint)s.BowEquipment.Spent);
            }
            if (Game.RulesV56 && s.LiveExchange is { } duel)
            {
                Add((uint)duel.AttackerWon);
                Add(duel.AttackWeight);
                Add(duel.DefenseWeight);
                Add(duel.Roll);
            }
            if (Game.RulesV56 && s.AssaultOrder != 0)
            {
                Add((uint)s.AssaultOrder);
                Add((uint)(s.AssaultOrder >> 32));
            }
        }
        foreach (var inv in Game.Inventories)
        {
            for (int i = 0; i < Global.NUM_RESOURCE_TYPES; ++i) Add(inv.GetCountOf((Resource.Type)i));
            if (Game.BowRulesV21) Add(inv.GetCountOf(Resource.Type.ArrowBundle));
            if (Game.BowRulesV24) Add(inv.GetCountOf(Resource.Type.Bow));
            if (Game.StoreRules) Add(inv.Blocked);
            if (Game.RulesV56 && inv.Shared != 0) Add(inv.Shared);
            if (Game.RulesV64 && inv.GateTrip != 0) { Add(inv.GateTrip); Add(inv.GatePorter); }
        }
        if(Game.RulesV58 && Game.HasSiegeHistory)
            foreach(byte part in Game.SiegeData(includeMotion:false))Add(part);
        if (Game.HasSeafaring)
            foreach (byte part in Game.SeaData()) Add(part);
        return hash.ToString("x16");
    }
}

