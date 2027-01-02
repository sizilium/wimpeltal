/*
 * AIStateFindOre.cs - AI state to search for minerals and build mines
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

    // Find ore and build a mine there
    class AIStateFindMinerals : AIState
    {
        Map.Minerals mineralType = Map.Minerals.None;

        public AIStateFindMinerals(Map.Minerals mineralType)
            : base(AI.State.FindMinerals)
        {
            this.mineralType = mineralType;
        }

        protected override void ReadFrom(Game game, AI ai, string name, SaveReaderText reader)
        {
            base.ReadFrom(game, ai, name, reader);

            mineralType = reader.Value($"{name}.mineral_type").ReadEnum<Map.Minerals>();
        }

        public override void WriteTo(string name, SaveWriterText writer)
        {
            base.WriteTo(name, writer);

            writer.Value($"{name}.mineral_type").Write(mineralType);
        }

        internal static readonly Building.Type[] MineTypes = new Building.Type[4]
        {
            Building.Type.GoldMine,
            Building.Type.IronMine,
            Building.Type.CoalMine,
            Building.Type.StoneMine
        };

        bool CanBuildAtSpot(Game game, Player player, uint spot, int maxInArea = 1)
        {
            var mines = game.Map.FindInArea(spot, 4, FindMine, 1);
            var mine = MineTypes[(int)mineralType - 1];

            return mines.Count(mineIndex => game.GetBuilding((uint)mineIndex).BuildingType == mine) < maxInArea;
        }

        public override void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick)
        {
            if (mineralType == Map.Minerals.None)
            {
                Kill(ai);
                return;
            }

            bool Build(uint site, Building.Type type)
            {
                if (game.Project != null && !ai.CanLinkBuildingSite(site, type)) return false;
                if (!game.BuildBuilding(site, type, player)) return false;
                if (game.Project != null)
                    NextState = ai.CreateRandomDelayedState(AI.State.LinkBuilding, 0,
                        (5 - (int)playerInfo.Intelligence / 9) * 1000, site);
                return true;
            }

            uint spot = 0;
            int maxGeologists = ai.HardTimes ? 2 : 2 + (int)(ai.GameTime / ((45 - Misc.Max(ai.GoldFocus, ai.SteelFocus) * 5) * Global.TICKS_PER_MIN));
            var mineType = MineTypes[(int)mineralType - 1];
            // A delayed geologist order may no longer have the mine's materials.
            if (!ai.HasResourcesForBuilding(mineType) || !AIStateCheckNeededBuilding.CanStaff(game, player, mineType))
            {
                Kill(ai);
                return;
            }

            var largeSpots = game.AIMineralMemory.Get(mineralType, true)
                .Where(mineralSpot => game.Map.HasOwner(mineralSpot) && game.Map.GetOwner(mineralSpot) == player.Index).ToList();
            var smallSpots = game.AIMineralMemory.Get(mineralType, false)
                .Where(mineralSpot => game.Map.HasOwner(mineralSpot) && game.Map.GetOwner(mineralSpot) == player.Index && !largeSpots.Contains(mineralSpot)).ToList();
            bool considerSmallSpots = (ai.GameTime > 120 * Global.TICKS_PER_MIN + playerInfo.Intelligence * 30 * Global.TICKS_PER_MIN) || ai.StupidDecision();

            if (ai.HardTimes && ((smallSpots.Count > 0 && ai.GameTime >= 60 * Global.TICKS_PER_MIN) || (smallSpots.Count > 3 && ai.GameTime >= 35 * Global.TICKS_PER_MIN)))
                considerSmallSpots = true;

            // Without any mine of this type every spot is welcome. Without coal and iron
            // there are no new knights.
            bool noMine = player.GetTotalBuildingCount(mineType) == 0;

            if (noMine)
                considerSmallSpots = true;

            // Smart AIs know where the minerals are and build the mine at the best spot.
            if (ai.KnowsMinerals)
            {
                var bestSpot = FindBestMineSpot(ai, game, player, mineType, noMine ? 1u : 16u);

                if (bestSpot != Global.INVALID_MAPPOS && Build(bestSpot, mineType))
                {
                    Kill(ai);
                    return;
                }
            }

            while (true)
            {
                // look for memorized large spot
                if (largeSpots.Count > 0)
                {
                    int index = game.GetAIRandom().Next() % largeSpots.Count;
                    spot = largeSpots[index];

                    if (CanBuildAtSpot(game, player, spot, 1 + (int)ai.GameTime / (60 * Global.TICKS_PER_MIN)) && Build(spot, mineType))
                    {
                        Kill(ai);
                        return;
                    }

                    largeSpots.RemoveAt(index);
                }
                else if (considerSmallSpots && smallSpots.Count > 0)
                {
                    int index = game.GetAIRandom().Next() % smallSpots.Count;
                    spot = smallSpots[index];

                    if (CanBuildAtSpot(game, player, spot, 1 + (int)ai.GameTime / (60 * Global.TICKS_PER_MIN)) && Build(spot, mineType))
                    {
                        Kill(ai);
                        return;
                    }

                    smallSpots.RemoveAt(index);
                }
                else if (largeSpots.Count < 6)
                {
                    // A survey can start without an idle geologist. Count only active assignments.
                    int active = game.GetPlayerSerfs(player).Count(serf =>
                        serf.SerfType == Serf.Type.Geologist && serf.SerfState != Serf.State.IdleInStock);
                    bool atLimit = active >= Math.Min(maxGeologists, Game.MaxGeologists);
                    if (atLimit || !SendGeologist(ai, game, player))
                    {
                        Kill(ai);
                        ai.CreateRandomDelayedState(AI.State.FindMinerals, atLimit ? 30000 : 10000,
                            (120 - (int)playerInfo.Intelligence) * 2000, mineralType);
                        return;
                    }

                    break;
                }
            }

            Kill(ai);
        }

        MapPos FindBestMineSpot(AI ai, Game game, Player player, Building.Type mineType, uint minAmount)
        {
            var map = game.Map;
            var bestSpot = Global.INVALID_MAPPOS;
            uint bestAmount = minAmount - 1;
            var routes = game.Project == null ? null : ai.LinkRoutes(mineType);
            int maxMinesInArea = 1 + (int)ai.GameTime / (60 * Global.TICKS_PER_MIN);

            foreach (var spot in map.FindInTerritory(player.Index, (Map m, MapPos position) => new Map.FindData()
            {
                Success = FindMountain(m, position) && SeaStrategy.OnHomeIsle(player, position) && game.CanBuildBuilding(position, mineType, player),
                Data = position
            }).Cast<MapPos>())
            {
                uint amount = AI.GetMineralAmountForMine(map, spot, mineralType);

                if (amount > bestAmount && CanBuildAtSpot(game, player, spot, maxMinesInArea) &&
                    (routes == null || ai.CanLinkBuildingSite(spot, mineType, routes)))
                {
                    bestAmount = amount;
                    bestSpot = spot;
                }
            }

            return bestSpot;
        }

        int MineralsInArea(Map map, uint basePosition, int range, Map.Minerals mineral,
            Func<Map, uint, Map.FindData> searchFunc, int minDistance = 0)
        {
            return map.FindInArea(basePosition, range, searchFunc, minDistance)
                .Where(finding => ((KeyValuePair<Map.Minerals, uint>)finding).Key == mineral)
                .Select(finding => (int)((KeyValuePair<Map.Minerals, uint>)finding).Value).Sum();
        }

        bool FindMountain(Map map, MapPos position)
        {
            return (map.TypeUp(position) >= Map.Terrain.Tundra0 && map.TypeUp(position) <= Map.Terrain.Tundra2) ||
                   (map.TypeDown(position) >= Map.Terrain.Tundra0 && map.TypeDown(position) <= Map.Terrain.Tundra2);
        }

        Map.FindData FindMine(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.HasBuilding(position) && FindMountain(map, position),
                Data = map.GetObjectIndex(position)
            };
        }

        // TODO: With many military buildings, this will take quiet a while. Needs improvement.
        bool SendGeologist(AI ai, Game game, Player player)
        {
            var militaryBuildings = game.GetPlayerBuildings(player).Where(building => building.IsMilitary());

            List<uint> possibleSpots = new List<uint>();

            // Sample unmarked mountains where this player could use the discovery.
            foreach (var building in militaryBuildings)
            {
                var position = game.Map.FindSpotNear(building.Position, 9, (map, site) =>
                    game.OwnsSurveyStart(player.Index, site) &&
                    FindMountain(map, site) && game.CanSurvey(site), game.GetAIRandom(), 1);

                if (position != Global.INVALID_MAPPOS && !possibleSpots.Contains(position))
                    possibleSpots.Add(position);
            }

            if (possibleSpots.Count == 0) // no mountains in territory
            {
                // we need to increase our territory
                if (player.GetIncompleteBuildingCount(Building.Type.Hut) == 0 &&
                    player.GetIncompleteBuildingCount(Building.Type.Tower) == 0 &&
                    player.GetIncompleteBuildingCount(Building.Type.Fortress) == 0 &&
                    !game.GetPlayerBuildings(player).Where(building => building.IsMilitary(false)).Any(b => !b.HasSerf) &&
                    // Mission switches (Mission.cs RivalRules): no expansion, or a cap on military buildings.
                    ai.CanBuildMilitaryBuilding(Building.Type.Hut) && ai.BelowMilitaryLimit)
                {
                    // build only if there are no military buildings in progress or
                    // military buildings that are not occupied yet
                    NextState = ai.CreateState(AI.State.BuildBuilding, Building.Type.Hut);
                }

                return false;
            }

            for (int i = 0; i < 10 && possibleSpots.Count > 0; ++i)
            {
                int index = game.GetAIRandom().Next() % possibleSpots.Count;
                if (game.SendGeologist(player, possibleSpots[index]))
                    return true;
                possibleSpots.RemoveAt(index);
            }
            return false;
        }
    }
}
