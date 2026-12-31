using System.Collections.Generic;

namespace Wimpeltal;

internal sealed partial class Tribock
{
    // Six rings on the hex grid. The tile is the order, independent of camera
    // position, and belongs to at most one crew at any given time.
    internal const int TreeQueueLimit = 126;
    internal readonly List<uint> TreeQueue = new();
    internal bool CuttingTrees => TreeQueue.Count != 0 || ActiveCutters != 0;
    // A guard drawn into the fight is temporarily unavailable. Keep the
    // tool visible while the crew defends the wagon, but reject new orders.
    internal bool ShowTreeOrders => game.RulesV63 &&
        Phase is SiegePhase.Idle or SiegePhase.Ready && !WaitingToFire &&
        GuardTarget > 0 && (Guards > 0 || ActiveCutters > 0 || Fighting);
    internal bool CanOrderTrees => !Fighting && ShowTreeOrders;

    // Called for each candidate while drawing the selection. Avoid temporary
    // enumerables for every tree and every frame.
    internal bool ReservedTree(uint tile)
    {
        foreach (var t in game.Tribocks)
        {
            if (t.TreeQueue.Contains(tile)) return true;
            foreach (var order in t.party)
                if (order.Timber?.Tree == tile) return true;
        }
        return false;
    }

    internal bool QueueTree(uint tile)
    {
        if (!game.RulesV63 || tile >= game.Map.TileCount) return false;
        if (TreeQueue.Remove(tile)) return true;
        if (!CanOrderTrees || TreeQueue.Count >= TreeQueueLimit || ReservedTree(tile) || !CanCutTree(tile)) return false;
        TreeQueue.Add(tile);
        DispatchCutters();
        return true;
    }

    internal bool StopCutting()
    {
        if (!game.RulesV63 || !CuttingTrees) return false;
        TreeQueue.Clear();
        CancelCutting();
        return true;
    }

    void DispatchCutters()
    {
        if (TreeQueue.Count == 0) return;
        if (GuardTarget == 0) { TreeQueue.Clear(); return; }
        if (!CanOrderTrees) return;
        while (TreeQueue.Count != 0 && ActiveCutters < CutterLimit && ActiveCutters < GuardTarget && Guards > 0)
        {
            uint tree = TreeQueue[0];
            if (CanCutTree(tree) && !CutTree(tree)) break;
            TreeQueue.RemoveAt(0);
        }
    }
}
