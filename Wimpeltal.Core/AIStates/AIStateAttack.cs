/*
 * AIStateAttack.cs - AI state for attacking
 *
 * Copyright (C) 2019-2020  Robert Schneckenhaus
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
    class AIStateAttack : AIState
    {
        public AIStateAttack()
            : base(AI.State.Attack)
        {

        }

        internal int GetTargetPlayer(AI ai, Game game, uint selfIndex, HashSet<uint> reachable = null)
        {
            var players = game.Players.Where(player => !game.AreAllies(player.Index, selfIndex) &&
                (reachable == null || reachable.Contains(player.Index))).ToList();
            if (players.Count == 0)
                return -1;

            switch (ai.PrimaryPrioritizedPlayerCriteria)
            {
                case AI.PrimaryAttackPlayerCriteria.Human:
                    var humanPlayers = players.Where(player => !player.IsAI).ToList();
                    if (humanPlayers.Count != 0)
                        players = humanPlayers;
                    break;
                case AI.PrimaryAttackPlayerCriteria.AI:
                    var aiPlayers = players.Where(player => player.IsAI).ToList();
                    if (aiPlayers.Count != 0)
                        players = aiPlayers;
                    break;
            }

            if (players.Count == 1)
                return (int)players[0].Index;

            switch (ai.SecondaryPrioritizedPlayerCriteria)
            {
                case AI.SecondaryAttackPlayerCriteria.Weakest:
                    return (int)players.OrderBy(player => player.TotalMilitaryScore).First().Index;
                case AI.SecondaryAttackPlayerCriteria.Worst:
                    return (int)players.OrderBy(player => player.Score).First().Index;
                case AI.SecondaryAttackPlayerCriteria.WorstProtected:
                    return (int)players.OrderBy(player => (player.GetKnightOccupation(Building.Front) >> 4) & 0x7)
                        .ThenBy(player => player.GetKnightOccupation(Building.Front) & 0x7)
                        .ThenBy(player => player.TotalKnightCount)
                        .First().Index;
                case AI.SecondaryAttackPlayerCriteria.Random:
                default:
                    return (int)players[game.AIRandomInt() % players.Count].Index;
            }
        }

        public override void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick)
        {
            if (ai.CanAttack)
            {
                var candidates = game.Buildings.Where(player.CanAttackBuilding).ToArray();
                var reachable = candidates.Select(building => building.Player).ToHashSet();
                int targetPlayerIndex = GetTargetPlayer(ai, game, player.Index, reachable);

                if (targetPlayerIndex == -1)
                {
                    AIMatchStats.Count(game, player.Index, counters => counters.NoReachableTarget++);
                    Kill(ai);
                    return;
                }

                int effort = AIStrategy.Effort(game, playerInfo.Intelligence);
                if (effort > 0 && ai.Chance(AIStrategy.Scale(effort, 100)))
                {
                    AttackOpportunity(ai, game, player, targetPlayerIndex, effort, candidates);
                    Kill(ai);
                    return;
                }

                bool foundTarget = false;

                switch (ai.PrioritizedAttackTarget)
                {
                    default:
                    case AI.AttackTarget.Random:
                        // with random we won't check for secondary targets
                        AttackRandom(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        Kill(ai);
                        return;
                    case AI.AttackTarget.SmallMilitary:
                        foundTarget = AttackSmallMilitary(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.FoodProduction:
                        foundTarget = AttackFoodProduction(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.MaterialProduction:
                        foundTarget = AttackMaterialProduction(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.Mines:
                        foundTarget = AttackMines(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.WeaponProduction:
                        foundTarget = AttackWeaponProduction(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.Stocks:
                        foundTarget = AttackStocks(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                }

                if (foundTarget)
                {
                    Kill(ai);
                    return;
                }

                switch (ai.SecondPrioritizedAttackTarget)
                {
                    default:
                    case AI.AttackTarget.Random:
                        // The final fallback performs the one random search.
                        break;
                    case AI.AttackTarget.SmallMilitary:
                        foundTarget = AttackSmallMilitary(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.FoodProduction:
                        foundTarget = AttackFoodProduction(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.MaterialProduction:
                        foundTarget = AttackMaterialProduction(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.Mines:
                        foundTarget = AttackMines(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.WeaponProduction:
                        foundTarget = AttackWeaponProduction(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                    case AI.AttackTarget.Stocks:
                        foundTarget = AttackStocks(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
                        break;
                }

                if (!foundTarget)
                    AttackRandom(ai, game, player, (int)playerInfo.Intelligence, (uint)targetPlayerIndex);
            }

            Kill(ai);
        }

        void AttackOpportunity(AI ai, Game game, Player player, int preferred, int effort, Building[] candidates)
        {
            int bestScore = int.MinValue, bestForce = 0;
            Building best = null;
            int limit = GetAttackLimit(ai);
            // Rank inexpensive strategic features first. The exact garrison
            // scan visits 32 rings, so bound it even on heavily fortified maps.
            var support = CoopStrategy.FrontPriorities(game, player, candidates, effort);
            var targets = candidates
                .OrderByDescending(b => b.BuildingType == Building.Type.Castle)
                .ThenByDescending(b => support?.GetValueOrDefault(b) ?? 0)
                .ThenByDescending(b => RivalStrategy.Favoured(player, b))
                .ThenBy(b => b.AvailablePatrolKnights)
                .ThenBy(b => game.Map.Distance(player.HomePosition, b.Position))
                .ThenBy(b => b.Index).ToArray();
            int budget = Math.Min(targets.Length, 2 + AIStrategy.Scale(effort, 6));
            // Keep the top half and sample the rest to avoid repeatedly checking
            // the same empty front while a different garrison is ready.
            int fixedCount = budget / 2;
            int remaining = targets.Length - fixedCount;
            int offset = targets.Length > budget ? game.AIRandomInt() % remaining : 0;
            for (int i = 0; i < budget; i++)
            {
                var b = targets[i < fixedCount ? i : fixedCount + (i - fixedCount + offset) % remaining];
                int available = player.KnightsAvailableForAttack(b.Position);
                int defenders = b.AvailablePatrolKnights;
                bool castle = b.BuildingType == Building.Type.Castle;
                int force = AIStrategy.SortieLimit(limit, defenders, castle);
                if (available < 3 || available < defenders + 2) continue;
                // Commit the full sortie only for a high-value target.
                int value = game.CaptureValue(player, b);
                if (value >= 22) force = Math.Max(force, limit);
                int score = AIStrategy.TargetScore(available, defenders, force, castle,
                    game.Map.Distance(player.HomePosition, b.Position), b.Player == preferred,
                    game.GetPlayer(b.Player).FightingAtGate(b.Position));
                if (score == int.MinValue) continue;
                if (!AIStrategy.WorthRisk(effort, player.KnightMorale, Math.Min(available, force), defenders, value))
                {
                    AIMatchStats.Count(game, player.Index, counters => counters.MoraleDeferrals++);
                    continue;
                }
                score += AIStrategy.Scale(effort, value) + (support?.GetValueOrDefault(b) ?? 0);
                if (RivalStrategy.Favoured(player, b)) score += 12;
                if (score <= bestScore) continue;
                best = b;
                bestScore = score;
                // Do not empty a whole front for one lightly defended outpost.
                bestForce = force;
            }
            if (best == null)
                AIMatchStats.Count(game, player.Index, counters => counters.DeclinedMargin++);
            else if (Attack(ai, player, best.Position, bestForce) && support?.GetValueOrDefault(best) > 0)
                AIMatchStats.Count(game, player.Index, c => c.AlliedAttacks++);
        }

        static int GetAttackLimit(AI ai) =>
            4 + 3 * Misc.Max(ai.Aggressivity, ai.ExpandFocus, ai.MilitaryFocus, ai.MilitarySkill + 1);

        internal static bool Attack(AI ai, Player player, uint targetPosition, int? force = null)
        {
            if (!player.PrepareAttack(targetPosition, force ?? GetAttackLimit(ai)))
                return false;

            var game = player.Game;
            var target = game.GetBuildingAtPosition(targetPosition);
            AIMatchStats.AttackIssued(game, player, target);
            int before = player.TotalKnightsAttacking;
            player.StartAttack();
            if (game.RulesV55 && player.TotalKnightsAttacking < before)
                RivalStrategy.Sent(player, target);

            return true;
        }

        internal bool AttackRandom(AI ai, Game game, Player player, int intelligence, List<Building> possibleTargets)
        {
            List<uint> bestTargets = new List<uint>();
            int bestBuildingScore = int.MinValue;
            int attackLimit = GetAttackLimit(ai);

            foreach (var building in possibleTargets)
            {
                if (!player.CanAttackBuilding(building))
                    continue;

                int availableKnights = player.KnightsAvailableForAttack(building.Position);
                // Castle stock[0] is the inventory sentinel, not its garrison.
                int score = EstimateAttackMargin(availableKnights, attackLimit, building.AvailablePatrolKnights, intelligence);

                if (score > bestBuildingScore)
                {
                    bestBuildingScore = score;
                    bestTargets.Clear();
                    bestTargets.Add(building.Position);
                }
                else if (score == bestBuildingScore)
                {
                    bestTargets.Add(building.Position);
                }
            }

            if (bestBuildingScore == int.MinValue)
            {
                AIMatchStats.Count(game, player.Index, counters => counters.NoValidTarget++);
                return false; // no valid target
            }

            if (intelligence >= 15 && ai.Smartness > 0)
            {
                if (bestBuildingScore < ai.Smartness * (3 - ai.Aggressivity / 2))
                {
                    AIMatchStats.Count(game, player.Index, counters => counters.DeclinedMargin++);
                    return false; // winning chance too small
                }
            }
            else if (bestBuildingScore <= 0 && intelligence >= 30)
            {
                AIMatchStats.Count(game, player.Index, counters => counters.DeclinedMargin++);
                return false; // winning chance too small
            }

            uint targetPosition = bestTargets[game.AIRandomInt() % bestTargets.Count];

            return Attack(ai, player, targetPosition);
        }

        void AttackRandom(AI ai, Game game, Player player, int intelligence, uint targetPlayerIndex)
        {
            var targetPlayer = game.GetPlayer(targetPlayerIndex);
            var targetPlayerMilitaryBuildings = game.GetPlayerBuildings(targetPlayer).Where(building => building.IsMilitary(true)).ToList();

            AttackRandom(ai, game, player, intelligence, targetPlayerMilitaryBuildings);
        }

        bool AttackSmallMilitary(AI ai, Game game, Player player, int intelligence, uint targetPlayerIndex)
        {
            var targetPlayer = game.GetPlayer(targetPlayerIndex);
            // A lightly defended post is useful only if the army can actually reach and attack it.
            var targets = game.GetPlayerBuildings(targetPlayer)
                .Where(building => building.IsMilitary(false) && building.KnightCount < 4).ToList();
            return AttackRandom(ai, game, player, intelligence, targets);
        }

        List<Building> FindAttackBuildingsWithNearbySpots(Game game, Player targetPlayer, Func<uint, bool> spotCondition, int searchRange)
        {
            bool FindSpot(Map map, uint spot)
            {
                return map.GetOwner(spot) == targetPlayer.Index && spotCondition(spot);
            }

            return game.GetPlayerBuildings(targetPlayer).Where(building => building.IsMilitary(true) &&
                game.Map.FindAny(building.Position, searchRange, FindSpot, 1)).ToList();
        }

        bool AttackFoodProduction(AI ai, Game game, Player player, int intelligence, uint targetPlayerIndex)
        {
            bool HasFoodProduction(uint spot)
            {
                var building = game.GetBuildingAtPosition(spot);

                return building != null &&
                    (building.BuildingType == Building.Type.Fisher ||
                     building.BuildingType == Building.Type.Farm ||
                     building.BuildingType == Building.Type.Mill ||
                     building.BuildingType == Building.Type.Baker ||
                     building.BuildingType == Building.Type.PigFarm ||
                     building.BuildingType == Building.Type.Butcher);
            }

            return AttackRandom(ai, game, player, intelligence,
                FindAttackBuildingsWithNearbySpots(game, game.GetPlayer(targetPlayerIndex), HasFoodProduction, 4));
        }

        bool AttackMaterialProduction(AI ai, Game game, Player player, int intelligence, uint targetPlayerIndex)
        {
            bool HasMaterialProduction(uint spot)
            {
                var building = game.GetBuildingAtPosition(spot);

                return building != null &&
                    (building.BuildingType == Building.Type.Lumberjack ||
                     building.BuildingType == Building.Type.Sawmill ||
                     building.BuildingType == Building.Type.Stonecutter ||
                     building.BuildingType == Building.Type.StoneMine);
            }

            return AttackRandom(ai, game, player, intelligence,
                FindAttackBuildingsWithNearbySpots(game, game.GetPlayer(targetPlayerIndex), HasMaterialProduction, 4));
        }

        bool AttackMines(AI ai, Game game, Player player, int intelligence, uint targetPlayerIndex)
        {
            bool HasMine(uint spot)
            {
                var building = game.GetBuildingAtPosition(spot);

                return building != null &&
                    (building.BuildingType == Building.Type.CoalMine ||
                     building.BuildingType == Building.Type.IronMine ||
                     building.BuildingType == Building.Type.GoldMine ||
                     building.BuildingType == Building.Type.StoneMine);
            }

            return AttackRandom(ai, game, player, intelligence,
                FindAttackBuildingsWithNearbySpots(game, game.GetPlayer(targetPlayerIndex), HasMine, 5));
        }

        bool AttackWeaponProduction(AI ai, Game game, Player player, int intelligence, uint targetPlayerIndex)
        {
            bool HasWeaponProduction(uint spot)
            {
                var building = game.GetBuildingAtPosition(spot);

                return building != null &&
                    (building.BuildingType == Building.Type.WeaponSmith ||
                     building.BuildingType == Building.Type.SteelSmelter);
            }

            return AttackRandom(ai, game, player, intelligence,
                FindAttackBuildingsWithNearbySpots(game, game.GetPlayer(targetPlayerIndex), HasWeaponProduction, 3));
        }

        bool AttackStocks(AI ai, Game game, Player player, int intelligence, uint targetPlayerIndex)
        {
            bool HasStock(uint spot)
            {
                var building = game.GetBuildingAtPosition(spot);

                return building != null && building.BuildingType == Building.Type.Stock;
            }

            return AttackRandom(ai, game, player, intelligence,
                FindAttackBuildingsWithNearbySpots(game, game.GetPlayer(targetPlayerIndex), HasStock, 4));
        }

        // The higher the return value, the better is this target in terms of winning chance.
        internal static int EstimateAttackMargin(int availableKnights, int attackLimit, int defenders, int intelligence)
        {
            if (availableKnights == 0)
                return int.MinValue;

            // More experienced AIs account for the limit of a single sortie.
            int attackForce = intelligence >= 20 ? Math.Min(availableKnights, attackLimit) : availableKnights;
            return attackForce - defenders;
        }
    }
}
