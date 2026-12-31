using System;

namespace Wimpeltal
{
    using Serialize;
    using MapPos = UInt32;
    using word = UInt16;

    [Flags]
    public enum SerfStateFlags : byte
    {
        None = 0x00,
        /// <summary>
        /// A sound effect is playing
        /// </summary>
        PlayingSfx = 0x01,
        Female = 0x02,
        DuelAttackerRight = 0x04,
        ReturningFromDuel = 0x08,
    }

    internal class SerfState : State
    {
        private Serf.Type type = Serf.Type.None;
        private byte player = 0;
        private byte animation = 0;
        private int counter = 0;
        private MapPos position = Global.INVALID_MAPPOS;
        private word tick = 0;
        private SerfStateFlags flags = SerfStateFlags.None;
        private byte stateIndex = 0;

        uint surveyTarget = Global.INVALID_MAPPOS;
        [Data]
        public uint SurveyTarget
        {
            get => surveyTarget;
            set
            {
                if (surveyTarget == value) return;
                surveyTarget = value;
                MarkPropertyAsDirty(nameof(SurveyTarget));
            }
        }

        byte surveyStep;
        [Data]
        public byte SurveyStep
        {
            get => surveyStep;
            set
            {
                if (surveyStep == value) return;
                surveyStep = value;
                MarkPropertyAsDirty(nameof(SurveyStep));
            }
        }

        uint tavernHome;
        [Data]
        public uint TavernHome
        {
            get => tavernHome;
            set
            {
                if (tavernHome == value) return;
                tavernHome = value;
                MarkPropertyAsDirty(nameof(TavernHome));
            }
        }

        uint tavernTarget;
        [Data]
        public uint TavernTarget
        {
            get => tavernTarget;
            set
            {
                if (tavernTarget == value) return;
                tavernTarget = value;
                MarkPropertyAsDirty(nameof(TavernTarget));
            }
        }

        TavernStage tavernStage;
        [Data]
        public TavernStage TavernStage
        {
            get => tavernStage;
            set
            {
                if (tavernStage == value) return;
                tavernStage = value;
                MarkPropertyAsDirty(nameof(TavernStage));
            }
        }

        uint tavernUntil;
        [Data]
        public uint TavernUntil
        {
            get => tavernUntil;
            set
            {
                if (tavernUntil == value) return;
                tavernUntil = value;
                MarkPropertyAsDirty(nameof(TavernUntil));
            }
        }

        uint tavernBonusUntil;
        [Data]
        public uint TavernBonusUntil
        {
            get => tavernBonusUntil;
            set
            {
                if (tavernBonusUntil == value) return;
                tavernBonusUntil = value;
                MarkPropertyAsDirty(nameof(TavernBonusUntil));
            }
        }

        uint arenaHome;
        [Data]
        public uint ArenaHome
        {
            get => arenaHome;
            set
            {
                if (arenaHome == value)
                    return;
                arenaHome = value;
                MarkPropertyAsDirty(nameof(ArenaHome));
            }
        }

        uint arenaTarget;
        [Data]
        public uint ArenaTarget
        {
            get => arenaTarget;
            set
            {
                if (arenaTarget == value)
                    return;
                arenaTarget = value;
                MarkPropertyAsDirty(nameof(ArenaTarget));
            }
        }

        ArenaStage arenaStage;
        [Data]
        public ArenaStage ArenaStage
        {
            get => arenaStage;
            set
            {
                if (arenaStage == value)
                    return;
                arenaStage = value;
                MarkPropertyAsDirty(nameof(ArenaStage));
            }
        }

        uint arenaPromotionUntil;
        [Data]
        public uint ArenaPromotionUntil
        {
            get => arenaPromotionUntil;
            set
            {
                if (arenaPromotionUntil == value)
                    return;
                arenaPromotionUntil = value;
                MarkPropertyAsDirty(nameof(ArenaPromotionUntil));
            }
        }

        uint assaultTarget;

        [Data]
        public uint AssaultTarget
        {
            get => assaultTarget;
            set
            {
                if (assaultTarget == value)
                    return;
                assaultTarget = value;
                MarkPropertyAsDirty(nameof(AssaultTarget));
            }
        }

        uint patrolHome;

        [Data]
        public uint PatrolHome
        {
            get => patrolHome;
            set
            {
                if (patrolHome == value)
                    return;
                patrolHome = value;
                MarkPropertyAsDirty(nameof(PatrolHome));
            }
        }

        byte patrolSector;

        [Data]
        public byte PatrolSector
        {
            get => patrolSector;
            set
            {
                if (patrolSector == value)
                    return;
                patrolSector = value;
                MarkPropertyAsDirty(nameof(PatrolSector));
            }
        }

        bool manualPatrol;

        [Data]
        public bool ManualPatrol
        {
            get => manualPatrol;
            set
            {
                if (manualPatrol == value)
                    return;
                manualPatrol = value;
                MarkPropertyAsDirty(nameof(ManualPatrol));
            }
        }

        bool returningPatrol;

        [Data]
        public bool ReturningPatrol
        {
            get => returningPatrol;
            set
            {
                if (returningPatrol == value)
                    return;
                returningPatrol = value;
                MarkPropertyAsDirty(nameof(ReturningPatrol));
            }
        }

        uint trainingHouse;

        [Data]
        public uint TrainingHouse
        {
            get => trainingHouse;
            set
            {
                if (trainingHouse == value)
                    return;
                trainingHouse = value;
                MarkPropertyAsDirty(nameof(TrainingHouse));
            }
        }

        CarrierStage trainingStage;

        [Data]
        public CarrierStage TrainingStage
        {
            get => trainingStage;
            set
            {
                if (trainingStage == value)
                    return;
                trainingStage = value;
                MarkPropertyAsDirty(nameof(TrainingStage));
            }
        }

        uint trainingRoadFlag;

        [Data]
        public uint TrainingRoadFlag
        {
            get => trainingRoadFlag;
            set
            {
                if (trainingRoadFlag == value)
                    return;
                trainingRoadFlag = value;
                MarkPropertyAsDirty(nameof(TrainingRoadFlag));
            }
        }

        uint trainingRoadEnd;

        [Data]
        public uint TrainingRoadEnd
        {
            get => trainingRoadEnd;
            set
            {
                if (trainingRoadEnd == value)
                    return;
                trainingRoadEnd = value;
                MarkPropertyAsDirty(nameof(TrainingRoadEnd));
            }
        }

        byte trainingRoadDirection;

        [Data]
        public byte TrainingRoadDirection
        {
            get => trainingRoadDirection;
            set
            {
                if (trainingRoadDirection == value)
                    return;
                trainingRoadDirection = value;
                MarkPropertyAsDirty(nameof(TrainingRoadDirection));
            }
        }

        byte carrierWalkRemainder;

        [Data]
        public byte CarrierWalkRemainder
        {
            get => carrierWalkRemainder;
            set
            {
                if (carrierWalkRemainder == value)
                    return;
                carrierWalkRemainder = value;
                MarkPropertyAsDirty(nameof(CarrierWalkRemainder));
            }
        }

        /// <summary>
        /// Type of this building
        /// </summary>
        [Data]
        public Serf.Type Type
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

        /// <summary>
        /// Current animation index
        /// </summary>
        [Data]
        public byte Animation
        {
            get => animation;
            set
            {
                if (animation != value)
                {
                    animation = value;
                    MarkPropertyAsDirty(nameof(Animation));
                }
            }
        }

        /// <summary>
        /// Current animation counter
        /// </summary>
        [Data]
        public int Counter
        {
            get => counter;
            set
            {
                if (counter != value)
                {
                    counter = value;
                    MarkPropertyAsDirty(nameof(Counter));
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
        /// Current tick
        /// </summary>
        [Data]
        public word Tick
        {
            get => tick;
            set
            {
                if (tick != value)
                {
                    tick = value;
                    MarkPropertyAsDirty(nameof(Tick));
                }
            }
        }

        [Data]
        public SerfStateFlags Flags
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

        [Data]
        public byte StateIndex
        {
            get => stateIndex;
            set
            {
                if (stateIndex != value)
                {
                    stateIndex = value;
                    MarkPropertyAsDirty(nameof(StateIndex));
                }
            }
        }

        public Serf.State State
        {
            get => (Serf.State)StateIndex;
            set => StateIndex = (byte)value;
        }

        public bool PlayingSfx
        {
            get => Flags.HasFlag(SerfStateFlags.PlayingSfx);
            set
            {
                if (value)
                    Flags |= SerfStateFlags.PlayingSfx;
                else
                    Flags &= ~SerfStateFlags.PlayingSfx;
            }
        }
    }
}
