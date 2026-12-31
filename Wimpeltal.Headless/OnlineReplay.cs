using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace Wimpeltal.Headless;

// Consume a complete, anonymised relay timeline, including simultaneous orders.
// chunk controls catch-up cadence only. Never advance beyond a confirmed tick.
internal static class OnlineReplay
{
    // A cancelled delivery can still be on a road with no destination.
    // Count the physical units independently of the merchant's order.
    static int[] InTransit(Game game, uint owner)
    {
        var result = new int[Global.NUM_RESOURCE_TYPES];
        void Count(Resource.Type good)
        {
            if ((uint)good < result.Length) result[(int)good]++;
        }
        foreach (var stock in game.TradeStores(owner))
            foreach (var entry in stock.GetQueuedResources()) Count(entry.Resource);
        foreach (var flag in game.Flags)
            if (flag.Player == owner)
                for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++) Count(flag.GetResourceAtSlot(i));
        foreach (var serf in game.Serfs)
            if (serf.Player == owner) Count(serf.GetHeldResource(out _));
        return result;
    }

    internal static void Run(Stream input, CancellationToken cancel)
    {
        using var doc = JsonDocument.Parse(input);
        var data = doc.RootElement;
        int Number(string key) => data.GetProperty(key).GetInt32();
        int OptionalNumber(string key, int fallback) =>
            data.TryGetProperty(key, out var item) ? item.GetInt32() : fallback;
        int[] OptionalArray(string key) =>
            data.TryGetProperty(key, out var item) ? item.Deserialize<int[]>() : null;
        int end = Number("tick"), chunk = OptionalNumber("chunk",200);
        var events = data.GetProperty("events");
        bool coop = data.TryGetProperty("coop", out var mode) && mode.GetBoolean();
        if (end is < 0 or > 4320000 || chunk is < 1 or > 5000 || events.GetArrayLength() > 32768)
            throw new InvalidDataException("Invalid replay limits.");
        var match = OnlineMatch.Create(Number("seat"), data.GetProperty("seed").GetString(), null, null,
            OptionalNumber("humans",2), OptionalNumber("ai",0), OptionalNumber("mapSize",3),
            OptionalArray("supplies"), OptionalArray("skills"), OptionalNumber("ruleset", 1), coop)
            ?? throw new InvalidDataException("Invalid room.");
        try
        {
            void Until(int tick)
            {
                if (tick < match.Tick || tick > end) throw new InvalidDataException("Non-monotonic replay.");
                while (match.Tick < tick)
                {
                    cancel.ThrowIfCancellationRequested();
                    match.Advance(Math.Min(chunk, tick - match.Tick));
                }
            }
            int applied = 0;
            foreach (var item in events.EnumerateArray())
            {
                int seat = item[1].GetInt32();
                var order = JsonSerializer.Deserialize<uint[]>(item[2].GetString());
                if (!match.IsHumanSeat(seat) || order is not { Length: >= 2 and <= 512 })
                    throw new InvalidDataException("Invalid player or command.");
                Until(item[0].GetInt32());
                if (match.Apply(seat, order)) applied++;
            }
            Until(end);
            Console.WriteLine(JsonSerializer.Serialize(new {
                hash = match.Checksum(), sites = match.Sites, tick = match.Tick, applied, coop = match.Game.IsCoop,
                bridges = match.Game.Bridges.Select(b => new { start = b.Start, end = b.End, owner = b.Owner, progress = b.Progress }),
                trade = !match.Game.IsCoop ? null : new {
                    stock = match.Game.Players.Where(p => !p.IsAI).Select(p => match.Game.TradeStock(p.Index)),
                    inTransit = match.Game.Players.Where(p => !p.IsAI).Select(p => InTransit(match.Game, p.Index)),
                    orders = match.Game.TradeOrders.Where(o => match.IsHumanSeat((int)o.Owner)).Select(o => new {
                        owner = o.Owner, recipient = o.Recipient, repeat = o.Repeat,
                        goods = o.Load.Select(g => (int)g),
                        inTransit = o.State.Count(s => s == TradeOrder.InTransit),
                        received = o.State.Count(s => s == TradeOrder.Received)
                    }),
                    trips = match.Game.Caravans.Where(c => match.IsHumanSeat((int)c.Owner)).Select(c => new {
                        id = c.Id, owner = c.Owner, backhaul = c.Backhaul,
                        goods = c.Delivered ? Array.Empty<int>() : c.Load.Select(g => (int)g).ToArray()
                    }),
                    cargo = match.Game.Caravans.Where(c => match.IsHumanSeat((int)c.Owner)).Select(c => c.Count),
                    alliedCargo = match.Game.Caravans.Where(c => !match.IsHumanSeat((int)c.Owner)).Select(c => c.Count)
                },
                players = HeadlessGame.GetPlayers(match.Game)
            }));
        }
        finally { match.Game.Close(); }
    }
}
