/*
 * AI.cs - Character AI logic
 *
 * Copyright (C) 2018-2020  Robert Schneckenhaus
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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal
{
    using MapPos = UInt32;

    abstract class AIState
    {
        readonly AI.State state = AI.State.None;
        public bool Killed { get; protected set; } = false;
        public AIState NextState { get; protected set; } = null;
        public int Delay { get; set; } = 0;

        protected AIState(AI.State state)
        {
            this.state = state;
        }

        public abstract void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick);

        public virtual void Kill(AI ai)
        {
            ai.PopState();
            Killed = true;
        }

        public void GoToState(AI ai, AI.State state, object param = null)
        {
            if (state != AI.State.Idle)
                NextState = ai.CreateState(state, param);

            Kill(ai);
        }

        public static AIState Read(Game game, AI ai, string name, SaveReaderText reader)
        {
            var type = reader.Value($"{name}.type").ReadEnum<AI.State>();

            if (type == AI.State.None)
                return null;

            // A saved queue can contain a removed crafting order or workshop.
            // Preserve any valid follow-up, including nested queued actions.
            if (type == AI.State.CraftTool || (type == AI.State.BuildBuilding &&
                !Building.IsAvailable(reader.Value($"{name}.building_type").ReadBuilding())))
                return Read(game, ai, $"{name}.next_state", reader);

            var state = ai.CreateState(type);

            state.ReadFrom(game, ai, name, reader);

            return state;
        }

        protected virtual void ReadFrom(Game game, AI ai, string name, SaveReaderText reader)
        {
            // Note: The type is read in the static Read function

            Killed = reader.Value($"{name}.killed").ReadBool();
            NextState = Read(game, ai, $"{name}.next_state", reader);
            Delay = reader.Value($"{name}.delay").ReadInt();
        }

        public virtual void WriteTo(string name, SaveWriterText writer)
        {
            writer.Value($"{name}.type").Write(state);
            writer.Value($"{name}.killed").Write(Killed);

            if (NextState == null)
                writer.Value($"{name}.next_state.type").Write(AI.State.None);
            else
                NextState.WriteTo($"{name}.next_state", writer);

            writer.Value($"{name}.delay").Write(Delay);
        }
    }

    abstract class ResetableAIState : AIState
    {
        protected ResetableAIState(AI.State state)
            : base(state)
        {

        }

        public void Reset()
        {
            Killed = false;
        }
    }

    // TODO: The AI should not try to build a fisher when there is no water. Instead it must switch to a different food resource.

    /// <summary>
    /// Note: The ai will not be the same as in the original game.
    /// But it will reflect some of the ai character descriptions.
    /// The plan is to add some new ai characters with better ai.
    /// 
    /// Maybe the campaign will be extended for this sake as well.
    /// </summary>
    internal class AI
    {
        public enum State
        {
            None = -1,
            Idle,
            ChooseCastleLocation,
            CastleBuilt,
            BuildBuilding,
            LinkBuilding,
            LinkDisconnectedFlags,
            CheckNeededBuilding,
            CraftWeapons,
            CraftTool, // Reserved for legacy save files only.
            FindMinerals,
            AdjustSettings,
            Attack,
            AvoidCongestion,
            DestroyUselessBuildings
        }

        public enum AttackTarget
        {
            Random,
            SmallMilitary,
            FoodProduction,
            MaterialProduction, // planks and stones
            Mines,
            WeaponProduction,
            Stocks
        }

        public enum PrimaryAttackPlayerCriteria
        {
            Any,
            Human,
            AI
        }

        public enum SecondaryAttackPlayerCriteria
        {
            Random,
            Weakest, // military
            Worst, // all statistics
            WorstProtected // least military building occupation
        }

        readonly Player player = null;
        readonly PlayerInfo playerInfo = null;
        // The AI save already stores a character separately from the player's portrait.
        internal PlayerFace Character => playerInfo.Strategy;
        internal bool SiegePlanner => Character == PlayerFace.TribockFan &&
            player.Game.TrebuchetUnlocked && !player.Game.IsTribockLesson && CanAttack;
        internal int SiegeStocks => playerInfo.Intelligence >= 34 ? 3 : playerInfo.Intelligence >= 22 ? 2 : 1;
        internal bool EarlySiegeMission => SiegePlanner && player.Game.GameTypeValue == (int)Game.GameType.Mission &&
            player.Game.MissionLevel == GameInfo.StoneRingLevel;
        readonly Stack<AIState> states = new Stack<AIState>();
        ushort? lastTick;
        long lastUpdate = 0;
        internal long GameTime { get; private set; } = 0;
        Random random;
        long nextHardTimeCheck = 0;
        bool lastHardTime = true;

        // Special AI values
        public bool CanAttack { get; protected set; } = true;
        public bool CanExpand { get; protected set; } = true;
        public int MaxMilitaryBuildings { get; protected set; } = -1;

        internal struct MineralSpot
        {
            public uint Position;
            public bool Large;
        }

        // Players on the same map share discovered deposits.
        internal sealed class MineralMemory
        {
            internal Dictionary<Map.Minerals, List<MineralSpot>> Spots { get; } = new();

            public MineralMemory()
            {
                for (int i = 1; i <= 4; ++i)
                    Spots.Add((Map.Minerals)i, new List<MineralSpot>());
            }

            internal void Memorize(MapPos position, Map.Minerals mineral, bool large)
            {
                Spots[mineral].Add(new MineralSpot { Position = position, Large = large });
            }

            internal IEnumerable<MapPos> Get(Map.Minerals mineral, bool large)
            {
                return Spots[mineral].Where(spot => !large || spot.Large).Select(spot => spot.Position);
            }
        }

        /// <summary>
        /// General smartness to make better decisions then other characters.
        /// </summary>
        public int Smartness { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How aggressive (2 = very aggressive)
        /// </summary>
        public int Aggressivity { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// Prefering rushing (2 = rushes very often)
        /// </summary>
        public int RushAffinity { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How skilled in fights (2 = skilled fighter)
        /// </summary>
        public int MilitarySkill { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus on military (2 = high focus)
        /// </summary>
        public int MilitaryFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus on expanding (2 = aggressive expansion)
        /// </summary>
        public int ExpandFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus on defending (2 = build many military buildings to protect important buildings and keep as many knights there as possible)
        /// </summary>
        public int DefendFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus at having much buildings
        /// </summary>
        public int BuildingFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus at having much gold
        /// </summary>
        public int GoldFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus at having much coal and iron
        /// </summary>
        public int SteelFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus at having much food
        /// </summary>
        public int FoodFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// How much focus at having much construction materials
        /// </summary>
        public int ConstructionMaterialFocus { get; private set; } = 0; // 0 - 2
        /// <summary>
        /// The ai will try to gather prioritized food if possible
        /// </summary>
        readonly int[] foodSourcePriorities = new int[3]; // 0 - 2 for fish, bread and meat
        /// <summary>
        /// The ai will try to build prioritized military buildings if possible
        /// </summary>
        readonly int[] militaryBuildingPriorities = new int[3]; // 0 - 2 for hut, tower and fortress
        readonly int[] minPlanksForMilitaryBuildings = new int[2]; // minimum free planks for tower and fortress
        readonly int[] minStonesForMilitaryBuildings = new int[2]; // minimum free stones for tower and fortress
        /// <summary>
        /// The ai may prioritize specific targets when attacking
        /// </summary>
        public AttackTarget PrioritizedAttackTarget { get; private set; } = AttackTarget.Random;
        /// <summary>
        /// The ai may prioritize specific targets when attacking
        /// </summary>
        public AttackTarget SecondPrioritizedAttackTarget { get; private set; } = AttackTarget.Random;
        /// <summary>
        /// The ai may prioritize specific players when attacking
        /// </summary>
        public PrimaryAttackPlayerCriteria PrimaryPrioritizedPlayerCriteria { get; private set; } = PrimaryAttackPlayerCriteria.Any;
        /// <summary>
        /// The ai may prioritize specific players when attacking
        /// </summary>
        public SecondaryAttackPlayerCriteria SecondaryPrioritizedPlayerCriteria { get; private set; } = SecondaryAttackPlayerCriteria.Random;

        /// <summary>
        /// Priorities can be 0, 1 or 2 (each value can only be used once).
        /// </summary>
        /// <param name="food">0: fish, 1: bread, 2: meat</param>
        /// <returns></returns>
        public int GetFoodSourcePriority(int food)
        {
            return foodSourcePriorities[food];
        }
        /// <summary>
        /// Priority 2 means 60%, 1 means 30% and 0 means 10%.
        /// </summary>
        /// <param name="food">0: fish, 1: bread, 2: meat</param>
        /// <returns></returns>
        public int GetFoodSourcePriorityInPercentage(int food)
        {
            int priority = GetFoodSourcePriority(food);

            if (priority == 0)
                return 10;

            return priority * 30;
        }

        /// <summary>
        /// Priority 2 means 60%, 1 means 30% and 0 means 10%.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        public int GetMilitaryBuildingPercentage(Building.Type type)
        {
            int index;

            switch (type)
            {
                default:
                    return 0;
                case Building.Type.Hut:
                    index = 0;
                    break;
                case Building.Type.Tower:
                    index = 1;
                    break;
                case Building.Type.Fortress:
                    index = 2;
                    break;
            }

            if (militaryBuildingPriorities[index] == 0)
                return 10;

            return militaryBuildingPriorities[index] * 30;
        }

        // Mission switch (Mission.cs RivalRules): how the limit counts. Every hut, tower and
        // fortress of the realm, finished or under construction; the castle does not count.
        internal int MilitaryBuildingCount => player.Game.GetPlayerBuildings(player).Count(building => building.IsMilitary(false));

        // Whether one more military building is allowed. Asked when the order is decided
        // and again when the building is placed (AIStateBuildBuilding), because a queued
        // order may wait through a site search while other decisions add to the count.
        // Without a limit (MaxMilitaryBuildings < 0) nothing is counted.
        internal bool BelowMilitaryLimit => MaxMilitaryBuildings < 0 || MilitaryBuildingCount < MaxMilitaryBuildings;

        // The usual 10–30 huts before the first tower would put the campaign
        // builders' preferred defences beyond their own expansion limits.
        internal void ApplyCampaignDefences(ref uint hutsPerTower, ref uint hutsPerFortress)
        {
            if (player.Game.RulesV55 && Character == PlayerFace.Rasparuk)
                hutsPerTower = 4;
            if (player.Index == 0 || !player.Game.HasMissionGoals) return;
            (hutsPerTower, hutsPerFortress) = Character switch
            {
                PlayerFace.Balduin => (4u, 4u),
                PlayerFace.LadyAmalie => (4u, 8u),
                PlayerFace.KumpyOnefinger => (5u, 7u),
                PlayerFace.Kallina => (6u, 12u),
                PlayerFace.Rasparuk => (2u, 9u),
                PlayerFace.CountAldaba => (4u, 10u),
                PlayerFace.KingRolph => (3u, 4u),
                PlayerFace.HomenDoublehorn => (3u, 12u),
                _ => (hutsPerTower, hutsPerFortress)
            };
        }

        public bool CanBuildMilitaryBuilding(Building.Type type)
        {
            if (!CanExpand)
                return false;

            if (player.Game.RulesV55 && Character == PlayerFace.Rasparuk && type == Building.Type.Tower &&
                player.GetTotalBuildingCount(type) == 0)
                return HasResourcesForBuilding(type, sparePlanks: 6, spareStones: 4);

            return type switch
            {
                Building.Type.Hut => true,
                Building.Type.Tower => player.Game.GetResourceAmountInInventories(player, Resource.Type.Plank) >= minPlanksForMilitaryBuildings[0] &&
                    player.Game.GetResourceAmountInInventories(player, Resource.Type.Stone) >= minStonesForMilitaryBuildings[0],
                Building.Type.Fortress => player.Game.GetResourceAmountInInventories(player, Resource.Type.Plank) >= minPlanksForMilitaryBuildings[1] &&
                    player.Game.GetResourceAmountInInventories(player, Resource.Type.Stone) >= minStonesForMilitaryBuildings[1],
                _ => false,
            };
        }

        /* Military Focus
         * 
         * - Focuses on getting coal and iron
         * - Focuses on crafting weapons and shields
         * - High knight production
         * - Many military buildings
         */

        /* Military Skill
         * 
         * - Will protect important buildings with some military buildings
         * - Will have enough knights where needed
         * - Will try to attack strategic spots of the enemy
         * - Prefers attacking spots of the enemy that are able to capture
         */

        public AI(Player player, PlayerInfo playerInfo)
        {
            this.player = player;
            this.playerInfo = playerInfo;
            var game = player.Game;
            random = game.UseDeterministicAI
                ? new Random(game.AIRandomInt(), game.AIRandomInt(), (ushort)(game.AIRandomInt() | 1))
                : new Random(Guid.NewGuid().ToString());

            Init();
        }

        void Init()
        {
            // Default values
            Smartness = 0;
            Aggressivity = 0;
            MilitarySkill = 0;
            MilitaryFocus = 0;
            ExpandFocus = 0;
            DefendFocus = 0;
            BuildingFocus = 0;
            GoldFocus = 0;
            SteelFocus = 0;
            FoodFocus = 0;
            ConstructionMaterialFocus = 0;
            foodSourcePriorities[0] = 2; // fish
            foodSourcePriorities[1] = 1; // bread
            foodSourcePriorities[2] = 0; // meat
            militaryBuildingPriorities[0] = 2; // hut
            militaryBuildingPriorities[1] = 1; // tower
            militaryBuildingPriorities[2] = 0; // fortress
            minPlanksForMilitaryBuildings[0] = 20; // tower
            minPlanksForMilitaryBuildings[1] = 30; // fortress
            minStonesForMilitaryBuildings[0] = 12; // tower
            minStonesForMilitaryBuildings[1] = 18; // fortress

            switch (Character)
            {
                case PlayerFace.TribockFan:
                    // Use the ordinary balanced strategy when engines are disabled.
                    if (!player.Game.TrebuchetUnlocked) goto case PlayerFace.None;
                    Smartness = MilitarySkill = Aggressivity = ExpandFocus = 1;
                    ConstructionMaterialFocus = 1;
                    SteelFocus = 1;
                    break;
                case PlayerFace.None:
                    // A balanced opponent can man the border and still send attackers.
                    MilitarySkill = 1;
                    Aggressivity = 1;
                    ExpandFocus = 1;
                    break;
                case PlayerFace.LadyAmalie:
                    foodSourcePriorities[0] = 0; // fish
                    foodSourcePriorities[1] = 2; // bread
                    foodSourcePriorities[2] = 1; // meat
                    FoodFocus = 1;
                    PrimaryPrioritizedPlayerCriteria = PrimaryAttackPlayerCriteria.AI;
                    break;
                case PlayerFace.KumpyOnefinger:
                    GoldFocus = 2;
                    break;
                case PlayerFace.Balduin:
                    DefendFocus = 2;
                    foodSourcePriorities[0] = 0; // fish
                    foodSourcePriorities[1] = 1; // bread
                    foodSourcePriorities[2] = 2; // meat
                    militaryBuildingPriorities[0] = 0; // hut
                    militaryBuildingPriorities[1] = 1; // tower
                    militaryBuildingPriorities[2] = 2; // fortress
                    minPlanksForMilitaryBuildings[0] = 12; // tower
                    minPlanksForMilitaryBuildings[1] = 15; // fortress
                    minStonesForMilitaryBuildings[0] = 8; // tower
                    minStonesForMilitaryBuildings[1] = 12; // fortress
                    break;
                case PlayerFace.Frollin:
                    Aggressivity = 1;
                    ExpandFocus = 2;
                    break;
                case PlayerFace.Kallina:
                    Smartness = 1;
                    Aggressivity = 1;
                    ExpandFocus = 1;
                    MilitarySkill = 2;
                    PrioritizedAttackTarget = AttackTarget.FoodProduction;
                    SecondaryPrioritizedPlayerCriteria = SecondaryAttackPlayerCriteria.Worst;
                    break;
                case PlayerFace.Rasparuk:
                    Smartness = 1;
                    Aggressivity = 1;
                    GoldFocus = 1;
                    SteelFocus = 1;
                    ConstructionMaterialFocus = 2;
                    MilitarySkill = 2;
                    DefendFocus = 1;
                    BuildingFocus = 2;
                    FoodFocus = 1;
                    militaryBuildingPriorities[0] = 1; // hut
                    militaryBuildingPriorities[1] = 2; // tower
                    militaryBuildingPriorities[2] = 0; // fortress
                    PrioritizedAttackTarget = AttackTarget.SmallMilitary;
                    SecondaryPrioritizedPlayerCriteria = SecondaryAttackPlayerCriteria.Weakest;
                    break;
                case PlayerFace.CountAldaba:
                    Smartness = 1;
                    Aggressivity = 2;
                    MilitarySkill = 2;
                    MilitaryFocus = 1;
                    ExpandFocus = 1;
                    DefendFocus = 1;
                    GoldFocus = 1;
                    SteelFocus = 1;
                    militaryBuildingPriorities[0] = 1; // hut
                    militaryBuildingPriorities[1] = 2; // tower
                    militaryBuildingPriorities[2] = 0; // fortress
                    foodSourcePriorities[0] = 1; // fish
                    foodSourcePriorities[1] = 2; // bread
                    foodSourcePriorities[2] = 0; // meat
                    PrioritizedAttackTarget = AttackTarget.Stocks;
                    SecondPrioritizedAttackTarget = AttackTarget.SmallMilitary;
                    SecondaryPrioritizedPlayerCriteria = SecondaryAttackPlayerCriteria.Weakest;
                    break;
                case PlayerFace.KingRolph:
                    Smartness = 2;
                    Aggressivity = 2;
                    MilitarySkill = 2;
                    MilitaryFocus = 2;
                    ExpandFocus = 1;
                    DefendFocus = 1;
                    BuildingFocus = 1;
                    GoldFocus = 1;
                    SteelFocus = 1;
                    FoodFocus = 1;
                    ConstructionMaterialFocus = 1;
                    militaryBuildingPriorities[0] = 0; // hut
                    militaryBuildingPriorities[1] = 1; // tower
                    militaryBuildingPriorities[2] = 2; // fortress
                    foodSourcePriorities[0] = 0; // fish
                    foodSourcePriorities[1] = 1; // bread
                    foodSourcePriorities[2] = 2; // meat
                    PrioritizedAttackTarget = AttackTarget.MaterialProduction;
                    SecondPrioritizedAttackTarget = AttackTarget.SmallMilitary;
                    SecondaryPrioritizedPlayerCriteria = SecondaryAttackPlayerCriteria.WorstProtected;
                    break;
                case PlayerFace.HomenDoublehorn:
                    Smartness = 2;
                    Aggressivity = 2;
                    RushAffinity = 1;
                    MilitarySkill = 2;
                    MilitaryFocus = 2;
                    ExpandFocus = 2;
                    BuildingFocus = 1;
                    GoldFocus = 2;
                    SteelFocus = 2;
                    FoodFocus = 1;
                    militaryBuildingPriorities[0] = 1; // hut
                    militaryBuildingPriorities[1] = 2; // tower
                    militaryBuildingPriorities[2] = 0; // fortress
                    minPlanksForMilitaryBuildings[0] = 10; // tower
                    minPlanksForMilitaryBuildings[1] = 25; // fortress
                    minStonesForMilitaryBuildings[0] = 8; // tower
                    minStonesForMilitaryBuildings[1] = 15; // fortress
                    foodSourcePriorities[0] = 2; // fish
                    foodSourcePriorities[1] = 0; // bread
                    foodSourcePriorities[2] = 1; // meat
                    PrioritizedAttackTarget = AttackTarget.Stocks;
                    SecondPrioritizedAttackTarget = AttackTarget.SmallMilitary;
                    SecondaryPrioritizedPlayerCriteria = SecondaryAttackPlayerCriteria.WorstProtected;
                    break;
                case PlayerFace.Sollok:
                    Smartness = 2;
                    Aggressivity = 2;
                    RushAffinity = 2;
                    MilitarySkill = 2;
                    MilitaryFocus = 2;
                    ExpandFocus = 2;
                    BuildingFocus = 2;
                    GoldFocus = 2;
                    SteelFocus = 2;
                    FoodFocus = 1;
                    ConstructionMaterialFocus = 2;
                    PrioritizedAttackTarget = AttackTarget.MaterialProduction;
                    SecondPrioritizedAttackTarget = AttackTarget.WeaponProduction;
                    SecondaryPrioritizedPlayerCriteria = SecondaryAttackPlayerCriteria.WorstProtected;
                    break;
                case PlayerFace.Enemy:
                    Smartness = 2;
                    Aggressivity = 2;
                    RushAffinity = 1;
                    MilitarySkill = 2;
                    MilitaryFocus = 2;
                    ExpandFocus = 2;
                    DefendFocus = 1;
                    BuildingFocus = 2;
                    GoldFocus = 2;
                    SteelFocus = 2;
                    FoodFocus = 2;
                    ConstructionMaterialFocus = 2;
                    foodSourcePriorities[0] = 1; // fish
                    foodSourcePriorities[1] = 2; // bread
                    foodSourcePriorities[2] = 0; // meat
                    militaryBuildingPriorities[0] = 0; // hut
                    militaryBuildingPriorities[1] = 2; // tower
                    militaryBuildingPriorities[2] = 1; // fortress
                    minPlanksForMilitaryBuildings[0] = 20; // tower
                    minPlanksForMilitaryBuildings[1] = 30; // fortress
                    minStonesForMilitaryBuildings[0] = 15; // tower
                    minStonesForMilitaryBuildings[1] = 22; // fortress
                    PrioritizedAttackTarget = AttackTarget.Mines;
                    SecondPrioritizedAttackTarget = AttackTarget.MaterialProduction;
                    PrimaryPrioritizedPlayerCriteria = PrimaryAttackPlayerCriteria.Human;
                    SecondaryPrioritizedPlayerCriteria = SecondaryAttackPlayerCriteria.WorstProtected;
                    break;
                default:
                    break;
            }

            if (player.Index == 0 || !player.Game.HasMissionGoals) return;
            switch (Character)
            {
                case PlayerFace.Frollin:
                    PrioritizedAttackTarget = AttackTarget.SmallMilitary;
                    SecondPrioritizedAttackTarget = AttackTarget.MaterialProduction;
                    break;
                case PlayerFace.Kallina:
                    SecondPrioritizedAttackTarget = AttackTarget.Mines;
                    break;
                case PlayerFace.Rasparuk:
                    SecondPrioritizedAttackTarget = AttackTarget.FoodProduction;
                    break;
                case PlayerFace.CountAldaba:
                    SecondPrioritizedAttackTarget = AttackTarget.FoodProduction;
                    break;
                case PlayerFace.KingRolph:
                    SecondPrioritizedAttackTarget = AttackTarget.WeaponProduction;
                    break;
                case PlayerFace.HomenDoublehorn:
                    PrioritizedAttackTarget = AttackTarget.Mines;
                    break;
                case PlayerFace.Sollok:
                    // Keep the quick assault, with cheap outposts instead of towers.
                    minPlanksForMilitaryBuildings[0] = 28;
                    minStonesForMilitaryBuildings[0] = 20;
                    break;
            }
            if (player.Game.Project is { } project && player.Index == 1)
                SecondPrioritizedAttackTarget = project.RivalTarget;
        }

        /// <summary>
        /// This is called if an enemy is in range to attack the castle.
        /// </summary>
        /// <param name="lastChance">If only the castle and a few buildings remain. Only set for better ai characters.</param>
        public void PrepareForDefendingCastle(bool lastChance)
        {
            // Order all knights to castle
            // - Set maximum knights of military buildings to minimum
            // - Order knights back to castle

            // If lastChance use drastic methods like burning down military buildings
            if (lastChance)
            {
                // Burn down all military buildings to free knights
            }
        }

        public void PrepareFights(bool quick)
        {
            // Set maximum knights of military buildings to maximum

            if (!quick)
            {
                // If bad knights are in military buildings and there are better
                // ones in inventories, then swap with better ones -> cycle knights
            }
        }

        public void HandleEmptyMine(uint mineIndex)
        {
            var mine = player.Game.GetBuilding(mineIndex);

            // The mineral spots in the area of the mine are mined out.
            if (mine != null)
                ForgetMineralSpots(player.Game.Map, mine.Position);

            PushState(CreateState(State.DestroyUselessBuildings, mineIndex));
        }

        void ForgetMineralSpots(Map map, MapPos minePosition)
        {
            foreach (var spots in player.Game.AIMineralMemory.Spots.Values)
                spots.RemoveAll(spot => map.Distance(spot.Position, minePosition) <= MineRadius);
        }

        // Mines take the minerals from the 32 positions around them (radius 3).
        internal const int MineRadius = 3;
        const uint MineAreaPositions = 32;
        // Below this amount in the inventories a missing mine is a problem.
        const uint MissingMineralStock = 20;

        /// <summary>
        /// Smart AIs know where the minerals are on the map (they cheat a bit).
        /// </summary>
        internal bool KnowsMinerals => Smartness >= 1 || playerInfo.Intelligence >= 30;

        /// <summary>
        /// Coal or iron if there is no mine for it and nearly nothing left in the inventories.
        /// Without both there is no steel and therefore no weapons for new knights, so
        /// finding them has priority.
        /// </summary>
        internal Map.Minerals GetMissingMineral(Game game)
        {
            uint iron = game.GetResourceAmountInInventories(player, Resource.Type.IronOre);
            uint coal = game.GetResourceAmountInInventories(player, Resource.Type.Coal);
            bool missingIron = player.GetTotalBuildingCount(Building.Type.IronMine) == 0 && iron < MissingMineralStock;
            bool missingCoal = player.GetTotalBuildingCount(Building.Type.CoalMine) == 0 && coal < MissingMineralStock;

            if (missingIron && missingCoal)
                return iron <= coal ? Map.Minerals.Iron : Map.Minerals.Coal;
            if (missingIron)
                return Map.Minerals.Iron;
            if (missingCoal)
                return Map.Minerals.Coal;

            uint needed = game.RemainingProduction(player.Index, "GoldBar");
            if (needed > 0 &&
                player.GetTotalBuildingCount(Building.Type.GoldMine) == 0 &&
                game.GetResourceAmountInInventories(player, Resource.Type.GoldOre) < needed)
                return Map.Minerals.Gold;

            return Map.Minerals.None;
        }

        /// <summary>
        /// The amount of the mineral which a mine at the given position could mine.
        /// </summary>
        internal static uint GetMineralAmountForMine(Map map, MapPos position, Map.Minerals mineral)
        {
            uint amount = 0;

            for (uint i = 0; i < MineAreaPositions; ++i)
            {
                var minePosition = map.PositionAddSpirally(position, i);

                if (map.GetResourceType(minePosition) == mineral)
                    amount += map.GetResourceAmount(minePosition);
            }

            return amount;
        }

        /// <summary>
        /// Checks if the mineral can be found in the own territory. Smart AIs know it,
        /// the others only know the spots their geologists have found.
        /// </summary>
        internal bool HasMineralInTerritory(Game game, Map.Minerals mineral)
        {
            var map = game.Map;

            if (KnowsMinerals)
            {
                return map.FindFirstInTerritory(player.Index, (Map m, MapPos position) => new Map.FindData()
                {
                    Success = m.GetResourceType(position) == mineral && m.GetResourceAmount(position) != 0
                }) != null;
            }

            return game.AIMineralMemory.Get(mineral, false).Any(spot => map.HasOwner(spot) && map.GetOwner(spot) == player.Index);
        }

        List<MapPos> mineralTargets = null;
        Map.Minerals mineralTargetsMineral = Map.Minerals.None;
        long mineralTargetsTime = 0;

        /// <summary>
        /// Positions outside of any territory to expand to for the mineral. Smart AIs
        /// know where the mineral is, the others look for mountains.
        /// </summary>
        internal IReadOnlyList<MapPos> GetMineralTargets(Game game, Map.Minerals mineral)
        {
            if (mineralTargets == null || mineralTargetsMineral != mineral || GameTime - mineralTargetsTime > 2 * Global.TICKS_PER_MIN)
            {
                var map = game.Map;
                bool knowsMinerals = KnowsMinerals;
                // Huts never reach another island.
                int home = SeaStrategy.Sails(game) ? SeaStrategy.HomeIsle(player) : -1;

                mineralTargets ??= new List<MapPos>();
                mineralTargets.Clear();

                foreach (var position in map.Geometry)
                {
                    if (map.HasOwner(position) || home >= 0 && map.IsleAt(position) != home)
                        continue;

                    if (knowsMinerals)
                    {
                        if (map.GetResourceType(position) == mineral && map.GetResourceAmount(position) != 0)
                            mineralTargets.Add(position);
                    }
                    else if (map.TypeUp(position) >= Map.Terrain.Tundra0 && map.TypeUp(position) <= Map.Terrain.Tundra2)
                    {
                        mineralTargets.Add(position);
                    }
                }

                mineralTargetsMineral = mineral;
                mineralTargetsTime = GameTime;
            }

            return mineralTargets;
        }

        static bool CheckLinkedBuildings(Building.Type type1, Building.Type type2, uint distance)
        {
            if (distance < 6 && type2 == Building.Type.Castle)
                return true; // prioritize a nearby castle

            switch (type1)
            {
                case Building.Type.Baker:
                    return type2 == Building.Type.Mill;
                case Building.Type.Butcher:
                    return type2 == Building.Type.PigFarm;
                case Building.Type.Castle:
                    return type2 == Building.Type.WeaponSmith || type2 == Building.Type.GoldSmelter;
                case Building.Type.CoalMine:
                    return type2 == Building.Type.WeaponSmith || type2 == Building.Type.SteelSmelter || type2 == Building.Type.GoldSmelter;
                case Building.Type.Farm:
                    return type2 == Building.Type.Mill || type2 == Building.Type.PigFarm;
                case Building.Type.GoldMine:
                    return type2 == Building.Type.GoldSmelter;
                case Building.Type.GoldSmelter:
                    return type2 == Building.Type.GoldMine || type2 == Building.Type.CoalMine || type2 == Building.Type.Stock || type2 == Building.Type.Castle;
                case Building.Type.IronMine:
                    return type2 == Building.Type.SteelSmelter;
                case Building.Type.Lumberjack:
                    return type2 == Building.Type.Sawmill;
                case Building.Type.Mill:
                case Building.Type.PigFarm:
                    return type2 == Building.Type.Farm;
                case Building.Type.Sawmill:
                    return type2 == Building.Type.Lumberjack;
                case Building.Type.SteelSmelter:
                    return type2 == Building.Type.CoalMine || type2 == Building.Type.IronMine || type2 == Building.Type.WeaponSmith;
                case Building.Type.Stock:
                    return type2 == Building.Type.WeaponSmith || type2 == Building.Type.GoldSmelter;
                case Building.Type.WeaponSmith:
                    return type2 == Building.Type.CoalMine || type2 == Building.Type.SteelSmelter || type2 == Building.Type.Stock || type2 == Building.Type.Castle;
            }

            return false;
        }

        Map.FindData FindFlag(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.HasFlag(position),
                Data = position
            };
        }

        Map.FindData FindPath(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.Paths(position) != 0,
                Data = position
            };
        }

        bool BuildingNeedsInventoryResIn(Building.Type type)
        {
            switch (type)
            {
                case Building.Type.Forester:
                case Building.Type.Fortress:
                case Building.Type.Hut:
                case Building.Type.None:
                case Building.Type.Stock:
                case Building.Type.Tower:
                    return false;
                default:
                    return true;
            }
        }

        bool BuildingNeedsInventoryResOut(Building.Type type)
        {
            switch (type)
            {
                case Building.Type.CoalMine:
                case Building.Type.Farm:
                case Building.Type.Fisher:
                case Building.Type.Forester:
                case Building.Type.Fortress:
                case Building.Type.GoldMine:
                case Building.Type.Hut:
                case Building.Type.IronMine:
                case Building.Type.Lumberjack:
                case Building.Type.None:
                case Building.Type.Stock:
                case Building.Type.Stonecutter:
                case Building.Type.StoneMine:
                case Building.Type.Tower:
                    return false;
                default:
                    return true;
            }
        }

        internal bool CanLinkFlag(uint flagPosition, bool noWater = true)
        {
            var map = player.Game.Map;
            // Note: For now this only checks flags in a search range of 9
            var flags = map.FindInArea(flagPosition, 9, FindFlag, 2);

            foreach (var flag in flags)
            {
                var road = Pathfinder.FindShortestPath(map, flagPosition, (uint)flag, maxLength: 15, landOnly: noWater);

                if (road.Valid)
                    return true;
            }

            return noWater && player.Game.BridgePlanning &&
                AIStates.AIBridge.Find(this, player.Game, player, flagPosition, LinkRoutes(Building.Type.None)).HasValue;
        }

        const int BuildingRoadRange = 9;

        internal bool CanLinkBuildingSite(MapPos site, Building.Type type,
            Flag.InventoryRoutes searches = null)
        {
            var game = player.Game;
            var map = game.Map;
            var flagPosition = map.MoveDownRight(site);
            searches ??= LinkRoutes(type);
            var existingFlag = game.GetFlagAtPosition(flagPosition);
            if (existingFlag != null && searches.Cost(existingFlag) != uint.MaxValue)
                return true;

            foreach (MapPos position in map.FindInArea(flagPosition, BuildingRoadRange, FindFlag, 2))
            {
                var target = game.GetFlagAtPosition(position);
                if (target == null || WasRoadDemolished(flagPosition, position) ||
                    searches.Cost(target) == uint.MaxValue)
                    continue;

                if (FindLinkRoad(map, flagPosition, position, BuildingRoadRange, false, site) != null)
                    return true;
            }

            return AIStates.AIBridge.Find(this, game, player, flagPosition, searches).HasValue;
        }

        internal Flag.InventoryRoutes LinkRoutes(Building.Type type, bool allowWater = false) =>
            new(player.Game, player, BuildingNeedsInventoryResIn(type), BuildingNeedsInventoryResOut(type),
                !allowWater || type != Building.Type.None);

        static Road FindLinkRoad(Map map, MapPos from, MapPos to, int maxLength, bool allowWater, MapPos? buildingSite = null)
        {
            var road = Pathfinder.FindShortestPath(map, from, to, maxLength: maxLength,
                blockedPosition: buildingSite, landOnly: !allowWater);
            return road.Valid ? road : null;
        }

        // A direct link between complementary workplaces is worth roughly
        // three flat segments. Always compare the same signed score.
        internal static long LinkScore(uint inventoryCost, uint roadCost, bool preferred) =>
            (long)inventoryCost + roadCost - (preferred ? 750 : 0);

        /// <summary>
        /// Links the flag to the road system.
        /// </summary>
        /// <param name="flag">The flag to link</param>
        /// <param name="maxLength">Build only if the best connection length is at max this</param>
        /// <param name="allowWater">If true the connection could be a water path</param>
        internal bool LinkFlag(Flag flag, int maxLength = BuildingRoadRange, bool allowWater = false)
        {
            if (maxLength < 2)
                return false;

            Road bestRoad = null;
            long bestScore = long.MaxValue;
            var game = player.Game;
            var buildingType = flag.HasBuilding ? flag.Building.BuildingType : Building.Type.None;
            allowWater &= buildingType == Building.Type.None;
            var searches = LinkRoutes(buildingType, allowWater);

            var flags = (maxLength < 10)
                ? game.Map.FindInArea(flag.Position, maxLength, FindFlag, 2).Select(position => game.GetFlagAtPosition((MapPos)position))
                : game.GetPlayerFlags(player).ToList();

            foreach (var otherFlag in flags)
            {
                if (otherFlag == null || flag.Position == otherFlag.Position)
                    continue; // not link to self

                if (flag.HasDirectConnectionTo(otherFlag)) // TODO: maybe let this happen in special cases later
                    continue; // not link if already linked

                if (WasRoadDemolished(flag.Position, otherFlag.Position))
                    continue; // the road was demolished to avoid congestion

                int distance = game.Map.Distance(flag.Position, otherFlag.Position);

                if (distance > maxLength) // too far away
                    continue;

                uint flagCost = searches.Cost(otherFlag);

                if (flagCost == uint.MaxValue)
                    continue; // flag has no connection to an inventory

                var road = FindLinkRoad(game.Map, flag.Position, otherFlag.Position, maxLength, allowWater);
                if (road != null)
                {
                    bool preferred = buildingType != Building.Type.None && otherFlag.HasBuilding &&
                        CheckLinkedBuildings(buildingType, otherFlag.Building.BuildingType, road.Length);
                    long score = LinkScore(flagCost, road.Cost, preferred);
                    if (score < bestScore)
                    {
                        bestRoad = road;
                        bestScore = score;
                    }
                }
            }

            if (game.BridgePlanning && !allowWater && maxLength >= BuildingRoadRange &&
                buildingType != Building.Type.None && !flag.HasInventory() && searches.Cost(flag) == uint.MaxValue &&
                AIStates.AIBridge.Find(this, game, player, flag.Position, searches, bestScore) is { } bridge &&
                bridge.Build(game, player))
                return true;

            if (bestRoad == null)
            {
                // Could not find a valid flag to link to.
                if (maxLength < 6) // Only link larger paths.
                    return false;

                // Try to build one on a nearby path.
                return LinkFlagToNearbyPath(game, flag, maxLength, allowWater, searches);
            }

            return game.BuildRoad(bestRoad, player);
        }

        bool LinkFlagToNearbyPath(Game game, Flag flag, int maxLength, bool allowWater, Flag.InventoryRoutes searches)
        {
            // TODO: Don't link to an existing road that leads to this flag!

            if (maxLength > 6)
                maxLength = 6;

            var paths = game.Map.FindInArea(flag.Position, maxLength, FindPath, 2);
            Road bestRoad = null;
            uint bestRoadEndPosition = Global.INVALID_MAPPOS;

            foreach (var path in paths)
            {
                var position = (MapPos)path;

                if (!game.CanBuildFlag(position, player))
                    continue;

                var existingRoad = game.GetRoadFromPathAtPosition(position);
                if (existingRoad == null || existingRoad.Length == 0 ||
                    (!allowWater && game.Map.RoadSegmentInWater(existingRoad.StartPosition, existingRoad.Directions.Last())) ||
                    (searches.Cost(game.GetFlagAtPosition(existingRoad.StartPosition)) == uint.MaxValue &&
                     searches.Cost(game.GetFlagAtPosition(existingRoad.EndPosition)) == uint.MaxValue))
                    continue;

                var road = Pathfinder.FindShortestPath(game.Map, flag.Position, position,
                    maxLength: maxLength, landOnly: !allowWater);

                if (road.Valid)
                {
                    if (bestRoad == null || road.Cost < bestRoad.Cost)
                    {
                        bestRoad = road;
                        bestRoadEndPosition = position;
                    }
                }
            }

            if (bestRoad == null)
                return false;

            return game.BuildFlag(bestRoadEndPosition, player) && game.BuildRoad(bestRoad, player);
        }

        /// <summary>
        /// This includes knights, sword/shield pairs or a weapon smith
        /// </summary>
        /// <returns></returns>
        internal bool HasRequirementsForKnights(Game game)
        {
            if (player.GetTotalBuildingCount(Building.Type.WeaponSmith) != 0)
                return true;

            return game.GetPossibleFreeKnightCount(player) != 0;
        }

        internal AIState CreateState(State state, object param = null)
        {
            switch (state)
            {
                case State.Idle:
                    return new AIStates.AIStateIdle();
                case State.ChooseCastleLocation:
                    return new AIStates.AIStateChooseCastleLocation();
                case State.CastleBuilt:
                    return new AIStates.AIStateCastleBuilt();
                case State.BuildBuilding:
                    return new AIStates.AIStateBuildBuilding(param == null ? Building.Type.None : (Building.Type)param);
                case State.LinkBuilding:
                    return new AIStates.AIStateLinkBuilding(param == null ? 0u : (uint)param);
                case State.LinkDisconnectedFlags:
                    return new AIStates.AIStateLinkDisconnectedFlags();
                case State.CheckNeededBuilding:
                    return new AIStates.AIStateCheckNeededBuilding();
                case State.CraftWeapons:
                    return new AIStates.AIStateCraftWeapons();
                case State.FindMinerals:
                    return new AIStates.AIStateFindMinerals(param == null ? Map.Minerals.None : (Map.Minerals)param);
                case State.AdjustSettings:
                    return new AIStates.AIStateAdjustSettings();
                case State.Attack:
                    return new AIStates.AIStateAttack();
                case State.AvoidCongestion:
                    return new AIStates.AIStateAvoidCongestion();
                case State.DestroyUselessBuildings:
                    if (param == null)
                        return new AIStates.AIStateDestroyUselessBuildings();
                    else
                        return new AIStates.AIStateDestroyUselessBuildings((uint)param);
            }

            throw new WimpeltalException(player.Game, ErrorSystemType.AI, "Unknown AI state");
        }

        /// <summary>
        /// Create an AI state that is active after the given delay.
        /// </summary>
        /// <param name="state"></param>
        /// <param name="delay">Delay in milliseconds</param>
        /// <param name="param"></param>
        /// <returns></returns>
        internal AIState CreateDelayedState(State state, int delay, object param = null)
        {
            var aiState = CreateState(state, param);

            aiState.Delay = delay * Global.TICKS_PER_SEC / 1000;

            return aiState;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="state"></param>
        /// <param name="minDelay">Minimum delay in milliseconds</param>
        /// <param name="maxDelay">Maximum delay in milliseconds</param>
        /// <param name="param"></param>
        /// <returns></returns>
        internal AIState CreateRandomDelayedState(State state, int minDelay, int maxDelay, object param = null)
        {
            int delay = minDelay + random.Next() % (maxDelay + 1 - minDelay);

            return CreateDelayedState(state, delay, param);
        }

        internal void PushState(AIState state)
        {
            states.Push(state);
        }

        /// <summary>
        /// Note the first pushed will be on top.
        /// So the order of the parameters will also
        /// be the execution order of the states.
        /// </summary>
        /// <param name="states"></param>
        internal void PushStates(params AIState[] states)
        {
            for (int i = states.Length - 1; i >= 0; --i)
                PushState(states[i]);
        }

        internal AIState PopState()
        {
            if (states.Count == 0)
                return null;

            return states.Pop();
        }

        internal void ClearStates()
        {
            states.Clear();
        }

        internal bool ContainsState(AIState state)
        {
            return states.Contains(state);
        }

        internal bool StupidDecision(Random decisionRandom = null)
        {
            if (HardTimes) // no stupid decisions in hard times (the game would be quickly over otherwise)
                return false;

            // Intelligence | Chance for a stupid decision
            // -------------------------------------------
            // 0            | ~44%
            // 10           | ~33%
            // 20           | ~22%
            // 30           | ~11%
            // 40           | <1%
            // Each intelligence point decreases the chance by ~1,07%.
            return (decisionRandom ?? random).Next() > 37000 + (int)playerInfo.Intelligence * 700;
        }

        internal bool Chance(int percentage)
        {
            if (percentage == 100)
                return true;

            return random.Next() % 100 < percentage;
        }


        #region Game analysis helper functions

        internal bool HasEssentialBuildings()
        {
            var game = player.Game;

            return
                player.GetTotalBuildingCount(Building.Type.Lumberjack) != 0 &&
                player.GetTotalBuildingCount(Building.Type.Stonecutter) != 0 &&
                player.GetTotalBuildingCount(Building.Type.Sawmill) != 0;
        }

        internal bool HasResourcesForBuilding(Building.Type type, uint sparePlanks = 0, uint spareStones = 0)
        {
            if (!player.Game.BuildingAvailableTo(type, player))
                return false;

            var game = player.Game;
            var constructionInfo = game.CanFoundMonument(player.Index, type)
                ? game.Project.Find(type).Recipe : Building.RecipeFor(game, type);
            var (seaPlanks, seaStones) = SeaStrategy.Reserve(this, player, type);
            sparePlanks += seaPlanks;
            spareStones += seaStones;

            return
                game.GetResourceAmountInInventories(player, Resource.Type.Plank) >= constructionInfo.Planks + sparePlanks &&
                game.GetResourceAmountInInventories(player, Resource.Type.Stone) >= constructionInfo.Stones + spareStones;
        }

        void UpdateHardTimes(bool hardTimes)
        {
            lastHardTime = hardTimes;

            if (hardTimes)
                nextHardTimeCheck = GameTime + 20 * Global.TICKS_PER_SEC;
            else
                nextHardTimeCheck = GameTime + 10 * Global.TICKS_PER_SEC;
        }

        // This is the case if the AI has to do everything right to survive.
        // Especially if starting with very few supplies.
        internal bool HardTimes
        {
            get
            {
                if (GameTime < nextHardTimeCheck)
                    return lastHardTime;

                var game = player.Game;

                if (game.GetPossibleFreeKnightCount(player) >= 10 &&
                    game.GetResourceAmountInInventories(player, Resource.Type.Plank) >= 12 &&
                    game.GetResourceAmountInInventories(player, Resource.Type.Stone) >= 8)
                {
                    UpdateHardTimes(false);
                    return false;
                }

                // Workers in an old save may be idle. Check the production chain itself.
                bool coal = false, iron = false, smith = false, food = false;
                foreach (var building in game.GetPlayerBuildings(player))
                {
                    if (!building.IsDone || building.IsBurning || !building.HasSerf) continue;
                    switch (building.BuildingType)
                    {
                        case Building.Type.CoalMine: coal = true; break;
                        case Building.Type.IronMine: iron = true; break;
                        case Building.Type.WeaponSmith: smith = true; break;
                        case Building.Type.Fisher:
                        case Building.Type.Farm: food = true; break;
                    }
                }
                if (coal && iron && smith && food)
                {
                    UpdateHardTimes(false);
                    return false;
                }

                UpdateHardTimes(true);

                return true;
            }
        }

        #endregion


        #region Congestion

        // Serfs which wait in front of a flag to step onto it. If a serf waits there for
        // several minutes, the flag is congested (see AIStateAvoidCongestion). This is
        // not saved. After loading a game the detection simply starts again.
        Dictionary<uint, (uint Flag, Direction Direction, long Since)> waitingSerfs = new();
        readonly Dictionary<uint, long> lastCongestionHandling = new();
        long nextCongestionCheck = 0;
        const int CongestionCheckInterval = 20 * Global.TICKS_PER_SEC;
        const int CongestionWaitTime = 3 * Global.TICKS_PER_MIN;
        const int CongestionHandlingInterval = 5 * Global.TICKS_PER_MIN;
        const int DemolishedRoadMemoryTime = 30 * Global.TICKS_PER_MIN;
        // Roads demolished to avoid congestion (by the positions of their flags).
        readonly ConcurrentDictionary<(MapPos, MapPos), long> demolishedRoads = new();

        internal long LastRoadDemolition { get; set; } = -60 * Global.TICKS_PER_MIN;

        static (MapPos, MapPos) RoadKey(MapPos flag1, MapPos flag2) => flag1 < flag2 ? (flag1, flag2) : (flag2, flag1);

        internal void RememberDemolishedRoad(MapPos flag1, MapPos flag2)
        {
            demolishedRoads[RoadKey(flag1, flag2)] = GameTime;
        }

        // A road which was demolished to avoid congestion is not built again for a while.
        internal bool WasRoadDemolished(MapPos flag1, MapPos flag2)
        {
            return demolishedRoads.TryGetValue(RoadKey(flag1, flag2), out var time) && GameTime - time < DemolishedRoadMemoryTime;
        }

        void CheckCongestion(Game game)
        {
            if (GameTime < nextCongestionCheck)
                return;

            nextCongestionCheck = GameTime + CongestionCheckInterval;

            var stillWaitingSerfs = new Dictionary<uint, (uint Flag, Direction Direction, long Since)>();
            Flag congestedFlag = null;

            foreach (var flag in game.GetPlayerFlags(player))
            {
                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    var serf = game.GetSerfAtPosition(game.Map.Move(flag.Position, direction));

                    if (serf == null || serf.Player != player.Index || !serf.IsWaitingToMove(direction.Reverse()))
                        continue;

                    long since = GameTime;

                    if (waitingSerfs.TryGetValue(serf.Index, out var entry) && entry.Flag == flag.Index && entry.Direction == direction)
                        since = entry.Since;

                    stillWaitingSerfs[serf.Index] = (flag.Index, direction, since);

                    if (congestedFlag == null && GameTime - since >= CongestionWaitTime &&
                        (!lastCongestionHandling.TryGetValue(flag.Index, out var lastHandling) || GameTime - lastHandling >= CongestionHandlingInterval))
                    {
                        congestedFlag = flag;
                    }
                }
            }

            waitingSerfs = stillWaitingSerfs;

            if (congestedFlag != null && !states.Any(state => state is AIStates.AIStateAvoidCongestion))
            {
                lastCongestionHandling[congestedFlag.Index] = GameTime;
                PushState(new AIStates.AIStateAvoidCongestion(congestedFlag.Index));
            }
        }

        #endregion

        uint nextPatrolCheck;
        // Commit to one connected project until its last delivery. Switching
        // an equal-ranking site would repeatedly reshuffle cargo at the flags.
        internal static void PrioritizeConstruction(Game game, Player owner, uint intelligence)
        {
            if (!owner.IsAI || intelligence < 30) return;
            Building best = null;
            int bestScore = 0;
            bool siege = owner.CastleUnderSiege, ship = SeaStrategy.ShipFirst(owner);
            foreach (var site in game.Buildings)
            {
                if (site.Player != owner.Index || !site.CanPrioritizeConstruction ||
                    site.IsLeveling || site.HasAllConstructionMaterialsAtLocation()) continue;
                var type = site.BuildingType;
                bool first = owner.GetCompletedBuildingCount(type) == 0;
                int score = type switch
                {
                    Building.Type.Sawmill or Building.Type.Lumberjack or Building.Type.Stonecutter
                        when first || owner.EmergencyProgramActive => 100,
                    _ when owner.EmergencyProgramActive => 0,
                    Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress when siege => 95,
                    Building.Type.Hut when first => 85,
                    Building.Type.Shipyard when first => 80,
                    Building.Type.Harbour when first => 78,
                    Building.Type.CoalMine or Building.Type.IronMine when first => 75,
                    Building.Type.SteelSmelter or Building.Type.WeaponSmith when first => 70,
                    Building.Type.Stock or Building.Type.Tower or Building.Type.Fortress when first => 60,
                    Building.Type.GoldSmelter or Building.Type.Brewery when first && game.StrategicAI &&
                        owner.KnightMorale < AIStrategy.MoraleGoal(AIStrategy.Effort(game, intelligence)) => 55,
                    _ => 0
                };
                if (score == 0 || ship && score < 78) continue;
                if (site.ConstructionPriority) score++;
                if (score <= bestScore || game.GetFlag(site.FlagIndex) is not { } source ||
                    !FlagSearch.Single(source, static (flag, _) => flag.HasInventory(),
                        land: false, transporter: true, null)) continue;
                best = site;
                bestScore = score;
            }
            foreach (var site in game.Buildings)
                if (site.Player == owner.Index && site.ConstructionPriority && site != best)
                    site.SetConstructionPriority(false);
            best?.SetConstructionPriority(true);
        }

        const uint PatrolIntelligence = 30;

        internal bool TrySupportNearbyFight(Game game)
        {
            if (playerInfo.Intelligence < PatrolIntelligence)
                return false;

            bool protectAllies = game.TeamPlanning && player.IsAI && !player.FightingAtGate(player.CastlePosition) &&
                game.StandingCastle(player) is { DefensivePatrolActive: false };
            var threats = game.Serfs.Where(serf => !game.AreAllies(serf.Player, player.Index) &&
                (serf.ThreatensMilitaryOf(player.Index) || (protectAllies && serf.ThreatensPatrolAlly(player.Index)))).ToList();
            if (protectAllies)
                threats = threats.OrderByDescending(s => s.ThreatensMilitaryOf(player.Index)).ToList();
            if (threats.Count == 0)
                return false;

            var positions = game.GetPlayerBuildings(player).Where(building => building.BuildingType is Building.Type.Tower or Building.Type.Castle).ToList();
            foreach (var threat in threats)
            {
                if (positions.Any(building => (building.ManualPatrolActive || building.HasActiveDefensivePatrol) &&
                    game.Map.Distance(building.Position, threat.Position) <= Building.ManualPatrolRadius))
                    continue;

                bool assisting = protectAllies && !threat.ThreatensMilitaryOf(player.Index);
                var support = positions.Where(building => building.AvailablePatrolKnights > building.ManualPatrolSize &&
                        (!assisting || (!building.DefensivePatrolActive && building.AvailablePatrolKnights >= building.ManualPatrolSize + 2)) &&
                        building.CanSendPatrol(player))
                    .Select(building => (Building: building, Distance: game.Map.Distance(building.Position, threat.Position)))
                    .Where(candidate => candidate.Distance < Building.ManualPatrolRadius)
                    .OrderBy(candidate => candidate.Distance).ThenBy(candidate => candidate.Building.Index)
                    .FirstOrDefault().Building;
                if (support?.TrySendPatrol(player) == true)
                {
                    if (assisting) AIStates.AIMatchStats.Count(game, player.Index, c => c.AlliedPatrols++);
                    return true;
                }
            }

            return false;
        }

        uint nextTradeCheck;
        public void Update(Game game)
        {
            if (game.AllMilitaryVictory && game.IsRealmEliminated(player)) return;
            ushort tick = game.Tick;
            int elapsedTicks = lastTick.HasValue ? unchecked((ushort)(tick - lastTick.Value)) : 0;
            GameTime += lastTick.HasValue ? elapsedTicks : tick;
            lastTick = tick;

            if (player.HasCastle)
            {
                const int responseInterval = 30 * Global.TICKS_PER_SEC;
                if (game.RulesV55 && GameTime % responseInterval < elapsedTicks)
                    RivalStrategy.Respond(this, player);
                if (game.TeamPlanning && player.IsAI && game.GameTime >= nextTradeCheck)
                {
                    int skill = (int)playerInfo.Intelligence;
                    nextTradeCheck = game.GameTime + CoopStrategy.ReviewInterval(skill);
                    CoopStrategy.Share(game, player, skill);
                }
                SeaStrategy.Update(this, game, player);
                CheckCongestion(game);
                if (playerInfo.Intelligence >= PatrolIntelligence && game.GameTime >= nextPatrolCheck)
                {
                    nextPatrolCheck = game.GameTime + 8;
                    PrioritizeConstruction(game, player, playerInfo.Intelligence);
                    TrySupportNearbyFight(game);
                    if (game.BowRules && game.GameTime % 60 < 8 && !SeaStrategy.Venturing(player)) game.PlanArchery(player);
                }
            }

            while (states.Count > 0 && states.Peek() == null)
                states.Pop();

            if (states.Count == 0)
            {
                if (!player.HasCastle)
                {
                    PushState(CreateState(State.ChooseCastleLocation));
                }
                else
                {
                    PushState(CreateState(State.CastleBuilt));
                }
            }

            var currentState = states.Peek();

            if (currentState.Delay > 0)
                currentState.Delay -= elapsedTicks;
            else if (GameTime - lastUpdate >= Global.TICKS_PER_SEC) // only update every second
            {
                currentState.Update(this, game, player, playerInfo, (int)(GameTime - lastUpdate));
                lastUpdate = GameTime;
            }

            if (currentState.Killed)
            {
                if (currentState.NextState != null && !currentState.NextState.Killed)
                    states.Push(currentState.NextState);
            }
        }

        public static AI Read(SaveReaderText reader, Game game, bool firstAI)
        {
            var player = game.GetPlayer(reader.Value("player").ReadUInt());
            var character = reader.Value("character").ReadEnum<PlayerFace>();
            var supplies = reader.Value("supplies").ReadUInt();
            var intelligence = reader.Value("intelligence").ReadUInt();
            // Legacy saves only stored the difficulty on the AI record.
            player.SetAIIntelligence(intelligence);
            // The strategy can have no portrait of its own (TribockFan).
            var playerInfo = new PlayerInfo(player.Face, PlayerInfo.PlayerColors[player.Index], intelligence, supplies)
                { SelectedCharacter = character };

            var ai = new AI(player, playerInfo);

            ai.ReadFrom(reader, game, firstAI);

            return ai;
        }

        void ReadFrom(SaveReaderText reader, Game game, bool firstAI)
        {
            int numStates = reader.Value("num_states").ReadInt();

            // The save lists the top of the stack first, so push from the bottom.
            for (int i = numStates; i > 0; --i)
            {
                var state = AIState.Read(game, this, "state" + (i - 1), reader);

                if (state != null)
                    PushState(state);
            }

            lastTick = reader.HasValue("last_tick_started") && !reader.Value("last_tick_started").ReadBool()
                ? null : (ushort)reader.Value("last_tick").ReadInt();
            lastUpdate = reader.Value("last_update").ReadLong();
            nextPatrolCheck = reader.HasValue("next_patrol_check") ? reader.Value("next_patrol_check").ReadUInt() : 0;
            GameTime = reader.Value("game_time").ReadLong();
            random = new Random(reader.Value("random").ReadString());

            CanAttack = reader.Value("can_attack").ReadBool();
            CanExpand = reader.Value("can_expand").ReadBool();
            MaxMilitaryBuildings = reader.Value("max_military_buildings").ReadInt();

            // first AI stores the mineral memory
            if (firstAI)
            {
                foreach (var spots in game.AIMineralMemory.Spots.Values)
                    spots.Clear();

                foreach (Map.Minerals mineral in Enum.GetValues(typeof(Map.Minerals)))
                {
                    if (mineral == Map.Minerals.None)
                        continue;

                    string name = "mineral_" + Enum.GetName(typeof(Map.Minerals), mineral).ToLower();
                    int index = 0;

                    while (true)
                    {
                        string spotName = name + "_" + index;

                        if (reader.HasValue(spotName + "_pos") && reader.HasValue(spotName + "_large"))
                        {
                            var position = reader.Value(spotName + "_pos").ReadUInt();
                            var large = reader.Value(spotName + "_large").ReadBool();
                            game.AIMineralMemory.Memorize(position, mineral, large);
                        }
                        else
                        {
                            break;
                        }

                        ++index;
                    }
                }
            }

            Init();
        }

        public void WriteTo(SaveWriterText writer, bool firstAI)
        {
            writer.Value("player").Write(player.Index);
            writer.Value("character").Write((int)Character);
            writer.Value("supplies").Write(playerInfo.Supplies);
            writer.Value("intelligence").Write(playerInfo.Intelligence);

            writer.Value("num_states").Write(states.Count);
            int stateIndex = 0;

            foreach (var state in states)
                state.WriteTo("state" + stateIndex++, writer);

            writer.Value("last_tick").Write(lastTick ?? 0);
            writer.Value("last_tick_started").Write(lastTick.HasValue);
            writer.Value("last_update").Write(lastUpdate);
            if (nextPatrolCheck != 0)
                writer.Value("next_patrol_check").Write(nextPatrolCheck);
            writer.Value("game_time").Write(GameTime);
            writer.Value("random").Write(random.ToString());

            writer.Value("can_attack").Write(CanAttack);
            writer.Value("can_expand").Write(CanExpand);
            writer.Value("max_military_buildings").Write(MaxMilitaryBuildings);

            // first AI stores the mineral memory
            if (firstAI)
            {
                foreach (var memorizedMineralSpot in player.Game.AIMineralMemory.Spots)
                {
                    string name = "mineral_" + Enum.GetName(typeof(Map.Minerals), memorizedMineralSpot.Key).ToLower();
                    int index = 0;

                    foreach (var mineralSpot in memorizedMineralSpot.Value)
                    {
                        string spotName = name + "_" + index++;
                        writer.Value(spotName + "_pos").Write(mineralSpot.Position);
                        writer.Value(spotName + "_large").Write(mineralSpot.Large);
                    }
                }
            }
        }
    }

    internal class IntroAI : AI
    {
        public IntroAI(Player player, PlayerInfo playerInfo)
            : base(player, playerInfo)
        {
            CanAttack = false;
            CanExpand = true;
            MaxMilitaryBuildings = 2;
        }
    }
}
