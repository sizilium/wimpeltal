namespace Wimpeltal.UI;

internal partial class PopupBox
{
    // A trebuchet yard uses the regular site page and the regular demolition
    // question. Its number lies outside Building.Type.
    internal const int WagonSiteKind = 99;
    Tribock wagonSite;
    internal bool ShowingWagonSite(Tribock wagon) => Box == Type.OrderedBld && wagonSite == wagon;

    internal static void OpenWagonSite(Interface interf, Tribock t)
    {
        interf.UpdateMapCursorPosition(t.Position);
        interf.Player.SelectedObjectIndex = 0;
        interf.OpenPopup(Type.OrderedBld);
        // This can be the first popup opened after restoring a game.
        interf.PopupBox.wagonSite = t;
    }

    bool ValidWagonSite()
    {
        if (!wagonSite.Built && wagonSite.Works != null && wagonSite.Owner == interf.Player.Index &&
            interf.Game.Tribocks.Contains(wagonSite)) return true;
        interf.ClosePopup();
        return false;
    }

    int[] WagonSiteData()
    {
        if (!ValidWagonSite()) return [];
        var works = wagonSite.Works;
        var builder = wagonSite.HasWorker ? interf.Game.GetSerf(works.Worker) : null;
        var (boards, steel) = works.YardStock();
        return [3, WagonSiteKind, builder == null ? 0 : PortraitNumber(WorkerPortrait(12, builder)), 1,
            (int)Resource.Type.Plank, boards, works.Boards,
            (int)Resource.Type.Steel, steel, works.Steel,
            CanPrioritizeWagon ? (int)wagonSite.Index : -1, works.Priority ? 1 : 0];
    }

    bool CanPrioritizeWagon => wagonSite.Works is { } works && interf.AccessRights == Viewer.Access.Player &&
        interf.Game.RulesV61 && (works.Priority || interf.Game.Unlocked(Game.Lessons.SitePriority));

    bool PrioritizeWagonSite(int index, int value) =>
        value is 0 or 1 && ValidWagonSite() && CanPrioritizeWagon && wagonSite.Index == index &&
        (interf.Game.Online?.Queue(39, 14, wagonSite.Index, (uint)value) ??
            interf.Game.SiegeOrder(interf.Player, 14, wagonSite.Index, (uint)value));

    void CancelWagonSite()
    {
        if (!ValidWagonSite() || interf.AccessRights != Viewer.Access.Player) return;
        if (interf.Game.Online is { } online) online.Queue(39, 8, wagonSite.Index, 1);
        else interf.Game.SiegeOrder(interf.Player, 8, wagonSite.Index, 1);
    }

    bool ConvertFlag()
    {
        var game = interf.Game;
        if (interf.AccessRights != Viewer.Access.Player || SelectedSiteFlag() is not { } flag ||
            !game.CanDepot(interf.Player, flag.Position) ||
            !(game.Online?.Queue(39, 11, flag.Position, 0) ?? game.SiegeOrder(interf.Player, 11, flag.Position, 0))) return false;
        interf.ClosePopup();
        return true;
    }
}
