/*
 * AIStateAdjustSettings.cs - AI state for adjusting settings
 *
 * Copyright (C) 2019  Robert Schneckenhaus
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
using System.Linq;

namespace Wimpeltal.AIStates
{
    class AIStateAdjustSettings : AIState
    {
        public AIStateAdjustSettings()
            : base(AI.State.AdjustSettings)
        {

        }

        internal static void AdjustCampaignTransport(Game game, Player player, uint skill)
        {
            if (game.Project == null || !player.IsAI) return;
            player.ResetFlagPriority();
            if (skill < 18 || player.EmergencyProgramActive || !game.GetPlayerFlags(player).Any(f => !f.HasEmptySlot())) return;
            bool Needs(string key) => game.RemainingProduction(player.Index, key) > 0;
            void Expedite(Resource.Type resource) => player.MoveTransportItemPriority(true, true, player.GetFlagPriorities(), resource);
            if (Needs("GoldBar")) Expedite(Resource.Type.GoldOre);
            if (Needs("Steel") || Needs("Sword") || Needs("Shield")) Expedite(Resource.Type.IronOre);
            if (Needs("Plank")) Expedite(Resource.Type.Lumber);
            if (Needs("Bread") || Needs("Beer")) Expedite(Resource.Type.Wheat);
            if (Needs("Bread")) Expedite(Resource.Type.Flour);
        }

        public override void Update(AI ai, Game game, Player player, PlayerInfo playerInfo, int tick)
        {
            // knight occupation setting 
            int numFreeKnights = game.GetPossibleFreeKnightCount(player);
            int highKnightOccupationPreference = Misc.Max(ai.ExpandFocus, ai.DefendFocus, ai.Aggressivity, (ai.MilitarySkill + 1) / 2, (ai.MilitaryFocus + 1) / 2);

            // Use the actual reserve to man the front. Leave enough free
            // knights to claim new outposts and replace losses.
            int effort = AIStrategy.Effort(game, playerInfo.Intelligence);
            if (effort > 0 && !ai.HardTimes && ai.CanAttack && player.HasCastle &&
                numFreeKnights >= 48 - AIStrategy.Scale(effort, 30))
                highKnightOccupationPreference = 2;

            if (highKnightOccupationPreference != 0)
            {
                if (highKnightOccupationPreference == 2 && numFreeKnights < 5)
                {
                    highKnightOccupationPreference = 0;
                }
                else if (numFreeKnights < 10 - ai.Aggressivity + (ai.MilitarySkill + ai.DefendFocus + 1) / 2)
                {
                    --highKnightOccupationPreference;
                }
            }

            int defendingOrientation = Misc.Max(0, ai.DefendFocus - (ai.ExpandFocus + ai.Aggressivity + 1) / 2);

            if (RivalStrategy.CanManFront(ai, player) && ai.HardTimes)
            {
                player.SetKnightOccupations(0x00, 0x10, 0x42);
            }
            else if (GuardStrategy.Plans(player))
            {
                GuardStrategy.ManPosts(player, highKnightOccupationPreference == 2, ai.HardTimes);
            }
            else if (highKnightOccupationPreference == 0 || ai.HardTimes)
            {
                player.SetLowKnightOccupation();
            }
            else if (highKnightOccupationPreference == 1)
            {
                player.SetMediumKnightOccupation(defendingOrientation < 1);
            }
            else if (highKnightOccupationPreference == 2)
            {
                if (effort > 0 && numFreeKnights >= 50 - AIStrategy.Scale(effort, 30))
                    player.SetKnightOccupations(0x00, 0x20, 0x42);
                else
                    player.SetHighKnightOccupation(defendingOrientation < 2);
            }

            // Never drop a threatened castle to a single guard just because
            // the economy is struggling. Keep the normal expansion budget inland.
            if (player.UsesCastleStrategy && player.HasCastle &&
                game.StandingCastle(player) is { } castle &&
                (castle.ThreatLevel == Building.Front || castle.DefensivePatrolActive ||
                    player.FightingAtGate(castle.Position)))
                player.SetCastleKnightsWanted(castle.DefensivePatrolActive || player.FightingAtGate(castle.Position)
                    ? player.AssaultWatch(castle)
                    : AIStrategy.CastleWatch(game.GetKnightCountInInventories(player), effort, false));
            else if (ai.HardTimes || (numFreeKnights == 0 && player.GetTotalBuildingCount(Building.Type.WeaponSmith) == 0))
                player.SetCastleKnightsWanted(1u);
            else
            {
                uint additionalKnights = 0;

                if (game.GetPlayerBuildings(player).Count(building => building.IsMilitary() && !building.HasKnight()) == 0)
                {
                    // every 45-53 minutes (depending on intelligence) an additional knight should protect the castle (starting at 35 minutes)
                    additionalKnights = (uint)Misc.Max(0, (int)((ai.GameTime - 35 * Global.TICKS_PER_MIN) / ((53 - playerInfo.Intelligence / 5) * Global.TICKS_PER_MIN)));

                    // every 40-60 minutes (depending on focus) an additional knight should protect the castle
                    additionalKnights += (uint)(ai.GameTime / ((60 - Misc.Max(ai.DefendFocus, ai.MilitaryFocus, ai.MilitarySkill) * 10) * Global.TICKS_PER_MIN));
                }

                uint castleKnightsWanted = 3u + (uint)Misc.Max(ai.DefendFocus, ai.MilitaryFocus, ai.MilitarySkill) + additionalKnights;

                // The castle must not keep the knights which are needed to expand. So it keeps at most
                // a third of the knights in the inventories (at least 3 if there are more than 3).
                // Otherwise the castle took every new knight in longer games and the AI stopped expanding.
                int knightsInInventories = game.GetKnightCountInInventories(player);
                uint maxCastleKnights = knightsInInventories > 3 ? (uint)Math.Max(3, knightsInInventories / 3) : 1u;

                if (effort > 0 && player.FightingAtGate(player.CastlePosition))
                    castleKnightsWanted += (uint)AIStrategy.Scale(effort, 2);
                player.SetCastleKnightsWanted(Math.Min(castleKnightsWanted, maxCastleKnights));
            }

            // TODO: inventory serf/resource in/out modes

            // food distribution
            player.ResetFoodPriority();

            if (ai.HardTimes)
            {
                player.FoodCoalmine = ushort.MaxValue;
                player.FoodGoldmine = ushort.MinValue;
                player.FoodIronmine = ushort.MaxValue;
                player.FoodStonemine = ushort.MinValue;
            }
            else if ((ai.GoldFocus >= ai.SteelFocus || ai.ConstructionMaterialFocus >= ai.SteelFocus) && player.TotalKnightCount < 15 && game.GetPossibleFreeKnightCount(player) < 5)
            {
                // If gold or stone focus is higher than coal/iron focus and we don't have many knights yet and need some more,
                // we will distribute the food to iron and coal mines a bit longer.
                player.FoodCoalmine = ushort.MaxValue;
                player.FoodGoldmine = ushort.MinValue;
                player.FoodIronmine = ushort.MaxValue;
                player.FoodStonemine = ushort.MinValue;
            }
            else
            {
                int focusSum = ai.GoldFocus + System.Math.Max(ai.SteelFocus, ai.MilitaryFocus) + ai.ConstructionMaterialFocus + 4;

                float goldPerc = (ai.GoldFocus + 1) / (float)focusSum;
                float coalAndIronPerc = (System.Math.Max(ai.SteelFocus, ai.MilitaryFocus) + 1) / (float)focusSum;
                float stonePerc = (ai.ConstructionMaterialFocus + 1) / (float)focusSum;

                player.FoodGoldmine = (uint)Misc.Round(goldPerc * ushort.MaxValue);
                player.FoodCoalmine = (uint)Misc.Round(coalAndIronPerc * ushort.MaxValue);
                player.FoodIronmine = (uint)Misc.Round(coalAndIronPerc * ushort.MaxValue);
                player.FoodStonemine = (uint)Misc.Round(stonePerc * ushort.MaxValue);

                // TODO: Maybe adjust later a bit, depending on count of mine type and the total resource amount.
            }

            // Reserve meals for both inputs of the outstanding contract.
            if (game.Project != null && !player.EmergencyProgramActive)
            {
                bool gold = game.RemainingProduction(player.Index, "GoldBar") > 0;
                bool steel = game.RemainingProduction(player.Index, "Steel") > 0 ||
                    game.RemainingProduction(player.Index, "Sword") > 0 ||
                    game.RemainingProduction(player.Index, "Shield") > 0;
                if (gold || steel)
                {
                    uint priority = (uint)(40000 + AIStrategy.Scale(effort, 25000));
                    player.FoodCoalmine = System.Math.Max(player.FoodCoalmine, priority);
                    if (gold) player.FoodGoldmine = System.Math.Max(player.FoodGoldmine, priority);
                    if (steel) player.FoodIronmine = System.Math.Max(player.FoodIronmine, priority);
                }

                // Ease pressure on the roads before a stockpile crowds out
                // deliveries for the contract. Check again at the next update.
                if (playerInfo.Intelligence >= 18)
                {
                    // Starting supplies cannot fulfil a production objective.
                    bool Surplus(Resource.Type type, uint reserve) =>
                        game.GetResourceAmountInInventories(player, type) >= reserve &&
                        game.RemainingProduction(player.Index, GameInfo.GoalKey(type)) == 0;
                    if (Surplus(Resource.Type.Coal, 32)) player.FoodCoalmine = 0;
                    if (Surplus(Resource.Type.IronOre, 24)) player.FoodIronmine = 0;
                    if (Surplus(Resource.Type.GoldOre, 24)) player.FoodGoldmine = 0;
                    if (Surplus(Resource.Type.Stone, 40)) player.FoodStonemine = 0;
                }
            }
            if (game.Project != null) AdjustCampaignTransport(game, player, playerInfo.Intelligence);

            // The stock requests for construction, metalworking and grain
            // respond to actual demand in Building.Update for every player.

            // send strongest
            player.SendStrongest = ai.DefendFocus != 2 && (ai.MilitarySkill > 0 || ai.MilitaryFocus > ai.DefendFocus);

            // TODO: knight cycling

            Kill(ai);
        }
    }
}
