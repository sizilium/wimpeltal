using System;

namespace Wimpeltal.UI;

internal partial class PopupBox
{
    static readonly Building.Type[] BuildChoices =
    [
        Building.Type.Hut, Building.Type.Tower, Building.Type.Fortress, Building.Type.TrainingArena, Building.Type.Bowyer,
        Building.Type.Stonecutter, Building.Type.Lumberjack, Building.Type.Forester, Building.Type.Fisher,
        Building.Type.Mill, Building.Type.Residence, Building.Type.Merchant, Building.Type.Stock,
        Building.Type.Farm, Building.Type.PigFarm, Building.Type.Butcher, Building.Type.Baker,
        Building.Type.Brewery, Building.Type.Tavern,
        Building.Type.Sawmill, Building.Type.SteelSmelter, Building.Type.WeaponSmith,
        Building.Type.GoldSmelter, Building.Type.StoneMine, Building.Type.CoalMine, Building.Type.IronMine, Building.Type.GoldMine,
        Building.Type.Harbour, Building.Type.Shipyard
    ];

    // Atlas 15 and its counterpart 14 share a job order but swap the depicted
    // person. Keep both the individual detail and the overview on that same order.
    static bool UseAlternatePortrait(int cell, bool female) =>
        female != (cell is 0 or 5 or 7 or 10 or 13 or 15 or 17 or 19);

    uint WorkerPortrait(uint icon, Serf worker)
    {
        if (!interf.RenderView.UseExternalPanel || worker == null || icon is < 9 or > 33)
            return icon;
        return UseAlternatePortrait((int)icon - 9, worker.IsFemale)
            ? Render.CustomSprites.AlternatePortraitBase + icon : icon;
    }

    uint BuildingPortrait(uint icon, Building building)
    {
        if (!interf.RenderView.UseExternalPanel || icon is < 9 or > 33) return icon;
        if (building.AssignedWorker is { } worker)
            return WorkerPortrait(icon, worker);
        // Compatibility with saves from before workers were linked to their workplaces.
        var expected = Building.Requests[(int)building.BuildingType].SerfType;
        foreach (var serf in interf.Game.Serfs)
            if (serf.SerfType == expected && serf.Player == building.Player &&
                (serf.Position == building.Position || serf.GetBuilding() == building))
                return WorkerPortrait(icon, serf);
        return icon;
    }

    Inventory SelectedInventory()
    {
        var building = TryToOpenBuildingPopup();
        if (building == null) return null;
        if (building.Player == interf.Player.Index && building.HasInventory() && building.Inventory is { } inventory)
            return inventory;
        interf.ClosePopup();
        return null;
    }

    internal int[] StockCounts(out int[] ranks, out bool warehouse)
    {
        warehouse = false;
        ranks = [];
        var inventory = SelectedInventory();
        if (inventory == null) return [];
        var resources = inventory.GetAllResources();
        var building = interf.Game.GetBuilding(inventory.Building);
        warehouse = building?.BuildingType == Building.Type.Stock;
        const int knightRanks = Serf.Type.Knight4 - Serf.Type.Knight0 + 1;
        ranks = new int[knightRanks + (warehouse ? 0 : 6)];
        building?.CountKnightsHere(ranks.AsSpan(0, knightRanks));
        if (!warehouse) CountArchers(ranks.AsSpan(knightRanks, 6), reserveOnly: true);
        bool showArrows = interf.Game.BowRules && (interf.Game.BowRulesV21 || !warehouse);
        var counts = new int[(int)(showArrows ? Resource.Type.ArrowBundle : Resource.Type.MaxValueWithoutFoodGroup) + 1];
        if (showArrows)
        {
            counts[(int)Resource.Type.Bow] = (int)inventory.GetCountOf(Resource.Type.Bow);
            counts[(int)Resource.Type.ArrowBundle] = (int)inventory.GetCountOf(Resource.Type.ArrowBundle);
            if (building?.Player == interf.Player.Index && building.BuildingType == Building.Type.Castle)
            {
                counts[(int)Resource.Type.Bow] += building.BowStock;
                counts[(int)Resource.Type.ArrowBundle] += building.ArrowBundles;
            }
        }
        foreach (var good in StockGoods)
            counts[(int)good] = (int)resources[good];
        return counts;
    }

    // Three rank counts (-1 if locked) followed by RGB. The settlers menu counts
    // the realm. The castle shows its tower guard separately from the reserve.
    int CountArchers(Span<int> values, bool reserveOnly = false)
    {
        var player = interf.Player;
        values[3] = player.Color.Red;
        values[4] = player.Color.Green;
        values[5] = player.Color.Blue;
        if (!interf.Game.BowRules || reserveOnly && !interf.Game.RulesV53)
        {
            values[0] = -1;
            return 0;
        }
        if (reserveOnly) player.CountReserve(values[..3]);
        else foreach (var post in interf.Game.GetPlayerBuildings(player))
            post.CountArchers(values[..3]);
        return values[0] + values[1] + values[2];
    }

    internal int[] WorkforceCounts()
    {
        var player = interf.Player;
        const int professions = (int)Serf.Type.Knight4 + 1;
        var counts = new int[professions + 8];
        counts[^2] = CountWorkforce(player, counts) + CountArchers(counts.AsSpan(professions, 6));
        // One representative per profession. A profession with no members uses
        // a neutral atlas default. No random draw during a UI refresh.
        uint seen = 0, alternates = 0;
        foreach (var serf in interf.Game.Serfs)
        {
            if (serf.Player != player.Index || serf.SerfType == Serf.Type.Dead) continue;
            int i = (int)(serf.SerfType == Serf.Type.TransporterInventory ? Serf.Type.Transporter : serf.SerfType);
            if ((uint)i >= professions) continue;
            if (counts[i] == 0 || (seen & (1u << i)) != 0) continue;
            seen |= 1u << i;
            int cell = i < 4 ? i : i < 21 ? i - 1 : i - 2;
            if (UseAlternatePortrait(cell, serf.IsFemale)) alternates |= 1u << i;
        }
        counts[^1] = (int)alternates;
        return counts;
    }

    internal string ConstructionChoices()
    {
        if (ExternalMenu != "construction" || interf.AccessRights != Viewer.Access.Player)
            return "";
        return ConstructionChoices(interf.Game, interf.MapCursorPosition, interf.Player);
    }

    internal static string ConstructionChoices(Game game, uint position, Player player)
    {
        bool mine = game.CanBuildMine(position);
        bool large = !mine && game.CanBuildLarge(position);
        string result = mine ? "mine" : large ? "large" : "small";
        // Use only a visible survey stake on the selected tile. A guess based on
        // hidden deposits or a neighbouring sample would mislead the player.
        if (mine)
            result += game.Map.GetObject(position) switch
            {
                Map.Object.SignLargeGold or Map.Object.SignSmallGold => ",survey:GoldMine",
                Map.Object.SignLargeIron or Map.Object.SignSmallIron => ",survey:IronMine",
                Map.Object.SignLargeCoal or Map.Object.SignSmallCoal => ",survey:CoalMine",
                Map.Object.SignLargeStone or Map.Object.SignSmallStone => ",survey:StoneMine",
                _ => ""
            };
        if (!game.CanBuildMilitary(position, player))
            result += ",blocked";
        if (game.CanBuildFlag(position, player))
            result += ",Flag";
        if (game.CanSetStoneFlag(player,position))
            result += ",StoneFlag";
        bool canDefend = false;
        foreach (var type in BuildChoices)
        {
            var cost = Building.RecipeFor(game, type);
            result += $",cost:{type}:{cost.Planks}:{cost.Stones}";
            if (type is Building.Type.Residence or Building.Type.TrainingArena or Building.Type.Bowyer && !game.BuildingAvailableTo(type, player))
            {
                result += ",locked:" + type;
                continue;
            }
            if (!game.CanBuildBuilding(position, type, player))
            {
                if (large && Game.IsSeaHouse(type) && game.SeafaringUnlocked && game.SeaHouseObstacle(position, type, player) is var why and not 0)
                    result += $",sea:{type}:{why}";
                continue;
            }
            result += "," + type;
            // A guild bakery (and the royal steelworks in early saves) uses
            // the normal recipe and artwork on every eligible plot.
            if (game.IsMissionLandmark(player.Index, type)) result += ",landmark:" + type;
            if (game.CanFoundMonument(player.Index, type))
            {
                var design = game.Project.Find(type);
                result += $",project:{type}:{design.Cell}:{design.Recipe.Planks}:{design.Recipe.Stones}:{Uri.EscapeDataString(design.Name)}";
            }
            canDefend |= type is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress;
        }
        // The first ring must be ours to build. Prefer a guard post in the two
        // outermost buildable rows, including borders with unclaimed land.
        if (large && canDefend && game.Map.FindNearest(position, 3,
            (map, tile) => !map.HasOwner(tile) || map.GetOwner(tile) != player.Index, minDistance: 1) != Global.INVALID_MAPPOS)
            result += ",frontier";
        return result;
    }

    bool TryChooseConstruction(string key)
    {
        if (interf.AccessRights != Viewer.Access.Player)
            return false;
        var pos = interf.MapCursorPosition;
        if (key == "StoneFlag")
        {
            var game = interf.Game;
            if (!game.CanSetStoneFlag(interf.Player,pos) ||
                !(game.Online?.Queue(39,11,pos,1) ?? game.SiegeOrder(interf.Player,11,pos,1))) return false;
            interf.ClosePopup();
            interf.UpdateMapCursorPosition(pos);
            return true;
        }
        if (key == "Flag" && interf.Game.CanBuildFlag(pos, interf.Player))
            HandleBuildingClick(Map.Object.Flag, 0, 0);
        else if (Enum.TryParse<Building.Type>(key, out var type) && Array.IndexOf(BuildChoices, type) >= 0 &&
            interf.Game.CanBuildBuilding(pos, type, interf.Player))
            HandleBuildingClick(type, 0, 0);
        else
            return false;
        return true;
    }

    internal string TooltipKey(int x, int y)
    {
        foreach (var button in buttons.Keys)
            if (button.Displayed && button.ContainsGuiPoint(x, y))
                return button.Tag?.ToString() ?? "";
        foreach (var building in buildings)
            if (building.Displayed && building.ContainsGuiPoint(x, y))
                return building.Tag?.ToString() ?? "";
        foreach (var icon in icons.Keys)
        {
            if (icon.ResourceType != Data.Data.Resource.Icon || !icon.ContainsGuiPoint(x, y)) continue;
            uint id = icon.SpriteIndex;
            if (id == Render.CustomSprites.BeerIconIndex) return "good:" + (int)Resource.Type.Beer;
            if (id >= Render.CustomSprites.AlternatePortraitBase) id -= Render.CustomSprites.AlternatePortraitBase;
            if (id is >= 9 and <= 33 && id != 26)
                return "job:" + (id - 9);
            if (id is >= 34 and <= 59) return "good:" + (id - 34);
            if (id is >= 138 and <= 163) return "good:" + (id - 138);
        }
        if (flipButton.Displayed && flipButton.ContainsGuiPoint(x, y)) return "Next";
        return "";
    }
}

internal partial class GameInitBox
{
    internal string TooltipKey(int x, int y)
    {
        if (buttonStart.ContainsGuiPoint(x, y)) return "Start";
        if (buttonGameType.ContainsGuiPoint(x, y)) return "GameType";
        if (buttonOptions.ContainsGuiPoint(x, y)) return "ShowOptions";
        if (buttonExit.ContainsGuiPoint(x, y)) return "CloseBox";
        if (buttonUp.ContainsGuiPoint(x, y)) return "Increase";
        if (buttonDown.ContainsGuiPoint(x, y)) return "Decrease";
        if (buttonMapSize.ContainsGuiPoint(x, y)) return "MapSize";
        if (!ShowsPlayerBars) return "";
        for (uint i = 0; i < playerBoxes.Length; i++)
        {
            var box = playerBoxes[i];
            int cx = x - box.Area.Position.X + 8, cy = y - box.Area.Position.Y;
            if (cx is < 8 or >= 72 || cy is < 8 or >= 72) continue;
            var player = i < ServerGameInfo.PlayerCount ? ServerGameInfo.GetPlayer(i) : null;
            if (box.ShowActivationButton && cx >= 48 && cy < 24)
                return player == null ? "AddPlayer" : "RemovePlayer";
            if (player == null) return "";
            // Hit areas match HandlePlayerClick, including the empty part above each bar.
            int barX = cx - FirstBarX;
            if (cy < 25 || barX < 0 || barX >= 2 * BarStride) return "";
            if (barX < BarStride) return $"Supplies:{player.Supplies}";
            return player.Face.IsHuman() ? "" : $"Skill:{player.Intelligence}";
        }
        return "";
    }
}

internal static class MenuHitTest
{
    internal static bool ContainsGuiPoint(this GuiObject item, int x, int y) =>
        item?.Displayed == true && x >= item.TotalX && x < item.TotalX + item.Width &&
        y >= item.TotalY && y < item.TotalY + item.Height;
}
