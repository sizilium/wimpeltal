/*
 * AIStateLinkDisconnectedFlags.cs - AI state for linking disconnected flags
 *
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

namespace Wimpeltal.AIStates
{
    using MapPos = UInt32;

    class AIStateLinkDisconnectedFlags : ResetableAIState
    {
        readonly Dictionary<Flag, int> connectTriesPerFlag = new Dictionary<Flag, int>();
        readonly Dictionary<Flag, int> linkingFailed = new Dictionary<Flag, int>();

        public AIStateLinkDisconnectedFlags()
            : base(AI.State.LinkDisconnectedFlags)
        {

        }

        protected override void ReadFrom(Game game, AI ai, string name, SaveReaderText reader)
        {
            base.ReadFrom(game, ai, name, reader);

            int numConnectTriesPerFlag = reader.Value($"{name}.connect_tries_per_flag.count").ReadInt();

            for (int i = 0; i < numConnectTriesPerFlag; ++i)
            {
                var flagIndex = reader.Value($"{name}.connect_tries_per_flag.flag{i}").ReadUInt();
                var tries = reader.Value($"{name}.connect_tries_per_flag.tries{i}").ReadInt();

                try
                {
                    var flag = game.GetFlag(flagIndex);

                    connectTriesPerFlag.Add(flag, tries);
                }
                catch
                {
                    // ignore
                }
            }

            int numLinkingFailed = reader.Value($"{name}.linking_failed.count").ReadInt();

            for (int i = 0; i < numLinkingFailed; ++i)
            {
                var flagIndex = reader.Value($"{name}.linking_failed.flag{i}").ReadUInt();
                var amount = reader.Value($"{name}.linking_failed.amount{i}").ReadInt();

                try
                {
                    var flag = game.GetFlag(flagIndex);

                    linkingFailed.Add(flag, amount);
                }
                catch
                {
                    // ignore
                }
            }

            // Linking is no longer done in a background thread so there are no pending links.
            reader.Value($"{name}.linking_count").ReadInt();
        }

        public override void WriteTo(string name, SaveWriterText writer)
        {
            base.WriteTo(name, writer);

            writer.Value($"{name}.connect_tries_per_flag.count").Write(connectTriesPerFlag.Count);
            int index = 0;

            foreach (var connectTries in connectTriesPerFlag.ToList())
            {
                writer.Value($"{name}.connect_tries_per_flag.flag{index}").Write(connectTries.Key.Index);
                writer.Value($"{name}.connect_tries_per_flag.tries{index}").Write(connectTries.Value);

                ++index;
            }

            writer.Value($"{name}.linking_failed.count").Write(linkingFailed.Count);
            index = 0;

            foreach (var linkFailed in linkingFailed.ToList())
            {
                writer.Value($"{name}.linking_failed.flag{index}").Write(linkFailed.Key.Index);
                writer.Value($"{name}.linking_failed.amount{index}").Write(linkFailed.Value);

                ++index;
            }

            writer.Value($"{name}.linking_count").Write(0);
        }

        public override void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick)
        {
            var flags = game.GetPlayerFlags(player);
            // tick is a delta. Keep the persisted 32-bit clock across wraparound.
            int now = unchecked((int)ai.GameTime);

            // check if memorized flags still exist
            // otherwise remove them
            var keys = connectTriesPerFlag.Keys.ToList();

            foreach (var key in keys)
            {
                try
                {
                    if (game.GetFlag(key.Index) != key || key.Player != player.Index)
                        connectTriesPerFlag.Remove(key);
                }
                catch (KeyNotFoundException)
                {
                    connectTriesPerFlag.Remove(key);
                }
            }

            keys = linkingFailed.Keys.ToList();

            foreach (var key in keys)
            {
                try
                {
                    if (game.GetFlag(key.Index) != key || key.Player != player.Index)
                        linkingFailed.Remove(key);
                }
                catch (KeyNotFoundException)
                {
                    linkingFailed.Remove(key);
                }
            }

            try
            {
                Flag candidate = null;
                uint longestWait = 0;
                foreach (var flag in flags)
                {
                    if (AIBridge.Pending(game, flag)) continue;
                    uint wait = uint.MaxValue;
                    if (linkingFailed.TryGetValue(flag, out int failedAt))
                    {
                        // Leave time for other flags, but retry even a previously
                        // isolated site as territory and the road network grow.
                        int minutes = connectTriesPerFlag.GetValueOrDefault(flag) >= 2 ? 6 : 2;
                        wait = unchecked((uint)(now - failedAt));
                        if (wait < minutes * Global.TICKS_PER_MIN)
                            continue;
                    }

                    if (flag.LandPaths == 0 || flag.FindNearestInventoryForSerf() == -1)
                    {
                        if (candidate == null || wait > longestWait)
                        {
                            candidate = flag;
                            longestWait = wait;
                            if (wait == uint.MaxValue) break;
                        }
                        continue;
                    }
                    linkingFailed.Remove(flag);
                    connectTriesPerFlag.Remove(flag);
                }

                if (candidate != null)
                {
                    LinkFlag(ai, candidate, 9, false, now);
                    if (linkingFailed.ContainsKey(candidate) && AIBridge.TrySupply(ai, game, player, candidate))
                        linkingFailed.Remove(candidate);
                    if (linkingFailed.ContainsKey(candidate))
                        connectTriesPerFlag[candidate] = connectTriesPerFlag.GetValueOrDefault(candidate) > 0 ? 2 : 1;
                    else
                        connectTriesPerFlag.Remove(candidate);
                    return;
                }

                if (AIBridge.TryShortcut(ai, game, player, flags)) return;

                // Resolve isolation first. With a full junction, look for a
                // shorter land route for actual deliveries before generic links.
                if (game.Project != null && playerInfo.Intelligence >= 18 &&
                    TryRelieveJunction(ai, game, player, flags)) return;

                foreach (var flag in flags)
                {
                    if (linkingFailed.ContainsKey(flag) || AIBridge.Pending(game, flag))
                        continue;

                    bool finishedLinking = false;

                    if (flag.HasBuilding)
                    {
                        var building = flag.Building;

                        // don't link flags of foresters and farms more than necessary as they need space for their work
                        if (building.BuildingType == Building.Type.Forester || building.BuildingType == Building.Type.Farm)
                            finishedLinking = true;
                    }

                    // TODO: maybe check later if there are foresters or farms around and stop linking in the area then

                    // we also check if the link is good
                    if (!finishedLinking)
                    {
                        var cycle = DirectionCycleCW.CreateDefault();
                        int pathCount = 0;
                        int shortestPath = int.MaxValue;

                        foreach (var direction in cycle)
                        {
                            if (flag.HasPath(direction))
                            {
                                ++pathCount;
                                if (shortestPath > 2)
                                    shortestPath = Math.Min(shortestPath, (int)flag.GetRoad(direction).Length);
                            }
                        }

                        if (pathCount < 6)
                        {
                            if (shortestPath > 2 + pathCount * 2)
                            {
                                LinkFlag(ai, flag, 2 + pathCount * 2, true, now);
                                return;
                            }
                            else
                            {
                                var nearbyFlags = game.Map.FindInArea(flag.Position, 4, FindFlag, 2);

                                if (nearbyFlags.Count > pathCount)
                                {
                                    LinkFlag(ai, game, flag, nearbyFlags, 4, true, now);
                                    return;
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                Kill(ai);
            }
        }

        // A direct road removes a transfer for future deliveries. Leave all
        // existing roads, queued loads and carrier assignments intact.
        internal static bool TryRelieveJunction(AI ai, Game game, Player player, IEnumerable<Flag> flags)
        {
            const int maxLength = 6;
            const int searchBudget = 6;
            var candidates = new List<(Flag From, Flag To)>();
            foreach (var hub in flags)
            {
                if (hub.Player != player.Index || hub.HasEmptySlot()) continue;
                var neighbours = new List<Flag>(6);
                foreach (var dir in DirectionCycleCW.CreateDefault())
                    if (hub.HasPath(dir) && !hub.IsWaterPath(dir) &&
                        hub.GetOtherEndFlag(dir) is { } next && next.Player == player.Index)
                        neighbours.Add(next);

                foreach (var from in neighbours)
                {
                    if (from.ResourceCount == 0) continue;
                    for (int slot = 0; slot < Global.FLAG_MAX_RES_COUNT; slot++)
                    {
                        if (from.GetResourceAtSlot(slot) == Resource.Type.None) continue;
                        uint dest = from.GetResourceDestinationAtSlot(slot);
                        if (dest == 0) continue;
                        var to = neighbours.Find(f => f.Index == dest);
                        if (to == null || to == from || from.HasDirectConnectionTo(to) ||
                            game.Map.Distance(from.Position, to.Position) > maxLength ||
                            ai.WasRoadDemolished(from.Position, to.Position)) continue;
                        if (!candidates.Contains((from, to)) && !candidates.Contains((to, from)))
                            candidates.Add((from, to));
                    }
                }
            }
            // Rotate the window so that a few blocked sites cannot starve the
            // rest of the network. Use simulation time, including after a load.
            int first = candidates.Count > searchBudget ? (int)(game.GameTime / 60 % candidates.Count) : 0;
            for (int i = 0; i < Math.Min(searchBudget, candidates.Count); ++i)
            {
                var (from, to) = candidates[(first + i) % candidates.Count];
                var road = Pathfinder.FindShortestPath(game.Map, from.Position, to.Position,
                    maxLength: maxLength, landOnly: true);
                if (road.Valid && game.BuildRoad(road, player)) return true;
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

        // Note: Linking builds flags and roads. This must not be done in a background thread
        // as it would change the game state while the game is updated (e.g. a flag would
        // already have a path but no other end flag yet).
        void LinkFlag(AI ai, Game game, Flag flag, List<object> nearbyFlags, int maxLength, bool allowWater, int tick)
        {
            foreach (var nearbyFlag in nearbyFlags)
            {
                if (Pathfinder.FindShortestRoad(game.Map, flag, game.GetFlagAtPosition((uint)nearbyFlag), out uint cost) == null ||
                    cost >= 1500u)
                {
                    // LinkFlag already evaluates all destinations in range.
                    LinkFlag(ai, flag, maxLength, allowWater, tick);
                    break;
                }
            }
        }

        void LinkFlag(AI ai, Flag flag, int maxLength, bool allowWater, int tick)
        {
            if (!ai.LinkFlag(flag, maxLength, allowWater))
                linkingFailed[flag] = tick;
            else
                linkingFailed.Remove(flag);
        }
    }
}
