using System;
using System.Collections.Generic;
using System.Linq;
using Wimpeltal.UI;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal;

internal sealed partial class SettlementAdvisor
{
    Serf nearCastle, congested;
    int castleLoad = -1, congestion;

    void ConsiderCarrier(Serf carrier)
    {
        if (!game.Unlocked(3) || carrier.IsAdvancedCarrier || carrier.IsWaitingForTraining) return;
        int load = carrier.GetCarrierRoadBacklog(out var endpoint);
        if (endpoint == null || !land.Contains(endpoint.Index) || carrier.FeedsAJam) return;
        if (load >= Serf.OverloadedRoadBacklog && load > congestion)
        {
            congestion = load;
            congested = carrier;
        }
        else if (load > castleLoad && (load != 0 || carrier.SerfState is Serf.State.Transporting or Serf.State.Delivering)
            && map.Distance(carrier.Position, map.MoveDownRight(castle.Position)) <= 3)
        {
            castleLoad = load;
            nearCastle = carrier;
        }
    }

    void CheckTraffic()
    {
        if (!game.Unlocked(3)) return;
        var house = buildings.FirstOrDefault(b => b.BuildingType == Works.Residence && !b.IsDone);
        if (!Basics && !Developing && activeBuildings < 7 && game.GameTime < 20 * 60) CheckEarlySpending();
        var carrier = congested ?? nearCastle;
        if (carrier == null) return;
        if (buildings.Any(b => b.CanTrainCarrier && !b.HasTrainingCarrier && land.Contains(b.FlagIndex)) &&
            carrier.FindTrainingResidence() != null)
            Suggest(congested != null ? "promote" : "promoteCastle", carrier.Position,
                congested != null ? 85 + Math.Min(8, congestion) : 44, subject: carrier.Index);
        else if (congested != null && house == null && CanExpand)
            Build("residence", Works.Residence, 76 + Math.Min(8, congestion), carrier.Position, byLand: true);
    }

    // A warning must come before a road order for the same site. Never ask
    // them to tear down a finished building, a project or a protected order.
    void CheckEarlySpending()
    {
        if (Any(Works.Lumberjack) && Any(Works.Sawmill) && (Any(Works.Stonecutter) || Any(Works.StoneMine))) return;
        int houses = planned[(int)Works.Residence];
        bool optional = !game.HasMissionGoals || !Goals.Any(g => g.Key == "Residence");
        bool Surplus(Works type) => type switch
        {
            Works.Residence => houses > 1 && congested == null,
            Works.TrainingArena => !Developing && buildings.All(b => b.BuildingType != Works.TrainingArena || !b.IsDone) && activePosts < 2,
            Works.WeaponSmith or Works.GoldSmelter or Works.SteelSmelter or Works.Bowyer or
            Works.Brewery or Works.Mill or Works.Baker or Works.PigFarm or Works.Butcher =>
                !Developing && finished[(int)type] == 0,
            _ => false
        };
        var candidate = buildings.Where(b => !b.IsDone && !b.IsMonument && !b.ConstructionPriority &&
                planned[(int)b.BuildingType] >= 2 && Surplus(b.BuildingType) && !b.FrameFinished &&
                game.BuildingAvailableTo(b.BuildingType, player) && !game.HasBridgeBank(map.MoveDownRight(b.Position)) &&
                (!game.HasMissionGoals || !Goals.Any(g => g.Key == b.BuildingType.ToString() && g.Target >= planned[(int)b.BuildingType])) &&
                FlagDemolition.ForBuilding(b, player) is { Action: FlagDemolition.Effect.Keep or FlagDemolition.Effect.Remove })
            .OrderBy(b => b.Progress)
            .ThenBy(b => b.GetResourceCountInStock(0) + b.GetResourceCountInStock(1))
            .ThenBy(b => b.GetRequestedInStock(0) + b.GetRequestedInStock(1))
            .ThenByDescending(b => b.Index).FirstOrDefault();
        if (candidate != null)
        {
            Suggest(candidate.BuildingType == Works.Residence ? "cancelHouse" : "cancelExtra", candidate.Position, 115);
            return;
        }
        if (houses == 0 || !optional || congested != null || hints.Any(h => h.Key == "prioritize")) return;
        var home = buildings.LastOrDefault(b => b.BuildingType == Works.Residence && !b.IsMonument);
        if (home != null) Suggest(houses > 1 ? "earlyHouses" : "earlyResidence", home.Position, houses > 1 ? 109 : 101);
    }

    void CheckRoads()
    {
        if (!buildings.Any(b => !Connected(b))) return;
        // A bridge under construction already solves the connection. A remote
        // warehouse can supply its own settlement without a road to the keep.
        var served = new HashSet<uint>();
        Connect(castle, served, anticipateBridges: true);
        foreach (var b in buildings)
            if (b.BuildingType is Works.Stock or Works.Harbour && b.IsDone && b.Inventory != null)
                Connect(b, served, anticipateBridges: true);
        foreach (var b in buildings)
        {
            if (served.Contains(b.FlagIndex) || b.BuildingType == Works.Harbour && game.IsOutpost(b.Index) || dryFisheries.Contains(b.Index) ||
                game.GetFlag(b.FlagIndex) is not { } flag) continue;
            if (hints.Any(h => h.Key is "cancelHouse" or "cancelExtra" &&
                game.GetBuildingAtPosition(h.Position)?.BuildingType == b.BuildingType ||
                h.Position == b.Position && h.Key is "earlyResidence" or "earlyHouses" or "earlyArena")) continue;
            if (!Approaches.TryGetValue(flag.Position, out var route)) continue;
            int priority = b.IsDone || b.BuildingType is Works.Lumberjack or Works.Sawmill or Works.Stonecutter ? 100 : 81;
            if (hints.Any(h => h.Key == "road" && h.Priority >= priority)) continue;
            // Only mark a second flag if tapping it actually reaches the supplied network by land.
            var trace = new Road();
            trace.Start(flag.Position);
            var destination = game.GetFlag(route.Root).Position;
            var road = Viewport.FindRoadRoute(player, trace, destination);
            uint end = 0;
            bool water = false;
            bool direct = road is { Valid: true, Length: > 0 and <= 9 } &&
                game.CanBuildRoad(road, player, ref end, ref water) == 1 && end == destination && !water;
            Suggest("road", flag.Position, priority, end: direct ? end : Global.INVALID_MAPPOS);
        }
    }
}
