namespace Wimpeltal;

internal sealed partial class Bowman
{
    // A draw normally names a knight. A merchant uses bit 31, a gallery
    // exchange uses bit 30. Its two ends share the field archer's home and
    // slot at the start of the draw. Keep the tag even if that list shrinks.
    // A knight duel always has a non-zero defender in the high word.
    const uint GalleryAim = 1u << 30;
    const int FireInterval = 8 * Global.TICKS_PER_SEC;
    bool AimsAtGallery => FireArrow && Drawing && DrawingFor is >= GalleryAim and < MerchantAim;
    internal bool InFireExchange => AimsAtGallery || FireArrow && SalvoPair is >= GalleryAim and < MerchantAim;
    uint ExchangeTag => Drawing ? DrawingFor : (uint)SalvoPair;
    uint ExchangeStart => Drawing ? DrawStart : fired;

    internal Bowman FirePartner
    {
        get
        {
            if (!InFireExchange) return null;
            var other = InField ? game.GetBuildingAtPosition(Target) :
                game.GetBuilding((ExchangeTag & ~GalleryAim) >> 2);
            if (other == null) return null;
            foreach (var bow in other.AllArchers)
                if (bow.InFireExchange && bow.ExchangeTag == ExchangeTag && ExchangeStart == bow.ExchangeStart &&
                    bow.Target == Origin && bow.Origin == Target) return bow;
            return null;
        }
    }

    bool ReadyForFire => Ammo > 0 && ReloadSeconds == 0 && !Drawing && !PendingSalvo &&
        ShotAge >= (FireArrow ? FireInterval : 15 * Global.TICKS_PER_SEC);

    // Reach is measured to the gallery itself, not to a duelling knight at the flag.
    bool EngageGallery(Serf escort)
    {
        if (!InField || Ammo == 0 || home.BowCapacity == 0 ||
            escort.BowAssaultTarget is not { FireReady: true, BowGuardEnabled: true } post ||
            Map.Distance(Position, post.Position) is < 2 or > 4 || !ClearShot(post.Position)) return false;
        Bowman watch = null;
        Bowman guard = null;
        foreach (var candidate in post.AllArchers)
        {
            if (!candidate.AtHome) continue;
            watch ??= candidate;
            if (candidate.ReadyForFire && candidate.ClearShot(Position))
            {
                guard = candidate;
                break;
            }
        }
        if (watch == null || DuelInReach() || watch.DuelInReach()) return false;
        // A busy defender cannot answer every attacker. Hold this firing
        // position between volleys instead of marching into the enemy gate.
        if (!ReadyForFire) return true;
        uint tag = GalleryAim | home.Index << 2 | (uint)home.ArcherSlot(this);
        Aim(tag, post.Position, true);
        guard?.Aim(tag, Position, true);
        return true;
    }

    void CancelFire()
    {
        if (Drawing) DrawingFor = 0;
        else SalvoPair = CancelledSalvo;
        if (Ammo == 0) Recall();
    }

    // The field archer drives both releases together. Site update order must
    // never let one side roll a casualty before its opponent's third impact.
    internal bool AdvanceFireExchange()
    {
        var other = FirePartner;
        if (!InField)
        {
            if (other == null) CancelFire();
            return true;
        }
        var post = game.GetBuildingAtPosition(Target);
        if (post is not { BowCapacity: > 0, BowGuardEnabled: true, IsBurning: false } ||
            game.AreAllies(post.Player, home.Player) || !home.BowGuardEnabled || home.BowCapacity == 0 ||
            leader == 0 || Origin != Position || Progress < 1 || Map.Distance(Position, Target) is < 2 or > 4 ||
            !ClearShot(Target) || !post.GalleryOccupied ||
            (Drawing && (Ammo == 0 || !post.FireReady || game.GetSerf(leader)?.BowAssaultTarget != post)))
        {
            CancelFire();
            other?.CancelFire();
            return true;
        }
        if (other != null && (!other.AtHome || !other.ClearShot(Position) || other.Drawing && other.Ammo == 0))
        {
            other.CancelFire();
            other = null;
        }
        if (Drawing)
        {
            if (game.SimulationTicks - DrawStart < ReleaseTick) return true;
            Fire(Target, 0, true);
            other?.Fire(Position, 0, true);
            return true;
        }
        if (ShotAge < ThirdImpact) return true;
        SalvoPair = 0;
        ++experience;
        if (Ammo == 0) Recall();
        if (other != null)
        {
            other.SalvoPair = 0;
            ++other.experience;
        }
        if (post.FireReady) post.TryIgniteGallery(game.RandomInt(), Ammo == 5);
        // A protected guard hits the exposed shooter in three of eight exchanges.
        return other == null || game.RandomInt() >= 3 * 65536 / 8;
    }
}

internal partial class Building
{
    internal bool GalleryOccupied => archers != null && archers.Exists(a => a.AtHome);
    internal int ArcherSlot(Bowman bow) => archers.IndexOf(bow);

    internal void TryIgniteGallery(ushort roll, bool fresh)
    {
        // The first volley from each full quiver is the most dangerous.
        // Repeated shots still threaten the timber, with diminishing returns.
        // Stone battlements shelter more of the timber. Preserve both the
        // roll and the thresholds of existing online matches.
        int chance = BuildingType switch
        {
            Type.Castle when Game.RulesV64 => fresh ? 4 : 1,
            Type.Castle => fresh ? 8 : 3,
            Type.Fortress => fresh ? 12 : 4,
            Type.Tower => fresh ? 24 : 8,
            _ => fresh ? 25 : 9
        };
        int threshold = Game.RulesV58 ? (chance * 65536 + 50) / 100 : (fresh ? 17695 : 6554);
        if (roll < threshold) ignition = Game.GameTime + 2;
    }
}
