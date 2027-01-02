using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    internal IEnumerable<Serf> UnassignedKnights(uint player) =>
        knights[player].Where(k => k.IsKnight && k.SerfState == Serf.State.IdleInStock && k.SiegeTask == null);

    // Returns outlive a dismantled or burnt engine. Their ordering is independent
    // of the order in which the individual engines disappeared.
    internal void WriteSiegeReturns(BinaryWriter data)
    {
        var returns = Serfs.Where(s => s.IsKnight && s.SiegeTask is { Engine: null }).ToArray();
        data.Write(returns.Length);
        foreach (var knight in returns) knight.SiegeTask.Write(data);
    }

    internal void ReadSiegeReturns(BinaryReader data) => Wimpeltal.SiegeOrder.Read(this, null, data);
}

// A real knight, with one assignment. A boarded guard does not occupy the road
// underneath the wagon. Everyone on foot uses ordinary serf and bridge occupancy.
internal sealed class SiegeOrder(Serf knight, Tribock engine, uint home)
{
    internal readonly Serf Knight = knight;
    internal Tribock Engine = engine;
    internal uint Home = home;
    internal bool Guard => Engine != null && Knight.Player == Engine.Owner;
    internal bool Aboard => Knight.SerfState == Serf.State.TribockGuard;
    internal bool Intercepting => Guard && !Aboard && Timber == null && Goal == Global.INVALID_MAPPOS;
    internal TimberOrder Timber;
    internal bool Duelling => Knight.SerfState is >= Serf.State.KnightEngageDefendingFree and <= Serf.State.KnightAttackingFreeWait;
    internal uint Goal = Global.INVALID_MAPPOS;
    internal Queue<Direction> Steps = new();

    internal void Return()
    {
        if (Timber != null)
        {
            Knight.StopTreeWork();
            // After a recall or a lost wagon the knight still has to carry
            // away a felled tree before returning to his own inventory.
            if (Timber.Stage == TimberStage.Return) Timber = null;
        }
        Engine?.Detach(this);
        Engine = null;
        if (Timber != null) return;
        Goal = Global.INVALID_MAPPOS;
        Steps.Clear();
    }

    internal void Write(BinaryWriter data)
    {
        data.Write(Knight.Index);
        data.Write(Home);
        data.Write(Goal);
        data.Write(Timber == null ? Steps.Count : ~Steps.Count);
        Timber?.Write(data);
        foreach (var step in Steps) data.Write((byte)step);
    }

    internal static void Read(Game game, Tribock engine, BinaryReader data)
    {
        int count = data.ReadInt32();
        if (count is < 0 or > 65535) throw new InvalidDataException("Invalid siege party size.");
        while (count-- > 0)
        {
            if (game.GetSerf(data.ReadUInt32()) is not { IsKnight: true, SiegeTask: null } knight)
                throw new InvalidDataException("Invalid or duplicate siege knight.");
            var order = new SiegeOrder(knight, engine, data.ReadUInt32())
            {
                Goal = data.ReadUInt32()
            };
            int steps = data.ReadInt32();
            if (steps < 0)
            {
                steps = ~steps;
                order.Timber = TimberOrder.Read(game, order, data);
            }
            if (steps is < 0 or > 8192 || order.Goal != Global.INVALID_MAPPOS && order.Goal >= game.Map.TileCount ||
                engine != null && order.Aboard && !order.Guard)
                throw new InvalidDataException("Invalid siege order.");
            while (steps-- > 0)
            {
                var direction = (Direction)data.ReadByte();
                if ((uint)direction >= 6) throw new InvalidDataException("Invalid siege route.");
                order.Steps.Enqueue(direction);
            }
            knight.SiegeTask = order;
            engine?.Attach(order);
        }
    }

    internal static bool CanStep(Map map, uint player, uint from, Direction d)
    {
        if (map.BridgeEdges.TryGetValue((from, d), out var span))
            return span.Owner == player && span.Finished;
        return !map.RoadSegmentInWater(from, d) && Serf.CanPatrolStand(map, map.Move(from, d));
    }

    // Save the remaining steps. Replan only if the actual target or a step
    // changes. Tie breaking follows the map direction order, also across seams.
    internal static Queue<Direction> Route(Map map, uint player, uint start, uint goal, bool avoidFirst = false)
    {
        var open = new PriorityQueue<uint, (int, int)>();
        var path = new Dictionary<uint, (int Cost, Direction Step)> { [start] = (0, Direction.None) };
        int sequence = 0;
        open.Enqueue(start, (0, sequence++));
        while (open.TryDequeue(out uint pos, out _) && path.Count <= 8192)
        {
            if (pos == goal)
            {
                var reverse = new Stack<Direction>();
                while (pos != start)
                {
                    var d = path[pos].Step;
                    reverse.Push(d);
                    pos = map.Move(pos, d.Reverse());
                }
                return new(reverse);
            }
            int cost = path[pos].Cost + 1;
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                uint next = map.Move(pos, d);
                if (path.TryGetValue(next, out var seen) && seen.Cost <= cost ||
                    avoidFirst && pos == start && map.HasSerf(next) && !map.BridgeDecks.ContainsKey(next) ||
                    !CanStep(map, player, pos, d)) continue;
                path[next] = (cost, d);
                open.Enqueue(next, (cost + map.Distance(next, goal), sequence++));
            }
        }
        return null;
    }
}

internal partial class Serf
{
    internal SiegeOrder SiegeTask;

    internal void MarchForSiege(SiegeOrder order)
    {
        SiegeTask = order;
        state.AssaultTarget = 0;
        state.ReturningPatrol = false;
        AssaultOrder = 0;
        SetState(State.KnightLeaveForWalkToFight);
        stateData.LeaveForWalkToFight.NextState = State.KnightFreeWalking;
    }

    internal void WaitAtEngine()
    {
        Animation = 82;
        Counter = 24;
    }

    // Tell the person ahead where this knight wants to go. Without it, a
    // carrier on a busy flag and a knight beside it wait for each other.
    internal void WaitForStep(SiegeOrder order, Direction direction)
    {
        WaitAtEngine();
        if (!Game.RulesV60) return;
        uint next = Game.Map.Move(Position, direction);
        stateData.FreeWalking.DistanceX = Game.Map.DistanceX(Position, next);
        stateData.FreeWalking.DistanceY = Game.Map.DistanceY(Position, next);
        // Trading places counts as the step, so plan again from the new tile.
        order.Steps.Clear();
    }

    // Two people who want each other's tile trade places, as on a road.
    internal bool PassOnSiegeRoute(SiegeOrder order, Direction direction)
    {
        var map = Game.Map;
        uint next = map.Move(Position, direction);
        var back = direction.Reverse();
        var wanted = Direction.None;
        if (!Game.RulesV60 || Game.GetSerfAtPosition(next) is not { } other || !Game.AreAllies(Player, other.Player) ||
            !other.IsWaiting(ref wanted) || wanted != back || !other.SwitchWaiting(back)) return false;
        int rise = (int)map.GetHeight(next) - (int)map.GetHeight(Position);
        other.Position = Position;
        map.SetSerfIndex(Position, (int)other.Index);
        other.Animation = GetWalkingAnimation(-rise, back, true);
        other.Counter = CounterFromAnimation[other.Animation];
        Position = next;
        map.SetSerfIndex(next, (int)Index);
        Animation = GetWalkingAnimation(rise, direction, true);
        Counter = CounterFromAnimation[Animation];
        order.Steps.Clear();
        return true;
    }

    internal void MeetSortie(Serf attacker, uint tile, Direction direction)
    {
        StepOffEngine(tile);
        EngageFreeKnight(attacker, direction);
        attacker.Counter = 0;
        attacker.state.Tick = Game.Tick;
    }

    void StepOffEngine(uint tile)
    {
        Position = tile;
        SetState(State.KnightFreeWalking);
        state.Tick = Game.Tick;
        Counter = 0;
        Animation = 82;
        Game.Map.SetSerfIndex(tile, (int)Index);
        Game.AddSerfForDrawing(this, tile);
    }

    bool HandleSiegeOrder()
    {
        var order = SiegeTask;
        if (!IsKnight || SerfState is State.Lost or State.EscapeBuilding)
        {
            order.Engine?.Detach(order);
            SiegeTask = null;
            return false;
        }
        if (order.Aboard)
        {
            if (order.Engine != null) Position = order.Engine.Footprint;
            else if (!Game.Map.HasSerf(Position) && CanPatrolStand(Game.Map, Position))
                StepOffEngine(Position);
            else
                foreach (var d in DirectionCycleCW.CreateDefault())
                {
                    uint tile = Game.Map.Move(Position, d);
                    if (Game.Map.HasSerf(tile) || !CanPatrolStand(Game.Map, tile) ||
                        Game.Map.RoadSegmentInWater(Position, d)) continue;
                    StepOffEngine(tile);
                    break;
                }
            return true;
        }
        if (order.Timber != null && SerfState == State.Logging)
        {
            ContinueTreeWork(order);
            return true;
        }
        if (SerfState is not (State.KnightFreeWalking or State.Walking)) return false;
        Counter -= ElapsedWalkingTicks();
        if (Counter >= 0) return true;
        if (SerfState == State.Walking)
        {
            // An ordinary bridge crossing, including swaps with carriers.
            if (Deck != null || stateData.Walking.Direction < 0)
            {
                var d = stateData.Walking.Direction < 0 ? (Direction)(stateData.Walking.Direction + 6) :
                    ((Direction)stateData.Walking.Direction).Reverse();
                if (Game.Map.BridgeEdges.TryGetValue((Position, d), out var bridge) && bridge.Finished)
                {
                    CrossBridge(bridge, d, false);
                    return true;
                }
            }
            SetState(State.KnightFreeWalking);
            order.Steps.Clear();
        }

        var map = Game.Map;
        if (order.Timber != null && FollowTimberOrder(order)) return true;
        if (order.Engine is { } engine)
        {
            uint tile = engine.Footprint;
            // Do not pursue a retreating engine deep into enemy territory.
            // Finish any bridge crossing or duel before taking the way home.
            if (engine.Burning || !order.Guard && !engine.Attackable(Player))
                order.Return();
            else if (order.Intercepting && InterceptNearEngine(engine)) return true;
            else if (order.Guard && Position == tile)
            {
                // The last approach is an ordinary, visible walking step.
                // Only free its tile once the knight has actually arrived.
                map.SetSerfIndex(Position, 0);
                SetState(State.TribockGuard);
                order.Timber = null;
                order.Goal = tile;
                order.Steps.Clear();
                return true;
            }
            else if (!order.Guard && Adjacent(tile))
            {
                engine.Contact(order);
                return true;
            }
            else if (WalkSiegeRoute(order, tile)) return true;
            else order.Return();
        }

        var gate = Game.GetFlag(order.Home);
        if (gate?.Player != Player || gate.Building is not { IsDone: true, IsBurning: false } post ||
            post.Player != Player || !post.HasInventory())
            gate = GetMainCastleFlag();
        if (gate != null)
        {
            order.Home = gate.Index;
            if (Position == gate.Position)
            {
                if (map.HasSerf(gate.Building.Position)) WaitAtEngine();
                else
                {
                    SiegeTask = null;
                    EnterBuilding(-2, false);
                }
                return true;
            }
            if (WalkSiegeRoute(order, gate.Position)) return true;
        }
        SiegeTask = null;
        FindInventory();
        return true;

        bool Adjacent(uint target)
        {
            if (map.Distance(Position, target) != 1) return false;
            foreach (var d in DirectionCycleCW.CreateDefault())
                if (map.Move(Position, d) == target && !map.RoadSegmentInWater(Position, d)) return true;
            return false;
        }
    }

    bool WalkSiegeRoute(SiegeOrder order, uint goal)
    {
        var map = Game.Map;
        if (Position == goal)
        {
            // The wagon moved onto its pursuer. Step aside to face it.
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                if (!CanTakeFreeStep(direction, map.Move(Position, direction), false)) continue;
                StartWalking(direction, 32, true);
                return true;
            }
            WaitAtEngine();
            return true;
        }
        if (goal != order.Goal || !order.Steps.TryPeek(out var d) || !SiegeOrder.CanStep(map, Player, Position, d))
        {
            var route = SiegeOrder.Route(map, Player, Position, goal);
            if (route == null) return false;
            order.Goal = goal;
            order.Steps = route;
        }
        d = order.Steps.Peek();
        if (Game.BridgeAt(Position, d) is { Finished: true } span)
        {
            SetState(State.Walking);
            stateData.Walking.Direction1 = -2;
            CrossBridge(span, d, false);
            return true;
        }
        if (map.HasSerf(map.Move(Position, d)))
        {
            if (PassOnSiegeRoute(order, d)) return true;
            if (map.Move(Position, d) == goal)
            {
                WaitForStep(order, d);
                return true;
            }
            var other = SiegeOrder.Route(map, Player, Position, goal, avoidFirst: true);
            if (other == null || other.Count > order.Steps.Count + 2 || Game.BridgeAt(Position, other.Peek()) != null)
            {
                WaitForStep(order, d);
                return true;
            }
            order.Steps = other;
        }
        StartWalking(order.Steps.Dequeue(), 32, true);
        return true;
    }
}

internal sealed partial class Tribock
{
    readonly List<SiegeOrder> party = new();
    readonly uint[] respondAfter = new uint[Game.PlayerCapacity];
    uint nextMuster, nextFire, contactStart;
    bool contact;
    int watchAtContact = -1;
    internal uint Footprint => To != Global.INVALID_MAPPOS && StepClock >= .5f ? To : Position;

    public int Guards => party.Count(o => o.Guard && o.Aboard);
    public bool Fighting => contact || party.Exists(o => o.Duelling &&
        (o.Guard || game.Map.Distance(o.Knight.Position, Footprint) <= 1));
    public bool WorkerFemale => Works is { Worker: > 0 } && game.GetSerf(Works.Worker)?.IsFemale == true;
    public int GuardRank(int slot) => GuardAt(slot) is { } guard ? guard.SerfType - Serf.Type.Knight0 : 0;
    public bool GuardFemale(int slot) => GuardAt(slot)?.IsFemale == true;
    Serf GuardAt(int slot)
    {
        foreach (var order in party)
            if (order.Guard && order.Aboard && slot-- == 0) return order.Knight;
        return null;
    }

    // Read only, for the drawing of the escorts.
    internal IReadOnlyList<SiegeOrder> Party => party;
    internal void Attach(SiegeOrder order) => party.Add(order);
    internal void Detach(SiegeOrder order) => party.Remove(order);

    internal bool EnemyTarget(uint player) => Built && !Burning && game.TrebuchetUnlocked &&
        player < Game.PlayerCapacity && game.TakesOrders(game.GetPlayer(player)) && !game.AreAllies(player, Owner);

    public bool Attackable(uint player) => EnemyTarget(player) &&
        game.GetPlayer(player).HasAttackBorder(Footprint, mobile: true);

    // The same border rule applies to a first wave and reinforcements.
    internal bool CanPlanSortie(uint player) => Attackable(player);

    // Reserve the minimum garrison and honour the same rank choices as at
    // a gate. A besieged castle may also send its actual idle reserve.
    IEnumerable<(Building Post, Serf Knight, Queue<Direction> Path)> Muster(uint player, int limit)
    {
        var lord = game.GetPlayer(player);
        var map = game.Map;
        int idle = game.GetFreeKnightCount(lord);
        // In danger the wagon's own watch takes the strongest men.
        bool strong = player == Owner && AutoWatch && GuardTarget > Crew;
        int Turn(Serf k) => strong ? -(int)k.SerfType : lord.AttackPreference(k.SerfType);
        var stores = game.UnassignedKnights(player).ToLookup(k => k.IdleInStockInventoryIndex);
        var posts = new List<(Building Post, List<Serf> Knights, Queue<Direction> Path)>();
        foreach (var post in game.GetPlayerBuildings(lord))
        {
            if (post.Index == 0 || !post.IsDone || post.IsBurning ||
                player != Owner && map.Distance(post.Position, Footprint) > 32) continue;
            List<Serf> ready = null;
            if (post.HasInventory() && post.Inventory != null && (post.BuildingType == Building.Type.Castle || player == Owner))
            {
                ready = stores[post.Inventory.Index].ToList();
                if (post.BuildingType == Building.Type.Castle)
                {
                    int extra = (int)lord.CastleKnights - (int)lord.CastleKnightsWanted;
                    var reserve = new List<Serf>();
                    for (uint id = post.FirstKnight; id != 0 && extra > 0; )
                    {
                        var knight = game.GetSerf(id);
                        reserve.Add(knight);
                        id = knight.NextKnight;
                    }
                    ready.AddRange(reserve.OrderBy(Turn).ThenBy(k => k.Index).Take(extra));
                }
            }
            // Garrison knights may sortie against an enemy engine, never crew their own.
            else if ((player != Owner || !game.RulesV63) && post.IsMilitary(false) &&
                SpareKnights(lord, post) is > 0 and var count)
            {
                ready = new();
                for (uint id = post.FirstKnight; id != 0; )
                {
                    var knight = game.GetSerf(id);
                    ready.Add(knight);
                    id = knight.NextKnight;
                }
                ready = ready.OrderBy(k => lord.AttackPreference(k.SerfType)).ThenBy(k => k.Index).Take(count).ToList();
            }
            if (ready == null || ready.Count == 0) continue;
            uint gate = map.MoveDownRight(post.Position);
            if (game.GetSerfAtPosition(gate) is { } blocker && !game.AreAllies(blocker.Player, player)) continue;
            if (SiegeOrder.Route(map, player, gate, Footprint) is { } path) posts.Add((post, ready, path));
        }
        // Those already sent count as well, or repeated orders would add up.
        bool sortie = game.RulesV62 && player != Owner;
        int sent = sortie ? party.Count(o => !o.Guard && o.Knight.Player == player && o.Knight.IsKnight) : 0;
        foreach (var group in posts.OrderBy(g => g.Path.Count).ThenBy(g => g.Post.Index))
            foreach (var knight in group.Knights.OrderBy(Turn).ThenBy(k => k.Index))
            {
                if (sortie && sent >= SortieLimit(map.Distance(group.Post.Position, Footprint))) break;
                if (knight.SerfState == Serf.State.IdleInStock && idle-- <= 0) continue;
                ++sent;
                yield return (group.Post, knight, group.Path);
                if (--limit == 0) yield break;
            }
    }

    // Twelve knights from next door, twice the largest crew. The longer the
    // way, the fewer can be spared: nine over 16 tiles, four over 32.
    internal static int SortieLimit(int distance) => Math.Clamp(12 - Math.Max(0, distance - 4) * 2 / 7, 4, 12);

    // Against a wagon a single guard holds the post, unless it is attacked itself.
    int SpareKnights(Player lord, Building post) =>
        lord.Index == Owner || !GuardStrategy.Watches(lord) ? lord.AvailableAttackers(post) :
        lord.FightingAtGate(post.Position) ? 0 :
        lord.AvailableAttackers(post, keepOne: true);

    public int AvailableAttackers(uint player) => Attackable(player) ? Muster(player, int.MaxValue).Count() : 0;
    public bool UnderAttack(uint player) => party.Exists(o => !o.Guard && o.Knight.Player == player && o.Knight.IsKnight);

    static IEnumerable<(uint Id, Bowman Archer)> Support(Building post)
    {
        foreach (var bow in post.AllArchers.Where(a => a.ReadyToFollow)
            .OrderByDescending(a => a.Rank).ThenByDescending(a => a.Ammo))
            yield return (post.Index * 4 + (uint)post.ArcherSlot(bow) + 1, bow);
    }

    public IEnumerable<(uint Id, Bowman Archer)> EscortCandidates(uint player, int knights) =>
        knights > 0 && Attackable(player) && game.BowRules
            ? Muster(player, knights).GroupBy(m => m.Post).SelectMany(g=>Support(g.Key).Take(g.Count())) : [];

    public uint[] DefaultEscorts(uint player, int knights) =>
        EscortCandidates(player, knights).Take((knights + 2) / 3).Select(e => e.Id).ToArray();

    public bool Attack(uint player, int knights, uint[] escorts = null)
    {
        if (!Attackable(player) || knights <= 0) return false;
        var troops = Muster(player, knights).ToArray();
        if (troops.Length < knights) return false;
        int quota = (knights + 2) / 3;
        foreach (var group in troops.GroupBy(m => m.Post))
        {
            var selected = Support(group.Key).Where(b => escorts == null || escorts.Contains(b.Id))
                .Take(game.BowRules ? escorts == null ? quota : group.Count() : 0).ToArray();
            int sent = 0;
            foreach (var troop in group)
            {
                Send(troop.Post, troop.Knight, troop.Path);
                if (sent < selected.Length)
                {
                    selected[sent++].Archer.Follow(troop.Knight);
                    --quota;
                }
            }
        }
        game.GetPlayer(Owner).WarnOfAttack(Footprint, player, Notification.Type.TribockUnderAttack, Index);
        return true;
    }

    void Send(Building post, Serf knight, Queue<Direction> route)
    {
        if (knight.SerfState == Serf.State.IdleInStock)
        {
            var inventory = post.Inventory;
            inventory.CallInternal(knight);
        }
        else post.CallAttackerOut(knight.Index);
        var task = new SiegeOrder(knight, this, post.FlagIndex) { Goal = Footprint, Steps = new(route) };
        party.Add(task);
        knight.MarchForSiege(task);
        if (post.HasInventory()) post.Inventory.OfferNextKnight(knight.SerfType);
    }

    internal void Contact(SiegeOrder assailant)
    {
        var attacker = assailant.Knight;
        attacker.WaitAtEngine();
        if (watchAtContact < 0) watchAtContact = GuardTarget;
        if (!contact && (Fighting || Guards <= 2 && party.Exists(o => o.Intercepting))) return;
        // One opponent at a time. Use the last spare guard before calling
        // either of the two knights working the winding handles.
        var guard = party.LastOrDefault(o => o.Guard && o.Aboard);
        if (guard == null)
        {
            if (!contact)
            {
                contact = true;
                contactStart = game.SimulationTicks;
            }
            else if (game.SimulationTicks - contactStart >= 2 * Global.TICKS_PER_SEC)
                Ignite(attacker.Player);
            return;
        }
        contact = false;
        var map = game.Map;
        if (map.HasSerf(Footprint))
        {
            // Somebody on his way elsewhere stands on this tile. Let him out.
            foreach (var direction in DirectionCycleCW.CreateDefault())
                if (map.Move(attacker.Position, direction) == Footprint && !attacker.PassOnSiegeRoute(assailant, direction))
                    attacker.WaitForStep(assailant, direction);
            return;
        }
        foreach (var direction in DirectionCycleCW.CreateDefault())
            if (map.Move(Footprint, direction) == attacker.Position)
            {
                guard.Knight.MeetSortie(attacker, Footprint, direction);
                return;
            }
    }

    internal void UpdateWatch(bool second)
    {
        if (!Built || Burning) return;
        for (int i = party.Count - 1; i >= 0; --i)
        {
            var order = party[i];
            if (!order.Knight.IsKnight || order.Knight.SiegeTask != order)
                party.RemoveAt(i);
            else if (!order.Guard && game.AreAllies(Owner, order.Knight.Player)) order.Return();
        }
        if (contact && !party.Exists(o => !o.Guard && o.Knight.SerfState == Serf.State.KnightFreeWalking &&
            game.Map.Distance(Footprint, o.Knight.Position) == 1)) contact = false;
        if (AutoWatch && second) PlanWatch();
        int missing = Missing;
        if (missing < 0 && AutoWatch) DismissWatch(-missing);
        else if (missing < 0)
        {
            for (int i = party.Count - 1; i >= 0 && missing < 0; --i)
                if (party[i].Guard && !party[i].Duelling &&
                    (!party[i].Aboard || Guards > Math.Min(2, GuardTarget)))
                {
                    // Reducing the crew must not bypass the movement lock
                    // or free a third cutting slot while a log is in transit.
                    if (party[i].Timber != null)
                    {
                        party[i].Knight.StopTreeWork();
                        if (party[i].Timber.Stage != TimberStage.Return) continue;
                    }
                    party[i].Return();
                    ++missing;
                }
        }
        if (second) SendGuard();
        if (game.GameTime < nextMuster) return;
        nextMuster = game.GameTime + 4;
        // A nearby castle could otherwise replace every casualty before the
        // next duel ends. Honour explicit increases and men already on their
        // way, then resume automatic replacement once the sortie pulls back.
        if (watchAtContact >= 0)
        {
            if (!Fighting && !party.Exists(o => o.Intercepting || !o.Guard &&
                game.Map.Distance(o.Knight.Position, Footprint) <= GuardRadius)) watchAtContact = -1;
            else
            {
                watchAtContact = Math.Min(watchAtContact, GuardTarget);
                missing = Math.Min(missing, GuardTarget - watchAtContact);
            }
        }
        if (missing > 0 && AutoWatch) missing = WatchShare(missing);
        if (missing > 0)
            foreach (var troop in Muster(Owner, missing).ToArray())
            {
                Send(troop.Post, troop.Knight, troop.Path);
                if (watchAtContact >= 0) watchAtContact++;
            }
        bool aiming = Phase is SiegePhase.Deploying or SiegePhase.Ready or SiegePhase.Winding or SiegePhase.Releasing;
        foreach (var player in game.Players)
            if (GuardStrategy.Plans(player) && EnemyTarget(player.Index)) Defend(player);
            else if (!aiming) respondAfter[player.Index] = 0;
        if (aiming)
            foreach (var player in game.Players)
            {
                uint id = player.Index;
                if (!player.IsAI || GuardStrategy.Plans(player) || !Attackable(id) || UnderAttack(id) || game.IsTribockLesson ||
                    !game.GetPlayerBuildings(player).Any(b => b.IsDone && !b.IsBurning &&
                        game.Map.Distance(Footprint, b.Position) <= 12)) continue;
                if (respondAfter[id] == 0) respondAfter[id] = game.GameTime + (uint)(43 - player.AISkill);
                if (game.GameTime < respondAfter[id]) continue;
                int strength = Math.Min(AvailableAttackers(id), Math.Max(1, Guards + player.AISkill / 15));
                if (strength > 0) Attack(id, strength);
                respondAfter[id] = game.GameTime + 24;
            }
    }

    internal void ReleaseWatch()
    {
        contact = false;
        while (party.Count != 0) party[^1].Return();
    }

    internal void WriteWatch(BinaryWriter data)
    {
        data.Write(nextMuster);
        data.Write(nextFire);
        data.Write(contact);
        data.Write(contactStart);
        data.Write(watchAtContact);
        foreach (uint time in respondAfter) data.Write(time);
        data.Write(party.Count(o => o.Knight.IsKnight));
        foreach (var order in party)
            if (order.Knight.IsKnight) order.Write(data);
    }

    internal void ReadWatch(BinaryReader data)
    {
        nextMuster = data.ReadUInt32();
        nextFire = data.ReadUInt32();
        contact = data.ReadBoolean();
        contactStart = data.ReadUInt32();
        watchAtContact = data.ReadInt32();
        for (int i = 0; i < respondAfter.Length; i++) respondAfter[i] = data.ReadUInt32();
        SiegeOrder.Read(game, this, data);
    }
}

internal sealed partial class Tribock
{
    internal bool TryFireSalvo()
    {
        if (game.SimulationTicks < nextFire) return false;
        nextFire = game.SimulationTicks + 60 * Global.TICKS_PER_SEC;
        return true;
    }
}

internal sealed partial class Bowman
{
    // Keep the target in the normal saved draw/salvo slot. Knight duels
    // always carry a nonzero defender in the upper 32 bits.
    const uint EngineAim = 1u << 28;
    internal bool AimsAtEngine => Drawing && DrawingFor is >= EngineAim and < MarchAim;
    internal bool InEngineVolley => AimsAtEngine || SalvoPair is >= EngineAim and < MarchAim;
    internal Tribock EngineTarget
    {
        get
        {
            if (!InEngineVolley) return null;
            uint index = ExchangeTag & ~EngineAim;
            foreach (var engine in game.Tribocks)
                if (engine.Index == index) return engine;
            return null;
        }
    }

    internal bool AimAtEngine(Serf escort = null)
    {
        if (!game.RulesV58 || game.Tribocks.Count == 0 || !game.TimedSalvos ||
            !ReadyForFire || !home.BowGuardEnabled || home.BowCapacity == 0 || Progress < 1 ||
            InField && (leader == 0 || escort?.SiegeTask?.Engine == null)) return false;
        foreach (var engine in game.Tribocks)
        {
            if (InField && escort.SiegeTask.Engine != engine || !engine.EnemyTarget(home.Player) ||
                !WithinRange(engine.Footprint) || DuelInReach() || !engine.TryFireSalvo()) continue;
            Aim(EngineAim | engine.Index, engine.Footprint, true);
            return true;
        }
        return false;
    }

    internal void AdvanceEngineVolley()
    {
        var engine = EngineTarget;
        if (engine == null || engine.Burning || game.AreAllies(home.Player, engine.Owner) ||
            InField && (leader == 0 || game.GetSerf(leader)?.SiegeTask?.Engine != engine) ||
            !home.BowGuardEnabled || home.BowCapacity == 0 || Origin != Position || Progress < 1 ||
            !WithinRange(engine.Footprint) || Drawing && Ammo == 0)
        {
            CancelFire();
            return;
        }
        Target = engine.Footprint;
        if (Drawing)
        {
            if (game.SimulationTicks - DrawStart >= ReleaseTick) Fire(Target, 0, true);
            return;
        }
        if (ShotAge < ThirdImpact) return;
        SalvoPair = 0;
        ++experience;
        if (Ammo == 0) Recall();
        if (game.RandomInt() < 65536 / 32) engine.Ignite(home.Player);
    }
}
