using System;
using System.Linq;

namespace Wimpeltal;

// Advanced only by the local viewer while the map is visible. Never consulted
// by the simulation or included in online snapshots.
internal sealed class TribockAdvice
{
    internal const int IntroDelay = 12_000, DepotDelay = 180_000;
    // A yard can coexist with a completed machine. Keep the two clocks independent.
    internal const int Intro = 1, Depot = 2, Yard = 4;
    readonly System.Collections.Generic.HashSet<uint> warned = new();
    internal void Warned(uint id) => warned.Add(id);
    int intro, depot;

    readonly System.Collections.Generic.Dictionary<uint, Game.TribockExit> searches = new();
    internal bool CheckingExit => searches.Count > 0;

    internal bool Trapped(Game game, Tribock site, bool recheck = false)
    {
        if (!searches.TryGetValue(site.Index, out var search))
            search = new Game.TribockExit(game, site);
        if (search.Advance(384) is not { } trapped)
        {
            searches[site.Index] = search;
            // A previously shown warning remains while its route is rechecked.
            return recheck;
        }
        searches.Remove(site.Index);
        return trapped;
    }

    internal void Read(SaveReaderText reader)
    {
        if (reader.HasValue("advisor_tribock_yards"))
            foreach (var id in reader.Value("advisor_tribock_yards").ReadString().Split(','))
                if (uint.TryParse(id, out var number)) warned.Add(number);
        if (reader.HasValue("advisor_tribock_ms"))
            intro = Math.Clamp(reader.Value("advisor_tribock_ms").ReadInt(), 0, IntroDelay);
        if (reader.HasValue("advisor_depot_ms"))
            depot = Math.Clamp(reader.Value("advisor_depot_ms").ReadInt(), 0, DepotDelay);
    }

    internal void Write(SaveWriterText writer)
    {
        if (warned.Count > 0) writer.Value("advisor_tribock_yards").Write(string.Join(",", warned));
        if (intro > 0) writer.Value("advisor_tribock_ms").Write(intro);
        if (depot > 0) writer.Value("advisor_depot_ms").Write(depot);
    }

    internal static int Stage(Game game, Player player)
    {
        if (game.LocalTribockAdvice.CheckingExit)
        {
            var pending = game.LocalTribockAdvice.searches;
            foreach (var id in pending.Keys)
                if (!game.Tribocks.Exists(t => t.Index == id && !t.Built && t.Owner == player.Index))
                    pending.Remove(id);
        }
        if (!game.TrebuchetUnlocked || game.Tribocks.Count == 0) return 0;
        int stage = 0;
        foreach (var wagon in game.Tribocks)
        {
            if (wagon.Owner != player.Index || wagon.Burning) continue;
            if (wagon.Built) stage |= game.FirstTribockShots[player.Index] == 0 ? Intro : Depot;
            else if (!game.LocalTribockAdvice.warned.Contains(wagon.Index)) stage |= Yard;
        }
        return stage;
    }

    internal AdvisorHint? Check(Game game, Player player, int stage, int elapsed, uint subject = 0)
    {
        if (!game.TrebuchetUnlocked || game.IsPaused || !game.TakesOrders(player)) return null;
        if (stage == Yard)
        {
            foreach (var site in game.Tribocks)
            {
                if (site.Owner != player.Index || site.Built ||
                    (subject == 0 ? warned.Contains(site.Index) : site.Index != subject)) continue;
                if (Trapped(game, site, subject != 0) && !player.UnderAttackForAdvice())
                    return new AdvisorHint("tribockTrapped", site.Position, 100, Subject: site.Index);
            }
            return null;
        }

        int ready = Stage(game, player) & (Intro | Depot);
        if (ready == 0 || (stage != Intro && (stage != Depot || ready != Depot))) return null;
        elapsed = Math.Clamp(elapsed, 0, 500);
        if (stage == Intro)
        {
            intro = Math.Min(IntroDelay, intro + elapsed);
            if (intro < IntroDelay) return null;
        }
        else
        {
            depot = Math.Min(DepotDelay, depot + elapsed);
            if (depot < DepotDelay || game.Depots.Any(d => d.Owner == player.Index)) return null;
        }
        if (player.UnderAttackForAdvice()) return null;
        foreach (var wagon in game.Tribocks)
        {
            if (wagon.Owner != player.Index || !wagon.Built || wagon.Burning || wagon.Fighting ||
                subject != 0 && wagon.Index != subject) continue;
            // This explains the prerequisites. Do not require the player to have
            // figured them out, or to be within range, before offering the lesson.
            if (stage == Intro)
                return new AdvisorHint("tribockTip", wagon.Footprint, 80, Subject: wagon.Index);
            if (wagon.Phase is not (SiegePhase.Idle or SiegePhase.Ready)) continue;
            var flag = game.Flags.Where(f => f.Player == player.Index && (game.RulesV64 || !f.HasBuilding) &&
                    game.Map.Distance(wagon.Footprint, f.Position) <= 6 && game.SafeSupplyLine(wagon, f.Position))
                .OrderBy(f => game.Map.Distance(wagon.Footprint, f.Position))
                .FirstOrDefault(f => game.CanConvertSupplyFlag(player, f.Position));
            if (flag != null) return new AdvisorHint("depotTip", flag.Position, 70);
        }
        return null;
    }
}

public partial class Game
{
    internal readonly TribockAdvice LocalTribockAdvice = new();
}
