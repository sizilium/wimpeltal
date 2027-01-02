using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Wimpeltal
{
    using MapPos = System.UInt32;

    /// <summary>
    /// Gentle mail for typical beginner mistakes (review 2.3.76, feature 6). A hint is
    /// sent when a mistake has lasted <see cref="PersistSeconds"/> of game time, only to
    /// human players, only in the first <see cref="FirstSeconds"/> of a game, never in a
    /// tutorial, each kind at most once per game and at most one hint every
    /// <see cref="GapSeconds"/>. The letters are ordinary notifications, so the message
    /// filter in the settings and the read/discard paths apply to them.
    ///
    /// Read-only towards the game: no random numbers, no flag search IDs (those are
    /// saved), no change of state other than the letter itself. Neither the memory of
    /// sent hints, the running timers nor the hint letters themselves are saved
    /// (format 2 stays; <see cref="Notification.IsStored"/> keeps hints out of the save,
    /// so an older build never meets a letter it cannot show). After loading, a hint
    /// whose mistake still persists may come once more, at the earliest
    /// <see cref="PersistSeconds"/> after loading and then one every
    /// <see cref="GapSeconds"/>, never two at once. Within one session an unread hint
    /// in the mail queue counts as sent.
    ///
    /// Only the human a person plays in this process gets hints: <see cref="UI.Interface.SetPlayer"/>
    /// registers <see cref="UI.Interface.HintRecipient"/> through <see cref="WatchLocal"/>;
    /// spectators (also the remote ones of a network game) get none. Games without a
    /// viewer (headless matches, engine tests) stay without hint mail.
    /// </summary>
    internal sealed class BeginnerHints
    {
        internal const uint FirstSeconds = 3 * 3600;
        internal const uint PersistSeconds = 4 * 60;
        internal const uint GapSeconds = 5 * 60;
        // Positions searched for trees around a woodcutter (the woodcutter's own range).
        internal const uint TreeSearch = 128;
        internal const int FewTrees = 4;

        internal static readonly Notification.Type[] Kinds =
        [
            Notification.Type.HintNoRoad,
            Notification.Type.HintMineFood,
            Notification.Type.HintUnreachableMilitary,
            Notification.Type.HintNoForester
        ];

        static readonly ConditionalWeakTable<Game, BeginnerHints> hints = new();

        readonly Dictionary<(uint Player, uint Building, Notification.Type Kind), uint> since = new();
        readonly HashSet<(uint Player, Notification.Type Kind)> sent = [];
        readonly Dictionary<uint, uint> lastHint = [];
        Func<Player> watched;

        /// <summary>The player shown to a person in this game (null: nobody).</summary>
        internal static void Watch(Game game, Player player) => WatchLocal(game, player == null ? null : () => player);

        /// <summary>
        /// The player that gets hints, asked once per game second (null: nobody). The
        /// interface passes the human it plays for in this process, so a spectator or
        /// a host that watches another realm never fills a queue that is not its own.
        /// </summary>
        internal static void WatchLocal(Game game, Func<Player> player)
        {
            if (game != null)
                hints.GetValue(game, _ => new BeginnerHints()).watched = player;
        }

        /// <summary>Called once per game second by <see cref="Game"/> outside tutorials.</summary>
        internal static void Update(Game game)
        {
            if (game.GameTypeValue == (int)Game.GameType.Tutorial || game.WinningPlayer >= 0 ||
                game.GameTime >= FirstSeconds)
                return;

            if (hints.TryGetValue(game, out var state) && state.watched?.Invoke() is { } player)
                state.Check(game, player);
        }

        void Check(Game game, Player watched)
        {
            uint now = game.GameTime;
            var seen = new HashSet<(uint, uint, Notification.Type)>();

            foreach (var player in game.Players)
            {
                if (player != watched || player.IsAI || !player.Face.IsHuman() || !player.IsInGame || !player.HasCastle ||
                    game.IsRealmEliminated(player))
                    continue;

                var mistakes = Find(game, player);
                foreach (var (building, kind) in mistakes)
                {
                    var key = (player.Index, building.Index, kind);
                    seen.Add(key);
                    if (!since.ContainsKey(key))
                        since[key] = now;
                }

                if (lastHint.TryGetValue(player.Index, out uint last) && now - last < GapSeconds)
                    continue;

                foreach (var (building, kind) in mistakes)
                {
                    if (sent.Contains((player.Index, kind)) || player.HasNotificationOfType(kind) ||
                        now - since[(player.Index, building.Index, kind)] < PersistSeconds)
                        continue;

                    sent.Add((player.Index, kind));
                    lastHint[player.Index] = now;
                    player.AddNotification(kind, building.Position, LetterData(building));
                    break;
                }
            }

            // A mistake that was fixed starts its timer again if it comes back.
            foreach (var key in since.Keys.Where(key => !seen.Contains(key)).ToList())
                since.Remove(key);
        }

        /// <summary>The mistakes of a player right now, in the order the hints are sent.</summary>
        internal static List<(Building Building, Notification.Type Kind)> Find(Game game, Player player)
        {
            var result = new List<(Building, Notification.Type)>();
            var buildings = game.GetPlayerBuildings(player).Where(b => !b.IsBurning).ToList();
            var connected = ConnectedFlags(game, player, buildings);

            foreach (var building in buildings)
            {
                var type = building.BuildingType;
                if (type is Building.Type.None or Building.Type.Castle or Building.Type.Stock)
                    continue;

                if (!connected.Contains(building.FlagIndex))
                {
                    // A new harbour over the sea gets everything from the ship.
                    if (type == Building.Type.Harbour && !building.IsDone && game.IsOutpost(building.Index)) continue;
                    result.Add((building, building.IsMilitary(false)
                        ? Notification.Type.HintUnreachableMilitary : Notification.Type.HintNoRoad));
                    continue;
                }

                if (building.IsDone && IsMine(type) && !building.MinePaused && building.HasSerf &&
                    building.GetResourceCountInStock(0) == 0 && building.GetRequestedInStock(0) == 0)
                    result.Add((building, Notification.Type.HintMineFood));
            }

            if (player.GetTotalBuildingCount(Building.Type.Forester) == 0)
                foreach (var lumberjack in buildings.Where(b => b.BuildingType == Building.Type.Lumberjack && b.IsDone))
                    if (CountTrees(game.Map, lumberjack.Position) < FewTrees)
                        result.Add((lumberjack, Notification.Type.HintNoForester));

            // One kind at a time, in a fixed order: roads first, they block everything else.
            return result.OrderBy(entry => System.Array.IndexOf(Kinds, entry.Item2)).ToList();
        }

        static bool IsMine(Building.Type type) => type is Building.Type.StoneMine or Building.Type.CoalMine
            or Building.Type.IronMine or Building.Type.GoldMine;

        /// <summary>
        /// The picture of the classic letter (NotificationBox): a mine as its offset
        /// from the stone mine (as MineEmpty), a military building as 0/1/2 for hut,
        /// tower and fortress (as KnightOccupied), 0 for the rest. Hints are never
        /// saved, so the value does not touch the save format (R2).
        /// </summary>
        internal static uint LetterData(Building building) => building.BuildingType switch
        {
            var type when IsMine(type) => (uint)(type - Building.Type.StoneMine),
            Building.Type.Tower => 1u,
            Building.Type.Fortress => 2u,
            _ => 0u
        };

        // Flags reached over roads and boat routes from a finished castle, warehouse or harbour of the player.
        // Own breadth-first search: Flag searches would advance the saved search counter.
        static HashSet<uint> ConnectedFlags(Game game, Player player, List<Building> buildings)
        {
            var reached = new HashSet<uint>();
            var queue = new Queue<Flag>();
            foreach (var building in buildings)
                if (building.IsDone && building.BuildingType is Building.Type.Castle or Building.Type.Stock or Building.Type.Harbour &&
                    game.GetFlag(building.FlagIndex) is { } root && reached.Add(root.Index))
                    queue.Enqueue(root);

            while (queue.TryDequeue(out var flag))
                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    // Only the hint may anticipate a crossing, and only from its
                    // supplied construction bank. Never create a transport link.
                    Flag next;
                    if (flag.HasPath(direction)) next = flag.GetOtherEndFlag(direction);
                    else if (game.Bridges.Count > 0 && game.BridgeAt(flag.Position, direction) is { Finished: false } span &&
                        span.Start == flag.Position && span.Owner == player.Index)
                        next = game.GetFlagAtPosition(span.End);
                    else continue;
                    if (next != null && next.Player == player.Index && reached.Add(next.Index))
                        queue.Enqueue(next);
                }

            return reached;
        }

        internal static int CountTrees(Map map, MapPos position)
        {
            int trees = 0;
            for (uint i = 1; i <= TreeSearch; ++i)
            {
                var obj = map.GetObject(map.PositionAddSpirally(position, i));
                if (obj >= Map.Object.Tree0 && obj <= Map.Object.Pine7)
                    ++trees;
            }
            return trees;
        }
    }
}
