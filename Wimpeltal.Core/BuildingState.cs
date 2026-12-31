using System;

namespace Wimpeltal
{
    using Serialize;
    using MapPos = UInt32;
    using word = UInt16;

    [Flags]
    public enum BuildingStateFlags : byte
    {
        None = 0x00,
        /// <summary>
        /// The building is under construction
        /// </summary>
        Constructing = 0x01,
        /// <summary>
        /// A sound effect is playing
        /// </summary>
        PlayingSfx = 0x02,
        /// <summary>
        /// The Building is active
        /// </summary>
        Active = 0x04,
        /// <summary>
        /// The building is burning
        /// </summary>
        Burning = 0x08,
        /// <summary>
        /// The building has a holder
        /// </summary>
        Holder = 0x10,
        /// <summary>
        /// Serf was requested
        /// </summary>
        SerfRequested = 0x20,
        /// <summary>
        /// Failed to request a serf
        /// </summary>
        SerfRequestFailed = 0x40,
        /// <summary>
        /// A sword has been crafted and the next
        /// shield can be crafted without resources
        /// Only for weapon makers!
        /// </summary>
        FreeShieldPossible = 0x80,
    }

    internal class BuildingState : State
    {
        private Building.Type type = Building.Type.None;
        private MapPos position = Global.INVALID_MAPPOS;
        private word flag = 0;
        private byte player = 0;
        private BuildingStateFlags flags = BuildingStateFlags.Constructing; // new buildings are unfinished
        private byte threatLevel = 0;
        private word progress = 0;
        private word firstKnight = 0;
        private word inventoryOrTickOrLevel = 0;
        private int burningCounter = 0;

        bool constructionPriority;
        [Data]
        public bool ConstructionPriority
        {
            get => constructionPriority;
            set
            {
                if (constructionPriority == value) return;
                constructionPriority = value;
                MarkPropertyAsDirty(nameof(ConstructionPriority));
            }
        }

        [Data]
        public DirtyArray<uint> TavernBookings { get; } = new DirtyArray<uint>(Building.TavernSeats);

        uint workerIndex;
        [Data]
        public uint WorkerIndex
        {
            get => workerIndex;
            set
            {
                if (workerIndex == value) return;
                workerIndex = value;
                MarkPropertyAsDirty(nameof(WorkerIndex));
            }
        }

        byte extraOutput;
        [Data]
        public byte ExtraOutput
        {
            get => extraOutput;
            set
            {
                if (extraOutput == value) return;
                extraOutput = value;
                MarkPropertyAsDirty(nameof(ExtraOutput));
            }
        }

        byte excludedArenaRanks;
        [Data]
        public byte ExcludedArenaRanks
        {
            get => excludedArenaRanks;
            set
            {
                if (excludedArenaRanks == value) return;
                excludedArenaRanks = value;
                MarkPropertyAsDirty(nameof(ExcludedArenaRanks));
            }
        }

        uint arenaFirst;
        [Data]
        public uint ArenaFirst
        {
            get => arenaFirst;
            set
            {
                if (arenaFirst == value)
                    return;
                arenaFirst = value;
                MarkPropertyAsDirty(nameof(ArenaFirst));
            }
        }

        uint arenaSecond;
        [Data]
        public uint ArenaSecond
        {
            get => arenaSecond;
            set
            {
                if (arenaSecond == value)
                    return;
                arenaSecond = value;
                MarkPropertyAsDirty(nameof(ArenaSecond));
            }
        }

        uint arenaRoundEnds;
        [Data]
        public uint ArenaRoundEnds
        {
            get => arenaRoundEnds;
            set
            {
                if (arenaRoundEnds == value)
                    return;
                arenaRoundEnds = value;
                MarkPropertyAsDirty(nameof(ArenaRoundEnds));
            }
        }

        bool minePaused;
        [Data]
        public bool MinePaused
        {
            get => minePaused;
            set
            {
                if (minePaused == value) return;
                minePaused = value;
                MarkPropertyAsDirty(nameof(MinePaused));
            }
        }

        uint lastArenaDeparture;
        [Data]
        public uint LastArenaDeparture
        {
            get => lastArenaDeparture;
            set
            {
                if (lastArenaDeparture == value) return;
                lastArenaDeparture = value;
                MarkPropertyAsDirty(nameof(LastArenaDeparture));
            }
        }

        uint arenaReserved;
        [Data]
        public uint ArenaReserved
        {
            get => arenaReserved;
            set
            {
                if (arenaReserved == value)
                    return;
                arenaReserved = value;
                MarkPropertyAsDirty(nameof(ArenaReserved));
            }
        }

        public BuildingState()
        {
            TavernBookings.GotDirty += (_, _) => MarkPropertyAsDirty(nameof(TavernBookings));
            Stock.GotDirty += (object sender, EventArgs args) => { MarkPropertyAsDirty(nameof(Stock)); };
        }

        uint defensivePatrolDeadline;

        [Data]
        public uint DefensivePatrolDeadline
        {
            get => defensivePatrolDeadline;
            set
            {
                if (defensivePatrolDeadline == value)
                    return;
                defensivePatrolDeadline = value;
                MarkPropertyAsDirty(nameof(DefensivePatrolDeadline));
            }
        }

        uint defensivePatrolLastAssault;

        [Data]
        public uint DefensivePatrolLastAssault
        {
            get => defensivePatrolLastAssault;
            set
            {
                if (defensivePatrolLastAssault == value)
                    return;
                defensivePatrolLastAssault = value;
                MarkPropertyAsDirty(nameof(DefensivePatrolLastAssault));
            }
        }

        byte defensivePatrolSent;

        [Data]
        public byte DefensivePatrolSent
        {
            get => defensivePatrolSent;
            set
            {
                if (defensivePatrolSent == value)
                    return;
                defensivePatrolSent = value;
                MarkPropertyAsDirty(nameof(DefensivePatrolSent));
            }
        }

        uint beerDeadline;
        [Data]
        public uint BeerDeadline
        {
            get => beerDeadline;
            set
            {
                if (beerDeadline == value) return;
                beerDeadline = value;
                MarkPropertyAsDirty(nameof(BeerDeadline));
            }
        }

        uint manualPatrolDeadline;

        [Data]
        public uint ManualPatrolDeadline
        {
            get => manualPatrolDeadline;
            set
            {
                if (manualPatrolDeadline == value)
                    return;
                manualPatrolDeadline = value;
                MarkPropertyAsDirty(nameof(ManualPatrolDeadline));
            }
        }

        byte manualPatrolPending;

        [Data]
        public byte ManualPatrolPending
        {
            get => manualPatrolPending;
            set
            {
                if (manualPatrolPending == value)
                    return;
                manualPatrolPending = value;
                MarkPropertyAsDirty(nameof(ManualPatrolPending));
            }
        }

        uint trainingCarrier;

        [Data]
        public uint TrainingCarrier
        {
            get => trainingCarrier;
            set
            {
                if (trainingCarrier == value)
                    return;
                trainingCarrier = value;
                MarkPropertyAsDirty(nameof(TrainingCarrier));
            }
        }

        uint residentCarrier;

        [Data]
        public uint ResidentCarrier
        {
            get => residentCarrier;
            set
            {
                if (residentCarrier == value)
                    return;
                residentCarrier = value;
                MarkPropertyAsDirty(nameof(ResidentCarrier));
            }
        }

        public override void ResetDirtyFlag()
        {
            lock (dirtyLock)
            {
                TavernBookings.ResetDirtyFlag();
                Stock.ResetDirtyFlag();
                ResetDirtyFlagUnlocked();
            }
        }

        /// <summary>
        /// Type of this building
        /// </summary>
        [Data]
        public Building.Type Type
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

        /// <summary>
        /// Position of this building
        /// </summary>
        [Data]
        public MapPos Position
        {
            get => position;
            set
            {
                if (position != value)
                {
                    position = value;
                    MarkPropertyAsDirty(nameof(Position));
                }
            }
        }

        /// <summary>
        /// Index of flag connected to this building
        /// </summary>
        [Data]
        public word Flag
        {
            get => flag;
            set
            {
                if (flag != value)
                {
                    flag = value;
                    MarkPropertyAsDirty(nameof(Flag));
                }
            }
        }

        /// <summary>
        /// Owner of this building
        /// </summary>
        [Data]
        public byte Player
        {
            get => player;
            set
            {
                if (player != value)
                {
                    player = value;
                    MarkPropertyAsDirty(nameof(Player));
                }
            }
        }

        [Data]
        public BuildingStateFlags Flags
        {
            get => flags;
            set
            {
                if (flags != value)
                {
                    flags = value;
                    MarkPropertyAsDirty(nameof(Flags));
                }
            }
        }

        /// <summary>
        /// Threat level of military building
        /// </summary>
        [Data]
        public byte ThreatLevel
        {
            get => threatLevel;
            set
            {
                // Includes the retired hinterland marker from older text and binary saves.
                if (value is not (Building.Front or Building.NearBorder))
                    value = Building.Interior;
                if (threatLevel != value)
                {
                    threatLevel = value;
                    MarkPropertyAsDirty(nameof(ThreatLevel));
                }
            }
        }

        /// <summary>
        /// Construction progress
        /// </summary>
        [Data]
        public word Progress
        {
            get => progress;
            set
            {
                if (progress != value)
                {
                    progress = value;
                    MarkPropertyAsDirty(nameof(Progress));
                }
            }
        }

        /// <summary>
        /// Index of first knight in military building
        /// </summary>
        [Data]
        public word FirstKnight
        {
            get => firstKnight;
            set
            {
                if (firstKnight != value)
                {
                    firstKnight = value;
                    MarkPropertyAsDirty(nameof(FirstKnight));
                }
            }
        }

        /// <summary>
        /// Can be one of 3 things:
        /// - Inventory index (for stocks and castle)
        /// - Tick (for burning buildings)
        /// - Level (for new large buildings that need terrain leveling)
        /// </summary>
        [Data]
        public word InventoryOrTickOrLevel
        {
            get => inventoryOrTickOrLevel;
            set
            {
                if (inventoryOrTickOrLevel != value)
                {
                    inventoryOrTickOrLevel = value;
                    MarkPropertyAsDirty(nameof(InventoryOrTickOrLevel));
                }
            }
        }

        /// <summary>
        /// Stocks of this building
        /// </summary>
        [Data]
        public DirtyArray<Building.Stock> Stock { get; } = new DirtyArray<Building.Stock> // TODO: stock changes have to make the array dirty
        (
            new Building.Stock(), new Building.Stock(), new Building.Stock(), new Building.Stock()
        );

        /// <summary>
        /// Inventory
        /// </summary>
        public word Inventory
        {
            get => InventoryOrTickOrLevel;
            set => InventoryOrTickOrLevel = value;
        }

        /// <summary>
        /// Remaining burning time
        /// </summary>
        [Data]
        public int BurningCounter
        {
            get => burningCounter;
            set
            {
                if (burningCounter != value)
                {
                    burningCounter = value;
                    MarkPropertyAsDirty(nameof(BurningCounter));
                }
            }
        }

        /// <summary>
        /// Tick
        /// </summary>
        public word Tick
        {
            get => InventoryOrTickOrLevel;
            set => InventoryOrTickOrLevel = value;
        }

        /// <summary>
        /// Level
        /// </summary>
        public word Level
        {
            get => InventoryOrTickOrLevel;
            set => InventoryOrTickOrLevel = value;
        }

        public bool Constructing
        {
            get => (Flags & BuildingStateFlags.Constructing) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.Constructing;
                else
                    Flags &= ~BuildingStateFlags.Constructing;
            }
        }

        public bool PlayingSfx // Note: This is used for weapon smiths as a flag for free shields. :(
        {
            get => (Flags & BuildingStateFlags.PlayingSfx) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.PlayingSfx;
                else
                    Flags &= ~BuildingStateFlags.PlayingSfx;
            }
        }

        public bool Active
        {
            get => (Flags & BuildingStateFlags.Active) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.Active;
                else
                    Flags &= ~BuildingStateFlags.Active;
            }
        }

        public bool Burning
        {
            get => (Flags & BuildingStateFlags.Burning) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.Burning;
                else
                    Flags &= ~BuildingStateFlags.Burning;
            }
        }

        public bool Holder
        {
            get => (Flags & BuildingStateFlags.Holder) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.Holder;
                else
                    Flags &= ~BuildingStateFlags.Holder;
            }
        }

        public bool SerfRequested
        {
            get => (Flags & BuildingStateFlags.SerfRequested) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.SerfRequested;
                else
                    Flags &= ~BuildingStateFlags.SerfRequested;
            }
        }

        public bool SerfRequestFailed
        {
            get => (Flags & BuildingStateFlags.SerfRequestFailed) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.SerfRequestFailed;
                else
                    Flags &= ~BuildingStateFlags.SerfRequestFailed;
            }
        }

        public bool FreeShieldPossible
        {
            get => (Flags & BuildingStateFlags.FreeShieldPossible) != 0;
            set
            {
                if (value)
                    Flags |= BuildingStateFlags.FreeShieldPossible;
                else
                    Flags &= ~BuildingStateFlags.FreeShieldPossible;
            }
        }
    }
}
