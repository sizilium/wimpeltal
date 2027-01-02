/*
 * Flag.cs - Flag related functions.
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

    public class SerfPathInfo
    {
        public int PathLength;
        public int SerfCount;
        public int FlagIndex;
        public Direction FlagDirection;
        public int[] Serfs; // int[16]
    }

    internal partial class Flag : GameObject
    {
        internal class ResourceSlot : State, IComparable
        {
            Resource.Type type = Resource.Type.None;
            Direction direction = Direction.Right;
            word destinationObjectIndex = 0;
            byte pickupWait;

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
            public Direction Direction
            {
                get => direction;
                set
                {
                    if (direction != value)
                    {
                        direction = value;
                        MarkPropertyAsDirty(nameof(Direction));
                    }
                }
            }

            [Data]
            public word DestinationObjectIndex
            {
                get => destinationObjectIndex;
                set
                {
                    if (destinationObjectIndex != value)
                    {
                        destinationObjectIndex = value;
                        MarkPropertyAsDirty(nameof(DestinationObjectIndex));
                    }
                }
            }

            [Data]
            public byte PickupWait
            {
                get => pickupWait;
                set
                {
                    if (pickupWait == value)
                        return;
                    pickupWait = value;
                    MarkPropertyAsDirty(nameof(PickupWait));
                }
            }

            public override int CompareTo(object other)
            {
                if (other is ResourceSlot)
                {
                    var otherSlot = other as ResourceSlot;

                    if (Type == otherSlot.Type)
                    {
                        if (Direction == otherSlot.Direction)
                            return DestinationObjectIndex.CompareTo(otherSlot.DestinationObjectIndex);
                        else
                            return Direction.CompareTo(otherSlot.Direction);
                    }

                    return Type.CompareTo(otherSlot.Type);
                }

                return 1;
            }
        }

        internal struct OtherEndpoint
        {
            public Building Building { get { return Object as Building; } set { Object = value; } }
            public Flag Flag { get { return Object as Flag; } set { Object = value; } }
            public object Object { get; set; }
            public Road Road { get; set; }
        }

        internal struct OtherEndpointPath
        {
            public byte ScheduledResourceSlotIndex;
            public Direction LeadingBackDirection;
            public bool ResourcePickupScheduled;
        }

        internal struct FlagPath
        {
            public byte FreeTransporters;
            public byte LengthCategory;
            public bool SerfRequested;
        }

        static readonly int[] MaxTransporters = new[] { 1, 2, 3, 4, 6, 8, 11, 15 };

        [Data]
        private readonly FlagState state = new FlagState();
        public object Tag { get; set; } = null; // General purpose tagged object (used in Game.UpdateInventories)

        internal OtherEndpoint[] OtherEndPoints { get; } = new OtherEndpoint[6];

        public Flag(Game game, uint index)
            : base(game, index)
        {
            state.Position = 0u;
            state.SearchNumber = 0;
            state.SearchDirection = Direction.Right;
            state.PathConnections = 0;
            state.EndPointFlags = EndPointFlags.None;
            state.TransporterFlags = TransporterFlags.None;
            state.FlagBuildingFlags = FlagBuildingFlags.None;

            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                OtherEndPoints[(int)direction].Object = null;
                OtherEndPoints[(int)direction].Road = null;
            }

            TrackProperty(nameof(state), state);
        }

        internal MapPos Position
        {
            get => state.Position;
            set => state.Position = value;
        }
        internal uint SearchNumber
        {
            get => state.SearchNumber;
            set => state.SearchNumber = (word)value;
        }
        internal Direction SearchDirection
        {
            get => state.SearchDirection;
            set => state.SearchDirection = value;
        }
        public int ResourceCount => state.Slots.Count(s => s.Type != Resource.Type.None);

        public uint GetCostToNearestInventory(bool inventorySupportsResIn, bool inventorySupportsResOut, bool landOnly = false) =>
            new InventoryRoutes(Game, Game.GetPlayer(Player), inventorySupportsResIn, inventorySupportsResOut, landOnly).Cost(this);

        // Never carry a planning pass across a road edit or an inventory-mode change.
        internal sealed class InventoryRoutes(Game game, Player owner, bool requireIn, bool requireOut, bool landOnly)
        {
            List<Pathfinder.RoadSearch> searches;

            internal uint Cost(Flag target)
            {
                if (target == null || target.Player != owner.Index) return uint.MaxValue;
                if (searches == null)
                {
                    searches = new();
                    foreach (var inventory in game.GetPlayerInventories(owner))
                    {
                        if (requireIn && inventory.ResourceMode != Inventory.Mode.In ||
                            requireOut && inventory.ResourceMode == Inventory.Mode.Out)
                            continue;
                        var flag = game.GetFlag(inventory.Flag);
                        if (flag != null && (!landOnly || flag.AcceptsSerfs()))
                            searches.Add(new Pathfinder.RoadSearch(game.Map, flag, landOnly));
                    }
                }
                uint bestCost = uint.MaxValue;
                foreach (var search in searches)
                    bestCost = Math.Min(bestCost, search.Cost(target));
                return bestCost;
            }
        }

        public bool HasDirectConnectionTo(Flag flag)
        {
            for (int i = 0; i < 6; ++i)
            {
                if (OtherEndPoints[i].Flag == flag)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Bitmap of all directions with outgoing paths.
        /// </summary>
        public PathConnectionFlags Paths()
        {
            return state.PathConnectionFlags;
        }

        public void AddPath(Direction direction, bool water)
        {
            state.PathConnectionFlags |= direction.ToPathConnectionFlag();

            if (water)
            {
                state.EndPointFlags &= ~direction.ToEndPointFlag();
            }
            else
            {
                state.EndPointFlags |= direction.ToEndPointFlag();
            }

            state.TransporterFlags &= ~direction.ToTransporterFlag();
        }

        public void DeletePath(Direction direction)
        {
            if (Game.HasStoneRuns) Game.ForgetStoneRoad(this, direction);
            state.PathConnectionFlags &= ~direction.ToPathConnectionFlag();
            state.EndPointFlags &= ~direction.ToEndPointFlag();
            state.TransporterFlags &= ~direction.ToTransporterFlag();

            if (SerfRequested(direction))
            {
                CancelSerfRequest(direction);

                var destination = Game.Map.GetObjectIndex(state.Position);

                foreach (Serf serf in Game.GetSerfsRelatedTo(destination, direction))
                {
                    serf.PathDeleted(destination, direction);
                }
            }

            state.OtherEndpointPaths[(int)direction] &= 0x78;
            OtherEndPoints[(int)direction].Flag = null;
            OtherEndPoints[(int)direction].Road = null;

            // Mark resource path for recalculation if they would
            // have followed the removed path.
            InvalidateResourcePath(direction);
        }

        // Whether a path exists in a given direction.
        public bool HasPath(Direction direction)
        {
            // Enum.HasFlag boxes both values in the WebAssembly runtimes. The
            // simulation asks these questions for every road on every step.
            var path = direction.ToPathConnectionFlag();
            return (state.PathConnectionFlags & path) == path;
        }

        // Each skipped pickup raises priority, including when a new item takes a freed slot.
        // After live ammunition, preferred building sites come first and every
        // merchant's order ranks somewhat higher than the player's own order of goods.
        const int PreferredSite = 1 << 20;
        int PickupPriority(ResourceSlot slot, Player player) => Game.RulesV39 ?
            player.GetFlagPriority(slot.Type) + 4 * slot.PickupWait +
            (Game.IsAmmunition(Player, slot.Type, slot.DestinationObjectIndex) ? 2 * PreferredSite :
                Game.IsPriorityShipment(Player, slot.Type, slot.DestinationObjectIndex) ? PreferredSite :
                Game.IsBridgeShipment(Player, slot.Type, slot.DestinationObjectIndex) ? PreferredSite / 2 :
                Game.TradeBonus(Player, slot.Type, slot.DestinationObjectIndex)) +
            Game.SupplyBonus(Player, slot.Type, slot.DestinationObjectIndex) :
            // One-off trade takes precedence even over a fully aged construction shipment.
            Game.IsExpressTrade(Player, slot.Type, slot.DestinationObjectIndex) ? int.MaxValue :
            player.GetFlagPriority(slot.Type) + 4 * slot.PickupWait +
            (Game.IsPriorityShipment(Player, slot.Type, slot.DestinationObjectIndex) ? 32 : 0) +
            Game.SupplyBonus(Player, slot.Type, slot.DestinationObjectIndex);

        internal void RefreshConstructionPickup(uint destination)
        {
            foreach (var slot in state.Slots)
            {
                var direction = slot.Direction;
                if (!(slot.Type is Resource.Type.Plank or Resource.Type.Stone || slot.Type == Resource.Type.Steel && Game.RulesV61) ||
                    slot.DestinationObjectIndex != destination || (uint)direction >= 6 ||
                    !IsScheduled(direction) || state.Slots[(int)ScheduledSlot(direction)].Direction != direction)
                    continue;
                PrioritizePickup(direction, Game.GetPlayer(Player));
            }
        }

        public void PrioritizePickup(Direction direction, Player player, bool pickedUp = false)
        {
            if (!pickedUp && PickupInProgress(direction) &&
                state.Slots[(int)ScheduledSlot(direction)].Direction == direction)
                return;
            int resourceNext = -1;
            int resourcePriority = -1;

            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                if (state.Slots[i].Type != Resource.Type.None &&
                    state.Slots[i].Direction == direction)
                {
                    var slot = state.Slots[i];
                    if (pickedUp && slot.PickupWait < byte.MaxValue)
                        ++slot.PickupWait;

                    int flagPriority = PickupPriority(slot, player);

                    if (flagPriority > resourcePriority)
                    {
                        resourceNext = i;
                        resourcePriority = flagPriority;
                    }
                }
            }

            if (resourceNext > -1)
                state.ScheduleOtherEndpoint(direction, (byte)resourceNext);
            else
                state.OtherEndpointPaths[(int)direction] &= 0x78;
        }

        // Owner of this flag.
        public uint Player
        {
            get => state.OwnerIndex;
            set => state.OwnerIndex = (byte)value;
        }

        // Bitmap showing whether the outgoing paths are land paths.
        public int LandPaths => (int)state.EndPointFlags & 0x3f;

        // Whether the path in the given direction is a water path.
        public bool IsWaterPath(Direction direction)
        {
            var land = direction.ToEndPointFlag();
            return (state.EndPointFlags & land) != land;
        }

        // Whether a building is connected to this flag. If so, the pointer to
        // the other endpoint is a valid building pointer. (Always at UP LEFT direction).
        public bool HasBuilding => (state.EndPointFlags & EndPointFlags.HasConnectedBuilding) != 0;

        // Whether resources exist that are not yet scheduled.
        public bool HasResources => (state.EndPointFlags & EndPointFlags.HasUnscheduledResources) != 0;

        // Bitmap showing whether the outgoing paths have transporters
        // servicing them.
        public int Transporters => (int)state.TransporterFlags & 0x3f;

        // Whether the path in the given direction has a transporter
        // serving it.
        public bool HasTransporter(Direction direction)
        {
            var served = direction.ToTransporterFlag();
            return (state.TransporterFlags & served) == served;
        }

        // Whether this flag has tried to request a transporter without success.
        public bool SerfRequestFail => (state.TransporterFlags & TransporterFlags.SerfRequestFailed) != 0;

        public void SerfRequestClear()
        {
            state.TransporterFlags &= ~TransporterFlags.SerfRequestFailed;
        }

        // Current number of transporters on path.
        public uint FreeTransporterCount(Direction direction)
        {
            return state.FlagPaths[(int)direction] & 0xfu;
        }

        public void TransporterToServe(Direction direction)
        {
            uint count = FreeTransporterCount(direction);
            if (count != 0)
                SetRoadTransporters(direction, (byte)(count - 1));
        }

        internal void SetRoadTransporters(Direction direction, byte count)
        {
            state.SetFreeTransporters(direction, count);
            if (count == 0)
            {
                state.TransporterFlags &= ~direction.ToTransporterFlag();
                state.OtherEndpointPaths[(int)direction] &= 0x78;
                InvalidateResourcePath(direction);
            }
            else
                state.TransporterFlags |= direction.ToTransporterFlag();
        }

        // Length category of path determining max number of transporters.
        public uint LengthCategory(Direction direction)
        {
            return (uint)(state.FlagPaths[(int)direction] >> 4) & 7u;
        }

        // Whether a transporter serf was successfully requested for this path.
        public bool SerfRequested(Direction direction)
        {
            return (state.FlagPaths[(int)direction] & 0x80) != 0;
        }

        public void CancelSerfRequest(Direction direction)
        {
            state.SetSerfRequested(direction, false);
        }

        internal void SetRoadRequest(Direction direction, bool requested) => state.SetSerfRequested(direction, requested);

        public void CompleteSerfRequest(Direction direction)
        {
            state.SetSerfRequested(direction, false);
            state.IncreaseFreeTransporters(direction);
        }

        // The slot that is scheduled for pickup by the given path.
        public uint ScheduledSlot(Direction direction)
        {
            return state.GetOtherEndpointPath(direction).ScheduledResourceSlotIndex;
        }

        internal bool PickupInProgress(Direction direction)
        {
            if (!HasOutgoingPickup(direction)) return false;
            var carrier = Game.GetSerfAtPosition(Game.Map.Move(Position, direction));
            return carrier != null && carrier.FlagPickupDirection == direction.Reverse() &&
                carrier.WalkingWaitCounter >= 0 && carrier.Counter > Serf.PickupContactCounter && carrier.FlagPickupSlot == ScheduledSlot(direction);
        }

        // The first item on an older road may only have the endpoint's schedule.
        // Never take a slot that has since been reassigned to a different road.
        internal bool HasOutgoingPickup(Direction direction)
        {
            if (!IsScheduled(direction))
                return false;

            var slot = state.Slots[(int)ScheduledSlot(direction)];
            return slot.Type != Resource.Type.None && slot.DestinationObjectIndex != Index &&
                (slot.Direction == direction || slot.Direction == Direction.None);
        }

        // The direction from the other endpoint leading back to this flag.
        public Direction GetOtherEndDirection(Direction direction)
        {
            return state.GetOtherEndpointPath(direction).LeadingBackDirection;
        }

        public Flag GetOtherEndFlag(Direction direction)
        {
            return OtherEndPoints[(int)direction].Flag;
        }

        public Road GetRoad(Direction direction)
        {
            return OtherEndPoints[(int)direction].Road;
        }

        // Whether the given direction has a resource pickup scheduled.
        public bool IsScheduled(Direction direction)
        {
            return (state.OtherEndpointPaths[(int)direction] & 0x80) != 0;
        }

        public bool PickUpResource(uint fromSlot, ref Resource.Type resource, ref uint destination)
        {
            if (fromSlot >= Global.FLAG_MAX_RES_COUNT)
            {
                throw new WimpeltalException(Game, ErrorSystemType.Flag, "Wrong flag slot index.");
            }

            if (state.Slots[fromSlot].Type == Resource.Type.None)
            {
                return false;
            }

            resource = state.Slots[fromSlot].Type;
            destination = state.Slots[fromSlot].DestinationObjectIndex;
            state.Slots[fromSlot].Type = Resource.Type.None;
            state.Slots[fromSlot].DestinationObjectIndex = 0;
            state.Slots[fromSlot].Direction = Direction.None;
            state.Slots[fromSlot].PickupWait = 0;

            FixScheduled();

            return true;
        }

        internal void RemoveRetiredGoods()
        {
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
            {
                if (!Resource.Goods.IsRetired(state.Slots[i].Type)) continue;
                var direction = state.Slots[i].Direction;
                Resource.Type discarded = Resource.Type.None;
                uint destination = 0;
                PickUpResource((uint)i, ref discarded, ref destination);
                if (direction != Direction.None)
                    PrioritizePickup(direction, Game.GetPlayer(Player));
            }
        }

        // The order is available immediately. During a panic the browser
        // first draws this particular load tumbling out of the worker's hands.
        uint[] fallingUntil;
        internal bool IsFalling(int slot) => fallingUntil != null && fallingUntil[slot] > Game.SimulationTicks;

        public bool DropResource(Resource.Type resource, uint destination, bool falling = false)
        {
            if (Resource.Goods.IsRetired(resource)) return false;
            if (resource < Resource.Type.MinValue || resource > Resource.Type.MaxValue && !Resource.Goods.IsBowCargo(resource))
            {
                throw new WimpeltalException(Game, ErrorSystemType.Flag, "Wrong resource type.");
            }

            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                if (state.Slots[i].Type == Resource.Type.None)
                {
                    if (falling && Game.HasDropAnimation) fallingUntil ??= new uint[Global.FLAG_MAX_RES_COUNT];
                    if (fallingUntil != null) fallingUntil[i] = falling ? Game.SimulationTicks + Game.DropDuration : 0;
                    state.Slots[i].Type = resource;
                    state.Slots[i].DestinationObjectIndex = (word)destination;
                    state.Slots[i].Direction = Direction.None;
                    state.Slots[i].PickupWait = 0;
                    state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                    turn &= HouseWaits;

                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Switch the resource of a transporter with the one in the slot, in place
        /// (Amiga transporter_move_to_flag). An empty slot takes the transporter's
        /// resource and leaves it empty-handed.
        /// </summary>
        public void SwitchResource(uint fromSlot, ref Resource.Type resource, ref uint destination)
        {
            if (fromSlot >= Global.FLAG_MAX_RES_COUNT)
            {
                throw new WimpeltalException(Game, ErrorSystemType.Flag, "Wrong flag slot index.");
            }

            state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;

            var tempResource = resource;
            var tempDestination = destination;
            resource = state.Slots[fromSlot].Type;
            destination = state.Slots[fromSlot].DestinationObjectIndex;
            if (fallingUntil != null) fallingUntil[fromSlot] = 0;
            state.Slots[fromSlot].Type = tempResource;
            state.Slots[fromSlot].DestinationObjectIndex = (word)tempDestination;
            state.Slots[fromSlot].Direction = Direction.None;
            state.Slots[fromSlot].PickupWait = 0;
        }

        internal int FreeSlots => state.Slots.Count(slot => slot.Type == Resource.Type.None);

        public bool HasEmptySlot()
        {
            return state.Slots.Any(slot => slot.Type == Resource.Type.None);
        }

        public void RemoveAllResources()
        {
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                var resource = state.Slots[i].Type;

                if (resource != Resource.Type.None)
                {
                    Game.CancelTransportedResource(resource, state.Slots[i].DestinationObjectIndex);
                    Game.LoseResource(resource);
                }
            }
        }

        internal int GetRoadBacklog(Direction direction)
        {
            if (!HasPath(direction) || IsWaterPath(direction))
                return 0;

            var other = GetOtherEndFlag(direction);
            if (other == null)
                return 0;

            var reverse = GetOtherEndDirection(direction);
            return CountQueuedForRoad(direction) + other.CountQueuedForRoad(reverse);
        }

        int CountQueuedForRoad(Direction direction)
        {
            int count = state.Slots.Count(slot => slot.Type != Resource.Type.None && slot.Direction == direction);
            // The first scheduled pickup may still have Direction.None in its resource slot.
            if (IsScheduled(direction))
            {
                var scheduled = state.Slots[(int)ScheduledSlot(direction)];
                if (scheduled.Type != Resource.Type.None && scheduled.Direction == Direction.None)
                    ++count;
            }

            return count;
        }

        public Resource.Type GetResourceAtSlot(int slot)
        {
            return state.Slots[slot].Type;
        }

        // The flag index of the destination of the resource at the slot (0 if unknown).
        internal uint GetResourceDestinationAtSlot(int slot)
        {
            return state.Slots[slot].DestinationObjectIndex;
        }

        // Whether this flag has an inventory building.
        public bool HasInventory()
        {
            return (state.FlagBuildingFlags & FlagBuildingFlags.HasInventory) != 0;
        }

        // Whether this inventory accepts resources.
        public bool AcceptsResources()
        {
            return (state.FlagBuildingFlags & FlagBuildingFlags.InventoryAcceptsResources) != 0;
        }

        // Whether this inventory accepts serfs.
        public bool AcceptsSerfs()
        {
            return (state.FlagBuildingFlags & FlagBuildingFlags.InventoryAcceptsSerfs) != 0;
        }

        public void SetHasInventory()
        {
            state.FlagBuildingFlags |= FlagBuildingFlags.HasInventory;
        }

        public void SetAcceptsResources(bool accepts)
        {
            if (accepts)
                state.FlagBuildingFlags |= FlagBuildingFlags.InventoryAcceptsResources;
            else
                state.FlagBuildingFlags &= ~FlagBuildingFlags.InventoryAcceptsResources;
        }

        public void SetAcceptsSerfs(bool accepts)
        {
            if (accepts)
                state.FlagBuildingFlags |= FlagBuildingFlags.InventoryAcceptsSerfs;
            else
                state.FlagBuildingFlags &= ~FlagBuildingFlags.InventoryAcceptsSerfs;
        }

        public void ClearFlags()
        {
            state.FlagBuildingFlags = FlagBuildingFlags.None;
        }

        /// <summary>
        /// Read legacy savegame.
        /// </summary>
        /// <param name="reader"></param>
        public void ReadFrom(SaveReaderBinary reader)
        {
            state.SearchNumber = reader.ReadWord(); // 0
            state.SearchDirection = (Direction)reader.ReadByte(); // 2
            state.PathConnections = reader.ReadByte(); // 3
            state.EndPointFlags = (EndPointFlags)reader.ReadByte(); // 4
            state.TransporterFlags = (TransporterFlags)reader.ReadByte(); // 5

            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                state.FlagPaths[(int)direction] = reader.ReadByte(); // 6 + direction
            }

            for (int j = 0; j < 8; ++j)
            {
                byte value = reader.ReadByte(); // 12 + j

                state.Slots[j].Type = (Resource.Type)((value & 0x1f) - 1);
                state.Slots[j].Direction = (Direction)(((value >> 5) & 7) - 1);
            }

            for (int j = 0; j < 8; ++j)
            {
                state.Slots[j].DestinationObjectIndex = reader.ReadWord(); // 20 + j*2
            }

            // base + 36
            cycle = DirectionCycleCW.CreateDefault();

            foreach (Direction j in cycle)
            {
                int offset = (int)reader.ReadDWord();

                // Other endpoint could be a building in direction up left. 
                if (j == Direction.UpLeft && HasBuilding)
                {
                    OtherEndPoints[(int)j].Building = Game.CreateBuilding(offset / 18);
                    OtherEndPoints[(int)j].Road = Road.CreateRoadFromMapPath(Game.Map, state.Position, j);
                }
                else
                {
                    if (!HasPath(j) || offset <= 0)
                    {
                        OtherEndPoints[(int)j].Flag = null;
                        OtherEndPoints[(int)j].Road = null;
                    }
                    else
                    {
                        OtherEndPoints[(int)j].Flag = Game.CreateFlag(offset / 70);
                        // Re-use the road from the other flag to this flag if possible
                        var newRoad = Road.CreateRoadFromMapPath(Game.Map, state.Position, j);
                        var otherFlagOutDir = newRoad.Last.Reverse();
                        var otherFlagOutRoad = OtherEndPoints[(int)j].Flag.GetRoad(otherFlagOutDir);
                        OtherEndPoints[(int)j].Road = otherFlagOutRoad != null ? otherFlagOutRoad : newRoad;
                    }
                }
            }

            // base + 60
            cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                state.OtherEndpointPaths[(int)direction] = reader.ReadByte();
            }

            // Bit 0-5: Unused?
            // Bit 6: Flag has an associated inventory building
            // Bit 7: Associated invertory building accepts serfs
            byte buildingFlags = reader.ReadByte(); // 66

            byte priority = reader.ReadByte(); // 67

            if (HasBuilding)
            {
                OtherEndPoints[(int)Direction.UpLeft].Building.SetPriorityInStock(0, priority);
            }

            // Bit 0-6: Unused?
            // Bit 7: Associated invertory building accepts resources
            byte buildingFlags2 = reader.ReadByte(); // 68

            priority = reader.ReadByte(); // 69

            if (HasBuilding)
            {
                OtherEndPoints[(int)Direction.UpLeft].Building.SetPriorityInStock(1, priority);
            }

            state.FlagBuildingFlags = FlagBuildingFlags.None;
            if ((buildingFlags & 0x40) != 0)
                state.FlagBuildingFlags |= FlagBuildingFlags.HasInventory;
            if ((buildingFlags & 0x80) != 0)
                state.FlagBuildingFlags |= FlagBuildingFlags.InventoryAcceptsSerfs;
            if ((buildingFlags2 & 0x80) != 0)
                state.FlagBuildingFlags |= FlagBuildingFlags.InventoryAcceptsResources;
        }

        /// <summary>
        /// Read savegames from freeserf project.
        /// </summary>
        public void ReadFrom(SaveReaderText reader)
        {
            uint x = reader.Value("pos")[0].ReadUInt();
            uint y = reader.Value("pos")[1].ReadUInt();
            state.Position = Game.Map.Position(x, y);
            state.SearchNumber = (word)reader.Value("search_num").ReadInt();
            state.SearchDirection = reader.Value("search_dir").ReadDirection();
            int connections = reader.Value("path_con").ReadInt();
            if ((uint)connections >= Game.MAX_PLAYER_COUNT << 6)
                throw new WimpeltalException("Invalid flag owner in savegame.");
            state.PathConnections = (ushort)connections;
            state.EndPointFlags = (EndPointFlags)reader.Value("endpoints").ReadInt();
            state.TransporterFlags = (TransporterFlags)reader.Value("transporter").ReadInt();

            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                state.FlagPaths[(int)direction] = (byte)reader.Value("length")[(int)direction].ReadUInt();
                int objectIndex = reader.Value("other_endpoint")[(int)direction].ReadInt();

                if (direction == Direction.UpLeft && HasBuilding)
                {
                    OtherEndPoints[(int)direction].Building = Game.CreateBuilding(objectIndex);
                    OtherEndPoints[(int)direction].Road = Road.CreateRoadFromMapPath(Game.Map, state.Position, direction);
                }
                else
                {
                    Flag otherFlag = null;

                    if (objectIndex != 0)
                    {
                        otherFlag = Game.CreateFlag(objectIndex);
                    }

                    OtherEndPoints[(int)direction].Flag = otherFlag;

                    if (otherFlag != null)
                    {
                        // Re-use the road from the other flag to this flag if possible
                        var newRoad = Game.BridgeAt(Position, direction) is { Finished: true } bridge
                            ? bridge.Span(Game.Map, Position)
                            : Road.CreateRoadFromMapPath(Game.Map, state.Position, direction);
                        var otherFlagOutDir = newRoad.Last.Reverse();
                        var otherFlagOutRoad = OtherEndPoints[(int)direction].Flag.GetRoad(otherFlagOutDir);
                        OtherEndPoints[(int)direction].Road = otherFlagOutRoad ?? newRoad;
                    }
                    else
                    {
                        OtherEndPoints[(int)direction].Road = null;
                    }
                }

                state.OtherEndpointPaths[(int)direction] = (byte)reader.Value("other_end_dir")[(int)direction].ReadInt();
            }

            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                state.Slots[i].Type = reader.Value("slot.type")[i].ReadResource();
                state.Slots[i].Direction = reader.Value("slot.dir")[i].ReadDirection();
                state.Slots[i].DestinationObjectIndex = (word)reader.Value("slot.dest")[i].ReadUInt();
                state.Slots[i].PickupWait = reader.HasValue("slot.pickup_wait")
                    ? (byte)reader.Value("slot.pickup_wait")[i].ReadUInt() : (byte)0;
            }
            RestoreTurn(reader.HasValue("turn") ? reader.Value("turn").ReadUInt() : 0);

            uint buildingFlags = reader.Value("bld_flags").ReadUInt();
            uint buildingFlags2 = reader.Value("bld2_flags").ReadUInt();

            state.FlagBuildingFlags = FlagBuildingFlags.None;
            if ((buildingFlags & 0x40) != 0)
                state.FlagBuildingFlags |= FlagBuildingFlags.HasInventory;
            if ((buildingFlags & 0x80) != 0)
                state.FlagBuildingFlags |= FlagBuildingFlags.InventoryAcceptsSerfs;
            if ((buildingFlags2 & 0x80) != 0)
                state.FlagBuildingFlags |= FlagBuildingFlags.InventoryAcceptsResources;
        }

        /// <summary>
        /// Write savegames for freeserf project.
        /// </summary>
        public void WriteTo(SaveWriterText writer)
        {
            writer.Value("pos").Write(Game.Map.PositionColumn(state.Position));
            writer.Value("pos").Write(Game.Map.PositionRow(state.Position));
            writer.Value("search_num").Write(state.SearchNumber);
            writer.Value("search_dir").Write((int)state.SearchDirection);
            writer.Value("path_con").Write((int)state.PathConnections);
            writer.Value("endpoints").Write((int)state.EndPointFlags);
            writer.Value("transporter").Write((int)state.TransporterFlags);

            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                writer.Value("length").Write((uint)state.FlagPaths[(int)direction]);

                if (direction == Direction.UpLeft && HasBuilding)
                {
                    writer.Value("other_endpoint").Write(OtherEndPoints[(int)direction].Building.Index);
                }
                else
                {
                    if (HasPath(direction))
                    {
                        writer.Value("other_endpoint").Write(OtherEndPoints[(int)direction].Flag.Index);
                    }
                    else
                    {
                        writer.Value("other_endpoint").Write(0u);
                    }
                }

                writer.Value("other_end_dir").Write((int)state.OtherEndpointPaths[(int)direction]);
            }

            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                writer.Value("slot.type").Write((int)state.Slots[i].Type);
                writer.Value("slot.dir").Write((int)state.Slots[i].Direction);
                writer.Value("slot.dest").Write((uint)state.Slots[i].DestinationObjectIndex);
                writer.Value("slot.pickup_wait").Write((uint)state.Slots[i].PickupWait);
            }

            byte buildingFlags = 0;
            byte buildingFlags2 = 0;

            if (state.FlagBuildingFlags.HasFlag(FlagBuildingFlags.HasInventory))
                buildingFlags |= 0x40;
            if (state.FlagBuildingFlags.HasFlag(FlagBuildingFlags.InventoryAcceptsSerfs))
                buildingFlags |= 0x80;
            if (state.FlagBuildingFlags.HasFlag(FlagBuildingFlags.InventoryAcceptsResources))
                buildingFlags2 |= 0x80;

            if (turn != 0) writer.Value("turn").Write(Turn);
            writer.Value("bld_flags").Write(buildingFlags);
            writer.Value("bld2_flags").Write(buildingFlags2);
        }

        public override void PostDeserialize(bool onlyData)
        {
            if (onlyData)
            {
                // Other endpoint references are only needed in real game.
                return;
            }

            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                int directionIndex = (int)direction;

                if (direction == Direction.UpLeft && HasBuilding)
                {
                    if (OtherEndPoints[directionIndex].Building == null)
                        OtherEndPoints[directionIndex].Building = Game.GetBuildingAtPosition(Game.Map.MoveUpLeft(Position));
                    if (OtherEndPoints[directionIndex].Road == null)
                        OtherEndPoints[directionIndex].Road = Road.CreateRoadFromMapPath(Game.Map, state.Position, direction);
                }
                else
                {
                    if (HasPath(direction))
                    {
                        // Re-use the road from the other flag to this flag if possible
                        var newRoad = Game.BridgeAt(Position, direction) is { Finished: true } bridge
                            ? bridge.Span(Game.Map, Position)
                            : Road.CreateRoadFromMapPath(Game.Map, state.Position, direction);
                        var otherFlag = Game.GetFlagAtPosition(newRoad.EndPosition);

                        if (otherFlag == null)
                            throw new WimpeltalException(ErrorSystemType.Flag, $"Other end flag does not exist. Flag {Index} at position {Position} and direction {direction}.");

                        var otherFlagOutDir = newRoad.Last.Reverse();
                        var otherFlagOutRoad = otherFlag.GetRoad(otherFlagOutDir);
                        OtherEndPoints[directionIndex].Road = otherFlagOutRoad ?? newRoad;
                        OtherEndPoints[directionIndex].Flag = otherFlag;
                        otherFlag.OtherEndPoints[(int)otherFlagOutDir].Road = OtherEndPoints[directionIndex].Road;
                        otherFlag.OtherEndPoints[(int)otherFlagOutDir].Flag = this;
                    }
                    else
                    {
                        if (OtherEndPoints[directionIndex].Road != null)
                        {
                            if (OtherEndPoints[directionIndex].Flag != null)
                            {
                                var otherFlagRoadDirection = OtherEndPoints[directionIndex].Road.Last.Reverse();

                                if (OtherEndPoints[directionIndex].Flag.OtherEndPoints[(int)otherFlagRoadDirection].Road != null)
                                    OtherEndPoints[directionIndex].Flag.OtherEndPoints[(int)otherFlagRoadDirection].Road = null;
                            }

                            OtherEndPoints[directionIndex].Road.RemoveFromMap(Game.Map);
                            OtherEndPoints[directionIndex].Road = null;
                        }
                        if (OtherEndPoints[directionIndex].Building != null)
                        {
                            // Should have been deleted by the deserialization.
                            OtherEndPoints[directionIndex].Building = null;
                        }
                        if (OtherEndPoints[directionIndex].Flag != null)
                        {
                            OtherEndPoints[directionIndex].Flag = null;
                        }
                    }
                }
            }
        }

        internal void RedirectWarehouseResources(Flag warehouse, Player player)
        {
            int pickupsToRefresh = 0;
            for (int slot = 0; slot < Global.FLAG_MAX_RES_COUNT; ++slot)
            {
                var resource = state.Slots[slot];
                if (resource.Type == Resource.Type.None || resource.DestinationObjectIndex == warehouse.Index)
                    continue;

                uint destination = resource.DestinationObjectIndex;
                // Leave deliveries requested by construction sites and working buildings alone.
                if (destination != 0 && Game.GetFlag(destination)?.HasInventory() != true)
                    continue;

                // Unassigned goods still go through the regular demand search first.
                resource.DestinationObjectIndex = destination == 0 || warehouse == this ? (word)0 : (word)warehouse.Index;
                resource.Direction = Direction.None;
                state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;

                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    if (IsScheduled(direction) && ScheduledSlot(direction) == slot)
                        pickupsToRefresh |= Misc.Bit((int)direction);
                }
            }

            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                if (Misc.BitTest(pickupsToRefresh, (int)direction))
                    PrioritizePickup(direction, player);
            }
        }

        public void ResetTransport(Flag other)
        {
            for (int slot = 0; slot < Global.FLAG_MAX_RES_COUNT; ++slot)
                ResetTransport(other, slot);
        }

        void ResetTransport(Flag other, int slot)
        {
            if (other.state.Slots[slot].Type == Resource.Type.None || other.state.Slots[slot].DestinationObjectIndex != Index)
                return;

            other.state.Slots[slot].DestinationObjectIndex = 0;
            other.state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;

            var direction = other.state.Slots[slot].Direction;
            other.state.Slots[slot].Direction = Direction.None;
            foreach (var pickupDirection in DirectionCycleCW.CreateDefault())
            {
                if (pickupDirection == direction ||
                    (other.IsScheduled(pickupDirection) && other.ScheduledSlot(pickupDirection) == slot))
                    other.PrioritizePickup(pickupDirection, Game.GetPlayer(other.Player));
            }
        }

        public void ResetDestinationOfStolenResources()
        {
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                if (state.Slots[i].Type != Resource.Type.None)
                {
                    var resource = state.Slots[i].Type;
                    if (Game.HasMissionGoals) Game.RecordMissionGoods(resource, Player);
                    Game.CancelTransportedResource(resource, state.Slots[i].DestinationObjectIndex);
                    state.Slots[i].DestinationObjectIndex = 0;
                }
            }
        }

        public void LinkBuilding(Building building)
        {
            OtherEndPoints[(int)Direction.UpLeft].Building = building;
            OtherEndPoints[(int)Direction.UpLeft].Road = Road.CreateBuildingRoad(Game.Map, Game.Map.MoveDownRight(building.Position));
            state.EndPointFlags |= EndPointFlags.HasConnectedBuilding;
        }

        public void UnlinkBuilding()
        {
            OtherEndPoints[(int)Direction.UpLeft].Building = null;
            OtherEndPoints[(int)Direction.UpLeft].Road = null;
            state.EndPointFlags &= ~EndPointFlags.HasConnectedBuilding;
            turn = 0;
            ClearFlags();
        }

        public Building Building => OtherEndPoints[(int)Direction.UpLeft].Building;

        public void InvalidateResourcePath(Direction direction)
        {
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                if (state.Slots[i].Type != Resource.Type.None && state.Slots[i].Direction == direction)
                {
                    state.Slots[i].Direction = Direction.None;
                    state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                }
            }
        }

        class IntPointerHelper
        {
            public int Value = 0;
        }

        class FlagPointerHelper
        {
            public Flag Value = null, Quay;
            public Resource.Type Good;
        }

        static bool FindNearestInventorySearchCB(Flag flag, object data)
        {
            var destination = data as FlagPointerHelper;

            if (flag.Accepts(destination.Good))
            {
                if (flag.Building.BuildingType == Building.Type.Harbour)
                {
                    // A quay is the last choice, and only while there is room.
                    if (destination.Quay == null && flag.Game.TakesSurplus(flag, destination.Good)) destination.Quay = flag;
                    return false;
                }
                destination.Value = flag;
                return true;
            }

            return false;
        }

        static bool FlagSearchInventorySearchCB(Flag flag, object data)
        {
            var destinationIndex = data as IntPointerHelper;

            if (flag.AcceptsSerfs())
            {
                var building = flag.Building;

                destinationIndex.Value = (int)building.FlagIndex;

                return true;
            }

            return false;
        }

        public int FindNearestInventoryForResource(Resource.Type good) => FindNearestInventoryForResource(good, servicedOnly: true);

        int FindNearestInventoryForResource(Resource.Type good, bool servicedOnly)
        {
            var destination = new FlagPointerHelper()
            {
                Good = good,
                Value = null
            };

            FlagSearch.Single(this, FindNearestInventorySearchCB, false, servicedOnly, destination);

            if ((destination.Value ?? destination.Quay) is { } store)
                return (int)store.Index;

            return -1;
        }

        public int FindNearestInventoryForSerf()
        {
            var destinationIndex = new IntPointerHelper()
            {
                Value = -1
            };

            FlagSearch.Single(this, FlagSearchInventorySearchCB, true, false, destinationIndex, ferries: true);

            return destinationIndex.Value;
        }

        public void LinkWithFlag(Flag destinationFlag, bool waterPath,
            Direction inDirection, Direction outDirection, Road road)
        {
            destinationFlag.AddPath(inDirection, waterPath);
            AddPath(outDirection, waterPath);

            destinationFlag.state.SetOtherEndpointDirection(inDirection, outDirection);
            this.state.SetOtherEndpointDirection(outDirection, inDirection);

            uint roadLength = GetRoadLengthValue(road.Length);

            destinationFlag.state.ResetRoadLength(inDirection, (byte)roadLength);
            this.state.ResetRoadLength(outDirection, (byte)roadLength);

            destinationFlag.OtherEndPoints[(int)inDirection].Flag = this;
            OtherEndPoints[(int)outDirection].Flag = destinationFlag;

            destinationFlag.OtherEndPoints[(int)inDirection].Road = road;
            OtherEndPoints[(int)outDirection].Road = road;
        }

        public void Update()
        {
            try
            {
                // Count and store in bitfield which directions
                // have strictly more than 0,1,2,3 slots waiting.
                Span<int> resourcesWaiting = stackalloc int[4];
                resourcesWaiting.Clear();

                // Runs for every flag on every step. Read the plain arrays.
                ResourceSlot[] slots = state.Slots;
                byte[] paths = state.FlagPaths;

                foreach (var waiting in slots)
                {
                    if (waiting.Type != Resource.Type.None && waiting.Direction != Direction.None)
                    {
                        var resourceDirection = waiting.Direction;

                        for (int k = 0; k < 4; ++k)
                        {
                            if (!Misc.BitTest(resourcesWaiting[k], (int)resourceDirection))
                            {
                                resourcesWaiting[k] |= Misc.Bit((int)resourceDirection);
                                break;
                            }
                        }
                    }
                }

                // Count of total resources waiting at flag
                if (HasResources)
                {
                    state.EndPointFlags &= ~EndPointFlags.HasUnscheduledResources;

                    for (int slot = 0; slot < Global.FLAG_MAX_RES_COUNT; ++slot)
                    {
                        if (state.Slots[slot].Type != Resource.Type.None)
                        {
                            // Only schedule the slot if it has not already
                            // been scheduled for fetch.
                            int resourceDirection = (int)state.Slots[slot].Direction;

                            if (resourceDirection < 0)
                            {
                                if (state.Slots[slot].DestinationObjectIndex != 0)
                                {
                                    // Destination is known
                                    ScheduleSlotToKnownDestination(slot, resourcesWaiting);
                                }
                                else
                                {
                                    // Destination is not known
                                    ScheduleSlotToUnknownDest(slot);
                                }
                            }
                        }
                    }
                }

                // Update transporter flags, decide if serf needs to be sent to road
                for (var direction = Direction.Up; direction >= Direction.Right; --direction)
                {
                    if (!HasPath(direction))
                        continue;

                    byte path = paths[(int)direction];
                    uint carriers = path & 0xfu;
                    if (carriers == 0)
                        state.TransporterFlags &= ~direction.ToTransporterFlag();
                    else
                        state.TransporterFlags |= direction.ToTransporterFlag();

                    if ((path & 0x80) != 0 || SerfRequestFail) // carrier already requested, or none left
                        continue;

                    bool water = IsWaterPath(direction);
                    bool boats = water && Game.BoatRules;
                    if (carriers < (boats ? 2u : (uint)MaxTransporters[LengthCategory(direction)]) &&
                        (carriers == 0 || (boats ? NeedsSecondBoat(direction) : Misc.BitTest(resourcesWaiting[2], (int)direction))) &&
                        !CallTransporter(direction, water))
                        state.TransporterFlags |= TransporterFlags.SerfRequestFailed;
                }
            }
            catch (Exception ex)
            {
                throw new WimpeltalException(Game, ErrorSystemType.Flag, ex);
            }
        }

        // Get road length category value for real length.
        // Determines number of serfs servicing the path segment.
        public static uint GetRoadLengthValue(uint roadLength)
        {
            if (roadLength >= 24) return 7;
            else if (roadLength >= 18) return 6;
            else if (roadLength >= 13) return 5;
            else if (roadLength >= 10) return 4;
            else if (roadLength >= 7) return 3;
            else if (roadLength >= 6) return 2;
            else if (roadLength >= 4) return 1;
            return 0;
        }

        public void RestorePathSerfInfo(Direction direction, SerfPathInfo data, bool shareOne = false)
        {
            var maxPathSerfs = new int[] { 1, 2, 3, 4, 6, 8, 11, 15 };
            var otherFlag = Game.GetFlag((uint)data.FlagIndex);
            var otherDirection = data.FlagDirection;

            AddPath(direction, otherFlag.IsWaterPath(otherDirection));

            otherFlag.state.TransporterFlags &= ~otherDirection.ToTransporterFlag();

            uint roadLength = Flag.GetRoadLengthValue((uint)data.PathLength);

            this.state.ResetRoadLength(direction, (byte)roadLength);
            otherFlag.state.SetRoadLength(otherDirection, (byte)roadLength);

            this.state.SetSerfRequested(direction, otherFlag.SerfRequested(otherDirection));

            this.state.SetOtherEndpointDirection(direction, otherDirection);
            otherFlag.state.SetOtherEndpointDirection(otherDirection, direction);

            OtherEndPoints[(int)direction].Flag = otherFlag;
            otherFlag.OtherEndPoints[(int)otherDirection].Flag = this;

            OtherEndPoints[(int)direction].Road = Road.CreateRoadFromMapPath(Game.Map, state.Position, direction);
            otherFlag.OtherEndPoints[(int)otherDirection].Road = OtherEndPoints[(int)direction].Road;

            int maxSerfs = Game.BoatRules && IsWaterPath(direction) ? 2 : maxPathSerfs[roadLength];

            if (SerfRequested(direction))
                --maxSerfs;
            // Rule 70: the other half has nobody. One of them goes there from the next flag.
            if (shareOne) maxSerfs = Math.Min(maxSerfs, data.SerfCount - 1);

            if (data.SerfCount > maxSerfs)
            {
                // Retain carriers already bringing a delivery whenever possible.
                foreach (var serf in data.Serfs.Take(data.SerfCount).Select(id => Game.GetSerf((uint)id))
                    .OrderBy(s => shareOne && s.IsTrainedCarrier)
                    .ThenBy(s => s.SerfState == Serf.State.Transporting && s.TransportedResource != Resource.Type.None)
                    .Take(data.SerfCount - maxSerfs))
                    serf.RestorePathSerfInfo();
            }

            int minSerfs = Math.Min(data.SerfCount, maxSerfs);

            if (minSerfs > 0)
            {
                // There are still transporters on the paths.
                this.state.TransporterFlags |= direction.ToTransporterFlag();
                otherFlag.state.TransporterFlags |= otherDirection.ToTransporterFlag();

                this.state.SetFreeTransporters(direction, (byte)minSerfs);
                otherFlag.state.SetFreeTransporters(otherDirection, (byte)minSerfs);
            }
        }

        public void ClearSearchId()
        {
            state.SearchNumber = 0;
        }

        public bool CanDemolish()
        {
            int connected = 0;
            object otherEndObject = null;
            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                if (HasPath(direction))
                {
                    if (IsWaterPath(direction))
                        return false;

                    ++connected;

                    if (otherEndObject != null)
                    {
                        if (OtherEndPoints[(int)direction].Object == otherEndObject)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        otherEndObject = OtherEndPoints[(int)direction].Object;
                    }
                }
            }

            if (connected == 2)
                return true;

            return false;
        }

        public bool CanMergeNearbyPaths() => FindNearbyEdge(out _, out _);

        // Only replace a single, intact land edge. Two tiles on the same
        // winding road need not actually be connected to each other.
        bool FindNearbyEdge(out Direction first, out Direction second)
        {
            first = second = Direction.None;
            var map = Game.Map;
            if (Game.GetPlayer(Player) is not { } owner || !Game.TakesOrders(owner) ||
                Game.GetFlagAtPosition(Position) != this)
                return false;

            bool FreeApproach(MapPos tile, Direction direction) =>
                !map.HasPath(Position, direction) && !map.HasFlag(tile) && !map.HasBuilding(tile) &&
                map.HasOwner(tile) && map.GetOwner(tile) == Player && !map.RoadSegmentInWater(Position, direction);

            // A walker still uses the reverse direction of the last step.
            // Wait until it clears the edge instead of discarding its load.
            bool InUse(MapPos tile, Direction direction) =>
                Game.GetSerfAtPosition(tile) is { SerfState: Serf.State.Walking or Serf.State.Transporting } serf &&
                (serf.WalkingDirection == (int)direction || serf.WalkingDirection == (int)direction - 6);

            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                var next = direction.Turn(1);
                var a = map.Move(Position, direction);
                var b = map.Move(Position, next);
                if (map.Paths(a) == 0 || map.Paths(b) == 0) continue;
                var edge = map.DirectionTo(a, b);
                if (!map.HasPath(a, edge) || !map.HasPath(b, edge.Reverse()) ||
                    !FreeApproach(a, direction) || !FreeApproach(b, next) || map.RoadSegmentInWater(a, edge) ||
                    InUse(a, edge) || InUse(b, edge.Reverse())) continue;
                var road = Game.GetRoadFromPathAtPosition(a);
                if (road == null || road.StartPosition == Position || road.EndPosition == Position) continue;
                first = direction;
                second = next;
                return true;
            }

            return false;
        }

        public bool MergeNearbyPaths()
        {
            if (!FindNearbyEdge(out var first, out var second)) return false;
            var map = Game.Map;
            var a = map.Move(Position, first);
            var b = map.Move(Position, second);
            var edge = map.DirectionTo(a, b);
            map.DeletePath(a, edge);
            map.DeletePath(b, edge.Reverse());
            map.AddPath(a, first.Reverse());
            map.AddPath(Position, first);
            map.AddPath(b, second.Reverse());
            map.AddPath(Position, second);
            Game.BuildFlagSplitPath(Position, first, second);
            return true;
        }

        public void MergePaths(MapPos position)
        {
            var map = Game.Map;

            if (map.Paths(position) == 0)
            {
                return;
            }

            var path1Direction = Direction.Right;
            var path2Direction = Direction.Right;

            // Find first direction
            var cycleCW = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycleCW)
            {
                if (map.HasPath(position, direction))
                {
                    path1Direction = direction;
                    break;
                }
            }

            // Find second direction
            var cycleCCW = DirectionCycleCCW.CreateDefault();

            foreach (var direction in cycleCCW)
            {
                if (map.HasPath(position, direction))
                {
                    path2Direction = direction;
                    break;
                }
            }

            // Only two paths can be merged into one.
            if (path1Direction == path2Direction)
            {
                return;
            }

            var path1Data = new SerfPathInfo();
            var path2Data = new SerfPathInfo();

            path1Data.Serfs = new int[16];
            path2Data.Serfs = new int[16];

            FillPathSerfInfo(Game, position, path1Direction, path1Data);
            FillPathSerfInfo(Game, position, path2Direction, path2Data);

            Flag flag1 = Game.GetFlag((uint)path1Data.FlagIndex);
            Flag flag2 = Game.GetFlag((uint)path2Data.FlagIndex);
            Direction direction1 = path1Data.FlagDirection;
            Direction direction2 = path2Data.FlagDirection;

            // Trace the two map sections in travel order. Cached roads can face either way.
            var road = Road.CreateRoadFromMapPath(map, flag1.Position, direction1);
            if (!road.Extend(map, Road.CreateRoadFromMapPath(map, position, path2Direction)))
                throw new WimpeltalException(Game, ErrorSystemType.Flag, "Could not join the two road sections.");

            flag1.LinkWithFlag(flag2, false, direction2, direction1, road);

            int maxSerfs = MaxTransporters[flag1.LengthCategory(direction1)];
            int serfCount = path1Data.SerfCount + path2Data.SerfCount;

            if (serfCount > 0)
            {
                flag1.state.TransporterFlags |= direction1.ToTransporterFlag();
                flag2.state.TransporterFlags |= direction2.ToTransporterFlag();

                if (serfCount > maxSerfs)
                {
                    // TODO 59B8B
                }

                flag1.state.IncreaseFreeTransporters(direction1, (byte)serfCount);
                flag2.state.IncreaseFreeTransporters(direction2, (byte)serfCount);
            }

            // Update serfs with reference to this flag.
            var serfs = Game.GetSerfsRelatedTo(flag1.Index, direction1);
            serfs.AddRange(Game.GetSerfsRelatedTo(flag2.Index, direction2));

            foreach (var serf in serfs)
            {
                serf.PathMerged2(flag1.Index, direction1, flag2.Index, direction2);
            }
        }

        // Find a transporter at position and change it to state.
        static int ChangeTransporterStateAtPosition(Game game, MapPos position, Serf.State state, Direction edge = Direction.None)
        {
            foreach (var serf in game.GetSerfsAtPosition(position))
            {
                if (serf.OnRoute(edge) && serf.ChangeTransporterStateAtPosition(position, state))
                {
                    return (int)serf.Index;
                }
            }

            return -1;
        }

        static int WakeTransporterAtFlag(Game game, MapPos position)
        {
            return ChangeTransporterStateAtPosition(game, position, Serf.State.WakeAtFlag);
        }

        static int WakeTransporterOnPath(Game game, MapPos position, Direction edge)
        {
            return ChangeTransporterStateAtPosition(game, position, Serf.State.WakeOnPath, edge);
        }

        public static void FillPathSerfInfo(Game game, MapPos position,
            Direction direction, SerfPathInfo data)
        {
            var map = game.Map;

            if (map.GetIdleSerf(position))
                WakeTransporterAtFlag(game, position);

            int serfCounter = 0;
            int pathLength = 0;

            // Handle first position.
            if (game.GetSerfAtPosition(position) is { } firstSerf)
            {
                if (firstSerf.SerfState == Serf.State.Transporting && firstSerf.WalkingWaitCounter != -1)
                {
                    int walkingDirection = firstSerf.WalkingDirection;

                    if (walkingDirection < 0)
                        walkingDirection += 6;

                    if ((int)direction == walkingDirection)
                    {
                        firstSerf.SetWalkingWaitCounter(0);
                        data.Serfs[serfCounter++] = (int)firstSerf.Index;
                    }
                }
            }

            // Trace along the path to the flag at the other end.
            int paths;

            while (true)
            {
                ++pathLength;
                position = map.Move(position, direction);
                paths = (int)map.PathsThrough(position, direction.Reverse());
                paths &= ~Misc.Bit((int)direction.Reverse());

                if (map.HasFlag(position))
                    break;

                // Find out which direction the path follows.
                var cycle = DirectionCycleCW.CreateDefault();

                foreach (var checkDirection in cycle)
                {
                    if (Misc.BitTest(paths, (int)checkDirection))
                    {
                        direction = checkDirection;
                        break;
                    }
                }

                // Check if there is a transporter waiting here.
                if (map.GetIdleSerf(position))
                {
                    int index = WakeTransporterOnPath(game, position, direction);

                    if (index >= 0)
                        data.Serfs[serfCounter++] = index;
                }

                // Check if there is a serf occupying this space.
                if (game.GetSerfAtPosition(position) is { SerfState: Serf.State.Transporting } serf &&
                    serf.WalkingWaitCounter != -1 && serf.OnRoute(direction))
                {
                    serf.SetWalkingWaitCounter(0);
                    data.Serfs[serfCounter++] = (int)serf.Index;
                }
            }

            // Handle last position.
            if (game.GetSerfAtPosition(position) is { } lastSerf)
            {
                if ((lastSerf.SerfState == Serf.State.Transporting &&
                    lastSerf.WalkingWaitCounter != -1) ||
                    lastSerf.SerfState == Serf.State.Delivering)
                {
                    int walkingDirection = lastSerf.WalkingDirection;

                    if (walkingDirection < 0)
                        walkingDirection += 6;

                    if (walkingDirection == (int)direction.Reverse())
                    {
                        lastSerf.SetWalkingWaitCounter(0);
                        data.Serfs[serfCounter++] = (int)lastSerf.Index;
                    }
                }
            }

            // Fill the rest of the struct.
            data.PathLength = pathLength;
            data.SerfCount = serfCounter;
            data.FlagIndex = (int)map.GetObjectIndex(position);
            data.FlagDirection = direction.Reverse();
        }

        void FixScheduled()
        {
            bool anyResources = state.Slots.Any(slot => slot.Type != Resource.Type.None);

            if (anyResources)
                state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
            else
                state.EndPointFlags &= ~EndPointFlags.HasUnscheduledResources;
        }

        class ScheduleUnknownDestinationData
        {
            public Resource.Type Resource;
            public Flag BridgeBank;
            public Flag SteelYard;
            public int MaxPriority;
            public Flag Flag;
            public FlagSearch Search;
            public int Depth;
            public Flag Starving;
            public int StarvingDepth;
            public uint Store;
        }

        static bool ScheduleUnknownDestinationCallback(Flag flag, object data)
        {
            var destinationData = data as ScheduleUnknownDestinationData;

            // A good for the store never turns round for somebody behind it.
            if (flag.Index == destinationData.Store) return true;

            // Fresh bars often go straight from the smelter to a smith,
            // bypassing the warehouse entirely. Remember the nearest staffed route.
            if (destinationData.Resource == Resource.Type.Steel &&
                flag.Game.PreferSteelYard(flag, destinationData.SteelYard))
                destinationData.SteelYard = flag;

            // Remember the nearest open span, but keep searching for a
            // manually promoted site. A bridge does not occupy a building slot.
            if (destinationData.BridgeBank == null && destinationData.Resource == Resource.Type.Plank &&
                flag.Game.RulesV43 && flag.Game.Bridges.Count != 0 &&
                (!flag.HasInventory() || flag.Accepts(Resource.Type.Plank)) &&
                Bridge.Outstanding(flag.Game, flag) != 0)
                destinationData.BridgeBank = flag;

            if (flag.HasBuilding)
            {
                var building = flag.Building;
                int buildingPriority = building.BidForResource(destinationData.Resource);

                if (building.WinsResourceBid(destinationData.Resource, buildingPriority, destinationData.MaxPriority, destinationData.Flag) &&
                    (destinationData.Flag == null || building.WorthTheWay(destinationData.Flag.Building, destinationData.Resource,
                        buildingPriority, destinationData.MaxPriority, destinationData.Search.Depth - destinationData.Depth)))
                {
                    destinationData.MaxPriority = buildingPriority;
                    destinationData.Flag = flag;
                    destinationData.Depth = destinationData.Search.Depth;
                }
                else if (destinationData.Starving == null && building.WaitsForFarGoods(destinationData.Resource, destinationData.Search.Depth))
                {
                    destinationData.Starving = flag;
                    destinationData.StarvingDepth = destinationData.Search.Depth;
                }

                if ((destinationData.MaxPriority == 255 ||
                    destinationData.MaxPriority > 204 && destinationData.Resource is not (Resource.Type.Plank or Resource.Type.Stone)) &&
                    !destinationData.Flag.Building.CompareOtherInns(destinationData.Resource) &&
                    !(destinationData.Resource == Resource.Type.Steel && (flag.Game.RulesV68 && flag.Game.Tribocks.Count != 0 ||
                        flag.Game.Ships.Exists(s => s.Owner == flag.Player && (s.Works is { Steel: > 0 } || s.WaitsForCarpenter)))))
                    return true;
            }

            return false;
        }

        public bool ScheduleKnownDestinationCallback(
            Flag source,
            Flag destination,
            int slot
        )
        {
            if (this == destination)
            {
                // Destination found
                if ((uint)state.SearchDirection < 6 && source.HasTransporter(state.SearchDirection))
                {
                    var direction = state.SearchDirection;
                    source.state.Slots[slot].Direction = direction;
                    if (!source.IsScheduled(direction))
                    {
                        // Item is requesting to be fetched
                        source.state.ScheduleOtherEndpoint(direction, (byte)slot);
                    }
                    else
                    {
                        var player = Game.GetPlayer(Player);
                        var otherSlot = source.ScheduledSlot(direction);
                        int priorityOld = source.PickupPriority(source.state.Slots[otherSlot], player);
                        int priorityNew = source.PickupPriority(source.state.Slots[slot], player);

                        if (priorityNew > priorityOld && !source.PickupInProgress(direction))
                        {
                            // This item has the highest priority now
                            source.state.Slots[otherSlot].Direction = direction;
                            source.state.SetOtherEndpointSlot(direction, (byte)slot);
                        }
                    }
                }

                return true;
            }

            return false;
        }

        // Resources which should be routed directly to
        // buildings requesting them. Resources not listed
        // here will simply be moved to an inventory.
        static readonly int[] routableResources = new int[]
        {
                1,  // RESOURCE_FISH
                1,  // RESOURCE_PIG
                1,  // RESOURCE_MEAT
                1,  // RESOURCE_WHEAT
                1,  // RESOURCE_FLOUR
                1,  // RESOURCE_BREAD
                1,  // RESOURCE_LUMBER
                1,  // RESOURCE_PLANK
                0,  // RESOURCE_BOAT
                1,  // RESOURCE_STONE
                1,  // RESOURCE_IRONORE
                1,  // RESOURCE_STEEL
                1,  // RESOURCE_COAL
                1,  // RESOURCE_GOLDORE
                1,  // RESOURCE_GOLDBAR
                0,  // RESOURCE_SHOVEL
                0,  // RESOURCE_HAMMER
                0,  // RESOURCE_ROD
                0,  // RESOURCE_CLEAVER
                0,  // RESOURCE_SCYTHE
                0,  // RESOURCE_AXE
                0,  // RESOURCE_SAW
                0,  // RESOURCE_PICK
                0,  // RESOURCE_PINCER
                0,  // RESOURCE_SWORD
                0,  // RESOURCE_SHIELD
                1,  // RESOURCE_BEER
                0,  // RESOURCE_GROUP_FOOD
        };

        void ScheduleSlotToUnknownDest(int slot)
        {
            var resource = this.state.Slots[slot].Type;

            uint merchant = Game.BookTradeOutput(this, resource);
            if (merchant != 0)
            {
                state.Slots[slot].DestinationObjectIndex = (word)merchant;
                state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                return;
            }

            if (resource == Resource.Type.Plank && Game.GetPlayer(Player)?.FindSawmillReserveFor(this) is { } reserve)
            {
                state.Slots[slot].DestinationObjectIndex = (word)reserve.Index;
                state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                return;
            }

            if (Resource.Goods.IsBowCargo(resource))
            {
                // A cut road or a lost tower releases the request. Use staffed roads
                // to find a new customer, or return the load to a workshop.
                Flag target = null;
                Flag arrowTarget = null;
                var best = (int.MaxValue, int.MaxValue);
                var freightSearch = new FlagSearch(Game);
                freightSearch.AddSource(this);
                freightSearch.Execute((candidate, _) =>
                {
                    if (candidate.Player != Player || candidate.Building is not { IsDone:true, IsBurning:false } site) return false;
                    if (Game.BowRulesV21 && candidate.HasInventory() && !candidate.Accepts(resource)) return false;
                    if (site.WantsFreight(resource))
                    {
                        if (!Game.RulesV27 || resource != Resource.Type.ArrowBundle) { target = candidate; return true; }
                        var score = (site.ArrowPriority(true), site.BuildingType == Building.Type.Castle ? 1 : 0);
                        if (score.CompareTo(best) < 0) (best, arrowTarget) = (score, candidate);
                        return false;
                    }
                    if (Game.BowRulesV21 && (resource == Resource.Type.ArrowBundle || Game.BowRulesV24) && candidate.HasInventory() &&
                        target?.HasInventory() != true) target = candidate;
                    if (site.BuildingType == Building.Type.Bowyer) target ??= candidate;
                    return false;
                }, false, true, null);
                target = arrowTarget ?? target;
                if (target == this && Building.UnloadFreight(resource))
                {
                    Resource.Type removed = Resource.Type.None;
                    uint dest = 0;
                    PickUpResource((uint)slot,ref removed,ref dest);
                    return;
                }
                if (target != null && target != this)
                {
                    state.Slots[slot].DestinationObjectIndex = (word)target.Index;
                    target.Building.TrackFreight(resource,1);
                }
                state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                return;
            }

            // Rule 61: without any store a good can lie here for long. All of them searched the
            // whole road network three times on every step, and a realm without its castle stuttered.
            if (Game.RulesV61 && state.Slots[slot].DestinationObjectIndex == 0 &&
                !Game.Due(Index, 64) && !Game.AnyStoreTakes(Player, resource))
            {
                state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                return;
            }

            if (routableResources[(int)resource] != 0)
            {
                var search = new FlagSearch(Game);

                search.AddSource(this);

                // Handle food as one resource group
                if (resource == Resource.Type.Meat ||
                    resource == Resource.Type.Fish ||
                    resource == Resource.Type.Bread)
                {
                    resource = Resource.Type.GroupFood;
                }

                var data = new ScheduleUnknownDestinationData()
                {
                    Resource = resource,
                    Flag = null,
                    MaxPriority = 0,
                    Search = search,
                    Store = state.Slots[slot].DestinationObjectIndex
                };

                search.Execute(ScheduleUnknownDestinationCallback, false, true, data);

                if (data.SteelYard != null && (Game.RulesV68 ||
                    (data.Flag ?? data.Starving)?.Building?.BuildingType is null or Building.Type.WeaponSmith))
                {
                    state.Slots[slot].DestinationObjectIndex = (word)data.SteelYard.Index;
                    state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                    return;
                }

                if (data.BridgeBank != null && data.Flag?.Building.ConstructionPriority != true &&
                    !Game.GetPlayer(Player).EmergencyProgramActive)
                {
                    state.Slots[slot].DestinationObjectIndex = (word)data.BridgeBank.Index;
                    state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                    return;
                }

                if (data.Flag == null && data.Starving?.CoverDelayedOrder(resource, data.StarvingDepth) == true)
                {
                    // The order stays as it is, only the good that fills it is another one.
                    state.Slots[slot].DestinationObjectIndex = (word)data.Starving.Index;
                    state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                    return;
                }

                if (data.Flag != null)
                {
                    Log.Verbose.Write(ErrorSystemType.Game, $"dest for flag {Index} res {slot} found: flag {data.Flag.Index}");
                    var destinationBuilding = data.Flag.OtherEndPoints[(int)Direction.UpLeft].Building;

                    if (!destinationBuilding.AddRequestedResource(resource, true))
                    {
                        throw new WimpeltalException(Game, ErrorSystemType.Flag, "Failed to request resource.");
                    }

                    state.Slots[slot].DestinationObjectIndex = (word)destinationBuilding.FlagIndex;
                    state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;

                    return;
                }
            }

            // Already on the way to a store, and still nobody else needs it.
            if (state.Slots[slot].DestinationObjectIndex != 0) return;

            // Either this resource cannot be routed to a destination
            // other than an inventory or such destination could not be
            // found. Send to inventory instead.
            var good = state.Slots[slot].Type;
            int result = FindNearestInventoryForResource(good);
            if (result < 0)
                result = FindNearestInventoryForResource(good, servicedOnly: false);

            if (result >= 0)
                state.Slots[slot].DestinationObjectIndex = (word)result;
            state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
        }

        class ScheduleKnownDestinationData
        {
            public Flag Source;
            public Flag Destination;
            public int Slot;
        }

        static bool ScheduleKnownDestinationCallback(Flag flag, object data)
        {
            var destinationData = data as ScheduleKnownDestinationData;

            return flag.ScheduleKnownDestinationCallback(
                destinationData.Source, destinationData.Destination, destinationData.Slot);
        }

        void ScheduleSlotToKnownDestination(int slot, ReadOnlySpan<int> resourcesWaiting)
        {
            var destination = Game.GetFlag(state.Slots[slot].DestinationObjectIndex);
            if (destination == this && (state.Slots[slot].Type == Resource.Type.Plank &&
                Bridge.ReceivePlank(Game, this) || Game.ReceiveSiege(this,state.Slots[slot].Type) || Game.ReceiveSea(this,state.Slots[slot].Type)))
            {
                var delivered = Resource.Type.None;
                uint target = 0;
                PickUpResource((uint)slot, ref delivered, ref target);
                return;
            }
            if (destination == this && HasBuilding && (!HasInventory() || Accepts(state.Slots[slot].Type)))
            {
                foreach (var direction in DirectionCycleCCW.CreateDefault())
                {
                    if (!HasTransporter(direction))
                        continue;

                    state.Slots[slot].Direction = direction;
                    if (!IsScheduled(direction))
                        state.ScheduleOtherEndpoint(direction, (byte)slot);
                    else if ((Building.ConstructionPriority || Game.IsExpressTrade(Player, state.Slots[slot].Type, Index)) &&
                        state.Slots[(int)ScheduledSlot(direction)].Direction == direction)
                        PrioritizePickup(direction, Game.GetPlayer(Player));
                    return;
                }

                state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                return;
            }

            // Its customer has gone or the merchant's order is off: do not carry it to the door first.
            bool bridge = Game.IsBridgeShipment(Player, state.Slots[slot].Type, state.Slots[slot].DestinationObjectIndex);
            bool ordered = bridge || !Game.RulesV39 || Game.RulesV64 && Game.IsAmmunition(Player, state.Slots[slot].Type, state.Slots[slot].DestinationObjectIndex) || destination?.Building is not { BuildingType: Building.Type.Merchant, IsDone: true } shop ||
                shop.GetRequested(state.Slots[slot].Type) != 0;
            if (destination != null && destination != this && destination.Player == Player && ordered &&
                (!destination.HasInventory() || destination.Accepts(state.Slots[slot].Type)))
            {
                // A good for the store asks at every flag whether somebody nearer needs it now.
                if (!bridge && Game.SupplyRules && destination.HasInventory() && !Resource.Goods.IsBowCargo(state.Slots[slot].Type) &&
                    destination.Building.GetRequested(state.Slots[slot].Type) == 0 &&
                    !(state.Slots[slot].Type == Resource.Type.Steel && Game.ShipCargo(Player, Resource.Type.Steel, destination.Index)))
                {
                    ScheduleSlotToUnknownDest(slot);
                    if (state.Slots[slot].DestinationObjectIndex != destination.Index) return;
                }

                if (Game.RulesV39 && ScheduleGoodsRoad(destination, slot)) return;

                if (!Game.RulesV39)
                {
                var search = new FlagSearch(Game);
                state.SearchNumber = (word)search.ID;
                state.SearchDirection = Direction.None;

                int sources = 0;
                for (int waiting = 0; waiting < resourcesWaiting.Length + 1; ++waiting)
                {
                    foreach (var direction in DirectionCycleCCW.CreateDefault())
                    {
                        if (!HasPath(direction) || !HasTransporter(direction) ||
                            GetOtherEndFlag(direction) is not { } neighbor || neighbor.SearchNumber == search.ID)
                            continue;

                        if (waiting < resourcesWaiting.Length && Misc.BitTest(resourcesWaiting[waiting], (int)direction))
                            continue;

                        neighbor.SearchDirection = direction;
                        search.AddSource(neighbor);
                        ++sources;
                    }
                }

                var data = new ScheduleKnownDestinationData { Source = this, Destination = destination, Slot = slot };
                if (sources > 0 && search.Execute(ScheduleKnownDestinationCallback, false, true, data))
                    return;

                // Follow the shortest connected route if its first road has a carrier.
                // The goods can reach the next junction while a later road is being staffed.
                var connectedSearch = new FlagSearch(Game);
                SearchNumber = (uint)connectedSearch.ID;
                foreach (var direction in DirectionCycleCCW.CreateDefault())
                {
                    if (!HasPath(direction) || GetOtherEndFlag(direction) is not { } neighbor ||
                        neighbor.SearchNumber == connectedSearch.ID)
                        continue;

                    neighbor.SearchDirection = direction;
                    connectedSearch.AddSource(neighbor);
                }

                if (connectedSearch.Execute(ScheduleKnownDestinationCallback, false, false, data))
                {
                    if (state.Slots[slot].Direction == Direction.None)
                        state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
                    return;
                }
                }
            }

            var resource = state.Slots[slot].Type;
            if (destination?.Building?.GetRequested(resource) > 0)
                Game.CancelTransportedResource(resource, destination.Index);

            state.Slots[slot].DestinationObjectIndex = 0;
            state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
        }

        class SendSerfToRoadData
        {
            public Inventory Inventory;
            public bool Water;
        }

        static bool SendSerfToRoadSearchCallback(Flag flag, object data)
        {
            var roadData = data as SendSerfToRoadData;

            if (flag.HasInventory())
            {
                // Inventory reached
                var building = flag.Building;
                var inventory = building.Inventory;

                if (inventory.HasSerf(roadData.Water ? Serf.Type.Sailor : Serf.Type.Transporter))
                {
                    roadData.Inventory = inventory;
                    return true;
                }

                // Prefer an existing reserve. Keep the nearest empty stock as fallback.
                if (inventory.AvailableWorkerCount == 0 && (!flag.AcceptsSerfs() || inventory.IsOutpost))
                    return false;
                if (roadData.Inventory == null ||
                    (roadData.Inventory.AvailableWorkerCount == 0 && inventory.AvailableWorkerCount > 0))
                    roadData.Inventory = inventory;
            }

            return false;
        }

        internal const uint MaxResidenceDistance = 12;

        bool TryDispatchResidenceCarrier(Direction direction, Flag otherEnd, Direction reverse, uint maxDistance = MaxResidenceDistance)
        {
            const int maxFlagHops = 4;
            var pending = new Queue<(Flag Flag, int Hops, bool FromOtherEnd)>();
            var visited = new HashSet<uint> { Index, otherEnd.Index };
            pending.Enqueue((this, 0, false));
            pending.Enqueue((otherEnd, 0, true));

            while (pending.Count != 0)
            {
                var (flag, hops, fromOtherEnd) = pending.Dequeue();
                var roadEnd = fromOtherEnd ? otherEnd : this;
                var roadDirection = fromOtherEnd ? reverse : direction;
                var house = flag.Building;
                if (house?.CanTrainCarrier == true && house.Player == Player &&
                    Game.Map.Distance(roadEnd.Position, house.Position) <= maxDistance &&
                    Game.GetSerf(house.ResidentCarrier)?.TryDispatchResidentCarrier(roadEnd, roadDirection) == true)
                {
                    state.SetSerfRequested(direction, true);
                    otherEnd.state.SetSerfRequested(reverse, true);
                    return true;
                }

                if (hops == maxFlagHops)
                    continue;

                foreach (var nextDirection in DirectionCycleCW.CreateDefault())
                {
                    if (!flag.HasPath(nextDirection) || flag.IsWaterPath(nextDirection))
                        continue;
                    var next = flag.GetOtherEndFlag(nextDirection);
                    if (next != null && next.Player == Player && visited.Add(next.Index))
                        pending.Enqueue((next, hops + 1, fromOtherEnd));
                }
            }

            return false;
        }

        bool CallTransporter(Direction direction, bool water)
        {
            var sourceFlag = OtherEndPoints[(int)direction].Flag;
            var sourceDirection = GetOtherEndDirection(direction);

            // The other end is set right after the path. This was not the case when the
            // AI built roads in a background thread while the game was updated.
            if (sourceFlag == null)
                return false;

            // A residence can supply temporary help when the road already has a carrier.
            if (!water && FreeTransporterCount(direction) != 0 &&
                TryDispatchResidenceCarrier(direction, sourceFlag, sourceDirection))
                return true;

            bool unserved = Game.RulesV70 && !water && FreeTransporterCount(direction) == 0;
            if (unserved && ReleasedCarrierIsNear(direction, sourceFlag)) return true;

            state.SearchDirection = Direction.Right;
            sourceFlag.state.SearchDirection = Direction.DownRight;

            var search = new FlagSearch(Game);
            search.AddSource(this);
            search.AddSource(sourceFlag);

            var data = new SendSerfToRoadData()
            {
                Inventory = null,
                Water = water
            };

            search.Execute(SendSerfToRoadSearchCallback, true, false, data, ferries: true);

            var inventory = data.Inventory;

            // Rule 70: a helper whose house is nearer than the store takes the road
            // for good, and his house calls a new one.
            if (unserved)
            {
                uint nearer = MaxResidenceDistance;
                if (inventory != null && Game.GetFlag(inventory.Flag) is { } store)
                    nearer = (uint)Math.Min(nearer, Math.Min(Game.Map.Distance(store.Position, Position),
                        Game.Map.Distance(store.Position, sourceFlag.Position)));
                if (nearer > 1 && TryDispatchResidenceCarrier(direction, sourceFlag, sourceDirection, nearer - 1)) return true;
            }

            if (inventory == null)
            {
                return false;
            }

            var destinationFlag = Game.GetFlag(inventory.Flag);
            if (destinationFlag == null || inventory.CallCivilian(water ? Serf.Type.Sailor : Serf.Type.Transporter) is not { } serf)
                return false;

            this.state.SetSerfRequested(direction, true);
            sourceFlag.state.SetSerfRequested(sourceDirection, true);

            var inventoryFlag = this;

            if (destinationFlag.state.SearchDirection == sourceFlag.state.SearchDirection)
            {
                inventoryFlag = sourceFlag;
                direction = sourceDirection;
            }

            serf.GoOutFromInventory(inventory.Index, inventoryFlag.Index, (int)direction);

            return true;
        }
    }

    internal delegate bool FlagSearchFunc(Flag flag, object data);

    internal class FlagSearch
    {
        public const int SEARCH_MAX_DEPTH = 0x10000;

        readonly Queue<Flag> queue = new Queue<Flag>();
        readonly Game game;
        readonly List<(Flag Flag, int Cost)> sources;

        public FlagSearch(Game game)
        {
            this.game = game;
            ID = game.NextSearchId();
            if (game.RulesV39) sources = new();
        }

        public int ID { get; }

        // Roads between the sources and the flag now visited. Rule 39 counts
        // the walking time in roads of the usual length.
        internal int Depth { get; private set; }

        // The flag at the end of a road. Of two roads to the same flag the shorter one counts.
        internal void AddNeighbour(Flag from, Direction road, bool goods)
        {
            game.FastRoads.Refresh(game);
            var flag = from.GetOtherEndFlag(road);
            int cost = RoadCosts.OfRoad(from, road, goods);
            foreach (var known in sources)
                if (known.Flag == flag && known.Cost <= cost) return;
            flag.SearchDirection = road;
            sources.Add((flag, cost));
        }

        public void AddSource(Flag flag)
        {
            if (sources != null)
            {
                sources.Add((flag, 0));
                return;
            }
            queue.Enqueue(flag);
            flag.SearchNumber = (uint)ID;
        }

        // Visits the flags in the order of their walking time from the sources.
        bool ExecuteByTime(FlagSearchFunc callback, bool land, bool transporter, object data, bool ferries)
        {
            game.FastRoads.Refresh(game);
            var costs = RoadCosts.Rent();
            try
            {
                foreach (var (source, start) in sources) costs.Improve(source, start);
                while (costs.Next(game, out int cost) is { } flag)
                {
                    Depth = cost / RoadCosts.UsualRoad;
                    if (callback(flag, data)) return true;
                    for (var direction = Direction.Up; direction >= Direction.Right; --direction)
                    {
                        var other = flag.OtherEndPoints[(int)direction].Flag;
                        if (other == null || other.Player != flag.Player ||
                            land && flag.IsWaterPath(direction) && !(ferries && flag.CanFerry(direction)) ||
                            transporter && !flag.HasTransporter(direction) ||
                            !costs.Improve(other, cost + RoadCosts.OfRoad(flag, direction, goods: !land))) continue;
                        other.SearchDirection = flag.SearchDirection;
                        other.Tag = flag.Tag;
                    }
                }
                return false;
            }
            finally { costs.Return(); }
        }

        public bool Execute(FlagSearchFunc callback, bool land, bool transporter, object data, bool ferries = false)
        {
            if (sources != null) return ExecuteByTime(callback, land, transporter, data, ferries);
            int level = queue.Count;
            for (int i = 0; i < SEARCH_MAX_DEPTH && queue.Count > 0; ++i)
            {
                if (level-- == 0)
                {
                    level = queue.Count - 1;
                    ++Depth;
                }
                var flag = queue.Dequeue();

                if (callback(flag, data))
                {
                    // Clean up
                    queue.Clear();
                    return true;
                }

                // Preserve the counter-clockwise tie break without allocating
                // a cycle and its iterators at every visited flag.
                for (var direction = Direction.Up; direction >= Direction.Right; --direction)
                {
                    var otherFlag = flag.OtherEndPoints[(int)direction].Flag;

                    if (otherFlag == null || otherFlag.Player != flag.Player)
                        continue;

                    if ((!land || !flag.IsWaterPath(direction) || ferries && flag.CanFerry(direction)) &&
                        (!transporter || flag.HasTransporter(direction)) &&
                        otherFlag.SearchNumber != ID)
                    {
                        otherFlag.SearchNumber = (uint)ID;
                        otherFlag.SearchDirection = flag.SearchDirection;
                        otherFlag.Tag = flag.Tag;
                        queue.Enqueue(otherFlag);
                    }
                }
            }

            // Clean up
            queue.Clear();

            return false;
        }

        public static bool Single(Flag source,
            FlagSearchFunc callback, bool land, bool transporter, object data, bool ferries = false)
        {
            var search = new FlagSearch(source.Game);

            search.AddSource(source);

            return search.Execute(callback, land, transporter, data, ferries);
        }
    }
}
