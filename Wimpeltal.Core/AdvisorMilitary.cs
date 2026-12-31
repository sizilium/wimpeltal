using System;
using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Wimpeltal.Render;

namespace Wimpeltal;

internal sealed partial class SettlementAdvisor
{
    void CheckMilitary()
    {
        if (CanExpand && Goal("Posts")) TryExpansion(Works.Hut, 72);
        // This is a lesson, not a way to resolve a crisis. Even a player who
        // rushed several towers must have a viable economy and supplies first.
        if (game.GameTime >= 45 * 60 && Mature && activePosts >= 3 && CanExpand &&
            canFeed && foodSource && timber && Stock(Resource.Type.Plank) - promisedBoards > 5 &&
            Stock(Resource.Type.Stone) - promisedStone > 3 && !player.CastleUnderSiege &&
            attacks.Count == 0 && !hints.Any(h => h.Priority >= 80))
        {
            int manned = 0;
            Building example = null;
            foreach (var post in posts)
            {
                if (!post.HasKnight() || !passage.Contains(post.FlagIndex) || post.GarrisonZone < 0) continue;
                manned++;
                if (example == null || post.GarrisonZone > example.GarrisonZone) example = post;
            }
            if (manned >= 3) Suggest("garrison", example.Position, 59, example.GarrisonZone);
        }
        if (!player.CastleUnderSiege && game.RulesV47 && game.RulesV39 && game.Unlocked(Game.Lessons.SwapKnights))
            CheckRelief();

        if (game.BuildingAvailableTo(Works.TrainingArena, player))
        {
            int homes = buildings.Count(b => b.IsMilitary() && land.Contains(b.FlagIndex) &&
                (b.ArenaReservedKnights > 0 || b.CanSupplyTraining()));
            if (planned[(int)Works.TrainingArena] > 1 && homes < 4 && !hints.Any(h => h.Key == "cancelExtra") &&
                buildings.LastOrDefault(b => b.BuildingType == Works.TrainingArena && !b.IsDone && !b.IsMonument) is { } second)
                Suggest("earlyArena", second.Position, 101);
            if (CanExpand && homes >= 2 && !Any(Works.TrainingArena) && (Mature || game.GameTime >= 1200))
                Build("arena", Works.TrainingArena, 47, castle.Position, byLand: true);
        }
        if (player.CastleUnderSiege || !game.Unlocked(6)) return;
        if (CanExpand && CanManPost && posts.FirstOrDefault(b => b.ThreatLevel == Building.Front &&
            b.HasKnight() && passage.Contains(b.FlagIndex)) is { } front)
            Build("tower", Works.Tower, 58, front.Position);
        if (posts.Count != 0 && attacks.Count == 0 && player.KnightMorale >= 1024 &&
            !player.EmergencyProgramActive && !posts.Any(b => player.ExchangingGuards(b) || b.ReliefOrders != 0))
            CheckAttack();
    }

    void CheckRelief()
    {
        // Even after the zone timer, replacements can still occupy a road.
        foreach (int pending in player.Swaps)
            if (pending > 0) return;
        if (posts.Any(b => b.ReliefOrders != 0)) return;
        // An elite castle guard may leave only if somebody takes over at once.
        // Do not count knights in the field, other garrisons or isolated stocks.
        if (!game.GetFlag(castle.FlagIndex).AcceptsSerfs()) return;
        int replacements = Math.Min(FreeKnights, idleVeterans) + (castle.ReliefGuard(player) == null ? 0 : 1);
        if (replacements < 2) return;
        Span<int> weak = stackalloc int[3], largest = stackalloc int[3];
        Span<uint> where = stackalloc uint[3];
        weak.Clear();
        largest.Clear();
        foreach (var post in posts)
        {
            int zone = post.GarrisonZone;
            if (zone < 0 || !passage.Contains(post.FlagIndex) ||
                post.DefensivePatrolActive || player.FightingAtGate(post.Position)) continue;
            int trainees = 0;
            for (uint id = post.FirstKnight; id != 0 && game.GetSerf(id) is { } guard; id = guard.NextKnight)
                if (guard.Player == player.Index && guard.Position == post.Position &&
                    guard.SerfState is Serf.State.DefendingHut or Serf.State.DefendingTower or Serf.State.DefendingFortress &&
                    guard.SerfType is >= Serf.Type.Knight0 and <= Serf.Type.Knight2) trainees++;
            weak[zone] += trainees;
            if (trainees <= largest[zone]) continue;
            largest[zone] = trainees;
            where[zone] = post.Position;
        }
        for (int zone = 2; zone >= 0; zone--)
            if (weak[zone] >= 2)
                Suggest("rotate", where[zone], 74 + zone * 2 + Math.Min(6, Math.Min(weak[zone], replacements)), zone);
    }

    // Count only nearby forces that can reach the gate on foot. Looking at
    // the map reveals a limited number of defenders, never a rival's reserves.
    void CheckAttack()
    {
        var sources = new List<(uint Position, int Count)>();
        foreach (var post in posts)
        {
            if (post.DefensivePatrolActive || !post.HasKnight() || player.FightingAtGate(post.Position) ||
                map.GetOwner(post.Position) != player.Index || map.TypeUp(post.Position) <= Map.Terrain.Water3 ||
                map.TypeDown(post.Position) <= Map.Terrain.Water3 ||
                game.GetSerfAtPosition(map.MoveDownRight(post.Position)) is { } other && other.Player != player.Index)
                continue;
            var reserves = Player.AttackReserveSizes((int)player.GetKnightOccupation((int)post.ThreatLevel) & 15);
            int count = post.AvailablePatrolKnights - reserves[post.BuildingType switch
            {
                Works.Hut => 0, Works.Tower => 1, _ => 2
            }];
            if (count > 0) sources.Add((map.MoveDownRight(post.Position), count));
        }
        if (sources.Sum(s => s.Count) < 3) return;
        Span<uint> visible = stackalloc uint[6];
        foreach (var target in game.Buildings)
        {
            if (attacks.Contains(target.Index) || !player.CanAttackBuilding(target) ||
                game.GetPlayer(target.Player).FightingAtGate(target.Position) ||
                target.BowProgress == 100) continue;
            int defenders = RenderBuilding.PresentGuards(target, visible);
            if (defenders == RenderBuilding.WatchSlots(target.BuildingType)) continue;
            var gate = map.MoveDownRight(target.Position);
            const int range = 16;
            int available = 0;
            foreach (var source in sources)
                if (map.Distance(source.Position, gate) <= range) available += source.Count;
            if (available < Math.Max(3, 2 * defenders + 1)) continue;
            var reachable = Walks(gate, range, Global.INVALID_MAPPOS);
            available = 0;
            foreach (var source in sources)
                if (reachable.ContainsKey(source.Position)) available += source.Count;
            if (available < Math.Max(3, 2 * defenders + 1)) continue;
            Suggest("attack", target.Position, 56 + Math.Min(8, available - defenders)
                + (target.BuildingType == Works.Castle ? 8 : 0));
        }
    }
}
