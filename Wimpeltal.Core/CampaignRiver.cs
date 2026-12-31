using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Each course is tied to the existing mission seed. Follow the hex directions
// upstream from the lake shore. Mission 7 winds once around the world back
// to the same lake. Saves before objective revision 7 keep its short stream.
internal sealed record CampaignRiver(uint X, uint Y, string Course, bool Inland = false)
{
    internal static CampaignRiver For(int level, bool legacy = false) => (level + 1) switch
    {
        7 when legacy => new(58, 56, "1122333333"),
        7  => new(58, 56, "112222222211122222222332222222111122222233223332222122222223322222223333222200"),
        9  => new(49, 17, "000011100550055000011"),
        11 => new(2, 50, "332211223344"),
        GameInfo.TribockMission => new(32, 21, "22211222222233222222222", Inland: true),
        13 => new(48, 58, "445500001122110005555500"),
        15 => new(58, 60, "221111222112211"),
        17 => new(0, 6, "44332211122334433"),
        19 => new(59, 57, "333344444555"),
        21 => new(21, 63, "3333443334455", Inland: true),
        23 => new(34, 52, "1100000111001100111000005550"),
        25 => new(47, 57, "111100111223333322211"),
        27 => new(24, 63, "444333334455005555500110055444"),
        29 => new(115, 9, "0055550055544455445500055001100"),
        31 => new(99, 77, "0011122333334444332233344333221100111100554", Inland: true),
        _ => null
    };

    internal List<uint> Trace(Map map)
    {
        uint pos = map.Position(X, Y);
        var channel = new List<uint>(Course.Length + 11) { pos };
        foreach (char step in Course)
        {
            pos = map.Move(pos, (Direction)(step - '0'));
            channel.Add(pos);
        }
        Pool(pos);
        if (Inland) Pool(channel[0]);
        return channel;

        void Pool(uint center)
        {
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            {
                uint p = map.Move(center, dir);
                if (!channel.Contains(p)) channel.Add(p);
            }
        }
    }
}

internal partial class ClassicMapGenerator
{
    internal void CarveCampaignRiver(CampaignRiver course)
    {
        var channel = course.Trace(map);
        var banks = new HashSet<uint>(channel);
        foreach (uint p in channel)
            for (var dir = Direction.Right; dir <= Direction.Up; dir++)
                banks.Add(map.Move(p, dir));

        // Move each displaced tree to the nearest free meadow outside the
        // floodplain. Use map order, not the iteration order of a hash set.
        foreach (uint p in map.Geometry)
        {
            if (!banks.Contains(p) || GetObject(p) == Map.Object.None) continue;
            if (GetObject(p) is < Map.Object.Tree0 or > Map.Object.Pine7)
                throw new InvalidOperationException("Blocked mission river bank.");
            uint i = 1;
            for (; i < 331; i++)
            {
                uint q = map.PositionAddSpirally(p, i);
                if (banks.Contains(q) || GetObject(q) != Map.Object.None ||
                    GetTypeUp(q) != Map.Terrain.Grass1 || GetTypeDown(q) != Map.Terrain.Grass1) continue;
                tiles[q].Object = tiles[p].Object;
                tiles[p].Object = Map.Object.None;
                break;
            }
            if (i == 331) throw new InvalidOperationException("No meadow for displaced tree.");
        }
        CarveRiver(channel, new Random(0x5137, (ushort)course.X, (ushort)(course.Y + 1)));
        foreach (uint p in channel) tiles[p].ResourceAmount &= 1;
    }
}
