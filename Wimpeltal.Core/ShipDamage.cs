using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// Damage to ships, the same ladder for a collision and for a stone: the third step sinks them.
// A stone counts twice: the second one sinks any ship, the first one a ship that was damaged before.
internal sealed partial class Ship
{
    internal const int Wrecked = 3, StoneDamage = 2, SinkTicks = 1500, MendBoards = 4, MendSteel = 1, MendTime = 24;
    // One entry for every step: 0 bow, 1 port, 2 starboard, 3 stern.
    internal readonly List<byte> Wounds = new();
    internal int Damage => Wounds.Count;
    // Seconds the carpenter has worked on the last wound, 0 before the boards are aboard.
    internal int Mend;

    // False if the ship goes down.
    internal bool Hurt(int level, int side)
    {
        if (!Afloat || level <= 0) return true;
        for (int i = 0; i < level && Damage < Wrecked; i++) Wounds.Add((byte)side);
        Shaken = 75;
        // A fresh hole undoes the work on the old one, the boards stay aboard.
        if (Mend > 1) Mend = 1;
        if (Damage < Wrecked) return true;
        Sink();
        return false;
    }

    void Sink()
    {
        if (Berth is { } berth) berth.Ship = 0;
        // Everybody gets ashore with the boat, as long as there is a store to go to.
        var store = game.NearestStore(Owner, Position);
        for (; Settlers > 0 && store != null; Settlers--) store.SpawnSerfGeneric();
        foreach (uint id in Troops)
            if (game.GetSerf(id) is { } knight)
            {
                if (store != null) knight.Muster(store, game.GetBuilding(store.Building).Position);
                else knight.Vanish();
            }
        Troops.Clear();
        foreach (var bow in Crew.ToList())
            if (bow.Aboard) bow.FerryHome(); else bow.Boat = 0;
        Archers = ArchersWanted = 0;
        AbandonParty();
        Settlers = 0;
        game.Scatter(this);
        Array.Clear(Cargo);
        Array.Clear(Plan);
        Settlers = SettlersWanted = KnightsWanted = 0;
        Route.Clear();
        Helm = Loose = Stopping = Auto = Fresh = false;
        Landfall = Destination = Quay = Lane = SlideTo = None;
        QuayCourse = -1;
        House = Home = Partner = 0;
        Lift = -1;
        LiftTicks = Elapsed = Sails = PushX = PushY = Mend = 0;
        Phase = ShipPhase.Sinking;
        game.GetPlayer(Owner).AddNotification(Notification.Type.NewStock, Position, 2);
    }

    internal bool WaitsForCarpenter => Afloat && Damage > 0 && Mend == 0;
    // Where the boards and the steel for it are laid ready: at its quay, and at home even while it is out on another errand.
    internal bool MendsAt(uint house) => WaitsForCarpenter && (Phase == ShipPhase.Docked && House == house || Home == house);

    // At an own quay the crew mends the hull as soon as boards and steel are there, one wound after the other.
    // What is on board already counts as well.
    internal bool CanMend(Inventory store) => (int)store.GetCountOf(Good.Plank) + Cargo[(int)Good.Plank] >= MendBoards &&
        (int)store.GetCountOf(Good.Steel) + Cargo[(int)Good.Steel] >= MendSteel;

    void MendHull(Inventory store)
    {
        if (Damage == 0) return;
        if (Mend == 0)
        {
            if (!CanMend(store)) return;
            Take(Good.Plank, MendBoards);
            Take(Good.Steel, MendSteel);
        }
        if (++Mend <= MendTime) return;
        Mend = 0;
        Wounds.RemoveAt(Damage - 1);

        void Take(Good good, int count)
        {
            for (; count > 0; count--)
                if (store.GetCountOf(good) > 0) store.PopResource(good); else Cargo[(int)good]--;
        }
    }
}

// What was heard and seen of a blow. For the picture and the ear only: neither saved nor compared.
internal readonly record struct ShipBlow(int X, int Y, int Level, uint Ship, uint Other)
{
    // Instead of another ship: a stone of a Tribock, or goods fished out of the water.
    internal const uint Stone = uint.MaxValue, Salvage = uint.MaxValue - 1;
}

public partial class Game
{
    internal readonly List<(uint Number, uint Tick, ShipBlow Blow)> Blows = new();
    uint blowSerial;
    internal void Report(ShipBlow blow)
    {
        if (Blows.Count > 15) Blows.RemoveAt(0);
        Blows.Add((++blowSerial, SimulationTicks, blow));
    }

    // A ship runs into a jetty. It never destroys the house: with two steps
    // of damage nothing goes over the quay any more until it is repaired.
    internal void RamHouse(uint house, int level, uint owner)
    {
        if (GetBuilding(house) is not { IsDone: true, IsBurning: false, BuildingType: Building.Type.Harbour } b) return;
        if (b.SiegeDamage == 0) { b.SiegeLimit = Ship.Wrecked; b.FirstSiegeEngine = b.SecondSiegeEngine = 0; }
        int before = b.SiegeDamage;
        b.SiegeDamage = Math.Min(Ship.Wrecked - 1, before + level);
        if (b.SiegeDamage > before && Repairs.Find(r => r.House == house) is { } repair) b.RepairProgress = repair.Work = Math.Max(0, repair.Work - 50);
        var lord = GetPlayer(b.Player);
        if (lord.IsAI && b.RepairProgress < 0) SiegeOrder(lord, 10, b.Index, b.Position);
        if (owner != b.Player) lord.WarnOfAttack(b.Position, owner, Notification.Type.None);
    }

    internal Inventory NearestStore(uint owner, uint at) => Inventories.Where(i => i.Player == owner && GetBuilding(i.Building) is { IsDone: true, IsBurning: false })
        .OrderBy(i => Map.Distance(GetBuilding(i.Building).Position, at)).ThenBy(i => i.Index).FirstOrDefault();
}
