using System;
using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal readonly record struct AdvisorHint(string Key, uint Position, int Priority, int Zone = -1,
    uint Subject = 0, uint End = Global.INVALID_MAPPOS, uint Resource = Global.INVALID_MAPPOS,
    Works ResourceType = Works.None, Works BuildType = Works.None);

// A snapshot for the local viewer. Keep all scratch data here, never in the
// simulation. In particular FlagSearch and PrepareAttack have saved side effects.
internal sealed partial class SettlementAdvisor
{
    internal static IReadOnlyList<AdvisorHint> Evaluate(Game game, Player player, uint? firstStockAt = null)
    {
        if (game == null || player == null || player.IsAI || !player.IsInGame || !player.HasCastle ||
            game.GetPlayer(player.Index) != player || game.WinningPlayer >= 0 ||
            game.GameTypeValue == (int)Game.GameType.Tutorial || !game.TakesOrders(player) ||
            game.StandingCastle(player) is not { IsDone: true } castle) return [];
        return new SettlementAdvisor(game, player, castle).Find(firstStockAt);
    }

    readonly Game game;
    readonly Map map;
    readonly Player player;
    readonly Building castle;
    readonly List<Building> buildings = [];
    readonly List<Building> posts = [];
    readonly List<AdvisorHint> hints = [];
    readonly List<Flag> flags = [];
    readonly HashSet<uint> supplied = [], land = [], passage = [];
    readonly int[] planned = new int[(int)Works.Shipyard + 1], finished = new int[(int)Works.Shipyard + 1];
    readonly int[] stock = new int[(int)Good.Beer + 1];
    readonly HashSet<uint> stores = [];
    int busySites, idleVeterans, idleKnights, activeBuildings, activePosts;
    int promisedBoards, promisedStone;
    bool surveying;
    readonly HashSet<uint> attacks = [];

    SettlementAdvisor(Game game, Player player, Building castle)
    {
        this.game = game;
        this.player = player;
        this.castle = castle;
        map = game.Map;
        foreach (var b in game.GetPlayerBuildings(player))
        {
            if (b.IsBurning || b.BuildingType == Works.None) continue;
            buildings.Add(b);
            planned[(int)b.BuildingType]++;
            if (b.IsDone && b.IsMilitary(false)) posts.Add(b);
        }
        Connect(castle, land, landOnly: true);
        Connect(castle, supplied);
        if (land.Count == supplied.Count) passage = land;
        else Connect(castle, passage, needFerry: true);
        foreach (var b in buildings)
        {
            if (!supplied.Contains(b.FlagIndex)) continue;
            if (!b.IsDone)
            {
                busySites++;
                // Ordinary sites also draw from this inventory. A proposed
                // workshop must not consume the last boards twice.
                promisedBoards += (int)Player.GetMaterialsToDeliver(b, 0);
                promisedStone += (int)Player.GetMaterialsToDeliver(b, 1);
                continue;
            }
            if (b.BowProgress is >= 0 and < 100)
            {
                promisedBoards += Math.Max(0, b.MissingBowPlanks - (int)b.GetRequested(Good.Plank));
                promisedStone += Math.Max(0, b.MissingBowStones - (int)b.GetRequested(Good.Stone));
            }
            activeBuildings++;
            if (b.IsMilitary(false) && b.HasKnight()) activePosts++;
            finished[(int)b.BuildingType]++;
            if (b.BuildingType is not (Works.Castle or Works.Stock) || b.Inventory is not { } inventory) continue;
            if (passage.Contains(b.FlagIndex) && game.GetFlag(b.FlagIndex).HasInventory())
                stores.Add(inventory.Index);
            for (int i = 0; i < stock.Length; i++)
                if (Resource.Goods.IsAvailable((Good)i)) stock[i] += (int)inventory.GetCountOf((Good)i);
        }
        if (game.HasPendingBridge(player.Index))
            foreach (var flag in flags) promisedBoards += (int)Bridge.Outstanding(game, flag);
    }

    // Boats can supply workshops and transport knights. The arena and the
    // carrier school specifically need uninterrupted land roads.
    void Connect(Building start, HashSet<uint> reached, bool landOnly = false,
        bool anticipateBridges = false, bool needFerry = false)
    {
        if (game.GetFlag(start.FlagIndex) is not { } root || !reached.Add(root.Index)) return;
        var queue = new Queue<Flag>();
        queue.Enqueue(root);
        while (queue.TryDequeue(out var flag))
        {
            if (reached == supplied) flags.Add(flag);
            for (var dir = Direction.Right; dir <= Direction.Up; dir++)
            {
                Flag next;
                if (flag.HasPath(dir))
                {
                    if (flag.IsWaterPath(dir) && (landOnly || needFerry && !flag.CanFerry(dir))) continue;
                    next = flag.GetOtherEndFlag(dir);
                }
                else if (anticipateBridges && game.Bridges.Count > 0 &&
                    game.BridgeAt(flag.Position, dir) is { Finished: false } span &&
                    span.Owner == player.Index && span.Start == flag.Position)
                    next = game.GetFlagAtPosition(span.End);
                else continue;
                if (next != null && next.Player == player.Index && reached.Add(next.Index)) queue.Enqueue(next);
            }
        }
    }

    List<AdvisorHint> Find(uint? firstStockAt)
    {
        if (flags.Count == 0) return hints;
        foreach (var worker in game.Serfs.Snapshot())
        {
            if (worker.Player != player.Index) continue;
            if (worker.SerfType == Serf.Type.Geologist && worker.SerfState != Serf.State.IdleInStock)
                surveying = true;
            if (worker.IsKnight &&
                worker.SerfState == Serf.State.IdleInStock && stores.Contains(worker.IdleInStockInventoryIndex))
            {
                idleKnights++;
                if (worker.SerfType is Serf.Type.Knight3 or Serf.Type.Knight4) idleVeterans++;
            }
            if (worker.SerfType == Serf.Type.Transporter && worker.TakesCarrierClicks)
            {
                if (worker.IsAdvancedCarrier) MarkFastRoad(worker);
                else ConsiderCarrier(worker);
            }
            if (worker.ActiveAssault is { } target) attacks.Add(target.Index);
        }
        CheckFisheries();
        CheckIndustry();
        CheckTraffic();
        CheckShortcuts();
        CheckMilitary();
        CheckSeafaring();
        CheckRoads();
        // Optional knowledge for a settled realm. Positionless hints are
        // narrated without a cursor, building suggestion or map jump.
        if (!player.EmergencyProgramActive && !player.CastleUnderSiege && attacks.Count == 0 &&
            !hints.Any(h => h.Priority >= 80))
        {
            if (game.GameTime >= 60 * 60 && Mature && timber && canFeed && foodSource)
            {
                hints.Add(new("cursorTip", Global.INVALID_MAPPOS, 2));
                if (game.GameTime >= 90 * 60 && game.RulesV39 && game.BuildingAvailableTo(Works.Stock, player))
                    hints.Add(new("stockTip", Global.INVALID_MAPPOS, 1));
            }
            if (firstStockAt is uint since && game.GameTime >= since + 5 * 60 && UsefulToShare())
                hints.Add(new("balanceTip", Global.INVALID_MAPPOS, 0));
        }
        hints.Sort(static (a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority)
            : string.CompareOrdinal(a.Key, b.Key));
        return hints;
    }

    bool UsefulToShare()
    {
        if (!Ready(Works.Stock) || castle.Inventory is not { Shared: 0, ResourceMode: Inventory.Mode.In } home ||
            !game.CanShareGoods(home) || !game.GetFlag(home.Flag).AcceptsResources() ||
            game.Inventories.Any(store => store.Player == home.Player && store.Shared != 0)) return false;
        foreach (var store in game.SupplyStores(game.GetFlag(home.Flag), out _, out _, staffedOnly: true))
        {
            if (store == home || store.ResourceMode != Inventory.Mode.In ||
                !game.GetFlag(store.Flag).AcceptsResources()) continue;
            for (var good = Good.Fish; good <= Good.ArrowBundle; ++good)
                if (Inventory.CanBlock(good) && !home.Blocks(good) && !store.Blocks(good) &&
                    Math.Abs((long)home.GetCountOf(good) - store.GetCountOf(good)) >= 2 &&
                    game.CanSpare(home.GetCountOf(good) > store.GetCountOf(good) ? home : store, good)) return true;
        }
        return false;
    }

    void Suggest(string key, uint position, int priority, int zone = -1, uint subject = 0,
        uint end = Global.INVALID_MAPPOS, uint resource = Global.INVALID_MAPPOS, Works resourceType = Works.None,
        Works buildType = Works.None)
    {
        if (position == Global.INVALID_MAPPOS) return;
        var hint = new AdvisorHint(key, position, priority, zone, subject, end, resource, resourceType, buildType);
        for (int i = 0; i < hints.Count; ++i)
        {
            if (hints[i].Key != key) continue;
            if (priority > hints[i].Priority) hints[i] = hint;
            return;
        }
        hints.Add(hint);
    }

    int Stock(Good good) => stock[(int)good];
    bool Any(Works type) => planned[(int)type] != 0;
    bool Ready(Works type) => finished[(int)type] != 0;
    bool Connected(Building b) => supplied.Contains(b.FlagIndex);
    bool Running(Building b) => b.IsDone && Connected(b) && !b.MinePaused;
    bool Basics => Ready(Works.Lumberjack) && Ready(Works.Sawmill) &&
        (Ready(Works.Stonecutter) || buildings.Any(b => b.BuildingType == Works.StoneMine && Running(b)));
    bool Developing => activePosts >= 2 || activeBuildings >= 9;
    bool Mature => activePosts >= 4 || activeBuildings >= 15;
    bool CanExpand => Basics && !player.EmergencyProgramActive && busySites < 5;
    int FreeKnights => Math.Max(0, idleKnights - Math.Max(0,
        (int)player.CastleKnightsWanted - (int)player.CastleKnights));
    bool CanManPost => !player.CastleUnderSiege && !player.EmergencyProgramActive && FreeKnights >= 2 &&
        !buildings.Any(b => b.IsMilitary(false) && (!b.IsDone || !b.HasKnight()));

    uint Near(Works type) => buildings.FirstOrDefault(b => b.BuildingType == type && Running(b))?.Position
        ?? castle.Position;
}
