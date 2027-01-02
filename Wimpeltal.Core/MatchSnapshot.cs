using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Wimpeltal.Serialize;

namespace Wimpeltal;

/// <summary>
/// The exact state of a shared match at one tick. Continuing from it gives the
/// same result as replaying every tick from the start, so devices that loaded a
/// snapshot and devices that replayed can play in the same room.
///
/// It is a cache, not a save format: seed and orders stay the record of a match.
/// The reader checks the shape of every type and the checksum of the match. If
/// anything differs (another version, damaged data) it refuses, and the caller
/// replays the match instead.
///
/// All fields of the simulation objects are taken by reflection, so a new field
/// is included without further work. Presentation and purely local fields are
/// left out in <see cref="Skip"/>.
/// </summary>
internal static class MatchSnapshot
{
    const uint Magic = 0x31534d57; // WMS1
    // A world under the rules of 36 to 40. The mark says so because the match may
    // have begun with earlier ones (OnlineMatch.ApplyRules).
    const uint Rules36 = 0x32534d57; // WMS2
    const uint Rules37 = 0x33534d57; // WMS3
    const uint Rules38 = 0x34534d57; // WMS4
    const uint Rules39 = 0x35534d57; // WMS5
    const uint Rules40 = 0x36534d57; // WMS6
    const uint SiegeSection = 0x53534d57; // WMSS
    const uint SeaSection = 0x41534d57; // WMSA, only once there is a harbour, a yard or a ship
    const uint Partners = 0x50534d57; // WMSP, since 2.3.183 the recipient of every merchant
    const int MaxItems = 1 << 21;

    internal static byte[] Write(OnlineMatch match)
    {
        using var stream = new MemoryStream(1 << 20);
        using (var data = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            data.Write(match.Game.RulesV40 ? Rules40 : match.Game.RulesV39 ? Rules39 : match.Game.StoreRules ? Rules38 : match.Game.SupplyRules ? Rules37 : match.Game.MerchantFlagRules ? Rules36 : Magic);
            data.Write(match.Tick);
            data.Write(match.Checksum());
            new Writer(match.Game, data).Run();
            if (match.Game.SupplyRules)
                foreach (var player in match.Game.Players)
                {
                    data.Write(player.BeerTavern);
                    data.Write(player.BeerMilitary);
                }
            if (match.Game.StoreRules)
                foreach (var store in match.Game.Inventories) data.Write(store.Blocked);
            if (match.Game.RulesV39)
            {
                foreach (var serf in match.Game.Serfs) data.Write(serf.LostSince);
                foreach (var player in match.Game.Players)
                {
                    data.Write(player.Recruiting);
                    data.Write(player.RecruitingPause);
                    foreach (int ticks in player.Swaps) data.Write(ticks);
                    if (match.Game.RulesV75)
                    {
                        var islands = player.IsleSwapData();
                        data.Write(islands.Length);
                        foreach (int part in islands) data.Write(part);
                    }
                }
            }
            if (match.Game.RulesV47)
            {
                foreach (var building in match.Game.Buildings) data.Write(building.ReliefOrders);
                foreach (var serf in match.Game.Serfs) data.Write(serf.SecondLoad);
            }
            if (match.Game.RulesV49)
                foreach (var building in match.Game.Buildings)
                    foreach (var bow in building.AllArchers) data.Write(bow.StrideCredit);
            if (match.Game.RulesV53)
            {
                foreach (var serf in match.Game.Serfs) data.Write(serf.BowReinforcement);
                foreach (var player in match.Game.Players)
                {
                    data.Write(player.bowReserveTarget);
                    data.Write(player.bowReserveCount);
                    data.Write(player.bowReserveSeconds);
                }
            }
            if (match.Game.RulesV54)
            {
                foreach (var farm in match.Game.Buildings)
                    if (farm.BuildingType == Building.Type.Farm) data.Write(farm.WateringsLeft);
                data.Write(match.Game.Map.WateredFields.Count);
                foreach (var (plot, phase) in match.Game.Map.WateredFields)
                {
                    data.Write(plot);
                    data.Write(phase);
                }
            }
            if (match.Game.RulesV55)
                foreach (var player in match.Game.Players) player.Persona.Write(data.Write);
            if (match.Game.RulesV56)
            {
                foreach (var serf in match.Game.Serfs)
                {
                    if (serf.BowReinforcement)
                    {
                        data.Write(serf.BowRelief);
                        data.Write(serf.BowEquipment.Experience);
                        data.Write(serf.BowEquipment.Spent);
                    }
                    data.Write(serf.AssaultOrder);
                    if (serf.LiveExchange is not { } duel) continue;
                    data.Write(duel.AttackWeight);
                    data.Write(duel.DefenseWeight);
                    data.Write(duel.Roll);
                }
                foreach (var store in match.Game.Inventories) data.Write(store.Shared);
                foreach (var post in match.Game.Buildings)
                    foreach (var bow in post.AllArchers)
                    {
                        data.Write(bow.SalvoPair);
                        data.Write(bow.AwaitingRelief);
                    }
                foreach (var player in match.Game.Players)
                {
                    data.Write(player.ReserveReload);
                    data.Write(player.returnedBows.Count);
                    foreach (var kit in player.returnedBows)
                    {
                        data.Write(kit.Experience);
                        data.Write(kit.Spent);
                    }
                }
            }
            if (match.Game.RulesV64)
                foreach (var store in match.Game.Inventories)
                {
                    data.Write(store.GateTrip);
                    data.Write(store.GatePorter);
                }
            if (match.Game.RulesV65)
                foreach (var flag in match.Game.Flags) data.Write(flag.Turn);
            if(match.Game.RulesV58)
            {
                var siege=match.Game.SiegeData();
                data.Write(SiegeSection);
                data.Write(siege.Length);
                data.Write(siege);
            }
            if (match.Game.HasSeafaring)
            {
                var sea = match.Game.SeaData();
                data.Write(SeaSection);
                data.Write(sea.Length);
                data.Write(sea);
            }
            data.Write(Partners);
            foreach (var building in match.Game.Buildings) data.Write(building.TradePartner);
            data.Write(Magic);
        }
        return stream.ToArray();
    }

    /// <summary>Fills a match that was just created for the same room. False: discard it and replay.</summary>
    internal static bool Restore(OnlineMatch match, byte[] bytes)
    {
        try
        {
            using var data = new BinaryReader(new MemoryStream(bytes, writable: false), Encoding.UTF8);
            if (match.Tick != 0) return false;
            uint mark = data.ReadUInt32();
            if (mark is not (Magic or Rules36 or Rules37 or Rules38 or Rules39 or Rules40)) return false;
            int tick = data.ReadInt32();
            string checksum = data.ReadString();
            if (tick < 0) return false;
            new Reader(match.Game, data).Run();
            foreach (var player in match.Game.Players) player.MakeRoomForNewBuildings();
            if (mark != Magic) OnlineMatch.ApplyRules(match.Game, mark switch { Rules40 => 40u, Rules39 => 39u, Rules38 => 38u, Rules37 => 37u, _ => 36u });
            if (mark is Rules37 or Rules38 or Rules39 or Rules40)
                foreach (var player in match.Game.Players)
                {
                    player.BeerTavern = data.ReadUInt32();
                    player.BeerMilitary = data.ReadUInt32();
                }
            if (mark is Rules38 or Rules39 or Rules40)
                foreach (var store in match.Game.Inventories) store.RestoreBlocked(data.ReadUInt32());
            if (mark is Rules39 or Rules40)
            {
                foreach (var serf in match.Game.Serfs) serf.LostSince = data.ReadUInt32();
                foreach (var player in match.Game.Players)
                {
                    player.Recruiting = data.ReadUInt32();
                    player.RecruitingPause = data.ReadUInt32();
                    for (int zone = 0; zone < player.Swaps.Length; zone++) player.RestoreSwap(zone, data.ReadInt32());
                    if (match.Game.RulesV75)
                    {
                        var islands = new int[Math.Clamp(data.ReadInt32(), 0, 4 * 64)];
                        for (int i = 0; i < islands.Length; i++) islands[i] = data.ReadInt32();
                        player.RestoreIsleSwaps(islands);
                    }
                }
            }
            if (match.Game.RulesV47)
            {
                foreach (var building in match.Game.Buildings) building.ReliefOrders = data.ReadByte();
                foreach (var serf in match.Game.Serfs) serf.SecondLoad = data.ReadUInt32();
            }
            if (match.Game.RulesV49)
                foreach (var building in match.Game.Buildings)
                    foreach (var bow in building.AllArchers) bow.StrideCredit = data.ReadByte();
            if (match.Game.RulesV53)
            {
                foreach (var serf in match.Game.Serfs) serf.BowReinforcement = data.ReadBoolean();
                foreach (var player in match.Game.Players)
                {
                    player.bowReserveTarget = data.ReadInt32();
                    player.bowReserveCount = data.ReadInt32();
                    player.bowReserveSeconds = data.ReadInt32();
                }
            }
            if (match.Game.RulesV54)
            {
                foreach (var farm in match.Game.Buildings)
                    if (farm.BuildingType == Building.Type.Farm)
                    {
                        farm.WateringsLeft = data.ReadByte();
                        if (farm.WateringsLeft > Building.WateringLimit(match.Game)) return false;
                    }
                var map = match.Game.Map;
                int count = data.ReadInt32();
                if (count < 0 || count > map.TileCount) return false;
                for (int i = 0; i < count; ++i)
                {
                    uint plot = data.ReadUInt32(), phase = data.ReadUInt32();
                    if (plot >= map.TileCount || phase >= Map.WateredStageSeconds) return false;
                    map.WateredFields.Add((plot, phase));
                }
            }
            if (match.Game.RulesV55)
                foreach (var player in match.Game.Players)
                    player.Persona.Read(data.ReadUInt32, match.Game.Map.TileCount, match.Game.GameTime);
            if (match.Game.RulesV56)
            {
                foreach (var serf in match.Game.Serfs)
                {
                    if (serf.BowReinforcement)
                    {
                        serf.BowRelief = data.ReadBoolean();
                        if (serf.BowRelief) match.Game.GetPlayer(serf.Player).ReliefsOnRoad++;
                        serf.BowEquipment = new(data.ReadUInt32(), data.ReadInt32());
                        if (serf.BowEquipment.Spent is < 0 or > 6) return false;
                    }
                    serf.AssaultOrder = data.ReadInt64();
                    if (serf.LiveExchange is not { } duel) continue;
                    duel.AttackWeight = data.ReadUInt32();
                    duel.DefenseWeight = data.ReadUInt32();
                    duel.Roll = data.ReadUInt16();
                }
                foreach (var store in match.Game.Inventories) store.RestoreShared(data.ReadUInt32());
                foreach (var post in match.Game.Buildings)
                    foreach (var bow in post.AllArchers)
                    {
                        bow.SalvoPair = data.ReadUInt64();
                        bow.AwaitingRelief = data.ReadBoolean();
                    }
                foreach (var player in match.Game.Players)
                {
                    player.returnedBows.Clear();
                    player.ReserveReload = data.ReadInt32();
                    int count = data.ReadInt32();
                    if (count < 0 || count > player.BowReserveCount) return false;
                    for (int i = 0; i < count; ++i)
                    {
                        var kit = new BowKit(data.ReadUInt32(), data.ReadInt32());
                        if (kit.Spent is < 0 or > 6) return false;
                        player.returnedBows.Add(kit);
                    }
                    if (player.ReserveReload is < 0 or > 30 ||
                        player.ReserveReload > 0 && !player.returnedBows.Exists(k => k.Spent == 6)) return false;
                }
            }
            if (match.Game.RulesV64)
                foreach (var store in match.Game.Inventories)
                    if (!store.RestoreGate(data.ReadUInt32(), data.ReadUInt32())) return false;
            if (match.Game.RulesV65)
                foreach (var flag in match.Game.Flags)
                    if (!flag.RestoreTurn(data.ReadUInt32())) return false;
            uint end=data.ReadUInt32();
            if(match.Game.RulesV58 && end==SiegeSection)
            {
                int size=data.ReadInt32();
                if(size<0 || size>bytes.Length)return false;
                match.Game.RestoreSiege(data.ReadBytes(size));
                end=data.ReadUInt32();
            }
            if (match.Game.RulesV73 && end == SeaSection)
            {
                int size = data.ReadInt32();
                if (size < 0 || size > bytes.Length) return false;
                match.Game.RestoreSea(data.ReadBytes(size));
                end = data.ReadUInt32();
            }
            if (end == Partners)
            {
                foreach (var building in match.Game.Buildings) building.TradePartner = data.ReadInt32();
                end = data.ReadUInt32();
            }
            if (end != Magic || data.BaseStream.Position != data.BaseStream.Length) return false;
            match.Resume(tick);
            if (match.Checksum() != checksum) return false;
            match.Game.RebuildVisuals();
            return true;
        }
        catch (Exception e)
        {
            Log.Warn.Write(ErrorSystemType.Savegame, "Match snapshot refused: " + e.Message);
            return false;
        }
    }

    /// <summary>Tests: the reading part alone, with its exception.</summary>
    internal static void Probe(OnlineMatch match, BinaryReader data) => new Reader(match.Game, data).Run();

    enum Ref : byte { Null, Seen, GameObject, New, Game, Map, Search }

    // Presentation, network bookkeeping of the native version and choices of the local player.
    static readonly HashSet<string> Local =
    [
        // Follow from the ruleset or the mark. Worlds from before 2.3.177 stay readable.
        "Game.BurnSiteRules", "Game.MerchantFlagRules", "Game.SupplyRules", "Game.StoreRules", "Game.RulesV39", "Game.RulesV40", "Game.RulesV41", "Game.MiddleAttackRules", "Game.RulesV43", "Game.RulesV44", "Game.RulesV45", "Game.RulesV46", "Game.RulesV47", "Game.RulesV48", "Game.RulesV49", "Game.RulesV50", "Game.RulesV51", "Game.RulesV52", "Game.RulesV53", "Game.RulesV54", "Game.RulesV55", "Game.RulesV56", "Game.RulesV57", "Game.RulesV58", "Game.CoopDepotRules", "Game.RulesV60", "Game.RulesV61", "Game.RulesV62", "Game.DirectGrading", "Game.RulesV63", "Game.RulesV64", "Game.RulesV65", "Game.RulesV66", "Game.RulesV67", "Game.RulesV68", "Game.RulesV69", "Game.RulesV70", "Game.RulesV71", "Game.RulesV73", "Game.RulesV74", "Game.RulesV75", "Game.RulesV76", "Game.HomeSites", "Game.stonesAfloat", "Game.Ships", "Game.Drift", "Game.SeaPlaces", "Game.SeaPlans", "Map.shores", "Game.shipSerial", "Game.SeaClock", "Game.seaTicks", "Game.Blows", "Game.blowSerial", "Map.room", "Map.isles", "Map.isleOf", "Map.deep", "Map.waters", "Map.LargestWaters", "Map.salt", "Map.Quays", "Game.FastRoads", // Counted again when needed.
       
        "Building.legacyResidence", "Building.savedBowPlanks", // Only applies to text saves. A room always uses its own rule.
        "Bridge.PlankCost", // Derived from the room rules and span length.
        // Only free single-player games select a victory condition and cache a remaining post.
        "Game.LocalTribockAdvice","Game.MissionReminderHandled",
        "Inventory.GateTrip", "Inventory.GatePorter", "Flag.turn",
        "Game.FadingLogs","Game.stoneRuns","Serf.StoneRun","Serf.SiegeTask","Game.Tribocks","Game.Depots","Game.SiegeShots","Game.FirstTribockShots","Game.Repairs",
        "Game.siegeSerial","Building.SiegeDamage","Building.SiegeLimit","Building.FirstSiegeEngine","Building.SecondSiegeEngine",
        "Building.RepairWorker","Building.RepairProgress",
        "Game.CustomVictory", "Game.CustomTribock", "Game.CustomShips", "Game.survivingPost",
        "PlayerInfo.SelectedCharacter", // Free-game setup only. Online seats always use their assigned face.
        // Written separately under the rules of the room.
        "Building.WateringsLeft", "Map.WateredFields",
        "Player.returnedBows", "Player.ReliefsOnRoad", "Player.ReserveReload", "Serf.BowEquipment", "Serf.BowRelief", "Bowman.AwaitingRelief",
        "Player.Persona", "Player.bowReserveTarget", "Player.bowReserveCount", "Player.bowReserveSeconds", "Serf.BowReinforcement", "Serf.AssaultOrder", "Serf.Boat",
        "Player.BeerTavern", "Player.BeerMilitary", "Player.Recruiting", "Player.RecruitingPause", "Player.swaps", "Player.isleSwaps", "Player.MessageArrived", "Inventory.Blocked", "Inventory.Shared", "Serf.LostSince", "Bowman.StrideCredit", "Bowman.SalvoPair", "Bowman.Boat", "Bowman.Aboard",
        "StateDataAttacking.AttackWeight", "StateDataAttacking.DefenseWeight", "StateDataAttacking.Roll", "Building.TradePartner", "Building.ReliefOrders",
        "Game.SavedChronicle", "Serf.Escape", "Serf.ArrowFall",
        "Game.Online", "Game.PendingVictorySeconds", "Game.RoundRoadCorners", "Game.lastScrollX", "Game.lastScrollY", "Game.mapScrolled",
        "Game.renderObjectArea", "Game.nextRenderObjectArea",
        "Map.changedObjects", "Map.changedPaths", "Map.changeHandlers", "Map.Geometry", "Map.spiralPosPattern",
        "Map.RoadRevision", "Map.TerrainRevision", "Map.landscapeTiles", "Map.sea", "Map.gameTiles", "Map.WaterCrossings",
        "Flag.fallingUntil", "Flag.Tag", "StateData.ChangedVirtualDataMembers", "StateDataWalking.secondLoad", "Serf.SecondPickupSlot",
        "Player.notifications", "Player.siegeAlerts", "Player.nextSiegeLetter", "Player.HasNotifications", "Player.newStoredMail", "Player.selectedBuildingIndex",
        "Player.SelectedObjectIndex"
    ];

    static string NameOf(FieldInfo field) =>
        field.Name.StartsWith('<') ? field.Name[1..field.Name.IndexOf('>')] : field.Name;

    static bool Presents(Type type) =>
        type.Namespace is "Wimpeltal.Render" or "Wimpeltal.Audio" ||
        type.HasElementType && Presents(type.GetElementType()) ||
        type.IsGenericType && type.GetGenericArguments().Any(Presents);

    static bool Skip(FieldInfo field)
    {
        var owner = field.DeclaringType;
        var type = field.FieldType;
        if (owner == typeof(State) || type.IsInterface || typeof(Delegate).IsAssignableFrom(type) || Presents(type)) return true;
        if (owner.IsGenericType && owner.GetGenericTypeDefinition() == typeof(DirtyArray<>)) return NameOf(field) != "array";
        return Local.Contains(owner.Name + "." + NameOf(field));
    }

    // One plan per type. The hash travels with the data and catches every
    // added, removed or changed field.
    sealed class Shape
    {
        internal readonly FieldInfo[] Fields;
        internal readonly ulong Hash = 14695981039346656037UL;

        Shape(Type type, string omit = null)
        {
            var fields = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(object) && t != typeof(ValueType); t = t.BaseType)
                fields.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.DeclaredOnly).Where(f => f.Name != omit && !Skip(f) && !IsMember(f))
                    .OrderBy(f => f.Name, StringComparer.Ordinal));
            Fields = fields.ToArray();
            foreach (var f in Fields)
                foreach (char c in f.Name + ":" + f.FieldType + ";")
                    Hash = unchecked((Hash ^ c) * 1099511628211UL);
        }

        // Older rooms predate the visual list of builders lost during repairs.
        internal static readonly Shape BeforeFallenBuilders = new(typeof(Game), nameof(Game.FallenBuilders));
        static readonly Dictionary<Type, Shape> shapes = new();
        internal static Shape Of(Type type) =>
            shapes.TryGetValue(type, out var shape) ? shape : shapes[type] = new Shape(type);
    }

    static bool IsPlain(Type type) => type.IsPrimitive || type.IsEnum;
    static bool IsCollection(Type type) =>
        type.IsArray || type.Namespace is "System.Collections.Generic" or "System.Collections.Concurrent";

    static int KindOf(object item) => item switch
    {
        Player => 0, Flag => 1, Inventory => 2, Building => 3, Serf => 4, _ => -1
    };

    static GameObject Find(Game game, int kind, uint index) => kind switch
    {
        0 => game.Players[index], 1 => game.Flags[index], 2 => game.Inventories[index],
        3 => game.Buildings[index], 4 => game.Serfs[index],
        _ => throw new InvalidDataException("Unknown object kind.")
    };

    // An object that has left the game but is still referred to, such as the
    // demolished target of a caravan.
    static GameObject Detached(Game game, Type type, uint index) =>
        type == typeof(Player) ? new Player(game, index) :
        type == typeof(Flag) ? new Flag(game, index) :
        type == typeof(Inventory) ? new Inventory(game, index) :
        type == typeof(Building) ? new Building(game, index) : new Serf(game, index);

    static IEnumerable<GameObject> Objects(Game game) =>
        game.Players.Cast<GameObject>().Concat(game.Flags).Concat(game.Inventories).Concat(game.Buildings).Concat(game.Serfs);

    // The five collections of the game are written by themselves.
    static bool IsMember(FieldInfo field)
    {
        for (var type = field.FieldType; type != null; type = type.BaseType)
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Collection<>)) return true;
        return false;
    }

    sealed class Writer(Game game, BinaryWriter data)
    {
        readonly Dictionary<object, int> seen = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<Type, int> types = new();

        internal void Run()
        {
            game.Players.WriteMembers(data);
            game.Flags.WriteMembers(data);
            game.Inventories.WriteMembers(data);
            game.Buildings.WriteMembers(data);
            game.Serfs.WriteMembers(data);
            game.Map.WriteTiles(data);
            Fields(game);
            Fields(game.Map);
            foreach (var item in Objects(game)) Fields(item);
        }

        void TypeOf(Type type)
        {
            if (types.TryGetValue(type, out int id))
            {
                data.Write7BitEncodedInt(id);
                return;
            }
            data.Write7BitEncodedInt(types.Count);
            types[type] = types.Count;
            data.Write(type.FullName!);
            data.Write(Shape.Of(type).Hash);
        }

        void Fields(object item)
        {
            TypeOf(item.GetType());
            Content(item);
        }

        void Content(object item)
        {
            foreach (var field in Shape.Of(item.GetType()).Fields)
                Value(field.FieldType, field.GetValue(item));
        }

        void Value(Type type, object value)
        {
            if (IsPlain(type)) Plain(type, value);
            else if (type == typeof(string))
            {
                data.Write(value != null);
                if (value != null) data.Write((string)value);
            }
            else if (Nullable.GetUnderlyingType(type) is { } inner)
            {
                data.Write(value != null);
                if (value != null) Value(inner, value);
            }
            else if (type.IsValueType) Content(value);
            else Reference(type, value);
        }

        void Plain(Type type, object value)
        {
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.Boolean: data.Write((bool)value); break;
                case TypeCode.Byte: data.Write((byte)value); break;
                case TypeCode.SByte: data.Write((sbyte)value); break;
                case TypeCode.Int16: data.Write((short)value); break;
                case TypeCode.UInt16: data.Write((ushort)value); break;
                case TypeCode.Int32: data.Write7BitEncodedInt((int)value); break;
                case TypeCode.UInt32: data.Write7BitEncodedInt(unchecked((int)(uint)value)); break;
                case TypeCode.Int64: data.Write((long)value); break;
                case TypeCode.UInt64: data.Write((ulong)value); break;
                case TypeCode.Single: data.Write((float)value); break;
                case TypeCode.Double: data.Write((double)value); break;
                default: throw new NotSupportedException(type.FullName);
            }
        }

        void Tag(Ref tag) => data.Write((byte)tag);

        void Reference(Type declared, object value)
        {
            // Plain objects are only locks. They keep the instance of the new match.
            if (value == null || value.GetType() == typeof(object)) { Tag(Ref.Null); return; }
            if (ReferenceEquals(value, game)) { Tag(Ref.Game); return; }
            if (ReferenceEquals(value, game.Map)) { Tag(Ref.Map); return; }
            if (value is Task<uint> search)
            {
                // The browser searches at once, so a search is always complete here.
                if (!search.IsCompletedSuccessfully) throw new NotSupportedException("Unfinished search.");
                Tag(Ref.Search);
                data.Write7BitEncodedInt(unchecked((int)search.Result));
                return;
            }
            int kind = KindOf(value);
            if (kind >= 0 && ReferenceEquals(Find(game, kind, ((GameObject)value).Index), value))
            {
                Tag(Ref.GameObject);
                data.Write((byte)kind);
                data.Write7BitEncodedInt((int)((GameObject)value).Index);
                return;
            }
            if (seen.TryGetValue(value, out int id))
            {
                Tag(Ref.Seen);
                data.Write7BitEncodedInt(id);
                return;
            }
            seen[value] = seen.Count;
            Tag(Ref.New);
            var type = value.GetType();
            if (IsCollection(type))
            {
                if (type != declared) throw new NotSupportedException(declared + " holds " + type);
                Items(type, value);
                return;
            }
            TypeOf(type);
            if (kind >= 0) data.Write7BitEncodedInt((int)((GameObject)value).Index);
            Content(value);
        }

        void Items(Type type, object value)
        {
            if (value is Array array)
            {
                var element = type.GetElementType()!;
                for (int i = 0; i < array.Rank; i++) data.Write7BitEncodedInt(array.GetLength(i));
                if (IsPlain(element))
                {
                    var raw = new byte[Buffer.ByteLength(array)];
                    Buffer.BlockCopy(array, 0, raw, 0, raw.Length);
                    data.Write(raw);
                }
                else foreach (var item in array) Value(element, item);
                return;
            }
            var arguments = type.GetGenericArguments();
            if (value is IDictionary map)
            {
                data.Write7BitEncodedInt(map.Count);
                foreach (DictionaryEntry entry in map)
                {
                    Value(arguments[0], entry.Key);
                    Value(arguments[1], entry.Value);
                }
                return;
            }
            var items = ((IEnumerable)value).Cast<object>().ToArray();
            data.Write7BitEncodedInt(items.Length);
            foreach (var item in items) Value(arguments[0], item);
        }
    }

    sealed class Reader(Game game, BinaryReader data)
    {
        readonly List<object> seen = new();
        readonly HashSet<object> claimed = new(ReferenceEqualityComparer.Instance);
        readonly List<Type> types = new();
        Shape gameShape;

        internal void Run()
        {
            game.Players.ReadMembers(data);
            game.Flags.ReadMembers(data);
            game.Inventories.ReadMembers(data);
            game.Buildings.ReadMembers(data);
            game.Serfs.ReadMembers(data);
            game.Map.ReadTiles(data);
            Fields(game);
            Fields(game.Map);
            foreach (var item in Objects(game).ToList()) Fields(item);
            foreach (var span in game.Bridges) span.PlankCost = game.BridgePlanks(span.Length);
        }

        // Only types of the simulation itself can be named by the data.
        Type TypeOf()
        {
            int id = data.Read7BitEncodedInt();
            if (id >= 0 && id < types.Count) return types[id];
            if (id != types.Count) throw new InvalidDataException("Unknown type number.");
            string name = data.ReadString();
            var type = typeof(Game).Assembly.GetType(name);
            if (type == null || type.IsAbstract || type.IsInterface || type.ContainsGenericParameters ||
                type.Namespace is not ("Wimpeltal" or "Wimpeltal.AIStates" or "Wimpeltal.Serialize") ||
                typeof(Delegate).IsAssignableFrom(type))
                throw new InvalidDataException("The type " + name + " differs.");
            ulong hash = data.ReadUInt64();
            if (type == typeof(Game) && hash == Shape.BeforeFallenBuilders.Hash)
                gameShape = Shape.BeforeFallenBuilders;
            else if (hash != Shape.Of(type).Hash)
                throw new InvalidDataException("The type " + name + " differs.");
            types.Add(type);
            return type;
        }

        void Fields(object item)
        {
            if (TypeOf() != item.GetType()) throw new InvalidDataException("Unexpected object.");
            Content(item);
        }

        void Content(object item)
        {
            var shape = item is Game && gameShape != null ? gameShape : Shape.Of(item.GetType());
            foreach (var field in shape.Fields)
            {
                var type = field.FieldType;
                bool plain = type.IsValueType || type == typeof(string);
                var old = plain ? null : field.GetValue(item);
                var value = Value(type, old, item, field.IsInitOnly);
                if (plain || !ReferenceEquals(old, value)) field.SetValue(item, value);
            }
        }

        object Value(Type type, object old, object owner, bool keep)
        {
            if (IsPlain(type)) return Plain(type);
            if (type == typeof(string)) return data.ReadBoolean() ? data.ReadString() : null;
            if (Nullable.GetUnderlyingType(type) is { } inner) return data.ReadBoolean() ? Value(inner, null, owner, false) : null;
            if (!type.IsValueType) return Reference(type, old, owner, keep);
            var box = RuntimeHelpers.GetUninitializedObject(type);
            foreach (var field in Shape.Of(type).Fields) field.SetValue(box, Value(field.FieldType, null, owner, false));
            return box;
        }

        object Plain(Type type)
        {
            object value = Type.GetTypeCode(type) switch
            {
                TypeCode.Boolean => data.ReadBoolean(),
                TypeCode.Byte => data.ReadByte(),
                TypeCode.SByte => data.ReadSByte(),
                TypeCode.Int16 => data.ReadInt16(),
                TypeCode.UInt16 => data.ReadUInt16(),
                TypeCode.Int32 => data.Read7BitEncodedInt(),
                TypeCode.UInt32 => unchecked((uint)data.Read7BitEncodedInt()),
                TypeCode.Int64 => data.ReadInt64(),
                TypeCode.UInt64 => data.ReadUInt64(),
                TypeCode.Single => data.ReadSingle(),
                TypeCode.Double => (object)data.ReadDouble(),
                _ => throw new InvalidDataException(type.FullName)
            };
            return type.IsEnum ? Enum.ToObject(type, value) : value;
        }

        object Reference(Type declared, object old, object owner, bool keep)
        {
            switch ((Ref)data.ReadByte())
            {
                case Ref.Null: return old?.GetType() == typeof(object) ? old : null;
                case Ref.Game: return game;
                case Ref.Map: return game.Map;
                case Ref.Search: return Task.FromResult(unchecked((uint)data.Read7BitEncodedInt()));
                case Ref.Seen: return seen[data.Read7BitEncodedInt()];
                case Ref.GameObject:
                    return Find(game, data.ReadByte(), unchecked((uint)data.Read7BitEncodedInt()))
                        ?? throw new InvalidDataException("Missing object.");
                case Ref.New: break;
                default: throw new InvalidDataException("Unknown reference.");
            }
            if (IsCollection(declared)) return Items(declared, old, owner);
            var type = TypeOf();
            if (!declared.IsAssignableFrom(type)) throw new InvalidDataException("Unexpected type " + type.Name);
            object item;
            if (typeof(GameObject).IsAssignableFrom(type))
                item = Detached(game, type, unchecked((uint)data.Read7BitEncodedInt()));
            // States and their arrays report changes to their owner. Keep the
            // instances that the constructors have connected.
            else if (old?.GetType() == type && (keep || typeof(IState).IsAssignableFrom(type) || type == typeof(AI) ||
                typeof(IDirtyArray).IsAssignableFrom(type)) && !claimed.Contains(old))
                item = old;
            else item = Create(type, owner);
            claimed.Add(item);
            seen.Add(item);
            Content(item);
            return item;
        }

        static object Create(Type type, object owner)
        {
            if (!typeof(IState).IsAssignableFrom(type) && !typeof(IDirtyArray).IsAssignableFrom(type))
            {
                var item = RuntimeHelpers.GetUninitializedObject(type);
                foreach (var field in Shape.Of(type).Fields)
                    if (field.FieldType == typeof(object)) field.SetValue(item, new object());
                return item;
            }
            foreach (var constructor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var parameters = constructor.GetParameters();
                if (parameters.Length == 0) return constructor.Invoke(null);
                if (parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(owner))
                    return constructor.Invoke([owner]);
            }
            throw new InvalidDataException("Cannot create " + type.Name);
        }

        object Items(Type type, object old, object owner)
        {
            int slot = seen.Count;
            seen.Add(null);
            int count = Count();
            if (type.IsArray)
            {
                var element = type.GetElementType()!;
                var lengths = new int[type.GetArrayRank()];
                lengths[0] = count;
                long total = count;
                for (int i = 1; i < lengths.Length; i++) total *= lengths[i] = Count();
                if (total > MaxItems) throw new InvalidDataException("Array too large.");
                // Elements such as stock slots are connected to their owner as well.
                bool reuse = old is Array { Rank: 1 } before && lengths.Length == 1 && before.Length == count &&
                    !IsPlain(element) && !claimed.Contains(old);
                var array = reuse ? (Array)old : Array.CreateInstance(element, lengths);
                claimed.Add(array);
                seen[slot] = array;
                if (IsPlain(element))
                {
                    int size = Buffer.ByteLength(array);
                    var raw = data.ReadBytes(size);
                    if (raw.Length != size) throw new EndOfStreamException();
                    Buffer.BlockCopy(raw, 0, array, 0, size);
                }
                else if (lengths.Length != 1) throw new InvalidDataException("Unsupported array.");
                else for (int i = 0; i < count; i++)
                    array.SetValue(Value(element, reuse && !element.IsValueType ? array.GetValue(i) : null, owner, false), i);
                return array;
            }
            var value = old != null && old.GetType() == type && !claimed.Contains(old) ? old : Activator.CreateInstance(type);
            claimed.Add(value);
            seen[slot] = value;
            var arguments = type.GetGenericArguments();
            object Next() => Value(arguments[0], null, owner, false);
            switch (value)
            {
                case IDictionary map:
                    map.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        var key = Next();
                        map.Add(key, Value(arguments[1], null, owner, false));
                    }
                    break;
                case IList list:
                    list.Clear();
                    for (int i = 0; i < count; i++) list.Add(Next());
                    break;
                case Queue<uint> queue:
                    queue.Clear();
                    for (int i = 0; i < count; i++) queue.Enqueue((uint)Next());
                    break;
                case HashSet<uint> set:
                    set.Clear();
                    for (int i = 0; i < count; i++) set.Add((uint)Next());
                    break;
                case HashSet<Player> set:
                    set.Clear();
                    for (int i = 0; i < count; i++) set.Add((Player)Next());
                    break;
                case Stack<AIState> stack: Pile(stack); break;
                case Stack<Direction> stack: Pile(stack); break;
                default: throw new InvalidDataException("Unsupported collection " + type);
            }
            return value;

            // A stack is enumerated from its top.
            void Pile<T>(Stack<T> stack)
            {
                var items = new T[count];
                for (int i = 0; i < count; i++) items[i] = (T)Next();
                stack.Clear();
                for (int i = count - 1; i >= 0; i--) stack.Push(items[i]);
            }
        }

        int Count()
        {
            int count = data.Read7BitEncodedInt();
            if (count < 0 || count > MaxItems) throw new InvalidDataException("Invalid size.");
            return count;
        }
    }
}
