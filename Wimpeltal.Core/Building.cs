/*
 * Building.cs - Building related functions.
 *
 * Copyright (C) 2013       Jon Lund Steffensen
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
    using MapPos = UInt32;
    using word = UInt16;

    internal sealed class ConstructionInfo
    {
        // P = plank, S = stone. A builder performs eight work strokes per unit.
        // Both the logistics budget and the duration of each phase use this recipe.
        public ConstructionInfo(Map.Object obj, string frame = "", string finish = "")
        {
            MapObject = obj;
            Materials = frame + finish;
            Planks = (uint)Materials.Count(c => c == 'P');
            Stones = (uint)Materials.Count(c => c == 'S');
            if (obj is Map.Object.None or Map.Object.Castle)
            {
                Phase1 = Phase2 = obj == Map.Object.Castle ? 288u : 0u;
                return;
            }
            if (Planks + Stones != Materials.Length || frame.Length == 0 || finish.Length == 0)
                throw new ArgumentException("Invalid construction recipe.");

            Phase1 = Step((uint)frame.Length);
            Phase2 = Step((uint)finish.Length);
        }

        static uint Step(uint units) => (4096 + units - 1) / units;

        public Map.Object MapObject { get; }
        public uint Planks { get; }
        public uint Stones { get; }
        public uint Phase1 { get; }
        public uint Phase2 { get; }
        public string Materials { get; }
    }

    internal partial class Building : GameObject
    {
        public enum Type : byte
        {
            None = 0,
            Fisher,
            Lumberjack,
            Boatbuilder,
            Stonecutter,
            StoneMine,
            CoalMine,
            IronMine,
            GoldMine,
            Forester,
            Stock,
            Hut,
            Farm,
            Butcher,
            PigFarm,
            Mill,
            Baker,
            Sawmill,
            SteelSmelter,
            ToolMaker,
            WeaponSmith,
            Tower,
            Fortress,
            GoldSmelter,
            Castle,
            Residence,
            TrainingArena,
            Brewery,
            Tavern,
            Merchant,
            Bowyer,
            Harbour,
            Shipyard
        }

        public static bool IsAvailable(Type type) => type is Type.Bowyer or Type.Harbour or Type.Shipyard or
            > Type.None and <= Type.Tavern and not (Type.ToolMaker or Type.Boatbuilder);

        // Max number of different types of resources accepted by buildings.
        public const uint MaxStock = 2;

        internal class Stock : State, IComparable
        {
            Resource.Type type;
            byte priority;
            byte available;
            byte requested;
            byte maximum;

            [Data]
            public Resource.Type Type
            {
                get => type;
                set
                {
                    if (type != value)
                    {
                        type = value;
                        MarkPropertyAsDirty(nameof(Type));
                    }
                }
            }
            [Data]
            public byte Priority
            {
                get => priority;
                set
                {
                    if (priority != value)
                    {
                        priority = value;
                        MarkPropertyAsDirty(nameof(Priority));
                    }
                }
            }
            [Data]
            public byte Available
            {
                get => available;
                set
                {
                    if (available != value)
                    {
                        available = value;
                        MarkPropertyAsDirty(nameof(Available));
                    }
                }
            }
            [Data]
            public byte Requested
            {
                get => requested;
                set
                {
                    if (requested != value)
                    {
                        requested = value;
                        MarkPropertyAsDirty(nameof(Requested));
                    }
                }
            }
            [Data]
            public byte Maximum
            {
                get => maximum;
                set
                {
                    if (maximum != value)
                    {
                        maximum = value;
                        MarkPropertyAsDirty(nameof(Maximum));
                    }
                }
            }

            public override int CompareTo(object other)
            {
                if (other is Stock otherStock)
                {
                    if (Type == otherStock.Type)
                    {
                        if (Priority == otherStock.Priority)
                        {
                            if (Available == otherStock.Available)
                            {
                                if (Requested == otherStock.Requested)
                                    return Maximum.CompareTo(otherStock.Maximum);

                                return Requested.CompareTo(otherStock.Requested);
                            }

                            return Available.CompareTo(otherStock.Available);
                        }

                        return Priority.CompareTo(otherStock.Priority);
                    }

                    return Type.CompareTo(otherStock.Type);
                }

                return 1;
            }
        }

        internal static readonly ConstructionInfo[] ConstructionInfos =
        [
            new(Map.Object.None),
            new(Map.Object.SmallBuilding, "P", "P"),             // Fisher
            new(Map.Object.SmallBuilding, "P", "P"),             // Lumberjack
            new(Map.Object.None),                                // Retired boatbuilder
            new(Map.Object.SmallBuilding, "P", "P"),             // Stonecutter
            new(Map.Object.SmallBuilding, "PP", "PPP"),          // StoneMine can restore stone production
            new(Map.Object.SmallBuilding, "PP", "SPP"),          // CoalMine
            new(Map.Object.SmallBuilding, "PP", "SPP"),          // IronMine
            new(Map.Object.SmallBuilding, "PP", "SPS"),          // GoldMine
            new(Map.Object.SmallBuilding, "P", "P"),             // Forester
            new(Map.Object.LargeBuilding, "PPP", "SSSP"),        // Stock
            new(Map.Object.SmallBuilding, "P", "S"),             // Hut
            new(Map.Object.LargeBuilding, "PP", "PSP"),          // Farm
            new(Map.Object.LargeBuilding, "P", "SP"),            // Butcher
            new(Map.Object.LargeBuilding, "PP", "PSP"),          // PigFarm
            new(Map.Object.SmallBuilding, "PP", "SP"),           // Mill
            new(Map.Object.LargeBuilding, "P", "SP"),            // Baker
            new(Map.Object.LargeBuilding, "PP", "SSP"),          // Sawmill
            new(Map.Object.LargeBuilding, "PP", "SPS"),          // SteelSmelter
            new(Map.Object.None),                                // Reserved save slot
            new(Map.Object.LargeBuilding, "P", "SS"),            // WeaponSmith
            new(Map.Object.LargeBuilding, "PP", "SSS"),          // Tower
            new(Map.Object.LargeBuilding, "PPPP", "SSSSSP"),     // Fortress
            new(Map.Object.LargeBuilding, "PP", "SPS"),          // GoldSmelter
            new(Map.Object.Castle),
            new(Map.Object.SmallBuilding, "PS", "P"),            // Residence
            new(Map.Object.LargeBuilding, "PPPPPPPP", "SSSSSS"), // TrainingArena
            new(Map.Object.LargeBuilding, "PP", "SPS"),          // Brewery
            new(Map.Object.LargeBuilding, "PPP", "SPS"),         // Tavern
            new(Map.Object.SmallBuilding, "PS", "PP"),           // Merchant
            new(Map.Object.SmallBuilding, "P", "SP"),            // Bowyer
            new(Map.Object.LargeBuilding, "PPP", "SSSSP"),       // Harbour
            new(Map.Object.LargeBuilding, "PPP", "SSSP"),        // Shipyard
        ];

        [Data]
        private readonly BuildingState state = new BuildingState();

        public Building(Game game, uint index)
            : base(game, index)
        {
            TrackProperty(nameof(state), state);
        }

        /// <summary>
        /// Map position of the building
        /// </summary>
        public MapPos Position
        {
            get => state.Position;
            internal set => state.Position = value;
        }

        /// <summary>
        /// Type of building
        /// </summary>
        public Type BuildingType => state.Type;

        /// <summary>
        /// Building owner
        /// </summary>
        public uint Player
        {
            get => state.Player;
            internal set
            {
                if (Player != value) CaptureArchery();
                state.Player = (byte)value;
            }
        }

        public uint FlagIndex => state.Flag;

        public void LinkFlag(uint flagIndex)
        {
            state.Flag = (word)flagIndex;
        }

        public bool HasKnight()
        {
            return state.FirstKnight != 0;
        }

        const uint DefensivePatrolQuietSeconds = 10;
        const uint DefensivePatrolMaxSeconds = 180;
        internal const int CastlePatrolRadius = 3;
        internal const int TowerPatrolRadius = 2;
        internal const int ManualPatrolRadius = 10;
        const uint ManualPatrolSeconds = 120;
        internal bool SupportsPatrols => BuildingType is Type.Castle or Type.Tower;
        internal bool SupportsManualPatrols => SupportsPatrols || BuildingType == Type.Fortress;

        internal int DefensivePatrolRadius => BuildingType == Type.Castle ? CastlePatrolRadius : TowerPatrolRadius;

        internal bool DefensivePatrolActive => SupportsPatrols && IsDone && !IsBurning &&
            Game.GameTime < state.DefensivePatrolDeadline &&
            Game.GameTime - state.DefensivePatrolLastAssault <= DefensivePatrolQuietSeconds;

        internal void ObserveDefensivePatrolAttack()
        {
            uint now = Game.GameTime;
            if (state.DefensivePatrolDeadline == 0 || now - state.DefensivePatrolLastAssault > DefensivePatrolQuietSeconds)
            {
                state.DefensivePatrolDeadline = now + DefensivePatrolMaxSeconds;
                state.DefensivePatrolSent = 0;
                var owner = Game.GetPlayer(Player);
                if (BuildingType == Type.Castle && owner.UsesCastleStrategy)
                {
                    uint watch = owner.AssaultWatch(this);
                    if (owner.CastleKnightsWanted < watch) owner.SetCastleKnightsWanted(watch);
                }
            }

            state.DefensivePatrolLastAssault = now;
        }

        internal bool HasActiveDefensivePatrol => DefensivePatrolActive && Game.HasMilitaryPatrol(this, manual: false);

        internal bool ManualPatrolActive => IsDone && !IsBurning && Game.GameTime < state.ManualPatrolDeadline;

        internal int AvailablePatrolKnights => BuildingType switch
        {
            Type.Castle => (int)Game.GetPlayer(Player).CastleKnights,
            Type.Harbour => IsColonySite ? SiteGuards : Game.StoredKnights(this).Count(),
            _ => (int)KnightCount
        };

        // Taken like a post, from a ship or over land, see Landing.cs.
        internal bool IsOpenHarbour => BuildingType == Type.Harbour && IsDone && !IsBurning && HasInventory();

        // A player-ordered patrol must leave a guard in its outpost.
        int PatrolReserve => BuildingType == Type.Castle ? 0 : 1;
        internal int ManualPatrolSize => Math.Clamp(AvailablePatrolKnights - PatrolReserve, 0, BuildingType == Type.Tower ? 3 : 6);

        internal void ResetPatrolOrders()
        {
            state.ManualPatrolPending = 0;
            state.ManualPatrolDeadline = 0;
            state.DefensivePatrolDeadline = 0;
            state.DefensivePatrolLastAssault = 0;
            state.DefensivePatrolSent = 0;
        }

        // Players never patrol from the main castle; only its defenders go out. The AI
        // keeps its castle patrols in support of nearby fights (AI.TrySupportNearbyFight) (E6).
        internal bool CanSendPatrol(Player player) => player.Index == Player && IsDone && !IsBurning && Game.TakesOrders(player) &&
            SupportsManualPatrols && (BuildingType != Type.Castle || player.IsAI) && HasKnight() && ManualPatrolSize > 0 &&
            !ManualPatrolActive && !DefensivePatrolActive && !Game.HasMilitaryPatrol(this, manual: true);

        internal bool TrySendPatrol(Player player)
        {
            if (!CanSendPatrol(player))
                return false;

            state.ManualPatrolPending = (byte)ManualPatrolSize;
            state.ManualPatrolDeadline = Game.GameTime + ManualPatrolSeconds;
            return true;
        }

        void DispatchDefensivePatrol()
        {
            int patrolSize = BuildingType == Type.Castle ? 4 : 2;
            if (!DefensivePatrolActive) return;
            if (state.DefensivePatrolSent < patrolSize &&
                TryDispatchPatrolKnight(Direction.DownRight.Turn(state.DefensivePatrolSent), manual: false))
                ++state.DefensivePatrolSent;
        }

        bool TryDispatchPatrolKnight(Direction sector, bool manual)
        {
            var map = Game.Map;
            if (Game.GetPlayer(Player).UsesCastleStrategy &&
                AvailablePatrolKnights <= (BuildingType == Type.Castle ? 2 : 1)) return false;
            if (!HasKnight() || map.HasSerf(Position) || map.HasSerf(map.MoveDownRight(Position)))
                return false;

            var knight = CallDefenderOut(reserveReturn: !manual, patrol: true);
            knight.StartMilitaryPatrol(this, sector, manual);
            return true;
        }

        internal void ReturnPatrolKnight(Serf knight)
        {
            if (BuildingType == Type.Castle)
            {
                knight.AddToDefendingQueue(FirstKnight, true);
                Game.GetPlayer(Player).IncreaseCastleKnights(fulfillRequest: false);
            }
            else
            {
                knight.ReturnToTowerGarrison(FirstKnight);
                RequestedKnightArrived(knight.Index);
                return;
            }
            FirstKnight = knight.Index;
        }

        /* Set up as occupied, then put knights in without the first
           knight's arrival (tutorial 6's enemy). */
        public void SetOccupied()
        {
            state.Active = true;
        }

        public void PlaceKnight(uint serf)
        {
            state.FirstKnight = (word)serf;
            state.Stock[0].Available = (byte)(state.Stock[0].Available + 1);
        }

        public uint FirstKnight
        {
            get => state.FirstKnight;
            set
            {
                state.FirstKnight = (word)value;

                if (state.FirstKnight == 0)
                    throw new WimpeltalException(ErrorSystemType.Building, "First knight was set to 0.");

                // Test whether building is already occupied by knights
                if (!state.Active)
                {
                    state.Active = true;

                    uint militaryType = 0;
                    uint maxGold = uint.MaxValue;

                    switch (BuildingType)
                    {
                        case Type.Hut:
                            militaryType = 0;
                            maxGold = 2;
                            break;
                        case Type.Tower:
                            militaryType = 1;
                            maxGold = 4;
                            break;
                        case Type.Fortress:
                            militaryType = 2;
                            maxGold = 8;
                            break;
                        default:
                            Debug.NotReached();
                            break;
                    }

                    Game.GetPlayer(Player).AddNotification(Notification.Type.KnightOccupied, Position, militaryType);

                    var flag = Game.GetFlagForBuildingAtPosition(Position);
                    flag.ClearFlags();
                    StockInit(1, Resource.Type.GoldBar, maxGold);
                    Game.BuildingCaptured(this);
                }
            }
        }

        public int BurningCounter
        {
            get => state.BurningCounter;
            set => state.BurningCounter = value;
        }

        public bool IsMilitary(bool includeCastle = true)
        {
            return (BuildingType == Type.Hut) ||
                   (BuildingType == Type.Tower) ||
                   (BuildingType == Type.Fortress) ||
                   (BuildingType == Type.Castle && includeCastle);
        }

        // Whether construction of the building is finished.
        public bool IsDone => !state.Constructing;

        public bool IsLeveling => !IsDone && state.Progress == 0;

        public void DoneLeveling()
        {
            state.Progress = 1;
            state.Holder = false;
            state.FirstKnight = 0;
        }

        internal bool IsMonument { get; private set; }
        internal CampaignProject Monument => IsMonument ? Game.Project.Find(BuildingType) : null;
        static readonly ConstructionInfo OldResidence = new(Map.Object.SmallBuilding, "PS", "PP");
        internal static ConstructionInfo RecipeFor(Game game, Type type) =>
            type == Type.Residence && !game.RulesV41 ? OldResidence : ConstructionInfos[(int)type];

        // A partly built residence keeps the work strokes of its original plan.
        // Stock maxima alone cannot distinguish a consumed plank from a cheaper plan.
        bool legacyResidence;
        ConstructionInfo Plan => Monument?.Recipe ?? (legacyResidence ? OldResidence : RecipeFor(Game, BuildingType));

        public Map.Object StartBuilding(Type type, bool monument = false)
        {
            state.Type = type;
            if (type == Type.Farm && Game.RulesV54) WateringsLeft = WateringLimit(Game);
            legacyResidence = false;
            IsMonument = monument;
            var mapObject = Plan.MapObject;
            state.Progress = (word)((mapObject == Map.Object.LargeBuilding) ? 0u : 1u);

            if (type == Type.Castle)
            {
                state.Active = true;
                state.Holder = true;

                state.Stock[0].Available = 0xff;
                state.Stock[0].Requested = 0xff;
                state.Stock[1].Available = 0xff;
                state.Stock[1].Requested = 0xff;
            }
            else
            {
                state.Stock[0].Type = Resource.Type.Plank;
                state.Stock[0].Priority = 0;
                state.Stock[0].Maximum = (byte)Plan.Planks;
                state.Stock[1].Type = Resource.Type.Stone;
                state.Stock[1].Priority = 0;
                state.Stock[1].Maximum = (byte)Plan.Stones;
            }

            return mapObject;
        }

        /// <summary>
        /// Progress of unfinished building:
        /// 0: Need leveling
        /// 1: No leveling needed
        /// >= 0x8000: Frame finished
        /// > 0xffff: Building finished
        /// </summary>
        public uint Progress => state.Progress;

        public bool FrameFinished => Misc.BitTest(Progress, 15);

        public bool BuildProgress()
        {
            var progress = state.Progress + ((!FrameFinished) ? Plan.Phase1 : Plan.Phase2);

            if (progress <= 0xffff)
            {
                state.Progress = (word)progress;

                // Not finished yet
                return false;
            }

            state.Progress = 0;
            state.ConstructionPriority = false;
            state.Constructing = false; // Building finished
            state.FirstKnight = 0;

            if (BuildingType == Type.Castle)
            {
                return true;
            }

            state.Holder = false;

            if (IsMilitary())
            {
                UpdateMilitaryFlagState();
            }

            var flag = Game.GetFlag(FlagIndex);

            StockInit(0, Resource.Type.None, 0);
            StockInit(1, Resource.Type.None, 0);
            if (BuildingType == Type.Tavern) StockInit(0, Resource.Type.Beer, 8);
            flag.ClearFlags();

            // Update player fields.
            var player = Game.GetPlayer(Player);
            player.BuildingBuilt(this);

            return true;
        }

        public void IncreaseMining(int resource)
        {
            state.Active = true;

            if (state.Progress == 0x8000)
            {
                // Handle empty mine.
                var player = Game.GetPlayer(Player);

                if (player.IsAI)
                {
                    if (player.AI != null)
                        Game.RunAI(() => player.AI.HandleEmptyMine(Index));
                }

                player.AddNotification(Notification.Type.MineEmpty, Position, (uint)(BuildingType - Type.StoneMine));
            }

            state.Progress = (word)((state.Progress << 1) & 0xffff);

            if (resource > 0)
            {
                ++state.Progress;
            }
        }

        public void SetUnderAttack()
        {
            state.Progress |= (word)Misc.BitU(0);
        }

        public bool IsUnderAttack => Misc.BitTest(state.Progress, 0);

        /// <summary>
        /// The threat level of the building. Higher values mean that
        /// the building is closer to the enemy.
        /// </summary>
        public uint ThreatLevel
        {
            get => state.ThreatLevel;
            internal set => state.ThreatLevel = (byte)value;
        }

        /// <summary>
        /// Building is currently playing back a sound effect.
        /// </summary>
        public bool IsPlayingSfx => state.PlayingSfx;

        public void StartPlayingSfx()
        {
            state.PlayingSfx = true;
        }

        public void StopPlayingSfx()
        {
            state.PlayingSfx = false;
        }

        // Building is active (specifics depend on building type).
        public bool IsActive => state.Active;

        public void StartActivity()
        {
            state.Active = true;
        }

        public void StopActivity()
        {
            state.Active = false;
        }

        // Building is burning.
        public bool IsBurning => state.Burning;

        // The builder deducts from Maximum at the start of a work cycle,
        // before the first hammer blow changes Progress. Deliveries and
        // levelling alone do not consume material.
        internal bool UnstartedSite => !IsDone && BuildingType != Type.Castle && Progress <= 1 &&
            state.Stock[0].Maximum == Plan.Planks && state.Stock[1].Maximum == Plan.Stones;

        public bool BurnUp(Action<Building> onFire = null) => Dismantle(false, onFire);

        internal bool Dismantle(bool immediate, Action<Building> onFire)
        {
            if (IsBurning)
            {
                return false;
            }

            Game.EndSiegeAt(this);
            ClearArchery();
            state.Burning = !immediate;
            if (!immediate && BuildingType is Type.Fortress or Type.Castle)
                Game.ReportCastleFire(Player);
            if (!immediate) onFire?.Invoke(this);

            // Remove lost gold stock from total count.
            if (!state.Constructing &&
                (BuildingType == Type.Hut ||
                 BuildingType == Type.Tower ||
                 BuildingType == Type.Fortress ||
                 BuildingType == Type.GoldSmelter))
            {
                int goldStock = (int)GetResourceCountInStock(1);

                Game.AddGoldTotal(-goldStock);
            }

            // Update land owner ship if the building is military.
            if (!state.Constructing && state.Active && (IsMilitary() || BuildingType == Type.Harbour))
            {
                Game.UpdateLandOwnership(Position, onFire);
            }

            if (!state.Constructing && (BuildingType == Type.Castle || IsStore(BuildingType)))
            {
                // Cancel resources in the out queue and remove gold from map total.
                if (state.Active)
                {
                    Game.DeleteInventory(state.Inventory);
                    state.Inventory = word.MaxValue;
                }

                // Let some serfs escape while the building is burning.
                uint escapingSerfs = 0;

                foreach (var serf in Game.GetSerfsAtPosition(Position).ToArray())
                {
                    if (serf.BuildingDeleted(Position, escapingSerfs < 12))
                    {
                        ++escapingSerfs;
                    }
                }
            }
            else
            {
                state.Active = false;
            }

            // Remove stock from building.
            RemoveStock();
            Game.CloseSeaPlace(this, immediate);

            StopPlayingSfx();

            uint serfIndex = state.FirstKnight;
            BurningCounter = immediate ? 0 : 2047;
            state.Tick = Game.Tick;

            var player = Game.GetPlayer(Player);
            player.BuildingDemolished(this);

            if (state.Holder)
            {
                state.Holder = false;

                if (!state.Constructing && BuildingType == Type.Castle)
                {
                    BurningCounter = 8191;

                    foreach (var serf in Game.GetSerfsAtPosition(Position).ToArray())
                    {
                        serf.CastleDeleted(Position, true);
                    }

                    Game.PlayerDefeated(Player);
                }

                if (!state.Constructing && IsMilitary())
                {
                    while (serfIndex != 0)
                    {
                        var serf = Game.GetSerf(serfIndex);
                        serfIndex = serf.NextKnight;

                        serf.CastleDeleted(Position, false);
                    }
                }
                else if (immediate)
                {
                    // A digger can be on the slope, or a worker still at the flag.
                    // Recall the assigned worker before the plot can be reused.
                    foreach (var worker in Game.GetPlayerSerfs(player))
                    {
                        if (worker.SerfType is not (Serf.Type.Digger or Serf.Type.Builder) ||
                            worker.SerfState is not (Serf.State.Digging or Serf.State.Building or
                                Serf.State.ReadyToEnter or Serf.State.EnteringBuilding) ||
                            worker.GetBuilding() != this) continue;
                        worker.SetLostState();
                        break;
                    }
                }
                else
                {
                    var serf = Game.GetSerfAtPosition(Position);

                    if (serf == null)
                        serf = Game.GetPlayerSerfs(Game.GetPlayer(Player)).FirstOrDefault(serfToCheck => serfToCheck.Position == Position && serfToCheck.SerfState != Serf.State.Aboard);

                    if (serf != null)
                    {
                        if (serf.SerfType == Serf.Type.TransporterInventory)
                        {
                            serf.SerfType = Serf.Type.Transporter;
                        }

                        serf.BuildingDeleted(Position, true);
                    }
                }
            }

            var map = Game.Map;
            var flagPosition = map.MoveDownRight(Position);

            if (map.GetOwner(flagPosition) != Player && map.Paths(flagPosition) == 0 && map.GetObject(flagPosition) == Map.Object.Flag)
            {
                Game.DemolishFlag(flagPosition, player);
            }

            return true;
        }

        // Building has an associated serf.
        public bool HasSerf => state.Holder;

        // Weaponsmith can craft a shield for free.
        public bool FreeShieldPossible
        {
            get => state.FreeShieldPossible;
            set => state.FreeShieldPossible = value;
        }

        public bool SerfRequested => state.SerfRequested;

        // Building has succesfully requested a serf.
        public void SerfRequestGranted()
        {
            state.SerfRequested = true;
        }

        public void RequestedSerfLost()
        {
            if (BuildingType == Type.Castle)
            {
                Game.GetPlayer(Player).CancelCastleKnightRequest();
            }
            else if (state.SerfRequested)
            {
                state.SerfRequested = false;
            }
            else if (!HasInventory())
            {
                DecreaseRequestedForStock(0);
            }
        }

        // Keep the workplace even while its regular worker is away on a visit.
        // Occupancy alone cannot identify outdoor workers or hidden miners.
        internal Serf AssignedWorker
        {
            get
            {
                if (!HasSerf || state.WorkerIndex == 0 || !IsDone || IsBurning) return null;
                var worker = Game.GetSerf(state.WorkerIndex);
                return worker != null && worker.Player == Player &&
                    worker.SerfType == Requests[(int)BuildingType].SerfType ? worker : null;
            }
        }

        internal void RememberWorker(Serf serf)
        {
            if (IsDone && serf.Player == Player && serf.SerfType == Requests[(int)BuildingType].SerfType)
                state.WorkerIndex = serf.Index;
        }

        public void RequestedSerfReached(Serf serf)
        {
            state.Holder = true;
            RememberWorker(serf);

            if (state.SerfRequested && serf.IsKnight)
            {
                if (state.FirstKnight == 0)
                    state.FirstKnight = (word)serf.Index;
            }

            state.SerfRequested = false;
        }

        // Building has requested a serf but none was available.
        public void ClearSerfRequestFailure()
        {
            state.SerfRequestFailed = false;
        }

        public void KnightRequestGranted()
        {
            if ( !HasInventory() ) 
            {
            	++state.Stock[0].Requested;
            	state.SerfRequested = false;
            }
        }

        // A finished house with a store of its own.
        internal static bool IsStore(Type type) => type is Type.Stock or Type.Harbour;

        // Building has inventory and the inventory pointer is valid.
        public bool HasInventory()
        {
            // Only castles and finished stocks have an inventory. Stocks are marked by the
            // value 0xff. Other buildings use the same counter for requested resources or
            // knights, so it must not be the only check (issue #156).
            return BuildingType == Type.Castle // workaround for save games where the castle inventory marker is corrupt because of a bug
                   || (IsStore(BuildingType) && state.Stock[0].Requested == 0xff);
        }

        // The requested counters must not get below 0. Otherwise they would wrap to 0xff.
        void DecreaseRequested(int stockNumber)
        {
            if (state.Stock[stockNumber].Requested > 0)
                --state.Stock[stockNumber].Requested;
            if (stockNumber == 0 && ReliefOrders > state.Stock[0].Requested)
                ReliefOrders = state.Stock[0].Requested;
        }

        public Inventory Inventory
        {
            get
            {
                if (state.Inventory == word.MaxValue)
                    return null;
                // As long as a harbour is being built the same number is the height of its ground, not a store.
                if (BuildingType == Type.Harbour && Game.RulesV74 && !HasInventory())
                    return null;

                return Game.GetInventory(state.Inventory);
            }
            set
            {
                if (value == null)
                    state.Inventory = word.MaxValue;
                else
                    state.Inventory = (word)value.Index;
            }
        }

        public uint Level
        {
            get => state.Level;
            set => state.Level = (word)value;
        }

        public uint Tick
        {
            get => state.Tick;
            set => state.Tick = (word)value;
        }

        public uint KnightCount => state.Stock[0].Available;

        public uint WaitingPlanks => state.Stock[0].Available; // Planks always in stock #0

        public uint WaitingStone => state.Stock[1].Available; // Stone always in stock #1        

        public bool HasAllConstructionMaterials()
        {
            if (IsDone)
                return true;

            var numPlanks = state.Stock[0].Available + state.Stock[0].Requested;
            var numStones = state.Stock[1].Available + state.Stock[1].Requested;

            return numPlanks == state.Stock[0].Maximum && numStones == state.Stock[1].Maximum;
        }

        public bool HasAllConstructionMaterialsAtLocation()
        {
            if (IsDone)
                return true;

            return state.Stock[0].Available == state.Stock[0].Maximum && state.Stock[1].Available == state.Stock[1].Maximum;
        }

        public uint MilitaryGoldCount()
        {
            uint count = 0;

            if (IsDone && !IsBurning && BuildingType is Type.Hut or Type.Tower or Type.Fortress)
            {
                for (int j = 0; j < MaxStock; ++j)
                {
                    if (state.Stock[j].Type == Resource.Type.GoldBar)
                    {
                        count += state.Stock[j].Available;
                    }
                }
            }

            return count;
        }

        public void CancelTransportedResource(Resource.Type resource)
        {
            if (Resource.Goods.IsBowCargo(resource)) { TrackFreight(resource,-1); return; }
            if (ReceiveBowMaterial(resource, false)) return;
            if (BuildingType == Type.Merchant && IsDone)
            {
                Game.TradeOrderFor(this)?.Receive(resource, false);
                return;
            }
            if (resource == Resource.Type.Fish ||
                resource == Resource.Type.Meat ||
                resource == Resource.Type.Bread)
            {
                resource = Resource.Type.GroupFood;
            }

            // Capture, demolition or completion can replace the destination
            // stock before a carrier loses the road. Only undo a live request
            // for that good. A stale delivery has nothing left to release.
            if (resource == Resource.Type.None)
                return;
            for (int i = 0; i < LogisticsSlots; ++i)
            {
                if (state.Stock[i].Type != resource)
                    continue;
                if (state.Stock[i].Requested > 0)
                    --state.Stock[i].Requested;
                return;
            }
        }

        public Serf CallDefenderOut(bool reserveReturn = true, bool patrol = false)
        {
            // Remove knight from stats of defending building
            if (HasInventory())
            {
                // Castle
                Game.GetPlayer(Player).DecreaseCastleKnights();
            }
            else
            {
                --state.Stock[0].Available;
                if (reserveReturn)
                    ++state.Stock[0].Requested;
            }

            var firstSerf = Game.GetSerf(state.FirstKnight);
            if (Game.GetPlayer(Player).UsesCastleStrategy)
            {
                // Send the strongest actual knight to a duel, keep that
                // defender back when a patrol leaves. Never exchange ranks.
                var chosen = firstSerf;
                for (var knight = firstSerf; knight != null;
                    knight = knight.NextKnight == 0 ? null : Game.GetSerf(knight.NextKnight))
                    if (patrol ? knight.SerfType <= chosen.SerfType : knight.SerfType >= chosen.SerfType)
                        chosen = knight;
                uint head = state.FirstKnight;
                var defender = firstSerf.ExtractKnightFromList(chosen.Index, ref head);
                state.FirstKnight = (word)head;
                return defender;
            }

            // Earlier rules use the last knight in the list.
            var defendingSerf = firstSerf.ExtractLastKnightFromList();

            if (defendingSerf.Index == state.FirstKnight)
            {
                state.FirstKnight = 0;
            }

            return defendingSerf;
        }

        public Serf CallAttackerOut(uint knightIndex)
        {
            if (BuildingType == Type.Castle) Game.GetPlayer(Player).DecreaseCastleKnights();
            else --state.Stock[0].Available;

            // Unlink knight from list.
            var firstSerf = Game.GetSerf(state.FirstKnight);
            uint firstKnight = state.FirstKnight;

            var result = firstSerf.ExtractKnightFromList(knightIndex, ref firstKnight);

            if (firstKnight != state.FirstKnight)
            {
                state.FirstKnight = (word)firstKnight;
            }

            return result;
        }

        public bool AddRequestedResource(Resource.Type resource, bool fixPriority)
        {
            if (NeedsBowMaterial(resource))
            {
                if (resource == Resource.Type.Plank) incomingPlanks++;
                else incomingStones++;
                return true;
            }
            for (int j = 0; j < LogisticsSlots; ++j)
            {
                if (state.Stock[j].Type == resource)
                {
                    if (j >= 2 && !(resource == Resource.Type.Beer ? NeedsBeer : NeedsWoodFuel)) return false;
                    if (resource == Resource.Type.Steel && Game.RulesV43 && BuildingType is Type.WeaponSmith or Type.Bowyer)
                    {
                        ++state.Stock[j].Requested;
                        SetSteelDemand();
                        return true;
                    }
                    if (fixPriority && !(Game.RulesV56 && resource == Resource.Type.Beer && BuildingType == Type.Tavern))
                    {
                        byte priority = state.Stock[j].Priority;

                        if ((priority & 1) == 0)
                            priority = 0;

                        state.Stock[j].Priority = (byte)(priority >> 1);
                    }
                    else
                    {
                        state.Stock[j].Priority = 0;
                    }

                    ++state.Stock[j].Requested;

                    return true;
                }
            }

            return false;
        }

        public bool IsStockActive(int stockNumber)
        {
            return state.Stock[stockNumber].Type > 0;
        }

        // What the worker will need who is still on his way. His shelves open when he arrives.
        internal Resource.Type LaterGood(int stockNumber) => (BuildingType, stockNumber) switch
        {
            (Type.Sawmill or Type.Bowyer, 0) => Resource.Type.Lumber,
            (Type.StoneMine or Type.CoalMine or Type.IronMine or Type.GoldMine, 0) => Resource.Type.GroupFood,
            (Type.SteelSmelter or Type.GoldSmelter or Type.WeaponSmith, 0) => Resource.Type.Coal,
            (Type.SteelSmelter, 1) => Resource.Type.IronOre,
            (Type.GoldSmelter, 1) => Resource.Type.GoldOre,
            (Type.WeaponSmith or Type.ToolMaker or Type.Bowyer, 1) => Resource.Type.Steel,
            (Type.ToolMaker, 0) => Resource.Type.Plank,
            (Type.PigFarm or Type.Mill or Type.Brewery, 0) => Resource.Type.Wheat,
            (Type.Butcher, 0) => Resource.Type.Pig,
            (Type.Baker, 0) => Resource.Type.Flour,
            _ => Resource.Type.None
        };

        internal Resource.Type GoodInStock(int stockNumber) =>
            state.Stock[stockNumber].Maximum > 0 ? state.Stock[stockNumber].Type : Resource.Type.None;

        public uint GetResourceCountInStock(int stockNumber)
        {
            return state.Stock[stockNumber].Available;
        }

        public Resource.Type GetResourceTypeInStock(int stockNumber)
        {
            return state.Stock[stockNumber].Type;
        }

        public void StockInit(uint stockNum, Resource.Type type, uint maximum)
        {
            state.Stock[stockNum].Type = type;
            state.Stock[stockNum].Priority = 0;
            state.Stock[stockNum].Maximum = (byte)maximum;
        }

        public void RemoveStock()
        {
            state.Stock[0].Available = 0;
            state.Stock[0].Requested = 0;
            state.Stock[1].Available = 0;
            state.Stock[1].Requested = 0;
            for (int i = 2; i < LogisticsSlots; ++i)
                state.Stock[i].Available = state.Stock[i].Requested = 0;
        }

        internal bool CanPrioritizeConstruction => !IsBurning && (IsDone
            ? Game.BowRulesV24 && bowSteps is >= 0 and < BowWorkSteps
            : BuildingType != Type.Castle);
        internal bool ConstructionPriority => state.ConstructionPriority && CanPrioritizeConstruction;

        internal bool SetConstructionPriority(bool enabled)
        {
            if (!CanPrioritizeConstruction) return false;
            if (state.ConstructionPriority == enabled) return true;
            state.ConstructionPriority = enabled;
            // Keep reserved destinations and pickups already in progress.
            // Only reconsider queues on a toggle, never on every game tick.
            foreach (var flag in Game.Flags)
                if (flag.Player == Player) flag.RefreshConstructionPickup(FlagIndex);
            return true;
        }

        internal bool MinePaused => state.MinePaused;

        internal bool SetMinePaused(bool paused)
        {
            if (!Game.RulesV33 || !IsDone || IsBurning || BuildingType is < Type.StoneMine or > Type.GoldMine)
                return false;
            state.MinePaused = paused;
            // Keep food already dispatched. Stop both new orders and offers from flags.
            if (paused) state.Stock[0].Priority = 0;
            return true;
        }

        // A dispatch search visits each reachable flag once for an actual bar.
        // Remember each missed turn in the saved stock priority. The winner
        // goes back below 128 as soon as the bar is assigned, even in a batch.
        internal int BidForResource(Resource.Type resource, int minimum = 0)
        {
            int priority = GetMaxPriorityForResource(resource, minimum);
            // As for steel, remember missed offers in the existing stock priority.
            // A successful order resets it, even if the guest drinks immediately.
            if (priority > 0 && CompareOtherInns(resource) && state.Stock[0].Priority < byte.MaxValue)
                ++state.Stock[0].Priority;
            if (resource == Resource.Type.Steel && Game.RulesV43 && priority >= FirstSteelPriority &&
                BuildingType is Type.WeaponSmith or Type.Bowyer)
            {
                if (priority > MaxSteelPriority) priority = FirstSteelPriority; // old saves
                state.Stock[1].Priority = (byte)Math.Min(MaxSteelPriority, priority + 1);
            }
            return priority;
        }

        public int GetMaxPriorityForResource(Resource.Type resource, int minimum = 0)
        {
            if (MinePaused) return -1;
            int maxPriority = -1;

            // If the emergency program is active and this is no essential building
            // we give no priority to this building.
            var player = Game.GetPlayer(Player);

            if (player.EmergencyProgramActive && (resource == Resource.Type.Plank || resource == Resource.Type.Stone) &&
                BuildingType != Type.Lumberjack && BuildingType != Type.Sawmill && BuildingType != Type.Stonecutter)
            {
                return maxPriority; // = -1
            }

            // Below priority construction (255), above optional wood fuel.
            if (NeedsBowMaterial(resource)) return ConstructionPriority ? 255 : minimum <= 128 ? 128 : -1;

            // In a campaign economy, leave road capacity for other trades.
            // Do not order a full bin while several deliveries are still on the road.
            if (Game.Project != null && player.IsAI && IsDone && !IsMilitary() && !HasInventory())
            {
                for (int i = 0; i < LogisticsSlots; ++i)
                {
                    var input = state.Stock[i];
                    if (input.Type == resource && input.Requested >= 2) return -1;
                }
            }

            if (resource == Resource.Type.Wheat && state.Stock[0].Type == resource &&
                player.CampaignGrainPriority(BuildingType, state.Stock[0].Priority,
                    GetResourceCountInStock(0) + GetRequestedInStock(0)) is int campaignPriority)
                return campaignPriority >= minimum ? campaignPriority : -1;
            if (resource == Resource.Type.Wheat && BuildingType == Type.Brewery &&
                player.IsAI && !player.CanSpareBrewingGrain()) return -1;
            // Leave the top dispatch priority to an empty brewery only while
            // other food is secured. Keep mills eligible on disconnected roads.
            if (resource == Resource.Type.Wheat && Game.BalanceRulesV5 && player.NeedsMilitaryBeer &&
                BuildingType == Type.Brewery && GetResourceCountInStock(0) + GetRequestedInStock(0) > 0)
                return -1;
            if (resource == Resource.Type.Beer && MilitaryDepot && !NeedsBeer) return -1;
            if (resource == Resource.Type.Beer && Game.RulesV56 && BuildingType == Type.Tavern)
            {
                // Keep the slider's exact weight against military posts. Recount
                // after each jug, including several from the same flag in one tick.
                var beer = state.Stock[0];
                int total = beer.Available + beer.Requested;
                if (!IsDone || IsBurning || beer.Type != resource || total >= beer.Maximum) return -1;
                int demand = (int)(TavernSupply >> (8 + total));
                return demand >= minimum ? demand : -1;
            }
            if (resource is Resource.Type.Plank or Resource.Type.Lumber && SupportsWoodFuel)
            {
                // Leave scarce building materials to the recovery programme.
                int priority = resource == Resource.Type.Lumber ? 40 : 16;
                return HasSerf && NeedsWoodFuel && priority >= minimum &&
                    (!player.IsAI || player.CanSpareFuel(resource)) &&
                    !player.EmergencyProgramActive ? priority : -1;
            }

            for (int i = 0; i < LogisticsSlots; ++i)
            {
                // Zero means no current request (also immediately after dispatch).
                // Promote only real outstanding demand, before the warehouse cutoff.
                var stock = state.Stock[i];
                if (ConstructionPriority && resource is Resource.Type.Plank or Resource.Type.Stone &&
                    stock.Type == resource && stock.Priority > 0 && stock.Available + stock.Requested < stock.Maximum)
                    return 255;
                if (state.Stock[i].Type == resource &&
                    state.Stock[i].Priority >= minimum &&
                    state.Stock[i].Priority > maxPriority)
                {
                    maxPriority = state.Stock[i].Priority;
                }
            }

            if (maxPriority > 204 && resource == Resource.Type.Wheat && BuildingType != Type.Brewery &&
                Game.BalanceRulesV5 && player.NeedsMilitaryBeer &&
                player.GetCompletedBuildingCount(Type.Brewery) > 0 && player.CanSpareBrewingGrain())
                return minimum > 204 ? -1 : 204;
            return maxPriority;
        }

        public uint GetMaximumInStock(int stockNumber)
        {
            return state.Stock[stockNumber].Maximum;
        }

        public uint GetRequestedInStock(int stockNumber)
        {
            return state.Stock[stockNumber].Requested;
        }

        internal void LimitRequestedInStock(int stockNumber, uint maxRequested)
        {
            if (state.Stock[stockNumber].Requested > maxRequested)
                state.Stock[stockNumber].Requested = (byte)maxRequested;
        }

        public uint GetRequested(Resource.Type resource)
        {
            if (Resource.Goods.IsBowCargo(resource)) return (uint)FreightCount(resource);
            if (Game.AutoBowRulesV20 && resource == Resource.Type.Plank && incomingPlanks > 0) return (uint)incomingPlanks;
            if (Game.AutoBowRulesV20 && resource == Resource.Type.Stone && incomingStones > 0) return (uint)incomingStones;
            if (BuildingType == Type.Merchant && IsDone)
                return Game.TradeOrderFor(this)?.EnRoute(resource) ?? 0;
            // Food is requested as a group (like in CancelTransportedResource). Otherwise
            // a canceled food delivery to a mine wasn't removed from its requested food,
            // so the mine waited for it forever and got no food anymore.
            if (resource == Resource.Type.Fish ||
                resource == Resource.Type.Meat ||
                resource == Resource.Type.Bread)
            {
                resource = Resource.Type.GroupFood;
            }

            int inStock = -1;

            for (int i = 0; i < LogisticsSlots; ++i)
            {
                if (state.Stock[i].Type == resource)
                {
                    inStock = i;
                    break;
                }
            }

            if (inStock == -1)
                return 0u;

            return GetRequestedInStock(inStock);
        }

        public void SetPriorityInStock(int stockNumber, uint priority)
        {
            state.Stock[stockNumber].Priority = (byte)priority;
        }

        public void SetInitialResourcesInStock(int stockNumber, uint count)
        {
            state.Stock[stockNumber].Available = (byte)count;
        }

        /// <summary>
        /// Tries to deliver the resource.
        /// 
        /// Returns false if this is not possible or should not be done.
        /// This may happen if the emergency program was activated during
        /// delivery or an unrequested resource was delivered.
        /// </summary>
        /// <param name="resource"></param>
        /// <returns></returns>
        public bool RequestedResourceDelivered(Resource.Type resource)
        {
            if (Resource.Goods.IsBowCargo(resource)) return UnloadFreight(resource);
            if (!IsBurning && ReceiveBowMaterial(resource, true)) return true;
            if (BuildingType == Type.Merchant && IsDone)
                return !IsBurning && Game.TradeOrderFor(this)?.Receive(resource, true) == true;
            if (state.Burning)
            {
                return false;
            }

            if (resource == Resource.Type.None)
            {
                return false;
            }

            if (HasInventory())
            {
                if (Inventory is not { } inventory)
                    return false;

                inventory.PushResource(resource);
                return true;
            }
            else
            {
                if (resource == Resource.Type.Fish ||
                    resource == Resource.Type.Meat ||
                    resource == Resource.Type.Bread)
                {
                    resource = Resource.Type.GroupFood;
                }

                // Add to building stock
                for (int i = 0; i < LogisticsSlots; ++i)
                {
                    if (state.Stock[i].Type == resource)
                    {
                        if (state.Stock[i].Requested == 0)
                        {
                            if (Game.GetPlayer(Player).EmergencyProgramActive && !IsDone)
                            {
                                // In emergency program we set the requested amount to zero for most buildings.
                                // But sometimes the resource might still be delivered. We stop delivery so the
                                // resource is brought back to castle/stock. No logging needed here as it is
                                // a valid scenario.
                                return false;
                            }
                            else
                            {
                                // We did not request the resource at all
                                Log.Debug.Write(ErrorSystemType.Building, $"Delivered more resources than requested. Index {Index}, Type {BuildingType.ToString()}, Resource {resource.ToString()}");
                                return false;
                            }
                        }
                        else
                        {
                            if (i == 2 && resource == Resource.Type.Beer && state.Stock[i].Available == 0)
                                state.BeerDeadline = Game.GameTime + BeerInterval;
                            ++state.Stock[i].Available;
                            --state.Stock[i].Requested;
                            return true; // Resource delivered successfully
                        }
                    }
                }

                // A resource was delivered that is not meant for this building.
                // This should not happen but for safety reasons we log it and deny delivery.
                Log.Debug.Write(ErrorSystemType.Building, $"Delivered unexpected resource. Index {Index}, Type {BuildingType.ToString()}, Resource {resource.ToString()}, Finished {IsDone.ToString()}");
                return false;
            }
        }

        internal bool TryConsumeConstructionMaterial()
        {
            var recipe = Plan.Materials;
            int remaining = state.Stock[0].Maximum + state.Stock[1].Maximum;
            if (remaining == 0 || recipe.Length == 0)
                return false;

            // The outstanding quantities belong to the site, not the current
            // builder. Old saves may still require a different mix of materials.
            int step = Math.Max(0, recipe.Length - remaining);
            int slot = recipe[step] == 'P' ? 0 : 1;
            if (state.Stock[slot].Maximum == 0)
                slot = 1 - slot;
            if (!UseResourceInStock(slot))
                return false;
            --state.Stock[slot].Maximum;
            return true;
        }

        public bool UseResourceInStock(int stockNum)
        {
            if (state.Stock[stockNum].Available > 0)
            {
                --state.Stock[stockNum].Available;
                return true;
            }

            return false;
        }

        public bool UseResourcesInStocks()
        {
            if (state.Stock[0].Available == 0 && WoodFuel)
                return TryBurnWood();
            if (state.Stock[0].Available > 0 && state.Stock[1].Available > 0)
            {
                --state.Stock[0].Available;
                --state.Stock[1].Available;
                return true;
            }

            return false;
        }

        public void DecreaseRequestedForStock(int stockNumber)
        {
            DecreaseRequested(stockNumber);
        }

        public uint PigsCount()
        {
            return state.Stock[1].Available;
        }

        public void SendPigToButcher()
        {
            --state.Stock[1].Available;
        }

        public void PlaceNewPig()
        {
            ++state.Stock[1].Available;
        }

        // Outstanding relief is part of Requested. On a long road the
        // incoming veteran can arrive after the zone timer has expired.
        internal byte ReliefOrders;

        public void RequestedKnightArrived(uint knight)
        {
            bool handover = false;
            if (ReliefOrders > 0)
            {
                var player = Game.GetPlayer(Player);
                int level = (int)(player.GetKnightOccupation(state.ThreatLevel) >> 4) & 0xf;
                uint target = BuildingType switch
                {
                    Type.Hut => HutOccupantsFromLevel[level],
                    Type.Tower => TowerOccupantsFromLevel[level],
                    Type.Fortress => FortressOccupantsFromLevel[level],
                    _ => uint.MaxValue
                };
                if (KnightCount >= target)
                {
                    handover = true;
                    ReliefOrders--;
                }
            }
            ++state.Stock[0].Available;
            DecreaseRequested(0);
            FirstKnight = knight;
            // Include the arrival in the comparison. If the incumbent has
            // since earned the same rank, the newcomer goes home instead.
            if (handover) SendWeakestHome(Game.GetPlayer(Player), training: true, relief: true);
        }

        public void RequestedKnightAttackingOnWalk()
        {
            DecreaseRequested(0);
        }

        public void RequestedKnightDefeatOnWalk()
        {
            if (!HasInventory())
            {
                DecreaseRequested(0);
            }
        }

        public bool IsEnoughPlaceForKnight
        {
            get
            {
                int maxCapacity = -1;

                switch (BuildingType)
                {
                    case Type.Hut: maxCapacity = 3; break;
                    case Type.Tower: maxCapacity = 6; break;
                    case Type.Fortress: maxCapacity = 12; break;
                    default: Debug.NotReached(); break;
                }

                var totalKnights = state.Stock[0].Requested + state.Stock[0].Available;

                return totalKnights < maxCapacity;
            }
        }

        public bool KnightComeBackFromFight(Serf knight)
        {
            if (IsEnoughPlaceForKnight)
            {
                ++state.Stock[0].Available;
                var serf = Game.GetSerf(state.FirstKnight);
                knight.InsertKnightBefore(serf);
                state.FirstKnight = (word)knight.Index;

                return true;
            }

            return false;
        }

        /// <summary>
        /// A knight enters the building after a fight. The counters are only reset
        /// when the building was captured, as they belonged to the previous owner.
        /// Otherwise knights which are on their way into the building would not be
        /// counted anymore (issue #156).
        /// </summary>
        public void KnightOccupy(bool captured)
        {
            if (captured)
            {
                state.Stock[0].Available = 0;
                state.Stock[0].Requested = 1;
                ReliefOrders = 0;
            }
            else
            {
                ++state.Stock[0].Requested;
            }
        }

        // Keep the original IDs for saves, multiplayer, flag sprites and attack eligibility.
        // The former hinterland (1) is now part of the interior (0).
        internal const byte Interior = 0, NearBorder = 2, Front = 3;
        internal static ReadOnlySpan<byte> GarrisonLevels => [Interior, NearBorder, Front];
        internal int GarrisonZone => GarrisonLevels.IndexOf(state.ThreatLevel);

        static readonly int[] BorderCheckOffsets = new int[]
        {
            31,  32,  33,  34,  35,  36,  37,  38,  39,  40,  41,  42,
            100, 101, 102, 103, 104, 105, 106, 107, 108,
            259, 260, 261, 262, 263, 264,
            241, 242, 243, 244, 245, 246,
            217, 218, 219, 220, 221, 222, 223, 224, 225, 226, 227, 228,
            247, 248, 249, 250, 251, 252,
            -1,

            265, 266, 267, 268, 269, 270, 271, 272, 273, 274, 275, 276,
            -1
        };

        public void UpdateMilitaryFlagState()
        {
            int threatLevel, borderCheckIndex;
            var map = Game.Map;

            for (threatLevel = Front, borderCheckIndex = 0; threatLevel >= NearBorder; --threatLevel)
            {
                int offset;

                while ((offset = BorderCheckOffsets[borderCheckIndex++]) >= 0)
                {
                    var checkPosition = map.PositionAddSpirally(Position, (uint)offset);

                    if (map.HasOwner(checkPosition) && !Game.AreAllies(map.GetOwner(checkPosition), Player) &&
                        !map.AcrossTheSea(Position, checkPosition))
                    {
                        state.ThreatLevel = (byte)threatLevel;
                        return;
                    }
                }
            }
            // A receding border can leave a former frontier post in the interior.
            state.ThreatLevel = Interior;
        }

        public void Update(uint tick)
        {
            if (state.Burning)
            {
                word delta = (word)(tick - state.Tick);
                state.Tick = (word)tick;

                if (BurningCounter >= delta)
                {
                    BurningCounter -= delta;
                }
                else
                {
                    Game.DeleteBuilding(this);
                }
            }
            else
            {
                if (state.ManualPatrolPending != 0)
                {
                    if (!ManualPatrolActive || AvailablePatrolKnights <= PatrolReserve)
                        state.ManualPatrolPending = 0;
                    else if (TryDispatchPatrolKnight(Direction.DownRight.Turn(state.ManualPatrolPending % 6), manual: true))
                        --state.ManualPatrolPending;
                }
                if (SupportsPatrols)
                    DispatchDefensivePatrol();
                if (BuildingType == Type.TrainingArena && IsDone)
                    UpdateTrainingArena();
                Update();
            }
        }

        public void ReadFrom(SaveReaderBinary reader)
        {
            Position = Game.Map.PositionFromSavedValue(reader.ReadDWord()); // 0

            byte v8 = reader.ReadByte(); // 4
            state.Type = (Type)((v8 >> 2) & 0x1f);
            state.Player = (byte)(v8 & 3u);
            state.Constructing = (v8 & 0x80) != 0;

            v8 = reader.ReadByte(); // 5
            state.ThreatLevel = (byte)(v8 & 3u);
            state.SerfRequestFailed = (v8 & 4) != 0;
            state.PlayingSfx = (v8 & 8) != 0;
            state.Active = (v8 & 16) != 0;
            state.Burning = (v8 & 32) != 0;
            state.Holder = (v8 & 64) != 0;
            state.SerfRequested = (v8 & 128) != 0;

            if (BuildingType == Building.Type.WeaponSmith && state.PlayingSfx)
                state.FreeShieldPossible = true;

            state.Flag = reader.ReadWord(); // 6

            for (int i = 0; i < 2; ++i)
            {
                v8 = reader.ReadByte(); // 8, 9
                state.Stock[i].Type = Resource.Type.None;
                state.Stock[i].Available = 0;
                state.Stock[i].Requested = 0;

                if (v8 != 0xff)
                {
                    state.Stock[i].Available = (byte)((v8 >> 4) & 0xfu);
                    state.Stock[i].Requested = (byte)(v8 & 0xfu);
                }
            }

            state.FirstKnight = reader.ReadWord(); // 10
            state.Progress = reader.ReadWord(); // 12

            if (!state.Burning && IsDone &&
                (BuildingType == Type.Stock ||
                BuildingType == Type.Castle))
            {
                int offset = (int)reader.ReadDWord(); // 14
                state.Inventory = (word)Game.CreateInventory(offset / 120).Index;
                state.Stock[0].Requested = 0xff;
                return;
            }
            else
            {
                state.Level = reader.ReadWord(); // 14
            }

            if (!IsDone)
            {
                state.Stock[0].Type = Resource.Type.Plank;
                state.Stock[0].Maximum = reader.ReadByte(); // 16
                state.Stock[1].Type = Resource.Type.Stone;
                state.Stock[1].Maximum = reader.ReadByte(); // 17
            }
            else if (state.Holder)
            {
                switch (BuildingType)
                {
                    case Type.Boatbuilder:
                        state.Stock[0].Type = Resource.Type.Plank;
                        state.Stock[0].Maximum = 8;
                        break;
                    case Type.StoneMine:
                    case Type.CoalMine:
                    case Type.IronMine:
                    case Type.GoldMine:
                        state.Stock[0].Type = Resource.Type.GroupFood;
                        state.Stock[0].Maximum = 8;
                        break;
                    case Type.Hut:
                        state.Stock[1].Type = Resource.Type.GoldBar;
                        state.Stock[1].Maximum = 2;
                        break;
                    case Type.Tower:
                        state.Stock[1].Type = Resource.Type.GoldBar;
                        state.Stock[1].Maximum = 4;
                        break;
                    case Type.Fortress:
                        state.Stock[1].Type = Resource.Type.GoldBar;
                        state.Stock[1].Maximum = 8;
                        break;
                    case Type.Butcher:
                        state.Stock[0].Type = Resource.Type.Pig;
                        state.Stock[0].Maximum = 8;
                        break;
                    case Type.PigFarm:
                        state.Stock[0].Type = Resource.Type.Wheat;
                        state.Stock[0].Maximum = 8;
                        break;
                    case Type.Mill:
                        state.Stock[0].Type = Resource.Type.Wheat;
                        state.Stock[0].Maximum = 8;
                        break;
                    case Type.Baker:
                        state.Stock[0].Type = Resource.Type.Flour;
                        state.Stock[0].Maximum = 8;
                        break;
                    case Type.Sawmill:
                        state.Stock[1].Type = Resource.Type.Lumber;
                        state.Stock[1].Maximum = 8;
                        break;
                    case Type.SteelSmelter:
                        state.Stock[0].Type = Resource.Type.Coal;
                        state.Stock[0].Maximum = 8;
                        state.Stock[1].Type = Resource.Type.IronOre;
                        state.Stock[1].Maximum = 8;
                        break;
                    case Type.ToolMaker:
                        state.Stock[0].Type = Resource.Type.Plank;
                        state.Stock[0].Maximum = 8;
                        state.Stock[1].Type = Resource.Type.Steel;
                        state.Stock[1].Maximum = 8;
                        break;
                    case Type.WeaponSmith:
                        state.Stock[0].Type = Resource.Type.Coal;
                        state.Stock[0].Maximum = 8;
                        state.Stock[1].Type = Resource.Type.Steel;
                        state.Stock[1].Maximum = 8;
                        break;
                    case Type.GoldSmelter:
                        state.Stock[0].Type = Resource.Type.Coal;
                        state.Stock[0].Maximum = 8;
                        state.Stock[1].Type = Resource.Type.GoldOre;
                        state.Stock[1].Maximum = 8;
                        break;
                    default:
                        break;
                }
            }
        }

        internal uint TrainingCarrier
        {
            get => state.TrainingCarrier;
            set => state.TrainingCarrier = value;
        }

        internal uint ResidentCarrier => state.ResidentCarrier;

        internal void SetResidentCarrier(uint index)
        {
            state.ResidentCarrier = index;
            state.Holder = index != 0;
        }

        internal bool CanTrainCarrier => BuildingType == Type.Residence && IsDone && !IsBurning;

        internal Serf AssignedRoadCarrier =>
            TrainingCarrier != 0 && Game.GetSerf(TrainingCarrier) is { } carrier &&
            carrier.Player == Player && carrier.ReservesResidence(Index) ? carrier : null;

        internal bool HasTrainingCarrier => AssignedRoadCarrier != null;

        internal Serf ResidenceOccupant
        {
            get
            {
                if (!CanTrainCarrier)
                    return null;
                if (AssignedRoadCarrier is { } carrier)
                    return carrier;

                var resident = ResidentCarrier == 0 ? null : Game.GetSerf(ResidentCarrier);
                return resident?.BelongsToResidence(this) == true ? resident : null;
            }
        }

        public void ReadFrom(SaveReaderText reader)
        {
            uint x = reader.Value("pos")[0].ReadUInt();
            uint y = reader.Value("pos")[1].ReadUInt();
            state.Position = Game.Map.Position(x, y);
            state.Type = (Type)reader.Value("type").ReadInt();
            state.WorkerIndex = reader.HasValue("assigned_worker") ? reader.Value("assigned_worker").ReadUInt() : 0;
            TrainingCarrier = reader.HasValue("training_carrier")
                ? reader.Value("training_carrier").ReadUInt() : 0;
            state.ResidentCarrier = reader.HasValue("resident_carrier")
                ? reader.Value("resident_carrier").ReadUInt() : 0;
            IsMonument = reader.HasValue("monument") && reader.Value("monument").ReadBool() && Game.Project?.Find(state.Type) != null;
            state.ConstructionPriority = reader.HasValue("construction_priority") &&
                reader.Value("construction_priority").ReadBool();
            ReadArenaState(reader);
            ReliefOrders = reader.HasValue("relief_orders") ? (byte)reader.Value("relief_orders").ReadUInt() : (byte)0;
            ReadBowConstruction(reader);
            ReadArchers(reader);
            ReadTavernState(reader);
            ReadCatches(reader);
            WateringsLeft = state.Type == Type.Farm && reader.HasValue("waterings")
                ? (byte)Math.Min(InitialWaterings, reader.Value("waterings").ReadUInt()) : (byte)0;
            state.DefensivePatrolDeadline = reader.HasValue("defensive_patrol.deadline") ? reader.Value("defensive_patrol.deadline").ReadUInt() : 0;
            state.DefensivePatrolLastAssault = reader.HasValue("defensive_patrol.last_assault") ? reader.Value("defensive_patrol.last_assault").ReadUInt() : 0;
            state.DefensivePatrolSent = reader.HasValue("defensive_patrol.sent") ? (byte)reader.Value("defensive_patrol.sent").ReadUInt() : (byte)0;
            state.ManualPatrolDeadline = reader.HasValue("manual_patrol.deadline") ? reader.Value("manual_patrol.deadline").ReadUInt() : 0;
            state.ManualPatrolPending = reader.HasValue("manual_patrol.pending") ? (byte)reader.Value("manual_patrol.pending").ReadUInt() : (byte)0;

            try
            {
                state.Player = (byte)reader.Value("owner").ReadUInt();
                state.Constructing = reader.Value("constructing").ReadBool();
            }
            catch
            {
                uint n = reader.Value("bld").ReadUInt();
                state.Player = (byte)(n & 3);
                state.Constructing = (n & 0x80) != 0;
            }
            try
            {
                state.ThreatLevel = (byte)reader.Value("military_state").ReadUInt();
                state.SerfRequestFailed = reader.Value("serf_request_failed").ReadBool();
                state.PlayingSfx = reader.Value("playing_sfx").ReadBool();
                state.Active = reader.Value("active").ReadBool();
                state.Burning = reader.Value("burning").ReadBool();
                state.Holder = reader.Value("holder").ReadBool();
                state.SerfRequested = reader.Value("serf_requested").ReadBool();
            }
            catch
            {
                uint n = reader.Value("serf").ReadUInt();
                state.ThreatLevel = (byte)(n & 3);
                state.SerfRequestFailed = (n & 4) != 0;
                state.PlayingSfx = (n & 8) != 0;
                state.Active = (n & 16) != 0;
                state.Burning = (n & 32) != 0;
                state.Holder = (n & 64) != 0;
                state.SerfRequested = (n & 128) != 0;
            }

            // Older saves did not keep it: the fire ends at once.
            if (reader.HasValue("burning_counter"))
            {
                BurningCounter = reader.Value("burning_counter").ReadInt();
            }

            // This is new in freeserf.net
            try
            {
                if (BuildingType == Building.Type.WeaponSmith)
                {
                    if (reader.HasValue("free_shield_possible"))
                        state.FreeShieldPossible = reader.Value("free_shield_possible").ReadBool();
                    else
                    {
                        // In original game the playing sfx bit was
                        // used for switching between swords and shields.
                        state.FreeShieldPossible = state.PlayingSfx;
                    }
                }
                else
                    state.FreeShieldPossible = false;
            }
            catch
            {
                // In original game the playing sfx bit was
                // used for switching between swords and shields.
                state.FreeShieldPossible = state.PlayingSfx;
            }

            state.Flag = (word)reader.Value("flag").ReadUInt();

            state.Stock[0].Type = (Resource.Type)reader.Value("stock[0].type").ReadInt();
            state.Stock[0].Priority = (byte)reader.Value("stock[0].prio").ReadUInt();
            state.Stock[0].Available = (byte)reader.Value("stock[0].available").ReadUInt();
            state.Stock[0].Requested = (byte)reader.Value("stock[0].requested").ReadUInt();
            state.Stock[0].Maximum = (byte)reader.Value("stock[0].maximum").ReadUInt();
            legacyResidence = BuildingType == Type.Residence && !IsDone && !reader.HasValue("residence.planks");

            state.Stock[1].Type = (Resource.Type)reader.Value("stock[1].type").ReadInt();
            state.Stock[1].Priority = (byte)reader.Value("stock[1].prio").ReadUInt();
            state.Stock[1].Available = (byte)reader.Value("stock[1].available").ReadUInt();
            state.Stock[1].Requested = (byte)reader.Value("stock[1].requested").ReadUInt();
            state.Stock[1].Maximum = (byte)reader.Value("stock[1].maximum").ReadUInt();
            ReadWoodFuel(reader);
            if (reader.HasValue("mine.paused")) SetMinePaused(reader.Value("mine.paused").ReadBool());
            ReadMilitaryBeer(reader);

            state.FirstKnight = (word)reader.Value("serf_index").ReadUInt();
            state.Progress = (word)reader.Value("progress").ReadUInt();

            // Load various values that depend on the building type.
            if (!state.Burning && (IsDone || BuildingType == Type.Castle))
            {
                if (IsStore(BuildingType) || BuildingType == Type.Castle)
                {
                    state.Inventory = (word)reader.Value("inventory").ReadInt();
                    Game.CreateInventory(state.Inventory);
                }
            }
            else if (state.Burning)
            {
                state.Tick = (word)reader.Value("tick").ReadUInt();
            }
            else
            {
                state.Level = (word)reader.Value("level").ReadUInt();
            }
        }

        public void WriteTo(SaveWriterText writer)
        {
            writer.Value("pos").Write(Game.Map.PositionColumn(state.Position));
            writer.Value("pos").Write(Game.Map.PositionRow(state.Position));
            writer.Value("type").Write((int)state.Type);
            if (TrainingCarrier != 0)
                writer.Value("training_carrier").Write(TrainingCarrier);
            if (ResidentCarrier != 0)
                writer.Value("resident_carrier").Write(ResidentCarrier);
            if (AssignedWorker != null)
                writer.Value("assigned_worker").Write(state.WorkerIndex);
            if (IsMonument) writer.Value("monument").Write(true);
            if (BuildingType == Type.Residence && !IsDone && Plan != OldResidence)
                writer.Value("residence.planks").Write(Plan.Planks);
            if (ConstructionPriority) writer.Value("construction_priority").Write(true);
            WriteArenaState(writer);
            if (ReliefOrders != 0) writer.Value("relief_orders").Write((uint)ReliefOrders);
            WriteBowConstruction(writer);
            WriteArchers(writer);
            WriteTavernState(writer);
            WriteCatches(writer);
            if (WateringsLeft != 0) writer.Value("waterings").Write((uint)WateringsLeft);
            if (state.DefensivePatrolDeadline != 0)
            {
                writer.Value("defensive_patrol.deadline").Write(state.DefensivePatrolDeadline);
                writer.Value("defensive_patrol.last_assault").Write(state.DefensivePatrolLastAssault);
                writer.Value("defensive_patrol.sent").Write((uint)state.DefensivePatrolSent);
            }
            if (state.ManualPatrolDeadline != 0)
            {
                writer.Value("manual_patrol.deadline").Write(state.ManualPatrolDeadline);
                writer.Value("manual_patrol.pending").Write((uint)state.ManualPatrolPending);
            }
            writer.Value("owner").Write(Player);
            writer.Value("constructing").Write(state.Constructing);

            writer.Value("military_state").Write((uint)state.ThreatLevel);
            writer.Value("playing_sfx").Write(state.PlayingSfx);
            writer.Value("serf_request_failed").Write(state.SerfRequestFailed);
            writer.Value("serf_requested").Write(state.SerfRequested);
            writer.Value("burning").Write(state.Burning);
            writer.Value("burning_counter").Write(BurningCounter);
            writer.Value("active").Write(state.Active);
            writer.Value("holder").Write(state.Holder);

            // This is new in freeserf.net
            writer.Value("free_shield_possible").Write((BuildingType == Building.Type.WeaponSmith) ? state.FreeShieldPossible : false);

            writer.Value("flag").Write(state.Flag);

            writer.Value("stock[0].type").Write((int)state.Stock[0].Type);
            writer.Value("stock[0].prio").Write((uint)state.Stock[0].Priority);
            writer.Value("stock[0].available").Write((uint)state.Stock[0].Available);
            writer.Value("stock[0].requested").Write((uint)state.Stock[0].Requested);
            writer.Value("stock[0].maximum").Write((uint)state.Stock[0].Maximum);

            writer.Value("stock[1].type").Write((int)state.Stock[1].Type);
            writer.Value("stock[1].prio").Write((uint)state.Stock[1].Priority);
            writer.Value("stock[1].available").Write((uint)state.Stock[1].Available);
            writer.Value("stock[1].requested").Write((uint)state.Stock[1].Requested);
            writer.Value("stock[1].maximum").Write((uint)state.Stock[1].Maximum);
            WriteWoodFuel(writer);
            if (MinePaused) writer.Value("mine.paused").Write(true);
            WriteMilitaryBeer(writer);

            writer.Value("serf_index").Write((uint)state.FirstKnight);
            writer.Value("progress").Write((uint)state.Progress);

            if (!IsBurning && (IsDone || BuildingType == Type.Castle))
            {
                if (IsStore(BuildingType) ||
                    BuildingType == Type.Castle)
                {
                    writer.Value("inventory").Write((uint)state.Inventory);
                }
            }
            else if (IsBurning)
            {
                writer.Value("tick").Write((uint)state.Tick);
            }
            else
            {
                writer.Value("level").Write((uint)state.Level);
            }
        }

        // Keep scarce deliveries moving towards a usable production pair.
        // Both weights retain headroom for an initial delivery. Every input
        // already present or on the road halves the request in Update below.
        internal static uint SupplyWeight(bool canProcess) => canProcess ? 0xffffu : 0x6000u;
        static uint ReadySupply() => SupplyWeight(true);

        // Only fishing huts that have actually caught fish need a history.
        // Expire on the game clock, independent of how often the popup is open.
        internal const uint CatchWindow = 5 * 60;
        Queue<uint> catches;

        internal void RecordCatch()
        {
            catches ??= new Queue<uint>();
            while (catches.TryPeek(out uint time) && Game.GameTime - time >= CatchWindow)
                catches.Dequeue();
            catches.Enqueue(Game.GameTime);
        }

        internal int RecentCatches
        {
            get
            {
                if (catches == null) return 0;
                int count = 0;
                foreach (uint time in catches)
                    if (Game.GameTime - time < CatchWindow) ++count;
                return count;
            }
        }

        void WriteCatches(SaveWriterText writer)
        {
            if (BuildingType != Type.Fisher || IsBurning || catches == null) return;
            foreach (uint time in catches)
                if (Game.GameTime - time < CatchWindow) writer.Value("fisher.times").Write(time);
        }

        void ReadCatches(SaveReaderText reader)
        {
            if (BuildingType != Type.Fisher || !reader.HasValue("fisher.times")) return;
            var times = reader.Value("fisher.times");
            catches = new Queue<uint>();
            if (times.Count == 0) catches.Enqueue(times.ReadUInt());
            else for (int i = 0; i < times.Count && i < CatchWindow; ++i) catches.Enqueue(times[i].ReadUInt());
        }

        internal bool CanWorkBowyer => BuildingType == Type.Bowyer && Game.BowRules &&
            AssignedWorker is { SerfState: Serf.State.MakingWeapon } worker && worker.Position == Position;

        internal bool TryConsumeBowInputs(bool arrows) => CanWorkBowyer &&
            (arrows ? UseResourceInStock(0) : UseResourcesInStocks());

        // Enough for two bows and three bundles of arrows.
        internal const int BowWoodReserve = 3, BowSteelReserve = 2;

        // Above a second bar (127), below the threshold that ends a flag search.
        const byte FirstSteelPriority = 128, MaxSteelPriority = 204;
        internal byte SteelPriority => state.Stock[1].Priority;

        void SetSteelDemand()
        {
            var steel = state.Stock[1];
            int total = steel.Available + steel.Requested;
            int limit = BuildingType == Type.Bowyer ? BowSteelReserve : steel.Maximum;
            if (total == 0 && steel.Priority is >= FirstSteelPriority and <= MaxSteelPriority) return;
            steel.Priority = total >= limit ? (byte)0 : total == 0 ? FirstSteelPriority : (byte)(255 >> total);
        }

        // Without planks for a sawmill or a lumberjack those come first after all.
        bool BowWoodFirst => Game.RulesV40 && Game.GetPlayer(Player) is { EmergencyProgramActive: false } owner &&
            owner.GetCompletedBuildingCount(Type.Bowyer) > 0;

        void UpdateBowyer()
        {
            // One delivery per missing ingredient. Orders already travelling
            // count, including when a second post orders the same equipment.
            bool ready = CanWorkBowyer;
            var wood = state.Stock[0];
            var steel = state.Stock[1];
            // Match other staffed workshops, but only for a concrete missing input.
            byte demand = Game.BowRulesV24 ? (byte)(ReadySupply() >> 8) : (byte)192;
            if (Game.RulesV39)
            {
                // Keep a small store even while nobody has ordered anything.
                // Every unit there or on its way halves the claim, as in other workshops.
                SetReserve(wood, BowWoodReserve);
                // Carrying a finished bow to the flag must not lose the workshop's turn.
                if (Game.RulesV43 && Game.BowRules && steel.Type == Resource.Type.Steel && AssignedWorker != null)
                    SetSteelDemand();
                else SetReserve(steel, BowSteelReserve);
                // Rule 40: the few logs of this store come before any sawmill.
                if (BowWoodFirst && wood.Priority > 0) wood.Priority = 255;
                return;
            }
            wood.Priority = ready && wood.Available + wood.Requested == 0 && WantsBowWood ? demand : (byte)0;
            steel.Priority = ready && steel.Available + steel.Requested == 0 && WantsBowSteel ? demand : (byte)0;

            void SetReserve(Stock slot, int reserve)
            {
                int total = slot.Available + slot.Requested;
                slot.Priority = ready && total < reserve ? (byte)(demand >> total) : (byte)0;
            }
        }

        void Update()
        {
            if (!state.Constructing)
            {
                if (MinePaused) return;
                RequestSerfIfNeeded();

                var player = Game.GetPlayer(Player);
                var totalResource1 = (uint)(state.Stock[0].Requested + state.Stock[0].Available);
                var totalResource2 = (uint)(state.Stock[1].Requested + state.Stock[1].Available);
                // A remote stockpile may be disconnected. Only coal here
                // or already assigned to this workshop counts as supply.
                if (player.IsAI && SupportsWoodFuel)
                {
                    bool burnWood = totalResource1 == 0 && !player.EmergencyProgramActive;
                    if (WoodFuel != burnWood) SetWoodFuel(burnWood);
                }
                // Compute priorities directly. Capturing the totals in delegates
                // would allocate on every building update, even for idle sites.
                static void SetDemand(Stock slot, uint total, uint weight, int shift = 8)
                {
                    slot.Priority = total < slot.Maximum ? (byte)(weight >> (shift + (int)total)) : (byte)0;
                }

                switch (BuildingType)
                {
                    case Type.StoneMine:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, player.GetFoodStonemine());
                        }
                        break;
                    case Type.CoalMine:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, player.GetFoodCoalmine());
                        }
                        break;
                    case Type.IronMine:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, player.GetFoodIronmine());
                        }
                        break;
                    case Type.GoldMine:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, player.GetFoodGoldmine());
                        }
                        break;
                    case Type.Stock:
                    case Type.Harbour:
                        if (!IsActive)
                        {
                            var inventory = Game.CreateInventory();

                            if (inventory == null)
                                return;

                            inventory.Player = Player;
                            inventory.Building = Index;
                            inventory.Flag = state.Flag;

                            state.Inventory = (word)inventory.Index;
                            state.Stock[0].Requested = 0xff;
                            state.Stock[0].Available = 0xff;
                            state.Stock[1].Requested = 0xff;
                            state.Stock[1].Available = 0xff;
                            state.Active = true;
                            if (BuildingType == Type.Harbour) Game.UpdateLandOwnership(Position);

                            Game.GetPlayer(Player).AddNotification(Notification.Type.NewStock, Position, BuildingType == Type.Harbour ? 1u : 0);
                        }
                        else
                        {
                            if (!state.SerfRequestFailed && !state.Holder && !state.SerfRequested)
                            {
                                SendSerfToBuilding(Serf.Type.Transporter);
                            }

                            // TODO Following code looks like a hack
                            var map = Game.Map;
                            var flagPosition = map.MoveDownRight(Position);

                            if (map.HasSerf(flagPosition))
                            {
                                var serf = Game.GetSerfAtPosition(flagPosition);

                                if (serf == null)
                                {
                                    map.SetSerfIndex(flagPosition, 0);
                                }
                            }
                        }
                        break;
                    case Type.Hut:
                    case Type.Tower:
                    case Type.Fortress:
                        UpdateMilitary();
                        break;
                    case Type.PigFarm:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, SupplyWeight(player.GetCompletedBuildingCount(Type.Butcher) > 0));
                        }
                        break;
                    case Type.Mill:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, SupplyWeight(player.GetCompletedBuildingCount(Type.Baker) > 0));
                        }
                        break;
                    case Type.Brewery:
                        // Refill an empty brewery alongside other consumers.
                        // Check the food reserve at dispatch, not every update.
                        if (state.Holder)
                            SetDemand(state.Stock[0], totalResource1, SupplyWeight(totalResource1 == 0 && player.NeedsMilitaryBeer));
                        break;
                    case Type.Tavern:
                        UpdateTavern();
                        if (!Game.RulesV56) SetDemand(state.Stock[0], totalResource1, TavernSupply);
                        break;
                    case Type.Butcher:
                    case Type.Baker:
                    case Type.Sawmill:
                        if (state.Holder)
                            // Below the level that ends a search, so that a bowyer farther away is still found.
                            SetDemand(state.Stock[0], totalResource1, BowWoodFirst ? 203u : 0xffu, shift: 0);
                        break;
                    case Type.SteelSmelter:
                    case Type.GoldSmelter:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, SupplyWeight(totalResource2 > 0));
                            SetDemand(state.Stock[1], totalResource2, 0xffu, shift: 0);
                        }
                        break;
                    case Type.WeaponSmith:
                        if (state.Holder)
                        {
                            SetDemand(state.Stock[0], totalResource1, SupplyWeight(totalResource2 > 0));
                            if (Game.RulesV43) SetSteelDemand();
                            else SetDemand(state.Stock[1], totalResource2, ReadySupply());
                        }
                        break;
                    case Type.Bowyer:
                        UpdateBowyer();
                        break;
                    case Type.Residence:
                        if (!state.Holder && !state.SerfRequested && !state.SerfRequestFailed &&
                            Game.GetFlag(FlagIndex) is { LandPaths: > 0 })
                        {
                            state.SerfRequestFailed = !SendSerfToBuilding(Serf.Type.Transporter);
                        }
                        break;
                    case Type.Castle:
                        UpdateCastle();
                        break;
                    default:
                        break;
                }
            }
            else
            {
                // Unfinished
                switch (BuildingType)
                {
                    case Type.None:
                    case Type.Castle:
                        break;
                    case Type.Fisher:
                    case Type.Lumberjack:
                    case Type.Stonecutter:
                    case Type.StoneMine:
                    case Type.CoalMine:
                    case Type.IronMine:
                    case Type.GoldMine:
                    case Type.Forester:
                    case Type.Hut:
                    case Type.Mill:
                    case Type.Residence:
                    case Type.Merchant:
                    case Type.Bowyer:
                        UpdateUnfinished();
                        break;
                    case Type.Harbour:
                    case Type.Shipyard:
                    case Type.Stock:
                    case Type.Farm:
                    case Type.Butcher:
                    case Type.PigFarm:
                    case Type.Baker:
                    case Type.Sawmill:
                    case Type.SteelSmelter:
                    case Type.WeaponSmith:
                    case Type.Tower:
                    case Type.Fortress:
                    case Type.GoldSmelter:
                    case Type.TrainingArena:
                    case Type.Brewery:
                    case Type.Tavern:
                        UpdateUnfinishedAdvanced();
                        break;
                    default:
                        Debug.NotReached();
                        break;
                }
            }
        }

        void UpdateUnfinished()
        {
            var player = Game.GetPlayer(Player);

            // don't send a builder during active emergency program
            // if this is not an essential building
            if (player.EmergencyProgramActive && BuildingType != Type.Lumberjack &&
                BuildingType != Type.Sawmill && BuildingType != Type.Stonecutter)
            {
                if (!state.Holder && state.SerfRequested && !state.SerfRequestFailed)
                    state.SerfRequested = false;

                state.Stock[0].Requested = 0;
                state.Stock[1].Requested = 0;

                return;
            }

            // Request builder serf 
            if (!state.SerfRequestFailed && !state.Holder && !state.SerfRequested)
            {
                if (state.Progress == 0)
                    state.Progress = 1;
                state.SerfRequestFailed = !SendSerfToBuilding(Serf.Type.Builder);
            }

            // Request planks
            uint totalPlanks = (uint)(state.Stock[0].Requested + state.Stock[0].Available);

            if (totalPlanks < state.Stock[0].Maximum)
            {
                uint planksPriority = ReadySupply() >> (8 + (int)totalPlanks);

                if (!state.Holder)
                    planksPriority >>= 2;

                state.Stock[0].Priority = (byte)(planksPriority & ~Misc.BitU(0));
            }
            else
            {
                state.Stock[0].Priority = 0;
            }

            // Request stone
            uint totalStone = (uint)(state.Stock[1].Requested + state.Stock[1].Available);

            if (totalStone < state.Stock[1].Maximum)
            {
                uint stonePriority = 0xffu >> (int)totalStone;

                if (!state.Holder)
                    stonePriority >>= 2;

                state.Stock[1].Priority = (byte)(stonePriority & ~Misc.BitU(0));
            }
            else
            {
                state.Stock[1].Priority = 0;
            }
        }

        void UpdateUnfinishedAdvanced()
        {
            if (Founded) return;
            if (state.Progress > 0)
            {
                UpdateUnfinished();
                return;
            }

            if (state.Holder || state.SerfRequested)
            {
                return;
            }

            // Check whether building needs leveling
            bool needLeveling = false;
            uint height = (uint)Game.GetLevelingHeight(Position);

            for (uint i = 0; i < 7; ++i)
            {
                var position = Game.Map.PositionAddSpirally(Position, i);

                if (Game.Map.GetHeight(position) != height)
                {
                    needLeveling = true;
                    break;
                }
            }

            if (!needLeveling)
            {
                // Already at the correct level, don't send digger
                state.Progress = 1;
                UpdateUnfinished();
                return;
            }

            // Request digger
            if (!state.SerfRequestFailed)
            {
                state.SerfRequestFailed = !SendSerfToBuilding(Serf.Type.Digger);
            }
        }

        void UpdateCastle()
        {
            var player = Game.GetPlayer(Player);
            var inventory = Game.GetInventory(state.Inventory);
            uint assignedKnights = player.CastleKnights + ArenaReservedKnights;
            if (state.DefensivePatrolDeadline != 0)
                assignedKnights += Game.CountPatrolKnights(this, automaticOnly: true);

            // Strategic guards are selected by identity at dispatch.
            if (assignedKnights == player.CastleKnightsWanted && !player.UsesCastleStrategy)
            {
                Serf bestKnight = null;
                Serf lastKnight = null;
                uint nextSerfIndex = state.FirstKnight;

                while (nextSerfIndex != 0)
                {
                    var serf = Game.GetSerf(nextSerfIndex);

                    if (serf == null)
                    {
                        throw new WimpeltalException(Game, ErrorSystemType.Building, "Index of nonexistent serf in the queue.");
                    }

                    if (bestKnight == null || serf.SerfType < bestKnight.SerfType)
                    {
                        bestKnight = serf;
                    }

                    lastKnight = serf;
                    nextSerfIndex = serf.NextKnight;
                }

                if (bestKnight != null)
                {
                    var knightType = bestKnight.SerfType;

                    for (int type = (int)Serf.Type.Knight0; type <= (int)Serf.Type.Knight4; ++type)
                    {
                        if ((int)knightType > type)
                        {
                            inventory.CallInternal(bestKnight);
                        }
                    }

                    // Switch types
                    var bestKnightType = bestKnight.SerfType;
                    bestKnight.SerfType = lastKnight.SerfType;
                    lastKnight.SerfType = bestKnightType;
                }
            }
            else if (assignedKnights + player.CastleKnightsRequested < player.CastleKnightsWanted)
            {
                if (DefensivePatrolActive) player.HurryGuardAssembly();
                if (player.AssemblingCastleGuard) return;
                bool nextGuard = assignedKnights + player.CastleKnightsRequested + 1 < player.CastleKnightsWanted;
                var knightType = Serf.Type.None;

                for (int type = (int)Serf.Type.Knight4; type >= (int)Serf.Type.Knight0; --type)
                {
                    if (inventory.HasSerf((Serf.Type)type))
                    {
                        knightType = (Serf.Type)type;
                        break;
                    }
                }

                if (knightType < 0)
                {
                    // Request an existing knight. Only the realm training clock creates new ones.
                    if (!player.TickSendKnightDelay() || !SendKnightToBuilding()) return;
                    player.IncreaseCastleKnightsRequested();
                }
                else
                {
                    // Prepend to knights list
                    var serf = inventory.CallInternal(knightType);
                    serf.AddToDefendingQueue(state.FirstKnight, true);
                    if (Game.RulesV47) inventory.OfferNextKnight(knightType);
                    state.FirstKnight = (word)serf.Index;
                    player.IncreaseCastleKnights(fulfillRequest: false);
                }
                if (nextGuard)
                    player.StartGuardAssembly();
            }
            else if (assignedKnights > player.CastleKnightsWanted && player.CastleKnights > 0 &&
                !(player.UsesCastleStrategy && player.CastleKnights <= 2 &&
                    (DefensivePatrolActive || player.FightingAtGate(Position))))
            {
                player.DecreaseCastleKnights();

                var serfIndex = state.FirstKnight;

                // The knight count could be wrong in save games of older versions (#130).
                // Then there might be no knight left to send away.
                if (serfIndex != 0)
                {
                    var serf = Game.GetSerf(serfIndex);
                    state.FirstKnight = (word)serf.NextKnight;

                    serf.StayIdleInStock(state.Inventory);
                    if (Game.RulesV47) inventory.SerfIdleInStock(serf);
                }
            }

            var map = Game.Map;
            var flagPosition = map.MoveDownRight(Position);

            if (map.HasSerf(flagPosition))
            {
                var serf = Game.GetSerfAtPosition(flagPosition);

                if (serf == null)
                {
                    map.SetSerfIndex(flagPosition, 0);
                }
            }
        }

        static readonly uint[] HutOccupantsFromLevel = new uint[]
        {
            1, 1, 2, 2, 3,
            1, 1, 1, 1, 2
        };

        static readonly uint[] TowerOccupantsFromLevel = new uint[]
        {
            1, 2, 3, 4, 6,
            1, 1, 2, 3, 4
        };

        static readonly uint[] FortressOccupantsFromLevel = new uint[]
        {
            1, 3, 6, 9, 12,
            1, 2, 4, 6, 8
        };

        internal static int[] NormalGarrisonSizes(int level) =>
            [(int)HutOccupantsFromLevel[level], (int)TowerOccupantsFromLevel[level],
                (int)FortressOccupantsFromLevel[level]];

        // A veteran on castle duty is available for relief only if a
        // trainee can take the same watch immediately, inside the castle.
        Serf.Type ReliefTrainee()
        {
            for (var rank = Serf.Type.Knight0; rank <= Serf.Type.Knight2; rank++)
                if (Inventory.HasSerf(rank)) return rank;
            return Serf.Type.None;
        }

        internal Serf ReliefGuard(Player owner)
        {
            if (FirstKnight == 0 || Inventory == null || Inventory.HasSerf(Serf.Type.Knight4) ||
                DefensivePatrolActive || owner.CastleUnderSiege || ReliefTrainee() == Serf.Type.None) return null;
            Serf best = null;
            for (uint id = FirstKnight; id != 0 && Game.GetSerf(id) is { } guard; id = guard.NextKnight)
            {
                if (guard.SerfState != Serf.State.DefendingCastle || guard.Player != Player) continue;
                if (guard.SerfType == Serf.Type.Knight4) return guard;
                if (guard.SerfType == Serf.Type.Knight3) best ??= guard;
            }
            return best;
        }

        internal bool RelieveGuard(Serf guard)
        {
            var stock = Inventory;
            var replacement = stock.CallInternal(ReliefTrainee());
            if (replacement == null) return false;
            uint first = FirstKnight;
            Game.GetSerf(first).ExtractKnightFromList(guard.Index, ref first);
            replacement.Position = Position;
            replacement.AddToDefendingQueue(first, true);
            FirstKnight = replacement.Index;
            stock.OfferNextKnight(replacement.SerfType);
            guard.StayIdleInStock(stock.Index);
            stock.SerfIdleInStock(guard);
            return true;
        }

        void SendWeakestHome(Player player, bool training, bool relief = false)
        {
            Serf weakest = null;
            for (uint id = FirstKnight; id != 0;)
            {
                var guard = Game.GetSerf(id) ?? throw new WimpeltalException(Game, ErrorSystemType.Building,
                    "Index of nonexistent serf in the queue.");
                if (weakest == null || guard.SerfType < weakest.SerfType) weakest = guard;
                id = guard.NextKnight;
            }
            if (weakest == null || training && !relief && weakest.SerfType > Serf.Type.Knight2) return;

            uint first = FirstKnight;
            Game.GetSerf(first).ExtractKnightFromList(weakest.Index, ref first);
            FirstKnight = first;
            // Keep normal returns local. For training, pass intermediate
            // warehouses unless the castle is unreachable or closed.
            uint destination = 0;
            if (training && player.HasCastle && Game.StandingCastle(player) is { IsDone: true } castle &&
                Game.GetFlag(castle.FlagIndex) is { } home && home.AcceptsSerfs() &&
                Game.GetFlag(FlagIndex) is { } origin &&
                FlagSearch.Single(origin, static (flag, target) => flag == target,
                    land: true, transporter: false, home, ferries: true))
                destination = castle.FlagIndex;
            weakest.GoOutFromBuilding(destination, 0, -2);
            state.Stock[0].Available--;
        }

        void UpdateMilitary()
        {
            var player = Game.GetPlayer(Player);
            uint maxOccupiedLevel = (player.GetKnightOccupation(state.ThreatLevel) >> 4) & 0xf;

            if (maxOccupiedLevel < 4 && GuardStrategy.CallsToArms(player, this))
                maxOccupiedLevel = 4;

            if (player.SendsTraineesHome(this))
                maxOccupiedLevel += 5;

            if (maxOccupiedLevel > 9)
                maxOccupiedLevel = 9;

            uint neededOccupants = 0;
            int maxGold = -1;

            switch (BuildingType)
            {
                case Type.Hut:
                    neededOccupants = HutOccupantsFromLevel[maxOccupiedLevel];
                    maxGold = 2;
                    break;
                case Type.Tower:
                    neededOccupants = TowerOccupantsFromLevel[maxOccupiedLevel];
                    maxGold = 4;
                    break;
                case Type.Fortress:
                    neededOccupants = FortressOccupantsFromLevel[maxOccupiedLevel];
                    maxGold = 8;
                    break;
                default:
                    Debug.NotReached();
                    break;
            }

            uint totalKnights = (uint)(state.Stock[0].Requested + state.Stock[0].Available);
            uint presentKnights = state.Stock[0].Available;

            if (totalKnights < neededOccupants)
            {
                if (!state.SerfRequestFailed)
                {
                    state.SerfRequestFailed = !SendKnightToBuilding();
                }
            }
            else if (neededOccupants < presentKnights && !Game.Map.HasSerf(Game.Map.MoveDownRight(Position)))
            {
                SendWeakestHome(player, player.SendsTraineesHome(this));
            }
            else if (totalKnights == neededOccupants + ReliefOrders && presentKnights > ReliefOrders &&
                player.ExchangingGuards(this) && !player.SendsTraineesHome(this) &&
                Game.SimulationTicks % Global.TICKS_PER_SEC < Game.GameSpeed &&
                !DefensivePatrolActive && !player.FightingAtGate(Position))
            {
                // March relief in parallel, but keep the guards at their posts
                // until reinforced. Count each trainee only once.
                int reserved = ReliefOrders;
                for (uint id = FirstKnight; id != 0 && Game.GetSerf(id) is { } guard; id = guard.NextKnight)
                {
                    if (guard.SerfType > Serf.Type.Knight2 || reserved-- > 0) continue;
                    if (Game.SendSerfToFlag(Game.GetFlag(FlagIndex), Serf.Type.None, veteransOnly: true))
                        ReliefOrders++;
                    break;
                }
            }

            UpdateMilitaryBeer((uint)maxGold);

            // Request gold
            if (state.Holder)
            {
                uint totalGold = (uint)(state.Stock[1].Requested + state.Stock[1].Available);

                player.IncreaseMilitaryMaxGold(maxGold);

                if (totalGold < maxGold)
                {
                    state.Stock[1].Priority = (byte)(((0xfeu >> (int)totalGold) + 1) & 0xfe);
                }
                else
                {
                    state.Stock[1].Priority = 0;
                }
            }
        }

        internal readonly record struct Request(Serf.Type SerfType);

        internal static readonly Request[] Requests = new Request[]
        {
            new(Serf.Type.None),
            new(Serf.Type.Fisher),
            new(Serf.Type.Lumberjack),
            new(Serf.Type.None),
            new(Serf.Type.Stonecutter),
            new(Serf.Type.Miner),
            new(Serf.Type.Miner),
            new(Serf.Type.Miner),
            new(Serf.Type.Miner),
            new(Serf.Type.Forester),
            new(Serf.Type.None),
            new(Serf.Type.None),
            new(Serf.Type.Farmer),
            new(Serf.Type.Butcher),
            new(Serf.Type.PigFarmer),
            new(Serf.Type.Miller),
            new(Serf.Type.Baker),
            new(Serf.Type.Sawmiller),
            new(Serf.Type.Smelter),
            new(Serf.Type.None),
            new(Serf.Type.WeaponSmith),
            new(Serf.Type.None),
            new(Serf.Type.None),
            new(Serf.Type.Smelter),
            new(Serf.Type.None),
            new(Serf.Type.None),
            new(Serf.Type.None),
            new(Serf.Type.Baker),
            new(Serf.Type.None),
            new(Serf.Type.None), // Merchant travels with its own pack animal.
            new(Serf.Type.WeaponSmith), // Bowyer
            new(Serf.Type.None),
            new(Serf.Type.Sawmiller), // The shipwright is a carpenter.
        };

        void RequestSerfIfNeeded()
        {
            if (!state.SerfRequestFailed && !state.Holder && !state.SerfRequested)
            {
                int type = (int)BuildingType;

                if (Requests[type].SerfType != Serf.Type.None)
                {
                    state.SerfRequestFailed = !SendSerfToBuilding(Requests[type].SerfType);
                }
            }
        }

        bool SendSerfToBuilding(Serf.Type type)
        {
            return Game.SendSerfToFlag(Game.GetFlag(state.Flag), type);
        }

        bool SendKnightToBuilding()
        {
            // Note: If serf type is None, any knight is used (preferring strong knights while cycling them)
            return SendSerfToBuilding(Serf.Type.None);
        }

        static readonly uint[] BuildingScoreFromType = new uint[]
        {
            2, 2, 2, 2, 5, 5, 5, 5, 2, 10,
            3, 6, 4, 6, 5, 4, 7, 7, 9, 4,
            8, 15, 6, 20, 4, 15, 6, 7, 4, 4,
            9, 8
        };

        internal static uint BuildingGetScoreFromType(Type type)
        {
            return BuildingScoreFromType[(int)type - 1];
        }
    }
}
