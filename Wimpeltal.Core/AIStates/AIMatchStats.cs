/*
 * AIMatchStats.cs - measurement counters for AI balancing runs
 *
 * This file is part of Wimpeltal (based on freeserf.net, GPL v3 or later).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Wimpeltal.AIStates
{
    /// <summary>
    /// Counts what the AI decides about attacks and what follows from it, for headless balancing runs.
    /// The counters live beside the game (never in a saved state), are only collected after
    /// <see cref="Enable"/>, never use a random generator and never change the game.
    /// After loading a save they start at zero.
    /// </summary>
    public sealed class AIMatchStats
    {
        public sealed class PlayerCounters
        {
            /// <summary>Attack interval elapsed with the gate open (time, free knights, no hard times).</summary>
            public int AttackChecks { get; internal set; }
            /// <summary>Attack checks that passed the chance roll (attack state pushed).</summary>
            public int AttackDecisions { get; internal set; }
            public int Disputes { get; internal set; }
            public int Counterattacks { get; internal set; }
            public int QuickCounters { get; internal set; }
            public int NoReachableTarget { get; internal set; }
            public int NoValidTarget { get; internal set; }
            public int DeclinedMargin { get; internal set; }
            public int MoraleDeferrals { get; internal set; }
            public int AttacksIssued { get; internal set; }
            public int Salvos { get; internal set; }
            public int FireArrows { get; internal set; }
            public int BurnedAnnexes { get; internal set; }
            public int BowsDelivered { get; internal set; }
            public int BundlesDelivered { get; internal set; }
            public int ArchersLostInField { get; internal set; }
            public int AlliedPatrols { get; internal set; }
            public int AlliedAttacks { get; internal set; }
            public int TradeDelivered { get; internal set; }
            public int ReturnDelivered { get; internal set; }
            public int KnightsSent { get; internal set; }
            /// <summary>Sum over issued attacks of the knights available in range (before the attack limit).</summary>
            public int KnightsAvailable { get; internal set; }
            public int AttacksOnCastle { get; internal set; }
            public int CastleWaves { get; internal set; }
            public int CastleAttackers { get; internal set; }
            public int GuardsAtWarnings { get; internal set; }
            public int ThinGarrisonWarnings { get; internal set; }
            public int? CastleStockAtLoss { get; internal set; }
            public int? RealmReserveAtLoss { get; internal set; }
            public int? GuardsWantedAtLoss { get; internal set; }
            public uint? CastleLostSecond { get; internal set; }
            /// <summary>Castle attacks by knights in the defender's castle store: 0-5, 6-20, 21-60, more than 60.</summary>
            public int[] CastleAttacksByStore { get; } = new int[4];
            public int[] CastleConquestsByStore { get; } = new int[4];
            public int Conquests { get; internal set; }
            public int CastleConquests { get; internal set; }
            public SortedDictionary<string, int> ConquestsByType { get; } = new();
            public int Recruits { get; internal set; }
            public int ArenaPromotions { get; internal set; }
            public uint? FoundedSecond { get; internal set; }
            public SortedDictionary<string, int> Production { get; } = new();
            public uint? FirstAttackSecond { get; internal set; }
            public uint? FirstConquestSecond { get; internal set; }
            public uint? FirstContactSecond { get; internal set; }
        }

        static readonly ConditionalWeakTable<Game, AIMatchStats> Table = new();

        readonly Dictionary<uint, PlayerCounters> players = new();
        readonly Dictionary<(Building Castle, uint Attacker), int> castleStores = new();
        bool[] knightSeen = Array.Empty<bool>();
        bool knightBaseline;
        uint lastScanSecond = uint.MaxValue;

        /// <summary>Starts collecting counters for this game (idempotent).</summary>
        public static AIMatchStats Enable(Game game) => Table.GetValue(game, _ => new AIMatchStats());

        /// <summary>The counters of a game, or null when they are not collected.</summary>
        public static AIMatchStats Of(Game game) => game != null && Table.TryGetValue(game, out var stats) ? stats : null;

        public PlayerCounters For(uint player)
        {
            if (!players.TryGetValue(player, out var counters))
                players[player] = counters = new PlayerCounters();
            return counters;
        }

        public IReadOnlyDictionary<uint, PlayerCounters> Players => players;

        internal void RecordProduction(uint player, Resource.Type resource)
        {
            var counts = For(player).Production;
            // Beer also names the upper bound of the resource enum.
            string key = resource == Resource.Type.Beer ? nameof(Resource.Type.Beer) : resource.ToString();
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        internal static int StoreBucket(int store) => store <= 5 ? 0 : store <= 20 ? 1 : store <= 60 ? 2 : 3;

        /// <summary>Knights waiting in the castle's own store; the engine refills the castle garrison from them.</summary>
        internal static int CastleStoreKnights(Game game, Building castle)
        {
            var inventory = castle?.Inventory;
            if (inventory == null)
                return 0;
            int count = 0;
            foreach (var serf in game.Serfs)
            {
                if (serf.IsKnight && serf.Player == castle.Player && serf.SerfState == Serf.State.IdleInStock &&
                    serf.IdleInStockInventoryIndex == inventory.Index)
                    ++count;
            }
            return count;
        }

        internal static void Count(Game game, uint player, Action<PlayerCounters> change)
        {
            var stats = Of(game);
            if (stats != null)
                change(stats.For(player));
        }

        internal static void AttackIssued(Game game, Player player, Building target)
        {
            var stats = Of(game);
            if (stats == null || target == null)
                return;
            var counters = stats.For(player.Index);
            counters.AttacksIssued++;
            counters.KnightsSent += player.TotalKnightsAttacking;
            counters.KnightsAvailable += player.MaxAttackingKnights;
            counters.FirstAttackSecond ??= game.GameTime;
            if (target.BuildingType == Building.Type.Castle)
            {
                var defense = stats.For(target.Player);
                defense.CastleWaves++;
                defense.CastleAttackers += player.TotalKnightsAttacking;
                defense.GuardsAtWarnings += target.AvailablePatrolKnights;
                if (target.AvailablePatrolKnights <= 1) defense.ThinGarrisonWarnings++;
                int bucket = StoreBucket(CastleStoreKnights(game, target));
                counters.AttacksOnCastle++;
                counters.CastleAttacksByStore[bucket]++;
                stats.castleStores[(target, player.Index)] = bucket;
            }
        }

        // Several realms can attack the same castle. Only the occupation event
        // identifies the winner, and only that realm's last attack supplies the bucket.
        internal void RecordConquest(Game game, Building target, uint attacker)
        {
            var counters = For(attacker);
            counters.Conquests++;
            counters.FirstConquestSecond ??= game.GameTime;
            string type = target.BuildingType.ToString();
            counters.ConquestsByType[type] = counters.ConquestsByType.GetValueOrDefault(type) + 1;
            if (target.BuildingType != Building.Type.Castle)
                return;

            var defense = For(target.Player);
            var owner = game.GetPlayer(target.Player);
            defense.CastleStockAtLoss = CastleStoreKnights(game, target);
            defense.RealmReserveAtLoss = game.GetKnightCountInInventories(owner);
            defense.GuardsWantedAtLoss = (int)owner.CastleKnightsWanted;
            defense.CastleLostSecond = game.GameTime;
            counters.CastleConquests++;
            if (castleStores.TryGetValue((target, attacker), out int bucket))
                counters.CastleConquestsByStore[bucket]++;
            foreach (var player in game.Players)
                castleStores.Remove((target, player.Index));
        }

        /// <summary>Call after every <see cref="Game.Update"/> of a measured game. Reads the game only.</summary>
        public void Observe(Game game)
        {
            if (game.GameTime == lastScanSecond)
                return;
            lastScanSecond = game.GameTime;
            foreach (var player in game.Players)
                if (player.HasCastle) For(player.Index).FoundedSecond ??= game.GameTime;
            ScanRecruits(game);
            if (game.GameTime % 10 == 0)
                ScanContact(game);
        }

        void ScanRecruits(Game game)
        {
            bool[] now = new bool[Math.Max(knightSeen.Length, 64)];
            foreach (var serf in game.Serfs)
            {
                if (!serf.IsKnight)
                    continue;
                uint index = serf.Index;
                if (index >= now.Length)
                    Array.Resize(ref now, (int)Math.Max(index + 1, now.Length * 2));
                now[index] = true;
                if (knightBaseline && (index >= knightSeen.Length || !knightSeen[index]))
                    For(serf.Player).Recruits++;
            }
            knightSeen = now;
            knightBaseline = true;
        }

        void ScanContact(Game game)
        {
            foreach (var player in game.Players)
            {
                var counters = For(player.Index);
                if (counters.FirstContactSecond != null)
                    continue;
                if (game.Buildings.Any(player.CanAttackBuilding))
                    counters.FirstContactSecond = game.GameTime;
            }
        }

        /// <summary>Knights per rank (Knight0..Knight4) of a realm at this moment.</summary>
        static int[] Ranks(Game game, uint player)
        {
            var ranks = new int[5];
            foreach (var serf in game.Serfs)
                if (serf.Player == player && serf.IsKnight)
                    ranks[serf.SerfType - Serf.Type.Knight0]++;
            return ranks;
        }

        /// <summary>A plain copy for JSON output.</summary>
        public object Snapshot(Game game)
        {
            foreach (var player in game.Players)
                For(player.Index);
            return Snapshot(game, 0);
        }

        object Snapshot(Game game, int _) => players.OrderBy(entry => entry.Key).Select(entry => new
        {
            Player = entry.Key,
            entry.Value.FoundedSecond,
            ActiveBuildings = game.GetPlayerBuildings(game.GetPlayer(entry.Key)).Count(b =>
                b.BuildingType != Building.Type.Castle && b.IsDone && !b.IsBurning && b.IsActive),
            Production = new SortedDictionary<string, int>(entry.Value.Production),
            Ranks = Ranks(game, entry.Key),
            ArenaPromotions = entry.Value.ArenaPromotions,
            entry.Value.CastleWaves, entry.Value.CastleAttackers, entry.Value.GuardsAtWarnings,
            entry.Value.ThinGarrisonWarnings, entry.Value.CastleStockAtLoss, entry.Value.RealmReserveAtLoss,
            entry.Value.GuardsWantedAtLoss, entry.Value.CastleLostSecond,
            Farms = game.GetPlayer(entry.Key).GetCompletedBuildingCount(Building.Type.Farm),
            StaffedBreweries = game.GetPlayerBuildings(game.GetPlayer(entry.Key)).Count(b =>
                b.BuildingType == Building.Type.Brewery && b.IsDone && !b.IsBurning && b.HasSerf),
            ArcherPosts = game.GetPlayerBuildings(game.GetPlayer(entry.Key)).Count(b => b.BowCapacity > 0),
            Archers = game.GetPlayerBuildings(game.GetPlayer(entry.Key)).Sum(b => b.ArcherCount),
            Bowyers = game.GetPlayer(entry.Key).GetCompletedBuildingCount(Building.Type.Bowyer),
            entry.Value.BowsDelivered, entry.Value.BundlesDelivered,
            entry.Value.Salvos, entry.Value.FireArrows, entry.Value.BurnedAnnexes, entry.Value.ArchersLostInField,
            TrainingArenas = game.GetPlayer(entry.Key) is { } owner ? (int)owner.GetCompletedBuildingCount(Building.Type.TrainingArena) : 0,
            entry.Value.AttackChecks, entry.Value.AttackDecisions, entry.Value.NoReachableTarget, entry.Value.NoValidTarget,
            entry.Value.MoraleDeferrals,
            Morale = game.GetPlayer(entry.Key).KnightMorale,
            Breweries = game.GetPlayer(entry.Key).GetCompletedBuildingCount(Building.Type.Brewery),
            GoldSmelters = game.GetPlayer(entry.Key).GetCompletedBuildingCount(Building.Type.GoldSmelter),
            BeerAtPosts = game.GetPlayerBuildings(game.GetPlayer(entry.Key)).Sum(b => b.MilitaryBeerCount),
            GoldAtPosts = game.GetPlayerBuildings(game.GetPlayer(entry.Key)).Sum(b => (int)b.MilitaryGoldCount()),
            entry.Value.DeclinedMargin, entry.Value.AttacksIssued, entry.Value.KnightsSent, entry.Value.KnightsAvailable,
            entry.Value.AttacksOnCastle, CastleAttacksByStore = entry.Value.CastleAttacksByStore.ToArray(),
            CastleConquestsByStore = entry.Value.CastleConquestsByStore.ToArray(),
            entry.Value.Conquests, entry.Value.CastleConquests,
            ConquestsByType = new SortedDictionary<string, int>(entry.Value.ConquestsByType),
            entry.Value.Recruits, entry.Value.FirstAttackSecond, entry.Value.FirstConquestSecond, entry.Value.FirstContactSecond
        }).ToArray();
    }
}
