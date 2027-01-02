/*
 * Game.cs - Gameplay related functions
 *
 * Copyright (C) 2013-2017   Jon Lund Steffensen
 * Copyright (C) 2018-2020   Robert Schneckenhaus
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

using Wimpeltal.Audio;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal
{
    
    using Serialize;
    using word = UInt16;
    using dword = UInt32;
    using MapPos = UInt32;
    using GameTime = UInt32;
    using Buildings = Collection<Building>;
    using Flags = Collection<Flag>;
    using Inventories = Collection<Inventory>;
    using Players = Collection<Player>;
    using Serfs = Collection<Serf>;
    using Values = Dictionary<uint, uint>;

    [Flags]
    public enum Option
    {
        MessagesImportant = 0x0001, // This is always set as these messages will always be notified.
        InvertScrolling = 0x0002,
        FastBuilding = 0x0004,
        MessagesAll = 0x0008,
        MessagesMost = 0x0010,
        MessagesFew = 0x0020,
        PathwayScrolling = 0x0040,
        FastMapClick = 0x0080,
        HideCursorWhileScrolling = 0x0100,
        ResetCursorAfterScrolling = 0x0200,
        Default = 0x0039
    }

    public partial class Game : MapHandler, IState
    {
        internal bool DirectGrading { get; set; } = true;

        // Online command replays must keep the decision rules of their original match.
        internal bool StrategicAI { get; set; } = true;
        internal bool BalanceRulesV5 { get; set; } = true;
        internal bool BalanceRulesV6 { get; set; } = true;
        internal bool BalanceRulesV7 { get; set; } = true;
        internal bool BalanceRulesV8 { get; set; } = true;
        internal bool RulesV27 { get; set; } = true;
        // 2.3.162: a surplus carrier never parks on a full flag, a passenger never
        // ends in open water, old patrol orders end in the store.
        internal bool TransportRulesV9 { get; set; } = true;
        internal bool LandWalkRulesV10 { get; set; } = true;
        internal bool HarvestRulesV18 { get; set; } = true;
        internal bool AutoBowRulesV20 { get; set; } = true;
        internal bool AnnexOrdersV19 { get; set; } = true;
        internal bool RoadReliefRulesV13 { get; set; } = true;
        internal bool RulesV67 { get; set; } = true;
        internal bool RulesV68 { get; set; } = true;
        internal bool RulesV69 { get; set; } = true;
        internal bool RulesV70 { get; set; } = true;
        internal bool RulesV71 { get; set; } = true;
        public const int MAX_PLAYER_COUNT = 5;
        // Only online co-op can use four human seats and four computer realms.
        internal const int PlayerCapacity = 8;
        internal int PlayerLimit => IsCoop ? PlayerCapacity : MAX_PLAYER_COUNT;
        public const uint MaxMapSize = 10;

        /* Game types of the original (Amiga game+0x352). */
        public enum GameType
        {
            Mission = 0,
            Tutorial = 1,
            OnePlayer = 2,
            TwoPlayers = 3,
            Demo = 4
        }

        internal Players Players { get; }
        internal Flags Flags { get; }
        internal Inventories Inventories { get; }
        internal Buildings Buildings { get; }
        internal Serfs Serfs { get; }
        readonly List<Serf>[] knights = new List<Serf>[PlayerCapacity];

        // Rendering
        // Presentation only. Shared by walk tangents, preview and painted paths.
        internal bool RoundRoadCorners { get; set; } = true;
        readonly Render.IRenderView renderView = null;
        readonly IAudioInterface audioInterface = null;
        readonly ConcurrentDictionary<Serf, Render.RenderSerf> renderSerfs = new ConcurrentDictionary<Serf, Render.RenderSerf>();
        readonly ConcurrentDictionary<Building, Render.RenderBuilding> renderBuildings = new ConcurrentDictionary<Building, Render.RenderBuilding>();
        readonly ConcurrentDictionary<Flag, Render.RenderFlag> renderFlags = new ConcurrentDictionary<Flag, Render.RenderFlag>();
        readonly ConcurrentDictionary<MapPos, Render.RenderMapObject> renderObjects = new ConcurrentDictionary<MapPos, Render.RenderMapObject>();
        readonly ConcurrentDictionary<long, Render.RenderRoadSegment> renderRoadSegments = new ConcurrentDictionary<long, Render.RenderRoadSegment>();
        readonly ConcurrentDictionary<long, Render.RenderBorderSegment> renderBorderSegments = new ConcurrentDictionary<long, Render.RenderBorderSegment>();
        readonly List<Render.RenderBuilding> renderBuildingsInProgress = new List<Render.RenderBuilding>();
        // The render positions of roads, borders and map objects only change if the map is scrolled
        // (or the height of a map position changes, see OnHeightChanged).
        Render.RenderMap lastRenderMap = null;
        uint lastScrollX = 0;
        uint lastScrollY = 0;
        bool mapScrolled = true;
        // Map objects (trees, stones, ...) only get render objects inside the visible area of the map.
        // Large maps have hundreds of thousands of them which would slow down the game a lot.
        HashSet<MapPos> renderObjectArea = new HashSet<MapPos>();
        HashSet<MapPos> nextRenderObjectArea = new HashSet<MapPos>();
        // People, buildings and flags far outside the picture are not posed.
        readonly Render.DrawArea drawArea = new Render.DrawArea();

        [Data]
        private readonly GameState state = new GameState();

        public bool Dirty => state.Dirty ||
            Map.Dirty ||
            Players.Any(p => p.Dirty) ||
            Flags.Any(f => f.Dirty) ||
            Inventories.Any(i => i.Dirty) ||
            Buildings.Any(b => b.Dirty) ||
            Serfs.Any(s => s.Dirty);

        public IReadOnlyList<string> DirtyProperties
        {
            get
            {
                // Note: The object collections are serialized
                // separately in GameStateSerializer.
                var dirtyProperties = new List<string>(2);
                if (state.Dirty)
                    dirtyProperties.Add(nameof(state));
                if (Map.Dirty)
                    dirtyProperties.Add(nameof(Map));
                return dirtyProperties;
            }
        }

        public void ResetDirtyFlag()
        {
            state.ResetDirtyFlag();
            Map?.ResetDirtyFlag();

            foreach (var player in Players)
                player.ResetDirtyFlag();
            foreach (var flag in Flags)
                flag.ResetDirtyFlag();
            foreach (var inventory in Inventories)
                inventory.ResetDirtyFlag();
            foreach (var building in Buildings)
                building.ResetDirtyFlag();
            foreach (var serf in Serfs)
                serf.ResetDirtyFlag();
        }

        ushort gameSpeedSave;

        int tickDifference;
        int birdSoundCounter;
        int gameType; // Game.GameType
        int winningPlayer = -1;
        bool gameEndPending = false;
        // Defeat notices are derived, never saved (format 2): a loaded game shows
        // an eliminated human's defeat once more, as the save cannot tell whether
        // it was seen. The winner's result is not shown again after loading.
        readonly HashSet<uint> defeatNoticed = new HashSet<uint>();
        readonly HashSet<uint> defeatPending = new HashSet<uint>();
        int tutorialLevel = 0;
        int missionLevel = 0;


        [Data]
        internal Map Map { get; private set; }
        internal AI.MineralMemory AIMineralMemory { get; } = new();
        internal bool UseDeterministicAI { get; }
        internal bool RunAiSearchInline => UseDeterministicAI || OperatingSystem.IsBrowser();
        internal uint MapGoldMoraleFactor => state.MapGoldMoraleFactor;
        internal uint GoldTotal => state.GoldTotal;
        internal word Tick => state.Tick;
        public dword ConstTick => state.ConstTick;
        public uint MapSize => Map.Size;
        public GameTime GameTime => state.GameTime; // in seconds
        internal uint SimulationTicks => GameTime * Global.TICKS_PER_SEC + state.GameTimeTicksOfSecond;
        public GameTime NextGameTime => GameTime + (GameTime)(state.GameTimeTicksOfSecond + state.GameSpeed) / Global.TICKS_PER_SEC;

        internal Game(Map map) : this(map, null)
        {
        }

        internal Game(Map map, Random headlessSeed)
        {
            UseDeterministicAI = headlessSeed != null;
            aiRandom = UseDeterministicAI
                ? CreateSimulationRandom(headlessSeed ^ new Random(0xa349, 0x92d8, 0x67cb))
                : new Random();
            if (UseDeterministicAI)
                state.Random = CreateSimulationRandom(new Random(headlessSeed));

            Players = new Players(this);
            Flags = new Flags(this);
            Inventories = new Inventories(this);
            Buildings = new Buildings(this);
            Serfs = new Serfs(this);

            tickDifference = 0;
            gameType = (int)GameType.OnePlayer;

            if (map != null)
                Map = new Map(map.Geometry, null, map);
        }

        static Random CreateSimulationRandom(Random random)
        {
            // A map code with both feedback words zero would give a constant simulation stream.
            if ((random.State[1] | random.State[2]) == 0)
                return new Random(random.State[0], 0, 1);

            return random;
        }

        internal Game(Render.IRenderView renderView, IAudioInterface audioInterface, Random headlessSeed = null)
            : this((Map)null, headlessSeed)
        {
            this.renderView = renderView;
            // Native LAN clients do not exchange bridge orders or draw the deck.
            BridgeRules = renderView == null || renderView.UseExternalPanel;
            this.audioInterface = audioInterface;

            // Create NULL-serf 
            Serfs.Allocate();

            // Create NULL-building (index 0 is undefined) 
            Buildings.Allocate();

            // Create NULL-flag (index 0 is undefined) 
            Flags.Allocate();
        }

        public void ClearVisuals()
        {
            // delete all render objects

            foreach (var building in renderBuildings)
                building.Value.Delete();

            foreach (var serf in renderSerfs)
                serf.Value.Delete();

            foreach (var flag in renderFlags)
                flag.Value.Delete();

            foreach (var mapObject in renderObjects)
                mapObject.Value.Delete();

            renderObjectArea.Clear();
            lastRenderMap = null; // the render object area is set up again with the next update
            drawArea.Clear();

            foreach (var roadSegment in renderRoadSegments)
                roadSegment.Value.Delete();

            foreach (var borderSegment in renderBorderSegments)
                borderSegment.Value.Delete();

            renderBuildings.Clear();
            renderBuildingsInProgress.Clear();
            renderSerfs.Clear();
            renderFlags.Clear();
            renderObjects.Clear();
            renderRoadSegments.Clear();
            renderBorderSegments.Clear();
        }

        public void Close()
        {
            ClearVisuals();

            // close map (and delete render map)
            Map?.Close();
        }

        // This is used for the background game when the game init box is active.
        public void ScrollMapRandomly()
        {
            if (Map is { Island: true })
                Map.CenterMapPosition(Map.PicturePosition(30 + state.Random.Next() % 40, 30 + state.Random.Next() % 40));
            else if (Map != null)
                Map.ScrollTo(state.Random.Next() % Map.Columns, state.Random.Next() % Map.Rows);
        }

        internal void AddGoldTotal(int delta)
        {
            if (delta < 0)
            {
                if ((int)GoldTotal < -delta)
                {
                    throw new WimpeltalException(this, ErrorSystemType.Game, "Failed to decrease global gold counter.");
                }
            }

            state.GoldTotal = (uint)((int)GoldTotal + delta);
        }

        internal Building GetBuildingAtPosition(MapPos position)
        {
            var mapObject = Map.GetObject(position);

            if (mapObject >= Map.Object.SmallBuilding && mapObject <= Map.Object.Castle)
            {
                return Buildings[Map.GetObjectIndex(position)];
            }

            return null;
        }

        internal Flag GetFlagAtPosition(MapPos position)
        {
            if (Map.GetObject(position) != Map.Object.Flag)
            {
                return null;
            }

            return Flags[Map.GetObjectIndex(position)];
        }

        internal Flag GetFlagForBuildingAtPosition(MapPos position)
        {
            return GetFlagAtPosition(Map.MoveDownRight(position));
        }

        internal Serf GetSerfAtPosition(MapPos position)
        {
            uint index = Map.GetSerfIndex(position);
            var serf = index == 0 ? null : Serfs[index];
            return serf?.Position == position ? serf : null;
        }

        bool restoreWorkplacesOnResume;

        void RepairMapSerfOccupancy()
        {
            for (MapPos position = 0; position < Map.TileCount; ++position)
            {
                if (Map.HasSerf(position))
                    RepairSerfOccupancyAt(position);
            }
        }

        Serf RepairSerfOccupancyAt(MapPos position)
        {
            var occupant = GetSerfAtPosition(position);
            if (occupant == null && Map.HasSerf(position))
                Map.SetSerfIndex(position, 0);
            return occupant;
        }

        void RepairInventorySerfCounts()
        {
            var counts = new Dictionary<uint, (uint Idle, uint Departing)>();
            foreach (var serf in Serfs)
            {
                bool idle = serf.SerfType == Serf.Type.Generic && serf.SerfState == Serf.State.IdleInStock;
                if (!idle && serf.SerfState != Serf.State.ReadyToLeaveInventory)
                    continue;

                uint index = idle ? serf.IdleInStockInventoryIndex : serf.LeaveInventoryIndex;
                if (GetInventory(index) is not { } inventory || inventory.Player != serf.Player)
                    continue;

                var (idleCount, departing) = counts.GetValueOrDefault(index);
                counts[index] = idle ? (idleCount + 1, departing) : (idleCount, departing + 1);
            }

            foreach (var inventory in Inventories)
            {
                var (idle, departing) = counts.GetValueOrDefault(inventory.Index);
                inventory.RepairSerfCounts(idle, departing);
            }
        }


        #region External interface

        /// <summary>
        /// Adds a new player to the game. Returns the added player.
        /// </summary>
        internal Player InsertPlayer(uint index, uint intelligence, uint supplies)
        {
            if (index >= PlayerLimit)
                throw new WimpeltalException(ErrorSystemType.Application, "Invalid player index.");

            // Allocate object 
            var player = Players.GetOrInsert(index);

            if (player == null)
            {
                throw new WimpeltalException(this, ErrorSystemType.Game, "Failed to create new player.");
            }

            player.Init(intelligence, supplies);

            // Update map values dependent on player count 
            state.MapGoldMoraleFactor = 10u * 1024u * (uint)Players.Size;

            return player;
        }

        /* Tutorial 6: a passive enemy, player 1, with a finished hut,
           fortress, tower and hut manned by level 0 knights (Amiga
           game_init_start_castles @0x49ca). The original's enemy is not an
           added player, so the gold morale factor stays the one of a
           single player. */
        internal void InitTutorialEnemy(Color color)
        {
            var human = GetPlayer(0);

            human.SetKnightOccupations(0x40, 0x40, 0x40);

            uint goldMoraleFactor = state.MapGoldMoraleFactor;
            var enemy = InsertPlayer(1, 0, 0);
            state.MapGoldMoraleFactor = goldMoraleFactor;
            enemy.InitPassive(color);

            (uint col, uint row, Building.Type type)[] sites =
            {
                (20, 26, Building.Type.Hut),
                (21, 33, Building.Type.Fortress),
                (25, 34, Building.Type.Tower),
                (30, 38, Building.Type.Hut)
            };

            foreach (var site in sites)
            {
                BuildOccupiedMilitary(Map.Position(site.col, site.row), site.type, enemy);
            }
        }

        /* A finished military building with its knights (Amiga
           tutorial_build_military_building @0x4b58). */
        void BuildOccupiedMilitary(MapPos position, Building.Type type, Player player)
        {
            var building = PlaceBuilding(position, type, player);

            if (building == null)
            {
                return;
            }

            while (!building.BuildProgress()) { }
            building.SetOccupied();

            int knights = 12;

            if (type == Building.Type.Hut)
            {
                knights = 3;
            }
            else if (type == Building.Type.Tower)
            {
                knights = 6;
            }

            for (int i = 0; i < knights; ++i)
            {
                var knight = CreateSerf();

                if (knight == null)
                {
                    break;
                }

                knight.InitDefendingKnight(building);
                building.PlaceKnight(knight.Index);
            }

            UpdateLandOwnership(position);
        }

        // Only new games consult the generator. Loading reads the stored map,
        // so a mission saved before its landscape changed continues unchanged.
        internal bool Init(uint mapSize, Random random, LandscapeParameters? landscape = null, bool fisheries = false, CampaignRiver course = null,
            bool square = false, bool island = false, bool archipelago = false)
        {
            Map = new Map(new MapGeometry(mapSize, square, island, archipelago), renderView, useDeterministicPathfinding: RunAiSearchInline);
            var generator = new ClassicMissionMapGenerator(Map, random);

            generator.Init(landscape ?? LandscapeParameters.Classic);
            generator.Generate();
            if (course != null)
            {
                generator.CarveCampaignRiver(course);
                MissionRiver = generator.RiverChannel;
            }

            Map.AddChangeHandler(this);
            Map.InitTiles(generator);
            HomeSites = generator.HomeSites;
            if (fisheries) Map.SetFishHabitat(generator.RiverChannel, stock: true);
            state.GoldTotal = Map.GetGoldDeposit();

            return true;
        }

        // The world of a campaign mission, shaped by its own list of features.
        internal bool Init(MissionWorld world)
        {
            Map = new Map(new MapGeometry(world.Size, true, world.Island), renderView, useDeterministicPathfinding: RunAiSearchInline);
            var generator = new ClassicMissionMapGenerator(Map, new Random(world.Seed)) { World = world };
            generator.Init(world.Landscape);
            generator.Generate();
            Map.AddChangeHandler(this);
            Map.InitTiles(generator);
            state.GoldTotal = Map.GetGoldDeposit();
            return true;
        }

        internal void InitKnights()
        {
            for (int i = 0; i < knights.Length; ++i)
            {
                if (GetPlayer((uint)i) == null)
                {
                    knights[i] = null;
                }
                else
                {
                    knights[i] = Serfs.Where(s => s.Player == i && s.IsKnight).ToList();
                }
            }
        }

        internal void AddKnight(Serf serf)
        {
            knights[serf.Player].Add(serf);
        }

        internal void RemoveKnight(Serf serf)
        {
            knights[serf.Player]?.Remove(serf);
        }

        // Several ticks can fall into one screen frame. Only the last one is seen,
        // so the caller may leave out the drawing for some of the others.
        // Work sounds start while posing: a stroke lasts 8 counter steps, so pose at
        // least every 6. Counted from the end, the last tick is always included.
        internal static bool PoseDue(int ticksLeft, uint speed) =>
            ticksLeft % Math.Max(1, 6 / (int)Math.Clamp(speed, 1, 6)) == 0;

        /// <summary>
        /// Update game state after tick increment.
        /// </summary>
        public void Update(bool draw = true)
        {
            // Increment tick counters
            if (state.ConstTick == uint.MaxValue)
                state.ConstTick = 0;
            else
                ++state.ConstTick;

            if (IsPaused)
            {
                if (draw) UpdateVisuals();
                NotifyCheckpoint();
                return;
            }

            // Older saves may lack workplace links. Restore only unambiguous indoor
            // jobs, once simulation resumes and before taverns look for guests.
            if (restoreWorkplacesOnResume)
            {
                restoreWorkplacesOnResume = false;
                foreach (var worker in Serfs)
                {
                    if (worker.SerfState is not (Serf.State.Baking or Serf.State.Mining or
                        Serf.State.PlanningLogging or Serf.State.PlanningPlanting or Serf.State.PlanningFarming))
                        continue;
                    if (GetBuildingAtPosition(worker.Position) is
                        { IsDone: true, IsBurning: false, HasSerf: true, AssignedWorker: null } workplace)
                        workplace.RememberWorker(worker);
                }
            }

            FastRoads.BeginTick();

            // Update tick counters based on game speed 
            ushort lastTick = Tick;

            state.Tick += (ushort)state.GameSpeed;
            state.GameTimeTicksOfSecond += state.GameSpeed;
            while (state.GameTimeTicksOfSecond >= Global.TICKS_PER_SEC)
            {
                state.GameTimeTicksOfSecond -= Global.TICKS_PER_SEC;
                ++state.GameTime;
            }

            tickDifference = unchecked((ushort)(Tick - lastTick));

            if (caravans.Count != 0) AdvanceTrade();
            if (tradeOrders.Count != 0) SupplyMerchants();
            if (tradeReturns.Count != 0 && state.ConstTick % 100 == 0) RetryTradeReturns();
            ClearSerfRequestFailure();
            Map.Update(state.Tick, state.Random);
            if (Map.WateredFields.Count != 0 && state.GameTimeTicksOfSecond < tickDifference)
                Map.GrowWateredFields(GameTime, Map.WateredStage(RulesV60));

            // Update players 
            foreach (var player in Players.Snapshot())
            {
                player.Update();
            }

            // Update knight morale 
            state.KnightMoraleCounter -= tickDifference;

            if (state.KnightMoraleCounter < 0)
            {
                UpdateKnightMorale();
                state.KnightMoraleCounter += 256;
            }

            // Schedule resources to go out of inventories 
            state.InventoryScheduleCounter -= tickDifference;

            // Reserve a free exit slot before ordinary dispatch. Construction
            // itself still advances only once per game second in UpdateBridges.
            if (RulesV43 && bridges.Count != 0 &&
                (state.InventoryScheduleCounter < 0 || state.GameTimeTicksOfSecond < tickDifference))
                foreach (var span in bridges)
                    if (!span.Finished && GetFlagAtPosition(span.Start) is { } bank && bank.Player == span.Owner)
                        span.OrderSupplies(this, bank);

            if (state.InventoryScheduleCounter < 0)
            {
                UpdateInventories();
                BalanceStores();
                state.InventoryScheduleCounter += 64;
            }

            // AI related updates 
            foreach (var player in Players.Snapshot())
            {
                if (player.IsAI && player.AI != null)
                    RunAI(player.AI, static (game, ai) => ai.Update(game));
            }

            UpdateWorld(advanceSimulation: true, draw);

            if (state.ConstTick % FixRequestedResourcesInterval == 0)
            {
                FixRequestedResources();
                ReconcileRoadAssignments();
                RepairOrphanedWorkerRequests();
            }

            FastRoads.EndTick();
            NotifyCheckpoint();
        }

        void NotifyCheckpoint()
        {
            if (state.ConstTick % CheckpointInterval == 0)
                CheckpointReached?.Invoke(this);
        }

        // About once per minute (the game is updated 50 times per second).
        const uint FixRequestedResourcesInterval = 3000;

        internal void ReconcileRoadAssignments()
        {
            var staffed = new Dictionary<(Flag, Direction), (int Count, Serf Helper)>();
            var requested = new HashSet<(Flag, Direction)>();
            foreach (var serf in Serfs)
            {
                if (!serf.TryGetTransportAssignment(out var flag, out var direction, out bool pending) ||
                    flag.GetOtherEndFlag(direction) is not { } other)
                    continue;

                var from = (flag, direction);
                var to = (other, flag.GetOtherEndDirection(direction));
                if (pending)
                {
                    requested.Add(from);
                    requested.Add(to);
                }
                else
                {
                    var (count, helper) = staffed.GetValueOrDefault(from);
                    // Keep one candidate only while EVERY assignment is temporary.
                    // A regular carrier away for training still owns its place.
                    if (!RulesV67 || !serf.IsResidenceCarrier) helper = null;
                    else if (count == 0 || helper != null && serf.Index < helper.Index) helper = serf;
                    staffed[from] = staffed[to] = (count + 1, helper);
                }
            }

            foreach (var flag in Flags)
            {
                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    if (flag.GetOtherEndFlag(direction) is not { } other)
                        continue;

                    var assignment = staffed.GetValueOrDefault((flag, direction));
                    int count = Math.Min(15, assignment.Count);
                    if (flag.FreeTransporterCount(direction) != count || flag.HasTransporter(direction) != (count != 0))
                        flag.SetRoadTransporters(direction, (byte)count);

                    bool hasRequest = requested.Contains((flag, direction));
                    if (!hasRequest && assignment.Helper != null && flag.Index < other.Index)
                        assignment.Helper.TakeOverCarrierRoad();
                    if (flag.SerfRequested(direction) != hasRequest)
                        flag.SetRoadRequest(direction, hasRequest);
                }
            }
        }

        static Resource.Type GetStockResource(Resource.Type resource)
        {
            return resource switch
            {
                Resource.Type.Fish or Resource.Type.Meat or Resource.Type.Bread => Resource.Type.GroupFood,
                _ => resource
            };
        }

        void VisitShipments(System.Action<Resource.Type, uint> visit)
        {
            foreach (var flag in Flags)
            {
                for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
                    visit(flag.GetResourceAtSlot(i), flag.GetResourceDestinationAtSlot(i));
            }

            foreach (var serf in Serfs)
            {
                if (serf.GetTransportedResource(out var resource, out uint destination))
                    visit(resource, destination);
                if (serf.SecondLoad != 0) visit(serf.SecondGood, serf.SecondDestination);
            }

            foreach (var inventory in Inventories)
            {
                foreach (var (resource, destination) in inventory.GetQueuedResources())
                    visit(resource, destination);
            }
        }

        /// <summary>
        /// Buildings count the requested resources which are on the way to them. If a
        /// resource gets lost without canceling the request, the building waits for it
        /// forever and doesn't request it again. E.g. mines got no food anymore although
        /// there was plenty of it in the castle. So once in a while the requested resources
        /// are compared with the resources which are really on the way.
        /// </summary>
        void FixRequestedResources()
        {
            var onTheWay = new Dictionary<(uint Flag, Resource.Type Resource), uint>();

            void Add(Resource.Type resource, uint destination)
            {
                if (resource <= Resource.Type.None || destination == 0)
                    return;

                var key = (destination, GetStockResource(resource));
                onTheWay[key] = onTheWay.TryGetValue(key, out uint count) ? count + 1 : 1;
                if (tradeOrders.Count != 0 && key.Item2 != resource)
                {
                    var exact = (destination, resource);
                    onTheWay[exact] = onTheWay.GetValueOrDefault(exact) + 1;
                }
            }

            VisitShipments(Add);

            foreach (var order in tradeOrders)
                order.Reconcile(onTheWay);

            foreach (var building in Buildings)
            {
                if (AutoBowRulesV20 && (building.BowProgress >= 0 || BowRulesV21 && building.HasInventory()))
                    building.ReconcileFreight(onTheWay);
                if (building.IsBurning || building.HasInventory())
                    continue;

                for (int i = 0; i < building.LogisticsSlots; ++i)
                {
                    var resource = building.GetResourceTypeInStock(i);

                    if (resource <= Resource.Type.None)
                        continue;

                    uint requested = building.GetRequestedInStock(i);
                    onTheWay.TryGetValue((building.FlagIndex, resource), out uint count);

                    if (requested > count)
                    {
                        Log.Debug.Write(ErrorSystemType.Building, $"Building {building.Index} ({building.BuildingType}) of player {building.Player} requested {requested} {resource} but only {count} are on the way.");
                        building.LimitRequestedInStock(i, count);
                    }
                }
            }
        }

        /// <summary>
        /// Interval in ticks in which multiplayer participants compare their game states.
        /// </summary>
        public const uint CheckpointInterval = 100;

        /// <summary>
        /// Is set when an AI player has changed the game state. In multiplayer games only
        /// the server runs the AI and it has to send the new game state then.
        /// </summary>
        public bool StateChangedByAI { get; set; } = false;

        /// <summary>
        /// Marks a human player as gone in multiplayer games. The other participants are notified.
        /// </summary>
        public void PlayerLeftGame(uint playerIndex)
        {
            var player = GetPlayer(playerIndex);

            if (player != null)
                player.HasLeftGame = true;
        }

        /// <summary>
        /// Multiplayer servers provide the multiplayer data which is saved with the game.
        /// </summary>
        public Func<MultiplayerSaveInfo> MultiplayerSaveInfoProvider { get; set; } = null;

        public void PlayerRejoinedGame(uint playerIndex)
        {
            var player = GetPlayer(playerIndex);

            if (player != null)
                player.HasLeftGame = false;
        }

        /// <summary>
        /// All AI code must be run with this method so that game state changes by the AI are detected.
        /// </summary>
        internal void RunAI(Action aiAction) => RunAI(aiAction, static (_, action) => action());

        void RunAI<T>(T subject, Action<Game, T> aiAction)
        {
            long changeCount = Serialize.State.ChangeCount;

            aiAction(this, subject);

            if (Serialize.State.ChangeCount != changeCount)
                StateChangedByAI = true;
        }

        /// <summary>
        /// Raised after the game update of each checkpoint tick (see <see cref="CheckpointInterval"/>).
        /// Multiplayer servers and clients use it to verify that their games are in sync.
        /// </summary>
        public static event Action<Game> CheckpointReached;

        public void UpdateVisuals() => UpdateWorld(advanceSimulation: false);

        internal void UpdateVisualsIfMapScrolled()
        {
            var renderMap = Map?.RenderMap;
            if (renderMap != null &&
                (renderMap != lastRenderMap || renderMap.ScrollX != lastScrollX || renderMap.ScrollY != lastScrollY))
                UpdateVisuals();
        }

        void UpdateWorld(bool advanceSimulation, bool draw = true)
        {
            draw = draw && renderView != null && Online?.CatchingUp != true;
            if (draw)
            {
                var renderMap = Map?.RenderMap;
                if (renderMap?.UpdateWaves(Tick) is { } splash && !IsPaused)
                    audioInterface?.AudioFactory?.GetAudio()?.GetSoundPlayer()?.PlayTrack(
                        (int)Audio.Audio.TypeSfx.FishSplash, renderMap.GetPositionalSoundGain(splash, Render.RenderFishJump.LandingOffsetX));

                CheckMapScrolled();

                UpdateRoads();
                UpdateBorders();
                UpdateMapObjects();
            }
            else if (!advanceSimulation)
                return;

            if (advanceSimulation) UpdateFlags();
            UpdateBuildings(advanceSimulation, draw);
            UpdateSerfs(advanceSimulation, draw);
            if (advanceSimulation) CallRollAshore();
            // Draw the post-transfer stock. Showing the pre-update flag for a
            // frame would duplicate a load at pickup or hide it at drop-off.
            if (draw)
            {
                foreach (var pair in renderFlags)
                {
                    var position = pair.Key.Position;
                    if (mapScrolled || drawArea.Contains(position) || !pair.Value.Positioned)
                        pair.Value.Update(Tick, Map.RenderMap, position);
                }
            }
            if (!advanceSimulation)
                return;

            UpdateGameStats();

            if (audioInterface == null || Online?.CatchingUp == true)
                return;

            // Each update represents the same elapsed real time at every simulation speed.
            birdSoundCounter -= GameState.DEFAULT_GAME_SPEED;
            if (birdSoundCounter <= 0)
            {
                PlaySound(Audio.Audio.TypeSfx.BirdChirp0 + 4 * System.Random.Shared.Next(4));
                birdSoundCounter = System.Random.Shared.Next(1, 1025);
            }
        }

        void PlaySound(Audio.Audio.TypeSfx type)
        {
            if (IsPaused)
                return;

            audioInterface?.AudioFactory?.GetAudio()?.GetSoundPlayer()?.PlayTrack((int)type);
        }

        internal event Action<uint> CastleCaughtFire;

        internal void ReportCastleFire(uint owner)
        {
            if (Online is { } match && match.Tick < match.ReplayUntil) return;
            CastleCaughtFire?.Invoke(owner);
        }

        internal void PlayKnightVictory(MapPos position, bool female)
        {
            if (IsPaused || renderView?.DataSource is not Render.ICombatMotionSource || Map?.RenderMap is not { } map)
                return;

            var cue = female ? Audio.Audio.TypeSfx.KnightVictoryHighVoice : Audio.Audio.TypeSfx.KnightVictory;
            audioInterface?.AudioFactory?.GetAudio()?.GetSoundPlayer()?.PlayTrack((int)cue, map.GetBuildingSoundGain(position));
        }

        public void TogglePause()
        {
            if (state.GameSpeed != 0)
            {
                gameSpeedSave = state.GameSpeed;
                state.GameSpeed = 0;
            }
            else
            {
                state.GameSpeed = gameSpeedSave;
            }

            Log.Info.Write(ErrorSystemType.Game, $"Game speed: {state.GameSpeed}");
        }

        public uint GameSpeed => state.GameSpeed;
        public bool IsPaused => state.GameSpeed == 0;

        public int GameTypeValue => gameType;
        public int MissionLevel => missionLevel;
        public int TutorialLevel => tutorialLevel;

        public void SetGameType(int type, int level)
        {
            gameType = type;
            tutorialLevel = (type == (int)GameType.Tutorial) ? level : 0;
            missionLevel = (type == (int)GameType.Mission) ? level : 0;
        }

        /* The winner once the game is decided, -1 before. */
        public int WinningPlayer => winningPlayer;
        public bool IsGameEndPending => gameEndPending;
        // A checkpoint while the last duels finish must still show the result.
        internal uint? PendingVictorySeconds { get; set; }
        public void ClearGameEndPending()
        {
            gameEndPending = false;
            PendingVictorySeconds = null;
        }

        // Only new custom games select a condition. Older saves, missions and
        // online matches keep their original founding and victory rules.
        internal VictoryCondition? CustomVictory { get; set; }
        internal bool? CustomTribock { get; set; }
        // The world of one island: with ships, or a war on land surrounded by water. Not set in older games: with ships.
        internal bool? CustomShips { get; set; }
        internal bool AllMilitaryVictory => CustomVictory == VictoryCondition.AllMilitary;

        // A post holds land from its first garrison onwards, including during
        // a duel at its door. Unoccupied sites cannot be attacked.
        internal bool HoldsRealm(Building building) => !building.IsBurning &&
            (building.BuildingType == Building.Type.Castle ||
             AllMilitaryVictory && building.IsMilitary(false) && building.IsDone && building.IsActive);

        // The build overlay asks for every tile. Once a castle falls, remember
        // one surviving post and recheck its ownership and condition on use.
        readonly Building[] survivingPost = new Building[PlayerCapacity];

        internal bool IsRealmEliminated(Player player)
        {
            if (player == null || !player.HasCastle || !player.IsInGame || gameType == (int)GameType.Tutorial ||
                OwnCastleStands(player))
                return false;

            if (eliminated.Contains(player)) return true;
            if (AllMilitaryVictory)
            {
                ref var post = ref survivingPost[player.Index];
                if (post != null && post.Player == player.Index && HoldsRealm(post)) return false;
                post = Buildings.FirstOrDefault(b => b.Player == player.Index && HoldsRealm(b));
                if (post != null) return false;
            }
            else if (Buildings.Any(building => building.Player == player.Index && HoldsRealm(building)))
                return false;
            eliminated.Add(player);
            return true;
        }

        // The castle of a realm stands at Player.CastlePosition (set on founding and
        // on loading). A live own castle there is exactly what the scan would find.
        internal Building StandingCastle(Player player) =>
            player.CastlePosition < Map.TileCount &&
            GetBuildingAtPosition(player.CastlePosition) is { BuildingType: Building.Type.Castle, IsBurning: false } castle &&
            castle.Player == player.Index ? castle : null;

        bool OwnCastleStands(Player player) => StandingCastle(player) != null;

        internal MapPos RealmHome(Player player)
        {
            if (OwnCastleStands(player)) return player.CastlePosition;
            return IsRealmEliminated(player) ? Global.INVALID_MAPPOS :
                survivingPost[player.Index]?.Position ?? Global.INVALID_MAPPOS;
        }

        // Players whose scan found no stronghold. Runtime only, cleared on loading.
        readonly HashSet<Player> eliminated = new HashSet<Player>(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// Whether the player may give orders on the map (2.3.77, I1). A person whose
        /// realm is out (<see cref="IsRealmEliminated"/>) only watches: no building,
        /// flags, roads, demolition, geologists, attacks, patrols or carrier
        /// promotions, the same as a realm without a castle before its founding. What
        /// still stands keeps working as the engine runs it until it is taken, and the
        /// game menu (settings of the realm, statistics, save, quit, speed) stays.
        /// In castle games the original AI behaviour remains unchanged.
        /// O(1): the castle of a realm is always at
        /// <see cref="Player.CastlePosition"/> (set on founding and on loading; after
        /// loading a realm whose castle is gone it is out of range), so this is the negation of
        /// <see cref="IsRealmEliminated"/> for people without its scan of all
        /// buildings (the build overlay asks for every tile).
        /// </summary>
        internal bool TakesOrders(Player player) =>
            player != null && (AllMilitaryVictory ? !IsRealmEliminated(player) :
            player.IsAI || !player.HasCastle || !player.IsInGame ||
            gameType == (int)GameType.Tutorial || OwnCastleStands(player));

        /// <summary>
        /// The human player's castle fell while two or more rivals fight on: show
        /// the defeat once, with the choice to keep watching or to leave. A result
        /// with a winner (<see cref="IsGameEndPending"/>) replaces it.
        /// </summary>
        internal bool IsDefeatPending(Player player) => player != null && defeatPending.Contains(player.Index);

        /// <summary>Takes the pending defeat of the player, true exactly once.</summary>
        internal bool TakeDefeatPending(Player player) => player != null && defeatPending.Remove(player.Index);

        void UpdateDefeats()
        {
            if (winningPlayer >= 0 || gameType == (int)GameType.Tutorial)
                return;

            foreach (var player in Players)
            {
                if (player.IsAI || defeatNoticed.Contains(player.Index) || !IsRealmEliminated(player))
                    continue;

                defeatNoticed.Add(player.Index);
                defeatPending.Add(player.Index);
            }
        }

        public void Pause()
        {
            if (state.GameSpeed != 0)
            {
                gameSpeedSave = state.GameSpeed;
                state.GameSpeed = 0;
                Log.Info.Write(ErrorSystemType.Game, $"Game speed: {state.GameSpeed}");
            }
        }

        public void Resume()
        {
            if (state.GameSpeed == 0)
            {
                state.GameSpeed = gameSpeedSave;
                Log.Info.Write(ErrorSystemType.Game, $"Game speed: {state.GameSpeed}");
            }
        }

        public void IncreaseSpeed()
        {
            if (state.GameSpeed < Global.MAX_GAME_SPEED)
            {
                ++state.GameSpeed;
                Log.Info.Write(ErrorSystemType.Game, $"Game speed: {state.GameSpeed}");
            }
        }

        public void DecreaseSpeed()
        {
            if (state.GameSpeed == 1)
                Pause();
            else if (state.GameSpeed > 1)
            {
                --state.GameSpeed;
                Log.Info.Write(ErrorSystemType.Game, $"Game speed: {state.GameSpeed}");
            }
        }

        public void SetSpeed(uint speed)
        {
            if (speed == 0)
                Pause();
            else
                state.GameSpeed = Convert.ToUInt16(speed);
        }
        
        public void ResetSpeed()
        {
            state.GameSpeed = GameState.DEFAULT_GAME_SPEED;
            Log.Info.Write(ErrorSystemType.Game, $"Game speed: {state.GameSpeed}");
        }

        public void MaximizeSpeed()
        {
            state.GameSpeed = Global.MAX_GAME_SPEED;
            Log.Info.Write(ErrorSystemType.Game, $"Game speed: {state.GameSpeed}");
        }

        // Prepare a ground analysis at position. 
        internal void PrepareGroundAnalysis(MapPos position, uint[] estimates)
        {
            const uint groundAnalysisRadius = 25;

            for (int i = 0; i < 5; ++i)
                estimates[i] = 0;

            // Sample the cursor position with maximum weighting. 
            GetResourceEstimate(position, groundAnalysisRadius, estimates);

            // Move outward in a spiral around the initial position.
            // The weighting of the samples attenuates linearly
            // with the distance to the center.
            for (uint i = 0; i < groundAnalysisRadius - 1; ++i)
            {
                position = Map.MoveRight(position);

                var cycle = new DirectionCycleCW(Direction.Down, 6);

                foreach (var direction in cycle)
                {
                    for (uint j = 0; j < i + 1; ++j)
                    {
                        GetResourceEstimate(position, groundAnalysisRadius - i, estimates);
                        position = Map.Move(position, direction);
                    }
                }
            }

            // Process the samples. 
            for (int i = 0; i < 5; ++i)
            {
                estimates[i] >>= 4;
                estimates[i] = Math.Min(estimates[i], 999);
            }
        }

        internal bool SendGeologist(Flag destination)
        {
            if (destination == null || !OwnsSurveyStart(destination.Player, destination.Position))
                return false;

            // Legacy flag commands can still choose a nearby site without a road connection.
            var site = Map.FindSpotNear(destination.Position, 4, (_, pos) => OwnsSurveyStart(destination.Player, pos) && CanSurvey(pos),
                (map, pos) => map.Distance(destination.Position, pos) + (Serf.IsSurveyMountain(map, pos) ? 0 : 5), 1);
            return SendGeologist(GetPlayer(destination.Player), site);
        }

        // Only the first sample is a player order. Walking and follow-up
        // samples must remain possible beyond the border, including after load.
        internal bool OwnsSurveyStart(uint player, uint site) => site < Map.TileCount &&
            Map.HasOwner(site) && Map.GetOwner(site) == player;

        internal bool CanSurvey(uint target) => target < Map.TileCount &&
            Map.GetObject(target) == Map.Object.None && !Map.IsInWater(target);

        internal IEnumerable<Flag> SurveyStocks(Player player, uint target)
        {
            return GetPlayerInventories(player).Select(stock => GetFlag(stock.Flag))
                .Where(flag => flag != null && flag.Player == player.Index &&
                    flag.Building is { IsBurning: false, Inventory: not null } building &&
                    building.Player == player.Index && (building.IsDone || building.BuildingType == Building.Type.Castle))
                .OrderBy(flag => Map.Distance(flag.Position, target));
        }

        internal const int MaxGeologists = 3;
        // Rule 39: every finished warehouse allows one more.
        internal int GeologistLimit(Player player) => MaxGeologists + (RulesV39
            ? GetPlayerBuildings(player).Count(b => b.BuildingType == Building.Type.Stock && b.IsDone && !b.IsBurning) : 0);
        internal enum SurveyResult { Sent, Blocked, Pending, Unavailable, Unreachable, Limit, Outside }

        internal bool SendGeologist(Player player, uint target) =>
            OrderSurvey(player, target, false, out _) == SurveyResult.Sent;

        internal SurveyResult OrderSurvey(Player player, uint target, bool allowNearby, out Serf dispatched,
            bool spread = false, List<uint> previewReservations = null)
        {
            dispatched = null;
            if (player == null || GetPlayer(player.Index) != player || target >= Map.TileCount ||
                Map.IsInWater(target) || Map.HasBuilding(target) || !TakesOrders(player))
                return SurveyResult.Blocked;

            if (!OwnsSurveyStart(player.Index, target)) return SurveyResult.Outside;

            // A summit cross, boulder or flag marks an area. Never overwrite it
            // with a sign. Precise orders from the AI keep their original site.
            var people = GetPlayerSerfs(player).Where(s => s.SerfType == Serf.Type.Geologist).ToList();
            var assigned = people.Select(s => s.SurveyDestination).ToHashSet();
            if (previewReservations != null) assigned.UnionWith(previewReservations);
            if (!spread && assigned.Contains(target)) return SurveyResult.Pending;
            // Queued and returning workers count too. Older saves may have
            // more specialists in stock, but the limit holds for them as well.
            int limit = GeologistLimit(player);
            if (people.Count(s => s.SerfState != Serf.State.IdleInStock) + (previewReservations?.Count ?? 0) >= limit)
                return SurveyResult.Limit;
            IEnumerable<uint> sites = new[] { target };
            if (!CanSurvey(target) || (spread && assigned.Contains(target)))
            {
                if (!allowNearby) return SurveyResult.Blocked;
                const int radius = 3;
                sites = Enumerable.Range(1, 3 * radius * (radius + 1))
                    .Select(i => Map.PositionAddSpirally(target, (uint)i))
                    .Where(site => OwnsSurveyStart(player.Index, site) && CanSurvey(site))
                    .Where(site => !spread || !assigned.Contains(site))
                    .OrderBy(site => Map.Distance(target, site))
                    .ThenByDescending(site => Serf.IsSurveyMountain(Map, site));
            }

            // Rule 76: who sits idle on another island cannot come, so a warehouse here may train its own.
            bool Near(Serf s, Flag flag) => s.SerfState != Serf.State.IdleInStock ||
                GetInventory(s.IdleInStockInventoryIndex) is not { } home || Map.IsleAt(GetBuilding(home.Building).Position) == Map.IsleAt(flag.Position);

            // Reuse all idle geologists, including those not cached between ticks.
            var idle = people.Where(s => s.SerfState == Serf.State.IdleInStock)
                .ToLookup(s => s.IdleInStockInventoryIndex);
            var sources = SurveyStocks(player, target).Select(flag =>
            {
                var stock = flag.Building.Inventory;
                var worker = idle[stock.Index].OrderByDescending(s => s.Index == stock.GetSerfIndex(s.SerfType)).FirstOrDefault();
                return (flag, stock, worker, unreachable: new HashSet<uint>());
            }).Where(source => source.worker != null || (RulesV76 ? people.Count(s => Near(s, source.flag)) : people.Count) < limit &&
                (source.stock.AvailableWorkerCount > 0 || source.flag.AcceptsSerfs()))
              .OrderByDescending(source => source.worker != null).ToList();

            var result = SurveyResult.Blocked;
            foreach (uint site in sites)
            {
                if (assigned.Contains(site)) return SurveyResult.Pending;
                if (sources.Count == 0) return SurveyResult.Unavailable;
                result = SurveyResult.Unreachable;
                foreach (var (flag, stock, idleWorker, unreachable) in sources)
                {
                    if (!Serf.TrySurveyStep(Map, site, flag.Position, false, out _, unreachable)) continue;
                    // A browser may be waiting for several orders to reach their
                    // authoritative tick. Preview only, without drawing from stock.
                    if (previewReservations != null)
                    {
                        previewReservations.Add(site);
                        return SurveyResult.Sent;
                    }
                    var worker = idleWorker ?? stock.CallCivilian(Serf.Type.Geologist);
                    if (worker == null || (idleWorker != null && !stock.CallOutSerf(idleWorker)))
                        return SurveyResult.Unavailable;
                    worker.StartSurvey(stock, site);
                    dispatched = worker;
                    return SurveyResult.Sent;
                }
            }
            return result;
        }

        /// <summary>
        /// Return the height that is needed before a large building can be built.
        /// Returns negative if the needed height cannot be reached.
        /// </summary>
        /// <param name="position"></param>
        /// <returns></returns>
        internal int GetLevelingHeight(MapPos position)
        {
            // Find min and max height 
            uint heightMin = 31;
            uint heightMax = 0;

            for (uint i = 0; i < 12; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, 7u + i);
                var adjacentHeight = Map.GetHeight(adjacentPosition);

                if (heightMin > adjacentHeight)
                    heightMin = adjacentHeight;
                if (heightMax < adjacentHeight)
                    heightMax = adjacentHeight;
            }

            // Adjust for height of adjacent unleveled buildings 
            for (uint i = 0; i < 18; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, 19u + i);

                if (Map.GetObject(adjacentPosition) == Map.Object.LargeBuilding)
                {
                    var building = Buildings[Map.GetObjectIndex(adjacentPosition)];

                    if (building.IsLeveling)
                    {
                        // Leveling in progress 
                        uint height = building.Level;

                        if (heightMin > height)
                            heightMin = height;
                        if (heightMax < height)
                            heightMax = height;
                    }
                }
            }

            // Return if height difference is too big 
            if (heightMax - heightMin >= 9)
                return -1;

            // Calculate "mean" height. Height of center is added twice. 
            uint heightMean = Map.GetHeight(position);

            for (uint i = 0; i < 7; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, i);

                heightMean += Map.GetHeight(adjacentPosition);
            }

            heightMean >>= 3;

            // Calcualte height after leveling 
            uint heightNewMin = Math.Max((heightMax > 4) ? (heightMax - 4) : 1, 1);
            uint heightNewmax = heightMin + 4;
            uint heightNew = Misc.Clamp(heightNewMin, heightMean, heightNewmax);

            return (int)heightNew;
        }

        /// <summary>
        /// Check whether military buildings are allowed at position.
        /// </summary>
        /// <param name="position"></param>
        /// <returns></returns>
        internal bool CanBuildMilitary(MapPos position, Player player)
        {
            // Check that no military buildings are nearby 
            for (uint i = 0; i < 1 + 6 + 12; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, i);

                if (Map.HasBuilding(adjacentPosition))
                {
                    var building = Buildings[Map.GetObjectIndex(adjacentPosition)];

                    // A burning enemy post no longer keeps its distance.
                    if (building.IsMilitary() && !(BurnSiteRules && building.IsBurning &&
                        player != null && !AreAllies(building.Player, player.Index)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Checks whether a small building is possible at position.
        /// </summary>
        /// <param name="position"></param>
        /// <returns></returns>
        internal bool CanBuildSmall(MapPos position)
        {
            return MapTypesWithin(position, Map.Terrain.Grass0, Map.Terrain.Grass3);
        }

        /// <summary>
        /// Checks whether a mine is possible at position.
        /// </summary>
        /// <param name="position"></param>
        /// <returns></returns>
        internal bool CanBuildMine(MapPos position)
        {
            bool canBuild = false;

            Map.Terrain[] types = new Map.Terrain[]
            {
                Map.TypeDown(position),
                Map.TypeUp(position),
                Map.TypeDown(Map.MoveLeft(position)),
                Map.TypeUp(Map.MoveUpLeft(position)),
                Map.TypeDown(Map.MoveUpLeft(position)),
                Map.TypeUp(Map.MoveUp(position))
            };

            for (int i = 0; i < 6; ++i)
            {
                if (types[i] >= Map.Terrain.Tundra0 && types[i] <= Map.Terrain.Snow0)
                {
                    canBuild = true;
                }
                else if (!(types[i] >= Map.Terrain.Grass0 &&
                           types[i] <= Map.Terrain.Grass3))
                {
                    return false;
                }
            }

            return canBuild;
        }

        /// <summary>
        /// Checks whether a large building is possible at position.
        /// </summary>
        /// <param name="position"></param>
        /// <returns></returns>
        internal bool CanBuildLarge(MapPos position)
        {
            // Check that surroundings are passable by serfs. 
            for (uint i = 0; i < 6; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, 1 + i);
                var adjacentSpace = Map.MapSpaceFromObject[(int)Map.GetObject(adjacentPosition)];

                if (adjacentSpace >= Map.Space.Semipassable)
                    return false;
            }

            // Check that buildings in the second shell aren't large or castle. 
            for (uint i = 0; i < 12; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, 7u + i);

                if (Map.GetObject(adjacentPosition) >= Map.Object.LargeBuilding &&
                    Map.GetObject(adjacentPosition) <= Map.Object.Castle)
                {
                    return false;
                }
            }

            // Check if center hexagon is not type grass. 
            if (Map.TypeUp(position) != Map.Terrain.Grass1 ||
                Map.TypeDown(position) != Map.Terrain.Grass1 ||
                Map.TypeDown(Map.MoveLeft(position)) != Map.Terrain.Grass1 ||
                Map.TypeUp(Map.MoveUpLeft(position)) != Map.Terrain.Grass1 ||
                Map.TypeDown(Map.MoveUpLeft(position)) != Map.Terrain.Grass1 ||
                Map.TypeUp(Map.MoveUp(position)) != Map.Terrain.Grass1)
            {
                return false;
            }

            // Check that leveling is possible 
            if (GetLevelingHeight(position) < 0)
                return false;

            return true;
        }

        internal bool CanBuildAnyBuilding(MapPos position, Player player) =>
            CanBuildAtSite(position, player) && (CanBuildSmall(position) || CanBuildMine(position));

        internal bool CanBuildAtSite(MapPos position, Player player)
        {
            if (OccupiedByTribock(position) || Map.IsQuay(position) || !CanPlayerBuild(position, player) || Map.Paths(position) != 0 ||
                Map.MapSpaceFromObject[(int)Map.GetObject(position)] != Map.Space.Open)
                return false;

            var flagPosition = Map.MoveDownRight(position);
            return Map.HasFlag(flagPosition) || CanBuildFlag(flagPosition, player);
        }

        /// <summary>
        /// Checks whether a building of the specified type is possible at position.
        /// </summary>
        /// <param name="position"></param>
        /// <param name="type"></param>
        /// <param name="player"></param>
        /// <returns></returns>
        internal bool CanBuildBuilding(MapPos position, Building.Type type, Player player)
        {
            return BuildingAvailableTo(type, player) && CanBuildAtSite(position, player) &&
                BuildingFitsSite(position, type, player);
        }

        // For a read-only batch that checked the trade and the site's flag once.
        internal bool BuildingFitsSite(MapPos position, Building.Type type, Player player)
        {
            if (Tribocks.Count != 0 && BlocksWagon(position, type)) return false;
            // Check if building size is possible. 
            switch (type)
            {
                case Building.Type.Fisher:
                case Building.Type.Lumberjack:
                case Building.Type.Stonecutter:
                case Building.Type.Forester:
                case Building.Type.Hut:
                case Building.Type.Mill:
                case Building.Type.Residence:
                case Building.Type.Merchant:
                case Building.Type.Bowyer:
                    if (!CanBuildSmall(position))
                        return false;
                    break;
                case Building.Type.StoneMine:
                case Building.Type.CoalMine:
                case Building.Type.IronMine:
                case Building.Type.GoldMine:
                    if (!CanBuildMine(position))
                        return false;
                    break;
                case Building.Type.Stock:
                case Building.Type.Farm:
                case Building.Type.Butcher:
                case Building.Type.PigFarm:
                case Building.Type.Baker:
                case Building.Type.Sawmill:
                case Building.Type.SteelSmelter:
                case Building.Type.WeaponSmith:
                case Building.Type.Tower:
                case Building.Type.Fortress:
                case Building.Type.GoldSmelter:
                case Building.Type.TrainingArena:
                case Building.Type.Brewery:
                case Building.Type.Tavern:
                    if (!CanBuildLarge(position))
                        return false;
                    break;
                case Building.Type.Harbour:
                case Building.Type.Shipyard:
                    if (!CanBuildSeaHouse(position, type, player))
                        return false;
                    break;
                default:
                    Debug.NotReached();
                    break;
            }

            // Check if military building is possible 
            if ((type == Building.Type.Hut ||
                 type == Building.Type.Tower ||
                 type == Building.Type.Fortress) &&
                !CanBuildMilitary(position, player))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Checks whether a castle can be built by player at position.
        /// </summary>
        /// <param name="position"></param>
        /// <param name="player"></param>
        /// <returns></returns>
        internal bool CanBuildCastle(MapPos position, Player player)
        {
            if (player.HasCastle || BlocksWagon(position, Building.Type.Castle))
                return false;

            // Check owner of land around position 
            for (uint i = 0; i < 7; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, i);

                if (Map.HasOwner(adjacentPosition))
                    return false;
            }

            // Check that land is clear at position 
            if (Map.MapSpaceFromObject[(int)Map.GetObject(position)] != Map.Space.Open ||
                Map.Paths(position) != 0)
            {
                return false;
            }

            var flagPosition = Map.MoveDownRight(position);

            // Check that land is clear at position 
            if (Map.MapSpaceFromObject[(int)Map.GetObject(flagPosition)] != Map.Space.Open ||
                Map.Paths(flagPosition) != 0)
            {
                return false;
            }

            return CanBuildLarge(position);
        }

        internal bool CanBuildFlag(MapPos position, Player player)
        {
            return TakesOrders(player) && !OccupiedByTribock(position) && !Map.IsQuay(position) && Map.CanBuildFlag(position, player.Index);
        }

        /// <summary>
        /// Check whether player is allowed to build anything
        /// at position. To determine if the initial castle can
        /// be built use <see cref="CanBuildCastle()"/> instead.
        /// 
        /// TODO Existing buildings at position should be
        /// disregarded so this can be used to determine what
        /// can be built after the existing building has been
        /// demolished.
        /// </summary>
        /// <param name="position">Position to check</param>
        /// <param name="player">Player who wants to build</param>
        /// <returns></returns>
        internal bool CanPlayerBuild(MapPos position, Player player)
        {
            if (!player.HasCastle || !TakesOrders(player))
                return false;

            // Check owner of land around position 
            for (uint i = 0; i < 7; ++i)
            {
                var adjacentPosition = Map.PositionAddSpirally(position, i);

                if (!Map.HasOwner(adjacentPosition) || Map.GetOwner(adjacentPosition) != player.Index)
                {
                    return false;
                }
            }

            if (Map.IsReef(position)) return false;

            // Check whether cursor is in water 
            if (Map.TypeUp(position) <= Map.Terrain.Water3 &&
                Map.TypeDown(position) <= Map.Terrain.Water3 &&
                Map.TypeDown(Map.MoveLeft(position)) <= Map.Terrain.Water3 &&
                Map.TypeUp(Map.MoveUpLeft(position)) <= Map.Terrain.Water3 &&
                Map.TypeDown(Map.MoveUpLeft(position)) <= Map.Terrain.Water3 &&
                Map.TypeUp(Map.MoveUp(position)) <= Map.Terrain.Water3)
            {
                return false;
            }

            // Check that no paths are blocking. 
            if (Map.Paths(position) != 0)
                return false;

            return true;
        }

        /// <summary>
        /// Test whether a given road can be constructed by player. The final
        /// destination will be returned in destination, and water will be set if the
        /// resulting path is a water path.
        /// 
        /// This will return success even if the destination does _not_ contain
        /// a flag, and therefore partial paths can be validated with this function.
        /// </summary>
        /// <param name="road">Road that should be built</param>
        /// <param name="player">Player who wants to build the road</param>
        /// <param name="destination"></param>
        /// <param name="water"></param>
        /// <param name="endThere"></param>
        /// <returns></returns>
        internal int CanBuildRoad(Road road, Player player, ref MapPos destination, ref bool water, bool endThere = false, bool splitAtEnd = false)
        {
            // Follow along path to other flag. Test along the way
            // whether the path is on ground or in water.
            var position = road.StartPosition;
            int test = 0;

            if (!Map.HasOwner(position) || Map.GetOwner(position) != player.Index || !Map.HasFlag(position))
            {
                return 0;
            }

            var directions = road.Directions.Reverse();
            int directionCount = road.Directions.Count;
            int directionCounter = 0;
            var visited = splitAtEnd ? new HashSet<MapPos> { position } : null;

            foreach (var direction in directions)
            {
                ++directionCounter;

                bool junction = splitAtEnd && directionCounter == directionCount;
                if (junction ? !Map.CanRoadEndOnExistingRoad(position, direction, player.Index)
                    : !Map.IsRoadSegmentValid(position, direction, endThere && directionCounter == directionCount))
                {
                    return -1;
                }

                if (Map.RoadSegmentInWater(position, direction))
                {
                    test |= Misc.Bit(1);
                }
                else
                {
                    test |= Misc.Bit(0);
                }

                position = Map.Move(position, direction);

                if (OccupiedByTribock(position)) return 0;
                // Do not split a working road for an invalid or self-crossing approach.
                if (visited != null && !visited.Add(position)) return 0;

                // Check that owner is correct, and that only the destination has a flag.
                if (!Map.HasOwner(position) || Map.GetOwner(position) != player.Index ||
                    (Map.HasFlag(position) && directionCounter != directionCount))
                {
                    return 0;
                }
            }

            destination = position;

            // Bit 0 indicates a ground path, bit 1 indicates
            // a water path. Abort if path went through both
            // ground and water.
            bool inWater = false;

            if (Misc.BitTest(test, 1))
            {
                inWater = true;

                if (Misc.BitTest(test, 0))
                    return 0;
            }

            water = inWater;

            return 1;
        }

        /// <summary>
        /// Check whether flag can be demolished.
        /// </summary>
        /// <param name="position"></param>
        /// <param name="player"></param>
        /// <returns></returns>
        internal bool CanDemolishFlag(MapPos position, Player player)
        {
            if (HasBridgeBank(position)) return false;
            if (Map.GetObject(position) != Map.Object.Flag)
                return false;

            var flag = Flags[Map.GetObjectIndex(position)];

            if (flag.HasBuilding)
            {
                return false;
            }

            // Only the owner removes a flag, also a lone one (R3-Core item 5: a lone flag
            // of another realm used to pass before this check).
            if (flag.Player != player.Index)
                return false;

            // A person who only watches keeps the flags on the own land. A lone flag
            // left on land another realm took is still cleared (Building demolition).
            if (!TakesOrders(player) && Map.GetOwner(position) == player.Index)
                return false;

            if (Map.Paths(position) == 0)
                return true;

            return flag.CanDemolish();
        }

        /// <summary>
        /// Check whether road can be demolished.
        /// </summary>
        internal bool CanDemolishRoad(MapPos position, Player player, Direction edge = Direction.None)
        {
            if (!TakesOrders(player) || !Map.HasOwner(position) || Map.GetOwner(position) != player.Index)
            {
                return false;
            }

            var route = Map.PathsThrough(position, edge);
            if (route == 0 ||
                Map.HasFlag(position) ||
                Map.HasBuilding(position))
            {
                return false;
            }

            // An occupied ferry has no safe disembarkation in open water.
            // Check both halves and both landing points again on confirmation.
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                if (!Misc.BitTest(route, (int)direction) || !Map.RoadSegmentInWater(position, direction)) continue;
                if (GetSerfAtPosition(position) is { Passenger: not null } here && here.OnRoute(direction)) return false;
                var current = position;
                var heading = direction;
                for (int i = 0; i < Road.MaxLength; ++i)
                {
                    current = Map.Move(current, heading);
                    var boat = GetSerfAtPosition(current);
                    if (Map.HasFlag(current))
                    {
                        if (boat?.Passenger != null && (boat.WalkingDirection + 6) % 6 == (int)heading.Reverse())
                            return false;
                        break;
                    }
                    if (boat?.Passenger != null && boat.OnRoute(heading.Reverse())) return false;
                    var next = Map.NextPathDirection(current, heading.Reverse());
                    if (next == Direction.None) break;
                    heading = next;
                }
            }
            return true;
        }

        /// <summary>
        /// Construct a road specified by a source and a list of directions.
        /// </summary>
        /// <param name="road"></param>
        /// <param name="player"></param>
        /// <param name="roadEndsThere"></param>
        /// <returns></returns>
        internal bool BuildRoad(Road road, Player player, bool roadEndsThere = false, bool splitAtEnd = false)
        {
            if (road.Length == 0 || road.Length > Road.MaxLength || !TakesOrders(player))
                return false;

            uint destination = 0;
            bool waterPath = false;

            if (CanBuildRoad(road, player, ref destination, ref waterPath, roadEndsThere, splitAtEnd) != 1)
                return false;

            // Validate the full approach before splitting the transport link.
            if (splitAtEnd ? !BuildFlag(destination, player) : !Map.HasFlag(destination))
                return false;

            var directions = road.Directions;
            var outDirection = directions.Last();
            var inDirection = directions.Peek().Reverse();

            // Actually place road segments 
            if (!Map.PlaceRoadSegments(road))
            {
                if (splitAtEnd) DemolishFlag(destination, player);
                return false;
            }

            // Stubble is open ground. A road replaces it, no field lies on a road.
            if (RulesV60)
            {
                uint tile = road.StartPosition;
                foreach (var step in directions.Reverse())
                {
                    tile = Map.Move(tile, step);
                    if (Map.GetObject(tile) == Map.Object.FieldExpired) Map.SetObject(tile, Map.Object.None, -1);
                }
            }

            // Connect flags 
            var sourceFlag = GetFlagAtPosition(road.StartPosition);
            var destinationFlag = GetFlagAtPosition(destination);

            sourceFlag.LinkWithFlag(destinationFlag, waterPath, inDirection, outDirection, road);

            return true;
        }

        // Build flag at position. 
        internal bool BuildFlag(MapPos position, Player player)
        {
            if (!CanBuildFlag(position, player))
            {
                return false;
            }

            return PlaceFlag(position, player);
        }

        // Build a flag without checking the site. 
        internal bool PlaceFlag(MapPos position, Player player)
        {
            var flag = Flags.Allocate();

            if (flag == null)
                return false;

            flag.Player = player.Index;
            flag.Position = position;
            Map.SetObject(position, Map.Object.Flag, (int)flag.Index);

            if (Map.Paths(position) != 0)
            {
                BuildFlagSplitPath(position);
            }

            return true;
        }

        // Build building at position. 
        internal bool BuildBuilding(MapPos position, Building.Type type, Player player)
        {
            if (!CanBuildBuilding(position, type, player))
            {
                return false;
            }

            if (type == Building.Type.Stock)
            {
                // TODO Check that more stocks are allowed to be built 
            }

            return PlaceBuilding(position, type, player) != null;
        }

        // Build a building and its flag without checking the site, as the
        // original's game_build_building, which relies on the map cursor type. 
        internal Building PlaceBuilding(MapPos position, Building.Type type, Player player)
        {
            if (!BuildingAvailableTo(type, player)) return null;
            var building = Buildings.Allocate();

            if (building == null)
            {
                return null;
            }

            var flagPosition = Map.MoveDownRight(position);
            var flag = GetFlagAtPosition(flagPosition);

            // TODO: Sometimes there is no flag but a path in only one direction. This should not happen.

            if (flag == null)
            {
                if (!PlaceFlag(flagPosition, player))
                {
                    Buildings.Erase(building.Index);
                    return null;
                }

                flag = GetFlagAtPosition(flagPosition);
            }

            uint flagIndex = flag.Index;

            building.Level = (uint)GetLevelingHeight(position);
            building.Position = position;

            var mapObject = building.StartBuilding(type, CanFoundMonument(player.Index, type));
            player.BuildingFounded(building);

            bool splitPath = false;

            if (Map.GetObject(flagPosition) != Map.Object.Flag)
            {
                flag.Player = player.Index;
                splitPath = Map.Paths(flagPosition) != 0;
            }
            else
            {
                flagIndex = Map.GetObjectIndex(flagPosition);
                flag = Flags[flagIndex];
            }

            flag.Position = flagPosition;
            building.LinkFlag(flagIndex);
            flag.LinkBuilding(building);

            flag.ClearFlags();

            Map.ClearIdleSerf(position);

            Map.SetObject(position, mapObject, (int)building.Index);
            Map.AddPath(position, Direction.DownRight);

            if (Map.GetObject(flagPosition) != Map.Object.Flag)
            {
                Map.SetObject(flagPosition, Map.Object.Flag, (int)flagIndex);
            }

            Map.AddPath(flagPosition, Direction.UpLeft);

            if (splitPath)
                BuildFlagSplitPath(flagPosition);

            if (IsSeaHouse(type)) OpenSeaPlace(building);
            return building;
        }

        // Build castle at position. 
        internal bool BuildCastle(MapPos position, Player player)
        {
            if (!CanBuildCastle(position, player))
            {
                return false;
            }

            var inventory = Inventories.Allocate();

            if (inventory == null)
            {
                return false;
            }

            var castle = Buildings.Allocate();

            if (castle == null)
            {
                Inventories.Erase(inventory.Index);
                return false;
            }

            var flag = Flags.Allocate();

            if (flag == null)
            {
                Buildings.Erase(castle.Index);
                Inventories.Erase(inventory.Index);
                return false;
            }

            castle.Inventory = inventory;

            inventory.Building = castle.Index;
            inventory.Flag = flag.Index;
            inventory.Player = player.Index;
            inventory.ApplySuppliesPreset(player.InitialSupplies);
            if (Map.Geometry.Archipelago) StockForTheSea(inventory);

            /* Supplies of the tutorials (Amiga game_build_castle @0x15574). */
            if (gameType == (int)GameType.Tutorial)
            {
                switch (tutorialLevel)
                {
                    case 2:
                        inventory.SetCountOf(Resource.Type.Lumber, 0);
                        break;
                    case 3:
                        inventory.SetCountOf(Resource.Type.Pig, 0);
                        inventory.SetCountOf(Resource.Type.Wheat, 0);
                        inventory.SetCountOf(Resource.Type.Flour, 0);
                        break;
                    case 4:
                        inventory.SetCountOf(Resource.Type.IronOre, 0);
                        inventory.SetCountOf(Resource.Type.Coal, 0);
                        inventory.SetCountOf(Resource.Type.GoldOre, 0);
                        break;
                    case 5:
                        inventory.SetCountOf(Resource.Type.Steel, 200);
                        inventory.SetCountOf(Resource.Type.Coal, 200);
                        break;
                    case 6:
                        inventory.SetCountOf(Resource.Type.GoldBar, 30);
                        break;
                    default:
                        break;
                }
            }

            AddGoldTotal((int)inventory.GetCountOf(Resource.Type.GoldBar));
            AddGoldTotal((int)inventory.GetCountOf(Resource.Type.GoldOre));

            castle.Position = position;
            flag.Position = Map.MoveDownRight(position);
            castle.Player = player.Index;
            castle.StartBuilding(Building.Type.Castle);

            flag.Player = player.Index;
            flag.SetAcceptsSerfs(true);
            flag.SetHasInventory();
            flag.SetAcceptsResources(true);
            castle.LinkFlag(flag.Index);
            flag.LinkBuilding(castle);

            // Level land in hexagon below castle 
            uint height = (uint)GetLevelingHeight(position);
            Map.SetHeight(position, height);

            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                Map.SetHeight(Map.Move(position, direction), height);
            }

            Map.SetObject(position, Map.Object.Castle, (int)castle.Index);
            Map.AddPath(position, Direction.DownRight);

            Map.SetObject(Map.MoveDownRight(position), Map.Object.Flag, (int)flag.Index);
            Map.AddPath(Map.MoveDownRight(position), Direction.UpLeft);

            UpdateLandOwnership(position);

            player.BuildingFounded(castle);

            castle.UpdateMilitaryFlagState();

            player.CastlePosition = position;
            PlaceMissionWorkshops();

            if (player.Index == 0) SendMissionLesson(true);
            return true;
        }

        // Demolish road at position. 
        internal bool DemolishRoad(MapPos position, Player player, Direction edge = Direction.None)
        {
            if (!CanDemolishRoad(position, player, edge))
                return false;

            return DemolishRoad(position, edge);
        }

        internal bool DemolishFlag(MapPos position, Player player)
        {
            if (!CanDemolishFlag(position, player))
                return false;

            return DemolishFlag(position);
        }

        // Demolish building at position. 
        internal bool DemolishBuilding(MapPos position, Player player)
        {
            var building = Buildings[Map.GetObjectIndex(position)];

            if (building.Player != player.Index || !TakesOrders(player))
                return false;

            if (building.IsBurning)
                return false;

            return DemolishBuilding(position, immediate: RulesV48 && building.UnstartedSite);
        }

        internal void SetInventoryResourceMode(Inventory inventory, Inventory.Mode mode)
        {
            var flag = Flags[inventory.Flag];

            inventory.ResourceMode = mode;

            if (mode > 0)
            {
                flag.SetAcceptsResources(false);

                // Clear destination of serfs with resources destined
                // for this inventory.
                var destination = flag.Index;

                foreach (var serf in Serfs.ToList())
                {
                    serf.ClearDestination2(destination);
                }

                ResetQueuedDeliveries(flag);
            }
            else
            {
                flag.SetAcceptsResources(flag.HasInventory());
            }
        }

        internal void SetInventorySerfMode(Inventory inventory, Inventory.Mode mode)
        {
            var flag = Flags[inventory.Flag];

            inventory.SerfMode = mode;

            if (mode > 0)
            {
                flag.SetAcceptsSerfs(false);

                // Clear destination of serfs destined for this inventory. 
                var destination = flag.Index;

                foreach (var serf in Serfs.ToList())
                {
                    serf.ClearDestination(destination);
                }
            }
            else
            {
                flag.SetAcceptsSerfs(flag.HasInventory());
            }
        }

        #endregion


        #region Internal interface

        // Initialize land ownership for whole map. 
        void InitLandOwnership()
        {
            foreach (var building in Buildings.ToList())
            {
                if (building.IsMilitary() || building.BuildingType == Building.Type.Harbour)
                {
                    UpdateLandOwnership(building.Position, restoring: true);
                }
            }

            // Every border once, not again with each post.
            if (renderView != null)
                foreach (var tile in Map.Geometry)
                    UpdateBorders(tile, fresh: true);
            UpdateBorders();
        }

        void InitLandOwnershipPreservingThreatLevels()
        {
            // The owners of the land are not saved: computed again from the military
            // buildings. That would also update the threat levels of the military
            // buildings, which the game updates only when the land near them
            // changes: they stay as saved.
            var threatLevels = new Dictionary<uint, byte>();
            foreach (var building in Buildings.ToList())
            {
                threatLevels[building.Index] = (byte)building.ThreatLevel;
            }

            InitLandOwnership();

            foreach (var building in Buildings.ToList())
            {
                if (threatLevels.TryGetValue(building.Index, out byte level))
                {
                    building.ThreatLevel = level;
                }
            }
        }

        static readonly int[] militaryInfluence = new int[]
        {
            0, 1, 2, 4, 7, 12, 18, 29, -1, -1,      // hut 
            0, 3, 5, 8, 11, 15, 22, 30, -1, -1,     // tower 
            0, 6, 10, 14, 19, 23, 27, 31, -1, -1,   // fortress 
            0, 1, 1, 1, 1, 1, 1, 1, -1, -1          // harbour: free land only, never that of a post
        };

        static readonly int[] mapCloseness = new int[]
        {
            1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0,
            1, 2, 2, 2, 2, 2, 2, 2, 2, 1, 0, 0, 0, 0, 0, 0, 0,
            1, 2, 3, 3, 3, 3, 3, 3, 3, 2, 1, 0, 0, 0, 0, 0, 0,
            1, 2, 3, 4, 4, 4, 4, 4, 4, 3, 2, 1, 0, 0, 0, 0, 0,
            1, 2, 3, 4, 5, 5, 5, 5, 5, 4, 3, 2, 1, 0, 0, 0, 0,
            1, 2, 3, 4, 5, 6, 6, 6, 6, 5, 4, 3, 2, 1, 0, 0, 0,
            1, 2, 3, 4, 5, 6, 7, 7, 7, 6, 5, 4, 3, 2, 1, 0, 0,
            1, 2, 3, 4, 5, 6, 7, 8, 8, 7, 6, 5, 4, 3, 2, 1, 0,
            1, 2, 3, 4, 5, 6, 7, 8, 9, 8, 7, 6, 5, 4, 3, 2, 1,
            0, 1, 2, 3, 4, 5, 6, 7, 8, 8, 7, 6, 5, 4, 3, 2, 1,
            0, 0, 1, 2, 3, 4, 5, 6, 7, 7, 7, 6, 5, 4, 3, 2, 1,
            0, 0, 0, 1, 2, 3, 4, 5, 6, 6, 6, 6, 5, 4, 3, 2, 1,
            0, 0, 0, 0, 1, 2, 3, 4, 5, 5, 5, 5, 5, 4, 3, 2, 1,
            0, 0, 0, 0, 0, 1, 2, 3, 4, 4, 4, 4, 4, 4, 3, 2, 1,
            0, 0, 0, 0, 0, 0, 1, 2, 3, 3, 3, 3, 3, 3, 3, 2, 1,
            0, 0, 0, 0, 0, 0, 0, 1, 2, 2, 2, 2, 2, 2, 2, 2, 1,
            0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1
        };

        // Update land ownership around map position. 
        // Currently the land ownership algorithm will only work when
        // both influence radius and calculate radius are 8.
        const int LandInfluenceRadius = 8;
        const int LandCalculateRadius = LandInfluenceRadius;
        const int LandCalculateDiameter = 1 + 2 * LandCalculateRadius;

        /// <summary>
        /// Calculates the owners of the 17*17 square around the given position
        /// without changing anything. The result contains the player index or -1
        /// for each position (row by row). A given building is ignored, so it can
        /// be checked what would happen without it.
        /// </summary>
        int[] CalculateLandOwners(MapPos position, Building ignoredBuilding = null, Player capturingPlayer = null)
        {
            const int influenceRadius = LandInfluenceRadius;
            const int influenceDiameter = 1 + 2 * influenceRadius;

            int calculateRadius = LandCalculateRadius;
            int calculateDiameter = LandCalculateDiameter;

            int tempArraySize = calculateDiameter * calculateDiameter * PlayerLimit;
            var tempArray = new int[tempArraySize];

            // Find influence from buildings in 33*33 square
            // around the center.
            for (int i = -(influenceRadius + calculateRadius);
                 i <= influenceRadius + calculateRadius; ++i)
            {
                for (int j = -(influenceRadius + calculateRadius);
                     j <= influenceRadius + calculateRadius; ++j)
                {
                    var checkPosition = Map.PositionAdd(position, j, i);

                    if (Map.HasBuilding(checkPosition) && !Map.AcrossTheSea(position, checkPosition))
                    {
                        var building = GetBuildingAtPosition(checkPosition);

                        if (building == ignoredBuilding)
                            continue;

                        int militaryType = building.Founded ? 3 : -1;

                        if (building.BuildingType == Building.Type.Castle)
                        {
                            // Castle has military influence even when not done. 
                            militaryType = 2;
                        }
                        else if (building.IsDone && building.IsActive)
                        {
                            switch (building.BuildingType)
                            {
                                case Building.Type.Hut: militaryType = 0; break;
                                case Building.Type.Tower: militaryType = 1; break;
                                case Building.Type.Fortress: militaryType = 2; break;
                                case Building.Type.Harbour: militaryType = 3; break;
                                default: break;
                            }
                        }

                        if (militaryType >= 0 && !building.IsBurning)
                        {
                            int influenceOffset = 10 * militaryType;
                            int closenessOffset = influenceDiameter * Math.Max(-i, 0) + Math.Max(-j, 0);
                            // Preview a change of flag without changing the simulation.
                            uint owner = capturingPlayer != null && checkPosition == position
                                ? capturingPlayer.Index : building.Player;
                            int arrayIndex = ((int)owner * calculateDiameter * calculateDiameter) +
                              calculateDiameter * Math.Max(i, 0) + Math.Max(j, 0);

                            for (int k = 0; k < influenceDiameter - Math.Abs(i); ++k)
                            {
                                for (int l = 0; l < influenceDiameter - Math.Abs(j); ++l)
                                {
                                    int inf = militaryInfluence[influenceOffset + mapCloseness[closenessOffset]];

                                    if (inf < 0)
                                    {
                                        tempArray[arrayIndex] = 128;
                                    }
                                    else if (tempArray[arrayIndex] < 128)
                                    {
                                        tempArray[arrayIndex] = Math.Min(tempArray[arrayIndex] + inf, 127);
                                    }

                                    ++closenessOffset;
                                    ++arrayIndex;
                                }

                                closenessOffset += Math.Abs(j);
                                arrayIndex += Math.Abs(j);
                            }
                        }
                    }
                }
            }

            // Find the owner of each position of the 17*17 square.
            var owners = new int[calculateDiameter * calculateDiameter];
            var players = Players.ToList();

            for (int i = -calculateRadius; i <= calculateRadius; ++i)
            {
                for (int j = -calculateRadius; j <= calculateRadius; ++j)
                {
                    int maxValue = 0;
                    int playerIndex = -1;

                    foreach (var player in players)
                    {
                        int arrayIndex = (int)player.Index * calculateDiameter * calculateDiameter +
                          calculateDiameter * (i + calculateRadius) + (j + calculateRadius);

                        if (tempArray[arrayIndex] > maxValue)
                        {
                            maxValue = tempArray[arrayIndex];
                            playerIndex = (int)player.Index;
                        }
                    }

                    // Expanding next to a partner must not raze their roads
                    // and workshops. Keep their land while they still cover
                    // it. Hostile captures and abandoned land can still change hands.
                    int tile = calculateDiameter * (i + calculateRadius) + (j + calculateRadius);
                    if (IsCoop && playerIndex >= 0)
                    {
                        uint old = Map.GetOwner(Map.PositionAdd(position, j, i));
                        if (old != playerIndex && AreAllies(old, (uint)playerIndex) &&
                            tempArray[(int)old * calculateDiameter * calculateDiameter + tile] > 0)
                            playerIndex = (int)old;
                    }
                    // A realm ends at the edge of an island map.
                    if (Map.Island)
                    {
                        uint pos = Map.PositionAdd(position, j, i);
                        if (Map.AcrossTheSea(position, pos)) playerIndex = Map.HasOwner(pos) ? (int)Map.GetOwner(pos) : -1;
                    }
                    owners[tile] = playerIndex;
                }
            }

            return owners;
        }

        /// <summary>
        /// Checks if the owner of every position stays the same when the
        /// given military building is removed. A building only influences
        /// the 17*17 square around it.
        /// </summary>
        internal bool IsLandOwnershipKeptWithout(Building building)
        {
            var owners = CalculateLandOwners(building.Position, building);

            for (int i = -LandCalculateRadius; i <= LandCalculateRadius; ++i)
            {
                for (int j = -LandCalculateRadius; j <= LandCalculateRadius; ++j)
                {
                    var checkPosition = Map.PositionAdd(building.Position, j, i);
                    int oldPlayer = Map.HasOwner(checkPosition) ? (int)Map.GetOwner(checkPosition) : -1;

                    if (owners[LandCalculateDiameter * (i + LandCalculateRadius) + (j + LandCalculateRadius)] != oldPlayer)
                        return false;
                }
            }

            return true;
        }

        // Restoring a saved world adds the borders at the end and keeps the
        // saved threat levels.
        internal void UpdateLandOwnership(MapPos position, Action<Building> onFire = null, bool restoring = false)
        {
            // The first knight to arrive or a returning assault can gain a post.
            if (AllMilitaryVictory) eliminated.Clear();
            int calculateRadius = LandCalculateRadius;
            var owners = CalculateLandOwners(position);

            // Update owner of 17*17 square.
            for (int i = -calculateRadius; i <= calculateRadius; ++i)
            {
                for (int j = -calculateRadius; j <= calculateRadius; ++j)
                {
                    int playerIndex = owners[LandCalculateDiameter * (i + calculateRadius) + (j + calculateRadius)];
                    var checkPosition = Map.PositionAdd(position, j, i);
                    int oldPlayer = -1;

                    if (Map.HasOwner(checkPosition))
                        oldPlayer = (int)Map.GetOwner(checkPosition);

                    if (oldPlayer >= 0 && playerIndex != oldPlayer)
                    {
                        Players[(uint)oldPlayer].DecreaseLandArea();
                        SurrenderLand(checkPosition, onFire);
                    }

                    if (playerIndex >= 0)
                    {
                        if (playerIndex != oldPlayer)
                        {
                            Players[(uint)playerIndex].IncreaseLandArea();
                            Map.SetOwner(checkPosition, (uint)playerIndex);
                        }
                    }
                    else
                    {
                        Map.DeleteOwner(checkPosition);
                    }
                }
            }
            if (restoring) return;

            // Update borders of 18*18 square.
            if (renderView != null)
            {
                for (int i = -calculateRadius - 1; i <= calculateRadius; ++i)
                {
                    for (int j = -calculateRadius - 1; j <= calculateRadius; ++j)
                        UpdateBorders(Map.PositionAdd(position, j, i));
                }
            }

            // Update military building flag state. 
            for (int i = -25; i <= 25; ++i)
            {
                for (int j = -25; j <= 25; ++j)
                {
                    var checkPosition = Map.PositionAdd(position, i, j);

                    if (Map.GetObject(checkPosition) >= Map.Object.SmallBuilding &&
                        Map.GetObject(checkPosition) <= Map.Object.Castle &&
                        Map.HasPath(checkPosition, Direction.DownRight))
                    {
                        var building = Buildings[Map.GetObjectIndex(checkPosition)];

                        if (building.IsDone && building.IsMilitary())
                        {
                            building.UpdateMilitaryFlagState();
                        }
                    }
                }
            }
        }

        void UpdateBorders(MapPos position, bool fresh = false)
        {
            bool owned = Map.HasOwner(position);
            uint owner = Map.GetOwner(position);

            for (var direction = Direction.Right; direction <= Direction.Down; ++direction)
            {
                long index = Render.RenderBorderSegment.CreateIndex(position, direction);
                var next = Map.Move(position, direction);

                if (owned != Map.HasOwner(next) || owner != Map.GetOwner(next))
                {
                    if (renderBorderSegments.TryGetValue(index, out var existingBorder))
                    {
                        existingBorder.UpdateAppearance();
                        if (Map.RenderMap != null)
                            existingBorder.Update(Map.RenderMap);
                    }
                    else
                    {
                        var renderBorderSegment = new Render.RenderBorderSegment(Map, position, direction,
                            renderView.GetLayer(Layer.Objects), renderView.SpriteFactory, renderView.DataSource);

                        if (!renderBorderSegments.TryAdd(index, renderBorderSegment))
                        {
                            throw new WimpeltalException(ErrorSystemType.Application, "Unable to add render border segment.");
                        }

                        if (Map.RenderMap != null)
                            renderBorderSegment.Update(Map.RenderMap);
                    }
                }
                else if (!fresh)
                {
                    if (renderBorderSegments.TryRemove(index, out var renderBorderSegment) && renderBorderSegment != null)
                        renderBorderSegment.Delete();
                }
            }
        }

        /// <summary>
        /// The given building has been defeated and is being
        /// occupied by player.
        /// </summary>
        /// <param name="building"></param>
        /// <param name="playerIndex"></param>
        internal void OccupyEnemyBuilding(Building building, uint playerIndex)
        {
            if (IsCoop && AreAllies(building.Player, playerIndex)) return;
            uint defender = building.Player;
            // Take the building. 
            var player = Players[playerIndex];

            AIStates.AIMatchStats.Of(this)?.RecordConquest(this, building, playerIndex);
            RecordMissionCapture(building, playerIndex);
            if (RulesV55) RivalStrategy.Forget(this, building.Position);
            player.BuildingCaptured(building);

            if (building.BuildingType == Building.Type.Castle)
            {
                DemolishBuilding(building.Position);
            }
            else
            {
                var flag = Flags[building.FlagIndex];
                FlagResetTransport(flag);

                // Demolish nearby buildings. 
                for (uint i = 0; i < 12; ++i)
                {
                    var position = Map.PositionAddSpirally(building.Position, 7u + i);

                    if (Map.GetObject(position) >= Map.Object.SmallBuilding &&
                        Map.GetObject(position) < Map.Object.Castle)
                    {
                        if (IsCoop && AreAllies(GetBuildingAtPosition(position).Player, playerIndex)) continue;
                        DemolishBuilding(position);
                    }
                }

                // Change owner of land and remove roads and flags
                // except the flag associated with the building. */
                Map.SetOwner(building.Position, playerIndex);

                var cycle = DirectionCycleCW.CreateDefault();

                foreach (var direction in cycle)
                {
                    var position = Map.Move(building.Position, direction);

                    if (IsCoop && AreAllies(Map.GetOwner(position), playerIndex)) continue;
                    Map.SetOwner(position, playerIndex);

                    if (position != flag.Position)
                    {
                        DemolishFlagAndRoads(position);
                    }
                }

                RemoveBankBridges(flag.Position);
                // Change owner of flag. 
                flag.Player = playerIndex;

                // Reset destination of stolen resources. 
                flag.ResetDestinationOfStolenResources();

                // Remove paths from flag. 
                cycle = DirectionCycleCW.CreateDefault();

                foreach (var direction in cycle)
                {
                    if (flag.HasPath(direction))
                    {
                        DemolishRoad(Map.Move(flag.Position, direction), direction.Reverse());
                    }
                }

                UpdateLandOwnership(building.Position);
                if (AllMilitaryVictory && !OwnCastleStands(GetPlayer(defender)))
                    PlayerDefeated(defender);
            }
        }

        /// <summary>
        /// Cancel a resource being transported to destination. This
        /// ensures that the destination can request a new resource.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="destination"></param>
        internal void CancelTransportedResource(Resource.Type type, uint destination)
        {
            if (destination == 0)
            {
                return;
            }

            var flag = Flags[destination];

            if (flag == null || !flag.HasBuilding)
            {
                // the flag and/or building might have gone
                return;
            }

            flag.Building?.CancelTransportedResource(type);
        }

        /// <summary>
        /// Called when a resource is lost forever from the game. This will
        /// update any global state keeping track of that resource.
        /// </summary>
        /// <param name="type"></param>
        internal void LoseResource(Resource.Type type)
        {
            if (type == Resource.Type.GoldOre || type == Resource.Type.GoldBar)
            {
                AddGoldTotal(-1);
            }
        }

        // Sample the existing state without consuming a gameplay or AI roll.
        // Mixing the id also separates workers created together on the same tick.
        internal bool FemaleAppearance(uint index) => (SampleRandom(index) & 0x80000000u) != 0;

        internal uint SampleRandom(uint index)
        {
            var random = state.Random.State;
            uint value = index ^ random[0] ^ ((uint)random[1] << 16) ^ SimulationTicks;
            value = unchecked((value ^ (value >> 16)) * 0x7feb352du);
            value = unchecked((value ^ (value >> 15)) * 0x846ca68bu);
            return value;
        }

        internal ushort RandomInt()
        {
            return state.Random.Next();
        }

        // The AI uses its own random generator. In multiplayer games AI players
        // only run on the server, so the game's random state must not depend on them.
        readonly Random aiRandom;

        internal ushort AIRandomInt()
        {
            return aiRandom.Next();
        }

        internal Random GetAIRandom()
        {
            return aiRandom;
        }

        internal Random GetRandom()
        {
            return state.Random;
        }

        // Dispatch serf from (nearest?) inventory to flag. 
        internal bool SendSerfToFlag(Flag destination, Serf.Type type, bool veteransOnly = false)
        {
            if (destination == null || type is Serf.Type.Toolmaker or Serf.Type.BoatBuilder or Serf.Type.Sailor or >= Serf.Type.Generic)
                return false;
            if (type == Serf.Type.Geologist) return SendGeologist(destination);

            Building building = null;

            if (destination.HasBuilding)
            {
                building = destination.Building;
            }

            int serfType = (int)type;
            var data = new SendSerfToFlagData();
            if (building == null) return false;
            if (serfType < 0)
            {
                var player = Players[building.Player];
                serfType = veteransOnly ? -4 : player.GetCyclingSerfType(type, building);
                if (player.ExchangingGuards(building) && StandingCastle(player) is { IsDone: true } castle &&
                    (!RulesV75 || Map.IsleAt(castle.Position) == Map.IsleAt(building.Position)))
                {
                    data.Castle = castle;
                    data.Guard = castle.ReliefGuard(player);
                }
            }

            data.Building = building;
            data.SerfType = serfType;
            data.DestIndex = (int)destination.Index;

            // Posts ask again on every tick. Without a single knight in store the
            // search over the whole road network cannot find one.
            if (serfType < 0 && data.Guard == null && !StoresKnight(building, -serfType - 1)) return false;
            if (FlagSearch.Single(destination, SendSerfToFlagSearchCallback, true, false, data, ferries: true))
                return true;
            if (serfType < 0) return data.DispatchKnight();
            return data.Fallback != null && data.DispatchCivilian(data.Fallback, specialistsExhausted: true);
        }

        bool StoresKnight(Building post, int lowestRank)
        {
            foreach (var store in Inventories)
            {
                if (GetFlag(store.Flag) is { } flag && flag.Player != post.Player) continue;
                for (int rank = lowestRank; rank <= 4; ++rank)
                    if (store.HasSerf((Serf.Type)((int)Serf.Type.Knight0 + rank)))
                    {
                        if (LetsKnightGo(store, post)) return true;
                        break;
                    }
            }
            return false;
        }

        internal const int PlayerHistoryTicks = 1500;

        internal int GetPlayerHistoryIndex(uint scale)
        {
            return state.PlayerHistoryIndex[scale];
        }

        internal int GetResourceHistoryIndex()
        {
            return state.ResourceHistoryIndex;
        }

        internal int NextSearchId()
        {

            ++state.FlagSearchCounter;

            // If we're back at zero the counter has overflown,
            // everything needs a reset to be safe.
            if (state.FlagSearchCounter == 0)
            {
                ++state.FlagSearchCounter;
                ClearSearchId();
            }

            return state.FlagSearchCounter;
        }

        internal Serf CreateSerf(int index = -1)
        {
            if (index == -1)
            {
                return Serfs.Allocate();
            }
            else
            {
                return Serfs.GetOrInsert((uint)index);
            }
        }

        internal void DeleteSerf(Serf serf)
        {
            if (serf.RemovedFromGame)
                return;

            serf.RemovedFromGame = true;
            serf.EndBowRelief();
            serf.CancelCarrierPromotion();
            serf.CancelMilitaryPatrol();
            serf.ReleaseArenaGarrison();
            if (Map != null && serf.Position != Global.INVALID_MAPPOS && Map.GetSerfIndex(serf.Position) == serf.Index)
                Map.SetSerfIndex(serf.Position, 0);

            // A fallen knight is of type Dead by now and still in the list.
            if (serf.IsKnight || serf.SerfType == Serf.Type.Dead)
                RemoveKnight(serf);

            RemoveSerfFromDrawing(serf);

            Serfs.Erase(serf.Index);
        }

        internal Flag CreateFlag(int index = -1)
        {
            if (index == -1)
            {
                return Flags.Allocate();
            }
            else
            {
                return Flags.GetOrInsert((uint)index);
            }
        }

        internal Inventory CreateInventory(int index = -1)
        {
            if (index == -1)
            {
                return Inventories.Allocate();
            }
            else
            {
                return Inventories.GetOrInsert((uint)index);
            }
        }

        internal void DeleteInventory(uint index)
        {
            Inventories.Erase(index);
        }

        internal void DeleteInventory(Inventory inventory)
        {
            DeleteInventory(inventory.Index);
        }

        internal Building CreateBuilding(int index = -1)
        {
            if (index == -1)
            {
                return Buildings.Allocate();
            }
            else
            {
                return Buildings.GetOrInsert((uint)index);
            }
        }

        internal void DeleteBuilding(Building building)
        {
            if (RulesV55 && building.IsMilitary()) RivalStrategy.Forget(this, building.Position);
            if (building.Position != Global.INVALID_MAPPOS)
                Map?.SetObject(building.Position, Map.Object.None, 0);

            if (renderBuildings.TryRemove(building, out var renderBuilding) && renderBuilding != null)
            {
                renderBuildingsInProgress.Remove(renderBuilding);
                renderBuilding.Delete();
            }

            Buildings.Erase(building.Index);
        }

        internal void DeleteFlag(Flag flag)
        {
            if (flag.Position != Global.INVALID_MAPPOS)
                Map?.SetObject(flag.Position, Map.Object.None, 0);

            if (renderFlags.TryRemove(flag, out var renderFlag) && renderFlag != null)
                renderFlag.Delete();

            Flags.Erase(flag.Index);
        }

        internal Serf GetSerf(uint index)
        {
            return Serfs[index];
        }

        internal bool IsPriorityShipment(uint owner, Resource.Type type, uint destination) =>
            type is Resource.Type.Plank or Resource.Type.Stone && destination != 0 &&
            GetFlag(destination) is { HasBuilding: true, Building: { ConstructionPriority: true } site } &&
            site.Player == owner ||
            type is Resource.Type.Plank or Resource.Type.Steel && destination != 0 && PriorityYard(owner, destination) != null ||
            ShipCargo(owner, type, destination);

        internal Flag GetFlag(uint index)
        {
            return Flags[index];
        }

        internal Inventory GetInventory(uint index)
        {
            return Inventories[index];
        }

        internal Building GetBuilding(uint index)
        {
            return Buildings[index];
        }

        internal Player GetPlayer(uint index)
        {
            return Players[index];
        }

        public int PlayerCount => Players.Size;

        /// <summary>
        /// Knights which are not in a military building: the knights in the
        /// stocks and the knights which defend the castle.
        /// </summary>
        internal int GetKnightCountInInventories(Player player)
        {
            return knights[player.Index].Count(k => k.SerfState == Serf.State.IdleInStock) + (int)player.CastleKnights;
        }

        internal int GetFreeKnightCount(Player player)
        {
            return Math.Max(0, knights[player.Index].Count(k => k.SerfState == Serf.State.IdleInStock)
                - ((int)player.CastleKnightsWanted - (int)player.CastleKnights));
        }

        internal int GetPossibleFreeKnightCount(Player player)
        {
            int count = GetFreeKnightCount(player);

            count += (int)player.KnightEquipmentSets();
            // Each unoccupied post ties up one knight, including its construction phase.
            count -= GetPlayerBuildings(player).Count(building =>
                !building.IsBurning && building.IsMilitary(false) && !building.HasKnight());

            return Math.Max(0, count);
        }

        // Checks if at least one of the given building is completed or all
        // the required materials are at a buildings spot.
        internal bool HasAnyOfBuildingCompletedOrMaterialsAtPlace(Player player, Building.Type type)
        {
            if (player.GetCompletedBuildingCount(type) != 0)
                return true;

            return GetPlayerBuildings(player, type).Any(building => building.HasAllConstructionMaterialsAtLocation());
        }

        readonly Render.BuildingVeil veil = new();

        internal float VeilOf(Building building) => veil.Of(building);

        internal void AdvanceVeil(IReadOnlyCollection<Building> hiding, float milliseconds) =>
            veil.Advance(hiding, milliseconds, building => renderBuildings.GetValueOrDefault(building));

        // Buildings drawn over the point (x, y) of this tile, in sprite coordinates.
        internal void FindHiding(MapPos tile, int x, int y, HashSet<Building> found)
        {
            // The same six rings as in PickBuilding.
            for (uint i = 1; i < 127; i++)
            {
                if (GetBuildingAtPosition(Map.PositionAddSpirally(tile, i)) is not { } building ||
                    found.Contains(building) || !renderBuildings.TryGetValue(building, out var image)) continue;
                bool hides = Render.BuildingVeil.Hides(image, x, y);
                foreach (var repeat in Map.RenderMap.RepeatOffsets)
                    hides = hides || Render.BuildingVeil.Hides(image, x + repeat.X, y + repeat.Y) ||
                        Render.BuildingVeil.Hides(image, x - repeat.X, y - repeat.Y);
                if (hides) found.Add(building);
            }
        }

        internal MapPos PickBuilding(MapPos tile, int x, int y)
        {
            var render = Map.RenderMap;
            var (panX, panY) = render.ScrollRemainder;
            x = Misc.Round(x + panX);
            y = Misc.Round(y + panY);
            int best = int.MinValue;
            var target = tile;
            // Six rings include the tallest castle roof on a hillside.
            for (uint i = 0; i < 127; i++)
            {
                var pos = Map.PositionAddSpirally(tile, i);
                if (GetBuildingAtPosition(pos) is not { } building ||
                    !renderBuildings.TryGetValue(building, out var image)) continue;
                Check(0, 0);
                foreach (var repeat in render.RepeatOffsets) Check(repeat.X, repeat.Y);
                void Check(int dx, int dy)
                {
                    if (!image.HitTest(x - dx, y - dy, out int depth) || depth + dy <= best) return;
                    best = depth + dy;
                    target = pos;
                }
            }
            return target;
        }

        internal Serf GetCarrierAtViewPosition(int x, int y, Player player) =>
            PickWalker(x, y, player, false);

        internal Serf PickKnight(int x, int y, MapPos tile)
        {
            if (Map.HasBuilding(tile) && GetBuildingAtPosition(tile) is { } post &&
                Render.RenderBuilding.WatchSlots(post.BuildingType) > 0 &&
                renderBuildings.TryGetValue(post, out var image))
            {
                var (panX, panY) = Map.RenderMap.ScrollRemainder;
                int px = Misc.Round(x + panX), py = Misc.Round(y + panY);
                if (image.GuardAt(px, py) is { } guard) return guard;
                foreach (var offset in Map.RenderMap.RepeatOffsets)
                    if (image.GuardAt(px - offset.X, py - offset.Y) is { } other) return other;
            }
            return PickWalker(x, y, null, true);
        }

        Serf PickWalker(int x, int y, Player player, bool knights)
        {
            var renderMap = Map.RenderMap;
            var (panX, panY) = renderMap.ScrollRemainder;
            x = Misc.Round(x + panX);
            y = Misc.Round(y + panY);
            Serf hit = null;
            float depth = float.NegativeInfinity;
            CheckHit(0, 0);
            foreach (var offset in renderMap.RepeatOffsets)
                CheckHit(offset.X, offset.Y);
            return hit;

            void CheckHit(int offsetX, int offsetY)
            {
                foreach (var (serf, rendered) in renderSerfs)
                {
                    if (knights ? !serf.IsKnight : serf.Player != player.Index || !serf.TakesCarrierClicks)
                        continue;

                    float candidateDepth = rendered.SelectionDepth + offsetY;
                    if ((hit == null || candidateDepth > depth || (candidateDepth == depth && serf.Index < hit.Index)) &&
                        rendered.HitTest(x - offsetX, y - offsetY))
                    {
                        hit = serf;
                        depth = candidateDepth;
                    }
                }
            }
        }

        // Plain loops: several of these lists are built on every simulation step.
        static List<T> Select<T>(Collection<T> source, uint player, Func<T, uint> owner) where T : class, IGameObject, Serialize.IState
        {
            var result = new List<T>();
            foreach (var item in source.Snapshot())
                if (owner(item) == player)
                    result.Add(item);
            return result;
        }

        internal IEnumerable<Serf> GetPlayerSerfs(Player player)
        {
            return Select(Serfs, player.Index, static serf => serf.Player);
        }

        internal bool HasMilitaryPatrol(Building building, bool manual) =>
            knights[building.Player]?.Any(knight => knight.IsKnight && knight.PatrolHome == building.Index && knight.IsManualPatrol == manual) == true;

        internal uint CountPatrolKnights(Building building, bool automaticOnly = false) => (uint)(knights[building.Player]?.Count(knight =>
            knight.IsKnight && knight.PatrolHome == building.Index && (!automaticOnly || !knight.IsManualPatrol)) ?? 0);

        internal IEnumerable<Building> GetPlayerBuildings(Player player)
        {
            return Select(Buildings, player.Index, static building => building.Player);
        }

        internal IEnumerable<Building> GetPlayerBuildings(Player player, Building.Type type)
        {
            return GetPlayerBuildings(player).Where(building => building.BuildingType == type).ToList();
        }

        internal IEnumerable<Flag> GetPlayerFlags(Player player)
        {
            return Select(Flags, player.Index, static flag => flag.Player);
        }

        internal IEnumerable<Serf> GetSerfsInInventory(Inventory inventory)
        {
            return Serfs.Where(serf => serf.SerfState == Serf.State.IdleInStock && inventory.Index == serf.IdleInStockInventoryIndex).ToList();
        }

        internal List<Serf> GetSerfsRelatedTo(uint destination, Direction direction)
        {
            return Serfs.Where(serf => serf.IsRelatedTo(destination, direction)).ToList();
        }

        internal IEnumerable<Inventory> GetPlayerInventories(Player player)
        {
            return Select(Inventories, player.Index, static inventory => inventory.Player);
        }

        internal IEnumerable<Serf> GetSerfsAtPosition(MapPos position)
        {
            return Serfs.Where(serf => serf.Position == position).ToList();
        }

        internal uint GetResourceAmountInInventories(Player player, Resource.Type type)
        {
            uint amount = 0;

            foreach (var inventory in Inventories.Snapshot())
            {
                if (inventory.Player == player.Index)
                    amount += inventory.GetCountOf(type);
            }

            return amount;
        }

        internal Player GetNextPlayer(Player player)
        {
            bool next = false;

            foreach (var nextPlayer in Players.ToList())
            {
                if (next)
                    return nextPlayer;

                if (nextPlayer == player)
                    next = true;
            }

            return Players.First;
        }

        internal uint GetEnemyScore(Player player)
        {
            uint enemyScore = 0;

            foreach (var enemy in Players.ToList())
            {
                if (!AreAllies(player.Index, enemy.Index))
                {
                    enemyScore += enemy.TotalMilitaryScore;
                }
            }

            return enemyScore;
        }

        internal void BuildingCaptured(Building building)
        {
            var before = Players.ToList().Select(player => (player, player.LandArea)).ToArray();
            // Record the first new fire per owner, including chain reactions at
            // military posts. Existing fires and unrelated demolitions do not count.
            var fires = new Dictionary<uint, MapPos>();
            UpdateLandOwnership(building.Position, lost => fires.TryAdd(lost.Player, lost.Position));

            foreach (var (player, area) in before)
            {
                if (area <= player.LandArea) continue;
                if (fires.TryGetValue(player.Index, out var fire))
                    player.AddNotification(Notification.Type.LostLandWithFire, fire, building.Player);
                else
                    player.AddNotification(Notification.Type.LostLand, building.Position, building.Player);
                if (RulesV55)
                {
                    RivalStrategy.LostLand(player, building);
                    RivalLetters.Border(player, GetPlayer(building.Player), building.Position);
                }
            }
        }

        void ClearSearchId()
        {
            foreach (var flag in Flags.ToList())
            {
                flag.ClearSearchId();
            }
        }

        /// <summary>
        /// Clear the serf request bit of all flags and buildings.
        /// This allows the flag or building to try and request a
        /// serf again.
        /// </summary>
        void ClearSerfRequestFailure()
        {
            foreach (var building in Buildings.Snapshot())
            {
                building.ClearSerfRequestFailure();
            }

            foreach (var flag in Flags.Snapshot())
            {
                flag.SerfRequestClear();
            }
        }

        void UpdateKnightMorale()
        {
            foreach (var player in Players.ToList())
            {
                player.UpdateKnightMorale();
            }
        }

        class UpdateInventoriesData
        {
            public Resource.Type Resource;
            public int[] MaxPriority;
            public Flag[] Flags;
            public Flag[] SteelYards;
            public FlagSearch Search;
            public bool PriorityOnly;
            public List<(int Source, Flag Target, int Depth)> Replacements;
        }

        static bool UpdateInventoriesCb(Flag flag, object data)
        {
            var updateData = data as UpdateInventoriesData;
            int index = (int)flag.Tag;

            if (updateData.Resource == Resource.Type.Steel &&
                flag.Game.PreferSteelYard(flag, updateData.SteelYards?[index]))
            {
                updateData.SteelYards ??= new Flag[updateData.Flags.Length];
                updateData.SteelYards[index] = flag;
            }

            if (flag.HasBuilding && (updateData.MaxPriority[index] < 255 ||
                updateData.Flags[index].Building.CompareOtherInns(updateData.Resource)))
            {
                var building = flag.Building;
                if (updateData.PriorityOnly && !building.ConstructionPriority) return false;
                int buildingPriority = building.BidForResource(updateData.Resource, 16);

                if (building.WinsResourceBid(updateData.Resource, buildingPriority, updateData.MaxPriority[index], updateData.Flags[index]))
                {
                    updateData.MaxPriority[index] = buildingPriority;
                    updateData.Flags[index] = flag;
                }
                else if (updateData.Replacements != null && updateData.MaxPriority[index] <= 40 &&
                    building.WaitsForFarGoods(updateData.Resource, updateData.Search.Depth, fromStore: true))
                {
                    updateData.Replacements.Add((index, flag, updateData.Search.Depth));
                }
            }

            return false;
        }

        static readonly Resource.Type[] ResourceArray1 = new Resource.Type[]
        {
            Resource.Type.Plank,
            Resource.Type.Stone,
            Resource.Type.Steel,
            Resource.Type.Coal,
            Resource.Type.Lumber,
            Resource.Type.IronOre,
            Resource.Type.GroupFood,
            Resource.Type.Pig,
            Resource.Type.Flour,
            Resource.Type.Wheat,
            Resource.Type.GoldBar,
            Resource.Type.GoldOre,
            Resource.Type.Beer,
            Resource.Type.None,
        };

        static readonly Resource.Type[] ResourceArray2 = new Resource.Type[]
        {
            Resource.Type.Stone,
            Resource.Type.IronOre,
            Resource.Type.GoldOre,
            Resource.Type.Coal,
            Resource.Type.Steel,
            Resource.Type.GoldBar,
            Resource.Type.GroupFood,
            Resource.Type.Pig,
            Resource.Type.Flour,
            Resource.Type.Wheat,
            Resource.Type.Lumber,
            Resource.Type.Plank,
            Resource.Type.Beer,
            Resource.Type.None,
        };

        static readonly Resource.Type[] ResourceArray3 = new Resource.Type[]
        {
            Resource.Type.GroupFood,
            Resource.Type.Wheat,
            Resource.Type.Pig,
            Resource.Type.Flour,
            Resource.Type.GoldBar,
            Resource.Type.Stone,
            Resource.Type.Plank,
            Resource.Type.Steel,
            Resource.Type.Coal,
            Resource.Type.Lumber,
            Resource.Type.GoldOre,
            Resource.Type.IronOre,
            Resource.Type.Beer,
            Resource.Type.None,
        };

        /// <summary>
        /// Update inventories as part of the game progression. Moves the appropriate
        /// resources that are needed outside of the inventory into the out queue.
        /// </summary>
        void UpdateInventories()
        {
            foreach (var player in Players)
                player.QueueReservedSawmillPlank();
            ServeSiege();
            ServeHarbours();

            Resource.Type[] resources = null;
            int arrayIndex = 0;

            // TODO: really use random to select the order? There seems to be no fixed order. Maybe use flag priorities of player?
            switch (RandomInt() & 7)
            {
                case 0:
                    resources = ResourceArray2;
                    break;
                case 1:
                    resources = ResourceArray3;
                    break;
                default:
                    resources = ResourceArray1;
                    break;
            }

            // Each search completes before the next player or resource. Keep
            // scratch space local to this dispatch pass, including nested calls.
            const int maxSources = 256;
            var sourceInventories = new Inventory[maxSources];
            var data = new UpdateInventoriesData
            {
                MaxPriority = new int[maxSources],
                Flags = new Flag[maxSources],
                // Periodically let nearby stores cover delayed orders. Give the
                // previous replacement time to leave the warehouse first.
                Replacements = RulesV47 && SupplyRules && (SimulationTicks / 64) % 8 == 0 ? new() : null
            };
            // Keep the random draw for replays. In new games every material
            // gets a turn at the two-slot exit. Promoted sites keep first call
            // on planks and stones for their owner only.
            uint priorityOwners = 0;
            if (RulesV47)
                foreach (var site in Buildings)
                    if (site.ConstructionPriority) priorityOwners |= 1u << (int)site.Player;
            int count = resources.Length - 1;
            int offset = (int)(SimulationTicks / 64 % count);
            // The two extra passes only take a slot when a promoted site
            // can actually be reached. Other networks keep their normal turn.
            if (priorityOwners != 0) arrayIndex = -2;
            while (arrayIndex < count)
            {
                data.PriorityOnly = arrayIndex < 0;
                var resource = arrayIndex switch
                {
                    -2 => Resource.Type.Plank,
                    -1 => Resource.Type.Stone,
                    _ => RulesV47 ? ResourceArray1[(arrayIndex + offset) % count] : resources[arrayIndex]
                };
                foreach (var player in Players.Snapshot())
                {
                    if (data.PriorityOnly && (priorityOwners & (1u << (int)player.Index)) == 0) continue;
                    int sourceInventoryIndex = 0;

                    foreach (var inventory in Inventories.Snapshot())
                    {
                        if (inventory.Player == player.Index && !inventory.IsQueueFull())
                        {
                            var resourceMode = inventory.ResourceMode;

                            bool keepReserve = player.HasOnlyReservePlanks(inventory);
                            if (resourceMode != Inventory.Mode.Out)
                            {
                                if (resource == Resource.Type.GroupFood)
                                {
                                    if (inventory.HasFood())
                                    {
                                        sourceInventories[sourceInventoryIndex++] = inventory;

                                        if (sourceInventoryIndex == maxSources)
                                            break;
                                    }
                                }
                                else if (LocalStock(inventory, resource) != 0 && !(keepReserve && resource == Resource.Type.Plank))
                                {
                                    sourceInventories[sourceInventoryIndex++] = inventory;

                                    if (sourceInventoryIndex == maxSources)
                                        break;
                                }
                            }
                            else if (!data.PriorityOnly)
                            {
                                // Archery reserves sit outside the historical goods priority table.
                                // Assign a real destination once per dispatch cycle, so workshops
                                // still count this stock while it moves to the accepting warehouse.
                                var reserve = BowRulesV24 && inventory.GetCountOf(Resource.Type.Bow) > 0
                                    ? Resource.Type.Bow : Resource.Type.ArrowBundle;
                                if (BowRulesV22 && arrayIndex == 0 && inventory.GetCountOf(reserve) > 0 &&
                                    GetBuilding(inventory.Building) is { IsBurning: false } origin)
                                {
                                    var receiver = SupplyStores(origin, out _, out _, connectedOnly: true)
                                        .FirstOrDefault(other => other.ResourceMode == Inventory.Mode.In && !other.Blocks(reserve));
                                    if (receiver != null)
                                    {
                                        inventory.AddToQueue(reserve, receiver.Flag);
                                        GetBuilding(receiver.Building).TrackFreight(reserve, 1);
                                        continue;
                                    }
                                }
                                int priority = 0;
                                var type = Resource.Type.None;

                                for (int i = 0; i < Global.NUM_RESOURCE_TYPES; i++)
                                {
                                    if (keepReserve && i == (int)Resource.Type.Plank)
                                        continue;

                                    if (LocalStock(inventory, (Resource.Type)i) != 0 &&
                                        player.GetInventoryPriority((Resource.Type)i) >= priority)
                                    {
                                        priority = player.GetInventoryPriority((Resource.Type)i);
                                        type = (Resource.Type)i;
                                    }
                                }

                                if (type != Resource.Type.None)
                                {
                                    inventory.AddToQueue(type, 0);
                                }
                            }
                        }
                    }

                    if (sourceInventoryIndex == 0)
                        continue;

                    var search = new FlagSearch(this);
                    data.Resource = resource;
                    data.Search = search;
                    data.SteelYards = null;
                    data.Replacements?.Clear();
                    Array.Clear(data.MaxPriority, 0, sourceInventoryIndex);
                    Array.Clear(data.Flags, 0, sourceInventoryIndex);

                    for (int i = 0; i < sourceInventoryIndex; ++i)
                    {
                        var flag = this.Flags[sourceInventories[i].Flag];
                        // Note: it seems that SearchDirection was abused for indexing here but (Direction)i will not work with i >= 6.
                        // We added a general purpose tagged object for flags instead.
                        flag.Tag = i;
                        search.AddSource(flag);
                    }

                    search.Execute(UpdateInventoriesCb, false, true, data);

                    // ServeSiege can already have reserved a bar. Only fill the
                    // uncovered demand, before committing any workshop orders.
                    if (data.SteelYards != null)
                        for (int i = 0; i < sourceInventoryIndex; ++i)
                            if (data.SteelYards[i] is { } yard &&
                                (RulesV68 || data.Flags[i]?.Building?.BuildingType == Building.Type.WeaponSmith))
                            {
                                sourceInventories[i].AddToQueue(resource, yard.Index);
                                data.MaxPriority[i] = -1;
                            }

                    if (data.Replacements != null)
                        foreach (var (source, target, depth) in data.Replacements)
                        {
                            var inventory = sourceInventories[source];
                            if (data.MaxPriority[source] < 0 || data.MaxPriority[source] > 0 &&
                                !(resource == Resource.Type.Lumber && data.Flags[source].Building.SupportsWoodFuel)) continue;
                            if (inventory.GetQueuedResources().Any(entry => entry.Destination == target.Index) ||
                                !target.CoverDelayedOrder(resource, depth, GetFlag(inventory.Flag))) continue;
                            inventory.AddToQueue(resource, target.Index);
                            data.MaxPriority[source] = -1;
                        }

                    for (int i = 0; i < sourceInventoryIndex; ++i)
                    {
                        if (data.MaxPriority[i] > 0)
                        {
                            Log.Verbose.Write(ErrorSystemType.Game, $" dest for inventory {i} found");
                            var destinationBuilding = data.Flags[i].Building;
                            // Earlier warehouses may already have spent the last spare plank.
                            if (resource == Resource.Type.Plank && player.IsAI &&
                                destinationBuilding.SupportsWoodFuel && !player.CanSpareFuel(resource))
                                continue;
                            if (RulesV41 && resource is Resource.Type.Plank or Resource.Type.Stone &&
                                destinationBuilding.OrderWouldSpendReserve(resource))
                                continue;

                            if (!destinationBuilding.AddRequestedResource(resource, false))
                            {
                                throw new WimpeltalException(this, ErrorSystemType.Game, "Failed to request resource.");
                            }

                            // A priority gallery can draw from its own castle. Never
                            // send a carrier from the castle flag back to itself.
                            if (BowRulesV24 && destinationBuilding.Index == sourceInventories[i].Building &&
                                destinationBuilding.ConstructionPriority && resource is Resource.Type.Plank or Resource.Type.Stone)
                            {
                                sourceInventories[i].PopResource(resource);
                                destinationBuilding.RequestedResourceDelivered(resource);
                            }
                            else sourceInventories[i].AddToQueue(resource, destinationBuilding.FlagIndex);
                        }
                    }
                }

                ++arrayIndex;
            }
        }

        void CheckMapScrolled()
        {
            var renderMap = Map?.RenderMap;

            if (renderMap == null)
            {
                lastRenderMap = null;
                mapScrolled = false;
                drawArea.Clear();
                return;
            }

            mapScrolled = renderMap != lastRenderMap || renderMap.ScrollX != lastScrollX || renderMap.ScrollY != lastScrollY;
            lastRenderMap = renderMap;
            lastScrollX = renderMap.ScrollX;
            lastScrollY = renderMap.ScrollY;
            if (mapScrolled) drawArea.Update(Map, renderMap);
        }

        void UpdateMapObjects()
        {
            if (mapScrolled)
                UpdateRenderObjectArea();

            // Note: Enumerating a concurrent dictionary is safe without copying it.
            foreach (var renderObject in renderObjects)
                renderObject.Value.Update(Tick, Map.RenderMap, renderObject.Key, mapScrolled, this);
        }

        // Rows and columns around the visible map area in which map objects get render objects.
        // Sprites reach up to the tile above and high positions are drawn up to 7 rows higher.
        const int RenderObjectAreaMarginTop = 2;
        const int RenderObjectAreaMarginBottom = 8;
        const int RenderObjectAreaMarginX = 2;

        internal bool HasVisibleTerritory(uint player, in Render.TerritoryView view)
        {
            // The renderer already maintains the visible tile neighbourhood,
            // including the extra rows needed on high ground and at map seams.
            foreach (var tile in renderObjectArea)
            {
                if (!Map.HasOwner(tile) || Map.GetOwner(tile) != player) continue;
                var point = Map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(tile);
                if (view.Visible(point.X, point.Y)) return true;
            }
            // A marker lies between tiles and can remain on screen after the
            // last owned vertex has left it. Use its actual painted bounds.
            foreach (var pair in renderBorderSegments)
                if (pair.Value.VisibleTo(player, view)) return true;
            return false;
        }

        void UpdateRenderObjectArea()
        {
            var renderMap = Map.RenderMap;
            int scrollX = (int)renderMap.ScrollX;
            int scrollY = (int)renderMap.ScrollY;
            int columns = (int)renderMap.NumVisibleColumns + RenderObjectAreaMarginX;
            int rows = (int)renderMap.NumVisibleRows + RenderObjectAreaMarginBottom;

            nextRenderObjectArea.Clear();

            for (int r = -RenderObjectAreaMarginTop; r < rows; ++r)
            {
                int row = scrollY + r;
                // The same as RenderMap.GetMapOffset: the first column moves right every second row.
                int firstColumn = scrollX + (int)Math.Floor(row / 2.0);

                for (int c = -RenderObjectAreaMarginX; c < columns; ++c)
                    nextRenderObjectArea.Add(Map.WrappedPosition(firstColumn + c, row));
            }

            foreach (var position in renderObjectArea)
            {
                if (!nextRenderObjectArea.Contains(position) && renderObjects.TryRemove(position, out var renderObject) && renderObject != null)
                    renderObject.Delete();
            }

            foreach (var position in nextRenderObjectArea)
            {
                if (!renderObjectArea.Contains(position))
                    AddRenderMapObject(position);
            }

            (renderObjectArea, nextRenderObjectArea) = (nextRenderObjectArea, renderObjectArea);
        }

        void AddRenderMapObject(MapPos position)
        {
            var obj = Map.GetObject(position);

            if (obj == Map.Object.None || obj == Map.Object.Flag || obj == Map.Object.SmallBuilding ||
                obj == Map.Object.LargeBuilding || obj == Map.Object.Castle || renderObjects.ContainsKey(position))
                return;

            var renderObject = new Render.RenderMapObject(obj, renderView.GetLayer(Layer.Objects), renderView.SpriteFactory, renderView.DataSource);

            renderObject.Visible = true;

            renderObjects.TryAdd(position, renderObject);
        }

        void UpdateFlags()
        {
            // flag.Update() may change the collection.
            foreach (var flag in Flags.Snapshot())
                flag.Update();
        }

        void UpdateRoads()
        {
            // New road segments are positioned when they are added.
            if (!mapScrolled)
                return;

            foreach (var renderRoadSegment in renderRoadSegments)
                renderRoadSegment.Value?.Update(Map.RenderMap);
        }

        void UpdateBorders()
        {
            // New border segments are positioned when they are added.
            if (!mapScrolled)
                return;

            foreach (var renderBorderSegment in renderBorderSegments)
                renderBorderSegment.Value?.Update(Map.RenderMap);
        }

        // After loading and during periodic maintenance.
        void RepairOrphanedWorkerRequests()
        {
            foreach (var building in Buildings)
            {
                // Older saves counted failed dispatches as reinforcements.
                if (building.BuildingType == Building.Type.Castle && !building.IsBurning)
                {
                    GetPlayer(building.Player).RepairCastleKnightRequests(
                        knights[building.Player].Count(k => k.IsIncomingCastleGuard(building)));
                    continue;
                }

                if (building.IsBurning || building.HasSerf || !building.SerfRequested)
                    continue;

                var workerType = building.IsLeveling ? Serf.Type.Digger :
                    Building.IsStore(building.BuildingType) && building.IsDone ? Serf.Type.Transporter :
                    !RulesV76 ? Serf.Type.None : building.IsDone ? Building.Requests[(int)building.BuildingType].SerfType : Serf.Type.Builder;
                if (workerType is Serf.Type.None or >= Serf.Type.Knight0 and <= Serf.Type.Knight4)
                    continue;

                // Keep a valid reservation through the worker's departure from the warehouse and walk.
                if (!Serfs.Any(serf => serf.Player == building.Player && serf.SerfType == workerType &&
                    serf.IsRelatedTo(building.FlagIndex, Direction.None)))
                    building.RequestedSerfLost();
            }
        }

        // As no roads are built manually in this case
        // we have to scan the map and add render objects
        // for all road segments.
        // Normalize both Amiga and text saves before reconstructing roads.
        // Demolition also releases pending deliveries and the building flag.
        void RemoveRetiredGoods()
        {
            foreach (var inventory in Inventories) inventory.RemoveRetiredGoods();
            foreach (var flag in Flags) flag.RemoveRetiredGoods();
            foreach (var serf in Serfs)
            {
                if (serf.SerfType is not (Serf.Type.Toolmaker or Serf.Type.BoatBuilder))
                {
                    serf.DiscardLegacyCargo();
                    continue;
                }
                var player = GetPlayer(serf.Player);
                var stock = GetPlayerInventories(player)
                    .Where(inv => GetBuilding(inv.Building) is { IsBurning: false })
                    .OrderByDescending(inv => serf.SerfState == Serf.State.IdleInStock && serf.IdleInStockInventoryIndex == inv.Index)
                    .ThenBy(inv => inv.Index).FirstOrDefault();
                serf.RetireWorkshopWorker(stock);
                player.IncreaseSerfCount(Serf.Type.Generic);
            }
            foreach (var building in Buildings.Where(b => b.BuildingType is Building.Type.ToolMaker or Building.Type.Boatbuilder).ToList())
            {
                if (!building.IsBurning) DemolishBuilding(building.Position);
                DeleteBuilding(building);
            }
            foreach (var player in Players) player.RemoveRetiredStats();
            RepairInventorySerfCounts();
        }

        // The world was replaced as a whole by a match snapshot. Same order as after
        // loading a save, but nothing in the simulation may change here.
        internal void RebuildVisuals()
        {
            if (renderView == null) return;

            ClearVisuals();
            AddAllSerfsForDrawing();
            foreach (var building in Buildings.ToList())
                if (building.Index != 0) OnObjectPlaced(building.Position);
            foreach (var flag in Flags.ToList())
                if (flag.Index != 0) OnObjectPlaced(flag.Position);
            foreach (var position in Map.Geometry) UpdateBorders(position);
            PostLoadRoads();
        }

        void PostLoadRoads()
        {
            foreach (var position in Map.Geometry)
            {
                if (Map.Paths(position) != 0)
                {
                    var cycle = new DirectionCycleCW(Direction.Right, 3);

                    foreach (var direction in cycle)
                    {
                        if (Map.HasPath(position, direction))
                            AddRoadSegment(position, direction);
                    }
                }
            }
        }

        internal Serf NextStoredKnight(Inventory stock, Serf.Type rank) => knights[stock.Player]
            .Where(k => k.SerfType == rank && k.SerfState == Serf.State.IdleInStock && k.IdleInStockInventoryIndex == stock.Index)
            .MinBy(k => k.Index);

        class SendSerfToFlagData
        {
            public Building Building;
            public int SerfType;
            public int DestIndex;
            public Inventory Fallback;
            public int BestRank = -1;
            public Building Castle;
            public Serf Guard;
            public bool UseGuard;
            public bool DispatchKnight()
            {
                if (Fallback == null || BestRank < 0) return false;
                if (UseGuard && !Castle.RelieveGuard(Guard)) return false;
                if (Fallback.CallOutSerf((Serf.Type)((int)Serf.Type.Knight0 + BestRank)) is not { } knight) return false;
                Building.KnightRequestGranted();
                knight.GoOutFromInventory(Fallback.Index, Building.FlagIndex, -1);
                Fallback.OfferNextKnight(knight.SerfType);
                return true;
            }

            HashSet<uint> specialistStocks;

            public bool TrySpecialist(Flag flag, Inventory inventory)
            {
                var job = (Serf.Type)SerfType;
                if (inventory.HasSerf(job)) return DispatchCivilian(inventory);

                // Only one idle specialist per stock is cached. Scan once per
                // order, not once per warehouse, for additional idle workers.
                if (specialistStocks == null)
                {
                    specialistStocks = [];
                    foreach (var s in flag.Game.Serfs.Snapshot())
                        if (s.SerfState == Serf.State.IdleInStock && s.SerfType == job && s.Player == flag.Player)
                            specialistStocks.Add(s.IdleInStockInventoryIndex);
                }
                if (specialistStocks.Contains(inventory.Index)) return DispatchCivilian(inventory);
                if (inventory.AvailableWorkerCount > 0)
                {
                    if (Fallback == null || Fallback.AvailableWorkerCount == 0) Fallback = inventory;
                }
                else if (flag.AcceptsSerfs() && !inventory.IsOutpost) Fallback ??= inventory;
                return false;
            }

            public bool DispatchCivilian(Inventory inventory, bool specialistsExhausted = false)
            {
                var worker = inventory.CallCivilian((Serf.Type)SerfType, specialistsExhausted);
                if (worker == null) return false;
                Building.SerfRequestGranted();
                worker.GoOutFromInventory(inventory.Index, (uint)DestIndex, -1);
                return true;
            }
        }

        static bool SendSerfToFlagSearchCallback(Flag flag, object data)
        {
            if (!flag.HasInventory())
            {
                return false;
            }

            var sendData = data as SendSerfToFlagData;

            // Inventory reached
            var building = flag.Building;
            var inventory = building.Inventory;

            int type = sendData.SerfType;

            if (type < 0)
            {
                // The first reachable store wins ties, but a nearer recruit must
                // not mask an experienced knight in another connected store.
                // During relief, prefer the castle on ties. Commit a guard
                // change only after this route has won the entire search.
                bool home = building == sendData.Castle;
                for (int rank = 4; rank >= -type - 1 && rank >= sendData.BestRank; --rank)
                {
                    if (rank == sendData.BestRank && !home) break;
                    var job = (Serf.Type)((int)Serf.Type.Knight0 + rank);
                    bool available = inventory.HasSerf(job);
                    if (available && !flag.Game.LetsKnightGo(inventory, sendData.Building)) break;
                    if (!available && !(home && sendData.Guard?.SerfType == job)) continue;
                    sendData.UseGuard = !available;
                    sendData.BestRank = rank;
                    sendData.Fallback = inventory;
                    if (rank == 4 && (sendData.Castle == null || home)) return sendData.DispatchKnight();
                    break;
                }
            }
            else return sendData.TrySpecialist(flag, inventory);

            return false;
        }

        void UpdateBuildings(bool advanceSimulation, bool draw)
        {
            if (advanceSimulation && RulesV58) UpdateSiege(state.GameTimeTicksOfSecond < tickDifference);
            if (advanceSimulation) UpdateSea();
            if (advanceSimulation && bridges.Count != 0 && state.GameTimeTicksOfSecond < tickDifference) UpdateBridges();
            // A building may delete itself during Update.
            foreach (var site in Buildings.Snapshot())
            {
                if (advanceSimulation)
                {
                    if (BowRules && site.Index != 0 && state.GameTimeTicksOfSecond < tickDifference &&
                        site.IsDone && !site.IsBurning && (site.IsMilitary() || site.BuildingType == Building.Type.Bowyer ||
                            site.BuildingType == Building.Type.Harbour && site.AllArchers.Count != 0))
                        site.UpdateArchery(tickDifference);
                    else if (ArcherPaceRules && site.CheckArcherSteps && BowRules && site.IsDone && !site.IsBurning)
                        site.UpdateArcherArrivals(tickDifference);
                    site.Update(Tick);
                }

                if (draw && site.Index > 0u)
                {
                    if (renderBuildings.TryGetValue(site, out var renderBuilding))
                    {
                        // if a building burns we have to update its rendering so ensure that is is updated when visible
                        if (site.IsBurning)
                        {
                            if (renderBuilding.Visible)
                            {
                                if (!renderBuildingsInProgress.Contains(renderBuilding))
                                    renderBuildingsInProgress.Add(renderBuilding);
                            }
                        }

                        // Outside the picture only a camera move changes a building's sprites.
                        bool near = drawArea.Contains(site.Position);
                        if (near || mapScrolled || !renderBuilding.Positioned)
                            renderBuilding.Update(Tick, Map.RenderMap, site.Position);
                        if (!near) renderBuilding.RestartSounds();
                    }
                }
            }

            if (!draw) return;

            for (int i = renderBuildingsInProgress.Count - 1; i >= 0; --i)
            {
                if (!renderBuildingsInProgress[i].UpdateProgress()) // no more updating needed
                    renderBuildingsInProgress.RemoveAt(i);
            }
        }

        void UpdateSerfs(bool advanceSimulation, bool draw)
        {
            var serfList = Serfs.Snapshot();

            // A swap can change an earlier traveller's pose. Draw both ends of
            // the exchange from the same tick, independent of their update order.
            if (advanceSimulation)
                foreach (var serf in serfList)
                    if (!serf.RemovedFromGame)
                        serf.Update();

            if (!draw) return;
            foreach (var serf in serfList)
            {
                if (!serf.RemovedFromGame && serf.Index > 0u &&
                    renderSerfs.TryGetValue(serf, out var renderSerf))
                {
                    if (!drawArea.Contains(serf.Position) && !(renderView.TracksWalkersOnGround && serf.LeavesGroundTracks))
                    {
                        renderSerf.Rest();
                        continue;
                    }
                    renderSerf.Update(this, renderView.DataSource, Tick, Map, serf.Position);
                    // The worker has just advanced. Resolve the cut on the same
                    // tick as the axe rather than the preceding map update.
                    if (serf is { SerfState: Serf.State.Logging, Animation: 118 or 120 } logger &&
                        renderObjects.TryGetValue(logger.Position, out var trunk))
                        trunk.UpdateLimbs(logger);
                }
            }
        }

        void RecordPlayerHistory(int maxLevel, int aspect, int[] historyIndex, Values values)
        {
            uint total = 0;

            foreach (var value in values)
            {
                total += value.Value;
            }

            total = Math.Max(1u, total);

            for (int i = 0; i < maxLevel + 1; ++i)
            {
                int mode = (aspect << 2) | i;
                int index = historyIndex[i];

                foreach (var value in values)
                {
                    Players[value.Key].SetPlayerStatHistory(mode, index, (uint)(100ul * value.Value / total));
                }
            }
        }

        void UpdateWinner()
        {
            if (winningPlayer >= 0)
                return;

            // A seat still choosing its site (including delayed AI)
            // is not defeated. HasCastle stays true after the castle falls.
            int founded = Players.Count(player => player.HasCastle);
            if (founded < 2 || ((Online != null || CustomVictory.HasValue) && founded < Players.Count()))
                return;

            var survivors = Buildings.Where(HoldsRealm)
                .Select(building => building.Player).DistinctBy(TeamOf)
                .Take(2).ToArray();
            if (survivors.Length == 1)
            {
                // In a project mission conquest replaces the supporting quests only.
                if (Project is { } project && MissionGoals(survivors[0]).Any(g => project.Find(g.Key) != null && g.Current == 0)) return;
                // The last missions also demand every remaining garrison.
                if (survivors[0] == 0 && objectives[0]?.Any(g => g.Key == "Strongholds") == true) return;
                winningPlayer = (int)survivors[0];
                gameEndPending = true;
                // The result dialog tells the defeated as well.
                defeatPending.Clear();
            }
        }

        internal static uint HistorySum(Player player, Resource.Type resource) =>
            player.RecentProduction(resource);

        internal static readonly Building.Type[] IntroductionSteps =
            [Building.Type.Castle, Building.Type.Lumberjack, Building.Type.Sawmill,
             Building.Type.Stonecutter, Building.Type.Hut];

        // Both the guide and victory check follow actual land routes to the castle.
        // Avoid changing the search IDs used by transport and AI pathfinding.
        internal Dictionary<Building.Type, bool> TutorialConnections(Player player)
        {
            var reached = new HashSet<uint>();
            var queue = new Queue<Flag>();
            var sites = GetPlayerBuildings(player).Where(b => !b.IsBurning).ToArray();
            foreach (var building in sites)
                if (building.BuildingType == Building.Type.Castle && GetFlag(building.FlagIndex) is { } root)
                {
                    queue.Enqueue(root);
                    reached.Add(root.Index);
                }
            while (queue.TryDequeue(out var flag))
                foreach (var d in DirectionCycleCW.CreateDefault())
                    if (flag.HasPath(d) && !flag.IsWaterPath(d) && flag.GetOtherEndFlag(d) is { } next &&
                        next.Player == player.Index && reached.Add(next.Index))
                        queue.Enqueue(next);

            var result = new Dictionary<Building.Type, bool>();
            foreach (var site in sites)
                result[site.BuildingType] = result.GetValueOrDefault(site.BuildingType) || reached.Contains(site.FlagIndex);
            return result;
        }

        /* The human player completes a tutorial with its goal (Amiga
           update_game_stats @0x86ac). */
        void UpdateTutorial()
        {
            var player = GetPlayer(0);

            if (winningPlayer >= 0 || player == null)
            {
                return;
            }

            bool completed = false;

            switch (tutorialLevel)
            {
                case 1:  // Military buildings
                    completed =
                        player.GetCompletedBuildingCount(Building.Type.Hut) != 0 &&
                        player.GetCompletedBuildingCount(Building.Type.Tower) != 0 &&
                        player.GetCompletedBuildingCount(Building.Type.Fortress) != 0;
                    break;
                case 2:  // Stone and planks
                    completed = HistorySum(player, Resource.Type.Stone) >= 5 &&
                                HistorySum(player, Resource.Type.Plank) >= 5;
                    break;
                case 3:  // Food
                    completed = HistorySum(player, Resource.Type.Fish) >= 5 &&
                                HistorySum(player, Resource.Type.Meat) >= 5 &&
                                HistorySum(player, Resource.Type.Bread) >= 5;
                    break;
                case 4:  // Steel and gold
                    completed = HistorySum(player, Resource.Type.Steel) >= 5 &&
                                HistorySum(player, Resource.Type.GoldBar) >= 5;
                    break;
                case 5:
                    completed = HistorySum(player, Resource.Type.Sword) >= 5 &&
                                HistorySum(player, Resource.Type.Shield) >= 5;
                    break;
                case GameInfo.IntroductionLevel:
                    var connected = TutorialConnections(player);
                    completed = IntroductionSteps.All(type => connected.GetValueOrDefault(type));
                    break;
                default:  // Conquer the enemy's land
                    {
                        var enemy = GetPlayer(1);
                        completed = (enemy == null) || (enemy.LandArea == 0);
                        break;
                    }
            }

            if (completed)
            {
                winningPlayer = 0;
                gameEndPending = true;
            }
        }

        // Update statistics of the game. 
        void UpdateGameStats()
        {
            var playerList = Players.ToList();

            if ((int)state.GameStatsCounter > tickDifference)
            {
                state.GameStatsCounter -= (uint)tickDifference;
            }
            else
            {
                state.GameStatsCounter += (uint)(PlayerHistoryTicks - tickDifference);

                int updateLevel = 0;

                // Update first level index 
                state.PlayerHistoryIndex[0] = state.PlayerHistoryIndex[0] + 1 < 112 ? state.PlayerHistoryIndex[0] + 1 : 0;
                --state.PlayerHistoryCounter[0];

                if (state.PlayerHistoryCounter[0] < 0)
                {
                    updateLevel = 1;
                    state.PlayerHistoryCounter[0] = 3;

                    // Update second level index 
                    state.PlayerHistoryIndex[1] = state.PlayerHistoryIndex[1] + 1 < 112 ? state.PlayerHistoryIndex[1] + 1 : 0;
                    --state.PlayerHistoryCounter[1];

                    if (state.PlayerHistoryCounter[1] < 0)
                    {
                        updateLevel = 2;
                        state.PlayerHistoryCounter[1] = 4;

                        // Update third level index 
                        state.PlayerHistoryIndex[2] = state.PlayerHistoryIndex[2] + 1 < 112 ? state.PlayerHistoryIndex[2] + 1 : 0;
                        --state.PlayerHistoryCounter[2];

                        if (state.PlayerHistoryCounter[2] < 0)
                        {
                            updateLevel = 3;
                            state.PlayerHistoryCounter[2] = 4;

                            // Update fourth level index 
                            state.PlayerHistoryIndex[3] = state.PlayerHistoryIndex[3] + 1 < 112 ? state.PlayerHistoryIndex[3] + 1 : 0;
                        }
                    }
                }

                var values = new Values();

                // Store land area stats in history. 
                foreach (var player in playerList)
                {
                    values[player.Index] = player.LandArea;
                }

                RecordPlayerHistory(updateLevel, 1, state.PlayerHistoryIndex, values);

                // Store building stats in history. 
                foreach (var player in playerList)
                {
                    values[player.Index] = player.BuildingScore;
                }

                RecordPlayerHistory(updateLevel, 2, state.PlayerHistoryIndex, values);

                // Store military stats in history. 
                foreach (var player in playerList)
                {
                    values[player.Index] = player.MilitaryScore;
                }

                RecordPlayerHistory(updateLevel, 3, state.PlayerHistoryIndex, values);

                // Store condensed score of all aspects in history. 
                foreach (var player in playerList)
                {
                    values[player.Index] = player.Score;
                }

                RecordPlayerHistory(updateLevel, 0, state.PlayerHistoryIndex, values);

                if (gameType != (int)GameType.Tutorial)
                {
                    UpdateWinner();
                    UpdateDefeats();
                }
            }

            // An alternate win should register promptly even between history samples.
            if (HasMissionGoals && winningPlayer < 0 && state.GameTimeTicksOfSecond < tickDifference)
            {
                foreach (var realm in Players)
                {
                    if (!MissionGoalsMet(realm.Index) || !OwnCastleStands(realm)) continue;
                    winningPlayer = (int)realm.Index;
                    gameEndPending = true;
                    defeatPending.Clear();
                    break;
                }
            }

            // Tutorial completion follows the live counters, including at fast forward.
            if (gameType == (int)GameType.Tutorial && state.GameTimeTicksOfSecond < tickDifference)
                UpdateTutorial();
            // Beginner hints by mail, once per game second outside tutorials (read-only).
            else if (state.GameTimeTicksOfSecond < tickDifference)
            {
                if (GameTime == LessonSeconds) SendMissionLesson(false);
                if (GameTime == 90 * 60 && gameType == (int)GameType.Mission && winningPlayer < 0 && !MissionReminderHandled &&
                    GetPlayer(0) is { IsAI: false, IsInGame: true } human && !IsRealmEliminated(human))
                    human.AddNotification(Notification.Type.MissionReminder, Global.INVALID_MAPPOS, 0);
                BeginnerHints.Update(this);
                if (RulesV55 && winningPlayer < 0 && GameTime % 60 == 0)
                    RivalLetters.Settlements(this);
            }

            if ((int)state.HistoryCounter > tickDifference)
            {
                state.HistoryCounter -= (uint)tickDifference;
            }
            else
            {
                state.HistoryCounter += (uint)(6000 - tickDifference);

                int index = state.ResourceHistoryIndex;

                for (int resource = 0; resource < Global.NUM_RESOURCE_TYPES; ++resource)
                {
                    foreach (var player in playerList)
                    {
                        player.UpdateStats(resource, index);
                    }
                }

                state.ResourceHistoryIndex = index + 1 < 120 ? index + 1 : 0;
            }
        }

        // Generate an estimate of the amount of resources in the ground at map position.
        void GetResourceEstimate(MapPos position, uint weight, uint[] estimates)
        {
            if ((Map.GetObject(position) == Map.Object.None ||
                Map.GetObject(position) >= Map.Object.Tree0) &&
                Map.GetResourceType(position) != Map.Minerals.None)
            {
                uint value = weight * Map.GetResourceAmount(position);
                estimates[(int)Map.GetResourceType(position)] += value;
            }
        }

        bool RoadSegmentInWater(MapPos position, Direction direction)
        {
            if (direction > Direction.Down)
            {
                position = Map.Move(position, direction);
                direction = direction.Reverse();
            }

            bool water = false;

            switch (direction)
            {
                case Direction.Right:
                    if (Map.TypeDown(position) <= Map.Terrain.Water3 &&
                        Map.TypeUp(Map.MoveUp(position)) <= Map.Terrain.Water3)
                    {
                        water = true;
                    }
                    break;
                case Direction.DownRight:
                    if (Map.TypeUp(position) <= Map.Terrain.Water3 &&
                        Map.TypeDown(position) <= Map.Terrain.Water3)
                    {
                        water = true;
                    }
                    break;
                case Direction.Down:
                    if (Map.TypeUp(position) <= Map.Terrain.Water3 &&
                        Map.TypeDown(Map.MoveLeft(position)) <= Map.Terrain.Water3)
                    {
                        water = true;
                    }
                    break;
                default:
                    Debug.NotReached();
                    break;
            }

            return water;
        }

        internal void RebalanceWarehouseDeliveries(Flag warehouse)
        {
            if (!warehouse.AcceptsResources())
                return;

            // Compare serviced routes. Prefer fewer transfers, then fewer waiting goods,
            // and keep the existing destination when the new warehouse offers no improvement.
            var routes = new Dictionary<Flag, (int Roads, int Waiting, bool IsNew)>();
            var pending = new PriorityQueue<Flag, (int Roads, int Waiting, bool IsNew)>();
            foreach (var flag in Flags)
            {
                if (flag.Player != warehouse.Player || !flag.AcceptsResources())
                    continue;

                var start = (0, 0, flag == warehouse);
                routes.Add(flag, start);
                pending.Enqueue(flag, start);
            }

            while (pending.TryDequeue(out var flag, out var cost))
            {
                if (routes[flag] != cost)
                    continue;

                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    var neighbor = flag.GetOtherEndFlag(direction);
                    if (neighbor == null || neighbor.Player != warehouse.Player ||
                        !neighbor.HasTransporter(flag.GetOtherEndDirection(direction)))
                        continue;

                    var nextCost = (cost.Roads + 1, cost.Waiting + flag.GetRoadBacklog(direction), cost.IsNew);
                    if (routes.TryGetValue(neighbor, out var known) && nextCost.CompareTo(known) >= 0)
                        continue;

                    routes[neighbor] = nextCost;
                    pending.Enqueue(neighbor, nextCost);
                }
            }

            var improvedFlags = routes.Where(route => route.Value.IsNew).Select(route => route.Key).ToHashSet();
            var player = GetPlayer(warehouse.Player);
            foreach (var flag in improvedFlags)
                flag.RedirectWarehouseResources(warehouse, player);

            foreach (var serf in Serfs)
            {
                if (serf.Player == warehouse.Player)
                    serf.RedirectWarehouseCargo(warehouse, improvedFlags);
            }
        }

        internal void FlagResetTransport(Flag flag)
        {
            // Clear destination for any serf with resources for this flag. 
            foreach (var serf in Serfs.ToList())
            {
                serf.ResetTransport(flag);
            }

            ResetQueuedDeliveries(flag);
        }

        void ResetQueuedDeliveries(Flag flag)
        {
            foreach (var otherFlag in Flags.ToList())
            {
                flag.ResetTransport(otherFlag);
            }

            // Inventories
            foreach (var inventory in Inventories.ToList())
            {
                inventory.ResetQueueForDest(flag);
            }
        }

        void BuildingRemovePlayerRefs(Building building)
        {
            foreach (var player in Players.ToList())
            {
                if (player.SelectedObjectIndex == building.Index)
                {
                    player.SelectedObjectIndex = 0;
                }
            }
        }

        bool PathSerfIdleToWaitState(MapPos position, Direction edge)
        {
            // Look through serf array for the corresponding serf. 
            foreach (var serf in Serfs.ToList())
            {
                if (serf.Position == position && serf.OnRoute(edge) && serf.IdleToWaitState(position))
                {
                    return true;
                }
            }

            return false;
        }

        void RemoveRoadForwards(MapPos position, Direction direction)
        {
            var inDirection = Direction.None;

            while (true)
            {
                if (Map.GetIdleSerf(position))
                {
                    PathSerfIdleToWaitState(position, direction);
                }

                if (RepairSerfOccupancyAt(position) is { } serf)
                {
                    bool walking = serf.SerfState == Serf.State.Walking || serf.SerfState == Serf.State.Transporting;

                    if (!Map.HasFlag(position))
                    {
                        // Only serfs moving along the removed road become lost.
                        if (walking && serf.OnRoute(direction))
                        {
                            serf.SetLostState();
                        }
                    }
                    else if (walking || (inDirection != Direction.None && serf.SerfState == Serf.State.Delivering))
                    {
                        // Handle serf close to flag, where
                        // it should only be lost if walking
                        // in the wrong direction.
                        // Direction of the removed road at this flag.
                        var roadDirection = (inDirection == Direction.None) ? direction : inDirection.Reverse();
                        int walkingDirection = serf.WalkingDirection;

                        if (walkingDirection < 0)
                            walkingDirection += 6;

                        if (walkingDirection == (int)roadDirection)
                        {
                            serf.SetLostState();
                        }
                    }
                }

                if (Map.HasFlag(position))
                {
                    if (inDirection == Direction.None)
                        inDirection = direction;

                    var flag = Flags[Map.GetObjectIndex(position)];
                    flag.DeletePath(inDirection.Reverse());
                    break;
                }

                RemoveRoadSegment(position, direction);

                inDirection = direction;
                direction = Map.RemoveRoadSegment(ref position, direction);
            }
        }

        internal void RemoveRoad(Road road)
        {
            if (!road.Valid)
                return;

            if (BridgeAt(road.StartPosition, road.Directions.Last()) is { Finished: true } span)
            {
                RemoveBridge(span);
                return;
            }

            // NOTE: This will not remove the end flags!

            // move one path away from start flag and then call DemolishRoad which
            // will remove a whole road when given an inside path segment position
            var edge = road.Directions.Last();
            DemolishRoad(Map.Move(road.StartPosition, edge), edge.Reverse());
        }

        // Lost land removes every route crossing the tile. Orders from
        // players and removals from a flag always target a single route.
        bool DemolishRoad(MapPos position)
        {
            while (Map.IsWaterCrossing(position))
                if (!DemolishRoad(position, Direction.None)) return false;
            return DemolishRoad(position, Direction.None);
        }

        bool DemolishRoad(MapPos position, Direction edge)
        {
            var paths = Map.PathsThrough(position, edge);
            if (System.Numerics.BitOperations.PopCount(paths) < 2) return false;
            var path1Direction = (Direction)System.Numerics.BitOperations.TrailingZeroCount(paths);
            var path2Direction = (Direction)System.Numerics.BitOperations.TrailingZeroCount(paths & (paths - 1));

            // A building can have an extra entrance in the up-left direction.
            if (path2Direction == Direction.UpLeft && Misc.BitTest(paths, (int)Direction.Up))
                path2Direction = Direction.Up;

            if (!Map.RemoveRoadBackrefUntilFlag(position, path1Direction) ||
                !Map.RemoveRoadBackrefUntilFlag(position, path2Direction)) return false;
            RemoveRoadForwards(position, path1Direction);
            RemoveRoadForwards(position, path2Direction);

            return true;
        }

        /// <summary>
        /// Build flag on existing path. Path must be split in two segments.
        /// </summary>
        /// <param name="position"></param>
        internal void BuildFlagSplitPath(MapPos position)
        {
            // Find directions of path segments to be split. 
            var path1Direction = Direction.None;
            var cycle = DirectionCycleCW.CreateDefault();
            var iter = cycle.Begin() as Iterator<Direction>;

            for (; iter != cycle.End(); ++iter)
            {
                if (Map.HasPath(position, iter.Current))
                {
                    path1Direction = iter.Current;
                    break;
                }
            }

            var path2Direction = Direction.None;
            ++iter;

            for (; iter != cycle.End(); ++iter)
            {
                if (Map.HasPath(position, iter.Current))
                {
                    path2Direction = iter.Current;
                    break;
                }
            }

            // If last segment direction is UP LEFT it could
            // be to a building and the real path is at UP.
            if (path2Direction == Direction.UpLeft && Map.HasPath(position, Direction.Up))
            {
                path2Direction = Direction.Up;
            }

            if (path1Direction == Direction.None || path2Direction == Direction.None)
                return; // Should not happen, but to avoid exceptions just stop path splitting if it happens.

            BuildFlagSplitPath(position, path1Direction, path2Direction);
        }

        /// <summary>
        /// Splits the path which goes through the flag at the given position in the
        /// given directions. The flag may have other paths as well (e.g. if a nearby
        /// path is merged into an existing flag).
        /// </summary>
        internal void BuildFlagSplitPath(MapPos position, Direction path1Direction, Direction path2Direction)
        {
            var path1Data = new SerfPathInfo();
            var path2Data = new SerfPathInfo();

            path1Data.Serfs = new int[16];
            path2Data.Serfs = new int[16];

            Flag.FillPathSerfInfo(this, position, path1Direction, path1Data);
            Flag.FillPathSerfInfo(this, position, path2Direction, path2Data);

            var flag2 = Flags[(uint)path2Data.FlagIndex];
            var direction2 = path2Data.FlagDirection;
            int select = -1;

            if (flag2.SerfRequested(direction2))
            {
                foreach (var serf in Serfs.ToList())
                {
                    if (serf.PathSplited((uint)path1Data.FlagIndex, path1Data.FlagDirection,
                                         (uint)path2Data.FlagIndex, path2Data.FlagDirection,
                                         ref select))
                    {
                        break;
                    }
                }

                var pathData = (select == 0) ? path2Data : path1Data;
                var selectedFlag = Flags[(uint)pathData.FlagIndex];
                selectedFlag.CancelSerfRequest(pathData.FlagDirection);
                // Rule 70: a house helper on his way turns back, so both halves call anew.
                if (RulesV70 && select < 0) flag2.CancelSerfRequest(direction2);
            }

            var flag = Flags[Map.GetObjectIndex(position)];

            bool share = RulesV70 && !flag2.IsWaterPath(direction2);
            flag.RestorePathSerfInfo(path1Direction, path1Data, share && path1Data.SerfCount > 1 && path2Data.SerfCount == 0);
            flag.RestorePathSerfInfo(path2Direction, path2Data, share && path2Data.SerfCount > 1 && path1Data.SerfCount == 0);
        }

        bool MapTypesWithin(MapPos position, Map.Terrain low, Map.Terrain high)
        {
            if (Map.TypeUp(position) >= low &&
                Map.TypeUp(position) <= high &&
                Map.TypeDown(position) >= low &&
                Map.TypeDown(position) <= high &&
                Map.TypeDown(Map.MoveLeft(position)) >= low &&
                Map.TypeDown(Map.MoveLeft(position)) <= high &&
                Map.TypeUp(Map.MoveUpLeft(position)) >= low &&
                Map.TypeUp(Map.MoveUpLeft(position)) <= high &&
                Map.TypeDown(Map.MoveUpLeft(position)) >= low &&
                Map.TypeDown(Map.MoveUpLeft(position)) <= high &&
                Map.TypeUp(Map.MoveUp(position)) >= low &&
                Map.TypeUp(Map.MoveUp(position)) <= high)
            {
                return true;
            }

            return false;
        }

        void FlagRemovePlayerRefs(Flag flag)
        {
            foreach (var player in Players.ToList())
            {
                if (player.SelectedObjectIndex == flag.Index)
                {
                    player.SelectedObjectIndex = 0;
                }
            }
        }

        bool DemolishFlag(MapPos position)
        {
            RemoveBankBridges(position);
            // Handle any serf at position. 
            RepairSerfOccupancyAt(position)?.FlagDeleted(position);

            var flag = Flags[Map.GetObjectIndex(position)];

            if (flag.HasBuilding)
            {
                if (!flag.Building.IsBurning)
                {
                    throw new WimpeltalException(this, ErrorSystemType.Game, "Failed to demolish flag with building.");
                }

                // The building is burning but still connected to the flag. This happens if a burning
                // building (e.g. a conquered castle) causes the loss of the land of its own flag.
                // The path to the building is removed now (normally DemolishBuilding does it after
                // burning it up). Otherwise the path would be merged with the roads of the flag.
                Map.DeletePath(position, Direction.UpLeft);
                Map.DeletePath(Map.MoveUpLeft(position), Direction.DownRight);
                flag.UnlinkBuilding();
            }

            FlagRemovePlayerRefs(flag);

            // Handle connected flag. 
            flag.MergePaths(position);

            // Update serfs with reference to this flag. 
            foreach (var serf in Serfs.ToList())
            {
                serf.PathMerged(flag);
            }

            // Remove resources from flag. 
            flag.RemoveAllResources();

            DeleteFlag(flag);

            return true;
        }

        bool DemolishBuilding(MapPos position, Action<Building> onFire = null, bool immediate = false)
        {
            var building = Buildings[Map.GetObjectIndex(position)];
            bool founded = RulesV74 && immediate && SeaPlaceOf(building.Index) is { Founded: true };

            if (building.Dismantle(immediate, onFire))
            {
                BuildingRemovePlayerRefs(building);

                // Remove path to building (it may have been removed with the flag already, see DemolishFlag). 
                if (Map.HasPath(position, Direction.DownRight))
                {
                    Map.DeletePath(position, Direction.DownRight);
                    Map.DeletePath(Map.MoveDownRight(position), Direction.UpLeft);
                }

                // Disconnect flag. 
                var flag = Flags[building.FlagIndex];

                if (flag != null)
                {
                    flag.UnlinkBuilding();
                    FlagResetTransport(flag);
                }

                if (immediate) DeleteBuilding(building);
                if (founded) UpdateLandOwnership(position);
                return true;
            }

            return false;
        }

        internal void PlayerDefeated(uint playerIndex)
        {
            if (gameType != (int)GameType.Tutorial)
            {
                UpdateWinner();
                UpdateDefeats();
            }
        }

        /// <summary>
        /// Map position is lost to the owner, demolish everything.
        /// </summary>
        /// <param name="position"></param>
        void SurrenderLand(MapPos position, Action<Building> onFire)
        {
            if (Map.BridgeDecks.TryGetValue(position, out var span)) RemoveBridge(span);
            // Remove building
            if (Map.HasBuilding(position))
            {
                DemolishBuilding(position, onFire);
            }

            if (!Map.HasFlag(position) && Map.Paths(position) != 0)
            {
                DemolishRoad(position);
            }

            // Remove roads and building around position
            bool removeRoads = Map.HasFlag(position);
            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                var adjacentPosition = Map.Move(position, direction);

                if (Map.GetObject(adjacentPosition) >= Map.Object.SmallBuilding &&
                    Map.GetObject(adjacentPosition) <= Map.Object.Castle)
                {
                    DemolishBuilding(adjacentPosition, onFire);
                }

                if (removeRoads && (Map.Paths(adjacentPosition) & Misc.Bit((int)direction.Reverse())) != 0)
                {
                    DemolishRoad(adjacentPosition, direction.Reverse());
                }
            }

            // Remove flag
            if (Map.GetObject(position) == Map.Object.Flag)
            {
                // Ensure that buildings are demolished before their flags
                if (Map.HasBuilding(Map.MoveUpLeft(position)))
                    DemolishBuilding(Map.MoveUpLeft(position), onFire);

                DemolishFlag(position);
            }
        }

        void DemolishFlagAndRoads(MapPos position)
        {
            if (Map.HasFlag(position))
            {
                // Remove roads around position
                var cycle = DirectionCycleCW.CreateDefault();

                foreach (var direction in cycle)
                {
                    var adjacentPosition = Map.Move(position, direction);

                    if ((Map.Paths(adjacentPosition) & Misc.Bit((int)direction.Reverse())) != 0)
                    {
                        DemolishRoad(adjacentPosition, direction.Reverse());
                    }
                }

                DemolishFlag(position);
            }
            else if (Map.Paths(position) != 0)
            {
                DemolishRoad(position);
            }
        }

        #endregion


        internal void ReadFrom(SaveReaderBinary reader)
        {
            eliminated.Clear();
            Array.Clear(survivingPost);
            CustomVictory = null;
            CustomTribock = null;
            CustomShips = null;
            // Load these first so map dimensions can be reconstructed.
            // This is necessary to load map positions.

            reader.Skip(74);
            gameType = reader.ReadWord(); // 74
            reader.Skip(2);  // 76
            state.Tick = reader.ReadWord(); // 78
            state.GameStatsCounter = 0;
            state.HistoryCounter = 0;

            reader.Skip(4);

            state.Random = new Random(reader.ReadWord(), reader.ReadWord(), reader.ReadWord()); // 84, 86, 88

            int maxFlagIndex = reader.ReadWord(); // 90
            int maxBuildingIndex = reader.ReadWord(); // 92
            int maxSerfIndex = reader.ReadWord(); // 94

            reader.Skip(2); // 96, was next_index
            state.FlagSearchCounter = reader.ReadWord(); // 98

            reader.Skip(4);

            for (int i = 0; i < 4; ++i)
            {
                state.PlayerHistoryIndex[i] = reader.ReadWord(); // 104 + i*2
            }

            for (int i = 0; i < 3; ++i)
            {
                state.PlayerHistoryCounter[i] = reader.ReadWord(); // 112 + i*2
            }

            state.ResourceHistoryIndex = reader.ReadWord(); // 118

            reader.Skip(2);
            int tutorialLevel = reader.ReadWord(); // 122
            int missionLevel = reader.ReadWord(); // 124
            SetGameType(gameType, gameType == (int)GameType.Tutorial ? tutorialLevel : missionLevel);

            reader.Skip(48);

            int maxInventoryIndex = reader.ReadWord(); // 174

            reader.Skip(14); // 180 was max_next_index

            int mapSize = reader.ReadWord(); // 190

            // Avoid allocating a huge map if the input file is invalid
            if (mapSize < 3 || mapSize > 10)
            {
                throw new WimpeltalException(ErrorSystemType.Game, "Invalid map size in file");
            }

            Map = new Map(new MapGeometry((uint)mapSize), renderView);

            reader.Skip(8);
            state.MapGoldMoraleFactor = reader.ReadWord(); // 200
            reader.Skip(2);
            reader.ReadByte(); // 204: former score leader

            reader.Skip(45);

            // Load players state from save game.
            for (uint i = 0; i < 4; ++i) // Legacy binary layout has exactly four player records.
            {
                var playerReader = reader.Extract(8628);
                playerReader.Skip(130);

                if (Misc.BitTest(playerReader.ReadByte(), 6))
                {
                    playerReader.Reset();

                    var player = Players.GetOrInsert(i);

                    player.ReadFrom(playerReader);
                }
            }
            // Load map state from save game. 
            uint tileCount = Map.Columns * Map.Rows;
            var mapReader = reader.Extract(8 * tileCount);
            Map.ReadFrom(mapReader);

            LoadSerfs(reader, maxSerfIndex);
            LoadFlags(reader, maxFlagIndex);
            LoadBuildings(reader, maxBuildingIndex);
            LoadInventories(reader, maxInventoryIndex);
            RepairMapSerfOccupancy();
            restoreWorkplacesOnResume = true;
            InitKnights();
            state.GoldTotal = CountLegacyGold();
            RestoreLegacyAI();

            state.GameSpeed = 0;
            gameSpeedSave = GameState.DEFAULT_GAME_SPEED;

            if (renderView != null)
                Map.AttachToRenderLayer(renderView.GetLayer(Layer.Landscape), renderView.GetLayer(Layer.Waves), renderView.DataSource);

            RemoveRetiredGoods();
            InitLandOwnershipPreservingThreatLevels();
            PostLoadRoads();
            ReconcileRoadAssignments();
            RepairOrphanedWorkerRequests();
            UpdateDefeats();

            Map.AddChangeHandler(this);
        }

        uint CountLegacyGold()
        {
            static bool IsGold(Resource.Type resource) => resource == Resource.Type.GoldOre || resource == Resource.Type.GoldBar;

            uint total = Map.GetGoldDeposit();
            foreach (var inventory in Inventories)
            {
                total += inventory.GetCountOf(Resource.Type.GoldOre) + inventory.GetCountOf(Resource.Type.GoldBar);
                foreach (var (resource, _) in inventory.GetQueuedResources())
                    if (IsGold(resource))
                        ++total;
            }

            foreach (var building in Buildings)
                if (building.IsDone && !building.IsBurning &&
                    (building.IsMilitary(includeCastle: false) || building.BuildingType == Building.Type.GoldSmelter))
                    total += building.GetResourceCountInStock(1);

            foreach (var flag in Flags)
                for (int slot = 0; slot < Global.FLAG_MAX_RES_COUNT; ++slot)
                    if (IsGold(flag.GetResourceAtSlot(slot)))
                        ++total;

            foreach (var serf in Serfs)
                if (IsGold(serf.GetHeldResource(out _)))
                    ++total;

            return total;
        }

        // Optional presentation data. Keep it out of the simulation and online checksum.
        internal string SavedChronicle { get; set; }

        internal void ReadFrom(SaveReaderText reader)
        {
            eliminated.Clear();
            Array.Clear(survivingPost);
            // Load essential values for calculating map positions
            // so that map positions can be loaded properly.
            var sections = reader.GetSections("game");

            if (sections == null || sections.Count == 0 || sections[0] == null)
            {
                throw new WimpeltalException(ErrorSystemType.Game, "Failed to find section \"game\"");
            }

            var gameReader = sections[0];
            SavedChronicle = gameReader.HasValue("chronicle") ? gameReader.Value("chronicle").ReadString() : null;
            uint size = gameReader.Value("map.size").ReadUInt();

            // Initialize remaining map dimensions.
            Map = new Map(new MapGeometry(size, gameReader.HasValue("map.square"), gameReader.HasValue("map.island"), gameReader.HasValue("map.homes")), renderView);
            ReadHomeSites(gameReader);

            foreach (var subreader in reader.GetSections("map"))
            {
                Map.ReadFrom(subreader);
            }

            Map.ReadWateredFields(gameReader);
            LocalTribockAdvice.Read(gameReader);
            gameType = gameReader.Value("game_type").ReadInt();
            CustomVictory = gameReader.HasValue("victory") ? (VictoryCondition)gameReader.Value("victory").ReadInt() : null;
            CustomTribock = gameReader.HasValue("tribock") ? gameReader.Value("tribock").ReadBool() : null;
            CustomShips = gameReader.HasValue("ships") ? gameReader.Value("ships").ReadBool() : null;

            if (gameReader.HasValue("mission_level"))
            {
                tutorialLevel = gameReader.Value("tutorial_level").ReadInt();
                missionLevel = gameReader.Value("mission_level").ReadInt();
                ReadMissionGoals(gameReader);
                int savedWinner = gameReader.Value("winning_player").ReadInt();
                if (gameType == (int)GameType.Tutorial || gameReader.HasValue("winner_by_castles"))
                    winningPlayer = savedWinner;
            }
            else
            {
                /* Older saves have no game type of their own. */
                SetGameType((int)GameType.OnePlayer, 0);
            }

            state.Tick = (ushort)gameReader.Value("tick").ReadUInt();
            state.GameStatsCounter = gameReader.Value("game_stats_counter").ReadUInt();
            state.HistoryCounter = gameReader.Value("history_counter").ReadUInt();

            state.Random = new Random(gameReader.Value("random").ReadString());
            state.FlagSearchCounter = (ushort)gameReader.Value("flag_search_counter").ReadUInt();

            // Older saves did not keep the game time: it starts again.
            if (gameReader.HasValue("game_time"))
            {
                state.GameTime = gameReader.Value("game_time").ReadUInt();
                state.GameTimeTicksOfSecond = (ushort)gameReader.Value("game_time_ticks").ReadUInt();
                state.ConstTick = gameReader.Value("const_tick").ReadUInt();
            }

            if (winningPlayer >= 0 && gameReader.HasValue("pending_victory_seconds"))
            {
                PendingVictorySeconds = Math.Min(GameTime, gameReader.Value("pending_victory_seconds").ReadUInt());
                gameEndPending = true;
            }

            // Older saves did not keep these: the counters start again.
            if (gameReader.HasValue("knight_morale_counter"))
            {
                state.KnightMoraleCounter = gameReader.Value("knight_morale_counter").ReadInt();
            }
            if (gameReader.HasValue("inventory_schedule_counter"))
            {
                state.InventoryScheduleCounter = gameReader.Value("inventory_schedule_counter").ReadInt();
            }

            for (int i = 0; i < 4; ++i)
            {
                state.PlayerHistoryIndex[i] = gameReader.Value("player_history_index")[i].ReadInt();
            }

            for (int i = 0; i < 3; ++i)
            {
                state.PlayerHistoryCounter[i] = gameReader.Value("player_history_counter")[i].ReadInt();
            }

            state.ResourceHistoryIndex = gameReader.Value("resource_history_index").ReadInt();
            state.MapGoldMoraleFactor = gameReader.Value("map.gold_morale_factor").ReadUInt();

            state.GoldTotal = gameReader.Value("gold_deposit").ReadUInt();

            var updateState = new Map.UpdateState();

            updateState.RemoveSignsCounter = gameReader.Value("update_state.remove_signs_counter").ReadInt();
            updateState.LastTick = (ushort)gameReader.Value("update_state.last_tick").ReadUInt();
            updateState.Counter = gameReader.Value("update_state.counter").ReadInt();
            uint x = gameReader.Value("update_state.initial_pos")[0].ReadUInt();
            uint y = gameReader.Value("update_state.initial_pos")[1].ReadUInt();
            updateState.InitialPosition = Map.Position(x, y);

            Map.SetUpdateState(updateState);

            Map.ReadFishHabitat(gameReader);
            ReadBridges(gameReader);
            foreach (var subreader in reader.GetSections("player"))
            {
                var player = Players.GetOrInsert((uint)subreader.Number);
                player.ReadFrom(subreader);
            }

            foreach (var subreader in reader.GetSections("flag"))
            {
                var flag = Flags.GetOrInsert((uint)subreader.Number);
                flag.ReadFrom(subreader);
            }

            foreach (var subreader in reader.GetSections("building"))
            {
                var building = Buildings.GetOrInsert((uint)subreader.Number);
                building.ReadFrom(subreader);
            }

            foreach (var subreader in reader.GetSections("inventory"))
            {
                var inventory = Inventories.GetOrInsert((uint)subreader.Number);
                inventory.ReadFrom(subreader);
            }

            foreach (var subreader in reader.GetSections("serf"))
            {
                var serf = Serfs.GetOrInsert((uint)subreader.Number);
                serf.ReadFrom(subreader);
            }

            // Restore idle serf flag
            foreach (var serf in Serfs.ToList())
            {
                if (serf.Index == 0)
                    continue;

                if (serf.SerfState == Serf.State.IdleOnPath ||
                    serf.SerfState == Serf.State.WaitIdleOnPath)
                {
                    Map.SetIdleSerf(serf.Position);
                }

                switch (serf.SerfState)
                {
                    case Serf.State.BuildingCastle:
                    case Serf.State.IdleInStock:
                    case Serf.State.DefendingCastle:
                    case Serf.State.DefendingFortress:
                    case Serf.State.DefendingHut:
                    case Serf.State.DefendingTower:
                    case Serf.State.Invalid:
                    case Serf.State.Null:
                    case Serf.State.Aboard:
                    case Serf.State.WaitForResourceOut:
                        break;
                    default:
                        AddSerfForDrawing(serf, serf.Position);
                        break;
                }
            }

            RepairMapSerfOccupancy();
            restoreWorkplacesOnResume = true;

            // Restore building index
            foreach (var building in Buildings.ToList())
            {
                if (building.Index == 0)
                    continue;

                if (Map.GetObject(building.Position) < Map.Object.SmallBuilding ||
                    Map.GetObject(building.Position) > Map.Object.Castle)
                {
                    throw new WimpeltalException(ErrorSystemType.Game, "Map data does not match building " + building.Index + " position.");
                }

                Map.SetObjectIndex(building.Position, building.Index);

                OnObjectPlaced(building.Position);
            }

            // Restore flag index
            foreach (var flag in Flags.ToList())
            {
                if (flag.Index == 0)
                    continue;

                if (Map.GetObject(flag.Position) != Map.Object.Flag)
                {
                    throw new WimpeltalException(ErrorSystemType.Game, "Map data does not match flag " + flag.Index + " position.");
                }

                Map.SetObjectIndex(flag.Position, flag.Index);

                OnObjectPlaced(flag.Position);
            }

            state.GameSpeed = 0;
            gameSpeedSave = GameState.DEFAULT_GAME_SPEED;

            if (renderView != null)
                Map.AttachToRenderLayer(renderView.GetLayer(Layer.Landscape), renderView.GetLayer(Layer.Waves), renderView.DataSource);

            InitKnights();
            RemoveRetiredGoods();
            InitLandOwnershipPreservingThreatLevels();
            PostLoadRoads();

            foreach (var serf in Serfs.OrderBy(serf => serf.Index))
            {
                serf.RestoreCarrierResidence();
                if (serf.WaitingForFerry)
                    GetFlagAtPosition(serf.Position)?.EnqueuePassenger(serf);
            }

            if (gameReader.HasValue("sea"))
            {
                RestoreSea(Convert.FromBase64String(gameReader.Value("sea").ReadString()));
                // A colony holds its land from the founding on, and only the sea part knows that it has been founded.
                if (SeaPlaces.Exists(p => p.Founded)) InitLandOwnershipPreservingThreatLevels();
            }
            if (gameReader.HasValue("siege")) RestoreSiege(Convert.FromBase64String(gameReader.Value("siege").ReadString()));
            ReconcileRoadAssignments();
            RepairOrphanedWorkerRequests();
            UpdateDefeats();

            Map.AddChangeHandler(this);

            // make map objects visible
            foreach (var tile in Map.Geometry)
            {
                if (Map.GetObject(tile) != Map.Object.None && !Map.HasFlag(tile) && !Map.HasBuilding(tile))
                    OnObjectPlaced(tile);
            }

            ReadAIFrom(reader);
        }

        internal void ReadAIFrom(SaveReaderText reader)
        {
            bool firstAI = true;

            foreach (var subreader in reader.GetSections("player_ai"))
            {
                var player = Players.GetOrInsert((uint)subreader.Number);

                player.AI = AI.Read(subreader, this, firstAI);

                firstAI = false;
            }
            RestoreLegacyAI();
        }

        // Binary saves and the oldest text games predate the AI task stack.
        // Versioned files and partially missing stacks are rejected in SaveFormat.
        void RestoreLegacyAI()
        {
            foreach (var player in Players)
                if (player.IsAI && player.AI == null)
                    player.AI = new AI(player, player.GetPlayerInfo());
        }

        internal void WriteTo(SaveWriterText writer)
        {
            writer.Value("map.size").Write(Map.Size);
            if (Map.Geometry.Square) writer.Value("map.square").Write(true);
            if (Map.Island) writer.Value("map.island").Write(true);
            if (Map.Geometry.Archipelago) writer.Value("map.homes").Write(string.Join(',', HomeSites));
            writer.Value("game_type").Write(gameType);
            if (CustomVictory is { } victory) writer.Value("victory").Write((int)victory);
            if (CustomTribock is { } tribock) writer.Value("tribock").Write(tribock);
            if (CustomShips is { } ships) writer.Value("ships").Write(ships);
            writer.Value("tutorial_level").Write(tutorialLevel);
            writer.Value("mission_level").Write(missionLevel);
            WriteMissionGoals(writer);
            writer.Value("winning_player").Write(winningPlayer);
            if (gameEndPending && PendingVictorySeconds is uint seconds)
                writer.Value("pending_victory_seconds").Write(seconds);
            writer.Value("winner_by_castles").Write(true);
            writer.Value("tick").Write(Tick);
            writer.Value("game_stats_counter").Write(state.GameStatsCounter);
            writer.Value("history_counter").Write(state.HistoryCounter);
            writer.Value("random").Write(state.Random.ToString());
            writer.Value("knight_morale_counter").Write(state.KnightMoraleCounter);
            writer.Value("inventory_schedule_counter").Write(state.InventoryScheduleCounter);

            writer.Value("next_index").Write(0); // next_index (we keep this to be compatible to freeserf save games)
            writer.Value("flag_search_counter").Write(state.FlagSearchCounter);
            writer.Value("game_time").Write(state.GameTime);
            writer.Value("game_time_ticks").Write(state.GameTimeTicksOfSecond);
            if (Online == null) LocalTribockAdvice.Write(writer);
            writer.Value("const_tick").Write(state.ConstTick);
            if (!string.IsNullOrEmpty(SavedChronicle)) writer.Value("chronicle").Write(SavedChronicle);

            for (int i = 0; i < 4; ++i)
            {
                writer.Value("player_history_index").Write(state.PlayerHistoryIndex[i]);
            }

            for (int i = 0; i < 3; ++i)
            {
                writer.Value("player_history_counter").Write(state.PlayerHistoryCounter[i]);
            }

            writer.Value("resource_history_index").Write(state.ResourceHistoryIndex);

            writer.Value("max_next_index").Write(0); // max_next_index (we keep this to be compatible to freeserf save games)
            writer.Value("map.gold_morale_factor").Write(MapGoldMoraleFactor);

            writer.Value("gold_deposit").Write(GoldTotal);

            var updateState = Map.GetUpdateState();

            Map.WriteFishHabitat(writer);
            foreach (var (plot, phase) in Map.WateredFields)
            {
                writer.Value("watered").Write(plot);
                writer.Value("watered").Write(phase);
            }
            WriteBridges(writer);
            if (HasSeafaring) writer.Value("sea").Write(Convert.ToBase64String(SeaData()));
            if (RulesV58 && HasSiegeHistory) writer.Value("siege").Write(Convert.ToBase64String(SiegeData()));
            writer.Value("update_state.remove_signs_counter").Write(updateState.RemoveSignsCounter);
            writer.Value("update_state.last_tick").Write(updateState.LastTick);
            writer.Value("update_state.counter").Write(updateState.Counter);
            writer.Value("update_state.initial_pos").Write(Map.PositionColumn(updateState.InitialPosition));
            writer.Value("update_state.initial_pos").Write(Map.PositionRow(updateState.InitialPosition));

            foreach (var player in Players.ToList())
            {
                var playerWriter = writer.AddSection("player", player.Index);

                player.WriteTo(playerWriter);
            }

            foreach (var flag in Flags.ToList())
            {
                if (flag.Index == 0)
                    continue;

                var flagWriter = writer.AddSection("flag", flag.Index);
                flag.WriteTo(flagWriter);
            }

            foreach (var building in Buildings.ToList())
            {
                if (building.Index == 0)
                    continue;

                var buildingWriter = writer.AddSection("building", building.Index);
                building.WriteTo(buildingWriter);
            }

            foreach (var inventory in Inventories.ToList())
            {
                var inventoryWriter = writer.AddSection("inventory", inventory.Index);
                inventory.WriteTo(inventoryWriter);
            }

            foreach (var serf in Serfs.ToList())
            {
                if (serf.Index == 0)
                    continue;

                var serfWriter = writer.AddSection("serf", serf.Index);
                serf.WriteTo(serfWriter);
            }

            Map.WriteTo(writer);

            // multiplayer data (only for multiplayer games on the server)
            MultiplayerSaveInfoProvider?.Invoke()?.WriteTo(writer);

            // store AI
            bool firstAI = true;

            foreach (var player in Players.ToList())
            {
                if (player.IsAI)
                {
                    var aiWriter = writer.AddSection("player_ai", player.Index);

                    player.AI.WriteTo(aiWriter, firstAI);

                    firstAI = false;
                }
            }
        }

        // Load serf state from save game.
        bool LoadSerfs(SaveReaderBinary reader, int maxSerfIndex)
        {
            // Load serf bitmap.
            int bitmapSize = 4 * ((maxSerfIndex + 31) / 32);
            var bitmap = reader.Read((uint)bitmapSize);

            if (bitmap == null)
                return false;

            // Load serf data.
            for (int i = 0; i < maxSerfIndex; ++i)
            {
                var serfReader = reader.Extract(16);

                if (Misc.BitTest(bitmap[(i) >> 3], 7 - ((i) & 7)))
                {
                    var serf = Serfs.GetOrInsert((uint)i);
                    serf.ReadFrom(serfReader);

                    switch (serf.SerfState)
                    {
                        case Serf.State.BuildingCastle:
                        case Serf.State.IdleInStock:
                        case Serf.State.DefendingCastle:
                        case Serf.State.DefendingFortress:
                        case Serf.State.DefendingHut:
                        case Serf.State.DefendingTower:
                        case Serf.State.Invalid:
                        case Serf.State.Null:
                        case Serf.State.Aboard:
                        case Serf.State.WaitForResourceOut:
                            break;
                        default:
                            AddSerfForDrawing(serf, serf.Position);
                            break;
                    }
                }
            }

            return true;
        }

        // Load flags state from save game.
        bool LoadFlags(SaveReaderBinary reader, int maxFlagIndex)
        {
            // Load flag bitmap.
            int bitmapSize = 4 * ((maxFlagIndex + 31) / 32);
            var bitmap = reader.Read((uint)bitmapSize);

            if (bitmap == null)
                return false;

            // Binary flag records only store their connections. The map supplies the position
            // needed to trace each road from its actual endpoint.
            var positions = new Dictionary<uint, MapPos>();
            foreach (var position in Map.Geometry)
                if (Map.HasFlag(position))
                    positions[Map.GetObjectIndex(position)] = position;

            // Load flag data.
            for (int i = 0; i < maxFlagIndex; ++i)
            {
                var flagReader = reader.Extract(70);

                if (Misc.BitTest(bitmap[(i) >> 3], 7 - ((i) & 7)))
                {
                    var flag = Flags.GetOrInsert((uint)i);
                    bool onMap = positions.TryGetValue((uint)i, out var position);
                    if (onMap)
                        flag.Position = position;
                    flag.ReadFrom(flagReader);
                    if (onMap)
                        OnObjectPlaced(position);
                }
            }

            return true;
        }

        // Load buildings state from save game.
        bool LoadBuildings(SaveReaderBinary reader, int maxBuildingIndex)
        {
            // Load building bitmap.
            int bitmapSize = 4 * ((maxBuildingIndex + 31) / 32);
            var bitmap = reader.Read((uint)bitmapSize);

            if (bitmap == null)
                return false;

            // Load building data.
            for (int i = 0; i < maxBuildingIndex; ++i)
            {
                var buildingReader = reader.Extract(18);

                if (Misc.BitTest(bitmap[(i) >> 3], 7 - ((i) & 7)))
                {
                    var building = Buildings.GetOrInsert((uint)i);
                    building.ReadFrom(buildingReader);

                    OnObjectPlaced(building.Position);
                }
            }

            return true;
        }

        // Load inventories state from save game.
        bool LoadInventories(SaveReaderBinary reader, int maxInventoryIndex)
        {
            // Load inventory bitmap.
            int bitmapSize = 4 * ((maxInventoryIndex + 31) / 32);
            var bitmap = reader.Read((uint)bitmapSize);

            if (bitmap == null)
                return false;

            // Load inventory data.
            for (int i = 0; i < maxInventoryIndex; ++i)
            {
                var inventoryReader = reader.Extract(120);

                if (Misc.BitTest(bitmap[(i) >> 3], 7 - ((i) & 7)))
                {
                    var inventory = Inventories.GetOrInsert((uint)i);
                    inventory.ReadFrom(inventoryReader);
                }
            }

            return true;
        }

        internal override void OnHeightChanged(MapPos position)
        {
            if (renderView == null)
                return;

            // Update road segments
            for (int i = 0; i < 7; ++i)
            {
                var checkPosition = Map.PositionAddSpirally(position, (uint)i);
                var cycle = new DirectionCycleCW(Direction.Right, 3u);

                foreach (var direction in cycle)
                {
                    if (Map.HasPath(checkPosition, direction))
                    {
                        long index = Render.RenderRoadSegment.CreateIndex(checkPosition, direction);

                        if (renderRoadSegments.TryGetValue(index, out var renderRoadSegment) && renderRoadSegment != null)
                        {
                            renderRoadSegment.UpdateAppearance();

                            if (Map.RenderMap != null)
                                renderRoadSegment.Update(Map.RenderMap);
                        }
                    }

                    // The render positions depend on the height.
                    if (Map.RenderMap != null &&
                        renderBorderSegments.TryGetValue(Render.RenderBorderSegment.CreateIndex(checkPosition, direction), out var renderBorderSegment) &&
                        renderBorderSegment != null)
                    {
                        renderBorderSegment.UpdateAppearance();
                        renderBorderSegment.Update(Map.RenderMap);
                    }
                }

                if (Map.RenderMap != null && renderObjects.TryGetValue(checkPosition, out var renderObject) && renderObject != null)
                    renderObject.Update(Tick, Map.RenderMap, checkPosition, true);
            }
        }

        internal override void OnObjectChanged(uint position, Map.Object oldObjectType, uint oldObjectIndex)
        {
            // In multiplayer update territory if a military building was placed, removed or captured
            var newBuilding = GetBuildingAtPosition(position);
            var oldBuilding = GetBuilding(oldObjectType switch
            {
                Map.Object.SmallBuilding => oldObjectIndex,
                Map.Object.LargeBuilding => oldObjectIndex,
                Map.Object.Castle => oldObjectIndex,
                _ => GameObject.INVALID_INDEX
            });

            if (newBuilding == null && oldBuilding != null && oldBuilding.IsMilitary())
            {
                UpdateLandOwnershipPreservingThreatLevels(position);
            }
            else if (newBuilding != null && newBuilding.IsMilitary())
            {
                if (oldBuilding == newBuilding)
                {
                    if (oldBuilding.Player != newBuilding.Player)
                        UpdateLandOwnershipPreservingThreatLevels(position);
                }
                else
                {
                    UpdateLandOwnershipPreservingThreatLevels(position);
                }
            }
        }

        // This is only used after a multiplayer sync. The threat levels were synced
        // and the game updates them only when the land near them changes.
        void UpdateLandOwnershipPreservingThreatLevels(MapPos position)
        {
            var threatLevels = Buildings.ToDictionary(building => building.Index, building => building.ThreatLevel);

            UpdateLandOwnership(position);

            foreach (var building in Buildings.ToList())
            {
                if (threatLevels.TryGetValue(building.Index, out var level))
                    building.ThreatLevel = level;
            }
        }

        internal override void OnObjectChanged(MapPos position)
        {
            // memorize mineral for AI
            if (Map.GetObject(position) >= Map.Object.SignLargeGold && Map.GetObject(position) < Map.Object.SignEmpty)
            {
                int index = Map.GetObject(position) - Map.Object.SignLargeGold;

                AIMineralMemory.Memorize(position, (Map.Minerals)(1 + index / 2), index % 2 == 0);
            }
        }

        internal override void OnObjectExchanged(MapPos position, Map.Object oldObject, Map.Object newObject)
        {
            if (oldObject != Map.Object.None && newObject < Map.Object.Tree0)
            {
                // we don't draw buildings etc with renderObjects
                if (renderObjects.TryRemove(position, out var renderObject) && renderObject != null)
                    renderObject.Delete();
            }
            else if (renderObjects.TryGetValue(position, out var changed))
            {
                changed.ChangeObjectType(newObject);
                // Harvesters can change a tree, rock or field after this frame's
                // map pass. Resize and select its new atlas region together.
                changed.Update(Tick, Map.RenderMap, position, true);
            }
        }

        internal override void OnObjectPlaced(MapPos position)
        {
            if (renderView == null)
                return;

            var obj = Map.GetObject(position);

            // rendering
            if (obj == Map.Object.Flag)
            {
                var flag = GetFlagAtPosition(position);

                if (!renderFlags.ContainsKey(flag))
                {
                    var renderFlag = new Render.RenderFlag(flag, renderView.GetLayer(Layer.Objects), renderView.SpriteFactory, renderView.DataSource);

                    renderFlag.Visible = true;

                    renderFlags.TryAdd(flag, renderFlag);
                }
            }
            else if (obj == Map.Object.SmallBuilding ||
                     obj == Map.Object.LargeBuilding ||
                     obj == Map.Object.Castle)
            {
                var building = GetBuildingAtPosition(position);

                if (building?.BuildingType is Building.Type.ToolMaker or Building.Type.Boatbuilder) return;
                if (!renderBuildings.ContainsKey(building))
                {
                    var renderBuilding = new Render.RenderBuilding(building, renderView.GetLayer(Layer.Buildings),
                        renderView.GetLayer(Layer.Objects), renderView.SpriteFactory, renderView.DataSource, audioInterface.AudioFactory.GetAudio());

                    renderBuilding.Visible = true;

                    if (!renderBuildings.TryAdd(building, renderBuilding))
                        throw new WimpeltalException(ErrorSystemType.Application, "Unable to add render building.");

                    if (!building.IsDone || building.IsBurning)
                        renderBuildingsInProgress.Add(renderBuilding);
                }
            }
            else if (renderObjectArea.Contains(position)) // map object (only visible ones are drawn)
            {
                AddRenderMapObject(position);
            }
        }

        internal void AddSerfForDrawing(Serf serf, MapPos position)
        {
            if (renderView == null || renderSerfs.ContainsKey(serf))
                return;

            var renderSerf = new Render.RenderSerf(serf, renderView.GetLayer(Layer.Serfs), renderView.SpriteFactory,
                renderView.DataSource, audioInterface.AudioFactory.GetAudio());

            renderSerf.Visible = true;

            if (!renderSerfs.TryAdd(serf, renderSerf))
                throw new WimpeltalException(ErrorSystemType.Application, "Unable to add render serf.");
        }

        // Adds the render objects of all serfs which are visible on the map
        // (e.g. after a full game state sync which cleared all visuals).
        internal void AddAllSerfsForDrawing()
        {
            foreach (var serf in Serfs.ToList())
            {
                if (serf.Index == 0)
                    continue;

                switch (serf.SerfState)
                {
                    case Serf.State.BuildingCastle:
                    case Serf.State.IdleInStock:
                    case Serf.State.DefendingCastle:
                    case Serf.State.DefendingFortress:
                    case Serf.State.DefendingHut:
                    case Serf.State.DefendingTower:
                    case Serf.State.Invalid:
                    case Serf.State.Null:
                    case Serf.State.Aboard:
                    case Serf.State.WaitForResourceOut:
                        break;
                    default:
                        AddSerfForDrawing(serf, serf.Position);
                        break;
                }
            }
        }

        internal void RemoveSerfFromDrawing(Serf serf)
        {
            if (renderSerfs.TryRemove(serf, out var renderSerf) && renderSerf != null)
                renderSerf.Delete();
        }

        internal override void OnRoadSegmentPlaced(MapPos position, Direction direction)
        {
            AddRoadSegment(position, direction);
        }

        internal override void OnRoadSegmentDeleted(MapPos position, Direction direction)
        {
            RemoveRoadSegment(position, direction);
        }

        void AddRoadSegment(MapPos position, Direction direction)
        {
            if (renderView == null || direction < Direction.Right || direction > Direction.Down)
                return;

            long index = Render.RenderRoadSegment.CreateIndex(position, direction);

            var renderRoadSegment = new Render.RenderRoadSegment(Map, position, direction, renderView.GetLayer(Layer.Paths),
                renderView.SpriteFactory, renderView.DataSource);

            renderRoadSegment.Visible = true;

            if (!renderRoadSegments.TryAdd(index, renderRoadSegment))
                Log.Error.Write(ErrorSystemType.Game, $"Failed to add road segment at position {position} direction {direction}.");
            else if (Map.RenderMap != null)
                renderRoadSegment.Update(Map.RenderMap);
        }

        void RemoveRoadSegment(MapPos position, Direction direction)
        {
            if (direction < Direction.Right)
                return;

            if (direction > Direction.Down)
            {
                RemoveRoadSegment(Map.Move(position, direction), direction.Reverse());
                return;
            }

            long index = Render.RenderRoadSegment.CreateIndex(position, direction);

            // Note: A path is deleted from both of its ends (e.g. between a building and its flag),
            // so the render segment may be removed already.
            if (renderRoadSegments.TryRemove(index, out var renderRoadSegment) && renderRoadSegment != null)
                renderRoadSegment.Delete();
            else
                Log.Debug.Write(ErrorSystemType.Game, $"Road segment at position {position} direction {direction} was removed already.");
        }

        internal Road GetRoadFromPathAtPosition(MapPos position)
        {
            var cycle = DirectionCycleCW.CreateDefault();
            Flag flag = null;
            var endDirection = Direction.None;

            foreach (var direction in cycle)
            {
                if (Map.HasPath(position, direction))
                {
                    flag = TracePathAndGetFlagAtEnd(position, direction, out endDirection);
                    break;
                }
            }

            if (flag == null)
                return null;

            return flag.GetRoad(endDirection);
        }

        internal Flag TracePathAndGetFlagAtEnd(MapPos position, Direction direction, out Direction endFlagReverseDirection)
        {
            for (uint steps = 0; steps < Map.Geometry.TileCount; ++steps)
            {
                position = Map.Move(position, direction);
                var reverse = direction.Reverse();
                if (Map.HasFlag(position))
                {
                    endFlagReverseDirection = reverse;
                    return GetFlagAtPosition(position);
                }

                var paths = Map.PathsThrough(position, reverse);
                direction = Direction.None;
                foreach (var candidate in new DirectionCycleCW(reverse.Turn(1), 5u))
                {
                    if (!Misc.BitTest(paths, (int)candidate))
                        continue;
                    direction = candidate;
                    break;
                }

                if (direction == Direction.None)
                    break;
            }

            endFlagReverseDirection = Direction.None;
            return null;
        }
    }
}
