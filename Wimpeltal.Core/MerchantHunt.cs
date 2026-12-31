using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Rule 39: archers in the field and on their towers also shoot at merchants of
// the enemy. One salvo kills. The load is lost, the standing order goes on.
// Capable computer players lead their merchants around the enemy's archers.
internal sealed partial class Bowman
{
    internal const uint MerchantAim = 0x80000000;
    // In place of an impact: the view follows the merchant and shows one arrow only.
    internal const int MerchantMark = 64;
    internal bool AimsAtMerchant => Drawing && DrawingFor >= MerchantAim;

    internal bool AimAtMerchant()
    {
        if (!game.MerchantsInDanger || Drawing || Ammo == 0 || ShotAge < 15 * Global.TICKS_PER_SEC) return false;
        Caravan best = null;
        int nearest = int.MaxValue;
        foreach (var trip in game.Caravans)
        {
            if (game.AreAllies(home.Player, trip.Owner)) continue;
            int distance = Map.Distance(Position, trip.At);
            if (distance >= nearest || !CanShoot(trip.At, wandering: true)) continue;
            best = trip;
            nearest = distance;
        }
        if (best == null || game.TimedSalvos && DuelInReach()) return false;
        Aim(MerchantAim | best.Id, best.At, false, MerchantMark);
        return true;
    }

    internal void ReleaseAtMerchant()
    {
        if (game.SimulationTicks - DrawStart < ReleaseTick) return;
        uint id = DrawingFor & ~MerchantAim;
        var trip = game.Caravans.FirstOrDefault(c => c.Id == id);
        if (trip == null || !CanShoot(trip.At, DrawingFor, wandering: true))
        {
            DrawingFor = 0;
            return;
        }
        Fire(trip.At, 0, impactX: MerchantMark);
        game.FellMerchant(trip);
    }
}

public partial class Game
{
    internal event Action<Caravan> CaravanFell;

    internal bool MerchantsInDanger => RulesV39 && BowRules && caravans.Count != 0;

    internal void FellMerchant(Caravan trip)
    {
        if (!caravans.Remove(trip)) return;
        if (!trip.Delivered)
            foreach (var good in trip.Load) LoseResource(good);
        var owner = GetPlayer(trip.Owner);
        if (!owner.IsAI && (Online == null || Online.Tick >= Online.ReplayUntil))
            owner.AddNotification(Notification.Type.TradeLost, trip.At, trip.Recipient, trip.Delivered ? [] : trip.Load);
        CaravanFell?.Invoke(trip);
    }

    // A tower reaches four fields.
    const int CarefulTrader = 20, ArcherField = 61, DangerCost = 60;

    // Null for everybody who takes the shortest way.
    internal HashSet<uint> TradeDanger(uint trader)
    {
        if (!RulesV39 || !BowRules || GetPlayer(trader).AISkill < CarefulTrader) return null;
        HashSet<uint> danger = null;
        foreach (var post in Buildings)
        {
            if (post.ArcherCount == 0 || post.BowCapacity == 0 || post.IsBurning || AreAllies(trader, post.Player)) continue;
            danger ??= [];
            for (uint i = 0; i < ArcherField; i++) danger.Add(Map.PositionAddSpirally(post.Position, i));
        }
        return danger;
    }

    // No way around the archers: such a trip costs merchant and goods.
    internal bool TradeExposed(Building source, Building post)
    {
        if (TradeDanger(source.Player) is not { } danger) return false;
        var path = TradePath(Map.MoveDownRight(source.Position), Map.MoveDownRight(post.Position), out _, danger);
        return path != null && path.Any(danger.Contains);
    }
}
