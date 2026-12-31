using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wimpeltal;

internal sealed partial class Bridge
{
    public uint Start, End, Owner;
    public Direction Direction;
    public int Length, Progress;
    public bool HasBuilder;
    internal bool Finished => Progress == 100;

    internal Road Span(Map map, uint from)
    {
        var road = new Road();
        road.Start(from);
        for (int i = 0; i < Length; i++)
            road.Extend(map, from == Start ? Direction : Direction.Reverse());
        return road;
    }
}

public partial class Game
{
    internal bool BridgeRules { get; set; } = true;
    internal bool BridgeApproaches { get; set; } = true;
    internal bool BridgePlanning { get; set; } = true;
    readonly List<Bridge> bridges = new();
    internal IReadOnlyList<Bridge> Bridges => bridges;

    // Bridge links live in the flag network. Map paths and occupancy below
    // the deck remain exclusively available to the water route.
    internal Bridge BridgeAt(uint from, Direction dir) =>
        Map.BridgeEdges.TryGetValue((from, dir), out var b) && (from == b.Start || from == b.End) ? b : null;

    internal bool HasBridgeBank(uint pos)
    {
        foreach (var b in bridges)
            if (pos == b.Start || pos == b.End) return true;
        return false;
    }

    internal bool CanBuildBridge(uint from, Direction dir, Player player, out uint to)
    {
        to = Global.INVALID_MAPPOS;
        if (from >= Map.TileCount || !Map.HasFlag(from) ||
            !BridgeSite(from, dir, player, out var end, out _) ||
            !Bridge.CanSupply(this, GetFlagAtPosition(from))) return false;
        to = end;
        return true;
    }

    // A bank can be selected before its flag exists. Prefer a drawn approach,
    // otherwise offer a short connection from the nearest supplied flag.
    internal Road FindApproach(uint bank, Player player)
    {
        Road best = null;
        foreach (var flag in GetPlayerFlags(player))
        {
            if (flag.Index == 0 || Map.Distance(flag.Position, bank) is < 2 or > 6 ||
                !Bridge.CanSupply(this, flag)) continue;
            var road = Pathfinder.FindShortestPath(Map, flag.Position, bank, maxLength: 6, landOnly: true);
            if (road.Valid && (best == null || road.Cost < best.Cost)) best = road;
        }
        return best;
    }

    internal bool CanApproach(Road road, Direction dir, Player player, out uint target)
    {
        target = Global.INVALID_MAPPOS;
        uint bank = 0;
        bool water = false;
        if (!BridgeApproaches || road == null || road.Length is < 2 or > Road.MaxLength ||
            !BridgeSite(road.EndPosition, dir, player, out var end, out _) ||
            CanBuildRoad(road, player, ref bank, ref water, true) != 1 || water ||
            bank != road.EndPosition || road.HasPosition(Map, end) ||
            !Bridge.CanSupply(this, GetFlagAtPosition(road.StartPosition))) return false;
        target = end;
        return true;
    }

    internal bool BuildApproach(Road road, Direction dir, uint target, Player player)
    {
        if (!CanApproach(road, dir, player, out var end) || end != target) return false;
        uint bank = road.EndPosition;
        bool placeFlag = !Map.HasFlag(bank);
        if (placeFlag && !BuildFlag(bank, player)) return false;
        if (BuildRoad(road, player, true)) return BuildBridge(bank, dir, player);
        if (placeFlag) DemolishFlag(bank, player);
        return false;
    }

    // Evaluate the physical span from either end. Planning a future bank
    // must not insert flags, reserve edges or change the search counters.
    internal bool BridgeSite(uint from, Direction dir, Player player, out uint to, out int length)
    {
        to = Global.INVALID_MAPPOS;
        length = 0;
        if (!BridgeRules || from >= Map.TileCount || dir is < Direction.Right or > Direction.Up ||
            !TakesOrders(player) || Map.GetOwner(from) != player.Index || Map.IsInWater(from)) return false;
        if (Map.HasFlag(from))
        {
            if (GetFlagAtPosition(from) is not { } start || start.Player != player.Index || start.HasPath(dir))
                return false;
        }
        else if (Map.Paths(from) != 0 || !CanBuildFlag(from, player)) return false;

        uint pos = from;
        for (int step = 1; step <= 3; step++)
        {
            if (Map.BridgeEdges.ContainsKey((pos, dir)) || Map.HasPath(pos, dir) ||
                !Map.RoadSegmentInWater(pos, dir)) return false;
            pos = Map.Move(pos, dir);
            if (!Map.HasOwner(pos) || Map.GetOwner(pos) != player.Index) return false;
            if (Map.IsInWater(pos))
            {
                if (Map.BridgeDecks.ContainsKey(pos) || Map.HasFlag(pos) || Map.HasBuilding(pos)) return false;
                continue;
            }

            if (step < 2 || Math.Abs((int)Map.GetHeight(pos) - (int)Map.GetHeight(from)) > 2) return false;
            if (Map.HasFlag(pos))
            {
                var end = GetFlagAtPosition(pos);
                if (end == null || end.Player != player.Index || end.HasPath(dir.Reverse())) return false;
            }
            else if (Map.Paths(pos) != 0 || !CanBuildFlag(pos, player)) return false;

            length = step;
            to = pos;
            return true;
        }
        return false;
    }

    internal int BridgePlanks(int length) => RulesV57 ? 2 : length + 1;

    internal bool BuildBridge(uint from, Direction dir, Player player)
    {
        if (!CanBuildBridge(from, dir, player, out var end) ||
            (!Map.HasFlag(end) && !BuildFlag(end, player))) return false;
        var span = new Bridge { Start = from, End = end, Owner = player.Index, Direction = dir,
            Length = Map.Move(Map.Move(from, dir), dir) == end ? 2 : 3 };
        span.PlankCost = BridgePlanks(span.Length);
        RegisterBridge(span);
        if (RulesV43) span.RequestBuilder(this, GetFlagAtPosition(from));
        return true;
    }

    void RegisterBridge(Bridge b)
    {
        var pos = b.Start;
        for (int i = 0; i < b.Length; i++)
        {
            if (!Map.RoadSegmentInWater(pos, b.Direction) || Map.HasPath(pos, b.Direction) ||
                !Map.BridgeEdges.TryAdd((pos, b.Direction), b)) throw new InvalidDataException("Invalid bridge span.");
            pos = Map.Move(pos, b.Direction);
            if (!Map.BridgeEdges.TryAdd((pos, b.Direction.Reverse()), b) ||
                (i + 1 < b.Length && (!Map.IsInWater(pos) || !Map.BridgeDecks.TryAdd(pos, b))))
                throw new InvalidDataException("Overlapping bridges.");
        }
        if (pos != b.End) throw new InvalidDataException("Invalid bridge end.");
        bridges.Add(b);
    }

    void UpdateBridges()
    {
        foreach (var b in bridges)
        {
            if (b.Finished) continue;
            b.UpdateConstruction(this);
            if (b.Finished)
                GetFlagAtPosition(b.Start).LinkWithFlag(GetFlagAtPosition(b.End), false,
                    b.Direction.Reverse(), b.Direction, b.Span(Map, b.Start));
        }
    }

    internal bool DemolishBridge(uint from, Direction dir, Player player)
    {
        if (from >= Map.TileCount || !TakesOrders(player) ||
            BridgeAt(from, dir) is not { } b || b.Owner != player.Index) return false;
        RemoveBridge(b);
        return true;
    }

    void RemoveBankBridges(uint pos)
    {
        for (int i = bridges.Count - 1; i >= 0; i--)
            if (bridges[i].Start == pos || bridges[i].End == pos) RemoveBridge(bridges[i]);
    }

    void RemoveBridge(Bridge b)
    {
        if (!b.Finished) b.CancelConstruction(this);
        else
        {
            foreach (var s in Serfs.ToList())
                if (s.Index != 0) s.LeaveRemovedBridge(b);
            GetFlagAtPosition(b.Start).DeletePath(b.Direction);
            GetFlagAtPosition(b.End).DeletePath(b.Direction.Reverse());
        }
        var pos = b.Start;
        for (int i = 0; i < b.Length; i++)
        {
            Map.BridgeEdges.Remove((pos, b.Direction));
            pos = Map.Move(pos, b.Direction);
            Map.BridgeEdges.Remove((pos, b.Direction.Reverse()));
            Map.BridgeDecks.Remove(pos);
        }
        bridges.Remove(b);
    }

    void WriteBridges(SaveWriterText writer)
    {
        writer.Value("bridges").Write(bridges.Count);
        for (int i = 0; i < bridges.Count; i++)
        {
            var b = bridges[i];
            string key = $"bridge.{i}.";
            writer.Value(key + "start").Write(b.Start);
            writer.Value(key + "end").Write(b.End);
            writer.Value(key + "owner").Write(b.Owner);
            writer.Value(key + "dir").Write((int)b.Direction);
            writer.Value(key + "length").Write(b.Length);
            writer.Value(key + "progress").Write(b.Progress);
            b.WriteConstruction(writer, key);
        }
    }

    void ReadBridges(SaveReaderText reader)
    {
        int count = reader.HasValue("bridges") ? reader.Value("bridges").ReadInt() : 0;
        if (count < 0 || count > Map.TileCount) throw new InvalidDataException("Invalid bridge count.");
        for (int i = 0; i < count; i++)
        {
            string key = $"bridge.{i}.";
            var b = new Bridge {
                Start = reader.Value(key + "start").ReadUInt(), End = reader.Value(key + "end").ReadUInt(),
                Owner = reader.Value(key + "owner").ReadUInt(), Length = reader.Value(key + "length").ReadInt(),
                Progress = reader.Value(key + "progress").ReadInt()
            };
            int dir = reader.Value(key + "dir").ReadInt();
            if (dir is < 0 or > 5 || b.Start >= Map.TileCount || b.End >= Map.TileCount ||
                b.Length is < 2 or > 3 || b.Progress is < 0 or > 100 || b.Owner >= MAX_PLAYER_COUNT ||
                !Map.HasFlag(b.Start) || !Map.HasFlag(b.End)) throw new InvalidDataException("Invalid bridge.");
            b.Direction = (Direction)dir;
            b.PlankCost = BridgePlanks(b.Length);
            b.ReadConstruction(reader, key);
            RegisterBridge(b);
        }
    }
}
