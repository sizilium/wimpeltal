using System.Collections.Generic;

namespace Wimpeltal;

internal partial class Building
{
    // Granted only at construction. Older farms and replacement workers never reset it.
    internal const byte InitialWaterings = 6;
    internal static byte WateringLimit(Game game) => game.RulesV58 ? InitialWaterings : (byte)3;
    internal byte WateringsLeft;
}

internal partial class Serf
{
    // The last part of the sowing cycle is spent watering the freshly sown plot.
    // During field work the return load is unused. Keep the phase there so even
    // a save mid-pour resumes the exact pose without planting or charging twice.
    internal const int WateringTicks = 448;
    const int BringCan = -1, Pour = -2;
    internal bool WillWater => SerfState == State.Farming && Animation == 135 &&
        stateData.FreeWalking.NegDistance2 is BringCan or Pour;
    internal bool IsWatering => WillWater && stateData.FreeWalking.NegDistance2 == Pour;
    internal float WateringProgress => IsWatering ? 1f - (Counter + 1f) / WateringTicks : 0f;

    Building WateringFarm()
    {
        var gate = Game.Map.PositionAdd(Position, stateData.FreeWalking.DistanceX, stateData.FreeWalking.DistanceY);
        return Game.GetFlagAtPosition(gate)?.Building is
            { BuildingType: Building.Type.Farm, IsBurning: false, WateringsLeft: > 0 } farm &&
            farm.Player == Player && farm.AssignedWorker == this ? farm : null;
    }

    void BeginWatering()
    {
        var map = Game.Map;
        stateData.FreeWalking.NegDistance2 = 0;
        if (map.GetObject(Position) != Map.Object.None || map.Paths(Position) != 0 || Game.OccupiedByTribock(Position) ||
            WateringFarm() is not { } farm) return;
        farm.WateringsLeft--;
        map.SetObject(Position, Map.Object.Seeds0, -1);
        map.WateredFields.Add((Position, Game.GameTime % Map.WateredStage(Game.RulesV60)));
        stateData.FreeWalking.NegDistance2 = Pour;
    }
}

internal partial class Map
{
    // Keep the natural, much slower map sweep for ordinary crops and for the
    // ripe crop's lifetime. Each watered plot still shows every growth stage.
    // Up to rule 59 a stage took 15 seconds, which was far too fast.
    internal const uint WateredStageSeconds = 60;
    internal static uint WateredStage(bool slower) => slower ? WateredStageSeconds : 15;
    internal readonly List<(uint Plot, uint Phase)> WateredFields = [];

    bool IsWatered(uint plot)
    {
        foreach (var field in WateredFields)
            if (field.Plot == plot) return true;
        return false;
    }

    internal void GrowWateredFields(uint seconds, uint stage)
    {
        for (int i = WateredFields.Count - 1; i >= 0; --i)
        {
            var (plot, phase) = WateredFields[i];
            var crop = GetObject(plot);
            if (crop is not (>= Object.Seeds0 and <= Object.Seeds5 or Object.Field0 or Object.Field1))
            {
                WateredFields.RemoveAt(i);
                continue;
            }
            if (seconds % stage != phase % stage) continue;
            var next = crop == Object.Seeds5 ? Object.Field0 : crop + 1;
            if (next == Object.Field2) WateredFields.RemoveAt(i);
            SetObject(plot, next, -1);
        }
    }

    internal void ReadWateredFields(SaveReaderText reader)
    {
        if (!reader.HasValue("watered")) return;
        var row = reader.Value("watered");
        for (int i = 0; i + 1 < row.Count; i += 2)
        {
            uint plot = row[i].ReadUInt(), phase = row[i + 1].ReadUInt();
            if (plot < TileCount && phase < WateredStageSeconds && !IsWatered(plot))
                WateredFields.Add((plot, phase));
        }
    }
}
