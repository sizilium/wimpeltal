using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal.UI;

internal partial class PopupBox
{
    // Keep the sortie independent of the player's attack on a building.
    Tribock sortieTarget;
    int sortieCount;

    internal void PlanSortie(Tribock target)
    {
        sortieTarget = target;
        sortieCount = 1;
        escortChoices.Clear();
    }

    bool ValidSortie()
    {
        uint owner = interf.Player.Index;
        if (sortieTarget.CanPlanSortie(owner) && interf.Game.Tribocks.Contains(sortieTarget)) return true;
        interf.ClosePopup();
        return false;
    }

    int[] SortiePlan()
    {
        if (!ValidSortie()) return [];
        var player = interf.Player;
        int limit = Math.Min(100, sortieTarget.AvailableAttackers(player.Index));
        int count = Math.Min(sortieCount, limit);
        var values = new List<int> { 4, count, limit, 1,
            player.Color.Red, player.Color.Green, player.Color.Blue, -1 };
        int quota = (count + 2) / 3;
        foreach (var (id, bow) in sortieTarget.EscortCandidates(player.Index, count))
        {
            bool chosen = escortChoices.Count == 0 ? quota-- > 0 : escortChoices.GetValueOrDefault(bow);
            values.AddRange([bow.Rank, bow.Ammo, (int)id, chosen ? 1 : 0]);
        }
        return values.ToArray();
    }

    bool SetSortieValue(int index, int value)
    {
        if (!ValidSortie()) return false;
        var owner = interf.Player.Index;
        if (index == 0)
        {
            if (value is < 1 or > 100 || value > sortieTarget.AvailableAttackers(owner)) return false;
            sortieCount = value;
            return true;
        }
        if (value is not (0 or 1)) return false;
        var escorts = sortieTarget.EscortCandidates(owner, sortieCount).ToArray();
        var archer = escorts.FirstOrDefault(slot => slot.Id == index).Archer;
        if (archer == null) return false;
        if (escortChoices.Count == 0)
            for (int i = 0; i < escorts.Length; i++)
                escortChoices[escorts[i].Archer] = i < (sortieCount + 2) / 3;
        escortChoices[archer] = value == 1;
        return true;
    }

    bool OrderSortie()
    {
        if (interf.AccessRights != Viewer.Access.Player || !ValidSortie()) return false;
        var player = interf.Player;
        const uint order = 9;
        uint count = (uint)sortieCount;
        if (count > sortieTarget.AvailableAttackers(player.Index)) return false;
        uint[] bows = escortChoices.Count == 0 ? null :
            sortieTarget.EscortCandidates(player.Index, sortieCount)
                .Where(s => escortChoices.GetValueOrDefault(s.Archer)).Select(s => s.Id).ToArray();
        uint id = sortieTarget.Index;
        bool sent = interf.Game.Online is { } match
            ? match.Queue(bows == null ? [39, order, id, count] : [39, order, id, count, (uint)bows.Length, ..bows])
            : interf.Game.SiegeOrder(player, order, id, count, bows);
        if (!sent) return false;
        PlaySound(Wimpeltal.Audio.Audio.TypeSfx.CrossedBlades);
        interf.ClosePopup();
        return true;
    }
}
