using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wimpeltal;

internal partial class Player
{
    // Worlds from earlier releases know fewer kinds of houses.
    internal void MakeRoomForNewBuildings()
    {
        state.CompletedBuildingCount.Extend(Global.NUM_BUILDING_TYPES);
        state.IncompleteBuildingCount.Extend(Global.NUM_BUILDING_TYPES);
    }
}

// The same bytes serve the save, the world of a shared match and its checksum.
public partial class Game
{
    const byte SeaVersion = 10;

    internal byte[] SeaData()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        // Worlds without garrisons keep the older form, and with it their checksum.
        bool men = SeaPlaces.Exists(p => p.Garrison[0] + p.Garrison[1] > 0);
        bool watch = SeaPlaces.Exists(p => p.Watch != null);
        w.Write((byte)(watch ? SeaVersion : men ? SeaVersion - 1 : SeaVersion - 2));
        w.Write(shipSerial); w.Write(SeaClock); w.Write((byte)seaTicks);
        w.Write(SeaPlaces.Count);
        foreach (var place in SeaPlaces)
        {
            w.Write(place.Founded); w.Write(place.Manned); w.Write(place.Guard);
            w.Write(place.House); w.Write(place.Water); w.Write(place.Ship); w.Write((byte)place.Kind); w.Write((byte)place.Course); w.Write((sbyte)place.Side);
            Goods(place.Wanted);
            Goods(place.Freight);
            Tiles(place.Ground);
            if (men || watch) { w.Write((byte)place.Garrison[0]); w.Write((byte)place.Garrison[1]); }
            if (watch) w.Write((byte)(place.Watch ?? SeaPlace.FullWatch));
        }
        w.Write(Ships.Count);
        foreach (var s in Ships)
        {
            w.Write(s.Index); w.Write(s.Owner); w.Write(s.X); w.Write(s.Y); w.Write((ushort)s.Heading); w.Write((ushort)s.Speed); w.Write((short)s.Rudder); w.Write(s.Destination);
            w.Write((byte)((s.Helm ? 1 : 0) | (s.Loose ? 2 : 0) | (s.Stopping ? 4 : 0) | (s.Backing > 0 ? 8 : s.Backing < 0 ? 16 : 0))); w.Write((byte)s.Sails); w.Write((ushort)s.Aim);
            w.Write((short)s.PushX); w.Write((short)s.PushY); w.Write((byte)s.Shaken); w.Write((ushort)s.Ghost); w.Write(s.Clear);
            w.Write((byte)s.Phase); w.Write(s.House);
            w.Write(s.Elapsed); w.Write(s.Waiting); w.Write(s.Stay);
            Tiles(s.Route);
            Goods(s.Cargo);
            Goods(s.Plan);
            w.Write((byte)s.Settlers); w.Write((byte)s.SettlersWanted);
            w.Write((sbyte)s.Lift); w.Write(s.LiftTicks); w.Write(s.LiftAboard);
            w.Write(s.Auto); w.Write(s.Fresh); w.Write(s.Home); w.Write(s.Partner);
            w.Write((byte)s.Damage); w.Write(s.Wounds.ToArray()); w.Write((byte)s.Mend);
            w.Write((byte)s.KnightsWanted); w.Write(s.Landfall);
            Tiles(s.Troops);
            w.Write(s.Quay); w.Write(s.Lane); w.Write((sbyte)s.QuayCourse); w.Write(s.SlideTo); w.Write((byte)s.Tries);
            w.Write(s.Shore); w.Write(s.Foe); w.Write((byte)(s.Beaching | (s.Recall ? 4 : 0))); w.Write(s.Next); w.Write(s.NextValue); w.Write(s.NextExtra);
            Tiles(s.Party);
            w.Write((byte)s.Archers); w.Write((byte)s.ArchersWanted); w.Write(s.Told);
            Goods(s.Gift); w.Write(s.Announced);
            if (s.Phase != ShipPhase.Building) continue;
            w.Write((byte)s.Works.Boards); w.Write((byte)s.Works.Steel); w.Write((byte)s.Works.Work); w.Write(s.Works.Priority);
        }
        w.Write(Drift.Count);
        foreach (var f in Drift) { w.Write(f.Position); w.Write((byte)f.Good); w.Write((byte)f.Count); w.Write(f.Until); }
        // Men whose ship went down while they were ashore.
        Tiles(Serfs.Where(s => s.Boat == Serf.Castaway).Select(s => s.Index).ToList());
        var crews = Buildings.Where(b => b.AllArchers.Count != 0).SelectMany(b => b.AllArchers.Select((bow, slot) => (Bow: bow, b.Index, Slot: slot))).Where(c => c.Bow.Boat != 0).ToList();
        w.Write(crews.Count);
        foreach (var (bow, house, slot) in crews) { w.Write(house); w.Write((byte)slot); w.Write(bow.Boat); w.Write(bow.Aboard); }
        w.Write((byte)SeaPlans.Count);
        foreach (var plan in SeaPlans)
        {
            w.Write(plan.Owner); w.Write(plan.Next); w.Write(plan.Called); w.Write((short)plan.Isle); w.Write(plan.Cursor); w.Write(plan.Score); w.Write(plan.Best);
            w.Write((byte)plan.Tasks.Count);
            foreach (var task in plan.Tasks) { w.Write(task.Ship); w.Write(task.Goal); w.Write(task.Since); w.Write((byte)task.Errand); }
            w.Write((byte)plan.Shunned.Count);
            foreach (var (what, until) in plan.Shunned) { w.Write(what); w.Write(until); }
        }
        return stream.ToArray();

        void Goods(int[] goods)
        {
            w.Write((byte)goods.Count(n => n != 0));
            for (int i = 0; i < goods.Length; i++)
                if (goods[i] != 0) { w.Write((byte)i); w.Write((byte)goods[i]); }
        }
        void Tiles(List<uint> tiles)
        {
            w.Write(tiles.Count);
            foreach (uint t in tiles) w.Write(t);
        }
    }

    internal void RestoreSea(byte[] bytes)
    {
        using var r = new BinaryReader(new MemoryStream(bytes, writable: false));
        Ships.Clear();
        SeaPlaces.Clear();
        SeaPlans.Clear();
        byte version = r.ReadByte();
        if (!Map.Island || version is 0 or > SeaVersion) throw Broken();
        shipSerial = r.ReadUInt32(); SeaClock = r.ReadUInt32(); seaTicks = r.ReadByte();
        if (seaTicks >= Ship.StepTicks) throw Broken();
        for (int n = Count(1000); n > 0; n--)
        {
            var place = new SeaPlace
            {
                Founded = r.ReadBoolean(), Manned = r.ReadBoolean(), Guard = r.ReadUInt32(),
                House = r.ReadUInt32(), Water = Tile(false), Ship = r.ReadUInt32(), Kind = (Building.Type)r.ReadByte(), Course = Course(), Side = r.ReadSByte()
            };
            if (place.Side is < -1 or > 1) throw Broken();
            Goods(place.Wanted, HarbourPile);
            Goods(place.Freight, HarbourPile);
            if (version > 1) place.Ground = Tiles(20, true);
            for (int kind = 0; version > 8 && kind < 2; kind++)
                if ((place.Garrison[kind] = r.ReadByte()) > SeaPlace.SendOut) throw Broken();
            if (version > 9)
            {
                int watch = r.ReadByte();
                if (watch > SeaPlace.FullWatch) throw Broken();
                place.Watch = watch == SeaPlace.FullWatch ? null : watch;
            }
            if (GetBuilding(place.House) is not { } house || house.BuildingType != place.Kind || !IsSeaHouse(place.Kind) ||
                SeaPlaceOf(place.House) != null || !Map.IsDeep(place.Water)) throw Broken();
            if (version == 1) place.Ground = GroundOf(place, house);
            SeaPlaces.Add(place);
        }
        for (int n = Count(1000); n > 0; n--)
        {
            var s = new Ship(this, r.ReadUInt32(), r.ReadUInt32()) { X = r.ReadInt32(), Y = r.ReadInt32(), Heading = r.ReadUInt16(), Speed = r.ReadUInt16(), Rudder = r.ReadInt16(), Destination = Tile(true) };
            int manner = r.ReadByte();
            s.Helm = (manner & 1) != 0; s.Loose = (manner & 2) != 0; s.Stopping = (manner & 4) != 0; s.Backing = (manner & 8) != 0 ? 1 : (manner & 16) != 0 ? -1 : 0;
            s.Sails = r.ReadByte(); s.Aim = r.ReadUInt16();
            s.PushX = r.ReadInt16(); s.PushY = r.ReadInt16(); s.Shaken = r.ReadByte(); s.Ghost = r.ReadUInt16(); s.Clear = r.ReadInt32();
            if (manner > 23 || s.Sails > 3 || s.Speed > 2 * Ship.FullSail || s.Rudder is < -400 or > 400 || s.Shaken > 75 || s.Ghost > 400 || s.Clear < 0 || s.PushX is < -8192 or > 8192 || s.PushY is < -8192 or > 8192 ||
                s.X < 0 || s.Y < 0 || s.X >= (int)Map.Columns * 32 * Ship.Unit || s.Y >= (int)Map.Rows * 32 * Ship.Unit) throw Broken();
            s.Phase = (ShipPhase)r.ReadByte();
            s.House = r.ReadUInt32();
            s.Elapsed = Ticks(); s.Waiting = Ticks(); s.Stay = Ticks();
            s.Route = Tiles(4096, true);
            Goods(s.Cargo, Ship.Hold);
            Goods(s.Plan, Ship.Hold);
            s.Settlers = r.ReadByte(); s.SettlersWanted = r.ReadByte();
            s.Lift = r.ReadSByte(); s.LiftTicks = Ticks(); s.LiftAboard = r.ReadBoolean();
            s.Auto = r.ReadBoolean(); s.Fresh = r.ReadBoolean(); s.Home = r.ReadUInt32(); s.Partner = r.ReadUInt32();
            for (int k = r.ReadByte(); k > 0; k--) s.Wounds.Add(r.ReadByte());
            s.Mend = r.ReadByte();
            if (s.Damage > Ship.Wrecked || s.Wounds.Exists(w => w > 3) || s.Mend > Ship.MendTime) throw Broken();
            s.KnightsWanted = r.ReadByte(); s.Landfall = Tile(true);
            if (s.KnightsWanted > Ship.Hold) throw Broken();
            s.Troops.AddRange(Tiles(Ship.Hold, false));
            if (version > 2)
            {
                s.Quay = Tile(true); s.Lane = Tile(true); s.QuayCourse = r.ReadSByte(); s.SlideTo = Tile(true); s.Tries = r.ReadByte();
                bool free = s.Quay == Ship.None;
                if (s.QuayCourse is < -1 or > 5 || s.QuayCourse < 0 != free || s.Lane == Ship.None != free ||
                    s.SlideTo != Ship.None && s.Phase != ShipPhase.Sailing) throw Broken();
            }
            if (version > 3)
            {
                s.Shore = Tile(true); s.Foe = r.ReadUInt32();
                int beach = r.ReadByte();
                s.Beaching = beach & 3; s.Recall = (beach & 4) != 0;
                s.Next = r.ReadUInt32(); s.NextValue = r.ReadUInt32(); s.NextExtra = r.ReadUInt32();
                s.Party.AddRange(Tiles(Ship.Hold, false));
                s.Archers = r.ReadByte(); s.ArchersWanted = r.ReadByte();
                if (version > 4) s.Told = r.ReadBoolean();
                // Version 7 wrote this twice.
                for (int i = version == 7 ? 2 : version > 5 ? 1 : 0; i > 0; i--) { Goods(s.Gift, Ship.Hold); s.Announced = r.ReadBoolean(); }
                if (s.ArchersWanted > Ship.Hold) throw Broken();
                if (beach > 6 || s.Beaching == 3 || s.Beaching != 0 && (s.Shore == Ship.None || s.Phase != ShipPhase.Anchored) ||
                    s.Party.Count > 0 && s.Beaching != 2 || s.Loaded + s.Party.Count > Ship.Hold || s.Next > 15) throw Broken();
                foreach (uint id in s.Party)
                    if (GetSerf(id) is { } man) man.Boat = s.Index; else throw Broken();
            }
            if (s.Phase > ShipPhase.Sinking || s.Index == 0 || s.Index > shipSerial || GetPlayer(s.Owner) == null || s.Loaded > Ship.Hold ||
                s.Lift is < -1 or >= Ship.Goods || Ships.Exists(o => o.Index == s.Index) ||
                s.Settlers > Ship.MaxSettlers || s.SettlersWanted > Ship.MaxSettlers) throw Broken();
            if (s.Phase is ShipPhase.Building or ShipPhase.Docked && SeaPlaceOf(s.House) == null) throw Broken();
            if (s.Phase == ShipPhase.Building)
            {
                s.Works = new ShipWork { Boards = r.ReadByte(), Steel = r.ReadByte(), Work = r.ReadByte(), Priority = r.ReadBoolean() };
                if (s.Works.Boards > Ship.Boards || s.Works.Steel > Ship.Steel || s.Works.Work > 100) throw Broken();
            }
            Ships.Add(s);
        }
        Drift.Clear();
        for (int n = version > 3 ? r.ReadInt32() : 0; n > 0; n--)
        {
            var f = new Flotsam { Position = Tile(false), Good = (Resource.Type)r.ReadByte(), Count = r.ReadByte(), Until = r.ReadUInt32() };
            if ((int)f.Good >= Ship.Goods || f.Count is 0 or > 3) throw Broken();
            Drift.Add(f);
        }
        if (version > 3)
            foreach (uint id in Tiles(100000, false))
                if (GetSerf(id) is { Boat: 0 } man) man.Boat = Serf.Castaway; else throw Broken();
        for (int n = version > 3 ? Count(100000) : 0; n > 0; n--)
        {
            uint house = r.ReadUInt32();
            int slot = r.ReadByte();
            if (GetBuilding(house) is not { } post || slot >= post.AllArchers.Count) throw Broken();
            var bow = post.AllArchers[slot];
            bow.Boat = r.ReadUInt32();
            bow.Aboard = r.ReadBoolean();
            if (bow.Boat == 0) throw Broken();
        }
        for (int n = version > 5 ? r.ReadByte() : 0; n > 0; n--)
        {
            var plan = new SeaPlan { Owner = r.ReadUInt32(), Next = r.ReadUInt32(), Called = r.ReadBoolean(), Isle = r.ReadInt16(), Cursor = r.ReadInt32(), Score = r.ReadInt32(), Best = Tile(true) };
            if (GetPlayer(plan.Owner) == null || plan.Isle < -1 || plan.Isle >= Map.Isles.Count || plan.Cursor < 0) throw Broken();
            for (int k = r.ReadByte(); k > 0; k--)
                plan.Tasks.Add(new SeaTask { Ship = r.ReadUInt32(), Goal = r.ReadUInt32(), Since = r.ReadUInt32(), Errand = (SeaErrand)r.ReadByte() });
            for (int k = r.ReadByte(); k > 0; k--) plan.Shunned.Add((r.ReadUInt32(), r.ReadUInt32()));
            SeaPlans.Add(plan);
        }
        if (r.BaseStream.Position != r.BaseStream.Length) throw Broken();
        MarkQuays();

        static InvalidDataException Broken() => new("Invalid seafaring data.");
        int Count(int most) => r.ReadInt32() is var n && n >= 0 && n <= most ? n : throw Broken();
        int Ticks() => r.ReadInt32() is var n && n >= 0 ? n : throw Broken();
        int Course() => r.ReadByte() is var c && c < 6 ? c : throw Broken();
        uint Tile(bool none) => r.ReadUInt32() is var t && (t < Map.TileCount || none && t == Ship.None) ? t : throw Broken();
        void Goods(int[] goods, int most)
        {
            for (int k = r.ReadByte(); k > 0; k--)
            {
                int good = r.ReadByte(), count = r.ReadByte();
                if (good >= goods.Length || count > most) throw Broken();
                goods[good] = count;
            }
        }
        List<uint> Tiles(int most, bool onMap)
        {
            var tiles = new List<uint>();
            for (int k = Count(most); k > 0; k--) tiles.Add(onMap ? Tile(false) : r.ReadUInt32());
            return tiles;
        }
    }
}
