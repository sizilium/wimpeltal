/*
 * AIStateBuildBuilding.cs - AI state for building a building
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
using System.Threading.Tasks;

namespace Wimpeltal.AIStates
{
    using MapPos = UInt32;

    // TODO: If we don't have enough materials, we should switch to a state where we increase our material production
    //       or increase the plank amount for constructions.
    // TODO: The ai should prefer large buildings in large spots (especially at the beginning). Otherwise there might
    //       be no room for large buildings when one is needed.
    // Avoid placing exposed civilian buildings near hostile borders.
    // TODO: Avoid building too much buildings near foresters/farms if possible.
    class AIStateBuildBuilding : AIState
    {
        Building.Type type = Building.Type.None;
        uint builtPosition = Global.INVALID_MAPPOS;
        int tries = 0;
        AI ai = null;
        Game game = null;
        Player player = null;
        PlayerInfo playerInfo = null;
        Random searchRandom;
        Task<MapPos> searchTask;

        public AIStateBuildBuilding(Building.Type buildingType)
            : base(AI.State.BuildBuilding)
        {
            if (buildingType >= Building.Type.StoneMine && buildingType <= Building.Type.GoldMine)
                throw new WimpeltalException(ErrorSystemType.AI, "Mines are handled by AIStateFindMinerals");

            type = buildingType;
        }

        protected override void ReadFrom(Game game, AI ai, string name, SaveReaderText reader)
        {
            base.ReadFrom(game, ai, name, reader);

            type = reader.Value($"{name}.building_type").ReadBuilding();
            builtPosition = reader.Value($"{name}.built_position").ReadUInt();
        }

        public override void WriteTo(string name, SaveWriterText writer)
        {
            base.WriteTo(name, writer);

            writer.Value($"{name}.building_type").Write(type);
            var position = searchTask?.IsCompletedSuccessfully == true ? searchTask.Result : builtPosition;
            writer.Value($"{name}.built_position").Write(position);
        }

        MapPos Search()
        {
            if (type == game.SiegeBuilding && tries == 0 && game.PlanSiegeBuilding(player))
            {
                var site = game.SiegeBuildingSite(ai, player);
                if (site != Global.INVALID_MAPPOS) return site;
            }

            if (type is Building.Type.Merchant or Building.Type.Bowyer)
                return FindMonumentSite(ai, game, player, type, Global.INVALID_MAPPOS, tries);

            // The first suitable watch serves the river objective as well as
            // the normal garrison count. Never reserve a disconnected outpost.
            if (game.MissionLevel == 14 && game.MissionRiver.Length > 0 &&
                type is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress &&
                !SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Any(b => !b.IsBurning && b.IsMilitary(false) && game.GuardsRiver(b.Position)))
            {
                for (uint i = 1; i < 37; ++i)
                foreach (uint water in game.MissionRiver)
                {
                    uint site = game.Map.PositionAddSpirally(water, i);
                    if (game.CanBuildBuilding(site, type, player) &&
                        !game.Map.HasAnyInArea(site, 3, FindMilitary, 1) &&
                        ai.CanLinkFlag(game.Map.MoveDownRight(site))) return site;
                }
            }

            MapPos position;
            if (!IsEssentialBuilding(game, player) && !IsResourceNeedingBuilding && ai.StupidDecision(searchRandom))
                position = FindRandomSpot(game, player, false);
            else
            {
                position = FindSpot(ai, game, player, (int)playerInfo.Intelligence);
                if (position == Global.INVALID_MAPPOS && !IsResourceNeedingBuilding &&
                    (!ai.HardTimes || type == Building.Type.Sawmill) &&
                    (tries > 5 + playerInfo.Intelligence / 5 || ai.StupidDecision(searchRandom)))
                    position = FindRandomSpot(game, player, true);
            }

            if (game.CanFoundMonument(player.Index, type))
                return FindMonumentSite(ai, game, player, type, position, tries);

            if (position == Global.INVALID_MAPPOS || !game.CanBuildBuilding(position, type, player))
                return Global.INVALID_MAPPOS;

            if (UsesHarvestSiteSearch(playerInfo.Intelligence))
                return ChooseHarvestSite(ai, game, player, position, playerInfo.Intelligence);

            if (type != Building.Type.Residence && !ai.CanLinkFlag(game.Map.MoveDownRight(position)))
                return Global.INVALID_MAPPOS;

            if ((type == Building.Type.Hut || type == Building.Type.Tower || type == Building.Type.Fortress) &&
                game.Map.HasAnyInArea(position, 3, FindMilitary, 1))
                return Global.INVALID_MAPPOS;

            return position;
        }

        // Keep the trade's preferred location if it can actually be supplied.
        // A mandatory arena cannot depend on two posts having spare trainees,
        // nor a palace on there already being a remote district needing a stock.
        internal static MapPos FindMonumentSite(AI ai, Game game, Player player, Building.Type type,
            MapPos proposed, int attempt)
        {
            var routes = ai.LinkRoutes(type);
            if (proposed != Global.INVALID_MAPPOS && game.CanBuildBuilding(proposed, type, player) &&
                ai.CanLinkBuildingSite(proposed, type, routes))
                return proposed;

            var map = game.Map;
            var anchor = player.CastlePosition;
            uint offset = 0;
            if (attempt > 0)
            {
                // Sample successive parts of a larger realm without scanning its
                // entire territory or retrying the same unreachable "best" site.
                var flags = game.GetPlayerFlags(player).Where(f => f.LandPaths > 0).ToArray();
                if (flags.Length > 0)
                {
                    int first = (attempt - 1) % flags.Length;
                    offset = (uint)((attempt - 1) / flags.Length) * 12;
                    for (int i = 0; i < Math.Min(7, flags.Length); ++i)
                    {
                        var flag = flags[(first + i) % flags.Length];
                        if (routes.Cost(flag) == uint.MaxValue) continue;
                        anchor = flag.Position;
                        break;
                    }
                }
            }
            if (anchor == Global.INVALID_MAPPOS) return Global.INVALID_MAPPOS;
            // Spiral rings 1–8. Test cheaper map constraints before route searches.
            int checkedRoads = 0;
            for (uint i = 1; i <= 3 * 8 * 9; ++i)
            {
                var site = map.PositionAddSpirally(anchor, 1 + (offset + i - 1) % (3 * 8 * 9));
                if (!game.CanBuildBuilding(site, type, player)) continue;
                if (ai.CanLinkBuildingSite(site, type, routes)) return site;
                if (++checkedRoads == 12) break;
            }
            return Global.INVALID_MAPPOS;
        }

        public override void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick)
        {
            // Discard obsolete workshop orders restored from older games.
            if (!game.BuildingAvailableTo(type, player) ||
                (type == Building.Type.Merchant && !CoopStrategy.PlanPost(game, player, (int)playerInfo.Intelligence)))
            {
                Kill(ai);
                return;
            }
            if (searchTask != null)
            {
                if (!searchTask.IsCompleted)
                    return;

                // Only the simulation thread consumes results or changes the AI state stack.
                if (searchTask.IsCompletedSuccessfully)
                    builtPosition = searchTask.Result;
                else if (searchTask.Exception is AggregateException error)
                    Log.Error.Write(ErrorSystemType.AI, $"Building site search for {type} failed: {error.GetBaseException()}");
                searchTask = null;

                if (builtPosition == Global.INVALID_MAPPOS && ++tries > 10 + playerInfo.Intelligence / 5)
                {
                    Kill(ai);
                    return;
                }
            }

            if (builtPosition != Global.INVALID_MAPPOS)
            {
                if ((UsesHarvestSiteSearch(playerInfo.Intelligence) || type is Building.Type.Stonecutter or Building.Type.TrainingArena or Building.Type.Merchant or Building.Type.Bowyer ||
                     game.CanFoundMonument(player.Index, type)) &&
                    (!game.CanBuildBuilding(builtPosition, type, player) ||
                     (type == Building.Type.Stonecutter && HarvestScore(game.Map, builtPosition) == 0) ||
                     !ai.CanLinkBuildingSite(builtPosition, type)))
                {
                    builtPosition = Global.INVALID_MAPPOS;
                    if (++tries > 10 + playerInfo.Intelligence / 5)
                        Kill(ai);
                    return;
                }

                // Mission switches hold when the building is placed, whatever decided it
                // (R3-Core item 1: in hard times a hut was ordered without asking the limit).
                if ((type is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress) &&
                    (!ai.CanExpand || !ai.BelowMilitaryLimit))
                {
                    Kill(ai);
                    return;
                }

                if (type == Building.Type.TrainingArena &&
                    !AIStateCheckNeededBuilding.CanPlanArena(ai, game, player))
                {
                    Kill(ai);
                    return;
                }

                // Recheck costly industry after a delayed search. In hard times
                // early huts and food producers can still queue ahead of supply.
                bool industry = type is Building.Type.SteelSmelter or Building.Type.GoldSmelter or Building.Type.WeaponSmith;
                if ((!industry || ai.HasResourcesForBuilding(type)) && SeaStrategy.OnHomeIsle(player, builtPosition) && game.BuildBuilding(builtPosition, type, player))
                {
                    NextState = ai.CreateRandomDelayedState(AI.State.LinkBuilding, 0, (5 - (int)playerInfo.Intelligence / 9) * 1000, builtPosition);
                }

                Kill(ai);

                return;
            }

            this.ai = ai;
            this.game = game;
            this.player = player;
            this.playerInfo = playerInfo;
            searchRandom = new Random(game.AIRandomInt(), game.AIRandomInt(), (ushort)(game.AIRandomInt() | 1));
            if (game.RunAiSearchInline)
            {
                // Make the result ready for the next AI update regardless of host timing.
                // Consume it through the same validation and retry path as a background search.
                try
                {
                    searchTask = Task.FromResult(Search());
                }
                catch (Exception error)
                {
                    searchTask = Task.FromException<MapPos>(error);
                }
            }
            else
                searchTask = Task.Run(Search);
        }

        bool IsEssentialBuilding(Game game, Player player)
        {
            switch (type)
            {
                case Building.Type.Lumberjack:
                case Building.Type.Stonecutter:
                case Building.Type.Sawmill:
                    return player.GetTotalBuildingCount(type) == 0;
                default:
                    return false;
            }
        }

        bool IsResourceNeedingBuilding
        {
            get
            {
                switch (type)
                {
                    // These buildings have specific site requirements.
                    case Building.Type.TrainingArena:
                    // Note that mines are not handled by this AI state.
                    case Building.Type.Fisher:
                    case Building.Type.Lumberjack:
                    case Building.Type.Stonecutter:
                    case Building.Type.Residence:
                        return true;
                    default:
                        return false;
                }
            }
        }

        // An opponent starting further inland also needs a chance to reach
        // the objective. Only steer a normal expansion if it gains ground.
        MapPos? FindRiverApproach()
        {
            var map = game.Map;
            int Distance(uint p) => game.MissionRiver.Min(w => map.Distance(p, w));
            if (game.MissionLevel == 6 && game.MissionRiver.Any(p => map.GetOwner(p) == player.Index)) return null;
            uint anchor = player.CastlePosition;
            int best = Distance(anchor);
            foreach (var b in SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)))
            {
                if (!b.IsMilitary(false) || b.IsBurning) continue;
                int distance = Distance(b.Position);
                if (distance <= 3) return null;
                if (distance < best) { anchor = b.Position; best = distance; }
            }
            if (best <= 3) return null;
            MapPos? site = null;
            for (uint i = 37; i < 169; ++i)
            {
                uint p = map.PositionAddSpirally(anchor, i);
                if (map.GetOwner(p) != player.Index) continue;
                int distance = Distance(p);
                if (distance >= best || !game.CanBuildBuilding(p, type, player) ||
                    map.HasAnyInArea(p, 3, FindMilitary, 1) || !ai.CanLinkFlag(map.MoveDownRight(p))) continue;
                site = p;
                best = distance;
            }
            return site;
        }

        uint FindRandomSpot(Game game, Player player, bool checkCanBuild)
        {
            var spot = game.Map.GetRandomCoordinate(searchRandom);

            if (checkCanBuild)
            {
                int tries = 0;

                while (!game.CanBuildBuilding(spot, type, player))
                {
                    if (++tries > 20)
                    {
                        spot = FindSpotNearBuilding(game, player, Building.Type.Hut);

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindSpotNearBuilding(game, player, Building.Type.Tower);

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindSpotNearBuilding(game, player, Building.Type.Fortress);

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindSpotNearBuilding(game, player, Building.Type.Castle);

                        return spot;
                    }

                    spot = game.Map.GetRandomCoordinate(searchRandom);
                }
            }

            return spot;
        }

        uint FindSpot(AI ai, Game game, Player player, int intelligence)
        {
            // TODO: Fishers and mines should prefer richer deposits.

            switch (type)
            {
                case Building.Type.TrainingArena:
                {
                    var posts = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(b => b.HasTrainingReserve)
                        .OrderBy(b => game.Map.Distance(b.Position, player.CastlePosition)).Take(6).ToArray();
                    if (posts.Length < 2) return Global.INVALID_MAPPOS;
                    var anchor = posts[tries % posts.Length];
                    int Rate(Map map, uint spot)
                    {
                        int first = int.MaxValue, second = int.MaxValue;
                        foreach (var post in posts)
                        {
                            int distance = map.Distance(post.Position, spot);
                            if (distance < first) { second = first; first = distance; }
                            else if (distance < second) second = distance;
                        }
                        return first + 2 * second + map.Distance(player.CastlePosition, spot);
                    }
                    return game.Map.FindSpotNear(anchor.Position, 8,
                        (_, pos) => game.CanBuildBuilding(pos, type, player), Rate, 2);
                }
                case Building.Type.Brewery:
                    return FindSpotNearBuilding(game, player, Building.Type.Farm, 2);
                case Building.Type.Tavern:
                    return FindSpotNearBuilding(game, player, Building.Type.Brewery, 2);
                case Building.Type.Baker:
                    return FindSpotNearBuilding(game, player, Building.Type.Mill, 2);
                case Building.Type.Butcher:
                    return FindSpotNearBuilding(game, player, Building.Type.PigFarm, 1 + ai.FoodFocus);
                case Building.Type.Farm:
                    return FindSpotForFarm(game, player, intelligence, 1 + ai.FoodFocus);
                case Building.Type.Fisher:
                    if (ai.HardTimes)
                    {
                        // we need to find fish in territory or near territory
                        var spot = game.Map.FindFirstInTerritory(player.Index, FindFishInTerritory);

                        if (spot != null)
                            return FindSpotNear(game, player, (MapPos)spot, 3);

                        spot = game.Map.FindFirstInTerritory(player.Index, FindFishNearBorder);

                        if (spot != null)
                            return FindSpotNear(game, player, (MapPos)spot, 4);

                        return Global.INVALID_MAPPOS;
                    }
                    else
                        return FindSpotWithFish(game, player, intelligence,
                            game.RulesV55 && player.StrategyFace == PlayerFace.Kallina ? 2 : 1 + ai.FoodFocus);
                case Building.Type.Forester:
                    {
                        var spot = FindSpotNearBuilding(game, player, Building.Type.Lumberjack, 1 + ai.ConstructionMaterialFocus);

                        if (spot != Global.INVALID_MAPPOS)
                            return spot;
                        else
                            return FindSpotForForester(game, player, intelligence, 1 + ai.ConstructionMaterialFocus);
                    }
                case Building.Type.Hut:
                case Building.Type.Tower:
                case Building.Type.Fortress:
                    {
                        // Expanding to coal or iron has priority as without them no knights can be trained.
                        var missingMineral = ai.GetMissingMineral(game);

                        if (missingMineral != Map.Minerals.None && !ai.HasMineralInTerritory(game, missingMineral))
                        {
                            var spot = FindSpotTowardsMineral(ai, game, player, type, missingMineral);

                            if (spot != Global.INVALID_MAPPOS)
                                return spot;
                        }

                        if (game.MissionRiver.Length > 0 && game.MissionLevel is 6 or 14 && !ai.HardTimes &&
                            FindRiverApproach() is { } towardRiver) return towardRiver;

                        if (ai.HardTimes && type == Building.Type.Hut)
                        {
                            Func<Map, uint, bool> targetFunc = null;
                            int searchRange = 0;

                            if (player.GetTotalBuildingCount(Building.Type.Fisher) != 0 ||
                                game.Map.FindFirstInTerritory(player.Index, FindFishInTerritory) != null)
                            {
                                targetFunc = FindMountainOutsideTerritory;
                                searchRange = 32;
                            }
                            else
                            {
                                targetFunc = FindWater;
                                searchRange = 50; // this may take a while but we really need that fish!
                            }

                            var bestSpot = Global.INVALID_MAPPOS;
                            int bestDist = int.MaxValue;

                            Func<Map, MapPos, uint> costFunction = (Map map, MapPos position) =>
                            {
                                uint baseCost = (uint)map.FindInArea(position, 6, FindMilitary, 1).Count * 4;

                                if (!game.Map.HasOwner(position))
                                    return baseCost;

                                if (game.Map.GetOwner(position) == player.Index)
                                    return baseCost + 2u;

                                return baseCost + 10u;
                            };

                            Func<Map, MapPos, bool> checkSpotFunc = (Map map, MapPos position) =>
                            {
                                return game.CanBuildBuilding(position, type, player);
                            };

                            Func<Map, MapPos, int> rateSpotFunc = (Map map, MapPos position) =>
                            {
                                var militaryBuildings = map.FindInArea(position, 8, FindMilitary, 1);
                                int minDistance = int.MaxValue;

                                foreach (var building in militaryBuildings)
                                {
                                    int distance = map.Distance(position, (building as Building).Position);

                                    if (distance < minDistance)
                                        minDistance = distance;
                                }

                                return int.MaxValue - minDistance;
                            };

                            foreach (var building in SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(playerBuilding => playerBuilding.IsMilitary()))
                            {
                                var target = Pathfinder.FindNearestSpot(game.Map, building.Position, targetFunc, costFunction, searchRange);

                                if (target != Global.INVALID_MAPPOS)
                                {
                                    var spot = building.Position;

                                    for (int i = 0; i < 8; ++i)
                                        spot = game.Map.MoveTowards(spot, target);

                                    spot = game.Map.FindSpotNear(spot, 3, checkSpotFunc, rateSpotFunc);

                                    if (spot != Global.INVALID_MAPPOS && game.Map.Distance(building.Position, spot) < bestDist)
                                    {
                                        bestSpot = spot;
                                        bestDist = game.Map.Distance(building.Position, target);
                                    }
                                }
                            }

                            if (bestSpot != Global.INVALID_MAPPOS)
                            {
                                return bestSpot;
                            }

                            return FindSpotNearBorder(game, player, intelligence, 2);
                        }

                        int defendChance = 2 + (2 - (ai.ExpandFocus - ai.DefendFocus)) * 8; // 2, 10, 18, 26 or 34 %

                        if (searchRandom.Next() % 100 < defendChance)
                        {
                            var spot = Global.INVALID_MAPPOS;

                            if (ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.Stock, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.WeaponSmith, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.GoldSmelter, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.CoalMine, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.IronMine, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.GoldMine, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.SteelSmelter, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.Sawmill, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS && ai.Chance(10))
                                spot = FindSpotNearBuilding(game, player, Building.Type.Castle, 1 + ai.DefendFocus);

                            if (spot == Global.INVALID_MAPPOS)
                                spot = FindSpotNearBorder(game, player, intelligence, 1 + Math.Min(2, (ai.MilitaryFocus + ai.ExpandFocus + ai.DefendFocus) / 2));

                            return spot;
                        }
                        else
                            return FindSpotNearBorder(game, player, intelligence, 1 + Math.Min(2, (ai.MilitaryFocus + ai.ExpandFocus + ai.DefendFocus) / 2));
                    }
                case Building.Type.GoldSmelter:
                    {
                        var spot = FindSpotNearBuilding(game, player, Building.Type.GoldMine, 2 + ai.GoldFocus);

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindSpotNearBuilding(game, player, Building.Type.CoalMine, 2 + ai.GoldFocus);

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindSpotNearBuilding(game, player, Building.Type.Stock, 2 + ai.GoldFocus);
                        // Kumpy can process the castle's existing ore before
                        // the first mine or separate warehouse is in place.
                        if (spot == Global.INVALID_MAPPOS && game.RulesV55 && game.Project != null &&
                            player.Index != 0 && player.StrategyFace == PlayerFace.KumpyOnefinger &&
                            player.GetTotalBuildingCount(type) == 0 &&
                            AIStateCheckNeededBuilding.WantsEarlySmelter(player,
                                game.GetResourceAmountInInventories(player, Resource.Type.GoldOre),
                                game.GetResourceAmountInInventories(player, Resource.Type.Coal)))
                            spot = FindSpotNear(game, player, player.CastlePosition, 5);
                        return spot;
                    }
                case Building.Type.Lumberjack:
                    for (int i = 7; i >= 4; --i)
                    {
                        var spot = FindSpotWithTrees(game, player, intelligence, i, 1 + ai.ConstructionMaterialFocus);

                        if (spot != Global.INVALID_MAPPOS)
                            return spot;
                    }
                    return Global.INVALID_MAPPOS;
                case Building.Type.Mill:
                    return FindSpotNearBuilding(game, player, Building.Type.Farm, 1 + ai.FoodFocus);
                case Building.Type.PigFarm:
                    return FindSpotNearBuilding(game, player, Building.Type.Farm, 2 + ai.FoodFocus);
                case Building.Type.Sawmill:
                    return FindSpotNearBuilding(game, player, Building.Type.Lumberjack, 1 + Math.Min(1, ai.ConstructionMaterialFocus));
                case Building.Type.SteelSmelter:
                    {
                        var spot = FindSpotNearBuilding(game, player, Building.Type.IronMine, 2 + Math.Max(ai.SteelFocus, ai.MilitaryFocus));

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindSpotNearBuilding(game, player, Building.Type.CoalMine, 2 + Math.Max(ai.SteelFocus, ai.MilitaryFocus));

                        if (spot != Global.INVALID_MAPPOS)
                            return spot;
                        spot = FindSpotNearBuilding(game, player, Building.Type.WeaponSmith, 2 + Math.Max(ai.MilitaryFocus, ai.SteelFocus));

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindRandomSpot(game, player, true);

                        return spot;
                    }
                case Building.Type.Stock:
                    return FindSpotForStock(game, player, intelligence, 1 + ai.BuildingFocus);
                case Building.Type.Stonecutter:
                    {
                        var spot = FindSpotWithStones(game, player, intelligence, 1 + Math.Min(1, ai.ConstructionMaterialFocus / 2));

                        if (spot == Global.INVALID_MAPPOS && tries == 0 && player.GetTotalBuildingCount(type) == 0)
                            return FindFirstQuarrySite(ai, game, player);

                        if (spot != Global.INVALID_MAPPOS && BuildingsInArea(game.Map, spot, 7, Building.Type.Stonecutter, FindBuilding, 1) > 0)
                            spot = Global.INVALID_MAPPOS; // don't build two stonecutters near each other

                        return spot;
                    }
                case Building.Type.Residence:
                    return FindResidenceSite(game, player);
                case Building.Type.WeaponSmith:
                    {
                        var spot = FindSpotNearBuilding(game, player, Building.Type.SteelSmelter, 2 + ai.MilitaryFocus);

                        if (spot != Global.INVALID_MAPPOS)
                            return spot;
                        else
                            spot = FindSpotNearBuilding(game, player, Building.Type.Stock, 2 + ai.MilitaryFocus);

                        if (spot == Global.INVALID_MAPPOS)
                            spot = FindRandomSpot(game, player, true);

                        return spot;
                    }
                default:
                    return FindRandomSpot(game, player, true);
            }
        }

        uint FindResidenceSite(Game game, Player player)
        {
            const int castleBuffer = 8;
            var map = game.Map;
            var castle = game.GetPlayerBuildings(player, Building.Type.Castle).FirstOrDefault();
            var roads = AIStateCheckNeededBuilding.GetOverloadedCarriers(game, player)
                .OrderByDescending(candidate => candidate.Backlog)
                .Select(candidate => candidate.Endpoint)
                .Distinct();

            foreach (var flag in roads.Take(4))
            {
                var sites = map.FindInArea(flag.Position, 12, FindEmptySpot, 1)
                    .Select(position => (MapPos)position)
                    .Where(position => castle == null || map.Distance(castle.Position, position) >= castleBuffer)
                    .OrderBy(position => map.Distance(flag.Position, position));
                foreach (MapPos site in sites)
                {
                    if (!game.CanBuildBuilding(site, Building.Type.Residence, player))
                        continue;

                    MapPos flagPosition = map.MoveDownRight(site);
                    var existingFlag = game.GetFlagAtPosition(flagPosition);
                    if (existingFlag?.LandPaths > 0 || ai.CanLinkFlag(flagPosition))
                        return site;
                }
            }

            return Global.INVALID_MAPPOS;
        }

        uint FindSpotNear(Game game, Player player, MapPos position, int maxDistance)
        {
            var spots = game.Map.FindInArea(position, maxDistance, FindEmptySpot, 1);

            while (spots.Count > 0)
            {
                var spot = (MapPos)spots[searchRandom.Next() % spots.Count];

                if (game.CanBuildBuilding(spot, type, player))
                    return spot;

                spots.Remove(spot);
            }

            return Global.INVALID_MAPPOS;
        }

        bool UsesHarvestSiteSearch(uint intelligence) =>
            intelligence >= 20 && (type == Building.Type.Lumberjack || type == Building.Type.Stonecutter);

        internal MapPos ChooseHarvestSite(AI ai, Game game, Player player, MapPos proposed, uint intelligence)
        {
            if (!UsesHarvestSiteSearch(intelligence))
                return proposed;

            var map = game.Map;
            int originalScore = HarvestScore(map, proposed);
            // Compare sites within one, two or three steps of the already viable proposal.
            uint radius = Math.Min(intelligence / 10 - 1, 3u);
            var alternatives = new List<(MapPos Site, int Score)>();
            var competitors = game.GetPlayerBuildings(player, type).Select(b => b.Position)
                .Where(other => map.Distance(proposed, other) <= 7 + radius).ToArray();
            int localLimit = type == Building.Type.Stonecutter ? 1 : 1 + ai.ConstructionMaterialFocus;

            for (uint i = 1; i <= 3 * radius * (radius + 1); ++i)
            {
                MapPos site = map.PositionAddSpirally(proposed, i);
                if (!game.CanBuildBuilding(site, type, player) ||
                    competitors.Count(other => map.Distance(site, other) <= 7) >= localLimit)
                    continue;

                int score = HarvestScore(map, site);
                if (score > originalScore)
                    alternatives.Add((site, score));
            }

            var searches = ai.LinkRoutes(type);
            foreach (var alternative in alternatives.OrderByDescending(a => a.Score))
            {
                if (ai.CanLinkBuildingSite(alternative.Site, type, searches))
                    return alternative.Site;
            }

            return ai.CanLinkBuildingSite(proposed, type, searches) ? proposed : Global.INVALID_MAPPOS;
        }

        internal int HarvestScore(Map map, MapPos site)
        {
            // Workers leave from the flag. Limit detours to eight steps, the maximum
            // straight-line distance from the flag to a position sampled from the hut.
            const int maxWalkingSteps = 8;
            var flagPosition = map.MoveDownRight(site);
            var steps = new Dictionary<MapPos, int> { [flagPosition] = 0 };
            var pending = new Queue<MapPos>();
            pending.Enqueue(flagPosition);
            while (pending.TryDequeue(out var position))
            {
                int nextSteps = steps[position] + 1;
                if (nextSteps > maxWalkingSteps)
                    continue;

                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    var next = map.Move(position, direction);
                    if (next != site && !steps.ContainsKey(next) && !map.IsInWater(next) &&
                        Map.MapSpaceFromObject[(int)map.GetObject(next)] <= Map.Space.Semipassable)
                    {
                        steps.Add(next, nextSteps);
                        pending.Enqueue(next);
                    }
                }
            }

            int score = 0;
            var nearest = type == Building.Type.Stonecutter ? new Dictionary<MapPos, int>() : null;
            // Both workers sample spiral offsets 1..128 from their hut.
            for (uint i = 1; i <= 128; ++i)
            {
                var work = map.PositionAddSpirally(site, i);
                if (!steps.TryGetValue(work, out int walkingSteps))
                    continue;

                if (type == Building.Type.Lumberjack)
                {
                    if (map.GetObject(work) is >= Map.Object.Tree0 and <= Map.Object.Pine7)
                        score += maxWalkingSteps + 1 - walkingSteps;
                    continue;
                }

                // Several accessible work tiles may lead to the same rock.
                for (var direction = Direction.Right; direction <= Direction.Up; ++direction)
                {
                    var stone = map.Move(work, direction);
                    if (map.CanCutStoneFrom(stone, work, site) &&
                        (!nearest.TryGetValue(stone, out int previous) || walkingSteps < previous))
                        nearest[stone] = walkingSteps;
                }
            }
            if (nearest != null)
                foreach (var (stone, distance) in nearest)
                    score += Map.StonesLeft(map.GetObject(stone)) * (maxWalkingSteps + 1 - distance);
            return score;
        }

        uint FindSpotNearBuilding(Game game, Player player, Building.Type buildingType, int maxInArea = int.MaxValue)
        {
            var buildings = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(building => building.BuildingType == buildingType).ToList();

            while (buildings.Count > 0)
            {
                var randomBuilding = buildings[searchRandom.Next() % buildings.Count];

                if (CheckMaxInAreaOk(game.Map, randomBuilding.Position, 6, buildingType, maxInArea))
                    return FindSpotNear(game, player, randomBuilding.Position, 4);

                buildings.Remove(randomBuilding);
            }

            return Global.INVALID_MAPPOS;
        }

        uint FindSpotForForester(Game game, Player player, int intelligence, int maxInArea = int.MaxValue)
        {
            for (int i = 0; i < 5; ++i) // Try 5 random base buildings
            {
                var basePosition = FindSpotNearBuilding(game, player, Building.Type.Hut);

                if (!CheckMaxInAreaOk(game.Map, basePosition, 7, Building.Type.Farm, 1))
                    continue;

                if (!CheckMaxInAreaOk(game.Map, basePosition, 7, Building.Type.Forester, maxInArea))
                    continue;

                if (game.Map.FindInArea(basePosition, 5, FindEmptySpot, 1).Count > 6)
                    return basePosition;
            }

            return Global.INVALID_MAPPOS;
        }

        uint FindSpotForFarm(Game game, Player player, int intelligence, int maxInArea = int.MaxValue)
        {
            for (int i = 0; i < 20; ++i) // Try 20 random base buildings
            {
                var basePosition = FindSpotNearBuilding(game, player, Building.Type.Hut);

                if (!CheckMaxInAreaOk(game.Map, basePosition, 7, Building.Type.Forester, 1))
                    continue;

                if (!CheckMaxInAreaOk(game.Map, basePosition, 7, Building.Type.Farm, maxInArea))
                    continue;

                if (game.Map.FindInArea(basePosition, 5, FindEmptySpot, 1).Count > 11 - i / 3)
                    return basePosition;
            }

            return Global.INVALID_MAPPOS;
        }

        uint FindSpotWithFish(Game game, Player player, int intelligence, int maxInArea = int.MaxValue)
        {
            // search for fish near castle, fishers and military buildings
            var buildings = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(building =>
                building.BuildingType == Building.Type.Castle ||
                building.BuildingType == Building.Type.Fisher ||
                building.BuildingType == Building.Type.Hut ||
                building.BuildingType == Building.Type.Tower ||
                building.BuildingType == Building.Type.Fortress
            ).ToList();

            while (buildings.Count > 0)
            {
                var randomBuilding = buildings[searchRandom.Next() % buildings.Count];

                if (CheckMaxInAreaOk(game.Map, randomBuilding.Position, 7, Building.Type.Fisher, maxInArea))
                {
                    if (AmountInArea(game.Map, randomBuilding.Position, 8, CountFish, FindFish) > 0)
                    {
                        Func<Map, uint, bool> findShore = (Map map, MapPos position) =>
                        {
                            return map.GetObject(position) == Map.Object.None &&
                                map.Paths(position) == 0 &&
                                ((map.TypeDown(position) <= Map.Terrain.Water3 &&
                                  map.TypeUp(map.MoveUpLeft(position)) >= Map.Terrain.Grass0) ||
                                 (map.TypeDown(map.MoveLeft(position)) <= Map.Terrain.Water3 &&
                                  map.TypeUp(map.MoveUp(position)) >= Map.Terrain.Grass0));
                        };

                        var spot = game.Map.FindSpotNear(randomBuilding.Position, 8, findShore, searchRandom, 1);
                        // Fish but no free shore: no search from an invalid position.
                        if (spot == Global.INVALID_MAPPOS && game.RulesV55) return spot;

                        return FindSpotNear(game, player, spot, 4);
                    }
                }

                buildings.Remove(randomBuilding);
            }

            return Global.INVALID_MAPPOS;
        }

        uint FindSpotWithTrees(Game game, Player player, int intelligence, int minTrees = 6, int maxInArea = int.MaxValue)
        {
            // search for trees near castle, lumberjacks, foresters and military buildings
            var buildings = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(playerBuilding =>
                playerBuilding.BuildingType == Building.Type.Castle ||
                playerBuilding.BuildingType == Building.Type.Forester ||
                playerBuilding.BuildingType == Building.Type.Lumberjack ||
                playerBuilding.BuildingType == Building.Type.Hut ||
                playerBuilding.BuildingType == Building.Type.Tower ||
                playerBuilding.BuildingType == Building.Type.Fortress
            ).ToList();

            while (buildings.Count > 0)
            {
                var randomBuilding = buildings[searchRandom.Next() % buildings.Count];

                if (CheckMaxInAreaOk(game.Map, randomBuilding.Position, 7, Building.Type.Lumberjack, maxInArea))
                {
                    if (AmountInArea(game.Map, randomBuilding.Position, 6, CountMapObjects, FindTree) >= minTrees)
                    {
                        Func<Map, uint, bool> findTree = (Map map, MapPos position) =>
                        {
                            return FindTree(map, position).Success;
                        };

                        var spot = game.Map.FindSpotNear(randomBuilding.Position, 8, findTree, searchRandom, 1);

                        int maxDistance = 3;

                        if (!game.Map.HasOwner(spot) || game.Map.GetOwner(spot) != player.Index)
                            maxDistance = 6;

                        return FindSpotNear(game, player, spot, maxDistance);
                    }
                }

                buildings.Remove(randomBuilding);
            }

            return Global.INVALID_MAPPOS;
        }

        // The rock may lie outside the settlement. It is the hut that needs owned
        // land and a road, and the worker starts at its flag, not at the castle.
        internal MapPos FindFirstQuarrySite(AI ai, Game game, Player player)
        {
            var map = game.Map;
            var routes = ai.LinkRoutes(Building.Type.Stonecutter);
            foreach (var building in SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)))
            {
                if (!building.IsMilitary() || building.IsBurning)
                    continue;

                for (uint i = 1; i < PositionsInRadius8; i++)
                {
                    var site = map.PositionAddSpirally(building.Position, i);
                    if (game.CanBuildBuilding(site, Building.Type.Stonecutter, player) &&
                        map.HasAnyInArea(site, 6, FindStone, 1) &&
                        HarvestScore(map, site) > 0 &&
                        ai.CanLinkBuildingSite(site, Building.Type.Stonecutter, routes))
                        return site;
                }
            }
            return Global.INVALID_MAPPOS;
        }

        uint FindSpotWithStones(Game game, Player player, int intelligence, int maxInArea = int.MaxValue)
        {
            // search for stones near castle, stonecutters and military buildings
            var buildings = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(building =>
                building.BuildingType == Building.Type.Castle ||
                building.BuildingType == Building.Type.Stonecutter ||
                building.BuildingType == Building.Type.Hut ||
                building.BuildingType == Building.Type.Tower ||
                building.BuildingType == Building.Type.Fortress
            ).ToList();

            while (buildings.Count > 0)
            {
                var randomBuilding = buildings[searchRandom.Next() % buildings.Count];

                if (CheckMaxInAreaOk(game.Map, randomBuilding.Position, 7, Building.Type.Stonecutter, maxInArea))
                {
                    if (AmountInArea(game.Map, randomBuilding.Position, 6, CountMapObjects, FindStone) > 0)
                    {
                        Func<Map, uint, bool> findStone = (Map map, MapPos position) =>
                        {
                            return FindStone(map, position).Success;
                        };

                        var spot = game.Map.FindSpotNear(randomBuilding.Position, 8, findStone, searchRandom, 1);

                        return FindSpotNear(game, player, spot, 3);
                    }
                }

                buildings.Remove(randomBuilding);
            }

            return Global.INVALID_MAPPOS;
        }

        // Number of positions within a distance of 8 and 9 (see Map.PositionAddSpirally).
        const uint PositionsInRadius8 = 217;
        const uint PositionsInRadius9 = 271;
        // A new military building should at least gain this many positions without owner.
        const int MinLandGainForMilitaryBuilding = 10;

        static int CountPositionsWithoutOwner(Map map, MapPos position, uint positionCount)
        {
            int count = 0;

            for (uint i = 0; i < positionCount; ++i)
            {
                if (!map.HasOwner(map.PositionAddSpirally(position, i)))
                    ++count;
            }

            return count;
        }

        // Finds a spot for a military building which gains as much land as possible.
        // Instead of checking the whole border, only the area around the military buildings
        // with the most land without owner nearby is checked. These are the buildings at
        // the part of the border where the territory can still grow.
        uint FindSpotNearBorder(Game game, Player player, int intelligence, int maxInArea = int.MaxValue)
        {
            var map = game.Map;
            var baseBuildings = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player))
                .Where(building => building.IsMilitary())
                .Select(building => new { Building = building, FreeLand = CountPositionsWithoutOwner(map, building.Position, PositionsInRadius9) })
                .Where(entry => entry.FreeLand >= MinLandGainForMilitaryBuilding)
                .OrderByDescending(entry => entry.FreeLand)
                .Take(3)
                .ToList();

            if (baseBuildings.Count != 0)
            {
                var baseBuilding = baseBuildings[searchRandom.Next() % baseBuildings.Count].Building;

                bool CheckSpot(Map map, MapPos position) =>
                    game.CanBuildBuilding(position, type, player) && !map.HasAnyInArea(position, 3, FindMilitary, 1);

                // Lower is better, so the land gain is negated.
                int RateSpot(Map map, MapPos position) =>
                    -CountPositionsWithoutOwner(map, position, PositionsInRadius8);

                var spot = map.FindSpotNear(baseBuilding.Position, 9, CheckSpot, RateSpot);

                if (spot != Global.INVALID_MAPPOS && CountPositionsWithoutOwner(map, spot, PositionsInRadius8) >= MinLandGainForMilitaryBuilding)
                    return spot;
            }

            // The territory can't grow anymore (e.g. it is surrounded by enemies).
            return FindSpotNearOtherMilitaryBuildings(game, player, intelligence, maxInArea);
        }

        uint FindSpotNearOtherMilitaryBuildings(Game game, Player player, int intelligence, int maxInArea = int.MaxValue)
        {
            var militaryBuildings = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(building => building.IsMilitary());
            var possibleBaseBuildings = new List<Building>();
            Building bestBaseBuilding = null;

            foreach (var militaryBuilding in militaryBuildings)
            {
                int numMilitaryBuildingsInArea = MilitaryBuildingsInArea(game.Map, militaryBuilding.Position, 9, 1, false);

                if (numMilitaryBuildingsInArea == 0)
                {
                    bestBaseBuilding = militaryBuilding;
                    break;
                }

                if (numMilitaryBuildingsInArea == 1)
                    possibleBaseBuildings.Add(militaryBuilding);
            }

            if (bestBaseBuilding == null && possibleBaseBuildings.Count == 0)
            {
                foreach (var militaryBuilding in militaryBuildings)
                {
                    int numMilitaryBuildingsInArea = MilitaryBuildingsInArea(game.Map, militaryBuilding.Position, 6, 1, false);

                    if (numMilitaryBuildingsInArea == 0)
                    {
                        bestBaseBuilding = militaryBuilding;
                        break;
                    }

                    if (numMilitaryBuildingsInArea == 1)
                        possibleBaseBuildings.Add(militaryBuilding);
                }
            }

            if (bestBaseBuilding == null && possibleBaseBuildings.Count == 0)
                return FindRandomSpot(game, player, true);

            if (bestBaseBuilding == null)
            {
                bestBaseBuilding = possibleBaseBuildings[searchRandom.Next() % possibleBaseBuildings.Count];
            }

            var spot = game.Map.FindSpotNear(bestBaseBuilding.Position, 9, IsEmptySpotWithoutMilitary, searchRandom, 5);

            if (spot == Global.INVALID_MAPPOS)
                spot = game.Map.FindSpotNear(bestBaseBuilding.Position, 9, IsEmptySpotWithoutMuchMilitary, searchRandom, 4);

            return spot;
        }

        uint FindSpotForStock(Game game, Player player, int intelligence, int maxInArea = int.MaxValue)
        {
            var militaryBuildings = SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(building => building.IsMilitary(false));
            var possibleBaseBuildings = new List<Building>();

            foreach (var militaryBuilding in militaryBuildings)
            {
                var buildingsInArea = game.Map.FindInArea(militaryBuilding.Position, 9, FindBuilding, 1);
                int numMilitary = 0;
                bool nearCastle = false;

                foreach (var buildingInArea in buildingsInArea)
                {
                    var building = buildingInArea as Building;

                    if (building == null)
                        continue;

                    if (building.BuildingType == Building.Type.Castle)
                    {
                        nearCastle = true;
                        break;
                    }

                    if (building.IsMilitary(false))
                        ++numMilitary;
                }

                if (!nearCastle && numMilitary > 3)
                {
                    possibleBaseBuildings.Add(militaryBuilding);
                }
            }

            int bestBuildingInventoryDist = 0;
            var bestBuildingPosition = Global.INVALID_MAPPOS;
            var inventories = game.GetPlayerInventories(player);

            foreach (var building in possibleBaseBuildings)
            {
                int buildingDistance = int.MaxValue;
                var flag = game.GetFlag(building.FlagIndex);
                if (flag == null || flag.Position == Global.INVALID_MAPPOS)
                    continue;

                var routes = new Pathfinder.RoadSearch(game.Map, flag, false);
                foreach (var inventory in inventories)
                {
                    var inventoryBuilding = game.GetBuilding(inventory.Building);
                    if (inventoryBuilding == null)
                        continue;

                    var shortestRoad = routes.Find(game.GetFlag(inventoryBuilding.FlagIndex));

                    if (shortestRoad != null)
                    {
                        int distance = 0;
                        for (var step = shortestRoad; step.Parent != null; step = step.Parent) ++distance;

                        if (distance < buildingDistance)
                            buildingDistance = distance;
                    }
                }

                if (buildingDistance > bestBuildingInventoryDist)
                {
                    bestBuildingInventoryDist = buildingDistance;
                    bestBuildingPosition = building.Position;
                }
            }

            if (bestBuildingPosition == Global.INVALID_MAPPOS)
                return bestBuildingPosition;

            return game.Map.FindSpotNear(bestBuildingPosition, 6, CanBuildLarge, searchRandom, 1);
        }


        #region Map analysis

        static Map.FindData FindTree(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.GetObject(position) >= Map.Object.Tree0 && map.GetObject(position) <= Map.Object.Pine7
            };
        }

        static Map.FindData FindStone(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.HasStonecuttingAccess(position)
            };
        }

        Map.FindData FindBuilding(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.HasBuilding(position) && map.GetOwner(position) == player.Index,
                Data = game.GetBuildingAtPosition(position)
            };
        }

        Map.FindData FindMilitary(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.HasBuilding(position) && game.GetBuildingAtPosition(position).IsMilitary() && map.GetOwner(position) == player.Index,
                Data = game.GetBuildingAtPosition(position)
            };
        }

        static Map.FindData FindFish(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.IsInWater(position) && map.GetResourceFish(position) > 0u,
                Data = map.GetResourceFish(position)
            };
        }

        static Map.FindData FindFishInTerritory(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.IsInWater(position) && map.GetResourceFish(position) > 0u,
                Data = position
            };
        }

        static Map.FindData FindFishNearBorder(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = map.FindInArea(position, 4, FindFish, 1).Any(),
                Data = position
            };
        }

        // Finds a spot for a military building at the border which is nearest to the mineral.
        static MapPos FindSpotTowardsMineral(AI ai, Game game, Player player, Building.Type type, Map.Minerals mineral)
        {
            var targets = ai.GetMineralTargets(game, mineral);

            if (targets.Count == 0)
                return Global.INVALID_MAPPOS;

            var map = game.Map;
            var candidates = new List<(MapPos Building, MapPos Target, int Distance)>();

            foreach (var building in SeaStrategy.AtHome(player, game.GetPlayerBuildings(player)).Where(building => building.IsMilitary(false)))
            {
                var bestTarget = Global.INVALID_MAPPOS;
                int bestDistance = int.MaxValue;

                foreach (var target in targets)
                {
                    int distance = map.Distance(building.Position, target);

                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestTarget = target;
                    }
                }

                if (bestTarget != Global.INVALID_MAPPOS)
                    candidates.Add((building.Position, bestTarget, bestDistance));
            }

            foreach (var (buildingPosition, target, distance) in candidates.OrderBy(candidate => candidate.Distance).Take(3))
            {
                Func<Map, MapPos, bool> checkSpotFunc = (Map m, MapPos position) => game.CanBuildBuilding(position, type, player);
                Func<Map, MapPos, int> rateSpotFunc = (Map m, MapPos position) => int.MaxValue - m.Distance(position, target);

                // The new building should be as near as possible to the mineral.
                for (int steps = Math.Min(8, distance); steps >= 2; steps -= 2)
                {
                    var spot = buildingPosition;

                    for (int i = 0; i < steps; ++i)
                        spot = map.MoveTowards(spot, target);

                    spot = map.FindSpotNear(spot, 3, checkSpotFunc, rateSpotFunc);

                    if (spot != Global.INVALID_MAPPOS)
                        return spot;
                }
            }

            return Global.INVALID_MAPPOS;
        }

        static bool FindMountainOutsideTerritory(Map map, MapPos position)
        {
            return FindMountain(map, position) && !map.HasOwner(position);
        }

        static bool FindMountain(Map map, MapPos position)
        {
            return (map.TypeUp(position) >= Map.Terrain.Tundra0 && map.TypeUp(position) <= Map.Terrain.Tundra2) ||
                   (map.TypeDown(position) >= Map.Terrain.Tundra0 && map.TypeDown(position) <= Map.Terrain.Tundra2);
        }

        static bool FindWater(Map map, MapPos position)
        {
            return (map.TypeUp(position) >= Map.Terrain.Water0 && map.TypeUp(position) <= Map.Terrain.Water3) ||
                   (map.TypeDown(position) >= Map.Terrain.Water0 && map.TypeDown(position) <= Map.Terrain.Water3);
        }

        Map.FindData FindEmptySpot(Map map, MapPos position)
        {
            return new Map.FindData()
            {
                Success = Map.MapSpaceFromObject[(int)map.GetObject(position)] == Map.Space.Open && map.GetOwner(position) == player.Index,
                Data = position
            };
        }

        static int CountMapObjects(List<object> data)
        {
            return data.Count;
        }

        static int CountFish(List<object> data)
        {
            return data.Select(fish => (int)(uint)fish).Sum();
        }

        static int AmountInArea(Map map, uint basePosition, int range, Func<List<object>, int> countFunc, Func<Map, uint, Map.FindData> searchFunc, int minDistance = 0)
        {
            return countFunc(map.FindInArea(basePosition, range, searchFunc, minDistance));
        }

        static int BuildingsInArea(Map map, uint basePosition, int range, Building.Type buildingType, Func<Map, uint, Map.FindData> searchFunc, int minDistance = 0)
        {
            return map.FindInArea(basePosition, range, searchFunc, minDistance).Count(building => (building as Building).BuildingType == buildingType);
        }

        int MilitaryBuildingsInArea(Map map, uint basePosition, int range, int minDistance = 0, bool includeCastle = true)
        {
            return map.FindInArea(basePosition, range, FindBuilding, minDistance).Count(building => (building as Building).IsMilitary(includeCastle));
        }

        int UnfinishedMilitaryBuildingsInArea(Map map, uint basePosition, int range, int minDistance = 0, bool includeCastle = true)
        {
            return map.FindInArea(basePosition, range, FindBuilding, minDistance).Count(building => (building as Building).IsMilitary(includeCastle) && !(building as Building).IsDone);
        }

        bool IsEmptySpotWithoutMuchMilitary(Map map, uint basePosition)
        {
            return FindEmptySpot(map, basePosition).Success && MilitaryBuildingsInArea(map, basePosition, 8) < 3 && UnfinishedMilitaryBuildingsInArea(map, basePosition, 8) == 0;
        }

        bool IsEmptySpotWithoutMilitary(Map map, uint basePosition)
        {
            return FindEmptySpot(map, basePosition).Success && MilitaryBuildingsInArea(map, basePosition, 8) < 2;
        }

        bool CanBuildLarge(Map map, MapPos position)
        {
            return game.CanBuildLarge(position);
        }

        bool CheckMaxInAreaOk(Map map, uint basePosition, int range, Building.Type buildingType, int maxInArea = int.MaxValue)
        {
            if (maxInArea == int.MaxValue)
                return true;

            return BuildingsInArea(map, basePosition, range, buildingType, FindBuilding, 1) < maxInArea;
        }

        #endregion
    }
}
