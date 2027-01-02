/*
 * AIStateBuildNeededBuilding.cs - AI state for determining which building to build next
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

    // The idle state holds one single instance of this
    // which is pushed to the state stack from time to time.
    // So each AI only uses one instance of this state.
    // Therefore we can store data over multiple executions,
    // like the last build attempt.
    class AIStateCheckNeededBuilding : ResetableAIState
    {
        enum CheckResult
        {
            NotNeeded,
            Needed,
            NeededButNoKnights,
            NeededButNoStock
        }

        static readonly Map.Minerals[] MineralFromMine = new Map.Minerals[4]
        {
            Map.Minerals.Stone,
            Map.Minerals.Coal,
            Map.Minerals.Iron,
            Map.Minerals.Gold
        };

        readonly Dictionary<Building.Type, long> lastBuildAttempts = new Dictionary<Building.Type, long>();

        // Number of buildings and size of the realm when a contract last ordered a trade.
        readonly Dictionary<Building.Type, (uint Count, uint Land)> campaignOrders = new();

        const int CampaignRetryDelay = 5 * Global.TICKS_PER_MIN;
        const int OpeningTime = 30 * Global.TICKS_PER_MIN;

        readonly List<Building.Type> OrderedBuildingTypes = new List<Building.Type>()
        {
            Building.Type.Sawmill,
            Building.Type.Lumberjack,
            Building.Type.Stonecutter,
            Building.Type.Forester,
            Building.Type.Fortress,
            Building.Type.Tower,
            Building.Type.Hut,
            Building.Type.SteelSmelter,
            Building.Type.WeaponSmith,
            Building.Type.GoldSmelter,
            Building.Type.Fisher,
            Building.Type.Farm,
            Building.Type.PigFarm,
            Building.Type.Mill,
            Building.Type.Baker,
            Building.Type.Butcher,
            Building.Type.CoalMine,
            Building.Type.IronMine,
            Building.Type.GoldMine,
            Building.Type.StoneMine,
            Building.Type.Stock
        };

        public AIStateCheckNeededBuilding()
            : base(AI.State.CheckNeededBuilding)
        {

        }

        // The planner only requests normal construction and exploration orders.
        // A competitive mission never grants free sites, resources or faster work.
        internal static int ProjectDelay(int skill) => 1500 - 30 * Math.Clamp(skill, 0, 40);

        internal static int CampaignSiteLimit(int skill) => 5 - Math.Clamp(skill, 0, 40) / 20;

        bool PlanCampaign(AI ai, Game game, Player player, int skill)
        {
            if (game.Project is not { } project || game.GameTime < ProjectDelay(skill) ||
                player.EmergencyProgramActive || player.FightingAtGate(player.CastlePosition) ||
                player.GetCompletedBuildingCount(Building.Type.Sawmill) == 0 ||
                player.GetCompletedBuildingCount(Building.Type.Lumberjack) == 0 ||
                ai.MilitaryBuildingCount == 0) return false;

            var goals = game.MissionGoals(player.Index);
            // Leave the last two sites for missing links and landmarks. A stalled
            // mine must not stop a mill from being ordered on a different road.
            if (player.IncompleteBuildingCount >= CampaignSiteLimit(skill) + 2) return false;

            bool Request(Building.Type type, uint count)
            {
                uint existing = player.GetTotalBuildingCount(type);
                // The last order found no site. Two such trades would take turns for
                // hours and keep the ordinary list from building the huts that make
                // room. Pause them until the realm grows. Without geological knowledge
                // a mine order without a result only sends out geologists.
                if (campaignOrders.TryGetValue(type, out var order) && existing <= order.Count &&
                    player.LandArea <= order.Land && ai.GameTime - lastBuildAttempts[type] < CampaignRetryDelay &&
                    (ai.KnowsMinerals || type is < Building.Type.StoneMine or > Building.Type.GoldMine)) return false;
                if (existing >= count ||
                    lastBuildAttempts.TryGetValue(type, out long tried) &&
                    ai.GameTime - tried < (180 - 3 * skill) * Global.TICKS_PER_SEC ||
                    !ai.HasResourcesForBuilding(type, game.CanFoundMonument(player.Index, type) ? 2u : 4u, 2)) return false;
                if (type is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress &&
                    (!ai.CanExpand || !ai.BelowMilitaryLimit || game.GetFreeKnightCount(player) < 2)) return false;
                if (type == Building.Type.TrainingArena && !CanPlanArena(ai, game, player)) return false;
                lastBuildAttempts[type] = ai.GameTime;
                campaignOrders[type] = (existing, player.LandArea);
                if (type is >= Building.Type.StoneMine and <= Building.Type.GoldMine)
                    GoToState(ai, AI.State.FindMinerals, MineralFromMine[type - Building.Type.StoneMine]);
                else GoToState(ai, AI.State.BuildBuilding, type);
                return true;
            }

            if (goals.Any(g => g.Key == "RiverBridge" && g.Current == 0) &&
                AIBridge.TryMission(ai, game, player)) return true;

            // Get food flowing before sinking extra mines. Re-evaluate the live
            // counters after a capture, fire, abandoned mine or depleted fishery.
            if (project.SupplyChain.Any(b => b is >= Building.Type.StoneMine and <= Building.Type.GoldMine)
                && player.GetTotalBuildingCount(Building.Type.Fisher) == 0 &&
                player.GetTotalBuildingCount(Building.Type.Baker) == 0)
            {
                // A fishing hut can supply the miners while the bread chain is built.
                if (game.RulesV55 && player.Index != 0 && player.StrategyFace == PlayerFace.Kallina &&
                    ai.HasResourcesForBuilding(Building.Type.Fisher, 8, 4) &&
                    CanStaff(game, player, Building.Type.Fisher) &&
                    game.Map.FindFirstInTerritory(player.Index, FindFishNear) != null &&
                    Request(Building.Type.Fisher, 1)) return true;
                foreach (var trade in CampaignProject.Chain("Bread"))
                    if (Request(trade, 1)) return true;
            }

            foreach (var goal in goals)
            {
                if (goal.Current >= goal.Target || goal.Key is "RiverBridge" or "RiverGuard" or
                    "Captured" or "CastleTaken" or "Castles" or "Strongholds") continue;
                if (project.Find(goal.Key) is { } plan)
                {
                    foreach (var input in CampaignProject.Inputs(plan.Type))
                        if (Request(input, 1)) return true;
                    if (game.CanFoundMonument(player.Index, plan.Type) &&
                        Request(plan.Type, player.GetTotalBuildingCount(plan.Type) + 1)) return true;
                    continue;
                }
                var chain = CampaignProject.Chain(goal.Key);
                foreach (var trade in chain)
                {
                    uint need = trade == Game.RequiredBuilding(goal.Key) ? goal.Target : 1;
                    if (goal.Key == "Posts" && player.GetIncompleteBuildingCount(trade) == 0 ||
                        goal.Key == "Towers" && player.GetIncompleteBuildingCount(trade) == 0)
                        need = player.GetTotalBuildingCount(trade) + 1;
                    // Size renewable supply to the outstanding contract. Reserve grain
                    // for the mill when brewing competes with bread production.
                    uint left = goal.Target - goal.Current;
                    if (trade == Building.Type.Farm && skill >= 18)
                    {
                        bool shared = project.SupplyChain.Contains(Building.Type.Brewery) &&
                            project.SupplyChain.Contains(Building.Type.Mill);
                        if (shared || left >= 30) need = System.Math.Max(need, 2u);
                        if (skill >= 30 && left >= 55) need = System.Math.Max(need, 3u);
                    }
                    if (trade == Building.Type.Fisher && skill >= 18 && left >= 16)
                        need = skill >= 30 && left >= 40 ? 3u : 2u;
                    if (Request(trade, need)) return true;
                }
            }
            // Only after every outstanding contract has had first refusal.
            // Leave the last project slot and a building reserve untouched.
            if (!game.RulesV55 || player.Index == 0 ||
                player.IncompleteBuildingCount > CampaignSiteLimit(skill) ||
                player.GetCompletedBuildingCount(Building.Type.Hut) == 0) return false;
            var choice = CampaignPreference(player.StrategyFace);
            if (choice == Building.Type.None || !ai.HasResourcesForBuilding(choice, sparePlanks: 8, spareStones: 4) ||
                player.GetIncompleteBuildingCount(choice) != 0) return false;
            switch (choice)
            {
                case Building.Type.Hut:
                    return Request(choice, 2);
                case Building.Type.Tower:
                    return Request(choice, 1);
                case Building.Type.GoldSmelter:
                    return WantsEarlySmelter(player,
                        game.GetResourceAmountInInventories(player, Resource.Type.GoldOre),
                        game.GetResourceAmountInInventories(player, Resource.Type.Coal)) &&
                        NeedBuilding(ai, game, player, choice) == CheckResult.Needed && Request(choice, 1);
                case Building.Type.Fisher:
                    return player.GetTotalBuildingCount(choice) < 2 &&
                        NeedBuilding(ai, game, player, choice) == CheckResult.Needed &&
                        game.Map.FindFirstInTerritory(player.Index, FindFishNear) != null && Request(choice, 2);
            }
            return false;
        }

        internal static Building.Type CampaignPreference(PlayerFace face) => face switch
        {
            PlayerFace.Frollin => Building.Type.Hut,
            PlayerFace.Rasparuk => Building.Type.Tower,
            PlayerFace.KumpyOnefinger => Building.Type.GoldSmelter,
            PlayerFace.Kallina => Building.Type.Fisher,
            _ => Building.Type.None
        };

        // The project planner waits for the sawmill to finish. Kumpy may use
        // an idle site once its materials are on site, with a full reserve.
        internal static bool CanStartGoldWorkshop(AI ai, Game game, Player player, int skill) =>
            game.RulesV55 && player.StrategyFace == PlayerFace.KumpyOnefinger && player.Index != 0 &&
            game.Project != null && !player.EmergencyProgramActive &&
            player.IncompleteBuildingCount < CampaignSiteLimit(skill) &&
            player.GetTotalBuildingCount(Building.Type.GoldSmelter) == 0 &&
            player.GetCompletedBuildingCount(Building.Type.Sawmill) == 0 &&
            player.GetCompletedBuildingCount(Building.Type.Hut) != 0 &&
            player.GetCompletedBuildingCount(Building.Type.Lumberjack) != 0 &&
            player.GetCompletedBuildingCount(Building.Type.Stonecutter) != 0 &&
            game.HasAnyOfBuildingCompletedOrMaterialsAtPlace(player, Building.Type.Sawmill) &&
            ai.HasResourcesForBuilding(Building.Type.GoldSmelter, 12, 6) &&
            CanStaff(game, player, Building.Type.GoldSmelter) &&
            WantsEarlySmelter(player, game.GetResourceAmountInInventories(player, Resource.Type.GoldOre),
                game.GetResourceAmountInInventories(player, Resource.Type.Coal));

        public override void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick)
        {
            CheckResult result = CheckResult.NotNeeded;
            int intelligence = (int)playerInfo.Intelligence;
            if (PlanCampaign(ai, game, player, intelligence)) return;
            if (CanStartGoldWorkshop(ai, game, player, intelligence) &&
                !lastBuildAttempts.ContainsKey(Building.Type.GoldSmelter))
            {
                lastBuildAttempts[Building.Type.GoldSmelter] = ai.GameTime;
                GoToState(ai, AI.State.BuildBuilding, Building.Type.GoldSmelter);
                return;
            }
            if (game.Project != null && !player.EmergencyProgramActive &&
                player.GetCompletedBuildingCount(Building.Type.Sawmill) > 0 &&
                player.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0 &&
                player.GetCompletedBuildingCount(Building.Type.Hut) > 0 &&
                player.IncompleteBuildingCount >= CampaignSiteLimit(intelligence))
            {
                // Training a carrier in an existing home needs no new site.
                if (CheckCarrierTraining(ai, game, player,
                    allowConstruction: player.GetTotalBuildingCount(Building.Type.Residence) == 0 &&
                        player.IncompleteBuildingCount == CampaignSiteLimit(intelligence))) return;
                Kill(ai);
                return;
            }
            // An offensive campaign needs supplied posts. Finish a viable
            // chain ahead of discretionary expansion, never ahead of recovery.
            int effort = AIStrategy.Effort(game, playerInfo.Intelligence);
            if (effort > 0 && ai.CanAttack && !ai.HardTimes && !player.EmergencyProgramActive &&
                player.KnightMorale < AIStrategy.MoraleGoal(effort) &&
                game.GameTime >= (65 - AIStrategy.Scale(effort, 35)) * 60 &&
                player.GetCompletedBuildingCount(Building.Type.Hut) > 0 &&
                player.GetCompletedBuildingCount(Building.Type.Sawmill) > 0 &&
                player.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0 &&
                !player.FightingAtGate(player.CastlePosition))
            {
                bool Plan(Building.Type type, int existing = 0)
                {
                    if (player.GetTotalBuildingCount(type) != existing ||
                        lastBuildAttempts.TryGetValue(type, out long tried) &&
                        ai.GameTime - tried < 2 * Global.TICKS_PER_MIN ||
                        !ai.HasResourcesForBuilding(type, sparePlanks: 6, spareStones: 4) ||
                        NeedBuilding(ai, game, player, type) != CheckResult.Needed)
                        return false;
                    lastBuildAttempts[type] = ai.GameTime;
                    GoToState(ai, AI.State.BuildBuilding, type);
                    return true;
                }

                // Permanent gold first. Do not divert the last coal from steel.
                if (game.GetResourceAmountInInventories(player, Resource.Type.GoldOre) > 0 &&
                    game.GetResourceAmountInInventories(player, Resource.Type.Coal) >= 4 &&
                    Plan(Building.Type.GoldSmelter)) return;
                if (player.NeedsMilitaryBeer && player.GetCompletedBuildingCount(Building.Type.Farm) > 0)
                {
                    if (player.CanSpareBrewingGrain() && Plan(Building.Type.Brewery)) return;
                    if (player.GetCompletedBuildingCount(Building.Type.Mill) > 0 &&
                        player.GetCompletedBuildingCount(Building.Type.Baker) > 0 &&
                        game.GetResourceAmountInInventories(player, Resource.Type.Wheat) < 2 &&
                        Plan(Building.Type.Farm, 1)) return;
                }
            }
            // Delay the one large discretionary site until two posts can
            // actually send trainees. Recheck reserves when placing it.
            if (player.UsesArenaStrategy && game.GameTime >= (80 - AIStrategy.Scale(effort, 45)) * 60 &&
                (!lastBuildAttempts.TryGetValue(Building.Type.TrainingArena, out var previousArena) ||
                    ai.GameTime - previousArena >= 3 * Global.TICKS_PER_MIN) &&
                CanPlanArena(ai, game, player))
            {
                lastBuildAttempts[Building.Type.TrainingArena] = ai.GameTime;
                GoToState(ai, AI.State.BuildBuilding, Building.Type.TrainingArena);
                return;
            }

            if (game.BowRules && !SeaStrategy.Venturing(player) && intelligence >= 30 && game.GameTime >= 780 && !player.EmergencyProgramActive &&
                player.TotalKnightCount >= 6 && player.GetTotalBuildingCount(Building.Type.Bowyer) == 0 &&
                player.GetCompletedBuildingCount(Building.Type.Sawmill) > 0 &&
                player.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0 &&
                (!lastBuildAttempts.TryGetValue(Building.Type.Bowyer, out long lastBowyer) ||
                    ai.GameTime - lastBowyer >= 3 * Global.TICKS_PER_MIN) &&
                ai.HasResourcesForBuilding(Building.Type.Bowyer, 4, 2))
            {
                lastBuildAttempts[Building.Type.Bowyer] = ai.GameTime;
                GoToState(ai, AI.State.BuildBuilding, Building.Type.Bowyer);
                return;
            }

            var siegeBuilding = game.SiegeBuilding;
            if (game.PlanSiegeBuilding(player) &&
                (!lastBuildAttempts.TryGetValue(siegeBuilding, out long lastSiegeBuilding) ||
                    ai.GameTime - lastSiegeBuilding >= 3 * Global.TICKS_PER_MIN) &&
                ai.HasResourcesForBuilding(siegeBuilding, sparePlanks: 18, spareStones: 15))
            {
                lastBuildAttempts[siegeBuilding] = ai.GameTime;
                GoToState(ai, AI.State.BuildBuilding, siegeBuilding);
                return;
            }

            if (game.RulesV63 && game.Tribocks.Count != 0 &&
                (!lastBuildAttempts.TryGetValue(Building.Type.Forester, out long previousForest) ||
                    ai.GameTime - previousForest >= 3 * Global.TICKS_PER_MIN) &&
                ForestDefence.Site(ai, player) is var forest && forest != Global.INVALID_MAPPOS &&
                game.BuildBuilding(forest, Building.Type.Forester, player))
            {
                lastBuildAttempts[Building.Type.Forester] = ai.GameTime;
                GoToState(ai, AI.State.LinkBuilding, forest);
                return;
            }

            if (game.TeamPlanning && player.IsAI &&
                (!lastBuildAttempts.TryGetValue(Building.Type.Merchant, out long lastPost) ||
                    ai.GameTime - lastPost >= 3 * Global.TICKS_PER_MIN) &&
                CoopStrategy.PlanPost(game, player, intelligence))
            {
                lastBuildAttempts[Building.Type.Merchant] = ai.GameTime;
                GoToState(ai, AI.State.BuildBuilding, Building.Type.Merchant);
                return;
            }

            bool checkedHut = false;
            List<Building.Type> moveToEnd = new List<Building.Type>();

            try
            {
                foreach (var type in OrderedBuildingTypes)
                {
                    // Don't build anything (except for essential buildings) before the first hut!
                    // This state stays on top meanwhile, so nothing else is decided either. A
                    // campaign realm that lost all its huts later must not wait like that.
                    if (checkedHut && player.GetTotalBuildingCount(Building.Type.Hut) == 0 &&
                        (game.Project == null || ai.GameTime <= OpeningTime))
                        return;

                    if (type == Building.Type.Hut)
                        checkedHut = true;

                    int recheckTime = type == Building.Type.Hut ? HutRetrySeconds(player, ai) : 120;
                    if (lastBuildAttempts.ContainsKey(type) && ai.GameTime - lastBuildAttempts[type] < recheckTime * Global.TICKS_PER_SEC)
                    {
                        continue;
                    }

                    result = CheckBuilding(ai, game, player, intelligence, type);

                    if (result == CheckResult.Needed)
                    {
                        if (type >= Building.Type.StoneMine && type <= Building.Type.GoldMine)
                            GoToState(ai, AI.State.FindMinerals, MineralFromMine[type - Building.Type.StoneMine]);
                        else
                            GoToState(ai, AI.State.BuildBuilding, type);

                        lastBuildAttempts[type] = ai.GameTime;

                        // Move the building to the end later
                        if (player.GetTotalBuildingCount(Building.Type.Hut) != 0)
                            moveToEnd.Add(type);

                        return;
                    }
                    else if (result == CheckResult.NeededButNoStock)
                    {
                        // Move the building to the end later
                        moveToEnd.Add(type);

                        continue;
                    }
                    else if (result == CheckResult.NeededButNoKnights)
                    {
                        // Move the building to the end later
                        moveToEnd.Add(type);

                        if (game.GetResourceAmountInInventories(player, Resource.Type.Steel) == 0 &&
                            player.GetCompletedBuildingCount(Building.Type.SteelSmelter) == 0)
                            continue; // we can't craft when we don't have any steel

                        GoToState(ai, AI.State.CraftWeapons);
                        return;
                    }
                }
            }
            finally
            {
                foreach (var type in moveToEnd)
                {
                    // Move the buildings to the end of the check list
                    OrderedBuildingTypes.Remove(type);
                    OrderedBuildingTypes.Add(type);
                }
            }

            // Residence construction is considered after the regular economy and military buildings.
            if (CheckCarrierTraining(ai, game, player)) return;

            // Keep luxuries outside the rotating list so they never move ahead
            // of food, defence, transport or the recovery programme.
            var optional = OptionalBeerBuilding(game, player, intelligence, game.GameTime);
            if (optional != Building.Type.None && !ai.HardTimes &&
                (!lastBuildAttempts.TryGetValue(optional, out long last) || ai.GameTime - last >= 2 * Global.TICKS_PER_MIN) &&
                NeedBuilding(ai, game, player, optional) == CheckResult.Needed)
            {
                lastBuildAttempts[optional] = ai.GameTime;
                GoToState(ai, AI.State.BuildBuilding, optional);
                return;
            }
            Kill(ai);
        }

        internal static Building.Type OptionalBeerBuilding(Game game, Player player, int intelligence, uint seconds)
        {
            if (intelligence < 30 || seconds < 30 * 60 || player.EmergencyProgramActive ||
                player.GetCompletedBuildingCount(Building.Type.Farm) == 0 ||
                player.GetCompletedBuildingCount(Building.Type.Mill) == 0 ||
                player.GetCompletedBuildingCount(Building.Type.Baker) == 0 ||
                player.GetIncompleteBuildingCount(Building.Type.Brewery) != 0 ||
                player.GetTotalBuildingCount(Building.Type.Tavern) != 0 &&
                player.GetCompletedBuildingCount(Building.Type.Brewery) != 0)
                return Building.Type.None;

            if (!player.CanSpareBrewingGrain() ||
                game.GetResourceAmountInInventories(player, Resource.Type.Plank) < 14 ||
                game.GetResourceAmountInInventories(player, Resource.Type.Stone) < 8)
                return Building.Type.None;

            return player.GetCompletedBuildingCount(Building.Type.Brewery) == 0
                ? Building.Type.Brewery : Building.Type.Tavern;
        }

        internal static IEnumerable<(Serf Carrier, Flag Endpoint, int Backlog)> GetOverloadedCarriers(Game game, Player player)
        {
            foreach (var carrier in game.GetPlayerSerfs(player))
            {
                int backlog = carrier.GetCarrierRoadBacklog(out var endpoint);
                if (backlog >= Serf.OverloadedRoadBacklog)
                    yield return (carrier, endpoint, backlog);
            }
        }

        bool CheckCarrierTraining(AI ai, Game game, Player player, bool allowConstruction = true)
        {
            var candidates = GetOverloadedCarriers(game, player)
                .OrderByDescending(candidate => candidate.Backlog)
                .ThenBy(candidate => candidate.Carrier.Index)
                .ToArray();

            // Searching from every overloaded road is costly in a mature settlement.
            // Only walk the road network if there is a vacancy somewhere in the realm.
            if (candidates.Length != 0 && game.GetPlayerBuildings(player).Any(
                building => building.CanTrainCarrier && !building.HasTrainingCarrier))
            {
                foreach (var candidate in candidates)
                {
                    var house = candidate.Carrier.FindTrainingResidence();
                    if (house != null && candidate.Carrier.TryQueueCarrierPromotion(player, house))
                        return false;
                }
            }

            const Building.Type residence = Building.Type.Residence;
            if (!allowConstruction || !game.Unlocked(3) || candidates.Length == 0 || player.EmergencyProgramActive ||
                !ai.HasResourcesForBuilding(residence, sparePlanks: 3, spareStones: 2) ||
                player.GetIncompleteBuildingCount(residence) != 0 ||
                (lastBuildAttempts.TryGetValue(residence, out long last) &&
                 ai.GameTime - last < 120 * Global.TICKS_PER_SEC))
                return false;

            lastBuildAttempts[residence] = ai.GameTime;
            GoToState(ai, AI.State.BuildBuilding, residence);
            return true;
        }

        internal static int HutRetrySeconds(Player player, AI ai) =>
            player.Game.RulesV55 && player.StrategyFace == PlayerFace.Frollin ? 75 :
            120 - Math.Max(ai.Aggressivity, ai.RushAffinity) * 15;

        // Campaign projects already have a separate allowance for urgent sites.
        internal static bool AllowsExtraHutSite(Player player) =>
            player.Game.RulesV55 && player.StrategyFace == PlayerFace.Frollin && player.Game.Project == null;

        internal static bool WantsEarlySmelter(Player player, uint ore, uint coal) =>
            player.Game.RulesV55 && player.StrategyFace == PlayerFace.KumpyOnefinger && ore > 0 && coal >= 4;

        internal static bool WantsFishingHut(Player player, int count, long ticks) =>
            player.Game.RulesV55 && player.StrategyFace == PlayerFace.Kallina && count < 2 &&
            ticks >= 6 * Global.TICKS_PER_MIN && player.GetIncompleteBuildingCount(Building.Type.Fisher) == 0;

        CheckResult NeedBuilding(AI ai, Game game, Player player, Building.Type type)
        {
            if (!ai.HasResourcesForBuilding(type))
                return CheckResult.NotNeeded;

            if (type is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress)
                return game.GetFreeKnightCount(player) != 0 ? CheckResult.Needed : CheckResult.NeededButNoKnights;

            return CanStaff(game, player, type) ? CheckResult.Needed : CheckResult.NeededButNoStock;
        }

        internal static bool CanPlanArena(AI ai, Game game, Player player) =>
            game.CanFoundMonument(player.Index, Building.Type.TrainingArena)
            ? player.HasCastle && !player.EmergencyProgramActive && !player.FightingAtGate(player.CastlePosition) &&
              player.GetCompletedBuildingCount(Building.Type.Sawmill) > 0 &&
              player.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0 &&
              ai.HasResourcesForBuilding(Building.Type.TrainingArena, 2, 2)
            : game.Unlocked(5) && player.UsesArenaStrategy && ai.CanAttack && player.HasCastle &&
            player.GetTotalBuildingCount(Building.Type.TrainingArena) == 0 &&
            !player.EmergencyProgramActive && !ai.HardTimes &&
            player.GetCompletedBuildingCount(Building.Type.Sawmill) > 0 &&
            player.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0 &&
            !player.FightingAtGate(player.CastlePosition) &&
            ai.HasResourcesForBuilding(Building.Type.TrainingArena, sparePlanks: 6, spareStones: 4) &&
            game.GetFreeKnightCount(player) >= 5 && HasTrainingPair(game, player);

        internal static bool HasTrainingPair(Game game, Player player)
        {
            if (game.StandingCastle(player) is not { } castle ||
                game.GetFlag(castle.FlagIndex) is not { LandPaths: > 0 } start) return false;
            int posts = 0;
            return FlagSearch.Single(start, (flag, _) =>
                flag.Building is { } post && post.Player == player.Index &&
                post.CanSupplyTraining() && ++posts == 2, land: true, transporter: false, null);
        }

        internal static bool CanStaff(Game game, Player player, Building.Type type)
        {
            if (!game.BuildingAvailableTo(type, player))
                return false;
            var profession = Building.Requests[(int)type].SerfType;
            return profession == Serf.Type.None || game.GetPlayerInventories(player).Any(inventory =>
                inventory.HasSerf(profession) || inventory.AvailableWorkerCount > 0 ||
                game.GetFlag(inventory.Flag)?.AcceptsSerfs() == true);
        }

        static bool CanBuildMilitary(AI ai, Game game, Player player) => ai.BelowMilitaryLimit;

        bool TestBuilding(int count, AI ai, Game game, Player player, int spawnEveryMinutes, int spawnEveryTotalLand, int chance = 100)
        {
            return ai.GameTime > (count + 1) * spawnEveryMinutes * Global.TICKS_PER_MIN && player.LandArea > (count + 1) * spawnEveryTotalLand && ai.Chance(chance);
        }

        CheckResult CheckBuilding(AI ai, Game game, Player player, int intelligence, Building.Type type)
        {
            // While coal or iron is missing, the miners are only used for that.
            if (type >= Building.Type.StoneMine && type <= Building.Type.GoldMine)
            {
                var missingMineral = ai.GetMissingMineral(game);

                if (missingMineral != Map.Minerals.None && MineralFromMine[type - Building.Type.StoneMine] != missingMineral)
                    return CheckResult.NotNeeded;
            }

            int count = (int)player.GetTotalBuildingCount(type);

            if (count == 0)
            {
                switch (type)
                {
                    // these are essential buildings
                    case Building.Type.Lumberjack:
                    case Building.Type.Sawmill:
                    case Building.Type.Stonecutter:
                        return NeedBuilding(ai, game, player, type);
                }
            }

            // Don't build new buildings while the emergency program is active.
            // The essential buildings are handled above.
            if (player.EmergencyProgramActive)
                return CheckResult.NotNeeded;

            // Ensure there is a source for planks and stones before building more
            if (type != Building.Type.Lumberjack && type != Building.Type.Sawmill &&
                (player.GetCompletedBuildingCount(Building.Type.Sawmill) == 0 ||
                 player.GetCompletedBuildingCount(Building.Type.Lumberjack) == 0))
            {
                if ((ai.HardTimes && game.GetResourceAmountInInventories(player, Resource.Type.Plank) < 5) ||
                    player.GetIncompleteBuildingCount(Building.Type.Sawmill) == 0 ||
                    player.GetIncompleteBuildingCount(Building.Type.Lumberjack) == 0)
                    return CheckResult.NotNeeded;
            }
            if (type != Building.Type.Stonecutter && type != Building.Type.StoneMine &&
                (player.GetCompletedBuildingCount(Building.Type.Stonecutter) == 0 &&
                 player.GetCompletedBuildingCount(Building.Type.StoneMine) == 0))
            {
                if ((ai.HardTimes && game.GetResourceAmountInInventories(player, Resource.Type.Plank) < 3) ||
                    (player.GetIncompleteBuildingCount(Building.Type.Stonecutter) == 0 &&
                    player.GetIncompleteBuildingCount(Building.Type.StoneMine) == 0))
                {
                    if (ai.GameTime < 10 * Global.TICKS_PER_MIN && player.GetResourceCount(Resource.Type.Stone) < 10 &&
                        game.Map.FindFirstInTerritory(player.Index, FindStoneNear) != null)
                        return CheckResult.NotNeeded;
                }
            }

            // Frollin will plan one more hut alongside the opening workshops.
            // Leave enough for the next essential site and a replacement guard.
            long siteLimit = 3 + ai.BuildingFocus + Math.Min(10, ai.GameTime / (30 * Global.TICKS_PER_MIN));
            if (type == Building.Type.Hut && AllowsExtraHutSite(player) &&
                count is 1 or 2 && !ai.HardTimes && game.GetFreeKnightCount(player) >= 2 &&
                ai.HasResourcesForBuilding(type, sparePlanks: 8, spareStones: 4))
                siteLimit++;
            if (player.IncompleteBuildingCount > siteLimit)
                return CheckResult.NotNeeded;

            // Our focus must be to get a coal and iron mine running as we need steel.
            // We also need a food source.
            if (ai.HardTimes)
            {
                switch (type)
                {
                    case Building.Type.Fisher:
                        if (count == 0 && game.HasAnyOfBuildingCompletedOrMaterialsAtPlace(player, Building.Type.Forester) &&
                            game.Map.FindFirstInTerritory(player.Index, FindFishNear) != null) // fish present
                            return CheckResult.Needed;
                        break;
                    case Building.Type.Farm:
                        if (count == 0)
                            return NeedBuilding(ai, game, player, type);
                        break;
                    case Building.Type.Mill:
                        if (count == 0 && player.GetCompletedBuildingCount(Building.Type.Farm) != 0)
                            return CheckResult.Needed;
                        break;
                    case Building.Type.Baker:
                        if (count == 0 && player.GetTotalBuildingCount(Building.Type.Mill) != 0)
                            return CheckResult.Needed;
                        break;
                    case Building.Type.Hut:
                        // The mission switches hold in hard times too (R3-Core item 1).
                        if (ai.CanBuildMilitaryBuilding(type) && CanBuildMilitary(ai, game, player) &&
                            player.GetIncompleteBuildingCount(Building.Type.Hut) == 0 &&
                            game.HasAnyOfBuildingCompletedOrMaterialsAtPlace(player, Building.Type.Forester) &&
                            !game.GetPlayerBuildings(player, Building.Type.Hut).Any(building => !building.HasKnight())
                            && ai.GameTime > count * 180 * Global.TICKS_PER_SEC && game.GetPossibleFreeKnightCount(player) > 0)
                            return CheckResult.Needed;
                        break;
                    case Building.Type.CoalMine:
                        if (count == 0)
                            return CheckResult.Needed;
                        break;
                    case Building.Type.IronMine:
                        if (count == 0)
                            return CheckResult.Needed;
                        break;
                    case Building.Type.Forester:
                        if (count == 0)
                            return CheckResult.Needed;
                        break;
                    case Building.Type.SteelSmelter:
                        if (count == 0 &&
                            (game.GetResourceAmountInInventories(player, Resource.Type.Coal) != 0 || player.GetCompletedBuildingCount(Building.Type.CoalMine) != 0) &&
                            (game.GetResourceAmountInInventories(player, Resource.Type.IronOre) != 0 || player.GetCompletedBuildingCount(Building.Type.IronMine) != 0))
                            return CheckResult.Needed;
                        break;
                    case Building.Type.WeaponSmith:
                        if (count == 0 && (player.GetCompletedBuildingCount(Building.Type.SteelSmelter) != 0 ||
                            game.GetResourceAmountInInventories(player, Resource.Type.Steel) != 0))
                            return NeedBuilding(ai, game, player, type);
                        break;
                }

                return CheckResult.NotNeeded;
            }

            int numIncompleteBuildings = game.GetPlayerBuildings(player).Count(building => !building.IsDone);
            int numPossileAdditionalBuildings = type == Building.Type.Hut ? ai.ExpandFocus / 2 + Math.Max(0, (int)player.LandArea / 50) : 0;

            if (numIncompleteBuildings > 2 + numPossileAdditionalBuildings + player.LandArea / 200 + ai.GameTime / (20 * Global.TICKS_PER_MIN) + Math.Max(ai.ExpandFocus - 1, ai.BuildingFocus))
                return CheckResult.NotNeeded;

            // Re-evaluate supply against current demand before the ordinary
            // time-based expansion. Do not queue duplicate or unstaffed sites.
            if (game.StrategicAI && count == 1 && intelligence > 0 &&
                type is Building.Type.Lumberjack or Building.Type.Sawmill or Building.Type.Stonecutter &&
                player.GetCompletedBuildingCount(type) == 1 && player.GetCompletedBuildingCount(Building.Type.Hut) > 0 &&
                numIncompleteBuildings >= 2 && !player.FightingAtGate(player.CastlePosition))
            {
                int effort = AIStrategy.Effort(game, (uint)intelligence);
                var need = AIStrategy.Bottleneck(effort,
                    (int)game.GetResourceAmountInInventories(player, Resource.Type.Plank),
                    (int)game.GetResourceAmountInInventories(player, Resource.Type.Lumber),
                    (int)game.GetResourceAmountInInventories(player, Resource.Type.Stone));
                if (type == need)
                    return NeedBuilding(ai, game, player, type);
            }

            // If we can't produce knights and don't have any left, we won't build
            // several buildings until we have a weaponsmith. Otherwise we might
            // run out of space for large buildings and therefore a weaponsmith.
            bool hasKnightRequirements = ai.HasRequirementsForKnights(game);

            switch (type)
            {
                case Building.Type.Lumberjack:
                    if (TestBuilding(count, ai, game, player, 45 - ai.ConstructionMaterialFocus * 7, 55 - ai.ConstructionMaterialFocus * 10, 75))
                    {
                        if (game.GetResourceAmountInInventories(player, Resource.Type.Plank) < 70 + ai.ConstructionMaterialFocus * ai.ConstructionMaterialFocus * 40 - count * 3)
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.Forester:
                    {
                        int lumberjackCount = (int)player.GetTotalBuildingCount(Building.Type.Lumberjack);

                        if (count < lumberjackCount + ai.ConstructionMaterialFocus && TestBuilding(count, ai, game, player, 30 - ai.ConstructionMaterialFocus * 7, 60 - ai.ConstructionMaterialFocus * 20, 50))
                        {
                            return NeedBuilding(ai, game, player, type);
                        }
                    }
                    break;
                case Building.Type.Stonecutter:
                    if (TestBuilding(count, ai, game, player, 110 - ai.ConstructionMaterialFocus * 32, 100 - ai.ConstructionMaterialFocus * 20, 75))
                    {
                        if (game.GetResourceAmountInInventories(player, Resource.Type.Stone) < 50 + ai.ConstructionMaterialFocus * ai.ConstructionMaterialFocus * 30 - count * 5)
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.Sawmill:
                    {
                        int lumberjackCount = (int)player.GetTotalBuildingCount(Building.Type.Lumberjack);

                        if (count < lumberjackCount * 3 - ai.ConstructionMaterialFocus && TestBuilding(count, ai, game, player, 120 - ai.ConstructionMaterialFocus * 10, 400 - ai.ConstructionMaterialFocus * 15, 30))
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.Hut:
                case Building.Type.Tower:
                case Building.Type.Fortress:
                    {
                        // TODO: large military buildings should be placed near important buildings or near to an enemy to start fights (depending on AI character)

                        if (game.GetPossibleFreeKnightCount(player) == 0)
                            return CheckResult.NotNeeded;

                        var numHuts = player.GetTotalBuildingCount(Building.Type.Hut);
                        var numTowers = player.GetTotalBuildingCount(Building.Type.Tower);
                        var numFortresses = player.GetTotalBuildingCount(Building.Type.Fortress);

                        var percHut = ai.GetMilitaryBuildingPercentage(Building.Type.Hut);
                        var percTower = ai.GetMilitaryBuildingPercentage(Building.Type.Tower);
                        var percFortress = ai.GetMilitaryBuildingPercentage(Building.Type.Fortress);

                        uint numHutsPerTower = 32u - (uint)Math.Ceiling(2.0 * (percTower + 50.0) / percHut); // 10-30
                        uint numHutsPerFortress = 48u - (uint)Math.Ceiling(4.0 * (percFortress + 20.0) / percHut); // 16-46
                        ai.ApplyCampaignDefences(ref numHutsPerTower, ref numHutsPerFortress);

                        if (numHuts < numHutsPerTower + numTowers * numHutsPerTower)
                        {
                            if (type != Building.Type.Hut)
                                return CheckResult.NotNeeded;
                        }
                        else if (numHuts < numHutsPerFortress + numFortresses * numHutsPerFortress)
                        {
                            if (type == Building.Type.Fortress)
                                return CheckResult.NotNeeded;
                        }

                        if (!ai.CanBuildMilitaryBuilding(type))
                            return CheckResult.NotNeeded;

                        // Expanding to coal or iron has priority as without them no knights can be trained.
                        if (type == Building.Type.Hut && CanBuildMilitary(ai, game, player) &&
                            player.GetIncompleteBuildingCount(Building.Type.Hut) == 0 &&
                            player.GetIncompleteBuildingCount(Building.Type.Tower) == 0 &&
                            player.GetIncompleteBuildingCount(Building.Type.Fortress) == 0)
                        {
                            var missingMineral = ai.GetMissingMineral(game);

                            if (missingMineral != Map.Minerals.None && !ai.HasMineralInTerritory(game, missingMineral) &&
                                (!SeaStrategy.Sails(game) || ai.GetMineralTargets(game, missingMineral).Count != 0))
                                return NeedBuilding(ai, game, player, type);
                        }

                        // Leave enough knights to answer an attack.
                        if (!GuardStrategy.CanSparePost(player, ai.ExpandFocus))
                            return CheckResult.NotNeeded;

                        // Retain expansion for scarce minerals and objective posts,
                        // but do not turn every spare plank into another garrison.
                        if (game.Project != null && ai.MilitaryBuildingCount >= 9 + ai.ExpandFocus * 2 &&
                            !game.CanFoundMonument(player.Index, type))
                            return CheckResult.NotNeeded;

                        int focus = Misc.Max(ai.MilitaryFocus, (ai.DefendFocus + 1) / 2, ai.ExpandFocus) + (ai.MilitaryFocus + ai.DefendFocus + ai.ExpandFocus) / 4;

                        if (focus == 0 && numHuts == 0)
                            focus = 1;

                        float gameTimeFactor = ai.GameTime / (10.0f * Global.TICKS_PER_MIN); // increases every 10 minutes
                        gameTimeFactor = Math.Min(100.0f, gameTimeFactor * gameTimeFactor); // 10 min -> 1, 20 min -> 4, 30 min -> 9, 40 min -> 16, ... 100 min -> 100
                        long numPerLand = (focus * 50 + player.LandArea * 3 - 400) / (200 - Misc.Round(gameTimeFactor));
                        long numPerTime = (focus + 1) * Misc.Round(gameTimeFactor / (12 - ai.Aggressivity * 2));

                        if (CanBuildMilitary(ai, game, player) &&
                            count < focus + numPerLand + numPerTime &&
                            ai.GameTime > (90 - intelligence - focus * 15 - ai.Aggressivity * 5) * Global.TICKS_PER_SEC)
                        {
                            return NeedBuilding(ai, game, player, type);
                        }

                        break;
                    }
                case Building.Type.CoalMine:
                    if (count < 1 && ai.GameTime > (30 - Misc.Max(ai.GoldFocus, ai.SteelFocus, ai.MilitaryFocus) * 10 - intelligence / 7) * 5 * Global.TICKS_PER_SEC)
                    {
                        return NeedBuilding(ai, game, player, type);
                    }
                    else if (count > 0 && count < Math.Max(0, (ai.GameTime - 30 * Global.TICKS_PER_MIN) / ((80 - Misc.Max(ai.GoldFocus, ai.SteelFocus, ai.MilitaryFocus) * 10) * Global.TICKS_PER_MIN)))
                    {
                        uint numIronMines = player.GetCompletedBuildingCount(Building.Type.IronMine);
                        uint numGoldMines = player.GetCompletedBuildingCount(Building.Type.GoldMine);
                        uint numWeaponSmiths = player.GetCompletedBuildingCount(Building.Type.WeaponSmith);

                        var maxNeededCoalMines = Math.Max(2, 1 + (numIronMines + ai.SteelFocus / 2) + (numGoldMines + ai.GoldFocus / 2) + (numWeaponSmiths + ai.MilitaryFocus / 2));

                        if (count < maxNeededCoalMines)
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.IronMine:
                    if (count < 1 && ai.GameTime > (33 - Math.Max(ai.SteelFocus, ai.MilitaryFocus) * 10 - intelligence / 8) * 5 * Global.TICKS_PER_SEC)
                    {
                        return NeedBuilding(ai, game, player, type);
                    }
                    else if (count > 0 && count < Math.Max(0, (ai.GameTime - 30 * Global.TICKS_PER_MIN) / ((100 - Misc.Max(ai.SteelFocus, ai.MilitaryFocus) * 10) * Global.TICKS_PER_MIN)))
                    {
                        uint numCoalMines = player.GetCompletedBuildingCount(Building.Type.CoalMine);

                        var maxNeededIronMines = Math.Max(2, 1 + (numCoalMines + Misc.Max(ai.SteelFocus, ai.MilitaryFocus) / 2));

                        if (count < maxNeededIronMines)
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.GoldMine:
                    if (count < 1 && ai.GameTime > (45 - Math.Max(ai.GoldFocus, ai.MilitaryFocus - 1) * 7 - intelligence / 9) * 5 * Global.TICKS_PER_SEC)
                    {
                        return NeedBuilding(ai, game, player, type);
                    }
                    else if (count > 0 && count < Math.Max(0, (ai.GameTime - 30 * Global.TICKS_PER_MIN) / ((160 - Misc.Max(ai.GoldFocus, ai.MilitaryFocus - 1) * 10) * Global.TICKS_PER_MIN)))
                    {
                        uint numCoalMines = player.GetCompletedBuildingCount(Building.Type.CoalMine);

                        var maxNeededGoldMines = Math.Max(2, 1 + (numCoalMines + Misc.Max(ai.GoldFocus, ai.MilitaryFocus) / 2));

                        if (count < maxNeededGoldMines)
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.StoneMine:
                    if (count < 1 && ai.GameTime > (120 - Math.Max(ai.BuildingFocus, ai.ConstructionMaterialFocus) * 20 - intelligence / 10) * 5 * Global.TICKS_PER_SEC)
                    {
                        if (ai.ConstructionMaterialFocus == 2 || player.GetResourceCount(Resource.Type.Stone) < 45 - ai.ConstructionMaterialFocus * 15)
                            return NeedBuilding(ai, game, player, type);
                    }
                    else if (count > 0 && count < Math.Max(0, (ai.GameTime - 40 * Global.TICKS_PER_MIN) / ((200 - ai.ConstructionMaterialFocus * 15) * Global.TICKS_PER_MIN)))
                    {
                        uint numSawMills = player.GetCompletedBuildingCount(Building.Type.Sawmill);

                        var maxNeededStoneMines = Math.Max(2, 1 + (numSawMills + ai.ConstructionMaterialFocus / 2));

                        if (count < maxNeededStoneMines)
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.Farm:
                case Building.Type.Mill:
                case Building.Type.Baker:
                case Building.Type.PigFarm:
                case Building.Type.Butcher:
                case Building.Type.Fisher:
                    if (!hasKnightRequirements)
                        return CheckResult.NotNeeded;
                    // A second fishing hut only when there really is fish.
                    // If the site search fails the ordinary food chain still runs.
                    if (type == Building.Type.Fisher && WantsFishingHut(player, count, ai.GameTime) &&
                        ai.HasResourcesForBuilding(type, sparePlanks: 4, spareStones: 2) &&
                        game.Map.FindFirstInTerritory(player.Index, FindFishNear) != null)
                        return NeedBuilding(ai, game, player, type);
                    if (ai.GameTime > (120 - Math.Max(ai.FoodFocus, ai.BuildingFocus) * 15) * Global.TICKS_PER_SEC && NeedFoodBuilding(ai, game, player, type))
                        return NeedBuilding(ai, game, player, type);
                    break;
                case Building.Type.SteelSmelter:
                    {
                        if (count != 0 && player.GetTotalBuildingCount(Building.Type.WeaponSmith) == 0)
                            return CheckResult.NotNeeded;

                        if (count < player.GetCompletedBuildingCount(Building.Type.IronMine) * Math.Max(2, ai.SteelFocus + 1) &&
                            ai.HasResourcesForBuilding(type, sparePlanks: 2, spareStones: 1))
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.GoldSmelter:
                    {
                        if (!hasKnightRequirements)
                            return CheckResult.NotNeeded;

                        if (count == 0 && WantsEarlySmelter(player,
                            game.GetResourceAmountInInventories(player, Resource.Type.GoldOre),
                            game.GetResourceAmountInInventories(player, Resource.Type.Coal)) &&
                            ai.HasResourcesForBuilding(type, sparePlanks: 6, spareStones: 4))
                            return NeedBuilding(ai, game, player, type);

                        if (count < player.GetCompletedBuildingCount(Building.Type.GoldMine) * (ai.GoldFocus + 2) &&
                            ai.HasResourcesForBuilding(type, sparePlanks: 2, spareStones: 1) &&
                            TestBuilding(count, ai, game, player, 80 - ai.GoldFocus * 10, 50 - ai.GoldFocus * 5, 20))
                            return NeedBuilding(ai, game, player, type);
                        else if (count < 1 && game.GetResourceAmountInInventories(player, Resource.Type.GoldOre) >= 35 - ai.GoldFocus * 16)
                        {
                            // Gold focus: 0 -> min 35 ore, 1 -> min 19 ore, 2 -> min 3 ore
                            if (ai.GameTime > (60 - ai.GoldFocus * 20) * Global.TICKS_PER_MIN)
                                return NeedBuilding(ai, game, player, type);
                        }
                    }
                    break;
                case Building.Type.WeaponSmith:
                    {
                        if (count == 0)
                        {
                            if (player.GetCompletedBuildingCount(Building.Type.SteelSmelter) > 0)
                            {
                                return NeedBuilding(ai, game, player, type);
                            }
                            else if (game.GetResourceAmountInInventories(player, Resource.Type.Coal) >= 10 && game.GetResourceAmountInInventories(player, Resource.Type.Steel) >= 10 &&
                                ai.GameTime > (10 - Misc.Max(ai.MilitaryFocus, ai.ExpandFocus, ai.DefendFocus - 1, ai.Aggressivity - 1) - game.AIRandomInt() % 3) * Global.TICKS_PER_MIN)
                            {
                                return NeedBuilding(ai, game, player, type);
                            }
                        }

                        if (count < Math.Min(player.GetCompletedBuildingCount(Building.Type.CoalMine) + 1, player.GetCompletedBuildingCount(Building.Type.SteelSmelter)))
                            return NeedBuilding(ai, game, player, type);
                    }
                    break;
                case Building.Type.Stock:
                    if (!hasKnightRequirements)
                        return CheckResult.NotNeeded;

                    if (count < (game.Map.Size + 1) / 2 + ai.BuildingFocus &&
                        count < ((int)player.LandArea + ai.BuildingFocus * 300) / 1200 && ai.GameTime > 60 - ai.BuildingFocus * 8 * Global.TICKS_PER_MIN &&
                        player.GetCompletedBuildingCount(Building.Type.WeaponSmith) > count &&
                        ai.Chance(50 + ai.BuildingFocus * 25))
                        return NeedBuilding(ai, game, player, type);
                    break;
            }

            return CheckResult.NotNeeded;
        }

        bool NeedFoodBuilding(AI ai, Game game, Player player, Building.Type type)
        {
            // TODO: Fishers can't be build in any case or on any map.
            // Therefore the ratio for food end buildings need adjustment in this case.
            // Otherwise no new food chains will be build.

            int numberOfMines = game.GetPlayerBuildings(player).Where(building =>
                building.BuildingType == Building.Type.CoalMine ||
                building.BuildingType == Building.Type.IronMine ||
                building.BuildingType == Building.Type.GoldMine ||
                building.BuildingType == Building.Type.StoneMine).Count();
            int numberOfFishers = (int)player.GetTotalBuildingCount(Building.Type.Fisher);
            int numberOfFarms = (int)player.GetTotalBuildingCount(Building.Type.Farm);
            int numberOfCompletedFarms = (int)player.GetCompletedBuildingCount(Building.Type.Farm);
            int numberOfMills = (int)player.GetTotalBuildingCount(Building.Type.Mill);
            int numberOfBakers = (int)player.GetTotalBuildingCount(Building.Type.Baker);
            int numberOfPigFarms = (int)player.GetTotalBuildingCount(Building.Type.PigFarm);
            int numberOfButchers = (int)player.GetTotalBuildingCount(Building.Type.Butcher);
            // If there are no mines and some game time has passed
            // the AI will at least build one of its favorite food source chain.
            if (numberOfMines == 0)
            {
                if (ai.GameTime >= (25 - ai.FoodFocus * 4 - (type == Building.Type.Fisher ? 5 : 0)) * Global.TICKS_PER_MIN)
                {
                    switch (type)
                    {
                        case Building.Type.Fisher:
                            if (numberOfFishers == 0 && ai.GetFoodSourcePriority(0) == 2)
                                return true;
                            break;
                        case Building.Type.Farm:
                            if (numberOfFarms == 0 && ai.GetFoodSourcePriority(0) != 2)
                                return true;
                            break;
                        case Building.Type.Mill:
                            if (numberOfCompletedFarms != 0 && numberOfMills < Math.Max(1, ai.FoodFocus) && ai.GetFoodSourcePriority(1) == 2 &&
                                game.GetResourceAmountInInventories(player, Resource.Type.Plank) > 3)
                                return true;
                            break;
                        case Building.Type.Baker:
                            if (numberOfMills != 0 && numberOfBakers == 0 && ai.GetFoodSourcePriority(1) == 2)
                                return true;
                            break;
                        case Building.Type.PigFarm:
                            if (numberOfCompletedFarms != 0 && numberOfPigFarms < 2 + ai.FoodFocus && ai.GetFoodSourcePriority(2) == 2 &&
                                game.GetResourceAmountInInventories(player, Resource.Type.Plank) > 4)
                                return true;
                            break;
                        case Building.Type.Butcher:
                            if (numberOfPigFarms != 0 && numberOfButchers == 0 && ai.GetFoodSourcePriority(2) == 2)
                                return true;
                            break;
                    }
                }

                return false;
            }

            int numPossibleMines = numberOfFishers + numberOfButchers * 3 + numberOfBakers * 2;
            int numMineDifference = ai.FoodFocus + numberOfMines - numPossibleMines;

            if (numMineDifference <= 0)
            {
                return false;
            }
            else
            {
                int numFoodEndBuildings = numberOfFishers + numberOfBakers + numberOfButchers;

                switch (type)
                {
                    case Building.Type.Fisher:
                        if (numFoodEndBuildings == 0)
                            return ai.GetFoodSourcePriority(0) == 2;
                        return (float)numberOfFishers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(0) / 100.0f;
                    case Building.Type.Mill:
                        if (numberOfMills > 1 + numberOfBakers * 2)
                            return false;
                        if (numberOfCompletedFarms == 0 && game.GetResourceAmountInInventories(player, Resource.Type.Wheat) < 10)
                            return false;
                        if (numberOfMills < numberOfBakers * 2)
                            return true;
                        if (numFoodEndBuildings == 0 && numberOfMills == 0)
                            return ai.GetFoodSourcePriority(1) == 2;
                        return (float)numberOfBakers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(1) / 100.0f;
                    case Building.Type.Baker:
                        if (numberOfMills == 0)
                            return false;
                        if (numFoodEndBuildings == 0)
                            return ai.GetFoodSourcePriority(1) == 2;
                        return (float)numberOfBakers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(1) / 100.0f;
                    case Building.Type.PigFarm:
                        if (numberOfPigFarms > 2 + numberOfButchers * 6)
                            return false;
                        if (numberOfCompletedFarms == 0 && game.GetResourceAmountInInventories(player, Resource.Type.Wheat) < 10)
                            return false;
                        if (numberOfPigFarms < numberOfButchers * 6)
                            return true;
                        if (numFoodEndBuildings == 0 && numberOfPigFarms == 0)
                            return ai.GetFoodSourcePriority(2) == 2;
                        return (float)numberOfButchers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(2) / 100.0f;
                    case Building.Type.Butcher:
                        if (numberOfPigFarms == 0)
                            return false;
                        if (numFoodEndBuildings == 0)
                            return ai.GetFoodSourcePriority(2) == 2;
                        return (float)numberOfButchers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(2) / 100.0f;
                    case Building.Type.Farm:
                        {
                            int numNeeded = numberOfMills * 2 + (numberOfPigFarms + 5) / 6;

                            if (game.BalanceRulesV5 && player.NeedsMilitaryBeer &&
                                player.GetCompletedBuildingCount(Building.Type.Brewery) > 0)
                                ++numNeeded;
                            if (numNeeded > numberOfFarms)
                                return true;

                            if (numFoodEndBuildings == 0)
                            {
                                if (numberOfFarms == 0)
                                    return ai.GetFoodSourcePriority(0) != 2;

                                return false;
                            }

                            /*if (ai.GetFoodSourcePriority(1) == 2)
                                return (float)numberOfButchers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(2) / 100.0f;
                            else if (ai.GetFoodSourcePriority(2) == 2)
                                return (float)numberOfBakers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(1) / 100.0f;
                            else
                            {
                                return (float)numberOfBakers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(1) / 100.0f ||
                                    (float)numberOfButchers / numFoodEndBuildings < ai.GetFoodSourcePriorityInPercentage(2) / 100.0f;
                            }*/

                            return false;
                        }
                }
            }

            return false;
        }

        static bool FindFish(Map map, MapPos position)
        {
            return map.IsInWater(position) && map.GetResourceFish(position) > 0u;
        }

        static Map.FindData FindFishNear(Map map, MapPos position)
        {
            var foundPosition = map.FindSpotNear(position, 4, FindFish, static (_, _) => 0);

            return new Map.FindData()
            {
                Success = foundPosition != Global.INVALID_MAPPOS,
                Data = foundPosition
            };
        }

        static bool FindStone(Map map, MapPos position)
        {
            return map.HasStonecuttingAccess(position);
        }

        static Map.FindData FindStoneNear(Map map, MapPos position)
        {
            var foundPosition = map.FindSpotNear(position, 4, FindStone, static (_, _) => 0);

            return new Map.FindData()
            {
                Success = foundPosition != Global.INVALID_MAPPOS,
                Data = foundPosition
            };
        }
    }
}
