using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    // Local advisor only. Spread the search across checks, never change the
    // simulation, and never interpret running out of time as a blocked route.
    internal sealed class TribockExit
    {
        readonly PriorityQueue<uint, int> open = new();
        readonly HashSet<uint> seen = new();
        readonly uint[] fronts;
        readonly Game game;
        readonly Tribock site;
        bool outside;

        internal TribockExit(Game game, Tribock site)
        {
            this.game = game;
            this.site = site;
            fronts = game.Buildings.Where(b => !b.IsBurning && b.IsMilitary() &&
                    !game.AreAllies(site.Owner, b.Player))
                .Select(b => b.Position).OrderBy(p => game.Map.Distance(site.Position, p)).ToArray();
            open.Enqueue(site.Position, 0);
            seen.Add(site.Position);
        }

        internal bool? Advance(int budget)
        {
            var map = game.Map;
            if (site.Built) return false;
            while (budget-- > 0 && open.TryDequeue(out var at, out _))
            {
                if (map.Paths(at) == 0)
                {
                    // A river need not be crossed if a shot over it is possible.
                    foreach (uint target in fronts)
                        if (site.CanFireFrom(at, target)) return false;
                    if (fronts.Length == 0 && map.Distance(site.Position, at) > 6) outside = true;
                }
                for (var d = Direction.Right; d <= Direction.Up; ++d)
                {
                    uint next = map.Move(at, d);
                    if (seen.Contains(next) || !game.WagonStep(at, next, d, site, ignoreWagons: true)) continue;
                    seen.Add(next);
                    // Explore towards the nearest post first. Other fronts and
                    // long detours remain valid, even around the map seam.
                    open.Enqueue(next, fronts.Length == 0 ? 0 : map.Distance(next, fronts[0]));
                }
                // Without an enemy post we can only diagnose a local pocket.
                if (fronts.Length == 0 && (outside && seen.Count >= 19 || seen.Count > 127)) return false;
            }
            return open.Count == 0 ? true : null;
        }
    }

    internal bool TribockTrapped(Tribock site) => new TribockExit(this, site).Advance(int.MaxValue) == true;
}
