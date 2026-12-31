using Wimpeltal.Serialize;

namespace Wimpeltal;

internal partial class Building
{
    const byte WoodCost = 4;
    internal bool SupportsWoodFuel => IsDone && !IsBurning &&
        BuildingType is Type.SteelSmelter or Type.GoldSmelter or Type.WeaponSmith;

    // The two recipe slots stay unchanged. Extra slots share one batch of fuel.
    // Zero capacity stops new orders but keeps existing deliveries and balances.
    internal int LogisticsSlots => state.Stock[2].Type == Resource.Type.Lumber ? 4 :
        state.Stock[2].Type == Resource.Type.Beer ? 3 : 2;
    internal bool WoodFuel => SupportsWoodFuel && state.Stock[2].Maximum == WoodCost;
    bool NeedsWoodFuel => WoodFuel && state.Stock[0].Type == Resource.Type.Coal &&
        state.Stock[0].Available + state.Stock[0].Requested == 0 &&
        state.Stock[1].Available + state.Stock[1].Requested > 0 &&
        state.Stock[2].Available + state.Stock[2].Requested +
        state.Stock[3].Available + state.Stock[3].Requested < WoodCost;

    internal bool SetWoodFuel(bool enabled)
    {
        if (!SupportsWoodFuel) return false;
        uint capacity = enabled ? WoodCost : 0u;
        StockInit(2, Resource.Type.Lumber, capacity);
        StockInit(3, Resource.Type.Plank, capacity);
        return true;
    }

    bool TryBurnWood()
    {
        if (state.Stock[0].Type != Resource.Type.Coal || state.Stock[1].Available == 0 ||
            state.Stock[2].Available + state.Stock[3].Available < WoodCost)
            return false;
        int logs = System.Math.Min(WoodCost, state.Stock[2].Available);
        state.Stock[2].Available -= (byte)logs;
        state.Stock[3].Available -= (byte)(WoodCost - logs);
        --state.Stock[1].Available;
        return true;
    }

    void WriteWoodFuel(SaveWriterText writer)
    {
        if (!SupportsWoodFuel || LogisticsSlots == 2) return;
        writer.Value("wood_fuel").Write(WoodFuel);
        for (int i = 2; i < 4; ++i)
        {
            writer.Value($"stock[{i}].available").Write((uint)state.Stock[i].Available);
            writer.Value($"stock[{i}].requested").Write((uint)state.Stock[i].Requested);
        }
    }

    void ReadWoodFuel(SaveReaderText reader)
    {
        if (!SupportsWoodFuel || !reader.HasValue("wood_fuel")) return;
        SetWoodFuel(reader.Value("wood_fuel").ReadBool());
        uint remaining = WoodCost;
        for (int i = 2; i < 4; ++i)
        {
            state.Stock[i].Available = (byte)System.Math.Min(remaining, reader.Value($"stock[{i}].available").ReadUInt());
            remaining -= state.Stock[i].Available;
            state.Stock[i].Requested = (byte)System.Math.Min(remaining, reader.Value($"stock[{i}].requested").ReadUInt());
            remaining -= state.Stock[i].Requested;
        }
    }
}
