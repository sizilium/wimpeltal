/*
 * Inventory.cs - Resources related definitions.
 *
 * Copyright (C) 2015       Wicked_Digger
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
    using ResourceMap = Serialize.DirtyArrayWithEnumIndex<Resource.Type, uint>;

    internal partial class Inventory : GameObject, IDisposable
    {
        public enum Mode
        {
            In = 0,    // 00
            Stop = 1,  // 01
            Out = 3,   // 11
        }

        internal class OutQueue : State, IComparable
        {
            private Resource.Type type;
            private uint destination;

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
            public uint Destination
            {
                get => destination;
                set
                {
                    if (destination != value)
                    {
                        destination = value;
                        MarkPropertyAsDirty(nameof(Destination));
                    }
                }
            }

            public override int CompareTo(object other)
            {
                if (other is OutQueue otherQueue)
                {
                    if (Type == otherQueue.Type)
                        return Destination.CompareTo(otherQueue.Destination);

                    return Type.CompareTo(otherQueue.Type);
                }

                return 1;
            }
        }

        [Data]
        private readonly InventoryState state = new InventoryState();       

        public Inventory(Game game, uint index)
            : base(game, index)
        {
            for (int i = 0; i < 2; ++i)
            {
                state.OutQueue[i].Type = Resource.Type.None;
                state.OutQueue[i].Destination = 0;
            }

            TrackProperty(nameof(state), state);
        }

        /// <summary>
        /// Inventory owner
        /// </summary>
        public uint Player
        {
            get => state.Player;
            internal set => state.Player = (byte)value;
        }

        public uint Flag
        {
            get => state.Flag;
            set => state.Flag = (word)value;
        }

        public uint Building
        {
            get => state.Building;
            set => state.Building = (word)value;
        }

        public Mode ResourceMode
        {
            get => state.ResourceMode;
            set => state.ResourceMode = value;
        }

        public Mode SerfMode
        {
            get => state.SerfMode;
            set => state.SerfMode = value;
        }

        public bool HasAnyOutMode()
        {
            return state.HasAnyOutMode();
        }

        // Resources have already left stock, even while they are waiting for a destination.
        internal IEnumerable<(Resource.Type Resource, uint Destination)> GetQueuedResources()
        {
            for (int i = 0; i < state.OutQueue.Length; ++i)
            {
                if (state.OutQueue[i].Type != Resource.Type.None)
                    yield return (state.OutQueue[i].Type, state.OutQueue[i].Destination);
            }
        }

        public uint GetSerfQueueLength()
        {
            return state.SerfsOut;
        }

        internal void RepairSerfCounts(uint idle, uint departing)
        {
            state.GenericCount = idle;
            state.SerfsOut = departing;
            if (departing == 0)
                CancelSerfExit();
        }

        public void SerfAway()
        {
            if (state.SerfsOut != 0)
                --state.SerfsOut;
        }

        /// <summary>
        /// Serfs which want to leave the inventory need the inventory flag. With much traffic
        /// on the flag they would wait for a long time. So serfs leaving and serfs approaching
        /// the flag take turns.
        /// </summary>
        public enum ExitState : byte
        {
            /// <summary>
            /// Serfs may approach the flag.
            /// </summary>
            None,
            /// <summary>
            /// A serf wants to leave. Serfs must not approach the free flag.
            /// </summary>
            Requested,
            /// <summary>
            /// A serf has just left. The next approaching serf goes first.
            /// </summary>
            ApproachingFirst
        }

        public bool SerfExitRequested => (ExitState)state.ExitState == ExitState.Requested && state.SerfsOut != 0;

        public void RequestSerfExit()
        {
            if ((ExitState)state.ExitState == ExitState.None)
                state.ExitState = (byte)ExitState.Requested;
        }

        public void CancelSerfExit()
        {
            if ((ExitState)state.ExitState == ExitState.Requested)
                state.ExitState = (byte)ExitState.None;
        }

        public void SerfExited()
        {
            state.ExitState = (byte)ExitState.ApproachingFirst;
        }

        public void SerfApproachedFlag()
        {
            if ((ExitState)state.ExitState == ExitState.ApproachingFirst)
                state.ExitState = (byte)ExitState.None;
        }

        public bool CallOutSerf(Serf serf)
        {
            if (!IsStoredSerf(serf) || serf.SerfType == Serf.Type.None)
                return false;

            var serfType = serf.SerfType;
            if (serfType == Serf.Type.Generic && state.GenericCount == 0)
                return false;

            if (state.Serfs[serfType] == serf.Index)
                state.Serfs[serfType] = 0;

            if (serfType == Serf.Type.Generic)
            {
                --state.GenericCount;
            }

            ++state.SerfsOut;

            return true;
        }

        public Serf CallOutSerf(Serf.Type type)
        {
            var serf = GetStoredSerf(type);
            return serf != null && CallOutSerf(serf) ? serf : null;
        }

        public bool CallInternal(Serf serf)
        {
            if (serf.SerfType == Serf.Type.None || state.Serfs[serf.SerfType] != serf.Index)
            {
                return false;
            }

            state.Serfs[serf.SerfType] = 0;

            return true;
        }

        public Serf CallInternal(Serf.Type type)
        {
            if (type == Serf.Type.None || state.Serfs[type] == 0)
            {
                return null;
            }

            var serf = GetStoredSerf(type);
            state.Serfs[type] = 0;

            return serf;
        }

        public void SerfComeBack()
        {
            ++state.GenericCount;
        }

        public uint AvailableWorkerCount => state.GenericCount;

        internal uint GetSerfIndex(Serf.Type type)
        {
            return type == Serf.Type.None ? 0u : (uint)state.Serfs[type];
        }

        bool IsStoredSerf(Serf serf) => serf?.SerfState == Serf.State.IdleInStock &&
            serf.IdleInStockInventoryIndex == Index && serf.Player == Player;

        Serf GetStoredSerf(Serf.Type type)
        {
            uint index = GetSerfIndex(type);
            var serf = index == 0 ? null : Game.GetSerf(index);
            return IsStoredSerf(serf) && serf.SerfType == type ? serf : null;
        }

        public bool HasSerf(Serf.Type type) => GetStoredSerf(type) != null;

        // Keep both reserves outside the fixed historical resource table.
        uint bowReserve, arrowReserve;
        public uint GetCountOf(Resource.Type resource)
        {
            if (resource == Resource.Type.Bow) return bowReserve;
            if (resource == Resource.Type.ArrowBundle) return arrowReserve;
            return state.Resources[resource];
        }

        public ResourceMap GetAllResources()
        {
            return state.Resources;
        }

        public void SetCountOf(Resource.Type resource, uint count)
        {
            if (resource == Resource.Type.Bow) bowReserve = count;
            else if (resource == Resource.Type.ArrowBundle) arrowReserve = count;
            else state.Resources[resource] = Resource.Goods.IsRetired(resource) ? 0 : count;
        }

        public void PopResource(Resource.Type resource)
        {
            if (resource == Resource.Type.Bow) { if (bowReserve > 0) bowReserve--; }
            else if (resource == Resource.Type.ArrowBundle) { if (arrowReserve > 0) arrowReserve--; }
            else if (!Resource.Goods.IsRetired(resource)) --state.Resources[resource];
        }

        public void PushResource(Resource.Type resource)
        {
            if (Resource.Goods.IsRetired(resource)) return;
            if (resource == Resource.Type.Bow) { if (bowReserve < 50000) bowReserve++; }
            else if (resource == Resource.Type.ArrowBundle) { if (arrowReserve < 50000) arrowReserve++; }
            else state.Resources[resource] += (state.Resources[resource] < 50000) ? 1u : 0u;
        }

        internal void RemoveRetiredGoods()
        {
            for (var type = Resource.Type.Shovel; type <= Resource.Type.Pincer; type++)
                state.Resources[type] = 0;
            state.Resources[Resource.Type.Boat] = 0;
            state.Serfs[Serf.Type.BoatBuilder] = 0;
            state.Serfs[Serf.Type.Toolmaker] = 0;
            if (Resource.Goods.IsRetired(state.OutQueue[1].Type))
            {
                state.OutQueue[1].Type = Resource.Type.None;
                state.OutQueue[1].Destination = 0;
            }
            if (Resource.Goods.IsRetired(state.OutQueue[0].Type))
            {
                var resource = Resource.Type.None;
                uint destination = 0;
                GetResourceFromQueue(ref resource, ref destination);
            }
        }

        public bool HasResourceInQueue()
        {
            return (state.OutQueue[0].Type != Resource.Type.None);
        }

        public bool IsQueueFull()
        {
            return (state.OutQueue[1].Type != Resource.Type.None);
        }

        // Only an ordinary delivery to a building gives way, and only one at a
        // time: while an urgent good waits at the gate nothing else is sent back.
        internal bool MakeRoomInQueue()
        {
            bool Ordinary(OutQueue item) => Game.GetFlag(item.Destination) is { HasBuilding: true } &&
                item.Type is not (Resource.Type.Bow or Resource.Type.ArrowBundle) &&
                !Game.IsAmmunition(Player, item.Type, item.Destination) &&
                !Game.IsPriorityShipment(Player, item.Type, item.Destination) &&
                !Game.IsBridgeShipment(Player, item.Type, item.Destination) &&
                !Game.IsExpressTrade(Player, item.Type, item.Destination) &&
                Game.TradeBonus(Player, item.Type, item.Destination) == 0;
            var last = state.OutQueue[1];
            if (last.Type == Resource.Type.None || !Ordinary(state.OutQueue[0]) || !Ordinary(last)) return false;
            Game.CancelTransportedResource(last.Type, last.Destination);
            PushResource(last.Type);
            last.Type = Resource.Type.None;
            last.Destination = 0;
            return true;
        }

        public void GetResourceFromQueue(ref Resource.Type resource, ref uint destination, bool forTransport = false)
        {
            // Save migration also removes slot zero and must stay FIFO.
            var first = state.OutQueue[0];
            var second = state.OutQueue[1];
            // Rule 39: a preferred site also goes ahead of a merchant's order. The good that
            // was overtaken goes next, so nothing is held back for good.
            bool SecondGoesFirst()
            {
                if (Game.RulesV39)
                {
                    if (Game.IsAmmunition(Player, first.Type, first.Destination)) return false;
                    if (Game.IsAmmunition(Player, second.Type, second.Destination)) return true;
                    if (Game.IsPriorityShipment(Player, first.Type, first.Destination)) return false;
                    if (!state.QueueYielded && Game.IsPriorityShipment(Player, second.Type, second.Destination)) return true;
                    if (Game.IsBridgeShipment(Player, first.Type, first.Destination)) return false;
                    if (!state.QueueYielded && Game.IsBridgeShipment(Player, second.Type, second.Destination)) return true;
                }
                if (Game.IsExpressTrade(Player, first.Type, first.Destination)) return false;
                if (Game.IsExpressTrade(Player, second.Type, second.Destination)) return true;
                return !Game.RulesV39 && !state.QueueYielded &&
                    Game.IsPriorityShipment(Player, second.Type, second.Destination) &&
                    !Game.IsPriorityShipment(Player, first.Type, first.Destination);
            }
            if (forTransport && second.Type != Resource.Type.None && SecondGoesFirst())
            {
                state.QueueYielded = true;
                resource = second.Type;
                destination = second.Destination;
                second.Type = Resource.Type.None;
                second.Destination = 0;
                return;
            }
            state.QueueYielded = false;
            resource = state.OutQueue[0].Type;
            destination = state.OutQueue[0].Destination;

            state.OutQueue[0].Type = state.OutQueue[1].Type;
            state.OutQueue[0].Destination = state.OutQueue[1].Destination;

            state.OutQueue[1].Type = Resource.Type.None;
            state.OutQueue[1].Destination = 0;
        }

        public void ResetQueueForDest(Flag flag)
        {
            if (state.OutQueue[1].Type != Resource.Type.None && state.OutQueue[1].Destination == flag.Index)
            {
                PushResource(state.OutQueue[1].Type);
                state.OutQueue[1].Type = Resource.Type.None;
            }

            if (state.OutQueue[0].Type != Resource.Type.None && state.OutQueue[0].Destination == flag.Index)
            {
                state.QueueYielded = false;
                PushResource(state.OutQueue[0].Type);
                state.OutQueue[0].Type = state.OutQueue[1].Type;
                state.OutQueue[0].Destination = state.OutQueue[1].Destination;
                state.OutQueue[1].Type = Resource.Type.None;
            }
        }

        // Food that a harbour sends away is not for the mines beside it.
        uint Food(Resource.Type good) => Game.Sends(this, good) ? 0 : state.Resources[good];

        public bool HasFood()
        {
            return Food(Resource.Type.Fish) != 0 || Food(Resource.Type.Meat) != 0 || Food(Resource.Type.Bread) != 0;
        }

        // Take resource from inventory and put in out queue.
        // The resource must be present.
        public void AddToQueue(Resource.Type type, uint destination)
        {
            if (type == Resource.Type.GroupFood)
            {
                // Select the food resource with highest amount available
                if (Food(Resource.Type.Meat) > Food(Resource.Type.Bread))
                {
                    if (Food(Resource.Type.Meat) > Food(Resource.Type.Fish))
                    {
                        type = Resource.Type.Meat;
                    }
                    else
                    {
                        type = Resource.Type.Fish;
                    }
                }
                else if (Food(Resource.Type.Bread) > Food(Resource.Type.Fish))
                {
                    type = Resource.Type.Bread;
                }
                else
                {
                    type = Resource.Type.Fish;
                }
            }

            if (Resource.Goods.IsRetired(type) || GetCountOf(type) == 0)
            {
                throw new WimpeltalException(Game, ErrorSystemType.Inventory, "No state.Resource with type.");
            }

            PopResource(type);

            if (state.OutQueue[0].Type == Resource.Type.None)
            {
                state.QueueYielded = false;
                state.OutQueue[0].Type = type;
                state.OutQueue[0].Destination = destination;
            }
            else
            {
                state.OutQueue[1].Type = type;
                state.OutQueue[1].Destination = destination;
            }
        }

        // Only active goods have a preset. The last two columns are sword and shield.
        static readonly uint[,] SuppliesTemplates = new uint[5, 16]
        {
            {  0,  0,  0,  0,  0,  0,  0,   7,   2,  0,   0,   0,  0,  0,  10,  10 },
            {  2,  1,  1,  3,  2,  1,  0,  25,   8,  4,   3,   8,  2,  1,  30,  30 },
            {  3,  2,  2, 10,  3,  1,  0,  40,  20, 12,   8,  20,  4,  2,  60,  60 },
            {  8,  4,  6, 20,  7,  5,  3,  80,  40, 20,  40,  50,  8,  4, 100, 100 },
            { 30, 10, 30, 50, 10, 30, 10, 200, 100, 30, 150, 100, 10,  5, 200, 200 }
        };

        // Create initial resources
        public void ApplySuppliesPreset(uint supplies)
        {
            supplies = Math.Min(40u, supplies);
            int lower = (int)supplies / 10;
            int upper = Math.Min(lower + 1, 4);
            uint fraction = supplies % 10;
            int column = 0;
            for (var resource = Resource.Type.Fish; resource <= Resource.Type.Shield; ++resource)
            {
                if (!Resource.Goods.IsAvailable(resource)) continue;
                // Weighted in tenths. Round once, without biasing exact integers.
                uint tenths = SuppliesTemplates[lower, column] * (10 - fraction) +
                              SuppliesTemplates[upper, column] * fraction;
                state.Resources[resource] = (tenths + 5) / 10;
                ++column;
            }
        }

        internal Serf CallCivilian(Serf.Type type, bool specialistsExhausted = false)
        {
            if (!Serf.IsAvailable(type) || type >= Serf.Type.Generic)
                return null;

            // The stock caches one worker per type. Between simulation ticks
            // a second idle specialist takes precedence over retraining anyone.
            Serf FindIdleWorker(Serf.Type job) => GetStoredSerf(job) ??
                Game.Serfs.FirstOrDefault(s => s.SerfType == job && IsStoredSerf(s));

            var worker = specialistsExhausted ? null : FindIdleWorker(type);
            if (worker == null && AvailableWorkerCount > 0)
                worker = FindIdleWorker(Serf.Type.Generic);

            // Only a concrete civilian job may create a worker. Never replenish
            // the recruit pool, even momentarily across simulation updates.
            if (worker == null && !IsOutpost && Game.GetFlag(Flag)?.AcceptsSerfs() == true)
                worker = SpawnSerfGeneric();
            if (worker == null || !CallOutSerf(worker))
                return null;
            worker.SerfType = type;
            return worker;
        }

        // A harbour on an island without a castle or a warehouse has only the people that ships bring.
        internal bool IsOutpost => Game.SeaPlaces.Count != 0 &&
            Game.GetBuilding(Building)?.BuildingType == Wimpeltal.Building.Type.Harbour && Game.IsOutpost(Building);

        internal uint TrainingSets => SerfMode == Mode.In && (Game.SeaPlaces.Count == 0 ||
            Game.GetBuilding(Building)?.BuildingType != Wimpeltal.Building.Type.Harbour)
            ? Math.Min(Game.LocalStock(this, Resource.Type.Sword), Game.LocalStock(this, Resource.Type.Shield)) : 0;

        internal bool TrainKnightIfPossible()
        {
            if (TrainingSets == 0)
                return false;

            // A legacy stock may still have unassigned workers. New games need none.
            var recruit = GetStoredSerf(Serf.Type.Generic) ?? SpawnSerfGeneric();
            return recruit != null && PromoteSerfToKnight(recruit);
        }

        public bool PromoteSerfToKnight(Serf serf)
        {
            if (!IsStoredSerf(serf) || !SpecializeSerf(serf, Serf.Type.Knight0))
                return false;

            Game.AddKnight(serf);
            return true;
        }

        public Serf SpawnSerfGeneric()
        {
            var serf = Game.GetPlayer(Player).SpawnSerfGeneric();

            if (serf != null)
            {
                serf.InitGeneric(this);

                ++state.GenericCount;

                if (state.Serfs[Serf.Type.Generic] == 0)
                {
                    state.Serfs[Serf.Type.Generic] = serf.Index;
                }
            }

            return serf;
        }

        public bool SpecializeSerf(Serf serf, Serf.Type type)
        {
            if (serf.SerfType != Serf.Type.Generic || SerfPotentialCount(type) == 0)
            {
                return false;
            }

            // Don't make another specialist while one is waiting in the stock.
            // Knights are the exception: new knights must be made even when some
            // are in the stock (the slot only refers to one idle serf of the type).
            if (state.Serfs[type] != 0 &&
                (type < Serf.Type.Knight0 || type > Serf.Type.Knight4))
            {
                return false;
            }

            if (state.Serfs[Serf.Type.Generic] == serf.Index)
            {
                state.Serfs[Serf.Type.Generic] = 0;
            }

            --state.GenericCount;

            if (type == Serf.Type.Knight0)
            {
                PopResource(Resource.Type.Sword);
                PopResource(Resource.Type.Shield);
            }

            serf.SerfType = type;

            state.Serfs[type] = serf.Index;

            return true;
        }

        public Serf SpecializeAvailableWorker(Serf.Type type)
        {
            var serf = GetStoredSerf(Serf.Type.Generic);
            return serf != null && SpecializeSerf(serf, type) ? serf : null;
        }

        public uint SerfPotentialCount(Serf.Type type)
        {
            if (!Serf.IsAvailable(type) || type is Serf.Type.Generic or > Serf.Type.Knight0) return 0;
            uint count = state.GenericCount;
            return type switch
            {
                Serf.Type.Knight0 => Math.Min(count, Math.Min(Game.LocalStock(this, Resource.Type.Sword), Game.LocalStock(this, Resource.Type.Shield))),
                _ => count
            };
        }

        public void SerfIdleInStock(Serf serf)
        {
            if (serf.SerfType == Serf.Type.None)
                throw new WimpeltalException(ErrorSystemType.Serf, $"Null-serf used in {nameof(SerfIdleInStock)}.");

            state.Serfs[serf.SerfType] = serf.Index;
        }

        // The store names one idle knight per rank. When he leaves, the next one steps
        // forward at once: several posts asking on the same tick all get the best rank.
        internal void OfferNextKnight(Serf.Type rank)
        {
            if (Game.RulesV39 && Game.NextStoredKnight(this, rank) is { } next) SerfIdleInStock(next);
        }

        public void KnightTraining(Serf serf, int probability)
        {
            var oldType = serf.SerfType;

            if (oldType == Serf.Type.None)
                throw new WimpeltalException(ErrorSystemType.Serf, $"Null-serf used in {nameof(KnightTraining)}.");

            if (serf.TrainKnight(probability))
            {
                state.Serfs[oldType] = 0;
                if (Game.RulesV47) OfferNextKnight(oldType);
            }

            SerfIdleInStock(serf);
        }

        public void ReadFrom(SaveReaderBinary reader)
        {
            Player = reader.ReadByte();  // 0
            state.ResourceDirection = reader.ReadByte();  // 1
            state.Flag = reader.ReadWord(); // 2
            state.Building = reader.ReadWord(); // 4

            for (int j = 0; j < 26; ++j)
            {
                state.Resources[(Resource.Type)j] = reader.ReadWord(); // 6 + 2*j
            }

            for (int j = 0; j < 2; ++j)
            {
                state.OutQueue[j].Type = (Resource.Type)(reader.ReadByte() - 1); // 58 + j
            }

            for (int j = 0; j < 2; ++j)
            {
                state.OutQueue[j].Destination = reader.ReadWord(); // 60 + 2*j
            }

            state.GenericCount = reader.ReadWord(); // 64

            for (int j = 0; j < 27; ++j)
            {
                state.Serfs[(Serf.Type)j] = reader.ReadWord(); // 66 + 2*j
            }
        }

        public void ReadFrom(SaveReaderText reader)
        {
            bowReserve = reader.HasValue("bow.reserve") ? Math.Min(50000u, reader.Value("bow.reserve").ReadUInt()) : 0;
            arrowReserve = reader.HasValue("arrow.reserve") ? Math.Min(50000u, reader.Value("arrow.reserve").ReadUInt()) : 0;
            RestoreBlocked(reader.HasValue("blocked") ? reader.Value("blocked").ReadUInt() : 0);
            RestoreShared(reader.HasValue("shared_goods") ? reader.Value("shared_goods").ReadUInt() : 0);
            if (reader.HasValue("gate_trip"))
                RestoreGate(reader.Value("gate_trip").ReadUInt(), reader.Value("gate_porter").ReadUInt());
            state.QueueYielded = reader.HasValue("queue.yielded") && reader.Value("queue.yielded").ReadBool();
            state.Player = (byte)reader.Value("player").ReadUInt();
            state.ResourceDirection = (byte)reader.Value("res_dir").ReadUInt();
            state.Flag = (word)reader.Value("flag").ReadUInt();
            state.Building = (word)reader.Value("building").ReadUInt();

            for (int i = 0; i < 2; ++i)
            {
                state.OutQueue[i].Type = (Resource.Type)reader.Value("queue.type")[i].ReadInt();
                state.OutQueue[i].Destination = reader.Value("queue.dest")[i].ReadUInt();
            }

            state.GenericCount = reader.Value("generic_count").ReadUInt();

            // Older saves did not keep it.
            if (reader.HasValue("serfs_out"))
            {
                state.SerfsOut = reader.Value("serfs_out").ReadUInt();
            }

            if (reader.HasValue("exit_state"))
            {
                state.ExitState = (byte)reader.Value("exit_state").ReadUInt();
            }

            var resources = reader.Value("resources");
            for (int i = 0; i < Global.NUM_RESOURCE_TYPES && i < resources.Count; ++i)
                state.Resources[(Resource.Type)i] = resources[i].ReadUInt();
            for (int i = 0; i < Global.NUM_SERF_TYPES; ++i)
                state.Serfs[(Serf.Type)i] = reader.Value("serfs")[i].ReadUInt();
        }

        public void WriteTo(SaveWriterText writer)
        {
            writer.Value("player").Write(state.Player);
            if (bowReserve > 0) writer.Value("bow.reserve").Write(bowReserve);
            if (arrowReserve > 0) writer.Value("arrow.reserve").Write(arrowReserve);
            if (Blocked != 0) writer.Value("blocked").Write(Blocked);
            if (Shared != 0) writer.Value("shared_goods").Write(Shared);
            if (GateTrip != 0)
            {
                writer.Value("gate_trip").Write(GateTrip);
                writer.Value("gate_porter").Write(GatePorter);
            }
            if (state.QueueYielded) writer.Value("queue.yielded").Write(true);
            writer.Value("res_dir").Write(state.ResourceDirection);
            writer.Value("flag").Write(state.Flag);
            writer.Value("building").Write(state.Building);

            for (int i = 0; i < 2; ++i)
            {
                writer.Value("queue.type").Write((int)state.OutQueue[i].Type);
                writer.Value("queue.dest").Write(state.OutQueue[i].Destination);
            }

            writer.Value("generic_count").Write(state.GenericCount);
            writer.Value("serfs_out").Write(state.SerfsOut);
            writer.Value("exit_state").Write((uint)state.ExitState);

            for (int i = 0; i < Global.NUM_RESOURCE_TYPES; ++i)
                writer.Value("resources").Write(state.Resources[(Resource.Type)i]);
            for (int i = 0; i < Global.NUM_SERF_TYPES; ++i)
                writer.Value("serfs").Write(state.Serfs[(Serf.Type)i]);
        }


        #region IDisposable Support

        private bool disposed = false;

        protected virtual void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    for (int i = 0; i < 2 && state.OutQueue[i].Type != Resource.Type.None; ++i)
                    {
                        var resource = state.OutQueue[i].Type;
                        var destination = state.OutQueue[i].Destination;

                        Game.CancelTransportedResource(resource, destination);
                        Game.LoseResource(resource);
                    }

                    Game.AddGoldTotal(-(int)state.Resources[Resource.Type.GoldBar]);
                    Game.AddGoldTotal(-(int)state.Resources[Resource.Type.GoldOre]);
                }

                disposed = true;
            }
        }

        public void Dispose()
        {
            Dispose(true);
        }

        #endregion

    }
}
