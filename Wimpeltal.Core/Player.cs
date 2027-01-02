/*
 * Player.cs - Player related functions
 *
 * Copyright (C) 2013-2017  Jon Lund Steffensen
 * Copyright (C) 2018-2019  Robert Schneckenhaus
 *
 * This file is part of freeserf.net. freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see <http://www.gnu.org/licenses/>.
 */

using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal
{
    using Serialize;
    using word = UInt16;
    using dword = UInt32;
    using GameTime = UInt32;
    using MapPos = UInt32;
    using Notifications = Queue<Notification>;
    using ResourceMap = Serialize.DirtyArrayWithEnumIndex<Resource.Type, uint>;

    internal partial class Player : GameObject
    {
        const uint AIEmergencyShortageSeconds = 15;
        const uint BlockedSawmillShortageSeconds = 15;
        const uint EmergencyShortageSeconds = 5 * 60;
        const uint EmergencyRecoverySeconds = 60;
        static readonly Building.Type[] EmergencyBuildings =
            [Building.Type.Lumberjack, Building.Type.Stonecutter, Building.Type.Sawmill];

        // We only serialize the settings and the player state
        [Data]
        private readonly PlayerSettings settings = new PlayerSettings();
        [Data]
        private readonly PlayerState state = new PlayerState();
        
        // Those are only saved locally
        readonly Notifications notifications = new Notifications();
        readonly Dictionary<MapPos, GameTime> lastUnderAttackNotificationTimes = new Dictionary<MapPos, GameTime>();
        readonly HashSet<uint> siegeAlerts = new();
        const uint SiegeQuietSeconds = 5 * 60;
        uint nextSiegeLetter;
        uint selectedBuildingIndex = 0;

        // TODO: move to state as multiplayer games won't have the info otherwise
        readonly uint[,] playerStatHistory = new uint[16, 112];
        readonly uint[,] resourceCountHistory = new uint[Global.NUM_RESOURCE_TYPES, 120];

        /// <summary>
        /// Target building that should be attacked.
        /// Used in start attack gui window.
        /// </summary>
        public int BuildingToAttack { get; set; } = 0;
        /// <summary>
        /// The amount of knights that should be send to fight.
        /// Used in start attack gui window.
        /// </summary>
        public int TotalKnightsAttacking { get; set; } = 0;
        /// <summary>
        /// Number of buildings that provide knights for the attack.
        /// </summary>
        public int AttackingBuildingCount { get; set; } = 0;
        /// <summary>
        /// Indices of the attacking buildings.
        /// </summary>
        private uint[] attackingBuildings = new uint[64];
        /// <summary>
        /// Maximum knights per distance level that can be send to fight.
        /// Used in start attack gui window.
        /// </summary>
        public int[] MaxAttackingKnightsByDistance { get; set; } = new int[4];
        /// <summary>
        /// Maximum knights that can be send to fight.
        /// Used in start attack gui window.
        /// </summary>
        public int MaxAttackingKnights { get; set; } = 0;
        /// <summary>
        /// The currently selected building or flag.
        /// </summary>
        public uint SelectedObjectIndex { get; set; } = 0;

        public AI AI { get; set; } = null;

        public Player(Game game, uint index)
            : base(game, index)
        {
            ResetFoodPriority();
            ResetPlanksPriority();
            ResetSteelPriority();
            ResetCoalPriority();
            ResetWheatPriority();

            ResetFlagPriority();
            ResetInventoryPriority();

            SetKnightOccupations(0x10, 0x32, 0x43);

            TrackProperty(nameof(settings), settings);
            TrackProperty(nameof(state), state);
        }

        public bool EmergencyProgramActive
        {
            get => state.EmergencyProgramActive;
            private set
            {
                if (value == state.EmergencyProgramActive)
                    return;

                if (value && !state.IsAI && state.EmergencyProgramWasDeactivatedOnce)
                    return; // can't be reactivated for human players

                if (value)
                {
                    AddNotification(Notification.Type.EmergencyActive, state.CastlePosition, state.CastlePosition);
                }
                else
                {
                    AddNotification(Notification.Type.EmergencyNeutral, state.CastlePosition, state.CastlePosition);
                }

                state.EmergencyProgramActive = value;

                if (!value)
                    state.EmergencyProgramWasDeactivatedOnce = true;
            }
        }

        public void Init(uint intelligence, uint supplies)
        {
            settings.Flags = PlayerSettingFlags.None;
            state.Flags = PlayerStateFlags.None;

            state.InitialSupplies = (byte)supplies;
            SetAIIntelligence(intelligence);
            state.IsInGame = true;

            if (!Face.IsHuman())
                state.IsAI = true;
        }

        public PlayerInfo GetPlayerInfo()
        {
            var info = new PlayerInfo(state.Face, state.Color, state.Intelligence, state.InitialSupplies);

            if (state.HasCastle)
            {
                info.CastlePosition = new PlayerInfo.Position(
                    (int)Game.Map.PositionColumn(state.CastlePosition),
                    (int)Game.Map.PositionRow(state.CastlePosition)
                );
            }

            return info;
        }

        public void InitView(Color color, PlayerFace face)
        {
            state.Face = face;
            state.Color = color;
            state.IsAI = !face.IsHuman();
            if (!state.IsAI && Game.MiddleAttackRules) AttackPriority = AttackOrder.Middle;
        }

        /* Tutorial 6's enemy: without a face, with a castle but not in the
           game, its military buildings fully occupied (Amiga
           game_init_start_castles @0x4a78). */
        public void InitPassive(Color color)
        {
            state.Face = PlayerFace.None;
            state.Color = color;
            state.Flags = PlayerStateFlags.HasCastle;
            state.IsInGame = false;

            SetKnightOccupations(0x44, 0x44, 0x44);
        }

        public Color Color => state.Color;
        public PlayerFace Face => state.Face;
        internal PlayerFace StrategyFace => AI?.Character ?? Face;
        /// <summary>
        /// Whether player has built the initial castle.
        /// </summary>
        public bool HasCastle => state.HasCastle;
        internal MapPos HomePosition => Game.AllMilitaryVictory && HasCastle
            ? Game.RealmHome(this) : CastlePosition;
        public MapPos CastlePosition
        {
            get => state.CastlePosition;
            internal set => state.CastlePosition = value;
        }
        public uint CastleInventoryIndex
        {
            get => state.CastleInventoryIndex;
            internal set => state.CastleInventoryIndex = value;
        }
        /// <summary>
        /// Whether the strongest knight should be sent to fight.
        /// </summary>
        public bool SendStrongest
        {
            get => AttackPriority == AttackOrder.Strongest;
            set => AttackPriority = value ? AttackOrder.Strongest : AttackOrder.Weakest;
        }

        internal AttackOrder AttackPriority
        {
            get => settings.AttackPriority;
            set => settings.AttackPriority = value;
        }

        // Prefer the nearest rank to III, saving the stronger knight on ties.
        internal int AttackPreference(Serf.Type type)
        {
            int rank = type - Serf.Type.Knight0;
            return AttackPriority switch
            {
                AttackOrder.Strongest => -rank,
                AttackOrder.Middle => Math.Abs(rank - 2) * 5 + rank,
                _ => rank
            };
        }
        /// <summary>
        /// Whether cycling of knights is in progress.
        /// </summary>
        public bool CyclingKnights => state.CyclingKnightsInProgress;
        /// <summary>
        /// Whether a notification is queued for this player.
        /// </summary>
        public bool HasNotifications { get; private set; } = false;
        // The same "new mail" bit without beginner hints, for the save (flag 0x08):
        // a save with an unread hint is the save of the same game without it.
        bool newStoredMail = false;
        internal Notification.Type CollectNewMessages(Func<Notification.Type, bool> enabled)
        {
            HasNotifications = false;
            newStoredMail = false;
            // Filter the entire batch, even behind an older unread letter. Keep
            // the visible queue in order and only announce newly arrived mail.
            var signal = Notification.Type.None;
            List<Notification> rivalLetters = null;
            for (int remaining = notifications.Count; remaining > 0; remaining--)
            {
                var message = notifications.Dequeue();
                if (!enabled(message.NotificationType)) continue;
                // One sound per batch. A fresh attack takes precedence over
                // the ordinary bell even when another letter arrived first.
                if (!message.Announced && (signal == Notification.Type.None || Notification.IsAlarm(message.NotificationType)))
                    signal = message.NotificationType;
                if (!message.Announced && message.Fresh) MessageArrived?.Invoke(message);
                message.Announced = true;
                // Even a later warning or hint must precede unread rival mail.
                if (message.NotificationType == Notification.Type.RivalLetter)
                    (rivalLetters ??= new()).Add(message);
                else notifications.Enqueue(message);
            }
            if (rivalLetters != null)
                foreach (var letter in rivalLetters) notifications.Enqueue(letter);
            return signal;
        }
        /// <summary>
        /// Whether the knight level of military buildings is temporarily
        /// reduced bacause of cycling of the knights.
        /// </summary>
        public bool ReducedKnightLevel => state.CyclingKnightsReducedLevel;
        /// <summary>
        /// Whether the cycling of knights is in the second phase.
        /// </summary>
        /// <returns></returns>
        public bool CyclingKnightsInSecondPhase => state.CyclingKnightsSecondPhase;
        /// <summary>
        /// Whether this player is a computer controlled opponent.
        /// </summary>
        public bool IsAI => state.IsAI;
        /// <summary>
        /// Whether the player takes part in the game. Tutorial 6's enemy
        /// does not (Amiga player flag bit 6).
        /// </summary>
        public bool IsInGame => state.IsInGame;
        public bool HasLeftGame
        {
            get => state.HasLeftGame;
            internal set => state.HasLeftGame = value;
        }

        public uint GetSerfCount(Serf.Type type)
        {
            return state.SerfCounts[type];
        }

        public uint TotalKnightCount =>
            GetSerfCount(Serf.Type.Knight0) +
            GetSerfCount(Serf.Type.Knight1) +
            GetSerfCount(Serf.Type.Knight2) +
            GetSerfCount(Serf.Type.Knight3) +
            GetSerfCount(Serf.Type.Knight4);

        // Keep the 27 historic ranks (including retired slots) intact in saves.
        // Two additional insertion points give the road goods independent ranks.
        int bowRank, arrowRank;
        internal bool HasBowPriorities => Game.BowRulesV24 && Game.BowRules;
        internal int TransportGoodsLimit => HasBowPriorities ? (int)Resource.Type.ArrowBundle + 1 : Global.NUM_RESOURCE_TYPES;
        internal bool CanPrioritizeGood(uint id) => id < TransportGoodsLimit && Resource.Goods.IsRoadGood((Resource.Type)id);
        internal Resource.Type[] TransportOrder() => Enumerable.Range(0, TransportGoodsLimit)
            .Select(i => (Resource.Type)i).Where(Resource.Goods.IsRoadGood).OrderByDescending(GetFlagPriority).ToArray();

        void ResetBowRanks()
        {
            // Just below the first three slots (planks, stone, steel by default).
            arrowRank = Global.NUM_RESOURCE_TYPES - 2;
            bowRank = arrowRank + 1;
        }

        public int GetFlagPriority(Resource.Type resource)
        {
            if (Resource.Goods.IsBowCargo(resource))
            {
                if (HasBowPriorities) return resource == Resource.Type.Bow ? bowRank : arrowRank;
                resource = Resource.Type.Sword;
            }
            if (resource <= Resource.Type.None || resource >= Resource.Type.GroupFood) return 0;
            int rank = settings.FlagPriorities[resource];
            if (HasBowPriorities)
            {
                if (rank >= Math.Min(bowRank, arrowRank)) ++rank;
                if (rank >= Math.Max(bowRank, arrowRank)) ++rank;
            }
            return rank;
        }

        // Enqueue a new notification message for player.
        public void AddNotification(Notification.Type type, MapPos position, uint data) =>
            AddNotification(type, position, data, null);

        internal void AddNotification(Notification.Type type, MapPos position, uint data, Resource.Type[] cargo,
            bool alternateLetter = false, RivalLetters.Occasion occasion = RivalLetters.Occasion.Conflict, uint attackedEngine = 0)
        {
            var notification = new Notification();
            notification.NotificationType = type;
            notification.Position = position;
            notification.Data = data;
            notification.AttackedEngine = attackedEngine;
            notification.Cargo = cargo;
            notification.AlternateLetter = alternateLetter;
            notification.LetterOccasion = occasion;
            notification.Fresh = true;

            if (type is Notification.Type.UnderAttack or Notification.Type.TribockUnderAttack)
                lastUnderAttackNotificationTimes[position] = Game.GameTime;

            // Loading a shared match replays it from the start. Its old messages
            // were read long ago; keep only those of the last two minutes. The
            // chronicle still hears all of them.
            if (Game.Online is not { } match || match.Tick >= match.ReplayUntil - 120 * Global.TICKS_PER_SEC)
            {
                HasNotifications = true;
                if (Notification.IsStored(type) || type is Notification.Type.UnderSiege or Notification.Type.TribockUnderAttack)
                    newStoredMail = true;
                notifications.Enqueue(notification);
            }
            NotificationFeed.Raise(this, notification);
        }

        public bool HasAnyNotification => notifications.Count > 0;
        internal int PendingMessages(Func<Notification.Type, bool> enabled)
        {
            int count = 0;
            foreach (var item in notifications)
                if (enabled(item.NotificationType)) count++;
            return count;
        }

        public bool HasNotificationOfType(Notification.Type type)
        {
            return notifications.Any(m => m.NotificationType == type);
        }

        // The combat clock is refreshed for every attacker, even when the
        // corresponding letter is filtered, already read, or on cooldown.
        internal bool UnderAttackForAdvice()
        {
            if (Game.RulesV58 && Game.HasSiege)
            {
                foreach (var wagon in Game.Tribocks)
                    if (wagon.Target != Global.INVALID_MAPPOS && wagon.Enemy == Index && !wagon.Burning ||
                        wagon.Phase == SiegePhase.Deploying && siegeAlerts.Contains(wagon.Index)) return true;
                foreach (var shot in Game.SiegeShots)
                    if (shot.Enemy == Index && shot.Age < shot.Duration) return true;
            }
            // Check only when considering a new tip. Include the march, field
            // duels and the gate even after the player has read the letter.
            foreach (var seen in lastUnderAttackNotificationTimes.Values)
                if (unchecked(Game.GameTime - seen) < 20) return true;
            foreach (var knight in Game.Serfs.Snapshot())
                if (knight.Player != Index && knight.IsKnight && knight.BowAssaultTarget?.Player == Index)
                    return true;
            foreach (var post in Game.GetPlayerBuildings(this))
                if (post.IsMilitary() && post.IsDone && !post.IsBurning && FightingAtGate(post.Position))
                    return true;
            return false;
        }

        internal bool CastleUnderSiege
        {
            get
            {
                if (!HasCastle || Game.StandingCastle(this) == null) return false;
                if (lastUnderAttackNotificationTimes.TryGetValue(CastlePosition, out uint seen) &&
                    unchecked(Game.GameTime - seen) < 20) return true;
                // A loaded game can resume in the middle of a duel without a letter.
                return FightingAtGate(CastlePosition);
            }
        }

        internal bool FightingAtGate(MapPos position)
        {
            if (position >= Game.Map.TileCount) return false;
            var attacker = Game.GetSerfAtPosition(Game.Map.MoveDownRight(position));
            return attacker != null && !Game.AreAllies(attacker.Player, Index) && attacker.SerfState is
                Serf.State.KnightEngagingBuilding or Serf.State.KnightPrepareAttacking or
                Serf.State.KnightAttacking or Serf.State.KnightAttackingVictory or
                Serf.State.KnightAttackingDefeat or Serf.State.KnightOccupyEnemyBuilding;
        }

        internal void WarnOfAttack(MapPos position, uint attacker, Notification.Type letter = Notification.Type.UnderAttack, uint attackedEngine = 0)
        {
            if (lastUnderAttackNotificationTimes.TryGetValue(position, out var last) &&
                Game.GameTime - last <= 45) return;
            if (letter != Notification.Type.None) AddNotification(letter, position, attacker, null, attackedEngine: attackedEngine);
            else ResetUnderAttackNotificationTime(position);
        }

        // Group a whole battery into one letter per defending player.
        // Track every deployment even when its letter is suppressed.
        internal void WarnOfSiege(Tribock engine)
        {
            // The combat clock must not depend on this client's inbox or replay.
            WarnOfAttack(engine.Position, engine.Owner, Notification.Type.None);
            if (!siegeAlerts.Add(engine.Index) || Game.GameTime < nextSiegeLetter) return;
            // Reinforcements within a shot's range belong to the same ongoing
            // siege, even if the first letter was read many minutes ago.
            foreach (var other in Game.Tribocks)
                if (other.Index != engine.Index && siegeAlerts.Contains(other.Index) &&
                    Game.Map.Distance(engine.Position, other.Position) <= 12) return;
            nextSiegeLetter = Game.GameTime + SiegeQuietSeconds;
            AddNotification(Notification.Type.UnderSiege, engine.Position, engine.Owner);
        }

        internal void EndSiegeAlert(uint engine) => siegeAlerts.Remove(engine);

        public void ResetUnderAttackNotificationTime(MapPos position)
        {
            lastUnderAttackNotificationTimes[position] = Game.GameTime;
        }

        public GameTime GetMostRecentUnderAttackNotificationTime(uint position = Global.INVALID_MAPPOS)
        {
            return lastUnderAttackNotificationTimes.ContainsKey(position)
                ? lastUnderAttackNotificationTimes[position]
                : 0;
        }

        internal bool DiscardMessage(Func<Notification.Type, bool> enabled)
        {
            // Match normal inbox filtering without opening the letter or moving the camera.
            while (notifications.Count > 0)
                if (enabled(notifications.Dequeue().NotificationType)) return true;
            return false;
        }

        public Notification PopNotification()
        {
            return notifications.Dequeue();
        }

        /// <summary>A new letter the player wants to see. For the picture only.</summary>
        internal System.Action<Notification> MessageArrived;

        internal bool HasNewLesson => notifications.Any(n =>
            n.NotificationType == Notification.Type.MissionLesson && !n.Announced);

        internal void MoveLessonToFront()
        {
            var letters = notifications.OrderBy(n => n.NotificationType != Notification.Type.MissionLesson).ToArray();
            notifications.Clear();
            foreach (var letter in letters) notifications.Enqueue(letter);
        }

        public Notification PeekNotification()
        {
            return notifications.Peek();
        }

        /// <summary>
        /// Set defaults for food distribution priorities.
        /// </summary>
        public void ResetFoodPriority()
        {
            settings.FoodStonemine = 13100;
            settings.FoodCoalmine = 45850;
            settings.FoodIronmine = 45850;
            settings.FoodGoldmine = 65500;
            BeerTavern = 65500;
            BeerMilitary = 26200;
        }

        /// <summary>
        /// Set defaults for planks distribution priorities.
        /// </summary>
        public void ResetPlanksPriority()
        {
            settings.PlanksConstruction = 65500;
            settings.PlanksBoatbuilder = 3275;
        }

        /// <summary>
        /// Set defaults for steel distribution priorities.
        /// </summary>
        public void ResetSteelPriority()
        {
            settings.SteelWeaponsmith = 65500;
        }

        /// <summary>
        /// Set defaults for coal distribution priorities.
        /// </summary>
        public void ResetCoalPriority()
        {
            settings.CoalSteelsmelter = 32750;
            settings.CoalGoldsmelter = 65500;
            settings.CoalWeaponsmith = 52400;
        }

        /// <summary>
        /// Set defaults for wheat distribution priorities.
        /// </summary>
        public void ResetWheatPriority()
        {
            settings.WheatPigfarm = 65500;
            settings.WheatMill = 32750;
        }

        /// <summary>
        /// Set defaults for flag priorities.
        /// </summary>
        public void ResetFlagPriority()
        {
            settings.FlagPriorities[Resource.Type.GoldOre] = 1;
            settings.FlagPriorities[Resource.Type.GoldBar] = 2;
            settings.FlagPriorities[Resource.Type.Beer] = BeerFlagRank;
            settings.FlagPriorities[Resource.Type.Wheat] = 4;
            settings.FlagPriorities[Resource.Type.Flour] = 5;
            settings.FlagPriorities[Resource.Type.Pig] = 6;

            settings.FlagPriorities[Resource.Type.Boat] = 7;
            settings.FlagPriorities[Resource.Type.Pincer] = 8;
            settings.FlagPriorities[Resource.Type.Scythe] = 9;
            settings.FlagPriorities[Resource.Type.Rod] = 10;
            settings.FlagPriorities[Resource.Type.Cleaver] = 11;

            settings.FlagPriorities[Resource.Type.Saw] = 12;
            settings.FlagPriorities[Resource.Type.Axe] = 13;
            settings.FlagPriorities[Resource.Type.Pick] = 14;
            settings.FlagPriorities[Resource.Type.Shovel] = 15;
            settings.FlagPriorities[Resource.Type.Hammer] = 16;

            settings.FlagPriorities[Resource.Type.Shield] = 17;
            settings.FlagPriorities[Resource.Type.Sword] = 18;
            settings.FlagPriorities[Resource.Type.Bread] = 19;
            settings.FlagPriorities[Resource.Type.Meat] = 20;
            settings.FlagPriorities[Resource.Type.Fish] = 21;

            settings.FlagPriorities[Resource.Type.IronOre] = 22;
            settings.FlagPriorities[Resource.Type.Lumber] = 23;
            settings.FlagPriorities[Resource.Type.Coal] = 24;
            settings.FlagPriorities[Resource.Type.Steel] = 25;
            settings.FlagPriorities[Resource.Type.Stone] = 26;
            settings.FlagPriorities[Resource.Type.Plank] = 27;
            ResetBowRanks();
        }

        /// <summary>
        /// Set defaults for inventory priorities.
        /// </summary>
        public void ResetInventoryPriority()
        {
            settings.InventoryPriorities[Resource.Type.Wheat] = 1;
            settings.InventoryPriorities[Resource.Type.Flour] = 2;
            settings.InventoryPriorities[Resource.Type.Pig] = 3;
            settings.InventoryPriorities[Resource.Type.Bread] = 4;
            settings.InventoryPriorities[Resource.Type.Fish] = 5;

            settings.InventoryPriorities[Resource.Type.Meat] = 6;
            settings.InventoryPriorities[Resource.Type.Lumber] = 7;
            settings.InventoryPriorities[Resource.Type.Plank] = 8;
            settings.InventoryPriorities[Resource.Type.Beer] = BeerInventoryRank;
            settings.InventoryPriorities[Resource.Type.Boat] = 10;
            settings.InventoryPriorities[Resource.Type.Stone] = 11;

            settings.InventoryPriorities[Resource.Type.Coal] = 12;
            settings.InventoryPriorities[Resource.Type.IronOre] = 13;
            settings.InventoryPriorities[Resource.Type.Steel] = 14;
            settings.InventoryPriorities[Resource.Type.Shovel] = 15;
            settings.InventoryPriorities[Resource.Type.Hammer] = 16;

            settings.InventoryPriorities[Resource.Type.Rod] = 17;
            settings.InventoryPriorities[Resource.Type.Cleaver] = 18;
            settings.InventoryPriorities[Resource.Type.Scythe] = 19;
            settings.InventoryPriorities[Resource.Type.Axe] = 20;
            settings.InventoryPriorities[Resource.Type.Saw] = 21;

            settings.InventoryPriorities[Resource.Type.Pick] = 22;
            settings.InventoryPriorities[Resource.Type.Pincer] = 23;
            settings.InventoryPriorities[Resource.Type.Shield] = 24;
            settings.InventoryPriorities[Resource.Type.Sword] = 25;
            settings.InventoryPriorities[Resource.Type.GoldOre] = 26;
            settings.InventoryPriorities[Resource.Type.GoldBar] = 27;
        }

        // Save files and network messages still have four slots. Slot 1 mirrors the
        // interior so older clients cannot apply a different reserve in the hinterland.
        public byte[] GetKnightOccupationPacket() => settings.KnightOccupation.ToArray();

        public uint GetKnightOccupation(int threatLevel)
        {
            return settings.KnightOccupation[threatLevel];
        }

        public bool ChangeKnightOccupation(int threatLevel, bool adjustMax, int delta)
        {
            byte oldValue = settings.KnightOccupation[threatLevel];
            int max = (oldValue >> 4) & 0xf;
            int min = oldValue & 0xf;

            if (adjustMax)
            {
                max = Misc.Clamp(min, max + delta, 4);
            }
            else
            {
                min = Misc.Clamp(0, min + delta, max);
            }

            SetKnightOccupation(threatLevel, (byte)((max << 4) | min));

            return oldValue != settings.KnightOccupation[threatLevel];
        }

        public void SetLowKnightOccupation()
        {
            SetKnightOccupations(0x00, 0x00, 0x00);
        }

        public void SetMediumKnightOccupation(bool offensive)
        {
            byte value = offensive ? (byte)0x20u : (byte)0x21u;

            SetKnightOccupations(0x00, value, value);
        }

        public void SetHighKnightOccupation(bool offensive)
        {
            byte value = offensive ? (byte)0x40u : (byte)0x42u;

            SetKnightOccupations(0x20, value, value);
        }

        public void SetKnightOccupations(byte interior, byte nearBorder, byte front)
        {
            SetKnightOccupation(Building.Interior, interior);
            SetKnightOccupation(Building.NearBorder, nearBorder);
            SetKnightOccupation(Building.Front, front);
        }

        public void SetKnightOccupation(int threatLevel, byte value)
        {
            if (threatLevel == 1)
                threatLevel = Building.Interior;
            int target = Math.Min(4, value >> 4);
            int reserve = Math.Min(target, value & 15);
            settings.KnightOccupation[threatLevel] = (byte)((target << 4) | reserve);
            if (threatLevel == Building.Interior)
                settings.KnightOccupation[1] = settings.KnightOccupation[Building.Interior];
        }

        public void IncreaseCastleKnightsRequested()
        {
            ++state.CastleKnightsRequested;
        }

        internal void CancelCastleKnightRequest()
        {
            if (state.CastleKnightsRequested > 0) --state.CastleKnightsRequested;
        }

        internal void RepairCastleKnightRequests(int incoming)
        {
            state.CastleKnightsRequested = (byte)Math.Min(incoming, byte.MaxValue);
        }

        public void IncreaseCastleKnights(bool fulfillRequest = true)
        {
            ++state.CastleKnights;
            if (fulfillRequest) CancelCastleKnightRequest();
        }

        public void DecreaseCastleKnights()
        {
            --state.CastleKnights;
        }

        public uint CastleKnights => state.CastleKnights;

        internal const int CastleGuardCapacity = 99;
        public uint CastleKnightsWanted => settings.CastleKnightsWanted;

        public void SetCastleKnightsWanted(uint amount)
        {
            ChangeCastleGuardTarget((byte)Misc.Clamp(Game.RulesV56 && !IsAI ? 0u : 1u, amount, CastleGuardCapacity));
        }

        // Each guard of the castle takes his time. Rule 40: 15 seconds instead of 4.
        const int LongestGuardAssembly = 15 * Global.TICKS_PER_SEC, QuickGuardAssembly = 4 * Global.TICKS_PER_SEC;
        int GuardAssemblyDuration => Game.RulesV40 ? LongestGuardAssembly : QuickGuardAssembly;
        // Under attack nobody dawdles.
        internal void HurryGuardAssembly() => state.GuardAssemblyTicks = Math.Min(state.GuardAssemblyTicks, QuickGuardAssembly);
        internal bool AssemblingCastleGuard => state.GuardAssemblyTicks > 0;
        internal void StartGuardAssembly() => state.GuardAssemblyTicks = GuardAssemblyDuration;

        void ChangeCastleGuardTarget(byte target)
        {
            if (target <= CastleKnights + CastleKnightsRequested)
                state.GuardAssemblyTicks = 0;
            else if (target > CastleKnightsWanted && !AssemblingCastleGuard)
                StartGuardAssembly();
            settings.CastleKnightsWanted = target;
        }

        public bool IncreaseCastleKnightsWanted()
        {
            if (settings.CastleKnightsWanted == CastleGuardCapacity)
                return false;

            ChangeCastleGuardTarget((byte)(settings.CastleKnightsWanted + 1));
            return true;
        }

        public bool DecreaseCastleKnightsWanted()
        {
            if (settings.CastleKnightsWanted == 0)
                return false;

            ChangeCastleGuardTarget((byte)(settings.CastleKnightsWanted - 1));
            return true;
        }

        public uint KnightMorale => state.KnightMorale;

        public uint GoldDeposited => state.GoldDeposited;

        internal uint KnightEquipmentSets()
        {
            uint pairs = 0;
            foreach (var stock in Game.GetPlayerInventories(this))
                pairs += stock.TrainingSets;
            return pairs;
        }

        public int KnightsAvailableForAttack(MapPos position)
        {
            // Reset counters. 
            for (int i = 0; i < 4; ++i)
            {
                MaxAttackingKnightsByDistance[i] = 0;
            }

            int count = 0;
            var map = Game.Map;
            var target = position;

            void Check(int distance)
            {
                if (!map.AcrossTheSea(target, position)) count = AvailableKnightsAtPosition(position, count, distance);
            }

            // Iterate each shell around the position.
            for (int i = 0; i < 32; ++i)
            {
                position = map.MoveRight(position);

                for (int j = 0; j < i + 1; ++j)
                {
                    Check(i >> 3);
                    position = map.MoveDown(position);
                }

                for (int j = 0; j < i + 1; ++j)
                {
                    Check(i >> 3);
                    position = map.MoveLeft(position);
                }
                for (int j = 0; j < i + 1; ++j)
                {
                    Check(i >> 3);
                    position = map.MoveUpLeft(position);
                }

                for (int j = 0; j < i + 1; ++j)
                {
                    Check(i >> 3);
                    position = map.MoveUp(position);
                }

                for (int j = 0; j < i + 1; ++j)
                {
                    Check(i >> 3);
                    position = map.MoveRight(position);
                }

                for (int j = 0; j < i + 1; ++j)
                {
                    Check(i >> 3);
                    position = map.MoveDownRight(position);
                }
            }

            AttackingBuildingCount = count;
            MaxAttackingKnights = 0;

            for (int i = 0; i < 4; ++i)
            {
                MaxAttackingKnights += MaxAttackingKnightsByDistance[i];
            }

            return MaxAttackingKnights;
        }

        internal bool CanAttackBuilding(Building building)
        {
            if (building == null || Game.AreAllies(building.Player, Index) || building.IsBurning || !building.IsDone && !building.IsColonySite ||
                (building.IsMilitary() ? !building.IsActive || building.ThreatLevel != Building.Front : !building.IsOpenHarbour && !building.IsColonySite) ||
                !Game.TakesOrders(this))
                return false;

            return HasAttackBorder(building.Position);
        }

        // The front may be shared with a third player. Only our own land
        // counts. A moving target may be on or immediately beside our land.
        internal bool HasAttackBorder(uint target, bool mobile = false)
        {
            var map = Game.Map;
            for (uint i = mobile ? 0u : 7u; i <= 264; ++i)
            {
                var position = map.PositionAddSpirally(target, i);
                if (map.HasOwner(position) && map.GetOwner(position) == Index && !map.AcrossTheSea(target, position))
                    return true;
            }
            return false;
        }

        public bool PrepareAttack(uint targetPosition, int maxKnights = -1)
        {
            var building = Game.GetBuildingAtPosition(targetPosition);
            if (!CanAttackBuilding(building) || maxKnights == 0 || maxKnights < -1)
                return false;

            if (maxKnights == -1)
                maxKnights = building.BuildingType switch
                {
                    Building.Type.Hut => 3,
                    Building.Type.Tower => 6,
                    Building.Type.Fortress => 12,
                    Building.Type.Castle => 20,
                    Building.Type.Harbour => 6,
                    _ => throw new InvalidOperationException()
                };

            BuildingToAttack = (int)building.Index;
            TotalKnightsAttacking = Math.Min(KnightsAvailableForAttack(building.Position), maxKnights);
            return true;
        }

        internal int AvailableAttackers(Building building, bool keepOne = false)
        {
            var map = Game.Map;
            if (building == null || building.Player != Index || !building.IsDone || building.IsBurning ||
                map.GetOwner(building.Position) != Index ||
                Game.GetSerfAtPosition(map.MoveDownRight(building.Position)) is { } serf && serf.Player != Index)
                return 0;
            var levels = building.BuildingType switch
            {
                Building.Type.Hut => minLevelHut,
                Building.Type.Tower => minLevelTower,
                Building.Type.Fortress => minLevelFortress,
                _ => null
            };
            return levels == null ? 0 : keepOne ? Math.Max(0, (int)building.KnightCount - 1) : Math.Max(0, (int)building.KnightCount -
                levels[settings.KnightOccupation[building.ThreatLevel] & 0xf]);
        }

        // A slot belongs to a specific post. Changing the knight count must not
        // transfer a manual choice to the next portrait in the list.
        internal readonly record struct EscortSlot(uint Id, Bowman Archer, int GroupSize, int Ordinal);

        internal List<EscortSlot> EscortCandidates(out int marching)
        {
            var slots = new List<EscortSlot>();
            marching = 0;
            if (!Game.BowRules) return slots;
            int remaining = TotalKnightsAttacking;
            for (int i = 0; i < AttackingBuildingCount && remaining > 0; i++)
            {
                var post = Game.GetBuilding(attackingBuildings[i]);
                int count = Math.Min(remaining, AvailableAttackers(post));
                remaining -= count;
                marching += count;
                if (count == 0 || post.AllArchers.Count == 0) continue;
                int ordinal = 0;
                foreach (var slot in Enumerable.Range(0, post.AllArchers.Count)
                    .Where(j => j < 4 && post.AllArchers[j].ReadyToFollow)
                    .OrderByDescending(j => post.AllArchers[j].Rank)
                    .ThenByDescending(j => post.AllArchers[j].Ammo))
                    slots.Add(new(post.Index * 4 + (uint)slot + 1, post.AllArchers[slot], count, ordinal++));
            }
            return slots;
        }

        internal IEnumerable<(uint Id, Bowman Archer, bool Selected)> EscortPlan(
            IReadOnlyDictionary<Bowman, bool> choices = null)
        {
            // Round once across the entire attack. Cover separate marching groups
            // first, then prefer the larger groups and better-equipped archers.
            var available = EscortCandidates(out int marching);
            int quota = (marching + 2) / 3;
            // Once edited the roster is explicit. Losing an archer while the panel
            // is open must never silently enlist a replacement.
            var selected = choices is { Count: > 0 }
                ? available.Where(c => choices.GetValueOrDefault(c.Archer))
                    .GroupBy(c => c.Archer.Home).SelectMany(g => g.Take(g.First().GroupSize))
                : available.Where(c => c.Ordinal < c.GroupSize).OrderBy(c => c.Ordinal)
                    .ThenByDescending(c => c.GroupSize).ThenByDescending(c => c.Archer.Rank)
                    .ThenByDescending(c => c.Archer.Ammo).Take(quota);
            var ids = selected.Select(c => c.Id).ToHashSet();
            foreach (var slot in available)
                yield return (slot.Id, slot.Archer, ids.Contains(slot.Id));
        }

        internal IEnumerable<Bowman> AttackSupport()
        {
            if (Game.RulesV56)
            {
                foreach (var slot in EscortPlan())
                    if (slot.Selected) yield return slot.Archer;
                yield break;
            }
            if (!Game.BowRules) yield break;
            int remaining = TotalKnightsAttacking;
            for (int i = 0; i < AttackingBuildingCount && remaining > 0; i++)
            {
                var post = Game.GetBuilding(attackingBuildings[i]);
                int count = Math.Min(remaining, AvailableAttackers(post));
                remaining -= count;
                if (count == 0) continue;
                foreach (var bow in post.Archers.Where(a => a.ReadyToFollow).Take((count + 2) / 3))
                    yield return bow;
            }
        }

        public void StartAttack(uint[] selectedEscorts = null)
        {
            var target = Game.GetBuilding((uint)BuildingToAttack);

            if (TotalKnightsAttacking <= 0 || !CanAttackBuilding(target))
            {
                return;
            }

            var map = Game.Map;
            long order = 0;
            // Null means automatic (including AI). An empty selection means no escort.
            var support = Game.RulesV56 && Game.BowRules ?
                (selectedEscorts == null ? AttackSupport() :
                    EscortCandidates(out _).Where(c => selectedEscorts.Contains(c.Id)).Select(c => c.Archer))
                .ToLookup(bow => bow.Home) : null;

            for (int i = 0; i < AttackingBuildingCount; i++)
            {
                var building = Game.GetBuilding(attackingBuildings[i]);

                int toSend = AvailableAttackers(building);
                var escorts = support?[building].ToArray();
                int sent = 0;
                for (int j = 0; j < toSend; ++j)
                {
                    // Find most appropriate knight to send according to player settings.
                    int best = int.MaxValue;
                    var knightIndex = building.FirstKnight;
                    uint bestIndex = 0;

                    while (knightIndex != 0)
                    {
                        var knight = Game.GetSerf(knightIndex);

                        int preference = AttackPreference(knight.SerfType);
                        if (preference <= best)
                        {
                            bestIndex = knightIndex;
                            best = preference;
                        }

                        knightIndex = knight.NextKnight;
                    }

                    var defendingSerf = building.CallAttackerOut(bestIndex);

                    if (target.IsMilitary()) target.SetUnderAttack();
                    Game.GetPlayer(target.Player).WarnOfAttack(target.Position, Index);

                    // Calculate distance to target. 
                    int distanceColumn = map.DistanceX(defendingSerf.Position, target.Position);
                    int distanceRow = map.DistanceY(defendingSerf.Position, target.Position);

                    // Send this serf off to fight. 
                    // Separate orders may target the same post in the same tick.
                    // The first knight identifies this order across all source posts.
                    if (Game.RulesV56 && order == 0)
                        order = ((long)Game.SimulationTicks << 32) | defendingSerf.Index;
                    defendingSerf.AssaultOrder = order;
                    defendingSerf.SendOffToFight(distanceColumn, distanceRow, target);
                    if (support == null)
                    {
                        if (Game.BowRules) building.EscortAttack(defendingSerf, j);
                    }
                    else if (sent < escorts.Length &&
                        (j >= sent * 3 || TotalKnightsAttacking <= escorts.Length - sent || toSend - j <= escorts.Length - sent))
                        escorts[sent++].Follow(defendingSerf);

                    if (--TotalKnightsAttacking == 0)
                        return;
                }
            }
        }

        /// <summary>
        /// Begin cycling knights by sending knights from military buildings
        /// to inventories. The knights can then be replaced by more experienced
        /// knights.
        /// </summary>
        // Rule 39: every zone exchanges its knights on its own. The remaining ticks
        // run through both phases: first the trainees leave, then stronger ones come.
        const int SwapTicks = 2400, SwapArrivals = 2048;
        readonly int[] swaps = new int[3];
        internal ReadOnlySpan<int> Swaps => swaps;
        internal void RestoreSwap(int zone, int ticks) => swaps[zone] = Math.Clamp(ticks, 0, SwapTicks);

        internal bool SwapKnights(uint zone)
        {
            if (!Game.RulesV39 || zone >= swaps.Length || swaps[zone] > 0) return false;
            swaps[zone] = SwapTicks;
            return true;
        }

        /// <summary>The trainees of this post are going home.</summary>
        internal bool SendsTraineesHome(Building post) =>
            Game.RulesV39 ? SwapsAt(post.Position)[Math.Max(0, post.GarrisonZone)] >= SwapArrivals : ReducedKnightLevel;

        internal bool ExchangingGuards(Building post) =>
            Game.RulesV47 && Game.RulesV39 && post.IsMilitary(includeCastle: false) &&
            SwapsAt(post.Position)[Math.Max(0, post.GarrisonZone)] > 0;

        public void CycleKnights()
		{
            if (Game.RulesV39)
            {
                for (uint zone = 0; zone < swaps.Length; zone++)
                {
                    SwapKnights(zone);
                    foreach (var store in SwapStores()) SwapKnights(zone, store.Position);
                }
                return;
            }
            if (!state.CyclingKnightsInProgress)
            {
                state.CyclingKnightsInProgress = true;
                state.CyclingKnightsReducedLevel = true;
                state.KnightCycleCounter = 2400;
            }
        }

        /// <summary>
        /// Create the initial serfs that occupies the castle.
        /// </summary>
        public void CreateInitialCastleSerfs(Building castle)
        {
            // Spawn castle transporter serf
            var inventory = castle.Inventory;
            var serf = inventory.SpawnSerfGeneric();

            if (serf == null)
            {
                return;
            }

            inventory.SpecializeSerf(serf, Serf.Type.TransporterInventory);
            serf.InitInventoryTransporter(inventory);

            Game.Map.SetSerfIndex(serf.Position, (int)serf.Index);

            // All other civilian jobs are filled on demand, including roads and surveys.
            // Count the original pairs once. An odd spare set stays in the castle.
            uint initialKnights = Game.RulesV44 ? inventory.TrainingSets / 2 : 3u;
            for (uint i = 0; i < initialKnights; ++i)
                if (!inventory.TrainKnightIfPossible()) break;
            state.RecruitmentTicks = RecruitmentInterval;
        }

        public Serf SpawnSerfGeneric()
        {
            var serf = Game.CreateSerf();

            if (serf == null)
                return null;

            serf.Player = Index;

            ++state.SerfCounts[Serf.Type.Generic];

            return serf;
        }

        // One training clock per realm. A second warehouse cannot double recruitment.
        // Humans and medium AI train every 8 simulation seconds. AI spans 10 to 6.
        int RecruitmentInterval => Global.TICKS_PER_SEC * 8 +
            (IsAI ? (20 - Math.Min(40, (int)state.Intelligence)) * Global.TICKS_PER_SEC / 10 : 0);

        internal void SetAIIntelligence(uint intelligence) => state.Intelligence = (byte)Math.Min(40u, intelligence);

        // The 41 settings span -2 to +2 percentage points. Humans stay neutral.
        internal int AISkill => IsAI ? state.Intelligence : -1;
        internal int CombatBias => Game.RulesV27 && IsAI ? Math.Min(40, (int)state.Intelligence) - 20 : 0;

        // Archers use the same recruitment clock as knights. Reserve at most
        // one upcoming turn so simultaneous posts cannot recruit in parallel.
        internal bool CanReserveBowRecruit => HasCastle && state.RecruitmentTicks <= RecruitmentInterval;
        internal void ReserveBowRecruit() => state.RecruitmentTicks += RecruitmentInterval;

        // Rule 39: the player decides how eagerly swords and shields become knights.
        // 0 never, 1 one knight every three minutes, 2 at the normal pace, but the
        // last set stays for a minute. The archers keep the shared clock above.
        internal uint Recruiting { get; set; } = 1;
        internal uint RecruitingPause { get; set; }
        const uint RecruitingLevels = 3;
        bool ChoosesRecruiting => Game.RulesV39 && !IsAI;

        void PauseRecruiting()
        {
            if (!ChoosesRecruiting) return;
            RecruitingPause = Recruiting == 1 ? 180u * Global.TICKS_PER_SEC
                : KnightEquipmentSets() <= 1 ? 60u * Global.TICKS_PER_SEC : 0;
        }

        /// <summary>Orders of the recruiting menu: 0 to 2 choose the pace, 3 trains one knight, 4 all.</summary>
        internal bool RecruitOrder(uint order)
        {
            if (!ChoosesRecruiting) return false;
            if (order < RecruitingLevels)
            {
                Recruiting = order;
                RecruitingPause = 0;
                return true;
            }
            if (order > 4 || !TrainKnight()) return false;
            if (order == 4) while (TrainKnight()) { }
            return true;
        }

        void UpdateRecruitment(int delta)
        {
            if (RecruitingPause > 0) RecruitingPause -= Math.Min(RecruitingPause, (uint)delta);
            state.RecruitmentTicks -= delta;
            if (state.RecruitmentTicks > 0) return;

            bool rests = ChoosesRecruiting && (Recruiting == 0 ||
                RecruitingPause > 0 && (Recruiting == 1 || KnightEquipmentSets() <= 1));
            if (!rests)
            {
                if (TrainKnight())
                {
                    PauseRecruiting();
                    state.RecruitmentTicks += RecruitmentInterval;
                    return;
                }
            }

            // Recheck after a shortage without accumulating missed recruits.
            state.RecruitmentTicks = Global.TICKS_PER_SEC;
        }

        bool TrainKnight()
        {
            // Round-robin among equipped stocks, including after demolition or a reload.
            Inventory first = null, next = null;
            foreach (var stock in Game.Inventories)
            {
                if (stock.Player != Index || stock.TrainingSets == 0) continue;
                if (first == null || stock.Index < first.Index) first = stock;
                if (stock.Index >= state.NextTrainingStock && (next == null || stock.Index < next.Index))
                    next = stock;
            }

            next ??= first;
            if (next == null || !next.TrainKnightIfPossible()) return false;
            state.NextTrainingStock = next.Index + 1;
            return true;
        }

        public bool TickSendKnightDelay()
        {
            --state.SendKnightDelay;

            if (state.SendKnightDelay < 0)
            {
                state.SendKnightDelay = 5;
                return true;
            }

            return false;
        }

        public int GetCyclingSerfType(Serf.Type type, Building post)
        {
            if (Game.RulesV39)
            {
                int left = SwapsAt(post.Position)[Math.Max(0, post.GarrisonZone)];
                // Veteran and elite are both suitable from the first tick.
                // Only relax the minimum for vacancies near the end of the swap.
                if (Game.RulesV47)
                    return ExchangingGuards(post) ? -(Math.Min(3, left >> 8) + 1) : (int)type;
                return left is > 0 and < SwapArrivals ? -(Math.Min(4, left >> 8) + 1) : (int)type;
            }

            if (state.CyclingKnightsSecondPhase)
            {
                return -(Math.Min(4, state.KnightCycleCounter >> 8) + 1);
            }

            return (int)type;
        }

        public void IncreaseSerfCount(Serf.Type type)
        {
            if (type == Serf.Type.None || type == Serf.Type.Dead)
                return;

            ++state.SerfCounts[type];
        }

        public void DecreaseSerfCount(Serf.Type type)
        {
            if (type == Serf.Type.None || type == Serf.Type.Dead)
                return;

            if (state.SerfCounts[type] == 0)
            {
                throw new WimpeltalException(Game, ErrorSystemType.Player, "Failed to decrease serf count");
            }

            --state.SerfCounts[type];
        }

        public DirtyArray<uint> GetSerfCounts()
        {
            return state.SerfCounts;
        }

        internal void RemoveRetiredStats()
        {
            state.SerfCounts[Serf.Type.BoatBuilder] = 0;
            state.CompletedBuildingCount[Building.Type.Boatbuilder] = 0;
            state.IncompleteBuildingCount[Building.Type.Boatbuilder] = 0;
            state.SerfCounts[Serf.Type.Toolmaker] = 0;
            state.CompletedBuildingCount[Building.Type.ToolMaker] = 0;
            state.IncompleteBuildingCount[Building.Type.ToolMaker] = 0;
            for (var item = Resource.Type.Fish; item <= Resource.Type.Shield; item++)
            {
                if (!Resource.Goods.IsRetired(item)) continue;
                state.ResourceCounts[item] = 0;
                for (int i = 0; i < 120; ++i) resourceCountHistory[(int)item, i] = 0;
            }
        }

        public void IncreaseResourceCount(Resource.Type type)
        {
            if (Resource.Goods.IsRetired(type)) return;
            ++state.ResourceCounts[type];
            AIStates.AIMatchStats.Of(Game)?.RecordProduction(Index, type);
            if (Game.HasMissionGoals) Game.RecordMissionGoods(type, Index);
            if (state.IsAI || EmergencyProgramActive)
                return;

            if (type == Resource.Type.Plank)
                state.EmergencyShortageSince = uint.MaxValue;
            else if (type == Resource.Type.Stone)
                state.EmergencyStoneShortageSince = uint.MaxValue;
        }

        public void DecreaseResourceCount(Resource.Type type)
        {
            --state.ResourceCounts[type];
        }

        public uint GetResourceCount(Resource.Type type)
        {
            return state.ResourceCounts[type];
        }

        public void BuildingFounded(Building building)
        {
            building.Player = Index;

            if (building.BuildingType == Building.Type.Castle)
            {
                state.HasCastle = true;
                state.TotalBuildingScore += Building.BuildingGetScoreFromType(Building.Type.Castle);
                state.CastleInventoryIndex = building.Inventory.Index;
                selectedBuildingIndex = building.Index;
                CreateInitialCastleSerfs(building);
                state.LastTick = Game.Tick;
            }
            else
            {
                ++state.IncompleteBuildingCount[building.BuildingType];
            }
        }

        public void BuildingBuilt(Building building)
        {
            var type = building.BuildingType;

            state.TotalBuildingScore += Building.BuildingGetScoreFromType(type);
            ++state.CompletedBuildingCount[type];
            --state.IncompleteBuildingCount[type];
        }

        public void BuildingCaptured(Building building)
        {
            var defendingPlayer = Game.GetPlayer(building.Player);

            defendingPlayer.AddNotification(Notification.Type.LoseFight, building.Position, Index);
            AddNotification(Notification.Type.WinFight, building.Position, defendingPlayer.Index);

            if (building.BuildingType == Building.Type.Castle)
            {
                ++state.CastleScore;
            }
            else
            {
                var buildingType = building.BuildingType;

                // Update player scores.
                defendingPlayer.state.TotalBuildingScore -= Building.BuildingGetScoreFromType(buildingType);
                defendingPlayer.state.TotalLandArea -= 7;
                --defendingPlayer.state.CompletedBuildingCount[buildingType];

                state.TotalBuildingScore += Building.BuildingGetScoreFromType(buildingType);
                state.TotalLandArea += 7;
                ++state.CompletedBuildingCount[buildingType];

                // Change owner of building
                Game.EndSiegeAt(building);
                building.ClearArenaReservations();
                building.ResetPatrolOrders();
                building.Player = Index;
                if (Game.RulesV55)
                {
                    RivalStrategy.LostPost(defendingPlayer, building);
                    RivalLetters.Capture(this, defendingPlayer, building.Position);
                }
            }
        }

        public void BuildingDemolished(Building building)
        {
            var buildingType = building.BuildingType;

            // Update player fields.
            if (building.IsDone)
            {
                state.TotalBuildingScore -= Building.BuildingGetScoreFromType(buildingType);

                if (buildingType != Building.Type.Castle)
                {
                    --state.CompletedBuildingCount[buildingType];
                    if (Game.AllMilitaryVictory && building.IsMilitary(false) && Game.StandingCastle(this) == null)
                        Game.PlayerDefeated(Index);
                }
                else
                {
                    --state.CastleScore;
                }
            }
            // Note: Castles under construction are not counted as incomplete buildings (see BuildingFounded).
            else if (buildingType != Building.Type.Castle)
            {
                --state.IncompleteBuildingCount[buildingType];
            }
        }

        public uint GetCompletedBuildingCount(Building.Type type)
        {
            return state.CompletedBuildingCount[type];
        }

        public uint GetIncompleteBuildingCount(Building.Type type)
        {
            return state.IncompleteBuildingCount[type];
        }

        public uint GetTotalBuildingCount(Building.Type type)
        {
            return GetCompletedBuildingCount(type) + GetIncompleteBuildingCount(type);
        }

        public uint IncompleteBuildingCount => state.IncompleteBuildingCount.Aggregate((a, b) => a + b);

        public void MoveTransportItemPriority(bool up, bool toEnd, DirtyArrayWithEnumIndex<Resource.Type, byte> priorities, Resource.Type type)
        {
            if (priorities == settings.FlagPriorities && HasBowPriorities)
            {
                if (!Resource.Goods.IsRoadGood(type)) return;
                var goods = TransportOrder();
                int from = Array.IndexOf(goods, type);
                int to = toEnd ? (up ? 0 : goods.Length - 1) : from + (up ? -1 : 1);
                if (to < 0 || to >= goods.Length || to == from) return;
                // Rotate only active goods. Preserve the effective positions of
                // retired goods, then compress the two extra slots for storage.
                var ranks = Enumerable.Range(0, TransportGoodsLimit).Select(i => GetFlagPriority((Resource.Type)i)).ToArray();
                for (int i = from; i != to;)
                {
                    int next = i + Math.Sign(to - from);
                    ranks[(int)goods[next]] = GetFlagPriority(goods[i]);
                    i = next;
                }
                ranks[(int)type] = GetFlagPriority(goods[to]);
                bowRank = ranks[(int)Resource.Type.Bow];
                arrowRank = ranks[(int)Resource.Type.ArrowBundle];
                for (int i = 0; i < Global.NUM_RESOURCE_TYPES; ++i)
                    priorities[i] = (byte)(ranks[i] - (ranks[i] > bowRank ? 1 : 0) - (ranks[i] > arrowRank ? 1 : 0));
                return;
            }
            if (!Resource.Goods.IsAvailable(type)) return;
            // Only rotate the ranks of usable goods. The reserved save
            // slots may be interleaved with them in any order in old games.
            var order = Enumerable.Range(0, Global.NUM_RESOURCE_TYPES).Select(i => (Resource.Type)i)
                .Where(Resource.Goods.IsAvailable).OrderBy(resource => priorities[resource]).ToArray();
            int index = Array.IndexOf(order, type);
            int step = up ? 1 : -1;
            int target = toEnd ? (up ? order.Length - 1 : 0) : index + step;
            if (target < 0 || target >= order.Length) return;
            for (; index != target; index += step)
            {
                var other = order[index + step];
                (priorities[type], priorities[other]) = (priorities[other], priorities[type]);
            }
        }

        public DirtyArrayWithEnumIndex<Resource.Type, byte> GetFlagPriorities()
        {
            return settings.FlagPriorities;
        }

        public byte GetInventoryPriority(Resource.Type type)
        {
            return settings.InventoryPriorities[type];
        }

        public DirtyArrayWithEnumIndex<Resource.Type, byte> GetInventoryPriorities()
        {
            return settings.InventoryPriorities;
        }

        public uint TotalMilitaryScore => state.TotalMilitaryScore;

        public byte CastleKnightsRequested => state.CastleKnightsRequested;

        // Update player game state as part of the game progression.
        public void Update()
        {
            try
            {
                ushort delta = (ushort)(Game.Tick - state.LastTick);
                state.LastTick = Game.Tick;

                if (state.TotalLandArea > 0xffff0000)
                    state.TotalLandArea = 0;
                if (state.TotalMilitaryScore > 0xffff0000)
                    state.TotalMilitaryScore = 0;
                if (state.TotalBuildingScore > 0xffff0000)
                    state.TotalBuildingScore = 0;

                /* Only the players in the game take turns; tutorial 6's
                   enemy does not (Amiga player flag bit 6). */
                if (!IsInGame)
                    return;

                for (int zone = 0; zone < swaps.Length; zone++)
                    if (swaps[zone] > 0) swaps[zone] = Math.Max(0, swaps[zone] - delta);
                RunIsleSwaps(delta);

                if (CyclingKnights)
                {
                    state.KnightCycleCounter -= delta;

                    if (state.KnightCycleCounter < 1)
                    {
                        state.CyclingKnightsReducedLevel = false;
                        state.CyclingKnightsSecondPhase = false;
                        state.CyclingKnightsInProgress = false;
                    }
                    else if (state.KnightCycleCounter < 2048 && ReducedKnightLevel)
                    {
                        state.CyclingKnightsReducedLevel = false;
                        state.CyclingKnightsSecondPhase = true;
                    }
                }

                if (HasCastle)
                {
                    if (AssemblingCastleGuard)
                        state.GuardAssemblyTicks = Math.Max(0, state.GuardAssemblyTicks - delta);
                    UpdateRecruitment(delta);
                    UpdateEmergencyProgram();
                }
            }
            catch (Exception ex)
            {
                throw new WimpeltalException(Game, ErrorSystemType.Player, ex);
            }
        }

        // Reserve planks for rebuilding the wood chain. Only check the
        // balance for an actual fuel request, including queued deliveries.
        internal bool CanSpareFuel(Resource.Type resource)
        {
            const uint constructionReserve = 12;
            uint planks = Game.GetResourceAmountInInventories(this, Resource.Type.Plank);
            return planks > constructionReserve || (planks == constructionReserve && resource == Resource.Type.Lumber);
        }

        void UpdateEmergencyProgram()
        {
            if (!state.IsAI && state.EmergencyProgramWasDeactivatedOnce)
                return;

            if ((state.IsAI || !EmergencyProgramActive) &&
                EmergencyBuildings.All(type => GetCompletedBuildingCount(type) != 0))
            {
                FinishEmergencyProgram();
                return;
            }

            bool hasSawmill = GetCompletedBuildingCount(Building.Type.Sawmill) != 0;
            uint planksNeeded = 0;
            uint stonesNeeded = 0;
            uint sawmillPlanksNeeded = 0;
            var plankNeeds = new List<(Building.Type Type, uint Planks)>(EmergencyBuildings.Length);

            foreach (var type in EmergencyBuildings)
            {
                if (GetCompletedBuildingCount(type) != 0)
                    continue;

                // Only one producer of each type is needed to restart the supply chain.
                var cost = Game.CanFoundMonument(Index, type) ? Game.Project.Find(type).Recipe : Building.RecipeFor(Game, type);
                uint planks = cost.Planks;
                uint stones = cost.Stones;
                foreach (var building in Game.Buildings.Snapshot())
                {
                    if (building.BuildingType != type || building.Player != Index || building.IsBurning)
                        continue;

                    uint sitePlanks = GetMaterialsToDeliver(building, 0);
                    uint siteStones = GetMaterialsToDeliver(building, 1);
                    if (sitePlanks + siteStones < planks + stones)
                    {
                        planks = sitePlanks;
                        stones = siteStones;
                    }
                }

                planksNeeded += planks;
                stonesNeeded += stones;
                plankNeeds.Add((type, planks));
                if (type == Building.Type.Sawmill)
                    sawmillPlanksNeeded = planks;
            }

            uint planksInStock = Game.GetResourceAmountInInventories(this, Resource.Type.Plank);
            // Count the castle's reserve only for the producers it may supply (E2).
            bool lackOfPlanks = DeliverablePlanks(planksInStock, plankNeeds) < planksNeeded;
            bool lackOfStones = stonesNeeded != 0 &&
                Game.GetResourceAmountInInventories(this, Resource.Type.Stone) < stonesNeeded;
            if (EmergencyProgramActive)
            {
                // A delivery can fund a rebuild, but until a sawmill is back it cannot sustain the supply.
                bool supplied = !lackOfPlanks && !lackOfStones &&
                    (state.IsAI || (hasSawmill && (planksInStock != 0 || HasPlankSupply())));
                state.EmergencyRecoverySince = TrackEmergencyCondition(supplied, state.EmergencyRecoverySince);
                if (supplied && (state.IsAI || EmergencyConditionElapsed(state.EmergencyRecoverySince, EmergencyRecoverySeconds)))
                    FinishEmergencyProgram();
                return;
            }

            bool plankShortage = lackOfPlanks && !HasPlankSupply();
            state.EmergencyShortageSince = TrackEmergencyCondition(plankShortage || (state.IsAI && lackOfStones),
                state.EmergencyShortageSince);
            state.EmergencyStoneShortageSince = TrackEmergencyCondition(!state.IsAI && lackOfStones,
                state.EmergencyStoneShortageSince);

            uint plankShortageSeconds = state.IsAI ? AIEmergencyShortageSeconds : EmergencyShortageSeconds;
            if (!state.IsAI && sawmillPlanksNeeded != 0 && planksInStock == 0)
                plankShortageSeconds = BlockedSawmillShortageSeconds;

            if (!EmergencyConditionElapsed(state.EmergencyShortageSince, plankShortageSeconds) &&
                !EmergencyConditionElapsed(state.EmergencyStoneShortageSince, EmergencyShortageSeconds))
                return;

            state.EmergencyShortageSince = uint.MaxValue;
            state.EmergencyStoneShortageSince = uint.MaxValue;
            EmergencyProgramActive = true;

            foreach (var building in Game.GetPlayerBuildings(this))
            {
                if (building.IsDone || building.IsBurning || EmergencyBuildings.Contains(building.BuildingType))
                    continue;

                var flag = Game.GetFlag(building.FlagIndex);
                if (flag != null)
                    Game.FlagResetTransport(flag);

                building.SetPriorityInStock(0, 0u);
                building.SetPriorityInStock(1, 0u);
            }
        }

        void FinishEmergencyProgram()
        {
            state.EmergencyShortageSince = uint.MaxValue;
            state.EmergencyStoneShortageSince = uint.MaxValue;
            state.EmergencyRecoverySince = uint.MaxValue;
            EmergencyProgramActive = false;
        }

        uint TrackEmergencyCondition(bool condition, uint since) =>
            condition ? (since == uint.MaxValue ? Game.GameTime : since) : uint.MaxValue;

        bool EmergencyConditionElapsed(uint since, uint seconds) =>
            since != uint.MaxValue && unchecked(Game.GameTime - since) >= seconds;

        internal static uint SawmillPlankReserve => Building.ConstructionInfos[(int)Building.Type.Sawmill].Planks;

        internal bool HasOnlyReservePlanks(Inventory inventory) =>
            !state.IsAI && HasCastle && inventory.Index == CastleInventoryIndex &&
            inventory.GetCountOf(Resource.Type.Plank) <= SawmillPlankReserve;

        static readonly Building.Type[] SawmillReserveTargets = [Building.Type.Sawmill];
        static readonly Building.Type[] LumberjackReserveTargets = [Building.Type.Lumberjack, Building.Type.Sawmill];
        static readonly Building.Type[] WoodChainReserveTargets =
            [Building.Type.Forester, Building.Type.Stonecutter, Building.Type.Sawmill];
        // While the emergency runs only its buildings are built (Building.UpdateUnfinished):
        // a forester site would refuse the boards and send them back for good (R2).
        static readonly Building.Type[] WoodChainEmergencyReserveTargets =
            [Building.Type.Stonecutter, Building.Type.Sawmill];

        /// <summary>
        /// Construction sites that may draw the castle's plank reserve, the
        /// preferred one first. The reserve keeps a sawmill buildable. Once a
        /// sawmill stands but no log can reach it, the same boards restart the
        /// chain: the lumberjack first, then a forester or a stonecutter. Then
        /// the reserve can never lock the wood chain (E2).
        /// </summary>
        internal Building.Type[] ReservePlankTargets()
        {
            if (state.IsAI || !HasCastle)
                return [];
            if (GetCompletedBuildingCount(Building.Type.Sawmill) == 0)
                return SawmillReserveTargets;

            // A mill on the road network with logs on hand, on the way or in a store
            // will make boards; its sawyer comes from the castle without a tool.
            bool logsInStock = Game.GetResourceAmountInInventories(this, Resource.Type.Lumber) != 0;
            if (Game.GetPlayerBuildings(this).Any(building => building is
                { BuildingType: Building.Type.Sawmill, IsDone: true, IsBurning: false } &&
                Game.GetFlag(building.FlagIndex)?.LandPaths > 0 &&
                (logsInStock || building.GetResourceCountInStock(0) != 0 || building.GetRequestedInStock(0) != 0)))
                return SawmillReserveTargets;
            return GetCompletedBuildingCount(Building.Type.Lumberjack) == 0 ? LumberjackReserveTargets :
                EmergencyProgramActive ? WoodChainEmergencyReserveTargets : WoodChainReserveTargets;
        }

        /// <summary>
        /// Boards that can reach the given missing producers: all boards outside
        /// the castle's reserve, and reserve boards only for producers the
        /// reserve may supply.
        /// </summary>
        internal uint DeliverablePlanks(uint planksInStock, IEnumerable<(Building.Type Type, uint Planks)> needs)
        {
            if (state.IsAI || !HasCastle || Game.GetInventory(CastleInventoryIndex) is not { } castle)
                return planksInStock;

            uint locked = Math.Min(castle.GetCountOf(Resource.Type.Plank), SawmillPlankReserve);
            if (locked == 0)
                return planksInStock;

            Building.Type[] targets = null;
            uint servable = 0;
            foreach (var (type, planks) in needs)
                if (Array.IndexOf(targets ??= ReservePlankTargets(), type) >= 0)
                    servable += planks;

            return planksInStock - Math.Min(locked, planksInStock) + Math.Min(locked, servable);
        }

        internal void QueueReservedSawmillPlank()
        {
            if (state.IsAI || !HasCastle ||
                Game.GetInventory(CastleInventoryIndex) is not { } inventory ||
                !HasOnlyReservePlanks(inventory) || inventory.GetCountOf(Resource.Type.Plank) == 0 ||
                inventory.IsQueueFull())
                return;

            // Cheap test first: the search below only matters for a site of the wood chain.
            if (GetIncompleteBuildingCount(Building.Type.Lumberjack) == 0 &&
                WoodChainReserveTargets.All(type => GetIncompleteBuildingCount(type) == 0))
                return;

            var targets = ReservePlankTargets();
            if (!targets.Any(type => GetIncompleteBuildingCount(type) != 0) ||
                Game.GetFlag(inventory.Flag) is not { } source)
                return;

            Building site = null;
            int rank = targets.Length * 2;
            FlagSearch.Single(source, (flag, _) =>
            {
                if (!flag.HasBuilding || flag.Building is not { IsDone: false, IsBurning: false, IsLeveling: false } building ||
                    building.Player != Index || GetMaterialsToDeliver(building, 0) == 0)
                    return false;

                int order = 2 * Array.IndexOf(targets, building.BuildingType) +
                    (building.ConstructionPriority ? 0 : 1);
                if (order < 0 || order >= rank)
                    return false;

                // R1: a wood-chain site gets reserve boards only if they cover all it
                // still lacks. Half a site would lock the boards for good (1/2 and an
                // empty castle). Per call: 3 >= 2, then 2 >= 1 for the second board.
                // The sawmill keeps the board-by-board feed of 2.3.76.
                if (building.BuildingType != Building.Type.Sawmill &&
                    inventory.GetCountOf(Resource.Type.Plank) < GetMaterialsToDeliver(building, 0))
                    return false;

                // The search runs from near to far: keep the nearest site of the preferred kind.
                site = building;
                rank = order;
                return order == 0;
            }, land: false, transporter: true, null);

            if (site?.AddRequestedResource(Resource.Type.Plank, false) == true)
                inventory.AddToQueue(Resource.Type.Plank, site.FlagIndex);
        }

        internal Flag FindSawmillReserveFor(Flag source)
        {
            if (state.IsAI || !HasCastle || EmergencyProgramActive ||
                Game.GetInventory(CastleInventoryIndex) is not { } inventory ||
                inventory.GetCountOf(Resource.Type.Plank) >= SawmillPlankReserve ||
                Game.GetFlag(inventory.Flag) is not { } reserve || reserve == source || !reserve.Accepts(Resource.Type.Plank))
                return null;

            uint missing = SawmillPlankReserve - inventory.GetCountOf(Resource.Type.Plank);
            foreach (var flag in Game.GetPlayerFlags(this))
                for (int slot = 0; slot < Global.FLAG_MAX_RES_COUNT; ++slot)
                    if (flag.GetResourceAtSlot(slot) == Resource.Type.Plank &&
                        flag.GetResourceDestinationAtSlot(slot) == reserve.Index && --missing == 0)
                        return null;

            foreach (var serf in Game.Serfs)
                if (serf.Player == Index && serf.GetTransportedResource(out var type, out uint destination) &&
                    type == Resource.Type.Plank && destination == reserve.Index && --missing == 0)
                    return null;

            return FlagSearch.Single(source, (flag, _) => flag == reserve, land: false, transporter: true, null)
                ? reserve : null;
        }

        bool HasPlankSupply()
        {
            foreach (var building in Game.Buildings.Snapshot())
                if (building.Player == Index && HasUsablePlankSupply(building))
                    return true;
            return false;
        }

        bool HasUsablePlankSupply(Building building) =>
            building.BuildingType == Building.Type.Sawmill && building.IsDone &&
            !building.IsBurning && building.HasSerf &&
            (building.GetResourceCountInStock(0) != 0 || building.GetRequestedInStock(0) != 0) &&
            Game.GetFlag(building.FlagIndex)?.LandPaths > 0;

        internal static uint GetMaterialsToDeliver(Building building, int stockNumber)
        {
            uint maximum = building.GetMaximumInStock(stockNumber);
            uint present = building.GetResourceCountInStock(stockNumber) + building.GetRequestedInStock(stockNumber);

            return maximum > present ? maximum - present : 0u;
        }

        // The open interval has yet to be rolled into the history. Reading
        // directly avoids copying 120 values per resource for every guide refresh.
        internal uint RecentProduction(Resource.Type type)
        {
            uint total = GetResourceCount(type);
            for (int i = 0; i < resourceCountHistory.GetLength(1); ++i)
                total += resourceCountHistory[(int)type, i];
            return total;
        }

        public void UpdateStats(int resource, int index)
        {
            resourceCountHistory[resource, index] = state.ResourceCounts[resource];
            state.ResourceCounts[resource] = 0;
        }

        // Stats
        internal uint AssaultWatch(Building castle)
        {
            uint away = castle.ArenaReservedKnights + (uint)Game.CountPatrolKnights(castle, automaticOnly: true);
            return Math.Max(away + 2, AIStrategy.CastleWatch(Game.GetKnightCountInInventories(this),
                AIStrategy.Effort(Game, state.Intelligence), true));
        }

        internal bool UsesCastleStrategy => Game.BalanceRulesV7 && IsAI && state.Intelligence >= 30;

        internal bool UsesArenaStrategy => Game.BalanceRulesV6 && IsAI && state.Intelligence >= 30;

        internal bool NeedsMilitaryBeer => IsAI && Game.StrategicAI && state.Intelligence >= 30 &&
            !EmergencyProgramActive && KnightMorale < AIStrategy.MoraleGoal(AIStrategy.Effort(Game, state.Intelligence));

        // The flag search stops at the first request above 204. While a contract
        // is open, let the best reachable mill or brewery compete across roads.
        internal int? CampaignGrainPriority(Building.Type trade, int priority, uint assigned)
        {
            if (!IsAI || Game.Project == null || EmergencyProgramActive) return null;
            bool beer = Game.RemainingProduction(Index, "Beer") > 0;
            bool bread = Game.RemainingProduction(Index, "Bread") > 0;
            if (!beer && !bread) return null;
            if (priority <= 0) return priority;
            if (trade == Building.Type.Brewery)
            {
                // With an adequate food buffer a fresh sack can finish a beer goal
                // even at full knight morale. Pre-order a second one only for an open
                // contract with plenty of grain or meals: on long roads one sack at a
                // time leaves the brewery idle most of the day.
                if (!CanSpareBrewingGrain() || assigned > 1) return -1;
                if (assigned == 1 && !(beer && (Game.GetResourceAmountInInventories(this, Resource.Type.Wheat) >= 8 ||
                    !bread && StoredMeals >= 20))) return -1;
                return beer ? 255 : Math.Min(96, priority);
            }
            if (trade == Building.Type.Mill && bread)
                return Math.Min(beer ? 204 : 255, priority);
            return Math.Min(bread ? 150 : 204, priority);
        }

        uint StoredMeals => Game.GetResourceAmountInInventories(this, Resource.Type.Bread) +
            Game.GetResourceAmountInInventories(this, Resource.Type.Meat) +
            Game.GetResourceAmountInInventories(this, Resource.Type.Fish);

        internal bool CanSpareBrewingGrain()
        {
            if (EmergencyProgramActive) return false;
            uint grain = Game.GetResourceAmountInInventories(this, Resource.Type.Wheat);
            uint bread = Game.GetResourceAmountInInventories(this, Resource.Type.Bread);
            if (grain >= 4 && bread >= 4) return true;
            bool contract = IsAI && Game.RemainingProduction(Index, "Beer") > 0;
            if ((!contract && !NeedsMilitaryBeer) || GetCompletedBuildingCount(Building.Type.Farm) == 0)
                return false;

            // Wheat may go straight from a farm to a mill, without passing
            // through storage. Keep food first and count alternative meals.
            uint meals = StoredMeals;
            // Strong players also account for meals already in production and
            // can operate on a smaller reserve. Avoid consuming the last grain.
            uint reserve = 6u - (uint)state.Intelligence / 10u;
            // A delayed bakery must not leave a large harvest unused. Even
            // after filling the brewery, keep grain for the next meals.
            if (contract && (meals >= reserve || grain >= reserve + 8)) return true;
            if (meals >= 6 && (grain >= 1 || meals >= 10 || GetCompletedBuildingCount(Building.Type.Farm) >= 2))
                return true;
            // A stocked mill and bakery protect the next meals even if the
            // mines already collected the last bread from storage.
            if (GetCompletedBuildingCount(Building.Type.Baker) == 0 ||
                GetCompletedBuildingCount(Building.Type.Mill) == 0) return false;
            uint flour = Game.GetResourceAmountInInventories(this, Resource.Type.Flour);
            foreach (var building in Game.GetPlayerBuildings(this))
            {
                if (!building.IsDone || building.IsBurning || !building.HasSerf) continue;
                if (building.BuildingType == Building.Type.Mill) grain += building.GetResourceCountInStock(0);
                if (building.BuildingType == Building.Type.Baker) flour += building.GetResourceCountInStock(0);
                if (contract && meals + flour >= reserve && grain > 0) return true;
                if (Game.BalanceRulesV5)
                {
                    // A mine's stocked meals already cover its next shifts.
                    if (building.BuildingType is Building.Type.StoneMine or Building.Type.CoalMine or
                        Building.Type.IronMine or Building.Type.GoldMine)
                        meals += building.GetResourceCountInStock(0);
                    if (meals >= 6 || meals + flour >= 3 && grain >= 1) return true;
                }
                if (grain >= 2 && meals + flour >= 4) return true;
            }
            return false;
        }

        public void UpdateKnightMorale()
        {
            RefreshKnightMorale();
            state.MilitaryMaxGold = 0;
        }

        internal void RefreshKnightMorale()
        {
            uint depot = 0, gold = 0;
            foreach (var building in Game.GetPlayerBuildings(this))
            {
                gold += building.MilitaryGoldCount();
                depot += (uint)building.EffectiveMilitaryGold;
            }
            state.GoldDeposited = gold;

            // Calculate according to gold collected.
            uint totalGold = Game.GoldTotal;

            if (totalGold != 0)
            {
                while (totalGold > 0xffff)
                {
                    totalGold >>= 1;
                    depot >>= 1;
                }

                depot = Math.Min(depot, totalGold);
                state.KnightMorale = 1024u + (Game.MapGoldMoraleFactor * depot) / totalGold;
            }
            else
            {
                state.KnightMorale = 4096u;
            }

            // Adjust based on castle score.
            if (state.CastleScore < 0)
            {
                state.KnightMorale = Math.Max(1, state.KnightMorale - 1023);
            }
            else if (state.CastleScore > 0)
            {
                state.KnightMorale = Math.Min((uint)(state.KnightMorale + 1024 * state.CastleScore), 0xffffu);
            }
        }

        public uint LandArea => state.TotalLandArea;

        public void IncreaseLandArea()
        {
            ++state.TotalLandArea;
        }

        public void DecreaseLandArea()
        {
            --state.TotalLandArea;
        }

        public uint BuildingScore => state.TotalBuildingScore;

        // Calculate condensed score from military score and knight morale.
        /// <summary>
        /// Condensed score from military score and knight morale:
        /// ((military << 6) * (0x800 + (morale >> 1))) >> 16, at least 1 when
        /// there is any military score (as the original game).
        /// </summary>
        public uint MilitaryScore
        {
            get
            {
                ulong military = (uint)(state.TotalMilitaryScore << 6);
                ulong score = (military * (2048u + (state.KnightMorale >> 1))) >> 16;
                if (score == 0 && state.TotalMilitaryScore != 0)
                {
                    score = 1;
                }
                return (uint)score;
            }
        }

        public void IncreaseMilitaryScore(uint val)
        {
            state.TotalMilitaryScore += val;
        }

        public void DecreaseMilitaryScore(uint val)
        {
            state.TotalMilitaryScore = (uint)Misc.Max(0, (int)state.TotalMilitaryScore - val);
        }

        public void IncreaseMilitaryMaxGold(int val)
        {
            state.MilitaryMaxGold = (uint)Misc.Max(0, (int)state.MilitaryMaxGold + val);
        }

        public uint Score => state.TotalBuildingScore + ((state.TotalLandArea + MilitaryScore) >> 4);

        public uint InitialSupplies => state.InitialSupplies;

        public uint[] GetResourceCountHistory(Resource.Type type)
        {
            return resourceCountHistory.SliceRow((int)type).ToArray();
        }

        public void SetPlayerStatHistory(int mode, int index, uint val)
        {
            playerStatHistory[mode, index] = val;
        }

        public uint[] GetPlayerStatHistory(int mode)
        {
            return playerStatHistory.SliceRow(mode).ToArray();
        }

        internal uint PlayerStatAt(int mode, int index) => playerStatHistory[mode, index];

        public ResourceMap GetStatsResources()
        {
            var resources = new ResourceMap((int)Resource.Type.MaxValueWithoutFoodGroup + 1);

            for (int j = 0; j < Global.NUM_RESOURCE_TYPES; ++j)
            {
                // Sum up resources of all inventories.
                resources[(Resource.Type)j] = Game.GetResourceAmountInInventories(this, (Resource.Type)j);
            }

            return resources;
        }

        // Shares of the beer, on the scale of the food settings.
        internal uint BeerTavern { get; set; }
        internal uint BeerMilitary { get; set; }

        // Settings
        public uint GetFoodForBuilding(Building.Type buildingType)
        {
            switch (buildingType)
            {
                case Building.Type.StoneMine:
                    return FoodStonemine;
                case Building.Type.CoalMine:
                    return FoodCoalmine;
                case Building.Type.IronMine:
                    return FoodIronmine;
                case Building.Type.GoldMine:
                    return FoodGoldmine;
                default:
                    return 0u;
            }
        }

        public uint FoodStonemine
        {
            get => settings.FoodStonemine;
            set => settings.FoodStonemine = (word)value;
        }
        public uint GetFoodStonemine() { return FoodStonemine; }

        public uint FoodCoalmine
        {
            get => settings.FoodCoalmine;
            set => settings.FoodCoalmine = (word)value;
        }
        public uint GetFoodCoalmine() { return FoodCoalmine; }

        public uint FoodIronmine
        {
            get => settings.FoodIronmine;
            set => settings.FoodIronmine = (word)value;
        }
        public uint GetFoodIronmine() { return FoodIronmine; }

        public uint FoodGoldmine
        {
            get => settings.FoodGoldmine;
            set => settings.FoodGoldmine = (word)value;
        }
        public uint GetFoodGoldmine() { return FoodGoldmine; }

        public uint PlanksConstruction
        {
            get => settings.PlanksConstruction;
            set => settings.PlanksConstruction = (word)value;
        }
        public uint GetPlanksConstruction() { return PlanksConstruction; }

        public uint PlanksBoatbuilder
        {
            get => settings.PlanksBoatbuilder;
            set => settings.PlanksBoatbuilder = (word)value;
        }
        public uint GetPlanksBoatbuilder() { return PlanksBoatbuilder; }

        public uint SteelWeaponsmith
        {
            get => settings.SteelWeaponsmith;
            set => settings.SteelWeaponsmith = (word)value;
        }
        public uint GetSteelWeaponsmith() { return SteelWeaponsmith; }

        public uint CoalSteelsmelter
        {
            get => settings.CoalSteelsmelter;
            set => settings.CoalSteelsmelter = (word)value;
        }
        public uint GetCoalSteelsmelter() { return CoalSteelsmelter; }

        public uint CoalGoldsmelter
        {
            get => settings.CoalGoldsmelter;
            set => settings.CoalGoldsmelter = (word)value;
        }
        public uint GetCoalGoldsmelter() { return CoalGoldsmelter; }

        public uint CoalWeaponsmith
        {
            get => settings.CoalWeaponsmith;
            set => settings.CoalWeaponsmith = (word)value;
        }
        public uint GetCoalWeaponsmith() { return CoalWeaponsmith; }

        public uint WheatPigfarm
        {
            get => settings.WheatPigfarm;
            set => settings.WheatPigfarm = (word)value;
        }
        public uint GetWheatPigfarm() { return WheatPigfarm; }

        public uint WheatMill
        {
            get => settings.WheatMill;
            set => settings.WheatMill = (word)value;
        }

        public uint GetWheatMill() { return WheatMill; }

        static readonly int[] minLevelHut = new int[] { 1, 1, 2, 2, 3 };
        static readonly int[] minLevelTower = new int[] { 1, 2, 3, 4, 6 };

        static readonly int[] minLevelFortress = new int[] { 1, 3, 6, 9, 12 };

        internal static int[] AttackReserveSizes(int level) =>
            [minLevelHut[level], minLevelTower[level], minLevelFortress[level]];

        int AvailableKnightsAtPosition(MapPos position, int buildingCount, int distance)
        {
            var map = Game.Map;

            if (map.GetOwner(position) != Index ||
                map.TypeUp(position) <= Map.Terrain.Water3 ||
                map.TypeDown(position) <= Map.Terrain.Water3 ||
                map.GetObject(position) < Map.Object.SmallBuilding ||
                map.GetObject(position) > Map.Object.Castle)
            {
                return buildingCount;
            }

            var buildingIndex = map.GetObjectIndex(position);

            for (int i = 0; i < buildingCount; ++i)
            {
                if (attackingBuildings[i] == buildingIndex)
                {
                    return buildingCount;
                }
            }

            var building = Game.GetBuilding(buildingIndex);

            if (!building.IsDone || building.IsBurning)
            {
                return buildingCount;
            }

            int[] minLevel;

            switch (building.BuildingType)
            {
                case Building.Type.Hut: minLevel = minLevelHut; break;
                case Building.Type.Tower: minLevel = minLevelTower; break;
                case Building.Type.Fortress: minLevel = minLevelFortress; break;
                default: return buildingCount;
            }

            if (buildingCount >= 64)
                return buildingCount;

            attackingBuildings[buildingCount] = buildingIndex;

            var threatLevel = building.ThreatLevel;
            var knightsPresent = building.KnightCount;
            int toSend = (int)knightsPresent - minLevel[settings.KnightOccupation[threatLevel] & 0xf];

            if (toSend > 0)
                MaxAttackingKnightsByDistance[distance] += toSend;

            return buildingCount + 1;
        }

        public static readonly Color[] DefaultPlayerColors = new Color[Game.PlayerCapacity]
        {
            new Color { Red = 0x00, Green = 0xe3, Blue = 0xe3},
            new Color { Red = 0xcf, Green = 0x63, Blue = 0x63},
            new Color { Red = 0xdf, Green = 0x7f, Blue = 0xef},
            new Color { Red = 0xef, Green = 0xef, Blue = 0x8f},
            new Color { Red = 88, Green = 205, Blue = 87},
            new Color { Red = 255, Green = 147, Blue = 45},
            new Color { Red = 86, Green = 135, Blue = 255},
            new Color { Red = 248, Green = 241, Blue = 235}
        };

        const byte BeerFlagRank = 3, BeerInventoryRank = 9;

        // Insert beer at the normal ranks, preserving custom order and retired slots.
        void AddBeerPriorities()
        {
            for (int i = 0; i < (int)Resource.Type.Beer; ++i)
            {
                if (settings.FlagPriorities[i] >= BeerFlagRank) ++settings.FlagPriorities[i];
                if (settings.InventoryPriorities[i] >= BeerInventoryRank) ++settings.InventoryPriorities[i];
            }
            settings.FlagPriorities[Resource.Type.Beer] = BeerFlagRank;
            ResetBowRanks();
            settings.InventoryPriorities[Resource.Type.Beer] = BeerInventoryRank;
        }

        /// <summary>
        /// Read legacy savegame.
        /// </summary>
        /// <param name="reader"></param>
        public void ReadFrom(SaveReaderBinary reader)
        {
            Recruiting = 2;
            reader.Skip(18); // Nine obsolete tool priorities in Amiga saves.

            for (int j = 0; j < 26; ++j)
            {
                state.ResourceCounts[j] = reader.ReadByte(); // 18
            }

            for (int j = 0; j < 26; ++j)
            {
                settings.FlagPriorities[j] = reader.ReadByte(); // 44
            }

            // Serfs are counted when they are loaded. Only generic serfs
            // are not counted this way, so only their count is used (#139).
            for (int j = 0; j < 27; ++j)
            {
                word serfCount = reader.ReadWord(); // 70

                if (j == (int)Serf.Type.Generic)
                    state.SerfCounts[j] = serfCount;
            }

            for (int j = 0; j < 4; ++j)
            {
                byte occupation = reader.ReadByte(); // 124
                if (j != 1)
                    SetKnightOccupation(j, occupation);
            }

            Index = reader.ReadWord(); // 128
            state.Color = DefaultPlayerColors[Index];
            byte flags = reader.ReadByte(); // 130
            reader.ReadByte(); // 131: obsolete build flags

            state.HasCastle = (flags & 0x01) != 0;
            SendStrongest = (flags & 0x02) != 0;
            state.CyclingKnightsInProgress = (flags & 0x04) != 0;
            HasNotifications = newStoredMail = (flags & 0x08) != 0;
            state.CyclingKnightsReducedLevel = (flags & 0x10) != 0;
            state.CyclingKnightsSecondPhase = (flags & 0x20) != 0;
            state.IsInGame = (flags & 0x40) != 0;
            state.IsAI = (flags & 0x80) != 0;

            for (int j = 0; j < 23; ++j)
            {
                state.CompletedBuildingCount[j] = reader.ReadWord(); // 132
            }
            for (int j = 0; j < 23; ++j)
            {
                state.IncompleteBuildingCount[j] = reader.ReadWord(); // 178
            }

            for (int j = 0; j < 26; ++j)
            {
                settings.InventoryPriorities[j] = reader.ReadByte(); // 224
            }
            AddBeerPriorities();

            for (int j = 0; j < 64; ++j)
            {
                attackingBuildings[j] = reader.ReadWord(); // 250
            }

            reader.ReadWord();  // 378, player.current_sett_5_item = reader.ReadWord();
            reader.ReadWord();  // 380 ???
            reader.ReadWord();  // 382 ???
            reader.ReadWord();  // 384 ???
            reader.ReadWord();  // 386 ???
            selectedBuildingIndex = reader.ReadWord(); // 388

            reader.ReadWord();  // 390 // castleflag
            state.CastleInventoryIndex = reader.ReadWord(); // 392
            reader.ReadWord(); // 396: obsolete pending recruits
            reader.ReadWord();  // 398
            reader.ReadWord();  // 400, player->field_110 = v16;
            reader.ReadWord();  // 402 ???
            reader.ReadWord();  // 404 ???

            state.TotalBuildingScore = reader.ReadDWord(); // 406
            reader.ReadDWord(); // 410: rebuild military score from the actual knights below
            state.TotalMilitaryScore = 0;

            state.LastTick = reader.ReadWord(); // 414

            reader.ReadWord(); // 416: obsolete population timer
            reader.ReadWord(); // 418: obsolete population interval
            reader.ReadWord(); // 420: obsolete recruitment rate
            reader.ReadWord(); // 422: obsolete recruitment counter

            AttackingBuildingCount = reader.ReadWord(); // 424

            for (int j = 0; j < 4; ++j)
            {
                MaxAttackingKnightsByDistance[j] = reader.ReadWord(); // 426
            }

            MaxAttackingKnights = reader.ReadWord(); // 434
            BuildingToAttack = reader.ReadWord(); // 436
            TotalKnightsAttacking = reader.ReadWord(); // 438

            settings.FoodStonemine = reader.ReadWord(); // 448
            settings.FoodCoalmine = reader.ReadWord(); // 450
            settings.FoodIronmine = reader.ReadWord(); // 452
            settings.FoodGoldmine = reader.ReadWord(); // 454

            settings.PlanksConstruction = reader.ReadWord(); // 456
            settings.PlanksBoatbuilder = reader.ReadWord(); // 458
            reader.Skip(4); // Retired workshop inputs at 460 and 462
            settings.SteelWeaponsmith = reader.ReadWord(); // 464

            settings.CoalSteelsmelter = reader.ReadWord(); // 466
            settings.CoalGoldsmelter = reader.ReadWord(); // 468
            settings.CoalWeaponsmith = reader.ReadWord(); // 470

            settings.WheatPigfarm = reader.ReadWord(); // 472
            settings.WheatMill = reader.ReadWord(); // 474

            reader.ReadWord(); // 476, currentett_6tem = reader.ReadWord();

            state.CastleScore = (sbyte)reader.ReadWord(); // 478
        }

        /// <summary>
        /// Read savegames from freeserf project.
        /// </summary>
        public void ReadFrom(SaveReaderText reader)
        {
            var flags = reader.Value("flags").ReadUInt();

            state.HasCastle = (flags & 0x01) != 0;
            if ((flags & 0x100) != 0) AttackPriority = AttackOrder.Middle;
            else SendStrongest = (flags & 0x02) != 0;
            state.CyclingKnightsInProgress = (flags & 0x04) != 0;
            HasNotifications = newStoredMail = (flags & 0x08) != 0;
            state.CyclingKnightsReducedLevel = (flags & 0x10) != 0;
            state.CyclingKnightsSecondPhase = (flags & 0x20) != 0;
            state.IsInGame = (flags & 0x40) != 0;
            state.IsAI = (flags & 0x80) != 0;

            Color.Red = (byte)reader.Value("color")[0].ReadUInt();
            Color.Green = (byte)reader.Value("color")[1].ReadUInt();
            Color.Blue = (byte)reader.Value("color")[2].ReadUInt();
            state.Face = (PlayerFace)reader.Value("face").ReadUInt();

            /* Saves from before the in-game bit: every player with a face
               takes part in the game. */
            if (state.Face != PlayerFace.None)
                state.IsInGame = true;

            var counts = reader.Value("resource_count");
            for (int i = 0; i < Global.NUM_RESOURCE_TYPES && i < counts.Count; ++i)
            {
                state.ResourceCounts[i] = reader.Value("resource_count")[i].ReadUInt();
                settings.FlagPriorities[i] = (byte)reader.Value("flag_prio")[i].ReadInt();
                settings.InventoryPriorities[i] = (byte)reader.Value("inventory_prio")[i].ReadInt();
            }
            if (counts.Count < Global.NUM_RESOURCE_TYPES) AddBeerPriorities();
            ResetBowRanks();
            if (reader.HasValue("bow_flag_prio") && reader.Value("bow_flag_prio").Count == 2)
            {
                int bow = reader.Value("bow_flag_prio")[0].ReadInt();
                int arrows = reader.Value("bow_flag_prio")[1].ReadInt();
                if (bow != arrows && bow > 0 && arrows > 0 && Math.Max(bow, arrows) <= Global.NUM_RESOURCE_TYPES + 2)
                    (bowRank, arrowRank) = (bow, arrows);
            }

            // Serfs are counted when they are loaded. Only generic serfs
            // are not counted this way, so only their count is used (#139).
            state.SerfCounts[Serf.Type.Generic] = reader.Value("serf_count")[(int)Serf.Type.Generic].ReadUInt();

            for (int i = 0; i < 4; ++i)
            {
                if (i != 1)
                    SetKnightOccupation(i, (byte)reader.Value("knight_occupation")[i].ReadUInt());
                MaxAttackingKnightsByDistance[i] = reader.Value("attacking_knights")[i].ReadInt();
            }

            // Legacy saves store only the building types that existed at the time.
            var completed = reader.Value("completed_building_count");
            var incomplete = reader.Value("incomplete_building_count");
            for (int i = 0; i < Global.NUM_BUILDING_TYPES && i < completed.Count && i < incomplete.Count; ++i)
            {
                state.CompletedBuildingCount[i] = completed[i].ReadUInt();
                state.IncompleteBuildingCount[i] = incomplete[i].ReadUInt();
            }

            for (int i = 0; i < 64; ++i)
            {
                attackingBuildings[i] = reader.Value("attacking_buildings")[i].ReadUInt();
            }

            state.InitialSupplies = (byte)reader.Value("initial_supplies").ReadUInt();
            state.TotalBuildingScore = reader.Value("total_building_score").ReadUInt();
            // SerfType registers each loaded knight and its rank. Older saves may
            // already include several copies of the score after repeated loads.
            state.TotalMilitaryScore = 0;
            state.LastTick = (word)reader.Value("last_tick").ReadUInt();
            state.EmergencyProgramActive = reader.HasValue("emergency_active") && reader.Value("emergency_active").ReadBool();
            state.EmergencyProgramWasDeactivatedOnce = reader.HasValue("emergency_deactivated_once") &&
                reader.Value("emergency_deactivated_once").ReadBool();
            // Older saves used one timer for both resources. Start a fresh observation for human players.
            state.EmergencyShortageSince = ReadEmergencyTime(state.IsAI ? "emergency_shortage_since" : "emergency_plank_shortage_since");
            state.EmergencyStoneShortageSince = ReadEmergencyTime("emergency_stone_shortage_since");
            state.EmergencyRecoverySince = ReadEmergencyTime("emergency_recovery_since");
            uint ReadEmergencyTime(string key) => reader.HasValue(key) ? reader.Value(key).ReadUInt() : uint.MaxValue;
            state.NextTrainingStock = reader.HasValue("next_training_stock") ? reader.Value("next_training_stock").ReadUInt() : 0;
            state.GuardAssemblyTicks = reader.HasValue("guard_assembly_ticks")
                ? Math.Clamp(reader.Value("guard_assembly_ticks").ReadInt(), 0, LongestGuardAssembly) : 0;
            state.RecruitmentTicks = reader.HasValue("recruitment_ticks")
                ? Math.Clamp(reader.Value("recruitment_ticks").ReadInt(), 0, 20 * Global.TICKS_PER_SEC)
                : 0;
            if (reader.HasValue("intelligence")) SetAIIntelligence(reader.Value("intelligence").ReadUInt());
            AttackingBuildingCount = reader.Value("attacking_building_count").ReadInt();
            MaxAttackingKnights = reader.Value("total_attacking_knights").ReadInt();
            BuildingToAttack = reader.Value("building_attacked").ReadInt();
            TotalKnightsAttacking = reader.Value("knights_attacking").ReadInt();
            settings.FoodStonemine = (word)reader.Value("food_stonemine").ReadUInt();
            settings.FoodCoalmine = (word)reader.Value("food_coalmine").ReadUInt();
            settings.FoodIronmine = (word)reader.Value("food_ironmine").ReadUInt();
            settings.FoodGoldmine = (word)reader.Value("food_goldmine").ReadUInt();
            if (reader.HasValue("beer_tavern"))
            {
                BeerTavern = Math.Min(65535, reader.Value("beer_tavern").ReadUInt());
                BeerMilitary = Math.Min(65535, reader.Value("beer_military").ReadUInt());
            }
            for (int zone = 0; zone < swaps.Length; zone++)
                RestoreSwap(zone, reader.HasValue("swap_" + zone) ? reader.Value("swap_" + zone).ReadInt() : 0);
            var islands = new int[reader.HasValue("isle_swaps") ? Math.Min(4 * 64, reader.Value("isle_swaps").ReadInt()) : 0];
            for (int i = 0; i < islands.Length; i++) islands[i] = reader.Value("isle_swap")[i].ReadInt();
            RestoreIsleSwaps(islands);
            Recruiting = reader.HasValue("recruiting") ? Math.Min(2, reader.Value("recruiting").ReadUInt()) : 2;
            RecruitingPause = reader.HasValue("recruiting_pause")
                ? Math.Min(180u * Global.TICKS_PER_SEC, reader.Value("recruiting_pause").ReadUInt()) : 0;
            settings.PlanksConstruction = (word)reader.Value("planks_construction").ReadUInt();
            settings.PlanksBoatbuilder = (word)reader.Value("planks_boatbuilder").ReadUInt();
            settings.SteelWeaponsmith = (word)reader.Value("steel_weaponsmith").ReadUInt();
            settings.CoalSteelsmelter = (word)reader.Value("coal_steelsmelter").ReadUInt();
            settings.CoalGoldsmelter = (word)reader.Value("coal_goldsmelter").ReadUInt();
            settings.CoalWeaponsmith = (word)reader.Value("coal_weaponsmith").ReadUInt();
            settings.WheatPigfarm = (word)reader.Value("wheat_pigfarm").ReadUInt();
            settings.WheatMill = (word)reader.Value("wheat_mill").ReadUInt();
            state.CastleScore = (sbyte)reader.Value("castle_score").ReadInt();
            state.CastleKnights = (byte)reader.Value("castle_knights").ReadUInt();
            settings.CastleKnightsWanted = (byte)reader.Value("castle_knights_wanted").ReadUInt();
            try { 
                state.CastleKnightsRequested = (byte)reader.Value("castle_knights_requested").ReadUInt();
            } catch { 
                state.CastleKnightsRequested = 0; //dont break old save games, assume 0
            }

            // Older saves did not keep these.
            if (reader.HasValue("castle_inventory"))
            {
                state.CastleInventoryIndex = reader.Value("castle_inventory").ReadUInt();
            }
            if (Game.RulesV55 && reader.HasValue("persona"))
                Persona.Read(reader.Value("persona"), Game.Map.TileCount, Game.GameTime);
            if (reader.HasValue("bow.reserve"))
            {
                var reserve = reader.Value("bow.reserve");
                bowReserveTarget = reserve[0].ReadInt();
                bowReserveCount = reserve[1].ReadInt();
                bowReserveSeconds = reserve[2].ReadInt();
                returnedBows.Clear();
                for (int i = 0; i < bowReserveCount && reader.HasValue("bow.guard." + i); ++i)
                {
                    var row = reader.Value("bow.guard." + i);
                    returnedBows.Add(new(row[0].ReadUInt(), Math.Clamp(row[1].ReadInt(), 0, 6)));
                }
            }
            if (reader.HasValue("bow.reload") && returnedBows.Exists(k => k.Spent == 6))
                ReserveReload = Math.Clamp(reader.Value("bow.reload").ReadInt(), 0, 30);
            if (reader.HasValue("send_knight_delay"))
            {
                state.SendKnightDelay = reader.Value("send_knight_delay").ReadInt();
                state.KnightMorale = reader.Value("knight_morale").ReadUInt();
                state.GoldDeposited = reader.Value("gold_deposited").ReadUInt();
                state.MilitaryMaxGold = reader.Value("military_max_gold").ReadUInt();
            }
            void ReadAlerts(string name, HashSet<uint> ids)
            {
                if (!reader.HasValue(name)) return;
                var alerts = reader.Value(name);
                if (alerts.Count == 0) ids.Add(alerts.ReadUInt());
                for (int i = 0; i < alerts.Count; ++i) ids.Add(alerts[i].ReadUInt());
            }
            ReadAlerts("siege_alerts", siegeAlerts);
            if (reader.HasValue("siege_letter_after")) nextSiegeLetter = reader.Value("siege_letter_after").ReadUInt();
            if (reader.HasValue("messages"))
            {
                var messagesValue = reader.Value("messages");
                var siegeMail = new HashSet<uint>();
                ReadAlerts("siege_mail", siegeMail);
                var tribockMail = new HashSet<uint>();
                ReadAlerts("tribock_mail", tribockMail);
                for (int i = 0; i + 2 < messagesValue.Count; i += 3)
                {
                    // Old position reminders (ID 5) and their timer list are obsolete.
                    // Beginner hints and IDs without a letter are dropped as well: a
                    // build of 2026-12-15 (morning) stored unread hints (23 to 26).
                    int type = messagesValue[i].ReadInt();
                    if (!Notification.IsStored((Notification.Type)type))
                        continue;
                    var notification = new Notification();
                    notification.NotificationType = (Notification.Type)type;
                    if (notification.NotificationType == Notification.Type.UnderAttack && siegeMail.Contains((uint)i / 3))
                        notification.NotificationType = Notification.Type.UnderSiege;
                    else if (notification.NotificationType == Notification.Type.UnderAttack && tribockMail.Contains((uint)i / 3))
                    {
                        notification.NotificationType = Notification.Type.TribockUnderAttack;
                        string key = "tribock_target_" + i / 3;
                        if (reader.HasValue(key)) notification.AttackedEngine = reader.Value(key).ReadUInt();
                    }
                    notification.Position = messagesValue[i + 1].ReadUInt();
                    notification.Data = messagesValue[i + 2].ReadUInt();
                    notifications.Enqueue(notification);
                }
                HasNotifications = newStoredMail = notifications.Count > 0;
            }
            if (reader.HasValue("mission_reminder") && reader.Value("mission_reminder").ReadInt() == 1)
            {
                notifications.Enqueue(new Notification { NotificationType = Notification.Type.MissionReminder,
                    Position = Global.INVALID_MAPPOS });
                HasNotifications = true;
            }
            if (reader.HasValue("mission_lesson") && reader.Value("mission_lesson").ReadInt() == 1)
            {
                notifications.Enqueue(new Notification { NotificationType = Notification.Type.MissionLesson,
                    Position = Global.INVALID_MAPPOS });
                HasNotifications = true;
            }
            if (reader.HasValue("player_stat_history"))
            {
                var history = reader.Value("player_stat_history");
                for (int mode = 0; mode < 16; ++mode)
                {
                    for (int i = 0; i < 112; ++i)
                    {
                        playerStatHistory[mode, i] = history[mode * 112 + i].ReadUInt();
                    }
                }
            }
            if (reader.HasValue("resource_count_history"))
            {
                var history = reader.Value("resource_count_history");
                for (int res = 0; res < Global.NUM_RESOURCE_TYPES && res * 120 < history.Count; ++res)
                {
                    for (int i = 0; i < 120; ++i)
                    {
                        resourceCountHistory[res, i] = history[res * 120 + i].ReadUInt();
                    }
                }
            }
        }

        /// <summary>
        /// Write savegames for freeserf project.
        /// </summary>
        public void WriteTo(SaveWriterText writer)
        {
            uint flags = 0;

            if (state.HasCastle)
                flags |= 0x01;
            if (AttackPriority == AttackOrder.Middle) flags |= 0x100;
            if (SendStrongest)
                flags |= 0x02;
            if (state.CyclingKnightsInProgress)
                flags  |= 0x04;
            if (newStoredMail)
                flags |= 0x08;
            if (state.CyclingKnightsReducedLevel)
                flags |= 0x10;
            if (state.CyclingKnightsSecondPhase)
                flags |= 0x20;
            if (state.IsInGame)
                flags |= 0x40;
            if (state.IsAI)
                flags |= 0x80;

            writer.Value("flags").Write(flags);
            writer.Value("color").Write((uint)Color.Red);
            writer.Value("color").Write((uint)Color.Green);
            writer.Value("color").Write((uint)Color.Blue);
            writer.Value("face").Write((uint)Face);
            if (HasBowPriorities && (arrowRank != Global.NUM_RESOURCE_TYPES - 2 || bowRank != arrowRank + 1))
            {
                writer.Value("bow_flag_prio").Write(bowRank);
                writer.Value("bow_flag_prio").Write(arrowRank);
            }

            for (int i = 0; i < Global.NUM_RESOURCE_TYPES; ++i)
            {
                writer.Value("resource_count").Write(state.ResourceCounts[i]);
                writer.Value("flag_prio").Write(settings.FlagPriorities[i]);
                writer.Value("inventory_prio").Write(settings.InventoryPriorities[i]);
            }
            for (int i = 0; i < Global.NUM_SERF_TYPES; ++i)
                writer.Value("serf_count").Write(state.SerfCounts[i]);

            for (int i = 0; i < 4; ++i)
            {
                writer.Value("knight_occupation").Write(settings.KnightOccupation[i]);
                writer.Value("attacking_knights").Write(MaxAttackingKnightsByDistance[i]);
            }

            // Keep the historic record length until a bowyer actually exists.
            int savedTypes = Global.NUM_SAVED_BUILDING_TYPES;
            for (int i = (int)Building.Type.Bowyer; i < Global.NUM_BUILDING_TYPES; ++i)
                if (state.CompletedBuildingCount[i] != 0 || state.IncompleteBuildingCount[i] != 0)
                    savedTypes = i == (int)Building.Type.Bowyer ? i + 1 : Global.NUM_BUILDING_TYPES;
            for (int i = 0; i < savedTypes; ++i)
            {
                writer.Value("completed_building_count").Write(state.CompletedBuildingCount[i]);
                writer.Value("incomplete_building_count").Write(state.IncompleteBuildingCount[i]);
            }

            for (int i = 0; i < 64; ++i)
            {
                writer.Value("attacking_buildings").Write(attackingBuildings[i]);
            }

            writer.Value("initial_supplies").Write(state.InitialSupplies);

            writer.Value("total_building_score").Write(state.TotalBuildingScore);
            writer.Value("total_military_score").Write(state.TotalMilitaryScore);

            writer.Value("last_tick").Write(state.LastTick);
            if (state.EmergencyProgramActive)
                writer.Value("emergency_active").Write(true);
            if (state.EmergencyProgramWasDeactivatedOnce)
                writer.Value("emergency_deactivated_once").Write(true);
            WriteEmergencyTime(state.IsAI ? "emergency_shortage_since" : "emergency_plank_shortage_since", state.EmergencyShortageSince);
            WriteEmergencyTime("emergency_stone_shortage_since", state.EmergencyStoneShortageSince);
            WriteEmergencyTime("emergency_recovery_since", state.EmergencyRecoverySince);
            void WriteEmergencyTime(string key, uint since)
            {
                if (since != uint.MaxValue)
                    writer.Value(key).Write(since);
            }

            writer.Value("next_training_stock").Write(state.NextTrainingStock);
            if (AssemblingCastleGuard)
                writer.Value("guard_assembly_ticks").Write(state.GuardAssemblyTicks);
            writer.Value("recruitment_ticks").Write(state.RecruitmentTicks);
            writer.Value("intelligence").Write(state.Intelligence);

            writer.Value("attacking_building_count").Write(AttackingBuildingCount);
            writer.Value("total_attacking_knights").Write(MaxAttackingKnights);
            writer.Value("building_attacked").Write(BuildingToAttack);
            writer.Value("knights_attacking").Write(TotalKnightsAttacking);

            writer.Value("food_stonemine").Write(FoodStonemine);
            writer.Value("food_coalmine").Write(FoodCoalmine);
            writer.Value("food_ironmine").Write(FoodIronmine);
            writer.Value("food_goldmine").Write(FoodGoldmine);
            writer.Value("beer_tavern").Write(BeerTavern);
            writer.Value("beer_military").Write(BeerMilitary);
            for (int zone = 0; zone < swaps.Length; zone++)
                if (swaps[zone] > 0) writer.Value("swap_" + zone).Write(swaps[zone]);
            if (IsleSwapData() is { Length: > 0 } islands)
            {
                writer.Value("isle_swaps").Write(islands.Length);
                foreach (int part in islands) writer.Value("isle_swap").Write(part);
            }
            // A missing value always means full pace in existing saves.
            if (Recruiting != 2) writer.Value("recruiting").Write(Recruiting);
            if (RecruitingPause > 0) writer.Value("recruiting_pause").Write(RecruitingPause);

            writer.Value("planks_construction").Write(PlanksConstruction);
            writer.Value("planks_boatbuilder").Write(PlanksBoatbuilder);

            writer.Value("steel_weaponsmith").Write(SteelWeaponsmith);

            writer.Value("coal_steelsmelter").Write(CoalSteelsmelter);
            writer.Value("coal_goldsmelter").Write(CoalGoldsmelter);
            writer.Value("coal_weaponsmith").Write(CoalWeaponsmith);

            writer.Value("wheat_pigfarm").Write(WheatPigfarm);
            writer.Value("wheat_mill").Write(WheatMill);

            writer.Value("castle_score").Write(state.CastleScore);

            writer.Value("castle_knights").Write(state.CastleKnights);
            writer.Value("castle_knights_wanted").Write(settings.CastleKnightsWanted);
            writer.Value("castle_knights_requested").Write(state.CastleKnightsRequested);

            writer.Value("castle_inventory").Write(state.CastleInventoryIndex);
            if (Game.RulesV55) Persona.Save(writer);
            if (bowReserveTarget != 0 || bowReserveCount != 0 || bowReserveSeconds != 0)
            {
                var reserve = writer.Value("bow.reserve");
                reserve.Write(bowReserveTarget);
                reserve.Write(bowReserveCount);
                reserve.Write(bowReserveSeconds);
                for (int i = 0; i < returnedBows.Count; ++i)
                {
                    var row = writer.Value("bow.guard." + i);
                    row.Write(returnedBows[i].Experience);
                    row.Write(returnedBows[i].Spent);
                }
            }
            if (ReserveReload > 0) writer.Value("bow.reload").Write(ReserveReload);
            writer.Value("send_knight_delay").Write(state.SendKnightDelay);
            writer.Value("knight_morale").Write(state.KnightMorale);
            writer.Value("gold_deposited").Write(state.GoldDeposited);
            writer.Value("military_max_gold").Write(state.MilitaryMaxGold);

            // Keep new letter IDs out of the legacy messages array.
            if (HasNotificationOfType(Notification.Type.MissionReminder))
                writer.Value("mission_reminder").Write(1);
            if (HasNotificationOfType(Notification.Type.MissionLesson))
                writer.Value("mission_lesson").Write(1);
            foreach (var id in siegeAlerts.Order()) writer.Value("siege_alerts").Write(id);
            if (nextSiegeLetter > Game.GameTime) writer.Value("siege_letter_after").Write(nextSiegeLetter);
            // An older reader still sees an attack in the correct place in its inbox.
            int letter = 0;
            foreach (var notification in notifications)
            {
                var type = notification.NotificationType;
                if (type is Notification.Type.UnderSiege or Notification.Type.TribockUnderAttack)
                {
                    writer.Value(type == Notification.Type.UnderSiege ? "siege_mail" : "tribock_mail").Write(letter);
                    if (type == Notification.Type.TribockUnderAttack && notification.AttackedEngine != 0)
                        writer.Value("tribock_target_" + letter).Write(notification.AttackedEngine);
                    type = Notification.Type.UnderAttack;
                }
                if (!Notification.IsStored(type)) continue;
                writer.Value("messages").Write((int)type);
                writer.Value("messages").Write(notification.Position);
                writer.Value("messages").Write(notification.Data);
                ++letter;
            }

            for (int mode = 0; mode < 16; ++mode)
            {
                for (int i = 0; i < 112; ++i)
                {
                    writer.Value("player_stat_history").Write(playerStatHistory[mode, i]);
                }
            }

            for (int res = 0; res < Global.NUM_RESOURCE_TYPES; ++res)
            {
                for (int i = 0; i < 120; ++i)
                {
                    writer.Value("resource_count_history").Write(resourceCountHistory[res, i]);
                }
            }
        }
    }
}
