using System.Collections.Generic;

namespace Wimpeltal.UI;

internal partial class PopupBox
{
    // One live snapshot for each open detail page. Portrait numbers are
    // one-based, with a negative value selecting the alternate sheet.
    static int PortraitNumber(uint icon)
    {
        bool alternate = icon >= Render.CustomSprites.AlternatePortraitBase;
        if (alternate) icon -= Render.CustomSprites.AlternatePortraitBase;
        return icon is >= 9 and <= 33 ? (alternate ? -1 : 1) * ((int)icon - 8) : 0;
    }

    Serf SelectedCarrier()
    {
        var serf = interf.Game.GetSerf(CarrierIndex);
        return serf?.Player == interf.Player.Index && serf.SerfType == Serf.Type.Transporter ? serf : null;
    }

    // Site rows are (good, on site, still missing). Maximum decreases as the
    // builder consumes materials. A shipment in transit is still missing here.
    internal static int[] ConstructionSiteData(Building site, int portrait)
    {
        var data = new List<int>(10) { 3, (int)site.BuildingType, portrait, site.Progress == 0 ? 0 : 1 };
        // The founding castle stores inventory markers in its stock slots.
        if (site.BuildingType != Building.Type.Castle)
        {
            for (int slot = 0; slot < Building.MaxStock; slot++)
            {
                int present = (int)site.GetResourceCountInStock(slot);
                int remaining = (int)site.GetMaximumInStock(slot);
                if (present == 0 && remaining == 0) continue;
                data.Add((int)(slot == 0 ? Resource.Type.Plank : Resource.Type.Stone));
                data.Add(present);
                data.Add(System.Math.Max(0, remaining - present));
            }
        }
        return data.ToArray();
    }

    static int KnightPortrait(Serf knight)
    {
        int rank = knight.SerfType - Serf.Type.Knight0 + 1;
        return knight.IsFemale ? -rank : rank;
    }

    internal static int[] ArenaData(Building arena)
    {
        var (first, second) = arena.ArenaOccupants();
        int status = arena.ArenaDuelActive ? 2 : arena.ArenaParticipantCount > 0 ? 1 : 0;
        var data = new List<int>(6) { 2, (int)arena.BuildingType, 0, status };
        if (first != null) data.Add(KnightPortrait(first));
        if (second != null && second != first) data.Add(KnightPortrait(second));
        return data.ToArray();
    }

    // For the regular stock and mine pages, keep the worker's timers separate
    // from stock pairs. The bonus starts as soon as the guest leaves the inn.
    static int[] WithTavernStatus(Building building, List<int> data)
    {
        var worker = building.AssignedWorker;
        data.Add(worker?.IsVisitingTavern == true ? 1 : 0);
        data.Add((int)(worker?.TavernBonusSeconds ?? 0));
        return data.ToArray();
    }

    internal static int[] TavernData(Building tavern)
    {
        int guests = tavern.TavernGuestCount;
        var data = new List<int>(8 + 2 * guests) { 7, (int)tavern.BuildingType, 0, guests,
            Building.TavernSeats, tavern.TavernReservationCount - guests, (int)Serf.BonusDuration(tavern.Game),
            (int)tavern.GetResourceCountInStock(0) };
        foreach (var guest in tavern.TavernGuests())
        {
            // All visiting professions follow the retired inventory carrier
            // in the serf table and precede the unused reserve portrait.
            int cell = (int)guest.SerfType - 1;
            data.Add(UseAlternatePortrait(cell, guest.IsFemale) ? -(cell + 1) : cell + 1);
            data.Add((int)guest.TavernStaySeconds);
        }
        return data.ToArray();
    }

    // Values are also consumed by workplace.js. A helper can lose the speed
    // bonus while still on the road when its house trains the regular carrier.
    internal enum CarrierStatus { NoHouse, Available, Training, Advanced, Helper, FastHelper, Unavailable }

    internal static CarrierStatus GetCarrierStatus(Serf carrier, bool canOrder)
    {
        if (carrier.IsResidenceCarrier)
            return carrier.IsAdvancedCarrier ? CarrierStatus.FastHelper : CarrierStatus.Helper;
        if (carrier.IsAdvancedCarrier) return CarrierStatus.Advanced;
        if (carrier.IsWaitingForTraining) return CarrierStatus.Training;
        if (!canOrder) return CarrierStatus.Unavailable;
        if (carrier.FindTrainingResidence(out bool onRoad) != null) return CarrierStatus.Available;
        return onRoad ? CarrierStatus.NoHouse : CarrierStatus.Unavailable;
    }

    CarrierStatus CurrentCarrierStatus(Serf carrier) => GetCarrierStatus(carrier,
        interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player));

    int[] WorkplaceData()
    {
        if (Box == Type.Carrier)
        {
            var carrier = SelectedCarrier();
            if (carrier == null)
            {
                interf.ClosePopup();
                return [];
            }
            return [0, 0, PortraitNumber(WorkerPortrait(9, carrier)), (int)CurrentCarrierStatus(carrier)];
        }

        if (wagonSite != null) return WagonSiteData();
        var building = TryToOpenBuildingPopup();
        if (building == null) return [];
        var type = building.BuildingType;
        int kind = (int)type;
        if (building.Player != interf.Player.Index || !interf.Game.BuildingAvailableTo(type, interf.Player))
        {
            interf.ClosePopup();
            return [];
        }
        switch (Box)
        {
            case Type.Residence when building.CanTrainCarrier:
                var occupant = building.AssignedRoadCarrier;
                return [1, kind, occupant == null ? 0 : PortraitNumber(WorkerPortrait(9, occupant)),
                    occupant == null ? 0 : occupant.IsAdvancedCarrier ? 2 : 1];
            case Type.TrainingArena when type == Building.Type.TrainingArena && building.IsDone:
                var arena = ArenaData(building);
                bool editable = interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player);
                return [.. arena, editable ? (int)building.Index : -1,
                    interf.Game.Online?.DisplayedArenaRanks(building) ?? building.ArenaRanks];
            case Type.OrderedBld when !building.IsDone:
                uint role = building.Progress == 0 ? 11u : 12u;
                var materials = ConstructionSiteData(building, building.HasSerf ? PortraitNumber(WorkerPortrait(role, building.AssignedWorker)) : 0);
                return [.. materials, CanPrioritize(building) ? (int)building.Index : -1, building.ConstructionPriority ? 1 : 0];
            case Type.MineOutput when type is >= Building.Type.StoneMine and <= Building.Type.GoldMine && building.IsDone:
                // The last sixteen attempts contribute a total weight of 100.
                int[] weights = [10, 10, 9, 9, 8, 8, 7, 7, 6, 6, 5, 5, 4, 3, 2, 1];
                int output = 0;
                for (int i = 0; i < weights.Length; i++)
                    if (Misc.BitTest(building.Progress, i)) output += weights[i];
                return WithTavernStatus(building, [4, kind, building.HasSerf ? PortraitNumber(BuildingPortrait(17, building)) : 0,
                    output, (int)Resource.Type.GroupFood, (int)building.GetResourceCountInStock(0),
                    interf.Game.RulesV33 && (building.MinePaused || interf.Game.Unlocked(Game.Lessons.MinePause)) &&
                        interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player)
                        && building.Player == interf.Player.Index ? (int)building.Index : -1, building.MinePaused ? 1 : 0]);
            case Type.BuildingStock when Game.IsSeaHouse(type) && building.IsDone:
                return SeaPage(building, kind);
            case Type.BuildingStock when type == Building.Type.Merchant && building.IsDone:
                return [8, kind, (int)building.Index, (int)building.Position];
            case Type.BuildingStock when type == Building.Type.Bowyer && building.IsDone:
                return [9, kind, building.HasSerf ? PortraitNumber(BuildingPortrait(MapBuildingSerfSprite[kind], building)) : 0,
                    building.HasSerf ? 2 : building.SerfRequested ? 1 : 0,
                    building.BowProduct, building.BowWorkPercent, building.BowStock, building.ArrowBundles,
                    building.WantsBowWood && building.GetResourceCountInStock(0) == 0 ? 1 : 0,
                    building.WantsBowSteel && building.GetResourceCountInStock(1) == 0 ? 1 : 0,
                    building.BowCourier?.Cargo ?? -1,
                    (int)Resource.Type.Lumber, (int)building.GetResourceCountInStock(0),
                    (int)Resource.Type.Steel, (int)building.GetResourceCountInStock(1)];
            case Type.BuildingStock when type == Building.Type.Tavern && building.IsDone:
                return TavernData(building);
            case Type.BuildingStock when building.IsDone:
                uint icon = MapBuildingSerfSprite[kind];
                var data = new List<int> { 5, kind, building.HasSerf ? PortraitNumber(BuildingPortrait(icon, building)) : 0,
                    building.HasSerf ? 2 : building.SerfRequested ? 1 : 0 };
                if (building.SupportsWoodFuel && interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player))
                {
                    data[0] = 6;
                    data.Add((int)building.Index);
                    data.Add(building.WoodFuel ? 1 : 0);
                }
                for (int i = 0; i < building.LogisticsSlots; i++)
                {
                    if (!building.IsStockActive(i)) continue;
                    if (i >= 2 && building.GetResourceCountInStock(i) == 0) continue;
                    data.Add((int)building.GetResourceTypeInStock(i));
                    data.Add((int)building.GetResourceCountInStock(i));
                }
                if (type == Building.Type.Fisher) data.Add(building.RecentCatches);
                return data[0] == 5 ? WithTavernStatus(building, data) : data.ToArray();
            default:
                interf.ClosePopup();
                return [];
        }
    }

    bool WorkplaceAction(Action action)
    {
        if (action == Action.PromoteCarrier && Box == Type.Carrier)
        {
            var carrier = SelectedCarrier();
            if (carrier == null || CurrentCarrierStatus(carrier) != CarrierStatus.Available) return false;
        }
        else if (action != Action.CloseBox) return false;
        HandleAction(action, 0, 0);
        return true;
    }
}
