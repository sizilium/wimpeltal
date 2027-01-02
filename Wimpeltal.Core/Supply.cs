using System;

namespace Wimpeltal;

// Rule 37: the player divides the beer between inns and military posts, and the
// sliders for food and beer also count when a carrier picks up the next good.
public partial class Game
{
    internal bool SupplyRules { get; set; } = true;

    // Slightly ahead of the other goods, and only until the first unit has arrived.
    internal int SupplyBonus(uint owner, Resource.Type type, uint destination) =>
        RulesV68 && SupplyRules && type == Resource.Type.Steel && destination != 0 && Tribocks.Count > 0 &&
        GetFlag(destination) is { HasBuilding: false } bank && OpenYard(owner, bank.Position) is { Steel: > 0 }
            ? 8 :
        SupplyRules && destination != 0 &&
        (type is Resource.Type.Fish or Resource.Type.Meat or Resource.Type.Bread or Resource.Type.Beer ||
            RulesV46 && type is Resource.Type.Lumber or Resource.Type.Steel ||
            RulesV47 && type is Resource.Type.Coal or Resource.Type.IronOre or Resource.Type.GoldOre or
                Resource.Type.Pig or Resource.Type.Flour or Resource.Type.Wheat) &&
        GetFlag(destination) is { HasBuilding: true, Building: { } site } && site.Player == owner
            ? site.SupplyBonus(type) : 0;
}

internal partial class Building
{
    // As much as two skipped pickups at 100 %.
    const uint FullSupplyBonus = 8;

    internal int SupplyBonus(Resource.Type type)
    {
        if (!IsDone || IsBurning) return 0;
        var owner = Game.GetPlayer(Player);
        // Give a stalled workshop a head start below the bowyer's
        // first pickup. Age still wins after a single missed turn.
        if (Game.RulesV47 && HasSerf && !MinePaused && !IsMilitary() && !HasInventory() &&
            type is not (Resource.Type.Beer or Resource.Type.Fish or Resource.Type.Meat or Resource.Type.Bread) &&
            BuildingType != Type.Bowyer)
            for (int i = 0; i < 2; i++)
                if (state.Stock[i].Type == type && state.Stock[i].Available == 0 && state.Stock[i].Requested > 0) return 3;
        // One missed pickup, only until the first log or bar arrives.
        if (type is Resource.Type.Lumber or Resource.Type.Steel)
            return BuildingType == Type.Bowyer && !owner.EmergencyProgramActive &&
                state.Stock[type == Resource.Type.Lumber ? 0 : 1].Available == 0 ? 4 : 0;
        bool beer = type == Resource.Type.Beer;
        uint weight = !beer ? owner.GetFoodForBuilding(BuildingType) :
            BuildingType == Type.Tavern ? owner.BeerTavern : MilitaryDepot ? owner.BeerMilitary : 0;
        return state.Stock[beer && MilitaryDepot ? 2 : 0].Available > 0 ? 0 :
            (int)Math.Min(FullSupplyBonus, (weight * FullSupplyBonus + 32750) / 65500);
    }

    // Use the same draw throughout a search, regardless of which workshop
    // was visited first. Do not consume a random number from the simulation.
    internal bool WinsResourceBid(Resource.Type resource, int bid, int best, Flag previous)
    {
        if (resource == Resource.Type.Steel && Game.RulesV68 && bid > 0 && best > 0 &&
            BuildingType is Type.Bowyer or Type.WeaponSmith &&
            previous?.Building is { BuildingType: Type.Bowyer or Type.WeaponSmith } rival &&
            rival.BuildingType != BuildingType)
        {
            // A first bar always beats a refill. After two missed offers
            // the longest wait wins. Otherwise give the bowyer two chances in three.
            if (bid != best && (Math.Min(bid, best) < FirstSteelPriority ||
                Math.Max(bid, best) >= FirstSteelPriority + 2))
                return bid > best;
            bool bowyer = Game.SampleRandom(0x53544545u ^ Player) % 3 != 0;
            return (BuildingType == Type.Bowyer) == bowyer;
        }
        if (bid != best) return bid > best;
        if (bid <= 0) return false;
        if (resource == Resource.Type.Beer && Game.RulesV56 && BuildingType == Type.Tavern &&
            previous?.Building is { BuildingType: Type.Tavern } other)
            return state.Stock[0].Priority > other.state.Stock[0].Priority;
        return Game.RulesV46 && resource == Resource.Type.Steel && bid >= FirstSteelPriority &&
            BuildingType == Type.Bowyer && previous?.Building?.BuildingType == Type.WeaponSmith;
    }

    // A full beer bid from a nearby inn must not end the search before the
    // next inn gets a turn. Orders for soldiers still use the normal cutoff.
    internal bool CompareOtherInns(Resource.Type resource) =>
        resource == Resource.Type.Beer && Game.RulesV56 && BuildingType == Type.Tavern &&
        Game.GetPlayer(Player).GetCompletedBuildingCount(Type.Tavern) > 1;

    // Two mills on one road network must not send for the goods beside the other one.
    // Every order on its way halves a priority. A farther workshop of the same trade
    // has to be short of one more unit per two roads, of three at most.
    const int RoadsPerUnit = 2, MostUnitsForDistance = 3;
    internal bool WorthTheWay(Building nearer, Resource.Type resource, int priority, int nearerPriority, int roads) =>
        !Game.SupplyRules || nearer.BuildingType != BuildingType || !IsDone || !nearer.IsDone || IsMilitary() ||
        resource == Resource.Type.Beer && Game.RulesV56 && BuildingType == Type.Tavern ||
        // A more distant smith must also get a turn when completely out of steel.
        resource == Resource.Type.Steel && Game.RulesV43 && priority >= FirstSteelPriority ||
        priority >> Math.Min(MostUnitsForDistance, roads / RoadsPerUnit) > nearerPriority;

    // Its store room is all but empty and every order is on its way. Goods lying
    // at the next corner may then take the place of one that is still far off.
    const int CloseBy = 3;
    internal bool WaitsForFarGoods(Resource.Type resource, int roads, bool fromStore = false)
    {
        if (!Game.SupplyRules || roads > CloseBy || !IsDone || IsBurning || !HasSerf || MinePaused || IsMilitary() || HasInventory()) return false;
        for (int i = 0; i < 2; ++i)
            if (state.Stock[i].Type == resource)
            {
                var slot = state.Stock[i];
                if (!Game.RulesV47) return slot.Available <= 1 && slot.Requested + slot.Available >= slot.Maximum;
                // After four orders most bids fall below the warehouse cutoff.
                // A stopped workshop can still use one free shelf for a local refill.
                if (fromStore && slot.Available == 0 && slot.Requested >= 4 && slot.Requested < slot.Maximum)
                    return GetMaxPriorityForResource(resource, 1) > 0;
                return slot.Available <= 1 && slot.Requested > 0 && slot.Requested + slot.Available >= slot.Maximum &&
                    (resource != Resource.Type.Beer || Game.GetPlayer(Player).BeerTavern > 0) &&
                    (resource != Resource.Type.GroupFood || Game.GetPlayer(Player).GetFoodForBuilding(BuildingType) > 0);
            }
        return false;
    }

    uint TavernSupply => Game.SupplyRules ? Game.GetPlayer(Player).BeerTavern : ReadySupply();
    bool WantsBeer => !Game.SupplyRules || Game.GetPlayer(Player).BeerMilitary > 0;
    // Any share above zero still fills the post once nobody else is waiting.
    int MilitaryBeerDemand(int stored) => Math.Max(16,
        (Game.SupplyRules ? (int)(Game.GetPlayer(Player).BeerMilitary >> 8) : 96) >> stored);
}

internal partial class Flag
{
    // Replace a delayed order only if we can locate the actual good.
    internal bool CoverDelayedOrder(Resource.Type resource, int roads, Flag store = null)
    {
        Flag holder = null;
        int found = -1;
        int best = roads + 3;
        int approaching = 0;
        var search = new FlagSearch(Game);
        search.AddSource(this);
        search.Execute((flag, _) =>
        {
            int distance = search.Depth;
            if (Game.RulesV47 && (flag == this || flag == store)) return false;
            // Do not turn back a delivery at the doorstep. A full junction
            // farther away costs several carrier round trips.
            if (store != null && distance > 0 && flag.FreeSlots == 0) distance += 5;
            if (distance < best && (store == null || distance > roads)) return false;
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            {
                var slot = flag.state.Slots[i];
                if (slot.DestinationObjectIndex != Index || !Matches(slot.Type, resource)) continue;
                // Two loads already on an open approach are enough.
                if (distance < best)
                {
                    if (++approaching < 2) continue;
                    holder = null;
                    return true;
                }
                if (Game.RulesV47 && slot.Direction != Direction.None && flag.IsScheduled(slot.Direction) &&
                    flag.ScheduledSlot(slot.Direction) == i && flag.PickupInProgress(slot.Direction)) continue;
                best = distance;
                (holder, found) = (flag, i);
                break;
            }
            return false;
        }, false, false, null);
        if (holder == null) return false;
        // A spare shelf takes a new order. At capacity we transfer the
        // existing reservation and leave the displaced good at its flag.
        if (store != null)
        {
            int input = Building.GetResourceTypeInStock(0) == resource ? 0 : 1;
            if (Building.GetResourceCountInStock(input) + Building.GetRequestedInStock(input) < Building.GetMaximumInStock(input))
                return Building.AddRequestedResource(resource, false);
        }
        ResetTransport(holder, found);
        return true;
    }

    static bool Matches(Resource.Type type, Resource.Type wanted) => type == wanted ||
        wanted == Resource.Type.GroupFood && type is Resource.Type.Fish or Resource.Type.Meat or Resource.Type.Bread;

    // A carrier on this road helps here without needing a free place at its other end.
    internal bool NeedsCarrier(Direction direction, Flag other)
    {
        if (HasPassenger(direction)) return true;
        foreach (var slot in state.Slots)
            if (slot.Type != Resource.Type.None && slot.Direction == direction &&
                (slot.DestinationObjectIndex == Index || slot.DestinationObjectIndex == other.Index)) return true;
        return false;
    }
}

internal partial class Serf
{
    // Then look again from the flag behind: the route may have changed.
    const int MostFlagChecks = 20;

    // The flag ahead is full and offers nothing for the way back. Wait beside it
    // with the good instead of carrying it to where it came from.
    bool WaitForFlagSlot(Direction direction)
    {
        if (YieldToHouse(direction)) return true;
        if (!Game.SupplyRules || stateData.Walking.Resource == Resource.Type.None || stateData.Walking.WaitCounter < 0) return false;
        var next = Game.Map.Move(Position, direction);
        if (!Game.Map.HasFlag(next)) return false;
        int checks = stateData.Walking.WaitCounter;
        stateData.Walking.WaitCounter = 0;
        var back = direction.Reverse();
        int most = MostFlagChecks;
        // Rule 39: without another road to take he waits much longer, but not for ever:
        // flags that are full in a circle would never clear.
        if (Game.RulesV39 && checks is >= MostFlagChecks and < 5 * MostFlagChecks && Game.GetFlagAtPosition(next) is { } full && full.GetOtherEndFlag(back) is { } behind &&
            !behind.HasOtherRoad(stateData.Walking.Destination, full.GetOtherEndDirection(back))) most = 5 * MostFlagChecks;
        if (checks >= most || stateData.Walking.Destination == 0 || stateData.Walking.FerryPeer != 0 ||
            state.TrainingStage is CarrierStage.Queued or CarrierStage.ResidentWorking ||
            Game.GetFlagAtPosition(next) is not { } flag || stateData.Walking.Destination == flag.Index ||
            flag.HasEmptySlot() && !flag.HouseNext || flag.IsScheduled(back) || flag.HasPassenger(back) ||
            flag.GetOtherEndFlag(back) is not { } origin || origin.NeedsCarrier(flag.GetOtherEndDirection(back), flag)) return false;
        stateData.Walking.WaitCounter = checks + 1;
        stateData.Walking.Direction = (int)direction - 6;
        Animation = 81 + (int)direction;
        Counter = CounterFromAnimation[Animation];
        return true;
    }

    // Rule 74: the flag has room for the good of the house, but one carrier after the other
    // steps onto it. The next one lets the house out first, never longer than at a full flag.
    bool YieldToHouse(Direction direction)
    {
        if (!Game.RulesV74 || stateData.Walking.WaitCounter is < 0 or >= MostFlagChecks || stateData.Walking.FerryPeer != 0) return false;
        var next = Game.Map.Move(Position, direction);
        if (!Game.Map.HasFlag(next) || Game.GetFlagAtPosition(next) is not { HouseFirst: true } flag || !flag.HasEmptySlot()) return false;
        stateData.Walking.WaitCounter++;
        stateData.Walking.Direction = (int)direction - 6;
        Animation = 81 + (int)direction;
        Counter = CounterFromAnimation[Animation];
        return true;
    }
}
