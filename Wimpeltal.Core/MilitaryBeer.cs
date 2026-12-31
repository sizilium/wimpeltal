using System;
using Wimpeltal.Serialize;

namespace Wimpeltal;

public partial class Game
{
    /// <summary>Seconds one beer lasts in a military building.</summary>
    internal uint BeerInterval => RulesV39 ? 900u : BalanceRulesV5 ? 480u : 180u;
}

internal partial class Building
{
    uint BeerInterval => Game.BeerInterval;
    bool MilitaryDepot => IsDone && !IsBurning && BuildingType is Type.Hut or Type.Tower or Type.Fortress;
    internal int MilitaryBeerCount => MilitaryDepot ? state.Stock[2].Available : 0;
    internal uint MilitaryBeerSeconds => MilitaryBeerCount > 0 && state.BeerDeadline > Game.GameTime
        ? state.BeerDeadline - Game.GameTime : 0;
    // Gold and beer share these places.
    internal int MilitaryGoldCapacity => MilitaryDepot && HasSerf ? state.Stock[1].Maximum : 0;
    internal int EffectiveMilitaryGold => MilitaryDepot
        ? Math.Min(state.Stock[1].Maximum, (int)MilitaryGoldCount() + MilitaryBeerCount) : 0;

    // A shipment of real gold always has room, even if the soldiers have beer left.
    bool NeedsBeer => MilitaryDepot && HasSerf && WantsBeer && state.Stock[2].Type == Resource.Type.Beer &&
        state.Stock[1].Available + state.Stock[1].Requested +
        state.Stock[2].Available + state.Stock[2].Requested < state.Stock[1].Maximum;

    void UpdateMilitaryBeer(uint capacity)
    {
        if (state.Stock[2].Type != Resource.Type.Beer)
            StockInit(2, Resource.Type.Beer, capacity);
        var beer = state.Stock[2];
        while (beer.Available > 0 && Game.GameTime >= state.BeerDeadline)
        {
            --beer.Available;
            state.BeerDeadline = beer.Available == 0 ? 0 : state.BeerDeadline + BeerInterval;
        }
        // Prefer the inn's first guests and distribute the first round widely.
        beer.Priority = NeedsBeer ? (byte)MilitaryBeerDemand(beer.Available) : (byte)0;
    }

    void WriteMilitaryBeer(SaveWriterText writer)
    {
        var beer = state.Stock[2];
        if (!MilitaryDepot || beer.Available + beer.Requested == 0) return;
        writer.Value("beer.available").Write((uint)beer.Available);
        writer.Value("beer.requested").Write((uint)beer.Requested);
        writer.Value("beer.deadline").Write(state.BeerDeadline);
    }

    void ReadMilitaryBeer(SaveReaderText reader)
    {
        if (!MilitaryDepot || !reader.HasValue("beer.available")) return;
        uint capacity = state.Stock[1].Maximum;
        StockInit(2, Resource.Type.Beer, capacity);
        var beer = state.Stock[2];
        beer.Available = (byte)Math.Min(capacity, reader.Value("beer.available").ReadUInt());
        beer.Requested = (byte)Math.Min(capacity - beer.Available, reader.Value("beer.requested").ReadUInt());
        state.BeerDeadline = Math.Min(Game.GameTime + BeerInterval, reader.Value("beer.deadline").ReadUInt());
    }
}
